# SPDX-License-Identifier: AGPL-3.0-or-later
"""Run testers and give one verdict each (RFC-0002 §2, §3).

For each tester, in a directory of its own:

1. boot a test shard with the tester's accounts and characters;
2. start one headless client per account, each once the one before it is in the world: the shard
   checks one password per address at a time (dss RFC-0012) and refuses the others;
3. run the script (`run(t)`), bounded by the tester's timeout;
4. stop the clients, then stop the shard with SIGINT so it saves;
5. run `check_saved(t, world)` on the saved world, when the tester has one;
6. always: replay the run's op-log from the boot checkpoint (`uo-server --replay-from 0`); the
   commands must cause the logged facts again and rebuild the saved world.

The tester passes only if every step does. Its directory keeps the shard's config, log and
database, and each client's files, so a failure can be read afterwards.
"""

from __future__ import annotations

from concurrent.futures import ThreadPoolExecutor, as_completed
import json
import threading
import time
import traceback
from dataclasses import dataclass, field
from pathlib import Path
from typing import Callable, Dict, List, Optional, Sequence

from .launcher import ClientError, TestClient
from .shard import ShardError, TestShard
from .tester import Context, Tester, TesterFailure

TESTERS_DIR = Path(__file__).resolve().parent


@dataclass
class Verdict:
    tester: str
    passed: bool
    reasons: List[str] = field(default_factory=list)
    notes: List[str] = field(default_factory=list)
    replayed: bool = False
    seconds: float = 0.0
    workdir: str = ""

    def line(self) -> str:
        head = "PASS" if self.passed else "FAIL"
        out = f"{head} {self.tester} ({self.seconds:.0f} s)"
        for reason in self.reasons:
            out += f"\n    {reason}"
        return out


def discover(root: Path = TESTERS_DIR) -> List[Tester]:
    """Every folder under `root` with a tester.toml, sorted by name."""
    testers = [Tester.load(path.parent) for path in sorted(root.rglob("tester.toml"))]
    names = [t.name for t in testers]
    duplicates = {n for n in names if names.count(n) > 1}
    if duplicates:
        raise ValueError(f"tester names used twice: {sorted(duplicates)}")
    return sorted(testers, key=lambda t: t.name)


def select(testers: Sequence[Tester], names: Sequence[str], tags: Sequence[str]) -> List[Tester]:
    """By name or tag; with neither, every tester not tagged `example`."""
    if not names and not tags:
        return [t for t in testers if "example" not in t.tags]
    known = {t.name for t in testers}
    missing = [n for n in names if n not in known]
    if missing:
        raise ValueError(f"no tester named {', '.join(missing)}")
    return [t for t in testers if t.name in names or set(t.tags) & set(tags)]


ClientFactory = Callable[..., TestClient]


@dataclass
class RunOptions:
    server: List[str]
    uo_directory: str
    data_dir: Optional[str]
    window: bool = False
    login_timeout: float = 120.0
    client_factory: ClientFactory = TestClient


def run_tester(tester: Tester, workdir: Path, options: RunOptions) -> Verdict:
    started = time.monotonic()
    verdict = Verdict(tester.name, passed=False, workdir=str(workdir))
    shard = TestShard(
        workdir / "shard",
        tester.accounts(),
        server=options.server,
        data_dir=options.data_dir,
        extra_config=tester.shard_config,
    )
    clients: Dict[str, TestClient] = {}
    context: Optional[Context] = None
    booted = False

    def fail(reason: str) -> None:
        verdict.reasons.append(reason)

    try:
        module = tester.module
        shard.start()
        booted = True
        for spec in tester.clients:
            kwargs = {}
            if spec.env:
                kwargs["extra_env"] = spec.env
            if spec.create:
                kwargs["create"] = spec.character
            clients[spec.account] = options.client_factory(
                workdir / "clients" / spec.account,
                spec.account,
                spec.password,
                shard=shard.address,
                uo_directory=options.uo_directory,
                window=options.window,
                **kwargs,
            )
        for client in clients.values():
            client.start()
            client.wait_in_world(options.login_timeout,
                                 refused=lambda a=client.account: shard.refusal(a))
        context = Context(tester, clients, shard, time.monotonic() + tester.timeout)
        module.run(context)
    except (TesterFailure, ClientError, ShardError) as err:
        fail(str(err))
    except Exception:  # a bug in the tester is a failure too, with its traceback
        fail("the tester raised:\n" + traceback.format_exc(limit=6).rstrip())
    finally:
        for client in clients.values():
            try:
                client.stop()
            except Exception as err:  # noqa: BLE001 - keep stopping the others
                fail(f"{client.account}: could not stop the client: {err}")
        try:
            shard.stop()
        except ShardError as err:
            fail(str(err))
        except Exception as err:  # noqa: BLE001
            shard.kill()
            fail(f"could not stop the test shard: {err}")

    if booted and not verdict.reasons and context is not None:
        check_saved = getattr(tester.module, "check_saved", None)
        if check_saved is not None:
            try:
                check_saved(context, shard.saved_world())
            except TesterFailure as err:
                fail(f"saved world: {err}")
            except Exception:
                fail("check_saved raised:\n" + traceback.format_exc(limit=6).rstrip())

    if booted:
        verdict.replayed = True
        try:
            replay = shard.replay()
            if replay.returncode != 0:
                fail("replay from the boot checkpoint failed:\n    " +
                     "\n    ".join(replay.stdout.strip().splitlines()[-8:]))
        except Exception as err:  # noqa: BLE001
            fail(f"replay from the boot checkpoint could not run: {err}")

    if context is not None:
        verdict.notes = context.notes
    verdict.passed = not verdict.reasons
    verdict.seconds = time.monotonic() - started
    (workdir / "verdict.json").write_text(json.dumps(verdict.__dict__, indent=2), encoding="utf-8")
    return verdict


def run_all(testers: Sequence[Tester], base: Path, options: RunOptions,
            report: Callable[[Verdict], None] = lambda v: print(v.line(), flush=True),
            jobs: int = 1) -> List[Verdict]:
    if jobs <= 1 or len(testers) <= 1:
        verdicts = []
        for tester in testers:
            workdir = base / tester.name
            workdir.mkdir(parents=True, exist_ok=False)
            verdict = run_tester(tester, workdir, options)
            report(verdict)
            verdicts.append(verdict)
        return verdicts

    workdirs: List[Path] = []
    for tester in testers:
        workdir = base / tester.name
        workdir.mkdir(parents=True, exist_ok=False)
        workdirs.append(workdir)

    report_lock = threading.Lock()
    results: List[Optional[Verdict]] = [None] * len(testers)

    def _run_one(index: int, tester: Tester, workdir: Path) -> tuple[int, Verdict]:
        verdict = run_tester(tester, workdir, options)
        with report_lock:
            report(verdict)
        return index, verdict

    with ThreadPoolExecutor(max_workers=min(jobs, len(testers))) as pool:
        futures = [
            pool.submit(_run_one, idx, tester, workdir)
            for idx, (tester, workdir) in enumerate(zip(testers, workdirs))
        ]
        for fut in as_completed(futures):
            idx, verdict = fut.result()
            results[idx] = verdict

    return [v for v in results if v is not None]
