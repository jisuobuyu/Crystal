"""Scale this GM Hero's native monster-damage packets without mutating callers.

Physical and spell paths which reach the common native OnDamage are covered.
The native packet has a WORD damage ceiling. Owned pets and subclass-specific
damage methods are intentionally unchanged. No actor attribute is persisted.
"""

from boost_common import HookSpec
from gm_extensions import _Code
DAMAGE_PERCENT_OFFSET = 2112
DAMAGE_COUNT_OFFSET = 2116
DAMAGE_MIN_PERCENT = 10
DAMAGE_MAX_PERCENT = 10000

def validate_damage_percent(value):
    if type(value) is int:
        if value != 0:
            if not DAMAGE_MIN_PERCENT <= value <= DAMAGE_MAX_PERCENT:
                raise ValueError('人物输出伤害须为0（原版）或10–10000百分比')
    return value

def build_damage(ctx):
    c = _Code(ctx.code)
    o = ctx.offsets
    mult = ctx.data + DAMAGE_PERCENT_OFFSET
    c.emit(b'U\x8b\xec\x83\xec(SVW\x8b\xf9')
    c.emit(b'\x83=')
    c.u32(ctx.data + o['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x8b\x1d')
    c.u32(mult)
    c.emit(b'\x83\xfb\n')
    c.branch(b'\x0f\x82', 'native')
    c.emit(b'\x81\xfb')
    c.u32(DAMAGE_MAX_PERCENT)
    c.branch(b'\x0f\x87', 'native')
    c.emit(b'\x81=')
    c.u32(ctx.va(6155108))
    c.u32(1)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x8b5')
    c.u32(ctx.data + o['actor'])
    c.emit(b'\x81\xfe')
    c.u32(65536)
    c.branch(b'\x0f\x82', 'native')
    c.emit(b'\x81\xfe')
    c.u32(2147483648)
    c.branch(b'\x0f\x83', 'native')
    c.emit(b'\xf7\xc6\x03\x00\x00\x00')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b';5')
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x81=')
    c.u32(ctx.data + o['actor_slot'])
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x81>')
    c.u32(ctx.va(5884676))
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x83~\x0c\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x80\xbe')
    c.u32(372)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x8bF\x04;\x05')
    c.u32(ctx.data + o['handler'])
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'native')
    c.emit(b'\x83\x7f\x0c\x03')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x83\xbf')
    c.u32(400)
    c.emit(b'\x00')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x8bU\x08\x81\xfa')
    c.u32(65536)
    c.branch(b'\x0f\x82', 'native')
    c.emit(b'\x81\xfa')
    c.u32(2147483620)
    c.branch(b'\x0f\x87', 'native')
    c.emit(b';B\x08')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x83=')
    c.u32(ctx.data + o['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x89}\xfc\x8b\xf2\x8d}\xd8\xb9\x07\x00\x00\x00\xfc\xf3\xa5')
    c.emit(b'\x0f\xb7E\xd8\x0f\xaf\xc33\xd2\xb9d\x00\x00\x00\xf7\xf1')
    c.emit(b'=\xff\xff\x00\x00')
    c.branch(b'\x0f\x86', 'ready')
    c.emit(b'\xb8\xff\xff\x00\x00')
    c.mark('ready')
    c.emit(b'f\x89E\xd8')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + DAMAGE_COUNT_OFFSET)
    c.emit(b'\x8bM\xfc\x8dE\xd8P')
    c.call(ctx.trampoline)
    c.branch(b'\xe9', 'done')
    c.mark('native')
    c.emit(b'\xffu\x08\x8b\xcf')
    c.call(ctx.trampoline)
    c.mark('done')
    c.emit(b'_^[\x8b\xe5]\xc2\x04\x00')
    return c.finish()

HOOKS = (HookSpec('player_monster_damage_multiplier', 'server', 5017840, bytes.fromhex('558bec83e4f8'), build_damage),)
