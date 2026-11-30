"""Loot rule evaluation for the panel-side picker."""
from __future__ import annotations

import unittest

from crystal_backend import CrystalBackend


def rules(**overrides):
    base = {
        "pick_gold": True, "pick_potions": True, "pick_materials": True,
        "pick_skill_books": True, "pick_equipment": True,
        "whitelist": [], "blacklist": [], "whitelist_only": False,
        "min_quality": 0, "identification_filter": "any", "min_affix_count": 0,
        "affix_requirements": [], "potential_ids": [], "item_limits": {},
    }
    base.update(overrides)
    return base


def accept(row, bag=None, **overrides):
    backend = object.__new__(CrystalBackend)
    return CrystalBackend._loot_accept(backend, row, rules(**overrides), bag or {})


def weapon(**extra):
    row = {
        "kind": "item", "unique_id": "1", "item_id": 1, "name": "祈祷之刃",
        "type": 1, "grade": 2, "identified": False, "awake": 0,
        "affix_count": 0, "affixes": [], "count": 1, "x": 1, "y": 1,
        "mine": True, "can_gain": True,
    }
    row.update(extra)
    return row


def potion(**extra):
    row = {
        "kind": "item", "unique_id": "2", "item_id": 123, "name": "神秘之水",
        "type": 13, "grade": 0, "identified": False, "awake": 0,
        "affix_count": 0, "affixes": [], "count": 1, "x": 1, "y": 1,
        "mine": True, "can_gain": True,
    }
    row.update(extra)
    return row


class LootRuleTest(unittest.TestCase):
    def test_category_switches(self):
        self.assertTrue(accept(weapon()))
        self.assertFalse(accept(weapon(), pick_equipment=False))
        self.assertTrue(accept(potion()))
        self.assertFalse(accept(potion(), pick_potions=False))

    def test_gold_switch(self):
        self.assertTrue(accept({"kind": "gold", "name": "金币"}))
        self.assertFalse(accept({"kind": "gold", "name": "金币"}, pick_gold=False))

    def test_grade_threshold(self):
        self.assertFalse(accept(weapon(), min_quality=5))
        self.assertTrue(accept(weapon(), min_quality=2))

    def test_identification_filter(self):
        self.assertFalse(accept(weapon(), identification_filter="identified"))
        self.assertTrue(accept(weapon(), identification_filter="unidentified"))
        self.assertTrue(accept(weapon(identified=True), identification_filter="identified"))

    def test_affix_requirements(self):
        self.assertFalse(accept(weapon(), min_affix_count=1))
        self.assertFalse(accept(weapon(), affix_requirements=[{"type": 4, "min_value": 1, "max_value": 65535}]))
        with_dc = weapon(affix_count=1, affixes=[{"stat": 4, "name": "MinDC", "value": 3}])
        self.assertTrue(accept(with_dc, affix_requirements=[{"type": 4, "min_value": 1, "max_value": 65535}]))
        self.assertFalse(accept(with_dc, affix_requirements=[{"type": 4, "min_value": 9, "max_value": 65535}]))

    def test_awakening_filter(self):
        self.assertFalse(accept(weapon(), potential_ids=[1]))
        self.assertTrue(accept(weapon(awake=1), potential_ids=[1]))

    def test_name_filters(self):
        self.assertFalse(accept(weapon(), blacklist=["*祈祷*"]))
        self.assertFalse(accept(weapon(), whitelist_only=True, whitelist=["神秘*"]))
        self.assertTrue(accept(weapon(), pick_equipment=False, whitelist=["祈祷*"]))

    def test_stock_limit(self):
        self.assertFalse(accept(potion(), bag={"123": 20}, item_limits={"123": 20}))
        self.assertTrue(accept(potion(), bag={"123": 3}, item_limits={"123": 20}))

    def test_ownership_and_space(self):
        self.assertFalse(accept(weapon(mine=False)))
        self.assertFalse(accept(weapon(can_gain=False)))


if __name__ == "__main__":
    unittest.main(verbosity=2)
