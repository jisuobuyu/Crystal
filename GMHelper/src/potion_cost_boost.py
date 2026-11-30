'''Keep original potion effects/cooldown while skipping original quantity loss.

The fixed site is reached only inside native Hero::UsePotion after effects and
cooldown bookkeeping. It precedes both the decrement notification and the last
bottle deletion. Books, keys, vouchers and other material transactions remain
original. No saved item is recreated or copied.
'''

from boost_common import HookSpec, jump
from gm_extensions import _Code
POTION_FLAG_OFFSET = 2128
POTION_COUNT_OFFSET = 2132

def build_potion_cost(ctx):
    c = _Code(ctx.code)
    o = ctx.offsets
    c.emit(b'\x9c`')
    for offset in o['authorized'], POTION_FLAG_OFFSET:
        c.emit(b'\x83=')
        c.u32(ctx.data + offset)
        c.emit(b'\x01')
        c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x81=')
    c.u32(ctx.va(6155108))
    c.u32(1)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b';\x1d')
    c.u32(ctx.data + o['actor'])
    c.branch(b'\x0f\x85', 'native')
    c.emit(b';\x1d')
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x81=')
    c.u32(ctx.data + o['actor_slot'])
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x81;')
    c.u32(ctx.va(5884676))
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x83{\x0c\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x80\xbb')
    c.u32(372)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x8bC\x04;\x05')
    c.u32(ctx.data + o['handler'])
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'native')
    c.emit(b'\x83=')
    c.u32(ctx.data + o['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\xff\x05')
    c.u32(ctx.data + POTION_COUNT_OFFSET)
    c.emit(b'a\x9d')
    c.emit(jump(c.base + len(c.data), ctx.va(4645689)))
    c.mark('native')
    c.emit(b'a\x9d')
    c.emit(jump(c.base + len(c.data), ctx.trampoline))
    return c.finish()

HOOKS = (HookSpec('native_potion_no_quantity_loss', 'server', 4645504, bytes.fromhex('8b465c8d4fff'), build_potion_cost),)
