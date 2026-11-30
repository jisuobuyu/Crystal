"""Pure native code generation for this GM actor's optional normal damage.

The manager owns installation, authorization and recovery. These two local
hooks change only the result of the original GM-byte load to AL=0; they never
write Hero+0x174 or grant/revoke permissions. The default header value is zero.
"""

from boost_common import (HookContext, HookSpec, jump)
from gm_extensions import _Code
NORMAL_DAMAGE_OFFSET = 64
GM_DAMAGE_COUNTER_OFFSET = 68
SERVER_SHA256 = '53dd301ebe8c9cc763f1d649231f46ecf4b9a714b318d907e18fa211854c4e69'
GM_DAMAGE_GATES = (4619781, 4620588)
ORIGINAL_LOAD = bytes.fromhex('8a8774010000')

def _build_gate(ctx: HookContext, address: int) -> bytes:
    """Inline MOV AL,[EDI+174] replacement; no call/args/RET.

    On a native path the permanent trampoline performs the stolen MOV. On a
    matched path, restore all registers/flags then load AL=0 and continue at
    the instruction following that MOV. EAX's upper 24 bits are preserved.
    The original TEST/JNE and all surrounding arithmetic still execute.
    """

    if ctx.va(6085088) <= ctx.hero_slot <= ctx.va(6085088) + 60:
        if ctx.hero_slot % 4:
            raise ValueError('invalid current Hero registry slot')
    o = ctx.offsets
    c = _Code(ctx.code)
    c.emit(b'\x9c`')
    c.emit(b'\x83=')
    c.u32(ctx.data + o['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x83=')
    c.u32(ctx.data + o.get('normal_damage', NORMAL_DAMAGE_OFFSET))
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x81=')
    c.u32(ctx.va(6155108))
    c.u32(1)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b';=')
    c.u32(ctx.data + o['actor'])
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x81=')
    c.u32(ctx.data + o['actor_slot'])
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b';=')
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x85\xff')
    c.branch(b'\x0f\x84', 'native')
    c.emit(b'\x81?')
    c.u32(ctx.va(5884676))
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x83\x7f\x0c\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x80\xbf')
    c.u32(372)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x80\x7f\x10\x03')
    c.branch(b'\x0f\x87', 'native')
    c.emit(b'\x8bG\x04;\x05')
    c.u32(ctx.data + o['handler'])
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'native')
    c.emit(b'\x83=')
    c.u32(ctx.data + o['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x83=')
    c.u32(ctx.data + o.get('normal_damage', NORMAL_DAMAGE_OFFSET))
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + o.get('gm_damage_count', GM_DAMAGE_COUNTER_OFFSET))
    c.emit(b'a\x9d\xb0\x00')
    c.emit(jump(c.base + len(c.data), ctx.va(address) + len(ORIGINAL_LOAD)))
    c.mark('native')
    c.emit(b'a\x9d')
    c.emit(jump(c.base + len(c.data), ctx.trampoline))
    return c.finish()

def build_first_gate(ctx: HookContext) -> bytes:
    return _build_gate(ctx, GM_DAMAGE_GATES[0])

def build_second_gate(ctx: HookContext) -> bytes:
    return _build_gate(ctx, GM_DAMAGE_GATES[1])

SERVER_HOOKS = HookSpec('server_gm_damage_gate_first', 'server', GM_DAMAGE_GATES[0], ORIGINAL_LOAD, build_first_gate), HookSpec('server_gm_damage_gate_second', 'server', GM_DAMAGE_GATES[1], ORIGINAL_LOAD, build_second_gate)
HOOKS = SERVER_HOOKS
DESCRIPTION = '默认关闭；仅当前GM角色可正常受伤，保留GM权限、原版死亡和特殊戒指效果。'
