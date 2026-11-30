'''Pure code-generation contract for verified temporary class enhancements.'''

from __future__ import annotations
from dataclasses import dataclass
from typing import Callable
import struct
FLAG_DURABILITY = 1
FLAG_WARRIOR_FIRE = 2
FLAG_MAGE_MANA = 4
FLAG_TAO_MANA = 8
FLAG_ASSASSIN_MANA = 16
OFFSETS = {'actor': 0, 'handler': 4, 'authorized': 8, 'flags': 12, 'actor_slot': 16, 'summon_limit': 20, 'mana_jobs': 24, 'attack_interval_ms': 28, 'fire_count': 32, 'mana_count': 36, 'durability_count': 40, 'summon_count': 44, 'speed_count': 48, 'animation_count': 52, 'ring_flags': 56, 'ring_count': 60, 'normal_damage': 64, 'gm_damage_count': 68, 'move_speed': 72, 'move_count': 76, 'spell_interval_count': 80, 'spell_cooldown_count': 84, 'no_skill_cooldown': 88, 'zero_cooldown_count': 92, 'summon_tracking': 96, 'summon_cleanup_extras': 100, 'summon_cleanup_count': 104, 'summon_cleanup_return': 108, 'summon_inflight': 112, 'summon_gate': 116, 'summon_gate_thread': 120, 'normal_aggro': 124, 'aggro_count': 128, 'summon_slots': 256}

def jump(address: int, target: int, length: int=5) -> bytes:
    return b'\xe9' + struct.pack('<i', target - address - 5) + b'\x90' * (length - 5)

@dataclass(frozen=True)
class HookContext:
    base: 'int'
    code: 'int'
    data: 'int'
    trampoline: 'int'
    hero_slot: 'int'
    offsets: 'dict' = None
    def __post_init__(self):
        if self.offsets is None:
            object.__setattr__(self, 'offsets', OFFSETS)

    def va(self, preferred: int) -> int:
        return self.base + preferred - 4194304


@dataclass(frozen=True)
class HookSpec:
    name: 'str'
    side: 'str'
    va: 'int'
    original: 'bytes'
    build: 'Callable[[HookContext], bytes]'
    relocate: 'Callable[[HookContext, int], bytes] | None' = None
    opcode: 'int' = 233
    target: 'int | None' = None
    def native_trampoline(self, context: HookContext, address: int) -> bytes:
        if self.relocate:
            return self.relocate(context, address)
        if self.opcode == 232:
            if self.target is None:
                raise ValueError('CALL hook needs native target')
            native = b'\xe8' + struct.pack('<i', context.va(self.target) - address - 5)
        else:
            native = self.original
        return native + jump(address + len(native), context.va(self.va) + len(self.original))

    def patch(self, context: HookContext) -> bytes:
        return bytes([self.opcode]) + struct.pack('<i', context.code - context.va(self.va) - 5) + b'\x90' * (len(self.original) - 5)


