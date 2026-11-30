"""Pure, actor-scoped normal-attack timing hooks for the verified 3.11.01 client.

No process API is used here. The manager owns authorization, executable checks,
patches and retirement. Mode 1 (spell readiness), movement, Fire preparation and
other actors retain their native paths. Animation frames keep their native order
and side effects; only the current player's physical attack states 5/7 can use a
shorter frame period. Rendering cadence can still limit the achieved attack rate.
"""

from __future__ import annotations
import struct
from boost_common import HookSpec
from caster_boost import _Code
CLIENT_SHA256 = '296ffd484090bf8b1f5b09a65f9bba82ca071e4e6fb39c4783572c3d718c6967'
MIN_ATTACK_INTERVAL_MS = 150
MAX_ATTACK_INTERVAL_MS = 2000
READINESS_VA = 5727920
READINESS_BYTES = bytes.fromhex('558bec83ec0c')
ANIMATION_VA = 5701742
ANIMATION_BYTES = bytes.fromhex('f30f1145e8')
PLAYER_VTABLE_VA = 7495212
PLAYER_UPDATE_VA = 5701312

def _guard(c, ctx, done):
    """ESI is a native caller, EAX returns a validated interval in ms.

    Compare identity before dereferencing any manager-supplied actor. The live
    player, login state and current scene must all agree; authorization is the
    lifecycle owner's mirror of the server's current GM state.
    """

    field = lambda name: ctx.data + ctx.offsets[name]
    c.emit(b'\x83=')
    c.u32(field('authorized'))
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', done)
    c.emit(b'\x85\xf6')
    c.branch(b'\x0f\x84', done)
    c.emit(b';5')
    c.u32(field('actor'))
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
    c.u32(field('handler'))
    c.branch(b'\x0f\x85', done)
    c.emit(b'\x80\xbe')
    c.u32(1886)
    c.emit(b'\x03')
    c.branch(b'\x0f\x87', done)
    c.emit(b'\xa1')
    c.u32(field('attack_interval_ms'))
    c.emit(b'=')
    c.u32(MIN_ATTACK_INTERVAL_MS)
    c.branch(b'\x0f\x82', done)
    c.emit(b'=')
    c.u32(MAX_ATTACK_INTERVAL_MS)
    c.branch(b'\x0f\x87', done)

def build_readiness(ctx):
    '''thiscall CanAttack(mode)->AL, native ret4 and strict > boundary.

    The original executes first, including its original getter. After it, only
    the authorized mode-0 result can be replaced, using wrap-safe uint32 elapsed
    time. Preserve the original upper EAX bits, all other register outputs and
    EFLAGS. The speed counter counts readiness overrides, not accepted attacks.
    '''

    c = _Code(ctx.code)
    c.emit(b'U\x8b\xecVW\x8b\xf1\x8b}\x08W')
    c.call(ctx.trampoline)
    c.emit(b'\x9c`\x85\xff')
    c.branch(b'\x0f\x85', 'done')
    _guard(c, ctx, 'done')
    c.emit(b'\x8b\xf8')
    c.emit(b'\xff\x15')
    c.u32(ctx.va(7009236))
    c.emit(b'+\x86')
    c.u32(1888)
    c.emit(b';\xc7\x0f\x97\xc0')
    c.emit(b'\x8b\xd8')
    _guard(c, ctx, 'done')
    c.emit(b';\xc7')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x88\\$\x1c')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + ctx.offsets['speed_count'])
    c.mark('done')
    c.emit(b'a\x9d_^\xc9\xc2\x04\x00')
    result = c.finish()
    if len(result) >= 2560:
        raise ValueError('client readiness hook exceeds slot')
    return result

def build_animation(ctx):
    """Wrap the base animation-factor store in the derived GamePlayer::Update.

    Native physical actions use six 80ms frames, with Twin transitioning 5->7.
    A frame budget of interval/12 leaves time for frame quantization and Twin's
    additional swing, without skipping effect frames. This base-factor seam is
    in the derived current-player Update (56FEC0), rather than the other-player
    Update (557E30), which is never called by the current player. Never lengthen
    the original 80ms period. Native slow/Twin factors and ACK waiting remain.
    XMM0 is the stolen instruction's output; all other registers/flags survive.
    """

    c = _Code(ctx.code)
    c.emit(b'\x9c`\x8bu\xf0')
    _guard(c, ctx, 'done')
    c.emit(b'\x83~`\x05')
    c.branch(b'\x0f\x84', 'physical')
    c.emit(b'\x83~`\x07')
    c.branch(b'\x0f\x85', 'done')
    c.mark('physical')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + ctx.offsets.get('animation_count', 52))
    c.emit(b'=')
    c.u32(960)
    c.branch(b'\x0f\x83', 'done')
    c.emit(b'\xf3\x0f*\xc0')
    c.emit(b'\xf3\x0f^\x05')
    denominator_offset = len(c.data)
    c.u32(0)
    c.mark('done')
    c.emit(b'a\x9d')
    c.jump(ctx.trampoline)
    denominator_va = ctx.code + len(c.data)
    c.emit(struct.pack('<f', 960.0))
    result = bytearray(c.finish())
    struct.pack_into('<I', result, denominator_offset, denominator_va)
    if len(result) >= 2560:
        raise ValueError('client animation hook exceeds slot')
    return bytes(result)

HOOKS = HookSpec('client_attack_readiness', 'client', READINESS_VA, READINESS_BYTES, build_readiness), HookSpec('client_attack_animation', 'client', ANIMATION_VA, ANIMATION_BYTES, build_animation)
