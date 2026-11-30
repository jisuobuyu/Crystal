'''Verified three-slot summon limit extension for current BackMir 3.11.01.

This pure profile module never opens, patches, calls or frees a game process.
A shared owner must apply the returned scoped CALL hooks, serialize settings on
the existing server request thread, and retire every hook before closing. The
native Hero has only three pointer slots: fifteen is deliberately unsupported
until its complete sidecar storage/lifecycle implementation is verified.
'''

from __future__ import annotations
import struct
from gm_extensions import _Code
from boost_common import HookSpec
SERVER_SHA256 = '53dd301ebe8c9cc763f1d649231f46ecf4b9a714b318d907e18fa211854c4e69'
SUPPORTED_MAX = 3
CALL_SITES = (4771393, 4771453, 4771517)
GET_SLAVE_COUNT = 4490784
GET_SLAVE = 4608080
MAKE_SLAVE = 4734496
KILL_ALL_SLAVES = 4736576
HERO_SLOTS = 6085088
SERVER_MODE = 6155108

def _relative(opcode, address, target):
    return opcode + struct.pack('<i', target - address - 5)

def validate_limit(limit):
    if type(limit) is int:
        if not 0 <= limit <= SUPPORTED_MAX:
            raise ValueError('当前版本安全召唤扩展支持 1–3 只（0 为原版）；15 只需要完整存储和生命周期扩展')
    return limit

def _body(ctx):
    slot_start = ctx.va(HERO_SLOTS)
    if slot_start <= ctx.hero_slot < slot_start + 64:
        if ctx.hero_slot % 4:
            raise ValueError('召唤扩展当前角色槽位无效')
    page, data, offsets = ctx.code, ctx.data, ctx.offsets
    c = _Code(page)
    c.emit(b'\x9c`')
    c.emit(b'\x81=')
    c.u32(ctx.va(SERVER_MODE))
    c.u32(1)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x83=')
    c.u32(data + offsets['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b';\r')
    c.u32(data + offsets['actor'])
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x8b\x15')
    c.u32(data + offsets['actor_slot'])
    c.emit(b'\x81\xfa')
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', 'native')
    c.emit(b';\n')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x83y\x0c\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x8bA\x04;\x05')
    c.u32(data + offsets['handler'])
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x80y\x10\x02')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x80\xb9')
    c.u32(372)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'\x83y\x1c\x05')
    c.branch(b'\x0f\x84', 'native')
    c.emit(b'\x83|$<\x00')
    c.branch(b'\x0f\x8e', 'native')
    c.emit(b'\xa1')
    c.u32(data + offsets['summon_limit'])
    c.emit(b'\x83\xf8\x01')
    c.branch(b'\x0f\x82', 'native')
    c.emit(b'\x83\xf8\x03')
    c.branch(b'\x0f\x87', 'native')
    c.emit(b'\x89D$<')
    c.emit(b'\xff\x05')
    c.u32(data + offsets['summon_count'])
    c.mark('native')
    c.emit(b'a\x9d')
    c.emit(_relative(b'\xe9', page + len(c.data), ctx.va(GET_SLAVE_COUNT)))
    return c.finish()

HOOKS = tuple((HookSpec(f'taoist_summon_limit_{index}', 'server', address, _relative(b'\xe8', address, GET_SLAVE_COUNT), _body, opcode=232, target=GET_SLAVE_COUNT) for index, address in enumerate(CALL_SITES)))

def read_owned_slots(memory, hero):
    '''Read only the native three slots; no temporary pointer migration.'''

    if type(hero) is int:
        if 65536 <= hero < 2147483648:
            if hero % 4 or memory.u32(hero + 12) != 1:
                raise ValueError('当前角色对象无效')
    slots = struct.unpack('<3I', memory.read(hero + 17072, 12))
    pets = []
    verified = True
    for index, pointer in enumerate(slots):
        if not pointer:
            continue
        if pointer < 65536 or pointer >= 2147483648 or pointer % 4:
            verified = False
            pets.append({'slot': index, 'ptr': pointer, 'owned': False, 'warning': '召唤兽指针无效'})
            continue
        owner = memory.u32(pointer + 400)
        owned = owner == hero and memory.u32(pointer + 12) == 3
        verified &= owned
        pets.append({'slot': index, 'ptr': pointer, 'id': memory.u32(pointer + 4), 'owner_ptr': owner, 'owned': owned, 'status': memory.u32(pointer + 28)})
    if verified:
        return {'verified': verified, 'supported_max': SUPPORTED_MAX, 'count': len(pets), 'pets': pets, 'warning': ''}
    return {'verified': None, 'supported_max': None, 'count': None, 'pets': None, 'warning': '召唤兽归属或类型未核准'}

# WARNING: Decompyle incomplete
