# SPDX-License-Identifier: AGPL-3.0-or-later
"""What a tester is on disk, and what its script gets (RFC-0002 §2).

A tester is a folder with two files:

    tester.toml   what it covers and the world it needs
    test.py       what the players do, and the checks

tester.toml:

    name = "speak"                      # unique; the folder name by default
    tags = ["core"]                     # `core` always runs; `example` only when asked for
    rfcs = ["RFC-0012"]                 # dss RFCs it covers
    paths = ["dss:crates/uo-world/src/speech.rs"]   # what it watches (RFC-0002 §5)
    timeout = 180                       # seconds for the whole script

    [[clients]]                         # one headless client per table
    account = "tester1"
    password = "tester1"
    character = "Tester One"            # made at boot by the test shard, or, with
    create = true                       # this, by the client, as a new player does

    [shard]
    config = '''                        # optional TOML added to the test shard's config
    [[creatures]]
    ...
    '''

test.py defines `run(t)`, called once every client is in the world, and may define
`check_saved(t, world)`, called after the shard has stopped and saved, with its `SavedWorld`.
Both check with `t.check(...)` and wait with `t.wait_until(...)`: waits are bounded and about
outcomes, never exact ticks (RFC-0002 §3). The tester's `timeout` bounds every `wait_until`, and a
loop without waits calls `t.in_time(...)`; the runner does not interrupt a script. Any exception
fails the tester with its message.
"""

from __future__ import annotations

import importlib.util
import time
import tomllib
from dataclasses import dataclass, field
from pathlib import Path
from types import ModuleType
from typing import Callable, Dict, List, Optional

from .shard import Account


class TesterFailure(AssertionError):
    """A check that did not hold. Its message is the verdict's reason."""


@dataclass
class ClientSpec:
    account: str
    password: str
    character: str
    env: Dict[str, str] = field(default_factory=dict)
    create: bool = False  # the client makes the character, as a new player does; the shard has none


@dataclass
class Tester:
    folder: Path
    name: str
    tags: List[str]
    rfcs: List[str]
    paths: List[str]
    timeout: float
    clients: List[ClientSpec]
    shard_config: str = ""
    _module: Optional[ModuleType] = field(default=None, repr=False)

    @classmethod
    def load(cls, folder: Path) -> "Tester":
        folder = Path(folder)
        with open(folder / "tester.toml", "rb") as handle:
            raw = tomllib.load(handle)
        known = {"name", "tags", "rfcs", "paths", "timeout", "clients", "shard"}
        unknown = set(raw) - known
        if unknown:
            raise ValueError(f"{folder}/tester.toml: unknown keys {sorted(unknown)}")
        clients = [
            ClientSpec(
                c["account"],
                c["password"],
                c["character"],
                {str(k): str(v) for k, v in c.get("env", {}).items()},
                bool(c.get("create", False)),
            )
            for c in raw.get("clients", [])
        ]
        if not clients:
            raise ValueError(f"{folder}/tester.toml: a tester needs at least one [[clients]]")
        if len({c.account for c in clients}) != len(clients):
            raise ValueError(f"{folder}/tester.toml: two clients share an account")
        if not (folder / "test.py").is_file():
            raise ValueError(f"{folder}: no test.py")
        return cls(
            folder=folder,
            name=raw.get("name", folder.name),
            tags=list(raw.get("tags", [])),
            rfcs=list(raw.get("rfcs", [])),
            paths=list(raw.get("paths", [])),
            timeout=float(raw.get("timeout", 180)),
            clients=clients,
            shard_config=raw.get("shard", {}).get("config", ""),
        )

    @property
    def module(self) -> ModuleType:
        if self._module is None:
            spec = importlib.util.spec_from_file_location(
                f"testers.loaded.{self.name}", self.folder / "test.py"
            )
            module = importlib.util.module_from_spec(spec)
            spec.loader.exec_module(module)
            if not callable(getattr(module, "run", None)):
                raise ValueError(f"{self.folder}/test.py defines no run(t)")
            self._module = module
        return self._module

    def accounts(self) -> List[Account]:
        return [Account(c.account, c.password, [] if c.create else [c.character])
                for c in self.clients]


class Context:
    """What `run(t)` and `check_saved(t, world)` are given."""

    def __init__(self, tester: Tester, clients: Dict[str, object], shard, deadline: float):
        self.tester = tester
        self.clients = clients  # account -> TestClient
        self.shard = shard
        self.deadline = deadline
        self.notes: List[str] = []

    def client(self, account: Optional[str] = None):
        """The TestClient of this account, or the first one."""
        if account is None:
            return next(iter(self.clients.values()))
        return self.clients[account]

    def spec(self, account: Optional[str] = None) -> ClientSpec:
        if account is None:
            return self.tester.clients[0]
        return next(c for c in self.tester.clients if c.account == account)

    def check(self, condition: bool, message: str) -> None:
        if not condition:
            raise TesterFailure(message)

    def note(self, message: str) -> None:
        """A line for the verdict, whatever the outcome."""
        self.notes.append(message)

    def in_time(self, what: str) -> None:
        """Fail when the tester's own timeout has passed; call it in a loop that does no waits."""
        if time.monotonic() >= self.deadline:
            raise TesterFailure(f"{what} ran past the tester's timeout of {self.tester.timeout:.0f} s")

    def wait_until(
        self, predicate: Callable[[], object], timeout: float, what: str, poll: float = 0.1
    ):
        """Wait at most `timeout` seconds (and never past the tester's own timeout) for
        `predicate` to return something truthy, and return it. Fails with `what` otherwise."""
        end = min(time.monotonic() + timeout, self.deadline)
        while True:
            value = predicate()
            if value:
                return value
            if time.monotonic() >= end:
                raise TesterFailure(f"{what} (waited {timeout:.0f} s)")
            time.sleep(poll)
