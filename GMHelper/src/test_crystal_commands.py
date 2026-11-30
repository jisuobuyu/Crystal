"""Unit tests for action -> @command translation (no sockets)."""
import unittest

import crystal_backend as cb
from crystal_backend import SUPPORTED, UNSUPPORTED, GMError


def build(action, **params):
    return SUPPORTED[action].build(params)


class CommandMappingTest(unittest.TestCase):
    def test_core_commands(self):
        cases = [
            ("set_level", {"level": 60}, "@LEVEL 60"),
            ("add_gold", {"amount": 5000}, "@GIVEGOLD 5000"),
            ("give_item", {"name": "屠龙"}, "@MAKE 屠龙"),
            ("spawn_monster", {"name": "鸡", "count": 3}, "@MOB 鸡 3"),
            ("spawn_monster", {"name": "鸡"}, "@MOB 鸡"),
            ("learn_skill", {"name": "FireBall", "level": 3}, "@GIVESKILL FireBall 3"),
            ("teleport", {"x": 120, "y": 340}, "@MOVE 120 340"),
            ("map_move", {"map": "比奇省"}, "@MAP 比奇省"),
            ("set_light", {"light": 4}, "@SETLIGHT 4"),
            ("set_hair", {"hair": 3}, "@HAIR 3"),
            ("expand_warehouse", {}, "@ADDSTORAGE"),
            ("expand_backpack80", {}, "@ADDINVENTORY"),
            ("recall_pets", {}, "@RECALLMOB 鸡"),
            ("set_quest", {"quest": "main", "state": 2}, "@SETQUEST main 2"),
            ("kill_player", {"name": "张三"}, "@KILL 张三"),
            ("set_hero_level", {"level": 40}, "@LEVELHERO 40"),
            ("add_pearls", {"amount": 100}, "@GIVEPEARLS 100"),
            ("raw_command", {"command": "INFO"}, "@INFO"),
        ]
        for action, params, expected in cases:
            with self.subTest(action=action):
                self.assertEqual(build(action, **params), expected)

    def test_bundle_expands_to_many_commands(self):
        out = build("give_bundle", items=[{"name": "A"}, "B"])
        self.assertEqual(out, ["@MAKE A", "@MAKE B"])

    def test_unlock_all_skills_covers_player_spells(self):
        out = build("unlock_all_skills", level=3)
        self.assertGreater(len(out), 90)
        self.assertIn("@GIVESKILL FireBall 3", out)
        self.assertTrue(all(c.startswith("@GIVESKILL ") for c in out))

    def test_validation_rejects_bad_params(self):
        with self.assertRaises(GMError):
            build("set_level", level=0)
        with self.assertRaises(GMError):
            build("teleport", x=10)
        with self.assertRaises(GMError):
            build("give_bundle", items=[])

    def test_every_ui_action_is_classified(self):
        ui_actions = {
            "add_exp", "add_gold", "add_online_shop_item", "apply_user_plan", "automation_preview",
            "backup", "batch_lock_equipment", "clear_monsters", "clone_equipment",
            "configure_automation", "configure_class_boosts", "craft_recipe",
            "create_challenge_room", "diagnose", "edit_equipment_properties",
            "equipment_stock_batch", "equipment_stock_operation", "expand_backpack80",
            "expand_warehouse", "feedback", "give_bundle", "give_item", "heal",
            "identify_equipment", "identify_equipment_batch", "learn_skill", "list_backups",
            "list_user_plans", "open_chests", "open_service", "pause_monster_waves",
            "read_all_storage", "read_content", "read_equipment", "read_equipment_inventory",
            "read_fireworks_state", "read_monster_tools", "read_native_features",
            "read_online_shop", "recall_pets", "remote_pickup", "remove_online_shop_item",
            "remove_user_entry", "repair_all_items", "repair_equipment", "reset_class_boosts",
            "reset_scene_weights", "reset_skills", "reset_world_weights", "restore_backup",
            "resume_monster_waves", "return_previous_location", "save_bookmark",
            "save_user_plan", "set_auto_reset", "set_daily_count", "set_damage_multiplier",
            "set_level", "set_life_skill", "set_light", "set_material_grade", "set_pet_mode",
            "set_point_weights", "set_potion_saving", "set_quest", "set_rider_appearance",
            "set_ring_parameters", "set_title", "set_trial_points", "spawn_monster",
            "start_automation", "stop_automation", "stop_monster_waves", "teleport",
            "transfer_identification", "undo_equipment", "unlock_all_skills",
            "write_equipment_affixes",
        }
        local = {"backup", "list_backups", "restore_backup", "diagnose", "feedback",
                 "configure_automation", "start_automation", "stop_automation"}
        known = (set(SUPPORTED) | set(UNSUPPORTED) | set(cb.SERVER_ACTIONS)
                 | set(cb.LOCAL_PLAN_ACTIONS) | local)
        missing = sorted(ui_actions - known)
        self.assertEqual(missing, [], f"unclassified UI actions: {missing}")

    def test_unsupported_have_hints(self):
        for name, hint in UNSUPPORTED.items():
            with self.subTest(action=name):
                self.assertTrue(hint and len(hint) > 4)


if __name__ == "__main__":
    unittest.main(verbosity=2)
