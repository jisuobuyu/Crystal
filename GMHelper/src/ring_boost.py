'''Pure, scoped CALL profiles for current native special-ring queries.

No process handles, patches, equipment or state-tree writes live in this module.
The shared lifecycle owner validates the exact executables/entries and owns the
authorization header. Every wrapper executes the original state lookup first,
including expired-state cleanup, and preserves its outputs except enhanced EAX.
Native GM immunity, target resistance, mana costs and revive cooldown remain
separate native decisions. Counters measure increased query values, not procs.
'''

from __future__ import annotations
from boost_common import HookContext, HookSpec
from caster_boost import _Code
SERVER_SHA256 = '53dd301ebe8c9cc763f1d649231f46ecf4b9a714b318d907e18fa211854c4e69'
RING_PARALYSIS = 1
RING_SHIELD = 2
RING_REVIVE = 4
RING_TELEPORT = 8
RING_ALL = RING_PARALYSIS | RING_SHIELD | RING_REVIVE | RING_TELEPORT
RING_FLAGS_OFFSET = 56
RING_COUNTER_OFFSET = 60
STATES_OFFSET = 336
STATE_GETTER = 4419504
HERO_SLOTS = 6085088
HERO_VTABLE = 5884676
SERVER_MODE = 6155108

def validate_ring_flags(value: int) -> int:
    if type(value) is not int or value < 0 or value & ~RING_ALL:
        raise ValueError('特殊戒指开关需要有效的0–15位标志')
    return value

def _build(ctx: HookContext, *, state_id: int, flag: int, minimum: int) -> bytes:
    '''thiscall(States*, u32 id, u32 tick) -> signed int EAX; native ret8.

    Preserve entry ECX in a callee-save register before the original getter:
    expiry cleanup may clobber ECX/EDX. All live guards run after that getter.
    The three profiles replace only their fixed, current native CALL sites.
    '''

    start = ctx.va(HERO_SLOTS)
    if start <= ctx.hero_slot < start + 64:
        if ctx.hero_slot % 4:
            raise ValueError('invalid current Hero registry slot')
    o = ctx.offsets
    flags = ctx.data + o.get('ring_flags', RING_FLAGS_OFFSET)
    counter = ctx.data + o.get('ring_count', RING_COUNTER_OFFSET)
    c = _Code(ctx.code)
    c.emit(b'U\x8b\xecV\x8b\xf1\xffu\x0c\xffu\x08')
    c.call(ctx.va(STATE_GETTER))
    c.emit(b'\x9c`')
    c.emit(b'\x83\xf8' + bytes([minimum]))
    c.branch(b'\x0f\x8d', 'done')
    c.emit(b'\x83}\x08' + bytes([state_id]))
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x83=')
    c.u32(ctx.data + o['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\xa1')
    c.u32(flags)
    c.emit(b'\xa9')
    c.u32(~RING_ALL & 4294967295)
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\xa9')
    c.u32(flag)
    c.branch(b'\x0f\x84', 'done')
    c.emit(b'\x81=')
    c.u32(ctx.va(SERVER_MODE))
    c.u32(1)
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x81\xee')
    c.u32(STATES_OFFSET)
    c.emit(b';5')
    c.u32(ctx.data + o['actor'])
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x81\xfe')
    c.u32(65536)
    c.branch(b'\x0f\x82', 'done')
    c.emit(b'\x81\xfe')
    c.u32(2147483648)
    c.branch(b'\x0f\x83', 'done')
    c.emit(b'\xf7\xc6')
    c.u32(3)
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x81=')
    c.u32(ctx.data + o['actor_slot'])
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'done')
    c.emit(b';5')
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x81>')
    c.u32(ctx.va(HERO_VTABLE))
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x83~\x0c\x01')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x8bV\x04;\x15')
    c.u32(ctx.data + o['handler'])
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x85\xd2')
    c.branch(b'\x0f\x84', 'done')
    c.emit(b'\x80~\x10\x03')
    c.branch(b'\x0f\x87', 'done')
    c.emit(b'\x80\xbe')
    c.u32(372)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x83=')
    c.u32(ctx.data + o['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\xf7\x05')
    c.u32(flags)
    c.u32(flag)
    c.branch(b'\x0f\x84', 'done')
    c.emit(b'\xc7D$\x1c')
    c.u32(minimum)
    c.emit(b'\xff\x05')
    c.u32(counter)
    c.mark('done')
    c.emit(b'a\x9d^]\xc2\x08\x00')
    return c.finish()

def build_paralysis(ctx: HookContext) -> bytes:
    return _build(ctx, state_id=13, flag=RING_PARALYSIS, minimum=12)

def build_shield(ctx: HookContext) -> bytes:
    return _build(ctx, state_id=12, flag=RING_SHIELD, minimum=1)

def build_revive(ctx: HookContext) -> bytes:
    return _build(ctx, state_id=21, flag=RING_REVIVE, minimum=1)

SERVER_HOOKS = HookSpec('server_ring_paralysis', 'server', 5028764, bytes.fromhex('e80fb4f6ff'), build_paralysis, opcode=232, target=STATE_GETTER), HookSpec('server_ring_shield', 'server', 4620647, bytes.fromhex('e844eefcff'), build_shield, opcode=232, target=STATE_GETTER), HookSpec('server_ring_revive', 'server', 4623548, bytes.fromhex('e8efe2fcff'), build_revive, opcode=232, target=STATE_GETTER)
HOOKS = SERVER_HOOKS
