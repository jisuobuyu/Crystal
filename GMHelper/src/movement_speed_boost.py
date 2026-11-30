'''Pure current-actor movement-speed views; no attributes or processes written.

The lifecycle owner supplies two matching authorized headers. Original server
decoding and client movement/slow/interpolation code still run. Attribute sync,
equipment recalculation and same-actor map changes may alter the native speed
without changing this temporary view. Zero restores the current native view.
'''

from __future__ import annotations
import struct
from boost_common import (HookContext, HookSpec, jump)
from caster_boost import _Code
SERVER_SHA256 = '53dd301ebe8c9cc763f1d649231f46ecf4b9a714b318d907e18fa211854c4e69'
CLIENT_SHA256 = '296ffd484090bf8b1f5b09a65f9bba82ca071e4e6fb39c4783572c3d718c6967'
MOVE_SPEED_OFFSET = 72
MOVE_COUNT_OFFSET = 76
MAX_MOVE_SPEED = 10
SERVER_GETTER = 4607488
SERVER_BYTES = bytes.fromhex('f6417a017410')
CLIENT_SPEED_READ = 4872428
CLIENT_BYTES = bytes.fromhex('0fb68887000000')

def validate_move_speed(value: int) -> int:
    if type(value) is int:
        if not 0 <= value <= MAX_MOVE_SPEED:
            raise ValueError('移动速度需要0（恢复原版）或1–10（持续生效）')
    return value

def _enabled(c, ctx, done):
    c.emit(b'\x83=')
    c.u32(ctx.data + ctx.offsets['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', done)
    c.emit(b'\xa1')
    c.u32(ctx.data + ctx.offsets.get('move_speed', MOVE_SPEED_OFFSET))
    c.emit(b'\x83\xf8\x01')
    c.branch(b'\x0f\x82', done)
    c.emit(b'\x83\xf8\n')
    c.branch(b'\x0f\x87', done)

def relocate_server(ctx: HookContext, address: int) -> bytes:
    '''Expand stolen JE +10; raw goes to 464E16, encoded continues at +6.'''

    test = SERVER_BYTES[:4]
    return test + b'\x0f\x84' + struct.pack('<i', ctx.va(4607510) - (address + 10)) + jump(address + 10, ctx.va(SERVER_GETTER) + 6)

def build_server_speed(ctx: HookContext) -> bytes:
    """thiscall(Hero), no args, EAX unsigned speed, native ret0.

    Original encoded/raw decoding executes first. Preserve its complete return
    registers and flags; override only EAX for this manager's actual GM actor.
    ESI stores the incoming this because the native encoded branch changes ECX.
    """

    start = ctx.va(6085088)
    if start <= ctx.hero_slot < start + 64:
        if ctx.hero_slot % 4:
            raise ValueError('invalid current Hero registry slot')
    o = ctx.offsets
    c = _Code(ctx.code)
    c.emit(b'V\x8b\xf1')
    c.call(ctx.trampoline)
    c.emit(b'\x9c`')
    _enabled(c, ctx, 'done')
    c.emit(b'\x81=')
    c.u32(ctx.va(6155108))
    c.u32(1)
    c.branch(b'\x0f\x85', 'done')
    c.emit(b';5')
    c.u32(ctx.data + o['actor'])
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x81=')
    c.u32(ctx.data + o['actor_slot'])
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'done')
    c.emit(b';5')
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x85\xf6')
    c.branch(b'\x0f\x84', 'done')
    c.emit(b'\x81>')
    c.u32(ctx.va(5884676))
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x83~\x0c\x01')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x80\xbe')
    c.u32(372)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x80~\x10\x03')
    c.branch(b'\x0f\x87', 'done')
    c.emit(b'\x8bV\x04;\x15')
    c.u32(ctx.data + o['handler'])
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x85\xd2')
    c.branch(b'\x0f\x84', 'done')
    _enabled(c, ctx, 'done')
    c.emit(b'\x89D$\x1c')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + o.get('move_count', MOVE_COUNT_OFFSET))
    c.mark('done')
    c.emit(b'a\x9d^\xc3')
    return c.finish()

def build_client_speed(ctx: HookContext) -> bytes:
    '''Inline MOVZX ECX,[EAX+87] seam; flags/stack/other registers unchanged.

    EAX is the original native caller, not a pointer supplied by the helper.
    Continue through original clamp, slow-state multiplier and animation code.
    No raw attribute, equipment record, position or packet payload is changed.
    '''

    if ctx.hero_slot != ctx.va(7901792):
        raise ValueError('invalid current client-player slot')
    o = ctx.offsets
    c = _Code(ctx.code)
    c.emit(b'\x9c`\x8b\xf0')
    _enabled(c, ctx, 'native')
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
    c.u32(ctx.va(7495212))
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\xa1')
    c.u32(ctx.va(7901724))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'native')
    c.emit(b'\x83\xb8')
    c.u32(376)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\xa1')
    c.u32(ctx.va(13186636))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'native')
    c.emit(b'9p0')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x8bV,;\x15')
    c.u32(ctx.data + o['handler'])
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x85\xd2')
    c.branch(b'\x0f\x84', 'native')
    c.emit(b'\x80\xbe')
    c.u32(1886)
    c.emit(b'\x03')
    c.branch(b'\x0f\x87', 'native')
    _enabled(c, ctx, 'native')
    c.emit(b'\x89D$\x18')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + o.get('move_count', MOVE_COUNT_OFFSET))
    c.emit(b'a\x9d')
    c.jump(ctx.va(CLIENT_SPEED_READ) + len(CLIENT_BYTES))
    c.mark('native')
    c.emit(b'a\x9d')
    c.jump(ctx.trampoline)
    return c.finish()

SERVER_HOOKS = (HookSpec('server_current_move_speed', 'server', SERVER_GETTER, SERVER_BYTES, build_server_speed, relocate=relocate_server),)
CLIENT_HOOKS = (HookSpec('client_current_move_speed', 'client', CLIENT_SPEED_READ, CLIENT_BYTES, build_client_speed),)
HOOKS = SERVER_HOOKS + CLIENT_HOOKS
DESCRIPTION = '仅当前GM角色持续移动速度；0恢复原版，1–10固定目标，不改装备属性、存档或减速规则。'
