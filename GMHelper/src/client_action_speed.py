'''Pure scoped attack/spell cadence hooks for the verified 3.11.01 client.

V4 replaces the two V3 physical cadence hooks, and adds the actual spell delay
getters. No process API is used. The owner must validate and retire all hooks.
Native skill selection, costs, materials, packets and effect frame order stay
unchanged. Other actors, movement and invalid modes retain the native behavior.
'''

from __future__ import annotations
import struct
from boost_common import HookSpec
from caster_boost import _Code
from client_attack_speed import _guard
CLIENT_SHA256 = '296ffd484090bf8b1f5b09a65f9bba82ca071e4e6fb39c4783572c3d718c6967'
MIN_ATTACK_INTERVAL_MS = 150
MAX_ATTACK_INTERVAL_MS = 2000
READINESS_VA = 5727920
READINESS_BYTES = bytes.fromhex('558bec83ec0c')
ANIMATION_VA = 5701742
ANIMATION_BYTES = bytes.fromhex('f30f1145e8')
SPELL_INTERVAL_VA = 5725280
SPELL_INTERVAL_BYTES = bytes.fromhex('558bec83ec08')
SPELL_COOLDOWN_VA = 5727616
SPELL_COOLDOWN_BYTES = bytes.fromhex('558bec83ec08')
SPELL_COOLDOWN_CALLER_VA = 5724179
PREPARATION_CALL_VA = 5723310
PREPARATION_CALL_BYTES = bytes.fromhex('e80d080000')
NATIVE_ATTACK_INTERVAL_VA = 5725376
ATTACK_STATES = (5, 6, 7, 10)

def _finish(c, name):
    body = c.finish()
    if len(body) >= 2560:
        raise ValueError(name + ' exceeds hook slot')
    return body

def build_readiness(ctx):
    '''CanAttack mode0/1, preserving original outputs except authorized AL.

    Native getters execute first. Uint32 elapsed avoids the native timestamp
    addition wrap fault; the strict > boundary and separate timestamps remain.
    Recheck authority/config after GetTickCount before publishing the result.
    '''

    c = _Code(ctx.code)
    c.emit(b'U\x8b\xecVW\x8b\xf1\x8b}\x08W')
    c.call(ctx.trampoline)
    c.emit(b'\x9c`\x83\xff\x01')
    c.branch(b'\x0f\x87', 'done')
    _guard(c, ctx, 'done')
    c.emit(b'\x8b\xd8')
    c.emit(b'\xff\x15')
    c.u32(ctx.va(7009236))
    c.emit(b'\x85\xff')
    c.branch(b'\x0f\x85', 'spell_time')
    c.emit(b'+\x86')
    c.u32(1888)
    c.branch(b'\xe9', 'elapsed')
    c.mark('spell_time')
    c.emit(b'+\x86')
    c.u32(1892)
    c.mark('elapsed')
    c.emit(b';\xc3\x0f\x97\xc0\x8b\xd0')
    _guard(c, ctx, 'done')
    c.emit(b';\xc3')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x88T$\x1c')
    c.emit(b'\x85\xff')
    c.branch(b'\x0f\x85', 'spell_count')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + ctx.offsets['speed_count'])
    c.branch(b'\xe9', 'done')
    c.mark('spell_count')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + ctx.offsets.get('spell_interval_count', 80))
    c.mark('done')
    c.emit(b'a\x9d_^\xc9\xc2\x04\x00')
    return _finish(c, 'action readiness')

def build_animation(ctx):
    """Change the current player's factor for states5/6/7/10 only.

    These are the attack/spell states actually handled by derived Update.
    Keep slow/Twin modifiers, ACK waiting, each native frame and effect branch.
    Interval/12 gives the original six-frame action budget room for frame
    quantization; actual cadence can still be limited by FPS and server ACK.
    """

    c = _Code(ctx.code)
    c.emit(b'\x9c`\x8bu\xf0')
    _guard(c, ctx, 'done')
    for state in ATTACK_STATES:
        c.emit(b'\x83~`' + bytes([state]))
        c.branch(b'\x0f\x84', 'attack')
    c.branch(b'\xe9', 'done')
    c.mark('attack')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + ctx.offsets.get('animation_count', 52))
    c.emit(b'=')
    c.u32(960)
    c.branch(b'\x0f\x83', 'done')
    c.emit(b'\xf3\x0f*\xc0\xf3\x0f^\x05')
    denominator_offset = len(c.data)
    c.u32(0)
    c.mark('done')
    c.emit(b'a\x9d')
    c.jump(ctx.trampoline)
    denominator = ctx.code + len(c.data)
    c.emit(struct.pack('<f', 960.0))
    body = bytearray(_finish(c, 'action animation'))
    struct.pack_into('<I', body, denominator_offset, denominator)
    return bytes(body)

def build_spell_interval(ctx):
    '''Thiscall native spell interval, covering input and the bot precheck.

    Execute the original getter before overriding only EAX. All native register
    and flag outputs survive. This is a query count, never a cast count.
    '''

    c = _Code(ctx.code)
    c.emit(b'U\x8b\xecV\x8b\xf1')
    c.call(ctx.trampoline)
    c.emit(b'\x9c`')
    _guard(c, ctx, 'done')
    c.emit(b'\x89D$\x1c')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + ctx.offsets.get('spell_interval_count', 80))
    c.mark('done')
    c.emit(b'a\x9d^\xc9\xc3')
    return _finish(c, 'spell interval')

def build_spell_cooldown(ctx):
    '''Remove the extra skill delay only at the existing native cast check.

    The native body stores a last-cast timestamp, then adds the global interval
    and this extra delay. Returning0 makes that total the configured interval,
    including cooldowns started before enabling the option. Skill data and
    timestamps are never edited. Native skill selection/level checks stay ahead
    of this seam; additionally reject a level0 detail here.
    '''

    c = _Code(ctx.code)
    c.emit(b'U\x8b\xecV\x8b\xf1\xffu\x08')
    c.call(ctx.trampoline)
    c.emit(b'\x9c`')
    _guard(c, ctx, 'done')
    c.emit(b'\x81}\x04')
    c.u32(ctx.va(SPELL_COOLDOWN_CALLER_VA))
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x8bU\x08\x80z\x0c\x00')
    c.branch(b'\x0f\x8e', 'done')
    c.emit(b'\xc7D$\x1c\x00\x00\x00\x00')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + ctx.offsets.get('spell_cooldown_count', 84))
    c.mark('done')
    c.emit(b'a\x9d^\xc9\xc2\x04\x00')
    return _finish(c, 'spell cooldown')

def build_preparation_interval(ctx):
    '''Fixed native key-preparation CALL, after its level-dependent CD floor.

    That path adds native attack delay and an extra skill cooldown, including a
    second 5-second floor for Fire/SuperFire above level3. Replace that combined
    cadence only after the original getter; preserve learned-skill selection,
    native timestamp write, costs and the original preparation request.
    The surrounding native frame owns this=[EBP-C], detail=[EBP-8], extra=[EBP-1C].
    '''

    c = _Code(ctx.code)
    c.call(ctx.va(NATIVE_ATTACK_INTERVAL_VA))
    c.emit(b'\x9c`\x8bu\xf4')
    _guard(c, ctx, 'done')
    c.emit(b'\x8bU\xf8\x80z\x0c\x00')
    c.branch(b'\x0f\x8e', 'done')
    c.emit(b'\x89D$\x1c')
    c.emit(b'\xc7E\xe4\x00\x00\x00\x00')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + ctx.offsets.get('spell_cooldown_count', 84))
    c.mark('done')
    c.emit(b'a\x9d\xc3')
    return _finish(c, 'skill preparation interval')

HOOKS = HookSpec('client_action_readiness', 'client', READINESS_VA, READINESS_BYTES, build_readiness), HookSpec('client_action_animation', 'client', ANIMATION_VA, ANIMATION_BYTES, build_animation), HookSpec('client_spell_interval', 'client', SPELL_INTERVAL_VA, SPELL_INTERVAL_BYTES, build_spell_interval), HookSpec('client_spell_cooldown', 'client', SPELL_COOLDOWN_VA, SPELL_COOLDOWN_BYTES, build_spell_cooldown), HookSpec('client_preparation_interval', 'client', PREPARATION_CALL_VA, PREPARATION_CALL_BYTES, build_preparation_interval, opcode=232, target=NATIVE_ATTACK_INTERVAL_VA)
