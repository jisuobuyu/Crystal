"""Pure current-PE profiles for this GM actor's spell cadence.

The lifecycle owner validates fingerprints and owns authorization. This module
does not open processes or install patches. Original spell damage, targeting,
mana/material costs and cooldown-tree insertion remain native game code.
"""

from __future__ import annotations
from boost_common import HookContext, HookSpec
from caster_boost import _Code
SERVER_SHA256 = '53dd301ebe8c9cc763f1d649231f46ecf4b9a714b318d907e18fa211854c4e69'
MIN_ATTACK_INTERVAL_MS = 150
MAX_ATTACK_INTERVAL_MS = 2000
SPELL_GETTER = 4776512
SPELL_CALLERS = (4681958, 4682082, 4682279, 4684502, 4685409, 4688245, 4694846)
COOLDOWN_CALL = 4682851
COOLDOWN_PUSH = 4212896
COOLDOWN_FIND = 4213632
COOLDOWN_OFFSET = 17360
HERO_SLOTS = 6085088
WORLD_GETTER = 4423664
FIRE_PREP_CALL = 4681311
SUPER_FIRE_PREP_CALL = 4681711

def validate_action_interval(value: int) -> int:
    if type(value) is int:
        if value != 0:
            if not MIN_ATTACK_INTERVAL_MS <= value <= MAX_ATTACK_INTERVAL_MS:
                raise ValueError('攻击/施法间隔需要0（原版）或150–2000毫秒')
    return value

def _validate_context(ctx: HookContext) -> None:
    if ctx.va(HERO_SLOTS) <= ctx.hero_slot < ctx.va(HERO_SLOTS) + 64:
        if ctx.hero_slot % 4:
            raise ValueError('invalid current Hero registry slot')

def _scope(c: _Code, ctx: HookContext, done: str) -> None:
    '''ESI is the actual native Hero; returns EAX=current interval.

    Check the compiled native slot address before any Hero-field dereference.
    Header addresses are compared as values, never used as indirect pointers.
    '''

    o = ctx.offsets
    c.emit(b'\x83=')
    c.u32(ctx.data + o['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', done)
    c.emit(b'\xa1')
    c.u32(ctx.data + o.get('attack_interval_ms', 28))
    c.emit(b'=')
    c.u32(MIN_ATTACK_INTERVAL_MS)
    c.branch(b'\x0f\x82', done)
    c.emit(b'=')
    c.u32(MAX_ATTACK_INTERVAL_MS)
    c.branch(b'\x0f\x87', done)
    c.emit(b'\x81=')
    c.u32(ctx.va(6155108))
    c.u32(1)
    c.branch(b'\x0f\x85', done)
    c.emit(b';5')
    c.u32(ctx.data + o['actor'])
    c.branch(b'\x0f\x85', done)
    c.emit(b'\x81\xfe')
    c.u32(65536)
    c.branch(b'\x0f\x82', done)
    c.emit(b'\x81\xfe')
    c.u32(2147483648)
    c.branch(b'\x0f\x83', done)
    c.emit(b'\xf7\xc6')
    c.u32(3)
    c.branch(b'\x0f\x85', done)
    c.emit(b'\x81=')
    c.u32(ctx.data + o['actor_slot'])
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', done)
    c.emit(b';5')
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', done)
    c.emit(b'\x81>')
    c.u32(ctx.va(5884676))
    c.branch(b'\x0f\x85', done)
    c.emit(b'\x83~\x0c\x01')
    c.branch(b'\x0f\x85', done)
    c.emit(b'\x8bV\x04;\x15')
    c.u32(ctx.data + o['handler'])
    c.branch(b'\x0f\x85', done)
    c.emit(b'\x85\xd2')
    c.branch(b'\x0f\x84', done)
    c.emit(b'\x80~\x10\x03')
    c.branch(b'\x0f\x87', done)
    c.emit(b'\x80\xbe')
    c.u32(372)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', done)

def build_spell_interval(ctx: HookContext) -> bytes:
    '''Entry thiscall(Hero), no args, ret0; only seven spell caller results.

    The complete original getter executes first through its entry trampoline,
    including encoded speed, equipment bonuses and RNG. Preserve all its
    outputs/flags except scoped EAX. Direct/unrelated calls stay native.
    '''

    _validate_context(ctx)
    c = _Code(ctx.code)
    c.emit(b'V\x8b\xf1')
    c.call(ctx.trampoline)
    c.emit(b'\x9c`')
    for caller in SPELL_CALLERS:
        c.emit(b'\x81|$(')
        c.u32(ctx.va(caller))
        c.branch(b'\x0f\x84', 'caller_ok')
    c.branch(b'\xe9', 'done')
    c.mark('caller_ok')
    _scope(c, ctx, 'done')
    c.emit(b'\x89D$\x1c')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + ctx.offsets.get('spell_interval_count', 80))
    c.mark('done')
    c.emit(b'a\x9d^\xc3')
    return c.finish()

def build_spell_cooldown(ctx: HookContext) -> bytes:
    """Scoped CALL thiscall(CooldownTree*, id, delay, tick), native ret12.

    Original arguments are on the actual caller stack. Save every register and
    flag while finding only this request's existing node with native Find.
    Convert native strict tick>expiry to elapsed>=interval with delay=interval-1.
    Re-check the full scope after Find before writing that node or argument.
    Tail-jump to the original PushItem, so it owns insertion/updates/return ABI.
    """

    _validate_context(ctx)
    o = ctx.offsets
    c = _Code(ctx.code)
    c.emit(b'\x9c`\x8b\xf9\x8d\xb1')
    c.u32(-COOLDOWN_OFFSET & 4294967295)
    c.emit(b'\x83\xec\x08')
    c.emit(b'\x81|$,')
    c.u32(ctx.va(COOLDOWN_CALL + 5))
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x83|$4\x00')
    c.branch(b'\x0f\x84', 'done')
    c.emit(b'\x81|$0')
    c.u32(1)
    c.branch(b'\x0f\x82', 'done')
    c.emit(b'\x81|$0')
    c.u32(65535)
    c.branch(b'\x0f\x87', 'done')
    _scope(c, ctx, 'done')
    c.emit(b'\x89D$\x04')
    c.emit(b'\x8dT$0R\x8dD$\x04P\x8b\xcf')
    c.call(ctx.va(COOLDOWN_FIND))
    _scope(c, ctx, 'done')
    c.emit(b';D$\x04')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'H\x8b\x14$;\x17')
    c.branch(b'\x0f\x84', 'set_delay')
    c.emit(b'\x81\xfa')
    c.u32(65536)
    c.branch(b'\x0f\x82', 'done')
    c.emit(b'\x81\xfa')
    c.u32(2147483648)
    c.branch(b'\x0f\x83', 'done')
    c.emit(b'\xf7\xc2')
    c.u32(3)
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x80z\r\x00')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x8bL$09J\x10')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x8bJ\x18\x03\xc8\x89J\x14')
    c.mark('set_delay')
    c.emit(b'\x89D$4')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + o.get('spell_cooldown_count', 84))
    c.mark('done')
    c.emit(b'\x8dd$\x08a\x9d')
    c.jump(ctx.va(COOLDOWN_PUSH))
    return c.finish()

def _build_preparation(ctx: HookContext, caller: int) -> bytes:
    """World getter CALL inside the already-validated native skill6/10 gate.

    ESI is its real Hero, EBX the calculated local cooldown threshold. Execute
    the complete world getter first, then change only this caller's saved EBX.
    The enclosing native gate still compares its original B0/C4 timestamp and
    pops/restores its public callee-save registers. No timestamp is rewritten.
    Learned/effective skill and MP checks precede this seam and stay native.
    """

    _validate_context(ctx)
    c = _Code(ctx.code)
    c.call(ctx.va(WORLD_GETTER))
    c.emit(b'\x9c`')
    c.emit(b'\x81|$$')
    c.u32(ctx.va(caller + 5))
    c.branch(b'\x0f\x85', 'done')
    _scope(c, ctx, 'done')
    c.emit(b'\x89D$\x10')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + ctx.offsets.get('spell_cooldown_count', 84))
    c.mark('done')
    c.emit(b'a\x9d\xc3')
    return c.finish()

def build_fire_preparation(ctx: HookContext) -> bytes:
    return _build_preparation(ctx, FIRE_PREP_CALL)

def build_super_fire_preparation(ctx: HookContext) -> bytes:
    return _build_preparation(ctx, SUPER_FIRE_PREP_CALL)

SERVER_HOOKS = HookSpec('server_spell_interval', 'server', SPELL_GETTER, bytes.fromhex('53568bf157'), build_spell_interval), HookSpec('server_spell_cooldown', 'server', COOLDOWN_CALL, bytes.fromhex('e838d4f8ff'), build_spell_cooldown, opcode=232, target=COOLDOWN_PUSH), HookSpec('server_fire_preparation_interval', 'server', FIRE_PREP_CALL, bytes.fromhex('e88c11fcff'), build_fire_preparation, opcode=232, target=WORLD_GETTER), HookSpec('server_super_fire_preparation_interval', 'server', SUPER_FIRE_PREP_CALL, bytes.fromhex('e8fc0ffcff'), build_super_fire_preparation, opcode=232, target=WORLD_GETTER)
HOOKS = SERVER_HOOKS
