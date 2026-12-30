# SPDX-License-Identifier: AGPL-3.0-or-later
"""The test shard a tester runs on: a dss `uo-server` with a `[test]` table (RFC-0002 §4).

It binds to loopback on a free port, keeps its world in a database inside the tester's directory,
makes the tester's accounts and characters at boot, and is stopped with SIGINT so it saves and
logs out. Afterwards the run is checked from its own op-log with `uo-server --replay-from 0`, and
the saved world can be read with `SavedWorld`.
"""

from __future__ import annotations

import json
import os
import re
import shlex
import signal
import socket
import sqlite3
import subprocess
import threading
import time
from dataclasses import dataclass, field
from pathlib import Path
from typing import Dict, List, Optional, Sequence, Set

READY = "uo-server ready"
STOPPED = "uo-server stopped cleanly"
_ANSI = re.compile(r"\x1b\[[0-9;]*m")
_PORT_LOCK = threading.Lock()
_RECENT_PORTS: Set[int] = set()


class ShardError(RuntimeError):
    pass


@dataclass
class Account:
    name: str
    password: str
    characters: List[str] = field(default_factory=list)


def free_port() -> int:
    with _PORT_LOCK:
        for _ in range(32):
            with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as sock:
                sock.bind(("127.0.0.1", 0))
                port = sock.getsockname()[1]
            if port not in _RECENT_PORTS:
                _RECENT_PORTS.add(port)
                if len(_RECENT_PORTS) > 256:
                    _RECENT_PORTS.clear()
                    _RECENT_PORTS.add(port)
                return port
        with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as sock:
            sock.bind(("127.0.0.1", 0))
            return sock.getsockname()[1]


def toml_string(value: str) -> str:
    return json.dumps(value)  # a JSON string is a valid TOML basic string


def server_command(explicit: Optional[str] = None) -> List[str]:
    """How to run uo-server: `--server`, $DSS_SERVER, or a dss checkout's build
    ($DSS_HOME, else ../dss beside this repository)."""
    raw = explicit or os.environ.get("DSS_SERVER")
    if raw:
        return shlex.split(raw)
    checkout = Path(
        os.environ.get("DSS_HOME") or Path(__file__).resolve().parents[2] / "dss"
    )
    binary = checkout / "target" / "debug" / "uo-server"
    if not binary.is_file():
        raise ShardError(
            f"uo-server not found at {binary}: build it there with `cargo build -p uo-server`, "
            "or pass --server / set DSS_SERVER or DSS_HOME"
        )
    return [str(binary)]


class TestShard:
    """One uo-server process for one tester run."""

    def __init__(
        self,
        workdir: Path,
        accounts: Sequence[Account],
        *,
        server: Sequence[str],
        data_dir: Optional[str] = None,
        extra_config: str = "",
    ):
        self.workdir = Path(workdir).resolve()
        self.accounts = list(accounts)
        self.server = list(server)
        self.data_dir = data_dir
        self.extra_config = extra_config
        self.port = 0
        self.process: Optional[subprocess.Popen] = None

    @property
    def config(self) -> Path:
        return self.workdir / "shard.toml"

    @property
    def db_path(self) -> Path:
        return self.workdir / "world.db"

    @property
    def log(self) -> Path:
        return self.workdir / "shard.log"

    @property
    def address(self):
        return ("127.0.0.1", self.port)

    def write_config(self) -> None:
        lines = [
            'name = "dss test shard"',
            'ip = "127.0.0.1"',
            f"port = {self.port}",
            'db_path = "world.db"',
        ]
        if self.data_dir:
            lines.append(f"data_dir = {toml_string(self.data_dir)}")
        if self.extra_config.strip():
            lines += ["", self.extra_config.strip()]
        lines += ["", "[test]"]
        for account in self.accounts:
            characters = ", ".join(toml_string(name) for name in account.characters)
            lines += [
                "[[test.accounts]]",
                f"name = {toml_string(account.name)}",
                f"password = {toml_string(account.password)}",
                f"characters = [{characters}]",
            ]
        self.config.write_text("\n".join(lines) + "\n", encoding="utf-8")

    def log_text(self) -> str:
        try:
            return _ANSI.sub("", self.log.read_text(encoding="utf-8", errors="replace"))
        except OSError:
            return ""

    def refusal(self, account: str) -> Optional[str]:
        """The shard's reason for refusing this account's login, from its log, or None."""
        found = re.search(rf"rejected (.*?) session=.*\busername={re.escape(account)}(?!\S)",
                          self.log_text())
        return found and found.group(1)

    def tail(self, lines: int = 15) -> str:
        return "\n".join(self.log_text().splitlines()[-lines:]) or "(no output)"

    def start(self, timeout: float = 60.0) -> None:
        """Boot the shard and wait until it listens."""
        self.workdir.mkdir(parents=True, exist_ok=True)
        if self.db_path.exists():
            raise ShardError(f"{self.db_path} exists; a test shard starts on a fresh database")
        self.port = free_port()
        self.write_config()
        with open(self.log, "wb") as out:
            self.process = subprocess.Popen(
                self.server + ["--config", str(self.config)],
                cwd=self.workdir,
                stdin=subprocess.DEVNULL,
                stdout=out,
                stderr=subprocess.STDOUT,
                start_new_session=True,
            )
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            if READY in self.log_text():
                return
            if self.process.poll() is not None:
                raise ShardError("the test shard did not boot:\n" + self.tail())
            time.sleep(0.1)
        self.kill()
        raise ShardError(f"the test shard was not ready after {timeout:.0f} s:\n" + self.tail())

    def stop(self, timeout: float = 30.0) -> None:
        """Stop with SIGINT, as Ctrl-C does, so the shard logs everyone out and saves."""
        if self.process is None:
            return
        process, self.process = self.process, None
        if process.poll() is None:
            try:
                os.killpg(process.pid, signal.SIGINT)
                process.wait(timeout)
            except ProcessLookupError:
                pass
            except subprocess.TimeoutExpired:
                os.killpg(process.pid, signal.SIGKILL)
                process.wait()
                raise ShardError(f"the test shard did not stop within {timeout:.0f} s")
        if process.returncode != 0 or STOPPED not in self.log_text():
            raise ShardError(
                f"the test shard did not stop cleanly (exit {process.returncode}):\n" + self.tail()
            )

    def kill(self) -> None:
        if self.process is not None and self.process.poll() is None:
            try:
                os.killpg(self.process.pid, signal.SIGKILL)
            except ProcessLookupError:
                pass
            self.process.wait()
        self.process = None

    def replay(self, timeout: float = 300.0) -> subprocess.CompletedProcess:
        """Replay the whole run from the boot checkpoint (RFC-0008 invariants 1 and 2)."""
        return subprocess.run(
            self.server + ["--config", str(self.config), "--replay-from", "0"],
            cwd=self.workdir,
            stdin=subprocess.DEVNULL,
            stdout=subprocess.PIPE,
            stderr=subprocess.STDOUT,
            text=True,
            timeout=timeout,
        )

    def saved_world(self) -> "SavedWorld":
        return SavedWorld(self.db_path)


class SavedWorld:
    """The world the shard saved on shutdown, read from its database (entities as components)."""

    def __init__(self, db_path: Path):
        self.db_path = Path(db_path)

    def _connect(self) -> sqlite3.Connection:
        return sqlite3.connect(f"file:{self.db_path}?mode=ro", uri=True)

    def entities(self) -> Dict[int, Dict[str, dict]]:
        """Every saved entity: serial -> {component type -> its data}."""
        out: Dict[int, Dict[str, dict]] = {}
        with self._connect() as conn:
            for serial, kind, data in conn.execute(
                "SELECT serial, component_type, data_json FROM components ORDER BY serial"
            ):
                out.setdefault(serial, {})[kind] = json.loads(data)
        return out

    def related(self, serial: int, relation: str) -> Optional[int]:
        """The entity `serial` is tied to by `relation` ("ContainedIn", "EquippedBy"), or None."""
        with self._connect() as conn:
            row = conn.execute(
                "SELECT object_key FROM relations WHERE subject_serial = ? AND relation = ?",
                (serial, relation),
            ).fetchone()
        kind, _, key = row[0].partition(":") if row else ("", "", "")
        return int(key, 16) if kind == "serial" else None

    def mobile(self, name: str) -> Optional[Dict[str, dict]]:
        """The components of the mobile with this name, or None."""
        for components in self.entities().values():
            if components.get("Name", {}).get("name") == name and "Position" in components:
                return components
        return None

    def position(self, name: str):
        mobile = self.mobile(name)
        if mobile is None:
            return None
        pos = mobile["Position"]
        return (pos["x"], pos["y"], pos["z"])
