"""Prevent ordinary equipped-item wear at the matched native loss function.

Hero::DecDura (467790) is called for weapon attack/movement wear, armor damage
wear and death percentage wear. Its four arguments are slot, amount and two
caller-initialized false notification outputs; it returns ret16. Repairs and
the revival-ring's special maximum-durability consumption use other functions
and retain their original behavior. No item attribute is rewritten here.
"""

from boost_common import (HookSpec, FLAG_DURABILITY, jump)
from gm_extensions import _Code

def build_wear_hook(ctx):
    if ctx.va(6085088) <= ctx.hero_slot <= ctx.va(6085088) + 60:
        if ctx.hero_slot % 4:
            raise ValueError('invalid current Hero registry slot')
    offsets = ctx.offsets
    c = _Code(ctx.code)
    c.emit(b'\x9c`')
    c.emit(b'\x83=')
    c.u32(ctx.data + offsets['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\xf7\x05')
    c.u32(ctx.data + offsets['flags'])
    c.u32(FLAG_DURABILITY)
    c.branch(b'\x0f\x84', 'native')
    c.emit(b'\x81=')
    c.u32(ctx.va(6155108))
    c.u32(1)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b';\r')
    c.u32(ctx.data + offsets['actor'])
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x81=')
    c.u32(ctx.data + offsets['actor_slot'])
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b';\r')
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x85\xc9')
    c.branch(b'\x0f\x84', 'native')
    c.emit(b'\x819')
    c.u32(ctx.va(5884676))
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x8bA\x04;\x05')
    c.u32(ctx.data + offsets['handler'])
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x83y\x0c\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x80\xb9')
    c.u32(372)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x83|$(\x0c')
    c.branch(b'\x0f\x87', 'native')
    c.emit(b'\x83|$,\x00')
    c.branch(b'\x0f\x8e', 'native')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + offsets['durability_count'])
    c.emit(b'a\x9d\xc2\x10\x00')
    c.mark('native')
    c.emit(b'a\x9d')
    c.emit(jump(c.base + len(c.data), ctx.trampoline))
    return c.finish()

HOOKS = (HookSpec('equipment_wear', 'server', 4618128, bytes.fromhex('558bec518b4508'), build_wear_hook),)
