'''Pure current-player map-click authorization for virtual teleport rings.

The lifecycle manager supplies the verified GM mirror. The existing map dialog
uses its native GM coordinate operation instead of the physical-ring operation
for that actor only. Native input, coordinates, walkability, serialization and
server GM permissions remain in control; no physical ring is fabricated.
'''

from __future__ import annotations
from boost_common import HookSpec
from caster_boost import _Code
CLIENT_SHA256 = '296ffd484090bf8b1f5b09a65f9bba82ca071e4e6fb39c4783572c3d718c6967'
TELEPORT = 8
RING_FLAGS_OFFSET = 56
MAP_RING_VA = 5232709
MAP_RING_BYTES = bytes.fromhex('0fb655db85d2')
MAP_REQUEST_VA = 5232866
MAP_REQUEST_BYTES = bytes.fromhex('c7857cffffff01000000')

def _scope(c, ctx):
    '''Branch to ``done`` unless the live current player matches authorization.'''

    field = lambda name: ctx.data + ctx.offsets[name]
    c.emit(b'\x83=')
    c.u32(field('authorized'))
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\xf7\x05')
    c.u32(ctx.data + ctx.offsets.get('ring_flags', RING_FLAGS_OFFSET))
    c.u32(TELEPORT)
    c.branch(b'\x0f\x84', 'done')
    c.emit(b'\x8b5')
    c.u32(ctx.va(7901792))
    c.emit(b'\x85\xf6')
    c.branch(b'\x0f\x84', 'done')
    c.emit(b';5')
    c.u32(field('actor'))
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\xa1')
    c.u32(ctx.va(7901724))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'done')
    c.emit(b'\x83\xb8')
    c.u32(376)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\xa1')
    c.u32(ctx.va(13186636))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'done')
    c.emit(b'9p0')
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x8bF,;\x05')
    c.u32(field('handler'))
    c.branch(b'\x0f\x85', 'done')
    c.emit(b'\x80\xbe')
    c.u32(1886)
    c.emit(b'\x03')
    c.branch(b'\x0f\x87', 'done')

def _finish(c):
    result = c.finish()
    if len(result) >= 2560:
        raise ValueError('client map-ring hook exceeds slot')
    return result

def build_map_ring(ctx):
    '''Preserve the native frame/registers, then execute movzx EDX/test EDX.

    EBP belongs to GameMapDlg::OnMouse. Its byte at -0x25 is the result of
    checking both actual ring slots. A false result can become true only for
    the current, logged-in GM actor; a true physical ring result is preserved.
    The stolen instructions have no absolute operands or relative branches.
    '''

    c = _Code(ctx.code)
    c.emit(b'\x9c`')
    _scope(c, ctx)
    c.emit(b'\xc6E\xdb\x01')
    c.mark('done')
    c.emit(b'a\x9d')
    c.jump(ctx.trampoline)
    return _finish(c)

def build_map_request(ctx):
    '''Use GM op7 in the existing request, preserving original op1 otherwise.

    The original constructor and current handler have already been populated.
    Only the operation DWORD is overridden; the native coordinate packer and
    send path follow untouched. MOV does not change flags or any register.
    '''

    c = _Code(ctx.code)
    c.emit(MAP_REQUEST_BYTES)
    c.emit(b'\x9c`')
    _scope(c, ctx)
    c.emit(b'\xc7\x85|\xff\xff\xff\x07\x00\x00\x00')
    c.mark('done')
    c.emit(b'a\x9d')
    c.jump(ctx.va(MAP_REQUEST_VA) + len(MAP_REQUEST_BYTES))
    return _finish(c)

HOOKS = HookSpec('client-ring-map-teleport', 'client', MAP_RING_VA, MAP_RING_BYTES, build_map_ring), HookSpec('client-ring-map-gm-request', 'client', MAP_REQUEST_VA, MAP_REQUEST_BYTES, build_map_request)
