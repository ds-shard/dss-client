# SPDX-License-Identifier: AGPL-3.0-or-later
"""What a scene of tools/dss_ui has in its hands: the player's keys and pointer, and what is on the screen."""

from __future__ import annotations

import base64
import json
import socket
import time
from dataclasses import dataclass
from pathlib import Path
from typing import Callable, Iterator, Optional

# The key that goes to each page (godot/GUO/src/Dss/Keys/KeyMap.cs) and the name on its tab.
PAGES = {
    "personagem": ("C", "Personagem"), "bolsa": ("I", "Bolsa"), "skills": ("K", "Skills"), "diario": ("J", "Diário"),
    "grupo": ("P", "Grupo"), "mapa": ("M", "Mapa"), "labirinto": ("V", "Labirinto"), "opcoes": ("O", "Opções"),
}


class Failure(Exception):
    """Something the player would see go wrong."""


@dataclass(frozen=True)
class Thing:
    """A control on the screen, in the screen's own pixels."""

    kind: str
    text: str
    x: float
    y: float
    width: float
    height: float
    ours: bool  # in a window of ours, and not one of the client's
    raw: dict

    @property
    def middle(self) -> tuple[int, int]:
        return int(self.x + self.width / 2), int(self.y + self.height / 2)


class Mcp:
    """GUO's own remote control (godot/GUO/src/Automation/McpHost.cs): a line of JSON each way."""

    def __init__(self, port: int, token: str, within: float = 60):
        end = time.time() + within
        while True:
            try:
                self._socket = socket.create_connection(("127.0.0.1", port), 2)
                break
            except OSError:
                if time.time() > end:
                    raise Failure("the client did not start") from None
                time.sleep(0.3)
        self._socket.settimeout(60)
        self._file = self._socket.makefile("rwb")
        self._count = 0
        self._file.write(token.encode() + b"\n")
        self._file.flush()
        self._ask("initialize", {})

    def _ask(self, method: str, params: dict) -> dict:
        self._count += 1
        self._file.write(json.dumps({"jsonrpc": "2.0", "id": self._count, "method": method, "params": params}).encode() + b"\n")
        self._file.flush()
        line = self._file.readline()
        if not line:
            raise Failure("the client went away")
        return json.loads(line)

    def call(self, name: str, **arguments) -> list[dict]:
        answer = self._ask("tools/call", {"name": name, "arguments": arguments})
        result = answer.get("result") or {}
        content = result.get("content", [])
        if "error" in answer or result.get("isError"):
            raise Failure(f"{name} {arguments}: {answer.get('error') or content}")
        return content

    def text(self, name: str, **arguments) -> str:
        return " ".join(part.get("text", "") for part in self.call(name, **arguments))


class Ui:
    def __init__(self, mcp: Mcp, out: Path, who: str, scale: float, log: Callable, home: Path):
        self.mcp, self.out, self.who, self.scale, self.log, self.home = mcp, out, who, scale, log, home
        self.partner = None  # the second player's client (cli/uo), in a scene that names one with PARTNER
        self._shots = 0

    # --- the player's hands ---------------------------------------------------------------------------

    def wait(self, frames: int = 8) -> None:
        self.mcp.call("guo_wait", frames=frames)

    def key(self, name: str, wait: int = 10, **held: bool) -> None:
        """Presses a key, named as Godot does: "I", "Enter", "Pageup". Held: shift, ctrl, alt=True."""
        for pressed in (True, False):
            self.mcp.call("guo_input", kind="key", key=name, pressed=pressed, **held)
        self.wait(wait)

    def type(self, text: str, wait: int = 6) -> None:
        self.mcp.call("guo_input", kind="text", text=text)
        self.wait(wait)

    def point(self, at, wait: int = 4) -> None:
        x, y = self._at(at)
        self.mcp.call("guo_input", kind="motion", x=x, y=y)
        self.wait(wait)

    def click(self, at, button: str = "Left", clicks: int = 1, wait: int = 10) -> None:
        """Clicks a thing, the text on one, or a place (x, y) in the screen's pixels."""
        x, y = self._at(at)
        self.mcp.call("guo_input", kind="motion", x=x, y=y)
        self.mcp.call("guo_input", kind="click", x=x, y=y, button=button, clicks=clicks)
        self.wait(wait)

    def drag(self, start, to, wait: int = 14) -> None:
        """Takes a thing with the left button and lets go of it at another."""
        (x, y), (tx, ty) = self._at(start), self._at(to)
        self.mcp.call("guo_input", kind="motion", x=x, y=y)
        self.mcp.call("guo_input", kind="button", x=x, y=y, button="Left", pressed=True)
        for part in (0.1, 0.5, 1.0):
            self.mcp.call("guo_input", kind="motion", x=int(x + (tx - x) * part), y=int(y + (ty - y) * part))
            self.wait(3)
        self.mcp.call("guo_input", kind="button", x=tx, y=ty, button="Left", pressed=False)
        self.wait(wait)

    def _at(self, at) -> tuple[int, int]:
        if isinstance(at, str):
            at = self.find(at)
        return at.middle if isinstance(at, Thing) else (int(at[0]), int(at[1]))

    # --- the player's eyes ------------------------------------------------------------------------------

    def things(self) -> list[Thing]:
        """All that is on the screen. What is in a window of ours is told from the window's corner, and moved to the screen's here."""
        found: list[Thing] = []
        inside: Optional[list[dict]] = None

        def add(raw: dict, dx: float, dy: float, ours: bool) -> None:
            found.append(Thing(raw["type"], (raw.get("text") or "").strip(), raw["x"] + dx, raw["y"] + dy, raw["width"], raw["height"], ours, raw))

        for raw in json.loads(self.mcp.text("guo_ui"))["controls"]:
            name = raw.get("name") or ""
            if name.startswith("DssPaneRoot"):
                inside = []
            if name.startswith("DssPanePicture") and inside is not None:
                for held in inside:
                    add(held, raw["x"], raw["y"], True)
                inside = None
            elif inside is not None:
                inside.append(raw)
            else:
                add(raw, 0, 0, False)
        return found

    def all(self, text: str, ours: bool = True) -> Iterator[Thing]:
        """The things that say a text: whole first, then as a part. Those of our windows, unless told otherwise."""
        here = [thing for thing in self.things() if thing.ours or not ours]
        yield from (thing for thing in here if thing.text == text)
        yield from (thing for thing in here if text in thing.text and thing.text != text)

    def sees(self, text: str, ours: bool = True) -> bool:
        return next(self.all(text, ours), None) is not None

    def find(self, text: str, ours: bool = True, within: float = 4) -> Thing:
        """The thing that says a text, waiting for it a little: much comes from the shard."""
        end = time.time() + within
        while True:
            thing = next(self.all(text, ours), None)
            if thing is not None:
                return thing
            if time.time() > end:
                said = sorted({thing.text for thing in self.things() if thing.text and (thing.ours or not ours)})
                raise Failure(f"nothing on the screen says {text!r}; there is {said[:60]}")
            self.wait(6)

    def gone(self, text: str, within: float = 4) -> None:
        end = time.time() + within
        while self.sees(text):
            if time.time() > end:
                raise Failure(f"{text!r} is still on the screen")
            self.wait(6)

    def state(self) -> dict:
        """What the client knows (guo_state): the player, who is near, the last journal lines."""
        return json.loads(self.mcp.text("guo_state"))

    def shot(self, name: str) -> Path:
        """A picture of the screen, numbered in the order of the scene."""
        self._shots += 1
        path = self.out / f"{self.who}-{self._shots:02}-{name}.png"
        for part in self.mcp.call("guo_screenshot"):
            if part.get("type") == "image":
                path.write_bytes(base64.b64decode(part["data"]))
        self.log("shot", path.name)
        return path

    # --- setting the scene ------------------------------------------------------------------------------

    def command(self, line: str) -> str:
        """A command of the agent (docs/dss/playing.md), such as "walk n". For setting the scene only: what is being tested is done by hand."""
        return self.mcp.text("dss_command", line=line, timeout=8)

    def enter(self, process, within: float = 60) -> None:
        end = time.time() + within
        kept = self.home / "cuolog"
        while not (kept.exists() and "Entered the world" in kept.read_text(errors="replace")):
            if process.poll() is not None:
                raise Failure("the client ended before it was in the world")
            if time.time() > end:
                raise Failure("not in the world in time")
            time.sleep(0.3)
        self.log("in the world")
        # The client asks for the windows of a new arrival by itself; the panel stays shut for those.
        self.wait(180)
        if self.page() is not None:
            raise Failure("the panel opened by itself on the way in")

    # --- the panel -----------------------------------------------------------------------------------------

    def page(self) -> Optional[str]:
        """The page the panel shows, or None when it is shut: the only one whose name is on the page as well as on its tab."""
        names = [thing.text for thing in self.things() if thing.ours and thing.text in {name for _, name in PAGES.values()}]
        return next((name for name in names if names.count(name) > 1), None)

    def expect(self, page: Optional[str]) -> None:
        for _ in range(20):
            if self.page() == page:
                return
            self.wait(4)
        raise Failure(f"the panel shows {self.page()!r} and not {page!r}")

    def open(self, page: str) -> None:
        """Goes to a page by its tab, wherever the panel is."""
        name = PAGES[page][1]
        if self.page() is None:
            self.key("Tab", ctrl=True)
        if self.page() != name:
            self.click(name)
        self.expect(name)

    def manners(self, page: str) -> None:
        """What every page must do: its key, Escape, the next page and back, its tab. It leaves the page open."""
        if page not in PAGES:
            return
        key, name = PAGES[page]
        self.key(key)
        self.wait(20)
        if self.page() is None:
            # A page still to be made leaves its key to the client's own window.
            self.shot("tecla")
            self.key("Escape")
        else:
            self.expect(name)
            self.shot("tecla")
            self.key("Escape")
            self.expect(None)
        self.open(page)
        self.key("Tab", ctrl=True)
        if self.page() in (None, name):
            raise Failure("Ctrl+Tab did not go to the next page")
        self.key("Tab", ctrl=True, shift=True)
        self.expect(name)
        self.shot("aba")
