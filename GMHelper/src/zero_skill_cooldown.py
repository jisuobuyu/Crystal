'''V5 replacement profiles for per-skill cooldowns, with no process access.

The separate flag never sets the global action interval to zero. Disabled paths
execute the frozen V4 generators. The owner must validate both complete pages,
set authorization only for the current single-player GM, and retire all hooks.
'''

from __future__ import annotations
from boost_common import HookContext, HookSpec
from caster_boost import _Code
import action_speed_boost as server_v4
import client_action_speed as client_v4
NO_SKILL_COOLDOWN_OFFSET = 88
ZERO_COOLDOWN_COUNT_OFFSET = 92
SERVER_SHA256 = server_v4.SERVER_SHA256
CLIENT_SHA256 = client_v4.CLIENT_SHA256

def _context(ctx, code):
    return HookContext(ctx.base, code, ctx.data, ctx.trampoline, ctx.hero_slot, ctx.offsets)

def _dispatch(ctx, enabled_builder, legacy_builder):
    '''Branch without changing entry flags or the native stack/argument layout.'''

    c = _Code(ctx.code)
    c.emit(b'\x9c\x83=')
    c.u32(ctx.data + ctx.offsets.get('no_skill_cooldown', 88))
    c.emit(b'\x01')
    c.branch(b'\x0f\x84', 'enabled')
    c.emit(b'\x9d')
    c.emit(legacy_builder(_context(ctx, ctx.code + len(c.data))))
    c.mark('enabled')
    c.emit(b'\x9d')
    c.emit(enabled_builder(_context(ctx, ctx.code + len(c.data))))
    body = c.finish()
    if len(body) >= 2560:
        raise ValueError('zero-cooldown replacement exceeds native hook slot')
    return body

def _configuration(c, ctx, done):
    '''Reject corrupt flag/interval values; return the separate interval in EAX.'''

    c.emit(b'\x83=')
    c.u32(ctx.data + ctx.offsets.get('no_skill_cooldown', 88))
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', done)
    c.emit(b'\xa1')
    c.u32(ctx.data + ctx.offsets.get('attack_interval_ms', 28))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'interval_valid')
    c.emit(b'=')
    c.u32(150)
    c.branch(b'\x0f\x82', done)
    c.emit(b'=')
    c.u32(2000)
    c.branch(b'\x0f\x87', done)
    c.mark('interval_valid')

def _server_guard(c, ctx, done, suffix=''):
    '''ESI is the actual native Hero; never dereference a header-supplied pointer.'''

    o = ctx.offsets
    c.emit(b'\x83=')
    c.u32(ctx.data + o['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', done)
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
    c.emit(b'\x83=')
    c.u32(ctx.data + o.get('no_skill_cooldown', 88))
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', done)
    c.emit(b'\xa1')
    c.u32(ctx.data + o.get('attack_interval_ms', 28))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'interval_valid' + suffix)
    c.emit(b'=')
    c.u32(150)
    c.branch(b'\x0f\x82', done)
    c.emit(b'=')
    c.u32(2000)
    c.branch(b'\x0f\x87', done)
    c.mark('interval_valid' + suffix)

def _client_guard(c, ctx, done):
    o = ctx.offsets
    c.emit(b'\x83=')
    c.u32(ctx.data + o['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', done)
    c.emit(b'\x85\xf6')
    c.branch(b'\x0f\x84', done)
    c.emit(b';5')
    c.u32(ctx.data + o['actor'])
    c.branch(b'\x0f\x85', done)
    c.emit(b';5')
    c.u32(ctx.va(7901792))
    c.branch(b'\x0f\x85', done)
    c.emit(b'\xa1')
    c.u32(ctx.va(7901724))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', done)
    c.emit(b'\x83\xb8')
    c.u32(376)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', done)
    c.emit(b'\xa1')
    c.u32(ctx.va(13186636))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', done)
    c.emit(b'9p0')
    c.branch(b'\x0f\x85', done)
    c.emit(b'\x8bF,;\x05')
    c.u32(ctx.data + o['handler'])
    c.branch(b'\x0f\x85', done)
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', done)
    c.emit(b'\x80\xbe')
    c.u32(1886)
    c.emit(b'\x03')
    c.branch(b'\x0f\x87', done)
    _configuration(c, ctx, done)

def _count(c, ctx):
    c.emit(b'\xff\x05')
    c.u32(ctx.data + ctx.offsets.get('zero_cooldown_count', 92))

def _zero_server_queue(ctx):
    server_v4._validate_context(ctx)
    c = _Code(ctx.code)
    c.emit(b'\x9c`\x8b\xf9\x8d\xb1')
    c.u32(-server_v4.COOLDOWN_OFFSET & 4294967295)
    c.emit(b'\x83\xec\x08')
    c.emit(b'\x81|$,')
    c.u32(ctx.va(server_v4.COOLDOWN_CALL + 5))
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x81|$0')
    c.u32(1)
    c.branch(b'\x0f\x82', 'done')
    c.emit(b'\x81|$0')
    c.u32(65535)
    c.branch(b'\x0f\x87', 'done')
    _server_guard(c, ctx, 'done', '_before')
    c.emit(b'\x89D$\x04')
    c.emit(b'\x8dT$0R\x8dD$\x04P\x8b\xcf')
    c.call(ctx.va(server_v4.COOLDOWN_FIND))
    _server_guard(c, ctx, 'done', '_after')
    c.emit(b';D$\x04')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x8b\x14$;\x17')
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
    c.emit(b'\xc7B\x14\x00\x00\x00\x00')
    c.mark('set_delay')
    c.emit(b'\xc7D$4\x00\x00\x00\x00')
    _count(c, ctx)
    c.mark('done')
    c.emit(b'\x8dd$\x08a\x9d')
    c.jump(ctx.va(server_v4.COOLDOWN_PUSH))
    return c.finish()

def _zero_server_preparation(ctx, caller):
    server_v4._validate_context(ctx)
    c = _Code(ctx.code)
    c.call(ctx.va(server_v4.WORLD_GETTER))
    c.emit(b'\x9c`')
    c.emit(b'\x81|$$')
    c.u32(ctx.va(caller + 5))
    c.branch(b'\x0f\x85', 'done')
    _server_guard(c, ctx, 'done')
    c.emit(b'\xc7D$\x10\x00\x00\x00\x00')
    _count(c, ctx)
    c.mark('done')
    c.emit(b'a\x9d\xc3')
    return c.finish()

def _zero_client_extra(ctx):
    c = _Code(ctx.code)
    c.emit(b'U\x8b\xecV\x8b\xf1\xffu\x08')
    c.call(ctx.trampoline)
    c.emit(b'\x9c`')
    _client_guard(c, ctx, 'done')
    c.emit(b'\x81}\x04')
    c.u32(ctx.va(client_v4.SPELL_COOLDOWN_CALLER_VA))
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x8bU\x08\x80z\x0c\x00')
    c.branch(b'\x0f\x8e', 'done')
    c.emit(b'\xc7D$\x1c\x00\x00\x00\x00')
    _count(c, ctx)
    c.mark('done')
    c.emit(b'a\x9d^\xc9\xc2\x04\x00')
    return c.finish()

def _zero_client_preparation(ctx):
    c = _Code(ctx.code)
    c.call(ctx.va(client_v4.NATIVE_ATTACK_INTERVAL_VA))
    c.emit(b'\x9c`')
    c.emit(b'\x81|$$')
    c.u32(ctx.va(client_v4.PREPARATION_CALL_VA + 5))
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x8bu\xf4')
    _client_guard(c, ctx, 'done')
    c.emit(b'\x8bU\xf8\x80z\x0c\x00')
    c.branch(b'\x0f\x8e', 'done')
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'native_interval')
    c.emit(b'\x89D$\x1c')
    c.mark('native_interval')
    c.emit(b'\xc7E\xe4\x00\x00\x00\x00')
    _count(c, ctx)
    c.mark('done')
    c.emit(b'a\x9d\xc3')
    return c.finish()

def build_server_queue(ctx):
    return _dispatch(ctx, _zero_server_queue, server_v4.build_spell_cooldown)

def build_fire_preparation(ctx):
    return _dispatch(ctx, (lambda c: _zero_server_preparation(c, server_v4.FIRE_PREP_CALL)), server_v4.build_fire_preparation)

def build_super_fire_preparation(ctx):
    return _dispatch(ctx, (lambda c: _zero_server_preparation(c, server_v4.SUPER_FIRE_PREP_CALL)), server_v4.build_super_fire_preparation)

def build_client_extra(ctx):
    return _dispatch(ctx, _zero_client_extra, client_v4.build_spell_cooldown)

def build_client_preparation(ctx):
    return _dispatch(ctx, _zero_client_preparation, client_v4.build_preparation_interval)

SERVER_HOOKS = HookSpec('server_zero_skill_cooldown', 'server', server_v4.COOLDOWN_CALL, bytes.fromhex('e838d4f8ff'), build_server_queue, opcode=232, target=server_v4.COOLDOWN_PUSH), HookSpec('server_zero_fire_preparation', 'server', server_v4.FIRE_PREP_CALL, bytes.fromhex('e88c11fcff'), build_fire_preparation, opcode=232, target=server_v4.WORLD_GETTER), HookSpec('server_zero_super_fire_preparation', 'server', server_v4.SUPER_FIRE_PREP_CALL, bytes.fromhex('e8fc0ffcff'), build_super_fire_preparation, opcode=232, target=server_v4.WORLD_GETTER)
CLIENT_HOOKS = HookSpec('client_zero_skill_extra', 'client', client_v4.SPELL_COOLDOWN_VA, client_v4.SPELL_COOLDOWN_BYTES, build_client_extra), HookSpec('client_zero_fire_preparation', 'client', client_v4.PREPARATION_CALL_VA, client_v4.PREPARATION_CALL_BYTES, build_client_preparation, opcode=232, target=client_v4.NATIVE_ATTACK_INTERVAL_VA)
HOOKS = SERVER_HOOKS + CLIENT_HOOKS
