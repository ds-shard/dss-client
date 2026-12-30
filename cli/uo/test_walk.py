#!/usr/bin/env python3
"""Tests for waiting on a walk whose command the client has not got to yet.

    python3 -m unittest discover -s cli/uo -p 'test_*.py' -v
"""
import os
import sys
import unittest
from types import SimpleNamespace

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))

from uo.client import Walk  # noqa: E402
from uo.entities import Nav  # noqa: E402


class Client:
    """A client whose state file goes through `docs`, one for each look at it."""

    def __init__(self, *docs):
        self.docs = list(docs)

    @property
    def nav(self):
        return Nav(self.docs.pop(0) if len(self.docs) > 1 else self.docs[0])


def nav(orders, status):
    return {"orders": orders, "active": status == "walking", "status": status}


class WalkTests(unittest.TestCase):
    def test_the_walk_before_does_not_answer_for_this_one(self):
        late = [nav(3, "stopped")] * 40  # longer than any grace period of the old kind
        client = Client(*late, nav(4, "walking"), nav(4, "arrived"))
        self.assertEqual(Walk(client, (1, 1), before=3).wait(timeout=5, poll=0.001), "arrived")

    def test_a_walk_that_never_begins_times_out(self):
        walk = Walk(Client(nav(3, "arrived")), (1, 1), before=3)
        self.assertFalse(walk.over)
        self.assertEqual(walk.wait(timeout=0.05, poll=0.001), "timeout")

    def test_a_client_that_does_not_count_walks_still_answers(self):
        client = Client({"active": True, "status": "walking"}, {"active": False, "status": "nopath"})
        self.assertEqual(Walk(client, (1, 1)).wait(timeout=5, poll=0.001), "nopath")


if __name__ == "__main__":
    unittest.main()
