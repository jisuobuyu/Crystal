'''Pure x86 cost-hook generation for the exact 3.11.01 executables.

This module neither opens processes nor installs patches. A lifecycle owner must
validate executable hashes/entry bytes, keep both data headers authorized only
for the current GM actor, and retire the hooks on logout, GM-off or disconnect.
Only the return value of the original mana-cost getter can change. Native skill
selection, damage, cooldown, materials and synchronization remain in the game.
'''

from __future__ import annotations
from dataclasses import dataclass
import struct
from boost_common import (HookSpec as ManagedHookSpec, FLAG_MAGE_MANA, FLAG_TAO_MANA, FLAG_ASSASSIN_MANA)
CLIENT_SHA256 = '296ffd484090bf8b1f5b09a65f9bba82ca071e4e6fb39c4783572c3d718c6967'
SERVER_SHA256 = '53dd301ebe8c9cc763f1d649231f46ecf4b9a714b318d907e18fa211854c4e69'
MAGE_SKILLS = range(29, 46)
ASSASSIN_DOUBLE_SKILL = 84

@dataclass(frozen=True)
class HookSpec:
    side: 'str'
    va: 'int'
    exact_bytes: 'bytes'
    sha256: 'str'
    name: 'str' = 'magic_cost'
    @property
    def stolen_length(self):
        return len(self.exact_bytes)


CLIENT_COST = HookSpec('client', 5727424, bytes.fromhex('558bec83ec14'), CLIENT_SHA256)
SERVER_COST = HookSpec('server', 4680384, bytes.fromhex('558bec6aff'), SERVER_SHA256)
HOOK_SPECS = CLIENT_COST, SERVER_COST

@dataclass(frozen=True)
class CostDataLayout:
    """Offsets into a manager-owned header, all uint32 except optional stats.

    actor means this side's GamePlayer/Hero pointer. authorized must be exactly
    one. Client GM authority is mirrored by the lifecycle owner; server also
    checks the live native GM byte. Stats are optional uint32 offsets.
    """

    actor: 'int' = 0
    handler: 'int' = 4
    authorized: 'int' = 8
    flags: 'int' = 12
    overrides: 'int | None' = None
    last_skill: 'int | None' = None
    mana_jobs: 'int | None' = None

DEFAULT_LAYOUT = CostDataLayout()
DEFAULT_MAGE_MASK = 1
DEFAULT_ASSASSIN_MASK = 2

class _Code:
    '''Small local assembler; keeps this module independent of Win32 imports.'''

    def __init__(self, address):
        self.address, self.data, self.labels, self.fixups = address, bytearray(), {}, []

    def emit(self, value):
        self.data.extend(value)

    def u32(self, value):
        self.emit(struct.pack('<I', value & 4294967295))

    def mark(self, name):
        self.labels[name] = len(self.data)

    def branch(self, opcode, label):
        self.emit(opcode)
        self.fixups.append((len(self.data), label))
        self.u32(0)

    def call(self, target):
        self.emit(b'\xe8')
        self.emit(struct.pack('<i', target - self.address - len(self.data) - 4))

    def jump(self, target):
        self.emit(b'\xe9')
        self.emit(struct.pack('<i', target - self.address - len(self.data) - 4))

    def finish(self):
        for offset, label in self.fixups:
            struct.pack_into('<i', self.data, offset, self.labels[label] - offset - 4)
        return bytes(self.data)


def _address(value, name):
    if type(value) is int:
        if not 65536 <= value <= 4294967295:
            raise ValueError(name + ' must be a valid 32-bit address')
    return value

def _validate_layout(layout, data_va):
    offsets = [layout.actor, layout.handler, layout.authorized, layout.flags]
    offsets += [value for value in (layout.overrides, layout.last_skill, layout.mana_jobs) if value is not None]
    if any((type(value) is not int or value < 0 or value % 4 or value > 4095 for value in offsets)) or len(set(offsets)) != len(offsets) or data_va + max(offsets) + 3 > 4294967295:
        raise ValueError('cost header offsets must be distinct aligned uint32 fields')

def build_trampoline(spec, address, module_base):
    '''Both stolen prefixes contain complete instructions and no relocation.'''

    if spec not in HOOK_SPECS:
        raise ValueError('unknown mana-cost hook spec')
    _address(address, 'trampoline')
    _address(module_base, 'module base')
    c = _Code(address)
    c.emit(spec.exact_bytes)
    c.jump(module_base + spec.va - 4194304 + spec.stolen_length)
    return c.finish()

def build_cost_hook(spec, code_va, data_va, module_base, trampoline_va, *, hero_slot=None, layout=DEFAULT_LAYOUT, mage_mask=DEFAULT_MAGE_MASK, assassin_mask=DEFAULT_ASSASSIN_MASK, tao_mask=0, all_mana_mask=0):
    """Build thiscall(actor, MagicDetail/UserMagic*) -> int, with native ret4.

    Mage flag: learned original skills 29..45. Assassin flag: learned 84 only.
    Optional all_mana_mask expands to each job's original skill range, but is
    disabled by default. Flags do not teach skills or enable the twin toggle.
    The wrapper always calls the original getter first. Positive costs alone
    can become zero; zero/negative native results and all failed guards pass
    through. Original EFLAGS and volatile-register outputs are preserved.
    """

    if spec not in HOOK_SPECS:
        raise ValueError('unknown mana-cost hook spec')
    for value, name in (code_va, 'code'), (data_va, 'data'), (module_base, 'module base'), (trampoline_va, 'trampoline'):
        _address(value, name)
    _validate_layout(layout, data_va)
    masks = mage_mask, assassin_mask, tao_mask, all_mana_mask
    if any((type(value) is not int or not 0 <= value <= 4294967295 for value in masks)):
        raise ValueError('feature masks must be uint32 values')
    if any((first & second for index, first in enumerate(masks) for second in masks[index + 1:])):
        raise ValueError('mana feature masks must not overlap')
    if spec.side == 'server':
        _address(hero_slot, 'live Hero slot')
    va = lambda preferred: module_base + preferred - 4194304
    field = lambda offset: data_va + offset
    c = _Code(code_va)
    c.emit(b'U\x8b\xecVW\x8b\xf1\x8b}\x08W')
    c.call(trampoline_va)
    c.emit(b'\x9c`\x85\xc0')
    c.branch(b'\x0f\x8e', 'done')
    c.emit(b'\x83=')
    c.u32(field(layout.authorized))
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b';5')
    c.u32(field(layout.actor))
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x85\xf6')
    c.branch(b'\x0f\x84', 'done')
    if spec.side == 'client':
        c.emit(b';5')
        c.u32(va(7901792))
        c.branch(b'\x0f\x85', 'done')
        c.emit(b'\xa1')
        c.u32(va(7901724))
        c.emit(b'\x85\xc0')
        c.branch(b'\x0f\x84', 'done')
        c.emit(b'\x83\xb8')
        c.u32(376)
        c.emit(b'\x01')
        c.branch(b'\x0f\x85', 'done')
        c.emit(b'\xa1')
        c.u32(va(13186636))
        c.emit(b'\x85\xc0')
        c.branch(b'\x0f\x84', 'done')
        c.emit(b'9p0')
        c.branch(b'\x0f\x85', 'done')
        c.emit(b'\x8bF,;\x05')
        c.u32(field(layout.handler))
        c.branch(b'\x0f\x85', 'done')
        c.emit(b'\x0f\xb6\x9e')
        c.u32(1886)
        c.emit(b'\x0f\xb7W\x0e')
    else:
        c.emit(b'\x81=')
        c.u32(va(6155108))
        c.u32(1)
        c.branch(b'\x0f\x85', 'done')
        c.emit(b';5')
        c.u32(hero_slot)
        c.branch(b'\x0f\x85', 'done')
        c.emit(b'\x81>')
        c.u32(va(5884676))
        c.branch(b'\x0f\x85', 'done')
        c.emit(b'\x8bF\x04;\x05')
        c.u32(field(layout.handler))
        c.branch(b'\x0f\x85', 'done')
        c.emit(b'\x83~\x0c\x01')
        c.branch(b'\x0f\x85', 'done')
        c.emit(b'\x80\xbe')
        c.u32(372)
        c.emit(b'\x01')
        c.branch(b'\x0f\x85', 'done')
        c.emit(b'\x83\xbe')
        c.u32(17056)
        c.emit(b'\x00')
        c.branch(b'\x0f\x84', 'done')
        c.emit(b'\x0f\xb6^\x10\x8b\x07\x85\xc0')
        c.branch(b'\x0f\x84', 'done')
        c.emit(b'\x8b\x10')
    c.emit(b'\x8b\r')
    c.u32(field(layout.flags))
    job_ranges = ((0, 6, 6), (1, 29, 45), (2, 56, 72), (3, 84, 84))
    if layout.mana_jobs is not None:
        for job, _, _ in job_ranges:
            c.emit(b'\x83\xfb' + bytes([job]))
            c.branch(b'\x0f\x85', 'mana_job_next_' + str(job))
            c.emit(b'\xf7\x05')
            c.u32(field(layout.mana_jobs))
            c.u32(1 << job)
            c.branch(b'\x0f\x85', 'mana_job_' + str(job))
            c.mark('mana_job_next_' + str(job))
    if all_mana_mask:
        c.emit(b'\xf7\xc1')
        c.u32(all_mana_mask)
        c.branch(b'\x0f\x85', 'job_range')
    c.emit(b'\x83\xfb\x01')
    c.branch(b'\x0f\x85', 'assassin')
    c.emit(b'\xf7\xc1')
    c.u32(mage_mask)
    c.branch(b'\x0f\x84', 'done')
    c.emit(b'\x83\xfa\x1d')
    c.branch(b'\x0f\x82', 'done')
    c.emit(b'\x83\xfa-')
    c.branch(b'\x0f\x87', 'done')
    c.branch(b'\xe9', 'learned')
    c.mark('assassin')
    c.emit(b'\x83\xfb\x03')
    c.branch(b'\x0f\x85', 'tao')
    c.emit(b'\xf7\xc1')
    c.u32(assassin_mask)
    c.branch(b'\x0f\x84', 'done')
    c.emit(b'\x83\xfaT')
    c.branch(b'\x0f\x85', 'done')
    c.branch(b'\xe9', 'learned')
    c.mark('tao')
    if tao_mask:
        c.emit(b'\x83\xfb\x02')
        c.branch(b'\x0f\x85', 'done')
        c.emit(b'\xf7\xc1')
        c.u32(tao_mask)
        c.branch(b'\x0f\x84', 'done')
        c.emit(b'\x83\xfa8')
        c.branch(b'\x0f\x82', 'done')
        c.emit(b'\x83\xfaH')
        c.branch(b'\x0f\x87', 'done')
        c.branch(b'\xe9', 'learned')
    else:
        c.branch(b'\xe9', 'done')
    if layout.mana_jobs is not None:
        for job, low, high in job_ranges:
            c.mark('mana_job_' + str(job))
            c.emit(b'\x83\xfa' + bytes([low]))
            c.branch(b'\x0f\x82', 'done')
            c.emit(b'\x83\xfa' + bytes([high]))
            c.branch(b'\x0f\x87', 'done')
            c.branch(b'\xe9', 'learned')
    if all_mana_mask:
        c.mark('job_range')
        for job, low, high in ((0, 2, 15), (1, 29, 45), (2, 56, 72), (3, 83, 93)):
            c.emit(b'\x83\xfb' + bytes([job]))
            c.branch(b'\x0f\x85', 'job_next_' + str(job))
            c.emit(b'\x83\xfa' + bytes([low]))
            c.branch(b'\x0f\x82', 'done')
            c.emit(b'\x83\xfa' + bytes([high]))
            c.branch(b'\x0f\x87', 'done')
            c.branch(b'\xe9', 'learned')
            c.mark('job_next_' + str(job))
        c.branch(b'\xe9', 'done')
    c.mark('learned')
    c.emit(b'R\x8b\xce')
    c.call(va(5751600 if spec.side == 'client' else 4731440))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'done')
    c.emit(b';\xc7')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x0f\xb6P' + bytes([12 if spec.side == 'client' else 4]))
    c.emit(b'\x83\xfa\x01')
    c.branch(b'\x0f\x82', 'done')
    c.emit(b'\x83\xfa\x06')
    c.branch(b'\x0f\x87', 'done')
    c.emit(b'\x83=')
    c.u32(field(layout.authorized))
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'done')
    if layout.last_skill is not None:
        if spec.side == 'client':
            c.emit(b'\x0f\xb7G\x0e')
        else:
            c.emit(b'\x8b\x07\x8b\x00')
        c.emit(b'\xa3')
        c.u32(field(layout.last_skill))
    if layout.overrides is not None:
        c.emit(b'\xff\x05')
        c.u32(field(layout.overrides))
    c.emit(b'\xc7D$\x1c\x00\x00\x00\x00')
    c.mark('done')
    c.emit(b'a\x9d_^\xc9\xc2\x04\x00')
    code = c.finish()
    if len(code) > 1536:
        raise ValueError('mana-cost wrapper exceeds reserved 0x600 bytes')
    return code

def _build_managed(spec, ctx):
    offsets = ctx.offsets
    layout = CostDataLayout(actor=offsets['actor'], handler=offsets['handler'], authorized=offsets['authorized'], flags=offsets['flags'], overrides=offsets['mana_count'], mana_jobs=offsets['mana_jobs'])
    return build_cost_hook(spec, ctx.code, ctx.data, ctx.base, ctx.trampoline, hero_slot=ctx.hero_slot, layout=layout, mage_mask=FLAG_MAGE_MANA, assassin_mask=FLAG_ASSASSIN_MANA, tao_mask=FLAG_TAO_MANA)

def _build_client(ctx):
    return _build_managed(CLIENT_COST, ctx)

def _build_server(ctx):
    return _build_managed(SERVER_COST, ctx)

HOOKS = ManagedHookSpec('client_magic_cost', 'client', CLIENT_COST.va, CLIENT_COST.exact_bytes, _build_client), ManagedHookSpec('server_magic_cost', 'server', SERVER_COST.va, SERVER_COST.exact_bytes, _build_server)
