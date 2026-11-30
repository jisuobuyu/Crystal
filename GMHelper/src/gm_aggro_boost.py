'''Optional normal native monster targeting for the authenticated GM Hero.

The map selector normally excludes GM Heroes before its ordinary visibility
checks. This one seam supplies the flags of CMP 0,0 for our current Hero only;
it never clears the real GM flag, forces a target, or changes concealment.
'''

from boost_common import (HookContext, HookSpec, jump)
from gm_extensions import _Code
NORMAL_AGGRO_OFFSET = 124
AGGRO_COUNTER_OFFSET = 128
SERVER_SHA256 = '53dd301ebe8c9cc763f1d649231f46ecf4b9a714b318d907e18fa211854c4e69'
GM_AGGRO_GATE = 4539250
ORIGINAL_COMPARE = bytes.fromhex('80bb7401000000')

def build_normal_aggro(ctx: HookContext) -> bytes:
    """EBX is candidate Hero. Preserve all registers, stack and native flags.

    On a matched path only CMP's six arithmetic flags are replaced. CMP EAX,
    EAX has exactly the flags of CMP BYTE PTR [Hero+174],0 when that byte is
    zero, and it changes no registers. Native JNE and all remaining HP, state,
    concealment and passive-monster checks still execute unchanged.
    """

    if ctx.va(6085088) <= ctx.hero_slot <= ctx.va(6085088) + 60:
        if ctx.hero_slot % 4:
            raise ValueError('invalid current Hero registry slot')
    o = ctx.offsets
    flag = ctx.data + o.get('normal_aggro', NORMAL_AGGRO_OFFSET)
    counter = ctx.data + o.get('aggro_count', AGGRO_COUNTER_OFFSET)
    c = _Code(ctx.code)
    c.emit(b'\x9c`')
    c.emit(b'\x83=')
    c.u32(ctx.data + o['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x83=')
    c.u32(flag)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x81=')
    c.u32(ctx.va(6155108))
    c.u32(1)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b';\x1d')
    c.u32(ctx.data + o['actor'])
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x81=')
    c.u32(ctx.data + o['actor_slot'])
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b';\x1d')
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x85\xdb')
    c.branch(b'\x0f\x84', 'native')
    c.emit(b'\x81;')
    c.u32(ctx.va(5884676))
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x83{\x0c\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x80\xbb')
    c.u32(372)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x80{\x10\x03')
    c.branch(b'\x0f\x87', 'native')
    c.emit(b'\x8bC\x04;\x05')
    c.u32(ctx.data + o['handler'])
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'native')
    c.emit(b'\x83=')
    c.u32(ctx.data + o['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x83=')
    c.u32(flag)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\xff\x05')
    c.u32(counter)
    c.emit(b'a\x9d9\xc0')
    c.emit(jump(c.base + len(c.data), ctx.va(GM_AGGRO_GATE) + len(ORIGINAL_COMPARE)))
    c.mark('native')
    c.emit(b'a\x9d')
    c.emit(jump(c.base + len(c.data), ctx.trampoline))
    return c.finish()

SERVER_HOOKS = (HookSpec('server_gm_normal_aggro', 'server', GM_AGGRO_GATE, ORIGINAL_COMPARE, build_normal_aggro),)
HOOKS = SERVER_HOOKS
DESCRIPTION = '仅当前 GM 角色恢复原版怪物主动索敌；保留 GM 权限、独立免伤与原有隐身规则。'
