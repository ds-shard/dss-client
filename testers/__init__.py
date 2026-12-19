# SPDX-License-Identifier: AGPL-3.0-or-later
"""Game testers: headless notatree-guo clients on an isolated test shard (notatree-cuo RFC-0002).

    launcher   one working directory, account and set of agent files per headless client
    shard      the test shard: boot, stop, replay from the boot checkpoint, the saved world
    tester     a tester folder (tester.toml, test.py) and what its script is given
    runner     runs testers and gives one verdict each (python3 -m testers)
"""
