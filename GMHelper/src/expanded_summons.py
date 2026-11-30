'''Current-file, pure x86 profiles for fifteen native owned summons.

The lifecycle owner initializes an immutable actor/handler and mirrors native
slots 0..2 into a permanent fifteen-DWORD side table before tracking becomes 1.
Management deliberately survives authorization, GM, death and registry removal.
New extra slots require the complete current GM Taoist guard. Revocation must
wait for ``summon_inflight == 0`` before requesting native extra cleanup, then
verify all extra slots empty before disabling tracking or retiring any hook.
No process API, allocation, patch installation or game-file write exists here.
'''

from __future__ import annotations
import struct
from functools import partial
from boost_common import HookContext, HookSpec
from caster_boost import _Code
SERVER_SHA256 = '53dd301ebe8c9cc763f1d649231f46ecf4b9a714b318d907e18fa211854c4e69'
SUPPORTED_MAX = 15
NATIVE_MAX = 3
SLOTS_OFFSET = 256
TRACKING_OFFSET = 96
CLEANUP_EXTRAS_OFFSET = 100
CLEANUP_COUNT_OFFSET = 104
CLEANUP_RETURN_OFFSET = 108
INFLIGHT_OFFSET = 112
GATE_OFFSET = 116
GATE_THREAD_OFFSET = 120
HERO_SLOTS = 6085088
HERO_VTABLE = 5884676
SERVER_MODE = 6155108
MAKE_SLAVE = 4734496
GET_SLAVE_COUNT = 4490784
GET_SLAVE = 4608080
CLEAR_SLAVE = 4737648
KILL_ALL_SLAVES = 4736576
_SAVED = {'edi': 0, 'esi': 4, 'ebp': 8, 'ebx': 16, 'edx': 20, 'ecx': 24, 'eax': 28}
_TO_ESI = {'eax': b'\x8b\xf0', 'ebx': b'\x8b\xf3', 'ecx': b'\x8b\xf1', 'edx': b'\x8b\xf2', 'edi': b'\x8b\xf7', 'esi': b''}

def validate_limit(value):
    if type(value) is int:
        if not 0 <= value <= SUPPORTED_MAX:
            raise ValueError('召唤数量须为0（原版）或1–15')
    return value

def _offset(ctx, name, fallback):
    return ctx.data + ctx.offsets.get(name, fallback)

def _slots(ctx):
    return _offset(ctx, 'summon_slots', SLOTS_OFFSET)

def _hero(c, source):
    if source == 'ebp18':
        c.emit(b'\x8bu\xe8')
        return
    if source == 'ebp54':
        c.emit(b'\x8bu\xac')
        return
    if source == 'esp14':
        c.emit(b'\x8bt$8')
        return
    c.emit(_TO_ESI[source])

def _owner(c, ctx, reject):
    '''ESI is the real native incoming Hero; never load actor as a pointer.'''

    c.emit(b';5')
    c.u32(ctx.data + ctx.offsets['actor'])
    c.branch(b'\x0f\x85', reject)
    c.emit(b'\x81\xfe')
    c.u32(65536)
    c.branch(b'\x0f\x82', reject)
    c.emit(b'\x81\xfe')
    c.u32(2147483648)
    c.branch(b'\x0f\x83', reject)
    c.emit(b'\xf7\xc6')
    c.u32(3)
    c.branch(b'\x0f\x85', reject)
    c.emit(b'\x8bV\x04\x85\xd2')
    c.branch(b'\x0f\x84', reject)
    c.emit(b';\x15')
    c.u32(ctx.data + ctx.offsets['handler'])
    c.branch(b'\x0f\x85', reject)

def _tracked(c, ctx, reject):
    c.emit(b'\x83=')
    c.u32(_offset(ctx, 'summon_tracking', TRACKING_OFFSET))
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', reject)
    _owner(c, ctx, reject)

def _lease_enter(c, ctx):
    """Inside PUSHFD/PUSHAD, ESI=this, [EBP-4]=local ticket initially zero.

    Count every owned call, including tracking=0, so initialization cannot copy
    native three slots in the middle of a native-only management operation.
    An exclusive broker holder must reject nonzero inflight and release its
    gate immediately; waiting for inflight while holding the gate deadlocks a
    different thread's nested getter. Same native TEB thread is reentrant.
    """

    gate = _offset(ctx, 'summon_gate', GATE_OFFSET)
    thread = _offset(ctx, 'summon_gate_thread', GATE_THREAD_OFFSET)
    count = _offset(ctx, 'summon_inflight', INFLIGHT_OFFSET)
    _owner(c, ctx, 'lease_done')
    c.mark('lease_retry')
    c.emit(b'3\xc0\xba\x01\x00\x00\x00\xf0\x0f\xb1\x15')
    c.u32(gate)
    c.branch(b'\x0f\x84', 'lease_acquired')
    c.emit(b'\x83\xf8\x01')
    c.branch(b'\x0f\x85', 'lease_done')
    c.emit(b'd\xa1$\x00\x00\x00\x85\xc0')
    c.branch(b'\x0f\x84', 'lease_pause')
    c.emit(b';\x05')
    c.u32(thread)
    c.branch(b'\x0f\x84', 'lease_nested')
    c.mark('lease_pause')
    c.emit(b'\xf3\x90')
    c.branch(b'\xe9', 'lease_retry')
    c.mark('lease_acquired')
    c.emit(b'd\xa1$\x00\x00\x00\xa3')
    c.u32(thread)
    _owner(c, ctx, 'lease_release')
    c.emit(b'\xf0\xff\x05')
    c.u32(count)
    c.emit(b'\xc7E\xfc\x01\x00\x00\x00')
    c.mark('lease_release')
    c.emit(b'\xc7\x05')
    c.u32(thread)
    c.u32(0)
    c.emit(b'\xc7\x05')
    c.u32(gate)
    c.u32(0)
    c.branch(b'\xe9', 'lease_done')
    c.mark('lease_nested')
    _owner(c, ctx, 'lease_done')
    c.emit(b'\xf0\xff\x05')
    c.u32(count)
    c.emit(b'\xc7E\xfc\x01\x00\x00\x00')
    c.mark('lease_done')

def _lease_exit(c, ctx):
    c.emit(b'\x83}\xfc\x01')
    c.branch(b'\x0f\x85', 'lease_exit')
    c.emit(b'\xf0\xff\r')
    c.u32(_offset(ctx, 'summon_inflight', INFLIGHT_OFFSET))
    c.mark('lease_exit')

def _current(c, ctx, reject, *, extra=False):
    '''New capabilities only: ESI actual Hero, EAX resulting 1..15 limit.'''

    start = ctx.va(HERO_SLOTS)
    if start <= ctx.hero_slot < start + 64:
        if ctx.hero_slot % 4:
            raise ValueError('invalid current Hero slot')
    c.emit(b'\x83=')
    c.u32(ctx.data + ctx.offsets['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', reject)
    c.emit(b'\x81=')
    c.u32(ctx.va(SERVER_MODE))
    c.u32(1)
    c.branch(b'\x0f\x85', reject)
    c.emit(b';5')
    c.u32(ctx.data + ctx.offsets['actor'])
    c.branch(b'\x0f\x85', reject)
    c.emit(b'\x81\xfe')
    c.u32(65536)
    c.branch(b'\x0f\x82', reject)
    c.emit(b'\x81\xfe')
    c.u32(2147483648)
    c.branch(b'\x0f\x83', reject)
    c.emit(b'\xf7\xc6')
    c.u32(3)
    c.branch(b'\x0f\x85', reject)
    c.emit(b'\x81=')
    c.u32(ctx.data + ctx.offsets['actor_slot'])
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', reject)
    c.emit(b';5')
    c.u32(ctx.hero_slot)
    c.branch(b'\x0f\x85', reject)
    c.emit(b'\x81>')
    c.u32(ctx.va(HERO_VTABLE))
    c.branch(b'\x0f\x85', reject)
    c.emit(b'\x83~\x0c\x01')
    c.branch(b'\x0f\x85', reject)
    c.emit(b'\x8bV\x04\x85\xd2')
    c.branch(b'\x0f\x84', reject)
    c.emit(b';\x15')
    c.u32(ctx.data + ctx.offsets['handler'])
    c.branch(b'\x0f\x85', reject)
    c.emit(b'\x80~\x10\x02')
    c.branch(b'\x0f\x85', reject)
    c.emit(b'\x80\xbe')
    c.u32(372)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', reject)
    c.emit(b'\x83~\x1c\x05')
    c.branch(b'\x0f\x84', reject)
    c.emit(b'\xa1')
    c.u32(ctx.data + ctx.offsets['summon_limit'])
    c.emit(b'\x83\xf8' + bytes([4 if extra else 1]))
    c.branch(b'\x0f\x82', reject)
    c.emit(b'\x83\xf8\x0f')
    c.branch(b'\x0f\x87', reject)
    if extra:
        c.emit(b'\x83=')
        c.u32(_offset(ctx, 'summon_tracking', TRACKING_OFFSET))
        c.emit(b'\x01')
        c.branch(b'\x0f\x85', reject)
    c.emit(b'\x83=')
    c.u32(ctx.data + ctx.offsets['authorized'])
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', reject)

def _extra_cleanup(c, ctx, reject, *, hook_name):
    c.emit(b'\x83=')
    c.u32(_offset(ctx, 'summon_cleanup_extras', CLEANUP_EXTRAS_OFFSET))
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', reject)
    c.emit(b'\x83=')
    c.u32(_offset(ctx, 'summon_gate', GATE_OFFSET))
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', reject)
    c.emit(b'd\xa1$\x00\x00\x00\x85\xc0')
    c.branch(b'\x0f\x84', reject)
    c.emit(b';\x05')
    c.u32(_offset(ctx, 'summon_gate_thread', GATE_THREAD_OFFSET))
    c.branch(b'\x0f\x85', reject)
    current_index = next((i for i, spec in enumerate(HOOKS) if spec.name == hook_name))
    kill_index = next((i for i, spec in enumerate(HOOKS) if spec.name == 'expanded_summons_kill_entry'))
    kill_ctx = HookContext(ctx.base, ctx.code + (kill_index - current_index) * 4096, ctx.data, ctx.trampoline, ctx.hero_slot, ctx.offsets)
    _, native_return = _management_code(kill_ctx, argc=0)
    c.emit(b'\x81}\x04')
    c.u32(native_return)
    c.branch(b'\x0f\x85', reject)
    c.emit(b'\xa1')
    c.u32(_offset(ctx, 'summon_cleanup_return', CLEANUP_RETURN_OFFSET))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', reject)
    c.emit(b'\x8bU\x00;\xd5')
    c.branch(b'\x0f\x86', reject)
    c.emit(b'\x8b\xca+\xcd\x81\xf9')
    c.u32(4096)
    c.branch(b'\x0f\x87', reject)
    c.emit(b'\xf7\xc2')
    c.u32(3)
    c.branch(b'\x0f\x85', reject)
    c.emit(b';B\x04')
    c.branch(b'\x0f\x85', reject)

def _saved_constant(c, reg, value):
    c.emit(b'\xc7D$' + bytes([_SAVED[reg]]))
    c.u32(value)

def build_cap(ctx):
    c = _Code(ctx.code)
    c.emit(b'\x9c`')
    _hero(c, 'ecx')
    _current(c, ctx, 'native')
    c.emit(b'\x83|$<\x00')
    c.branch(b'\x0f\x8e', 'native')
    c.emit(b'\x89D$<\xff\x05')
    c.u32(ctx.data + ctx.offsets['summon_count'])
    c.mark('native')
    c.emit(b'a\x9d')
    c.jump(ctx.va(GET_SLAVE_COUNT))
    return c.finish()

def _management_code(ctx, *, argc):
    '''Hold an owned-call lease for every full native return path.'''

    c = _Code(ctx.code)
    c.emit(b'U\x8b\xec\x83\xec\x04\xc7E\xfc\x00\x00\x00\x00\x9c`')
    _hero(c, 'ecx')
    _lease_enter(c, ctx)
    c.emit(b'a\x9d')
    for index in range(argc - 1, -1, -1):
        c.emit(b'\xffu' + bytes([8 + index * 4]))
    c.call(ctx.trampoline)
    native_return = ctx.code + len(c.data)
    c.emit(b'\x9c`')
    _lease_exit(c, ctx)
    c.emit(b'a\x9d\x8b\xe5]')
    c.emit(b'\xc2' + struct.pack('<H', argc * 4) if argc else b'\xc3')
    return c.finish(), native_return

def _management_entry(ctx, *, argc):
    return _management_code(ctx, argc=argc)[0]

def build_creation_entry(ctx):
    return _management_entry(ctx, argc=1)

def _base(ctx, *, original, continuation, hero, output, creation=False, cleanup=False):
    c = _Code(ctx.code)
    c.emit(original)
    c.emit(b'\x9c`')
    _hero(c, hero)
    if creation:
        _current(c, ctx, 'done', extra=True)
    else:
        _tracked(c, ctx, 'done')
    _saved_constant(c, output, _slots(ctx))
    if cleanup:
        _extra_cleanup(c, ctx, 'done', hook_name='expanded_summons_kill_base')
        _saved_constant(c, output, _slots(ctx) + 12)
    c.mark('done')
    c.emit(b'a\x9d')
    c.jump(ctx.va(continuation))
    return c.finish()

def _count(ctx, *, original, continuation, hero, output=None, local=None):
    c = _Code(ctx.code)
    c.emit(original)
    c.emit(b'\x9c`')
    _hero(c, hero)
    _tracked(c, ctx, 'done')
    if output:
        _saved_constant(c, output, 15)
    if local == 'esp18':
        c.emit(b'\xc7D$<\x0f\x00\x00\x00')
    if local == 'ebp10':
        c.emit(b'\xc7E\xf0\x0f\x00\x00\x00')
    c.mark('done')
    c.emit(b'a\x9d')
    c.jump(ctx.va(continuation))
    return c.finish()

def build_scan_bound(ctx):
    c = _Code(ctx.code)
    c.emit(b'\x89M\xb0\x9c`')
    c.emit(b'\x8d\x14\x8d')
    c.u32(_slots(ctx))
    c.emit(b';\xc2')
    c.branch(b'\x0f\x85', 'native')
    c.emit(b'a\x9d\x83\xf9\x0f')
    c.jump(ctx.va(4734575))
    c.mark('native')
    c.emit(b'a\x9d\x83\xf9\x03')
    c.jump(ctx.va(4734575))
    return c.finish()

def build_kill_bound(ctx):
    c = _Code(ctx.code)
    c.emit(b'\x89]\xb0\x9c`')
    _hero(c, 'edi')
    _tracked(c, ctx, 'native')
    _extra_cleanup(c, ctx, 'full', hook_name='expanded_summons_kill_bound')
    c.emit(b'\x83\xfb\x0c')
    c.branch(b'\x0f\x8c', 'extra_finish')
    c.emit(b'\xff\x05')
    c.u32(_offset(ctx, 'summon_cleanup_count', CLEANUP_COUNT_OFFSET))
    c.mark('extra_finish')
    c.emit(b'a\x9d\x83\xfb\x0c')
    c.jump(ctx.va(4737442))
    c.mark('full')
    c.emit(b'a\x9d\x83\xfb\x0f')
    c.jump(ctx.va(4737442))
    c.mark('native')
    c.emit(b'a\x9d\x83\xfb\x03')
    c.jump(ctx.va(4737442))
    return c.finish()

def build_skill_bound(ctx):
    c = _Code(ctx.code)
    c.emit(b'\x89E\x84\x9c`')
    _hero(c, 'edi')
    _tracked(c, ctx, 'native')
    c.emit(b'a\x9d\x83\xf8\x0f')
    c.jump(ctx.va(4689915))
    c.mark('native')
    c.emit(b'a\x9d\x83\xf8\x03')
    c.jump(ctx.va(4689915))
    return c.finish()

def build_store(ctx):
    c = _Code(ctx.code)
    c.emit(b'\x9c`')
    _hero(c, 'ebx')
    c.emit(b'\x83\xf8\x03')
    c.branch(b'\x0f\x82', 'native_first')
    c.emit(b'\x83\xf8\x0f')
    c.branch(b'\x0f\x83', 'abort')
    _tracked(c, ctx, 'abort')
    c.emit(b'\x8bD$\x1c\x8bT$\x04\x89\x14\x85')
    c.u32(_slots(ctx))
    c.emit(b'a\x9d')
    c.jump(ctx.va(4735236))
    c.mark('native_first')
    c.emit(b'\x8bT$\x04\x89\x94\x86')
    c.u32(17072)
    _tracked(c, ctx, 'done')
    c.emit(b'\x8bD$\x1c\x8bT$\x04\x89\x14\x85')
    c.u32(_slots(ctx))
    c.mark('done')
    c.emit(b'a\x9d')
    c.jump(ctx.va(4735236))
    c.mark('abort')
    c.emit(b'a\x9d')
    c.jump(ctx.va(4736546))
    return c.finish()

def build_failure(ctx):
    c = _Code(ctx.code)
    c.emit(b'\x9c`')
    _hero(c, 'ebp54')
    _tracked(c, ctx, 'done')
    c.emit(b'\xfft$\x04\x8b\xce')
    c.call(ctx.va(CLEAR_SLAVE))
    c.mark('done')
    c.emit(b'a\x9d\x8b\x06\x8b\xcej\x01')
    c.jump(ctx.va(4736552))
    return c.finish()

def build_kill_mirror(ctx):
    c = _Code(ctx.code)
    c.emit(b'\xc7\x01\x00\x00\x00\x00\x9c`')
    _hero(c, 'edi')
    _tracked(c, ctx, 'done')
    c.emit(b'\x8b\xc1-')
    c.u32(_slots(ctx))
    c.emit(b'\x83\xf8\x0c')
    c.branch(b'\x0f\x83', 'done')
    c.emit(b'\xf7\xc0')
    c.u32(3)
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\xc7\x84\x06')
    c.u32(17072)
    c.u32(0)
    c.mark('done')
    c.emit(b'a\x9d')
    c.jump(ctx.va(4736696))
    return c.finish()

def _entry(ctx, *, operation):
    '''Execute original getter/state2 first, with its own argument ABI.'''

    argc = 0 if operation == 'count' else 1
    c = _Code(ctx.code)
    c.emit(b'U\x8b\xec\x83\xec\x04\xc7E\xfc\x00\x00\x00\x00V\x8b\xf1\x9c`')
    _lease_enter(c, ctx)
    c.emit(b'a\x9d')
    if argc:
        c.emit(b'\xffu\x08')
    c.call(ctx.trampoline)
    c.emit(b'\x9c`')
    _tracked(c, ctx, 'done')
    if operation == 'count':
        c.emit(b'3\xc0\xb9')
        c.u32(_slots(ctx))
        c.emit(b'\xba\x0f\x00\x00\x00')
        c.mark('loop')
        c.emit(b'\x839\x00')
        c.branch(b'\x0f\x84', 'next')
        c.emit(b'@')
        c.mark('next')
        c.emit(b'\x83\xc1\x04J')
        c.branch(b'\x0f\x85', 'loop')
        c.emit(b'\x89D$\x1c')
    elif operation == 'get':
        c.emit(b'\x8bE\x08\x83\xf8\x0f')
        c.branch(b'\x0f\x83', 'done')
        c.emit(b'\x8b\x04\x85')
        c.u32(_slots(ctx))
        c.emit(b'\x89D$\x1c')
    elif operation == 'clear':
        c.emit(b'\x8b}\x083\xc0\xb9')
        c.u32(_slots(ctx))
        c.mark('loop')
        c.emit(b'99')
        c.branch(b'\x0f\x85', 'next')
        c.emit(b'\xc7\x01\x00\x00\x00\x00\x83\xf8\x03')
        c.branch(b'\x0f\x83', 'set_true')
        c.emit(b'\xc7\x84\x86')
        c.u32(17072)
        c.u32(0)
        c.mark('set_true')
        c.emit(b'\xc6D$\x1c\x01')
        c.mark('next')
        c.emit(b'@\x83\xc1\x04\x83\xf8\x0f')
        c.branch(b'\x0f\x82', 'loop')
    elif operation == 'state2':
        c.emit(b'\xb9')
        c.u32(_slots(ctx) + 12)
        c.emit(b'\xba\x0c\x00\x00\x00')
        c.mark('loop')
        c.emit(b'\x8b\x01\x85\xc0')
        c.branch(b'\x0f\x84', 'next')
        c.emit(b'\xc7@\x1c\x02\x00\x00\x00')
        c.mark('next')
        c.emit(b'\x83\xc1\x04J')
        c.branch(b'\x0f\x85', 'loop')
    c.mark('done')
    _lease_exit(c, ctx)
    c.emit(b'a\x9d^\x8b\xe5]')
    c.emit(b'\xc2\x04\x00' if argc else b'\xc3')
    return c.finish()

def build_dead_clear(ctx):
    c = _Code(ctx.code)
    c.emit(b'\x9c`')
    _hero(c, 'edx')
    _tracked(c, ctx, 'native')
    c.emit(b'W\x8b\xce')
    c.call(ctx.va(CLEAR_SLAVE))
    c.emit(b'a\x9d')
    c.jump(ctx.va(4500029))
    c.mark('native')
    c.emit(b'a\x9d')
    c.jump(ctx.trampoline)
    return c.finish()

def build_forced_target(ctx):
    c = _Code(ctx.code)
    c.emit(b'\x9c`')
    _hero(c, 'ebx')
    _tracked(c, ctx, 'native')
    c.emit(b'\x8bT$\x04\xbf')
    c.u32(_slots(ctx))
    c.emit(b'\xbb\x0f\x00\x00\x003\xc0')
    c.mark('loop')
    c.emit(b'\x8b\x0f\x85\xc9')
    c.branch(b'\x0f\x84', 'next')
    c.emit(b'\x89\x91\x84\x01\x00\x00\x85\xd2\x0f\x95\x81t\x01\x00\x00\xb0\x01')
    c.mark('next')
    c.emit(b'\x83\xc7\x04K')
    c.branch(b'\x0f\x85', 'loop')
    c.emit(b'\x84\xc0')
    c.branch(b'\x0f\x84', 'empty')
    c.emit(b'\xc6D$\x1c\x01a\x9d')
    c.jump(ctx.va(4870721))
    c.mark('empty')
    c.emit(b'\xc6D$\x1c\x00a\x9d')
    c.jump(ctx.va(4870744))
    c.mark('native')
    c.emit(b'a\x9d')
    c.jump(ctx.trampoline)
    return c.finish()

def _spec(name, va, raw, builder):
    return HookSpec('expanded_summons_' + name, 'server', va, bytes.fromhex(raw), builder)

_BASES = (('scan_base', 4734546, '8d82b0420000', 4734552, 'edx', 'eax', True, False), ('kill_base', 4736624, '8d8fb0420000', 4736630, 'edi', 'ecx', False, True), ('target_base', 4737559, '8d91b0420000', 4737565, 'ecx', 'edx', False, False), ('follow_base', 4744696, '8d82b0420000', 4744702, 'edx', 'eax', False, False), ('toggle_base', 4826929, '8db1b0420000', 4826935, 'ecx', 'esi', False, False), ('reposition_base', 4827244, '8d82b0420000', 4827250, 'edx', 'eax', False, False), ('notify_base', 4662789, '8dbbb0420000', 4662795, 'ebx', 'edi', False, False))
_COUNTS = (('target_count', 4737566, 'bf03000000', 4737571, 'ecx', 'edi', None), ('follow_count', 4744706, 'b903000000c744241803000000', 4744719, 'esp14', 'ecx', 'esp18'), ('toggle_count', 4826941, 'b903000000', 4826946, 'ebp18', 'ecx', None), ('reposition_count', 4827217, 'b903000000', 4827222, 'ebp18', 'ecx', None), ('reposition_local', 4827253, 'c745f003000000', 4827260, 'ebp18', None, 'ebp10'), ('notify_count', 4662802, 'be03000000', 4662807, 'ebx', 'esi', None))
CAP_HOOKS = tuple((HookSpec('taoist_summon_limit_' + str(i), 'server', va, b'\xe8' + struct.pack('<i', GET_SLAVE_COUNT - va - 5), build_cap, opcode=232, target=GET_SLAVE_COUNT) for i, va in enumerate((4771393, 4771453, 4771517))))
HOOKS = CAP_HOOKS + (_spec('creation_entry', 4734496, '558bec6aff', build_creation_entry),) + tuple((_spec(name, va, raw, partial(_base, original=bytes.fromhex(raw), continuation=end, hero=hero, output=output, creation=creation, cleanup=cleanup)) for name, va, raw, end, hero, output, creation, cleanup in _BASES)) + tuple((_spec(name, va, raw, partial(_count, original=bytes.fromhex(raw), continuation=end, hero=hero, output=output, local=local)) for name, va, raw, end, hero, output, local in _COUNTS)) + (_spec('scan_bound', 4734569, '894db083f903', build_scan_bound), _spec('kill_bound', 4737436, '895db083fb03', build_kill_bound), _spec('skill66_bound', 4689909, '89458483f803', build_skill_bound), _spec('store', 4735229, '89b483b0420000', build_store), _spec('failed_creation', 4736546, '8b068bce6a01', build_failure), _spec('kill_mirror', 4736690, 'c70100000000', build_kill_mirror), _spec('get_count', GET_SLAVE_COUNT, '33c0ba01000000', partial(_entry, operation='count')), _spec('get_slave', GET_SLAVE, '558bec8b4508', partial(_entry, operation='get')), _spec('clear_slave', CLEAR_SLAVE, '558bec568b7508', partial(_entry, operation='clear')), _spec('state2', 4734432, '8b81b0420000', partial(_entry, operation='state2')), _spec('dead_clear', 4499997, '8d8ab0420000', build_dead_clear), _spec('forced_target', 4870628, '8b8bb0420000', build_forced_target), _spec('kill_entry', KILL_ALL_SLAVES, '558bec6aff', partial(_management_entry, argc=0)), _spec('target_entry', 4737552, '558bec568b7508', partial(_management_entry, argc=1)), _spec('follow_entry', 4744640, '558bec83e4f8', partial(_management_entry, argc=0)), _spec('toggle_entry', 4826880, '558bec6aff', partial(_management_entry, argc=1)), _spec('reposition_entry', 4827168, '558bec6aff', partial(_management_entry, argc=1)), _spec('notify_entry', 4661584, '558bec6aff', partial(_management_entry, argc=1)), _spec('spell_entry', 4681760, '558bec6aff', partial(_management_entry, argc=2)), _spec('forced_target_entry', 4870432, '558bec6aff', partial(_management_entry, argc=1)))
SERVER_HOOKS = HOOKS
