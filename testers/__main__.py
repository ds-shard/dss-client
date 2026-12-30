# SPDX-License-Identifier: AGPL-3.0-or-later
"""python3 -m testers [names...] [--tag core] - run testers on test shards. See README.md."""

from __future__ import annotations

import argparse
import sys
import tempfile
import time
from pathlib import Path

from .launcher import ClientError, build_client, default_uo_directory
from .runner import RunOptions, discover, run_all, select
from .shard import ShardError, server_command
from .stand_in import make


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(
        prog="python3 -m testers",
        description="Run game testers, each on its own test shard with headless clients, "
        "and print one verdict per tester.",
    )
    ap.add_argument("names", nargs="*", help="testers to run (default: all but `example`)")
    ap.add_argument("--tag", action="append", default=[], help="run the testers with this tag")
    ap.add_argument("--list", action="store_true", help="list the testers and exit")
    ap.add_argument("--server", help="command that runs uo-server (default: $DSS_SERVER, "
                    "or target/debug/uo-server of $DSS_HOME or ../dss)")
    ap.add_argument("--uo-directory", default=None,
                    help="UO client data for the clients (default: UO_CLIENT_DATA of the launchers)")
    ap.add_argument("--stand-in", action="store_true",
                    help="play on client data made for this run, with nothing of EA's "
                    "(testers/stand_in.py), in place of an install of the game")
    ap.add_argument("--no-maps", action="store_true",
                    help="with --stand-in: an install with no map files (#183)")
    ap.add_argument("--flat", action="store_true",
                    help="run the shard on a flat world instead of the client data's terrain")
    ap.add_argument("--dir", type=Path, help="where the runs go (default: a new temporary dir)")
    ap.add_argument("--window", action="store_true", help="clients with a window, not --headless")
    ap.add_argument("--no-build", action="store_true", help="skip building the client first")
    ap.add_argument("-j", "--jobs", type=int, default=1,
                    help="testers to run concurrently, each on its own shard (default: 1)")
    args = ap.parse_args(argv)
    if args.jobs < 1:
        print("error: --jobs must be at least 1", file=sys.stderr)
        return 2

    try:
        testers = select(discover(), args.names, args.tag)
    except ValueError as err:
        print(f"error: {err}", file=sys.stderr)
        return 2
    if args.list:
        for tester in discover():
            print(f"{tester.name:20} {','.join(tester.tags):12} {' '.join(tester.rfcs)}")
        return 0
    if args.stand_in and args.uo_directory:
        print("error: --stand-in makes the client data, so --uo-directory has no use",
              file=sys.stderr)
        return 2
    if args.no_maps and not args.stand_in:
        print("error: --no-maps goes with --stand-in", file=sys.stderr)
        return 2
    if not testers:
        print("no tester selected", file=sys.stderr)
        return 2

    try:
        if not args.stand_in:
            args.uo_directory = args.uo_directory or default_uo_directory()
        server = server_command(args.server)
        if not args.no_build:
            print("building the client...", flush=True)
            build_client()
    except (ShardError, ClientError) as err:
        print(f"error: {err}", file=sys.stderr)
        return 2

    base = args.dir or Path(tempfile.mkdtemp(prefix="dss-testers-"))
    base = base / time.strftime("%Y%m%d-%H%M%S")
    print(f"runs in {base}", flush=True)
    if args.stand_in:
        args.uo_directory = str(make(base / "stand-in", maps=not args.no_maps).resolve())
    options = RunOptions(
        server=server,
        uo_directory=args.uo_directory,
        data_dir=None if args.flat else args.uo_directory,
        window=args.window,
    )
    verdicts = run_all(testers, base, options, jobs=args.jobs)
    failed = [v for v in verdicts if not v.passed]
    print(f"{len(verdicts) - len(failed)} passed, {len(failed)} failed")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
