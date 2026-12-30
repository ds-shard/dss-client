# SPDX-License-Identifier: AGPL-3.0-or-later
"""Start headless dss-client clients side by side, one working directory each (RFC-0002 §4).

Each client is `godot --headless` on the GUO project with `--agent`. Its shard, client data and
account come on its command line, except the password, which goes in its environment
(`UO_SHARD_OWNER_PASSWORD`, GUO's own lookup) so it stays out of `ps`. `--scratch-profile` gives it a
client home of its own, so clients side by side share no profile. Its four agent files
(`--cmdfile=`, `--logfile=`, `--statefile=`, `--worldfile=`) go in its directory, never the
player's defaults in /tmp:

    clients = [TestClient(base / name, account, password, shard=("127.0.0.1", 2601),
                          uo_directory=data) for name, account, password in ...]
    for c in clients: c.start(); c.wait_in_world()   # one login at a time (RFC-0012)
    c.uo.say("hello")            # a cli/uo Client bound to this client's files
    for c in clients: c.stop()

From the shell, to try it by hand against a test shard:

    # accounts.txt holds one name:password line per client, as in the shard's [test] table
    python3 -m testers.launcher --port 2601 --accounts accounts.txt
"""

from __future__ import annotations

import argparse
import json
import os
import shutil
import signal
import subprocess
import sys
import time
from pathlib import Path
from typing import Callable, List, Optional, Sequence, Tuple

ROOT = Path(__file__).resolve().parent.parent
GODOT_PROJECT = ROOT / "godot" / "GUO"
CLIENT_PROJECT = GODOT_PROJECT / "GUO.csproj"
COMMON_SH = ROOT / "launchers" / "_shared" / "common.sh"

sys.path.insert(0, str(ROOT / "cli"))
from uo import Client  # noqa: E402

# The line the client's narrator writes once the character is in the world.
ENTERED = "Entered the world!"

# Files a client writes in its own directory.
CMD_FILE = "cuocmd"
LOG_FILE = "cuolog"
STATE_FILE = "cuostate.json"
WORLD_FILE = "cuoworld.json"
STDOUT_FILE = "stdout.log"
MARKER = ".dss-test-client"  # marks a directory this launcher made, so it may replace it


class ClientError(RuntimeError):
    pass


def launcher_env(name: str) -> str:
    """A setting as GUO's launchers resolve it (environment, config.local.sh, config.sh)."""
    if os.environ.get(name):
        return os.environ[name]
    try:
        result = subprocess.run(
            ["bash", "-c", f'. "{COMMON_SH}" >/dev/null 2>&1 && printf %s "${{{name}:-}}"'],
            stdout=subprocess.PIPE,
            stderr=subprocess.DEVNULL,
            text=True,
            timeout=60,
        )
    except (OSError, subprocess.TimeoutExpired):
        return ""
    return result.stdout.strip()


def godot() -> str:
    """The blocking Godot console binary: $DSS_GODOT, else GUO's GODOT_CONSOLE."""
    found = os.environ.get("DSS_GODOT") or launcher_env("GODOT_CONSOLE")
    if not found or not os.access(found, os.X_OK):
        raise ClientError(
            "Godot not found: run launchers/dev/fetch_godot.sh, or set DSS_GODOT"
        )
    return found


def build_client() -> None:
    """Build the client assembly once, so the clients start side by side without building."""
    dotnet = shutil.which("dotnet")
    if not dotnet:
        raise ClientError("dotnet not found on PATH")
    result = subprocess.run(
        [dotnet, "build", str(CLIENT_PROJECT), "-nologo", "-v", "quiet"],
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
        text=True,
    )
    if result.returncode != 0:
        raise ClientError("client build failed:\n" + result.stdout[-4000:])


def default_uo_directory() -> str:
    """The client data GUO's launchers use (UO_CLIENT_DATA)."""
    return launcher_env("UO_CLIENT_DATA")


class TestClient:
    """One headless client: its directory, its account, its process and its four agent files."""

    def __init__(
        self,
        workdir: Path,
        account: str,
        password: str,
        *,
        shard: Tuple[str, int],
        uo_directory: str,
        window: bool = False,
        extra_env: Optional[dict] = None,
        create: Optional[str] = None,
    ):
        self.workdir = Path(workdir).resolve()
        self.account = account
        self.password = password
        self.shard = shard
        self.uo_directory = uo_directory
        self.window = window
        self.extra_env = dict(extra_env or {})
        self.create = create  # the name of a character to make on the creation screen
        self.process: Optional[subprocess.Popen] = None
        self._uo: Optional[Client] = None

    def path(self, name: str) -> Path:
        return self.workdir / name

    @property
    def uo(self) -> Client:
        """A cli/uo Client reading and driving this client's files."""
        if self._uo is None:
            self._uo = Client(
                state_file=str(self.path(STATE_FILE)),
                world_file=str(self.path(WORLD_FILE)),
                cmd_file=str(self.path(CMD_FILE)),
                log_file=str(self.path(LOG_FILE)),
            )
        return self._uo

    def prepare(self) -> None:
        """Make a fresh working directory for the client's files."""
        if not self.uo_directory or not Path(self.uo_directory).is_dir():
            raise ClientError(
                f"no UO client data at {self.uo_directory!r}: pass --uo-directory or set "
                "UO_CLIENT_DATA in launchers/_shared/config.local.sh"
            )
        if self.workdir.exists():
            # Only a directory this launcher made is replaced: anything else stays as it is.
            if self.path(MARKER).is_file():
                shutil.rmtree(self.workdir)
            elif any(self.workdir.iterdir()):
                raise ClientError(
                    f"{self.workdir} is not a test client directory; refusing to replace it"
                )
        self.workdir.mkdir(parents=True, exist_ok=True)
        self.path(MARKER).write_text("a dss-client test client\n", encoding="utf-8")

    def command(self) -> List[str]:
        engine = [] if self.window else ["--headless"]
        return [
            godot(), *engine, "--path", str(GODOT_PROJECT), "--",
            "--agent",
            f"--cmdfile={self.path(CMD_FILE)}",
            f"--logfile={self.path(LOG_FILE)}",
            f"--statefile={self.path(STATE_FILE)}",
            f"--worldfile={self.path(WORLD_FILE)}",
            "--client-data", self.uo_directory,
            "--host", self.shard[0],
            "--port", str(self.shard[1]),
            "--account", self.account,
            "--autologin",
            "--scratch-profile",
        ]  # fmt: skip

    def environment(self) -> dict:
        """The client's environment: the password goes here, never on the command line. Its own
        data (the maps a live shard changes, `UltimaLive.cs`) stays in its directory too, off the
        player's and away from the other clients'."""
        env = dict(os.environ)
        env["XDG_DATA_HOME"] = str(self.path("data"))
        env["UO_SHARD_OWNER"] = self.account
        env["UO_SHARD_OWNER_PASSWORD"] = self.password
        env.update(self.extra_env)
        return env

    def start(self) -> None:
        """Start the client in its own directory and process group. Returns at once."""
        self.prepare()
        stdout = open(self.path(STDOUT_FILE), "wb")
        try:
            self.process = subprocess.Popen(
                self.command(),
                cwd=self.workdir,
                env=self.environment(),
                stdin=subprocess.DEVNULL,
                stdout=stdout,
                stderr=subprocess.STDOUT,
                start_new_session=True,
            )
        finally:
            stdout.close()

    def running(self) -> bool:
        return self.process is not None and self.process.poll() is None

    def log_text(self) -> str:
        try:
            return self.path(LOG_FILE).read_text(encoding="utf-8", errors="replace")
        except OSError:
            return ""

    def tail(self, lines: int = 15) -> str:
        """The last lines of the client's log, or of its stdout when it logged nothing."""
        for name in (LOG_FILE, STDOUT_FILE):
            try:
                text = self.path(name).read_text(encoding="utf-8", errors="replace")
            except OSError:
                continue
            if text.strip():
                return "\n".join(text.splitlines()[-lines:])
        return "(no output)"

    def wait_in_world(self, timeout: float = 120.0,
                      refused: Callable[[], Optional[str]] = lambda: None) -> None:
        """Wait until the character is in the world: the log says so and the state file agrees.
        `refused` gives the shard's reason once it has turned the login down; the client does not
        try again, so that ends the wait."""
        deadline, to_make = time.monotonic() + timeout, self.create
        while time.monotonic() < deadline:
            if not self.running():
                raise ClientError(f"{self.account}: client exited before entering the world:\n"
                                  + self.tail())
            if ENTERED in self.log_text() and self.uo.in_game and self.uo.is_live():
                self.wait_for_land()
                return
            reason = refused()
            if reason:
                raise ClientError(f"{self.account}: the shard refused the login: {reason}")
            if to_make and self.log_text():  # it reads commands once it has logged a line
                if any("Creating" in line for line in self.uo.call(f"createcharacter {to_make}")):
                    to_make = None
            time.sleep(0.25)
        raise ClientError(f"{self.account}: not in the world after {timeout:.0f} s:\n" + self.tail())

    def wait_for_land(self, timeout: float = 10.0) -> None:
        """Wait until the client can plan a step. A live shard sends its land just after the
        character enters, and until then every walk ends in `nopath`. Somebody shut in on all sides
        never can, so the end of the wait is no failure."""
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            x, y = self.uo.xy
            for dx, dy in ((1, 0), (0, 1), (-1, 0), (0, -1)):
                goal = (x + dx, y + dy)
                if any(f"ending at ({goal[0]}, {goal[1]}" in line
                       for line in self.uo.call(f"path {goal[0]} {goal[1]}")):
                    return
            time.sleep(0.1)

    def stop(self, timeout: float = 15.0) -> None:
        """Stop the client's process group: SIGTERM, then SIGKILL after `timeout`."""
        if self.process is None:
            return
        if self.process.poll() is None:
            for sig in (signal.SIGTERM, signal.SIGKILL):
                try:
                    os.killpg(self.process.pid, sig)
                except ProcessLookupError:
                    break
                try:
                    self.process.wait(timeout)
                    break
                except subprocess.TimeoutExpired:
                    continue
        self.process = None

    def __enter__(self) -> "TestClient":
        self.start()
        return self

    def __exit__(self, *exc) -> None:
        self.stop()


def account_name_problem(name: str) -> Optional[str]:
    """Why `name` cannot also name a client directory, or None. It is used as one."""
    if not name.strip():
        return "is empty"
    if name.startswith(".") or any(c in name for c in "/\\:") or os.sep in name:
        return "has a dot first, a slash or a colon"
    return None


def read_accounts(path: Path) -> List[Tuple[str, str]]:
    """The accounts of a file of `name:password` lines; blank lines and `#` lines are skipped.

    A file, not the command line, so the passwords stay out of `ps` and the shell history. An
    error names the line, never its text.
    """
    accounts: List[Tuple[str, str]] = []
    for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), start=1):
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        name, sep, password = line.partition(":")
        if not sep or not password:
            raise ClientError(f"{path} line {number}: expected name:password")
        problem = account_name_problem(name)
        if problem:
            raise ClientError(f"{path} line {number}: the account name {problem}")
        accounts.append((name, password))
    if not accounts:
        raise ClientError(f"{path} has no accounts")
    return accounts


def main(argv: Optional[Sequence[str]] = None) -> int:
    ap = argparse.ArgumentParser(
        prog="python3 -m testers.launcher",
        description="Start headless clients on a test shard, wait until each is in the world, "
        "and stop them on Ctrl-C.",
    )
    ap.add_argument("--ip", default="127.0.0.1", help="test shard address (default 127.0.0.1)")
    ap.add_argument("--port", type=int, required=True, help="test shard port")
    ap.add_argument("--accounts", type=Path, required=True, metavar="FILE",
                    help="name:password lines, one client per account")
    ap.add_argument("--uo-directory", default=None,
                    help="UO client data (default: UO_CLIENT_DATA of the launchers)")
    ap.add_argument("--dir", type=Path, default=None,
                    help="where the client directories go (default: a new temporary directory)")
    ap.add_argument("--window", action="store_true", help="clients with a window, not --headless")
    ap.add_argument("--no-build", action="store_true", help="skip building the client first")
    ap.add_argument("--timeout", type=float, default=120.0, help="seconds to enter the world")
    args = ap.parse_args(argv)
    try:
        accounts = read_accounts(args.accounts)
        args.uo_directory = args.uo_directory or default_uo_directory()
    except (OSError, ClientError) as err:
        print(f"error: {err}", file=sys.stderr)
        return 2

    import tempfile

    base = args.dir or Path(tempfile.mkdtemp(prefix="dss-clients-"))
    if not args.no_build:
        print("building the client...", flush=True)
        build_client()
    clients = [
        TestClient(base / name, name, password, shard=(args.ip, args.port),
                   uo_directory=args.uo_directory, window=args.window)
        for name, password in accounts
    ]
    try:
        for client in clients:
            client.start()
            client.wait_in_world(args.timeout)
            print(f"{client.account}: in the world as {client.uo.name} at {client.uo.pos}; "
                  f"files in {client.workdir}", flush=True)
        print("all clients are in the world; Ctrl-C stops them", flush=True)
        while all(client.running() for client in clients):
            time.sleep(1)
        print("a client exited", file=sys.stderr)
        return 1
    except KeyboardInterrupt:
        return 0
    except ClientError as err:
        print(f"error: {err}", file=sys.stderr)
        return 1
    finally:
        for client in clients:
            client.stop()


if __name__ == "__main__":
    sys.exit(main())
