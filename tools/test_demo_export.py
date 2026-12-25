#!/usr/bin/env python3
"""Tests of tools/demo_export.py (tools/check.sh docs): a list longer than one answer of the API is read in full or reported."""
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import demo_export


class Api:
    """The recommendations endpoint: filters, and answers at most `take` records, the newest first."""

    def __init__(self, records):
        self.records = records

    def get(self, path, status, warehouseId, kind, take, brandId=None):
        found = [r for r in self.records if r["hub"] == warehouseId and r["kind"] == kind and r["status"] == status
                 and brandId in (None, r["brand"])]
        return sorted(found, key=lambda r: -r["id"])[:take]


def records(count, brands, hub=3, first=1):
    return [{"id": first + i, "hub": hub, "kind": "purchase", "status": "accepted", "brand": brands[i % len(brands)]} for i in range(count)]


def read(data, brands):
    return demo_export.recommendations(Api(data).get, "accepted", brands)


class Recommendations(unittest.TestCase):
    def test_a_list_above_500_records_is_read_in_full(self):
        data = records(1300, [1, 2, 3]) + records(40, [2], hub=5, first=5000)
        found, limits = read(data, [1, 2, 3])
        self.assertEqual({r["id"] for r in found}, {r["id"] for r in data})
        self.assertEqual(len(found), 1340)
        self.assertEqual(limits, [])

    def test_exactly_500_records_are_no_reason_to_fail(self):
        found, limits = read(records(500, [1, 2]), [1, 2])
        self.assertEqual((len(found), limits), (500, []))

    def test_one_brand_with_500_or_more_is_reported(self):
        _, limits = read(records(700, [1]), [1, 2])
        self.assertEqual(limits, ["recommendations accepted, hub 3, purchase, brand 1: 500 or more"])

    def test_a_brand_missing_from_the_brand_list_is_reported(self):
        _, limits = read(records(900, [1, 2, 3]), [1, 2])
        self.assertEqual(limits, ["recommendations accepted, hub 3, purchase: a brand is missing"])


if __name__ == "__main__":
    unittest.main()
