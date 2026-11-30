"""Pure native code generation for this actor's ordinary attack interval.

The server patch is at the ordinary-attack call site, rather than the shared
attribute or getter entry. Spells and movement keep their original timing.
"""

from boost_common import HookContext, HookSpec
from gm_extensions import _Code
MIN_ATTACK_INTERVAL_MS = 150
MAX_ATTACK_INTERVAL_MS = 2000
INTERVAL_OFFSET = 28
COUNTER_OFFSET = 48
SERVER_GET_INTERVAL = 4776672
SERVER_CALL = 4814665

def validate_attack_interval(value):
    if type(value) is int:
        if value != 0:
            if not MIN_ATTACK_INTERVAL_MS <= value <= MAX_ATTACK_INTERVAL_MS:
                raise ValueError(f'普通攻击间隔需要0（原版）或{MIN_ATTACK_INTERVAL_MS}–{MAX_ATTACK_INTERVAL_MS}毫秒')
    return value

def build_server_interval(ctx: HookContext) -> bytes:
    """thiscall(Hero), no stack args, EAX/AX milliseconds, ret0.

    Execute the complete original getter first, preserving RNG/equipment
    side effects. Then replace only its return at the matched attack seam.
    Preserve the original getter's volatile registers/flags on all paths.
    """

    if ctx.va(6085088) <= ctx.hero_slot <= ctx.va(6085088) + 60:
        if ctx.hero_slot % 4:
            raise ValueError('invalid current Hero registry slot')
    o = ctx.offsets
    interval = ctx.data + o.get('attack_interval_ms', INTERVAL_OFFSET)
    counter = ctx.data + o.get('speed_count', COUNTER_OFFSET)
    c = _Code(ctx.code)
    c.emit(b'V\x8b\xf1')
    c.call(ctx.va(SERVER_GET_INTERVAL))
    c.emit(b'\x9c`')
    c.emit(b'\x83=')
    c.u32(ctx.data + o['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\xa1')
    c.u32(interval)
    c.emit(b'=')
    c.u32(MIN_ATTACK_INTERVAL_MS)
    c.branch(b'\x0f\x82', 'native')
    c.emit(b'=')
    c.u32(MAX_ATTACK_INTERVAL_MS)
    c.branch(b'\x0f\x87', 'native')
    c.emit(b'\x81=')
    c.u32(ctx.va(6155108))
    c.u32(1)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b';5')
    c.u32(ctx.data + o['actor'])
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x81=')
    c.u32(ctx.data + o['actor_slot'])
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b';5')
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x85\xf6')
    c.branch(b'\x0f\x84', 'native')
    c.emit(b'\x81>')
    c.u32(ctx.va(5884676))
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x83~\x0c\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x80\xbe')
    c.u32(372)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x80~\x10\x03')
    c.branch(b'\x0f\x87', 'native')
    c.emit(b'\x8bV\x04;\x15')
    c.u32(ctx.data + o['handler'])
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x89D$\x1c')
    c.emit(b'\xff\x05')
    c.u32(counter)
    c.mark('native')
    c.emit(b'a\x9d^\xc3')
    return c.finish()

SERVER_HOOKS = (HookSpec('server_normal_attack_interval', 'server', SERVER_CALL, bytes.fromhex('e8926bffff'), build_server_interval, opcode=232, target=SERVER_GET_INTERVAL),)
HOOKS = SERVER_HOOKS
DESCRIPTION = '仅当前GM角色的普通攻击间隔；0恢复原版，不改法术冷却和移动速度。'
