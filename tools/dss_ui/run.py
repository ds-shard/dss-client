#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""See and try the client's own windows (godot/GUO/src/Dss/Ui/) without a hand on the mouse.

    python3 tools/dss_ui/run.py cards --page bolsa --scale 1,2     # drawn with sample data and checked, no shard
    python3 tools/dss_ui/run.py cards --watch                      # again after every change to the source
    python3 tools/dss_ui/run.py play --page bolsa --scale 1,2      # in the world of a throwaway shard
    python3 tools/dss_ui/run.py check                              # scripts/check.sh, when it is its turn

Pictures and logs go to $DSS_UI_RUNS, else ~/.cache/dss-ui/<checkout>; the last lines say where.
README.md has the settings and how a scene is written. Several checkouts may run this at once: heavy
work waits for its turn (at most 3 builds and 2 plays on the machine).
"""

from __future__ import annotations

import argparse
import contextlib
import fcntl
import importlib.util
import os
import re
import shlex
import shutil
import signal
import subprocess
import sys
import threading
import time
import traceback
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.dont_write_bytecode = True
sys.path[:0] = [str(ROOT), str(ROOT / "cli"), str(ROOT / "tools" / "dss_ui")]

from testers import launcher  # noqa: E402
from testers.shard import Account, TestShard, free_port, server_command  # noqa: E402
from ui import Failure, Mcp, Ui  # noqa: E402

PROJECT = ROOT / "godot" / "GUO"
SOURCES = (PROJECT / "src" / "Dss", PROJECT / "src" / "Input" / "Touch")
CACHE = Path(os.environ.get("XDG_CACHE_HOME") or Path.home() / ".cache") / "dss-ui"
TURNS = {"build": 3, "play": 2}
PASSWORD = "pw12345"
NAMES = {"1": "Joana", "2": "Marta"}
OTHER = "outra"  # the account of a scene's second player
# A gamepad on this machine reaches every client that runs, on a virtual screen too: it walks the character
# and presses buttons in the middle of a scene. SDL, which reads it for Godot, is told to know none but this.
os.environ["SDL_GAMECONTROLLER_IGNORE_DEVICES_EXCEPT"] = "0x0001/0x0001"
BAD = re.compile(r"Unhandled|Exception|SCRIPT ERROR|USER ERROR|^ERROR:|\] FAILED")
# What the engine says of a virtual screen, whatever the client does,
# and of a client that is ended from outside.
HARMLESS = re.compile(r"XRandR|XInput|V-Sync|AudioDriver|cursor|Unreferenced static string|leaked at exit|in use exist at exit")
_start = time.time()


def say(*what: object) -> None:
    print(f"{time.time() - _start:6.1f}s", *what, flush=True)


@contextlib.contextmanager
def turn(kind: str):
    """Waits for one of the few places there are for heavy work on this machine."""
    CACHE.mkdir(parents=True, exist_ok=True)
    waited = False
    while True:
        for number in range(TURNS[kind]):
            place = open(CACHE / f"{kind}.{number}.lock", "w")
            try:
                fcntl.flock(place, fcntl.LOCK_EX | fcntl.LOCK_NB)
            except OSError:
                place.close()
                continue
            if waited:
                say(f"{kind}: my turn")
            try:
                yield
            finally:
                place.close()
            return
        if not waited:
            say(f"{kind}: all {TURNS[kind]} places are taken, waiting")
            waited = True
        time.sleep(1)


@contextlib.contextmanager
def screen():
    """The number of a virtual screen nobody else has. xvfb-run -a looks for one by itself, but two that
    look at once find the same."""
    CACHE.mkdir(parents=True, exist_ok=True)
    for number in range(170, 240):
        held = open(CACHE / f"screen.{number}.lock", "w")
        try:
            fcntl.flock(held, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError:
            held.close()
            continue
        if Path(f"/tmp/.X{number}-lock").exists():
            held.close()
            continue
        try:
            yield number
        finally:
            held.close()
        return
    raise Failure("no virtual screen is free")


def size_at(options: argparse.Namespace, scale: str) -> str:
    """The screen for a scale: a small one at 1, and at 2 the smallest where somebody would ask for that."""
    return options.size or ("1280x720" if float(scale) < 1.5 else "1920x1080")


def tool(variable: str, *names: str) -> str:
    """A program: the one the environment names, else the first that is on PATH."""
    asked = os.environ.get(variable)
    found = asked or next(filter(None, map(shutil.which, names)), None)
    if not found:
        sys.exit(f"{names[0]} not found: put it on PATH or set {variable}")
    return found


def godot() -> str:
    try:
        return launcher.godot()
    except launcher.ClientError:
        return tool("DSS_GODOT", "godot4-mono", "godot-mono", "godot4")


def environment() -> dict[str, str]:
    env = dict(os.environ)
    env.pop("WAYLAND_DISPLAY", None)  # the virtual screen is X11, and the player's own must not be touched
    dotnet = shutil.which("dotnet")
    if "DOTNET_ROOT" not in env and dotnet:
        # On NixOS the program on PATH is a wrapper; the SDK is where it says it is.
        listed = subprocess.run([dotnet, "--list-sdks"], capture_output=True, text=True).stdout
        if place := re.search(r"\[(.+)/sdk\]", listed):
            env["DOTNET_ROOT"] = place[1]
    if "FONTCONFIG_FILE" not in env and Path("/etc/fonts/fonts.conf").exists():
        env["FONTCONFIG_FILE"] = "/etc/fonts/fonts.conf"
    return env


def data() -> str:
    found = os.environ.get("UO_CLIENT_DATA") or launcher.default_uo_directory()
    if not found or not Path(found).is_dir():
        sys.exit("client data not found: set UO_CLIENT_DATA to your Ultima Online folder")
    return found


def build() -> bool:
    if not (ROOT / "sources/ClassicUO/external/cuoapi/cuoapi.dll").is_file():
        sys.exit("ClassicUO is missing from sources/ClassicUO: run launchers/pipeline/00_bootstrap.sh, "
                 "or link the folder of another checkout there")
    with turn("build"):
        say("build")
        done = subprocess.run(["dotnet", "build", str(PROJECT / "GUO.csproj"), "-c", "Debug", "--nologo", "-v", "quiet"],
                              stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, env=environment())
        if done.returncode:
            errors = sorted({line.strip() for line in done.stdout.splitlines() if ": error " in line})
            print("\n".join(errors[:40]) or done.stdout[-4000:])
            return False
        if not (PROJECT / ".godot" / "imported").is_dir():
            say("first import of the project")
            subprocess.run([godot(), "--headless", "--path", str(PROJECT), "--import"], env=environment(),
                           stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=300)
    say("built")
    return True


def client(number: int, size: str, *arguments: str) -> list[str]:
    """The client on a virtual screen of its own."""
    wide, high = size.split("x")
    return [tool("DSS_XVFB_RUN", "xvfb-run"), "-n", str(number), "-s", f"-screen 0 {wide}x{high}x24", godot(),
            "--display-driver", "x11", "--rendering-driver", "opengl3", "--audio-driver", "Dummy", "--path", str(PROJECT),
            "--resolution", size, "--", "--client-data", data(), "--scratch-profile", "--no-splash", "--window-size", size, *arguments]


def end(process: subprocess.Popen) -> None:
    """Ends a client we started, with its virtual screen."""
    with contextlib.suppress(ProcessLookupError):
        os.killpg(process.pid, signal.SIGTERM)
    try:
        process.wait(10)
    except subprocess.TimeoutExpired:
        with contextlib.suppress(ProcessLookupError):
            os.killpg(process.pid, signal.SIGKILL)


def faults(log: Path) -> list[str]:
    if not log.exists():
        return ["no log"]
    lines = log.read_text(errors="replace").splitlines()
    return [line for line in lines if BAD.search(line) and not HARMLESS.search(line)]


def fresh(place: Path) -> Path:
    """An empty folder for a run of ours; what a run of ours left there goes."""
    if place.exists():
        if not (place / ".dss-ui").exists():
            sys.exit(f"{place} was not made by this tool, so it is left alone: pass another --out")
        shutil.rmtree(place)
    place.mkdir(parents=True)
    (place / ".dss-ui").touch()
    return place


# --- cards ---------------------------------------------------------------------------------------------


def cards(options: argparse.Namespace) -> bool:
    out = fresh(options.out / "cards")
    log = out / "client.log"
    sizes = [size_at(options, scale) for scale in options.scale.split(",")]
    largest = max(sizes, key=lambda size: int(size.split("x")[0]))  # the card "janelas" is of the whole screen
    say("drawing")
    with open(log, "wb") as said, screen() as number:
        command = client(number, largest, f"--dss-cards={out}", f"--dss-pages={options.page}", f"--dss-scales={options.scale}",
                         f"--dss-sizes={','.join(sizes)}", *shlex.split(options.args))
        process = subprocess.Popen(command, cwd=out, env=dict(environment(), XDG_DATA_HOME=str(out / "data")),
                                   stdin=subprocess.DEVNULL, stdout=said, stderr=subprocess.STDOUT, start_new_session=True)
        try:
            process.wait(120)
        except subprocess.TimeoutExpired:
            say("the client did not end in time")
        finally:
            end(process)
    shutil.rmtree(out / "data", ignore_errors=True)
    for line in log.read_text(errors="replace").splitlines():
        if "[cards]" in line:
            print("  ", line)
    bad = faults(log)
    for line in bad[:20]:
        print("   LOG:", line)
    return process.returncode == 0 and not bad


def stamp() -> float:
    return max((f.stat().st_mtime for folder in SOURCES for f in folder.rglob("*") if f.is_file() and f.suffix != ".uid"), default=0)


def watch(options: argparse.Namespace) -> bool:
    say("watching the source; Ctrl+C ends it")
    last = 0.0
    with contextlib.suppress(KeyboardInterrupt):
        while True:
            if (now := stamp()) != last:
                last = now
                if build():
                    cards(options)
                say(f"ready: {options.out / 'cards'}")
            time.sleep(0.5)
    return True


# --- play ----------------------------------------------------------------------------------------------


def scene(name: str):
    """The scene of a page, tools/dss_ui/scenes/<name>.py with a function play(ui), or None."""
    path = ROOT / "tools" / "dss_ui" / "scenes" / f"{name}.py"
    if not path.exists():
        return None
    spec = importlib.util.spec_from_file_location(f"scene_{name}", path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def one(options: argparse.Namespace, out: Path, page: str, scale: str, problems: list[str]) -> None:
    """One client at one scale, on a shard of its own: a shard lets one in at a time, and what a scene does
    to its world is nothing to the others."""
    who = f"{page}@{scale}"
    home = out / who
    home.mkdir()
    account = Account(f"ui{scale.replace('.', '')}", PASSWORD, [NAMES.get(scale, "Teste")])
    partner = getattr(scene(page), "PARTNER", None)
    accounts = [account] + ([Account(OTHER, PASSWORD, [partner])] if partner else [])
    shard = TestShard(home / "shard", accounts, server=server_command(options.server), data_dir=data(),
                      extra_config=getattr(scene(page), "SHARD", ""))
    try:
        shard.start()
        with screen() as number:
            act(options, shard, account.name, out, page, scale, problems, number)
    except Exception as error:
        problems.append(f"{who}: {error}")
    finally:
        shard.kill()


def act(options: argparse.Namespace, shard: TestShard, account: str, out: Path, page: str, scale: str, problems: list[str], number: int) -> None:
    """Into the world, the page by its key and by its tab, its scene, and out."""
    who = f"{page}@{scale}"
    home = out / who
    settings = home / "data/godot/app_userdata/GUO"
    settings.mkdir(parents=True)
    (settings / "settings.json").write_text('{"screen_scale": %s}' % scale)
    # A scene finds every page in the panel; the map has a window of its own from the start.
    (settings / "painel.json").write_text('{"janela.mapa.solta": "0"}')
    port, token = free_port(), os.urandom(24).hex()
    env = dict(environment(), GUO_MCP_PORT=str(port), GUO_MCP_TOKEN=token, XDG_DATA_HOME=str(home / "data"),
               UO_SHARD_OWNER=account, UO_SHARD_OWNER_PASSWORD=PASSWORD)
    files = [f"--{name}={home / kept}" for name, kept in
             (("cmdfile", "cuocmd"), ("logfile", "cuolog"), ("statefile", "cuostate.json"), ("worldfile", "cuoworld.json"))]
    panel = "--no-panel" if options.classic else "--panel"
    command = client(number, size_at(options, scale), "--agent", panel, "--shard-windows", *files, "--host", "127.0.0.1", "--port", str(shard.port),
                     "--account", account, "--autologin", *shlex.split(options.args))
    log = home / "client.log"
    said = open(log, "wb")
    process = subprocess.Popen(command, cwd=home, env=env, stdin=subprocess.DEVNULL, stdout=said, stderr=subprocess.STDOUT, start_new_session=True)
    ui = other = None
    try:
        ui = Ui(Mcp(port, token), out, who, float(scale), lambda *what: say(who, *what), home)
        ui.enter(process)
        module = scene(page)
        if getattr(module, "PARTNER", None):
            other = launcher.TestClient(home / "outra", OTHER, PASSWORD, shard=("127.0.0.1", shard.port), uo_directory=data())
            other.start()
            other.wait_in_world()
            ui.partner = other.uo
            say(who, f"{module.PARTNER} is in the world too")
        if not options.classic and getattr(module, "PAGE", True):
            ui.manners(page)
        if module:
            module.play(ui)
        else:
            say(who, f"no scene: tools/dss_ui/scenes/{page}.py")
    except Exception as error:  # one client's trouble must not hide the other's
        problems.append(f"{who}: {error}" if isinstance(error, Failure) else f"{who}: {traceback.format_exc()}")
        with contextlib.suppress(Exception):
            ui and ui.shot("falhou")
    finally:
        if other:
            other.stop()
            shutil.rmtree(home / "outra" / "data", ignore_errors=True)
        end(process)
        said.close()
        problems += [f"{who}: log: {line}" for line in faults(log)[:20]]
        shutil.rmtree(home / "data", ignore_errors=True)  # a copy of the maps, large


def play(options: argparse.Namespace) -> bool:
    out = fresh(options.out / ("play-classico" if options.classic else "play"))
    problems: list[str] = []
    scales = options.scale.split(",")
    with turn("play"):
        for page in options.page.split(","):
            clients = [threading.Thread(target=one, args=(options, out, page, scale, problems)) for scale in scales]
            for thread in clients:
                thread.start()
            for thread in clients:
                thread.join()
    for problem in problems:
        print("   PROBLEM:", problem)
    return not problems


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0], formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("what", choices=("cards", "play", "build", "check"))
    parser.add_argument("--page", default="", help="one name or several with commas: personagem, bolsa, skills, diario, grupo, mapa, "
                        "labirinto, opcoes; for cards also pecas, recipiente, loja, troca, busca, barra, foco, quebrada")
    parser.add_argument("--scale", default="1,2", help="the interface's scales, with commas (default 1,2)")
    parser.add_argument("--size", help="the screen, in its own pixels (default 1280x720, and 1920x1080 from scale 1.5 on)")
    parser.add_argument("--out", type=Path, default=Path(os.environ.get("DSS_UI_RUNS") or CACHE / ROOT.name))
    parser.add_argument("--no-build", action="store_true", help="the client is built already")
    parser.add_argument("--watch", action="store_true", help="cards: draw again after every change to the source")
    parser.add_argument("--classic", action="store_true", help="play: with --no-panel, to see the client's own windows still open")
    parser.add_argument("--server", help="play: how to run uo-server (else $DSS_SERVER, or a dss checkout beside this one)")
    parser.add_argument("--args", default="", help="more arguments for the client, such as --args=--font=classic")
    options = parser.parse_args()
    options.out = options.out.resolve()
    if options.what == "play" and not options.page:
        parser.error("play needs --page")
    if options.what == "check":
        with turn("build"):
            say("scripts/check.sh")
            return subprocess.run([str(ROOT / "scripts/check.sh")], cwd=ROOT, env=environment()).returncode
    if options.watch:
        return 0 if watch(options) else 1
    if not options.no_build and not build():
        return 1
    if options.what == "build":
        return 0
    good = cards(options) if options.what == "cards" else play(options)
    out = options.out / ("cards" if options.what == "cards" else "play-classico" if options.classic else "play")
    for picture in sorted(out.glob("*.png")):
        print("  ", picture)
    say("OK" if good else "FAILED")
    return 0 if good else 1


if __name__ == "__main__":
    sys.exit(main())
