'''Fixed equipment-affix broker for the audited single-player 3.11.01 server.

The packet supplies an opaque one-use token. All addresses, schema and the full
old Context snapshot come from the local helper, never from packet fields.
Calls must be made by the existing authenticated native Hero request thread.
Retired broker pages are deliberately retained until the process exits.
'''

from __future__ import annotations
import secrets
import struct
from win32_memory import k32, _check
OPERATION = 254
PAGE_SIZE = 65536
HEADER = 3072
EXPECTED = 3200
COMMANDS = 4096
ITEM_SNAPSHOT = 3712
TEMP_CONTEXT = 4352
RULES = 4608
REBUILD_AFFIXES = 15104
REBUILD_TEMP = 15360
REBUILD_CODE = 16384
ITEM_CODE = 20480
IDENTIFY_CODE = 24576
TRANSFER_CODE = 26624
CLONE_CODE = 28672
STOCK_CODE = 32768
STORAGE_CODE = 57344
MAX_RECORDS = 32
MAX_COMMANDS = 10
SIGNATURES = {4629392: bytes.fromhex('558bec51538bd9b8abaaaa2a565733ff'), 4775600: bytes.fromhex('558bec518b450885c0750833c08be55dc20400'), 4775664: bytes.fromhex('558bec6aff68'), 4261024: bytes.fromhex('558bec83ec14538bd9568b7508578b3b'), 4260080: bytes.fromhex('558bec83ec18538bd9568b7508578b3b'), 4748576: bytes.fromhex('558bec6aff68'), 5063232: bytes.fromhex('81f9ff000000732384d20f89a1000000'), 4259664: bytes.fromhex('568bf1c70600000000'), 4259728: bytes.fromhex('558bec51568bf1'), 4774848: bytes.fromhex('558bec83ec08538b9934440000'), 4774976: bytes.fromhex('558bec6aff68'), 4607088: bytes.fromhex('568bf1f6465601'), 4607056: bytes.fromhex('f6415601740e'), 4776064: bytes.fromhex('558bec6aff68'), 4761392: bytes.fromhex('558bec6aff68')}

class _Code:
    def __init__(self, base):
        self.base, self.data, self.labels, self.fixups = base, bytearray(), {}, []

    def emit(self, data):
        self.data.extend(data)

    def u32(self, value):
        self.emit(struct.pack('<I', value & 4294967295))

    def push(self, value):
        self.emit(b'h')
        self.u32(value)

    def mark(self, label):
        self.labels[label] = len(self.data)

    def branch(self, opcode, label):
        self.emit(opcode)
        self.fixups.append((len(self.data), label))
        self.u32(0)

    def call(self, address):
        self.emit(b'\xe8')
        self.emit(struct.pack('<i', address - self.base - len(self.data) - 4))

    def local(self, label):
        self.branch(b'\xe8', label)

    def finish(self):
        for offset, label in self.fixups:
            struct.pack_into('<i', self.data, offset, self.labels[label] - offset - 4)
        return bytes(self.data)


def _meta(record):
    return int(record['dura']) | int(record['rate']) << 8 | int(record['range']) << 16

def _rules(definitions):
    '''Union rows allow edits; tier rows additionally bind new slot ID/grade.'''

    rows = []
    for definition in definitions:
        for kind in definition['poses']:
            for dura in sorted({b['dura'] for b in definition['bounds']}):
                bounds = [b for b in definition['bounds'] if b['dura'] == dura]
                meta = dura | definition['rate'] << 8 | int(definition['range']) << 16
                rows.append((definition['type'], kind, meta, min((b['low'] for b in bounds)), max((b['high'] for b in bounds)), 0))
            for index, bound in enumerate(definition['bounds']):
                meta = bound['dura'] | definition['rate'] << 8 | int(definition['range']) << 16
                rows.append((definition['type'], kind, meta, bound['low'], bound['high'], definition['id'] << 16 | int(bound.get('index', index))))
            continue
        continue
    return sorted(set(rows))

def build_broker(page, base, rules):
    '''Return actual x86; thiscall(Hero, opaque_token), ret4, EAX=success.'''

    va = lambda value: base + value - 4194304
    h = page + HEADER
    c = _Code(page)
    c.emit(b'U\x8b\xec\x83\xec\x1cSVW\x8b\xf1')
    c.emit(b'\xbf')
    c.u32(h)
    c.emit(b'\x83?\x01')
    c.branch(b'\x0f\x85', 'no_request')
    c.emit(b'\x8bE\x08;G\x04')
    c.branch(b'\x0f\x85', 'no_request')
    c.emit(b'9w\x08')
    c.branch(b'\x0f\x85', 'no_request')
    c.emit(b'\xb8\x01\x00\x00\x00\xba\x02\x00\x00\x00\xf0\x0f\xb1\x17')
    c.branch(b'\x0f\x85', 'no_request')
    c.emit(b'\xc7G,\x02\x00\x00\x00')
    c.emit(b'\x81=')
    c.u32(va(6155108))
    c.u32(1)
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x83~\x0c\x01')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x80\xbe')
    c.u32(372)
    c.emit(b'\x01')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x8bF\x04;G\x0c')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x8bG\x10=')
    c.u32(va(6085088))
    c.branch(b'\x0f\x82', 'reject')
    c.emit(b'=')
    c.u32(va(6085088) + 64)
    c.branch(b'\x0f\x83', 'reject')
    c.emit(b'\xa9\x03\x00\x00\x00')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'90')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x83\x7f@\x10')
    c.branch(b'\x0f\x84', 'storage_workbench')
    c.emit(b'\xffw\x14\x8b\xce')
    c.call(va(4629392))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'stale')
    c.emit(b'\x89E\xf0')
    for offset, key, destination, width in ((0, 6089300, 28, 4), (36, 6089235, 32, 1), (76, 6089244, 24, 4)):
        suffix = str(offset)
        c.emit(b'\x8bE\xf0\xf6@V\x01')
        c.branch(b'\x0f\x84', 'plain_' + suffix)
        c.emit((b'\x0f\xb6P' if width == 1 else b'\x8bP') + bytes([offset]))
        if width == 1:
            c.emit(b'\x0f\xb6\r')
        else:
            c.emit(b'\x8b\r')
        c.u32(va(key))
        c.call(va(5063232))
        c.branch(b'\xe9', 'decoded_' + suffix)
        c.mark('plain_' + suffix)
        c.emit((b'\x0f\xb6@' if width == 1 else b'\x8b@') + bytes([offset]))
        c.mark('decoded_' + suffix)
        if offset == 76:
            c.emit(b'\x0f\xb7\xc0')
        c.emit(b';G' + bytes([destination]))
        c.branch(b'\x0f\x85', 'stale')
        continue
    c.emit(b'\x83\x7f@\x0c')
    c.branch(b'\x0f\x84', 'stock_workbench')
    c.emit(b'\x83\x7f@\n')
    c.branch(b'\x0f\x84', 'clone_workbench')
    c.emit(b'\x83\x7f@\x08')
    c.branch(b'\x0f\x84', 'transfer_workbench')
    c.emit(b'\x83\x7f@\x04')
    c.branch(b'\x0f\x84', 'item_workbench')
    c.emit(b'\xf6G@\x01')
    c.branch(b'\x0f\x85', 'initial_context')
    c.emit(b'\xffw\x18\x8b\xce')
    c.call(va(4775600))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'stale')
    c.emit(b';G4')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8b\xd8')
    c.branch(b'\xe9', 'context_snapshot')
    c.mark('initial_context')
    c.emit(b'\x8bG@\x83\xe0\xfd\x83\xf8\x01')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x83\x7f\x18\x00')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x83\x7f4\x00')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x80\xbe')
    c.u32(369)
    c.emit(b'\x00')
    c.branch(b'\x0f\x84', 'reject')
    c.emit(b'\x81>')
    c.u32(va(5884676))
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x8bE\xf0;GX')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8bPL;WL')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8bO\\i\xc9`\x00\x00\x00\x03\x8e')
    c.u32(388)
    c.emit(b';\xc1')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8b\xcfQVW\x8b\xf0\xbf')
    c.u32(page + ITEM_SNAPSHOT)
    c.emit(b'\xb9\x18\x00\x00\x00\xfc\xf3\xa7_^Y')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8bM\xf0')
    c.call(va(4607056))
    c.emit(b';GH')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\xa9\xff\xff\x00\x00')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\xbb')
    c.u32(page + TEMP_CONTEXT)
    c.emit(b'\x8b\xcb')
    c.call(va(4259664))
    c.emit(b'\xc7GT\x01\x00\x00\x00')
    for key in (1, 21):
        c.push(0)
        c.push(key)
        c.emit(b'\x8b\xcb')
        c.call(va(4261024))
    c.mark('context_snapshot')
    c.emit(b'\x8bC\x04;G$')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x83\x7f$' + bytes([MAX_RECORDS]))
    c.branch(b'\x0f\x87', 'reject')
    c.emit(b'\xc7E\xec\x00\x00\x00\x00\xc7E\xe8\x00\x00\x00\x00\xc7E\xe4\x00\x00\x00\x00')
    c.emit(b'\xb9')
    c.u32(page + EXPECTED)
    c.emit(b'\x89M\xf4\x8bG$\x89E\xf8')
    c.mark('snapshot_loop')
    c.emit(b'\x83}\xf8\x00')
    c.branch(b'\x0f\x84', 'commands_start')
    c.emit(b'\x8bM\xf4\x8b\x11\x8b\xcb')
    c.local('find_node')
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'stale')
    c.emit(b'\x8bM\xf4\x89A\x0c\x8bP\x14;Q\x04')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8bP\x18\x81\xe2\xff\xff\xff\x00;Q\x08')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8b\x11\x83\xfa\x08')
    c.branch(b'\x0f\x86', 'snapshot_next')
    c.emit(b'\x83\xfa\x15')
    c.branch(b'\x0f\x84', 'snapshot_next')
    c.emit(b'\xffE\xec')
    c.mark('snapshot_next')
    c.emit(b'\x83E\xf4\x10\xffM\xf8')
    c.branch(b'\xe9', 'snapshot_loop')
    c.mark('commands_start')
    c.emit(b'\x83\x7f@\x06')
    c.branch(b'\x0f\x84', 'identify_workbench')
    c.emit(b'\xf6G@\x02')
    c.branch(b'\x0f\x84', 'legacy_commands')
    c.emit(b'\x8bE\xf0;GX')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'QVW\x8b\xf0\xbf')
    c.u32(page + ITEM_SNAPSHOT)
    c.emit(b'\xb9\x18\x00\x00\x00\xfc\xf3\xa7_^Y')
    c.branch(b'\x0f\x85', 'stale')
    c.call(page + REBUILD_CODE)
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'finish')
    c.emit(b'\xf6G@\x01')
    c.branch(b'\x0f\x85', 'bind_initial')
    c.emit(b'\x8b\xce')
    c.call(va(4776064))
    c.emit(b'\xffw\x14\x8b\xce')
    c.call(va(4761392))
    c.emit(b'\x8b\xce')
    c.call(va(4748576))
    c.emit(b'\xc7G,\x01\x00\x00\x00')
    c.branch(b'\xe9', 'finish')
    c.mark('legacy_commands')
    c.emit(b'\x83\x7f(\x00')
    c.branch(b'\x0f\x84', 'reject')
    c.emit(b'\x83\x7f(' + bytes([MAX_COMMANDS]))
    c.branch(b'\x0f\x87', 'reject')
    c.emit(b'\xb8')
    c.u32(page + COMMANDS)
    c.emit(b'\x89E\xf4\x8bG(\x89E\xf8')
    c.mark('command_check')
    c.emit(b'\x8bM\xf4\x8b\x11\x8b\xcb')
    c.local('find_node')
    c.emit(b'\x8bM\xf4\x83y\x0c\x01')
    c.branch(b'\x0f\x84', 'add_check')
    c.emit(b'\x83y\x0c\x02')
    c.branch(b'\x0f\x84', 'slot_check')
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'stale')
    c.emit(b'\x8bP\x18\x81\xe2\xff\xff\xff\x00;Q\x08')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x839\x15')
    c.branch(b'\x0f\x84', 'active_check')
    c.emit(b'\x839\x08')
    c.branch(b'\x0f\x86', 'metadata_check')
    c.branch(b'\xe9', 'rule_check')
    c.mark('add_check')
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x83\x7f8\x02')
    c.branch(b'\x0f\x82', 'reject')
    c.emit(b'\x83\x7f8\x07')
    c.branch(b'\x0f\x87', 'reject')
    c.emit(b'\x839\x08')
    c.branch(b'\x0f\x86', 'reject')
    c.emit(b'\x839\x15')
    c.branch(b'\x0f\x84', 'reject')
    c.emit(b'\xffE\xe8\x83}\xe8\x01')
    c.branch(b'\x0f\x87', 'reject')
    c.mark('rule_check')
    c.emit(b'\xba')
    c.u32(page + RULES)
    c.emit(b'\xb8')
    c.u32(len(rules))
    c.mark('rule_loop')
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'reject')
    c.emit(b'\x8b\t;\n')
    c.branch(b'\x0f\x85', 'rule_next')
    c.emit(b'\x8bO ;J\x04')
    c.branch(b'\x0f\x85', 'rule_next')
    c.emit(b'\x8bM\xf4\x8bI\x08;J\x08')
    c.branch(b'\x0f\x85', 'rule_next')
    c.emit(b'\x8bM\xf4\x83y\x0c\x01')
    c.branch(b'\x0f\x84', 'rule_add_slot')
    c.emit(b'\x83z\x14\x00')
    c.branch(b'\x0f\x85', 'rule_next')
    c.branch(b'\xe9', 'rule_value')
    c.mark('rule_add_slot')
    c.emit(b'\x8bO<;J\x14')
    c.branch(b'\x0f\x85', 'rule_next')
    c.mark('rule_value')
    c.emit(b'\x8bM\xf4\x8bI\x04\xf7B\x08\x00\x00\xff\x00')
    c.branch(b'\x0f\x84', 'scalar_value')
    c.emit(b'Q\xc1\xe9\x10;J\x0c')
    c.branch(b'\x0f\x82', 'value_pop_next')
    c.emit(b';J\x10')
    c.branch(b'\x0f\x87', 'value_pop_next')
    c.emit(b'Y\x0f\xb7\xc9;J\x0c')
    c.branch(b'\x0f\x82', 'rule_next')
    c.emit(b';J\x10')
    c.branch(b'\x0f\x87', 'rule_next')
    c.emit(b'\x8bM\xf4\x8bI\x04Q\xc1\xe9\x10X\x0f\xb7\xc0;\xc1')
    c.branch(b'\x0f\x82', 'reject')
    c.branch(b'\xe9', 'command_next')
    c.mark('value_pop_next')
    c.emit(b'Y')
    c.branch(b'\xe9', 'rule_next')
    c.mark('scalar_value')
    c.emit(b';J\x0c')
    c.branch(b'\x0f\x82', 'rule_next')
    c.emit(b';J\x10')
    c.branch(b'\x0f\x87', 'rule_next')
    c.branch(b'\xe9', 'command_next')
    c.mark('rule_next')
    c.emit(b'\x83\xc2\x18H\x8bM\xf4')
    c.branch(b'\xe9', 'rule_loop')
    c.mark('metadata_check')
    c.emit(b'\x83\x7f8\x00')
    c.branch(b'\x0f\x84', 'reject')
    c.emit(b'\x8b\x11\x83\xfa\x01')
    c.branch(b'\x0f\x84', 'total_check')
    c.emit(b'\x83\xfa\x08')
    c.branch(b'\x0f\x84', 'reject')
    c.mark('slot_check')
    c.emit(b'\x8bM\xf4\x8b\x11')
    c.emit(b';W8')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x8bQ\x04;W<')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x83y\x08\x00')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'slot_empty')
    c.emit(b'\x83x\x14\x00')
    c.branch(b'\x0f\x85', 'stale')
    c.mark('slot_empty')
    c.emit(b'\x83M\xe4\x02')
    c.branch(b'\xe9', 'command_next')
    c.mark('total_check')
    c.emit(b'\x8bU\xecB;Q\x04')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x83\xfa\x06')
    c.branch(b'\x0f\x87', 'reject')
    c.emit(b'\x83M\xe4\x01')
    c.branch(b'\xe9', 'command_next')
    c.mark('active_check')
    c.emit(b'\x8bQ\x04;WD')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x8bM\xec\x83\x7f8\x00')
    c.branch(b'\x0f\x84', 'active_bound')
    c.emit(b'A')
    c.mark('active_bound')
    c.emit(b';\xd1')
    c.branch(b'\x0f\x87', 'reject')
    c.mark('command_next')
    c.emit(b'\x83E\xf4\x10\xffM\xf8')
    c.branch(b'\x0f\x85', 'command_check')
    c.emit(b'\x83\x7f8\x00')
    c.branch(b'\x0f\x84', 'commit')
    c.emit(b'\x83}\xe8\x01')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x83}\xe4\x03')
    c.branch(b'\x0f\x85', 'reject')
    c.mark('commit')
    c.emit(b'\xc7G,\x04\x00\x00\x00\xb8')
    c.u32(page + COMMANDS)
    c.emit(b'\x89E\xf4\x8bG(\x89E\xf8')
    c.mark('write_loop')
    c.emit(b'\x8bM\xf4\x83y\x0c\x01')
    c.branch(b'\x0f\x84', 'write_add')
    c.emit(b'\xffq\x04\xff1\x8b\xcb')
    c.call(va(4261024))
    c.branch(b'\xe9', 'write_next')
    c.mark('write_add')
    c.emit(b'\x8bQ\x08R\xc1\xea\x08R\xc1\xea\x08R\xffq\x04\xff1\x8b\xcb')
    c.emit(b'\x8bM\xf4\x0f\xb6Q\t\x89T$\x10\x0f\xb6Q\x08\x89T$\x0c')
    c.emit(b'\x8b\xcb')
    c.call(va(4260080))
    c.emit(b'\x84\xc0')
    c.branch(b'\x0f\x84', 'changed')
    c.mark('write_next')
    c.emit(b'\x83E\xf4\x10\xffM\xf8')
    c.branch(b'\x0f\x85', 'write_loop')
    c.emit(b'\x83\x7f@\x00')
    c.branch(b'\x0f\x85', 'bind_initial')
    c.emit(b'\xc7G,\x01\x00\x00\x00')
    c.mark('changed')
    c.emit(b'\x83\x7f@\x00')
    c.branch(b'\x0f\x85', 'finish')
    c.emit(b'S\x8b\xce')
    c.call(va(4775664))
    c.emit(b'\x8b\xce')
    c.call(va(4748576))
    c.branch(b'\xe9', 'finish')
    c.mark('bind_initial')
    c.emit(b'\x8b\xce')
    c.call(va(4774848))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'reject')
    c.emit(b'=\xff\xff\x00\x00')
    c.branch(b'\x0f\x87', 'reject')
    c.emit(b'\x89GPP\x8b\xce')
    c.call(va(4775600))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'S\xffwP\x8b\xce')
    c.call(va(4774976))
    c.emit(b'\xffwP\x8b\xce')
    c.call(va(4775600))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'reject')
    c.emit(b'\x89G`\x8b\xd8\x8bOP;K ')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x8bWH\x81\xe2\x00\x00\xff\xff\x0b\xd1\x8bM\xf0')
    c.call(va(4607088))
    c.emit(b'\x8b\xce')
    c.call(va(4776064))
    c.emit(b'\xffw\x14\x8b\xce')
    c.call(va(4761392))
    c.emit(b'\x8b\xce')
    c.call(va(4748576))
    c.emit(b'\xc7G,\x01\x00\x00\x00')
    c.branch(b'\xe9', 'finish')
    c.mark('stale')
    c.emit(b'\xc7G,\x03\x00\x00\x00')
    c.mark('reject')
    c.mark('finish')
    c.emit(b'\x83\x7fT\x00')
    c.branch(b'\x0f\x84', 'finish_status')
    c.emit(b'\xb9')
    c.u32(page + TEMP_CONTEXT)
    c.call(va(4259728))
    c.emit(b'\xc7GT\x00\x00\x00\x00')
    c.mark('finish_status')
    c.emit(b'\x8bG\x04\x89G0\xc7\x07\x00\x00\x00\x003\xc0\x83\x7f,\x01\x0f\x94\xc0')
    c.branch(b'\xe9', 'return')
    c.mark('stock_workbench')
    c.call(page + STOCK_CODE)
    c.branch(b'\xe9', 'finish')
    c.mark('storage_workbench')
    c.call(page + STORAGE_CODE)
    c.branch(b'\xe9', 'finish')
    c.mark('clone_workbench')
    c.call(page + CLONE_CODE)
    c.branch(b'\xe9', 'finish')
    c.mark('transfer_workbench')
    c.call(page + TRANSFER_CODE)
    c.branch(b'\xe9', 'finish')
    c.mark('identify_workbench')
    c.call(page + IDENTIFY_CODE)
    c.branch(b'\xe9', 'finish')
    c.mark('item_workbench')
    c.emit(b'\x8b]\xf0')
    c.call(page + ITEM_CODE)
    c.branch(b'\xe9', 'finish')
    c.mark('no_request')
    c.emit(b'3\xc0')
    c.mark('return')
    c.emit(b'_^[\x8b\xe5]\xc2\x04\x00')
    c.mark('find_node')
    c.emit(b'SW\x8b\x19\x8b{\x04\xb9@\x00\x00\x00')
    c.mark('find_loop')
    c.emit(b';\xfb')
    c.branch(b'\x0f\x84', 'find_missing')
    c.emit(b'I')
    c.branch(b'\x0f\x84', 'find_missing')
    c.emit(b';W\x10')
    c.branch(b'\x0f\x84', 'find_found')
    c.branch(b'\x0f\x82', 'find_left')
    c.emit(b'\x8b\x7f\x08')
    c.branch(b'\xe9', 'find_loop')
    c.mark('find_left')
    c.emit(b'\x8b?')
    c.branch(b'\xe9', 'find_loop')
    c.mark('find_found')
    c.emit(b'\x8b\xc7_[\xc3')
    c.mark('find_missing')
    c.emit(b'3\xc0_[\xc3')
    code = c.finish()
    if len(code) >= HEADER:
        raise OSError('装备词缀扩展代码大小异常')
    return code

def build_rebuild(page, base, rules):
    """Native staging-map replacement, entered only after broker preflight.

    EBX=verified original Context, EDI=private immutable header. Constructors,
    insertion and destruction execute the game's own current PE routines.
    The map's two-word ownership header is swapped only after every insertion
    succeeds. Context ID/name and ItemAttrib remain unchanged. The retired map
    is destroyed through Context's native destructor after the swap.
    """

    va = lambda value: base + value - 4194304
    c = _Code(page + REBUILD_CODE)
    c.emit(b'U\x8b\xec\x83\xec\x0cSVW')
    c.emit(b'\x89]\xfc\x8bwd\x83\xfe\x06')
    c.branch(b'\x0f\x87', 'reject')
    c.emit(b'\x8bGD;\xc6')
    c.branch(b'\x0f\x87', 'reject')
    c.emit(b'\xbb')
    c.u32(page + REBUILD_AFFIXES)
    c.emit(b'\x89u\xf8\xc7E\xf4\x00\x00\x00\x00')
    c.mark('check_effect')
    c.emit(b'\x83}\xf8\x00')
    c.branch(b'\x0f\x84', 'construct')
    c.emit(b'\x8b\x03\x83\xf8\x08')
    c.branch(b'\x0f\x86', 'reject')
    c.emit(b'\x83\xf8\x15')
    c.branch(b'\x0f\x84', 'reject')
    c.emit(b';E\xf4')
    c.branch(b'\x0f\x86', 'reject')
    c.emit(b'\x89E\xf4\x0f\xb6C\t\x83\xf8d')
    c.branch(b'\x0f\x87', 'reject')
    c.emit(b'\x8bC\x08\xa9\x00\x00\xfe\xff')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\xba')
    c.u32(page + RULES)
    c.emit(b'\xb9')
    c.u32(len(rules))
    c.mark('rule')
    c.emit(b'\x85\xc9')
    c.branch(b'\x0f\x84', 'reject')
    c.emit(b'\x8b\x03;\x02')
    c.branch(b'\x0f\x85', 'next_rule')
    c.emit(b'\x8bG ;B\x04')
    c.branch(b'\x0f\x85', 'next_rule')
    c.emit(b'\x8bC\x0c;B\x14')
    c.branch(b'\x0f\x85', 'next_rule')
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'next_rule')
    c.emit(b'\x8bC\x083B\x08\xa9\x00\x00\xff\x00')
    c.branch(b'\x0f\x85', 'next_rule')
    c.emit(b'\x8bC\x04\xf7C\x08\x00\x00\xff\x00')
    c.branch(b'\x0f\x84', 'scalar')
    c.emit(b'P\xc1\xe8\x10;B\x0c')
    c.branch(b'\x0f\x82', 'pop_next')
    c.emit(b';B\x10')
    c.branch(b'\x0f\x87', 'pop_next')
    c.emit(b'X\x0f\xb7\xc0;B\x0c')
    c.branch(b'\x0f\x82', 'next_rule')
    c.emit(b';B\x10')
    c.branch(b'\x0f\x87', 'next_rule')
    c.emit(b'\x8bC\x04\xc1\xe8\x10\x0f\xb7s\x04;\xc6')
    c.branch(b'\x0f\x87', 'reject')
    c.branch(b'\xe9', 'checked')
    c.mark('pop_next')
    c.emit(b'X')
    c.branch(b'\xe9', 'next_rule')
    c.mark('scalar')
    c.emit(b';B\x0c')
    c.branch(b'\x0f\x82', 'next_rule')
    c.emit(b';B\x10')
    c.branch(b'\x0f\x87', 'next_rule')
    c.mark('checked')
    c.emit(b'\x83\xc3\x10\xffM\xf8')
    c.branch(b'\xe9', 'check_effect')
    c.mark('next_rule')
    c.emit(b'\x83\xc2\x18I')
    c.branch(b'\xe9', 'rule')
    c.mark('construct')
    c.emit(b'\xbb')
    c.u32(page + REBUILD_TEMP)
    c.emit(b'\x8b\xcb')
    c.call(va(4259664))
    c.emit(b'\xffwdj\x01\x8b\xcb')
    c.call(va(4261024))
    c.emit(b'\xffwDj\x15\x8b\xcb')
    c.call(va(4261024))
    c.emit(b'\xbe')
    c.u32(page + REBUILD_AFFIXES)
    c.emit(b'\xc7E\xf4\x02\x00\x00\x00\x8bGd\x89E\xf8')
    c.mark('insert')
    c.emit(b'\x83}\xf8\x00')
    c.branch(b'\x0f\x84', 'swap')
    c.emit(b'\xffv\x0c\xffu\xf4\x8b\xcb')
    c.call(va(4261024))
    c.emit(b'\x0f\xb6F\tP\x0f\xb6F\x08P\x0f\xb6F\nP\xffv\x04\xff6\x8b\xcb')
    c.call(va(4260080))
    c.emit(b'\x84\xc0')
    c.branch(b'\x0f\x84', 'destroy_failed')
    c.emit(b'\x83\xc6\x10\xffE\xf4\xffM\xf8')
    c.branch(b'\xe9', 'insert')
    c.mark('swap')
    c.emit(b'\x8bu\xfc\x8b\x06\x8bV\x04\x8b\x0b\x89\x0e\x8bK\x04\x89N\x04\x89\x03\x89S\x04')
    c.emit(b'\x8b\xcb')
    c.call(va(4259728))
    c.emit(b'\xb8\x01\x00\x00\x00')
    c.branch(b'\xe9', 'return')
    c.mark('destroy_failed')
    c.emit(b'\x8b\xcb')
    c.call(va(4259728))
    c.mark('reject')
    c.emit(b'\xc7G,\x02\x00\x00\x003\xc0')
    c.mark('return')
    c.emit(b'_^[\x8b\xe5]\xc3')
    return c.finish()

class AffixBroker:
    def __init__(self, memory, base, definitions=None):
        if definitions is None:
            from equipment_affixes import AFFIX_DEFINITIONS
            definitions = AFFIX_DEFINITIONS
        self.memory, self.base = memory, base
        self.rules = _rules(definitions)
        self.page = None
        self.entry = None
        self.token = 0

    def va(self, preferred):
        return self.base + preferred - 4194304

    def install(self):
        if self.page is not None:
            return self.entry
        if not self.rules:
            raise OSError('当前装备词缀定义为空')
        for address, prefix in SIGNATURES.items():
            if not self.memory.read(self.va(address), len(prefix)) != prefix:
                continue
            raise OSError('装备词缀原生入口与当前版本不一致')
        page = self.memory.allocate(PAGE_SIZE)
        table = b''.join((struct.pack('<6I', *row) for row in self.rules))
        if RULES + len(table) > REBUILD_AFFIXES:
            raise OSError('装备词缀定义数量异常')
        self.memory.write(page, build_broker(page, self.base, self.rules))
        self.memory.write(page + HEADER, bytes(1024))
        self.memory.write(page + RULES, table)
        rebuild_code = build_rebuild(page, self.base, self.rules)
        if REBUILD_CODE + len(rebuild_code) > PAGE_SIZE:
            raise OSError('装备词缀完整编辑代码大小异常')
        self.memory.write(page + REBUILD_CODE, rebuild_code)
        _check(k32.FlushInstructionCache(self.memory.handle, page, PAGE_SIZE), '刷新装备词缀指令失败')
        self.page = self.entry = page
        return self.entry

    def prepare(self, hero, uid, owner_slot, normalized):
        self.install()
        if self.memory.u32(self.page + HEADER) != 0:
            raise OSError('上次装备词缀请求未确认，请重新连接后先读取装备')
        initial = normalized.get('initial_context', False)
        if not isinstance(initial, bool):
            raise ValueError('装备词缀创建状态异常')
        expected = sorted(normalized['expected_records'], key=(lambda r: r['key']))
        snapshot = b''
        rebuild = normalized.get('rebuild_context', False)
        if type(rebuild) is not bool:
            raise ValueError('装备词缀完整编辑状态异常')
        if initial:
            if not expected and not normalized['context_id'] and not normalized['context_pointer'] and not normalized['stars'] and not normalized['expected_active_count']:
                if normalized['edits'] or not rebuild and len(normalized.get('additions', [])) != 1:
                    raise ValueError('只能给当前没有词缀的装备创建第一条词缀')
            packed = normalized['expected_packed_context']
            raw_context = normalized['raw_item_context']
            if type(packed) is int and type(raw_context) is int:
                if 0 <= packed <= 4294967295:
                    if packed & 65535:
                        raise ValueError('装备原始词缀标识异常')
            snapshot = bytes.fromhex(normalized['raw_item_snapshot'])
            if len(snapshot) != 96 or struct.unpack_from('<I', snapshot, 76)[0] != raw_context:
                raise ValueError('装备完整属性快照异常，请重新读取')
            if struct.unpack_from('<I', snapshot, 92)[0] != normalized['tag'] or type(normalized['bag_index']) is not int or normalized['bag_index'] < 0 or type(normalized['item_pointer']) is not int or normalized['item_pointer'] < 65536:
                raise ValueError('装备背包身份快照异常，请重新读取')
            expected = [{'key': key, 'value': 0, 'range': 0, 'dura': 0, 'rate': 0} for key in (1, 21)]
        if 1 <= len(expected) <= MAX_RECORDS:
            if len({r['key'] for r in expected}) != len(expected):
                raise ValueError('装备属性快照数量或唯一键异常')
        by_key = {r['key']: r for r in expected}
        if rebuild:
            return self._prepare_rebuild(hero, uid, owner_slot, normalized, expected, snapshot)
        commands = [(r['key'] if 'key' in r else r['type'], r['value'], _meta(r), 0) for r in normalized['edits']]
        additions = normalized.get('additions', [])
        if len(additions) > 1:
            raise ValueError('每次请添加一个新词缀')
        slot_key = slot_value = 0
        if additions:
            addition = additions[0]
            key = addition['key'] if 'key' in addition else addition['type']
            slot_key, slot_value = addition['slot_key'], addition['slot_value']
            if key not in by_key and slot_key == 2 + normalized['stars']:
                if not 2 <= slot_key <= 7:
                    raise ValueError('新增词缀或空槽已变化，请重新读取')
            if by_key.get(slot_key, {}).get('value', 0) != 0:
                raise ValueError('新增词缀的星槽已被占用')
            commands.extend(((key, addition['value'], _meta(addition), 1), (slot_key, slot_value, 0, 2), (1, normalized['stars'] + 1, _meta(by_key[1]), 0)))
        active = normalized['active_count']
        if active != normalized['expected_active_count'] or normalized.get('activate_all', False):
            commands.append((21, active, _meta(by_key[21]), 0))
        if 1 <= len(commands) <= MAX_COMMANDS:
            if len({r[0] for r in commands}) != len(commands):
                raise ValueError('装备词缀修改数量或唯一键异常')
        self.token = secrets.randbelow(2147483646) + 1
        words = [0, self.token, hero, uid, owner_slot, normalized['tag'], normalized['context_id'], normalized['item_id'], normalized['item_type'], len(expected), len(commands), 0, 0, normalized['context_pointer'], slot_key, slot_value, int(initial), active, normalized.get('expected_packed_context', 0), normalized.get('raw_item_context', 0), 0, 0, normalized.get('item_pointer', 0), normalized.get('bag_index', 0), 0]
        self.memory.write(self.page + HEADER, struct.pack('<25I', *words))
        self.memory.write(self.page + EXPECTED, b''.join((struct.pack('<4I', r['key'], r['value'], _meta(r), 0) for r in expected)))
        self.memory.write(self.page + COMMANDS, b''.join((struct.pack('<4I', *r) for r in commands)))
        if initial:
            self.memory.write(self.page + ITEM_SNAPSHOT, snapshot)
        self.memory.write(self.page + HEADER, struct.pack('<I', 1))
        return self.token

    def _prepare_rebuild(self, hero, uid, owner_slot, normalized, expected, snapshot):
        from equipment_affixes import decode_context_records, context_fingerprint
        effects = normalized.get('final_affixes')
        if not isinstance(effects, list) or len(effects) > 6:
            raise ValueError('一件装备最多六条不同词缀')
        canonical = normalized.get('expected_after_records')
        view = decode_context_records(canonical, normalized['item_type'])
        if view['affix_count'] != len(effects) or view['active_count'] != normalized['active_count'] or context_fingerprint(canonical) != normalized.get('expected_after_context'):
            raise ValueError('装备完整编辑结果快照异常')
        tuples = [(r['key'], r['value'], _meta(r), r['slot_value']) for r in effects]
        if any((a[0] >= b[0] for a, b in zip(tuples, tuples[1:]))):
            raise ValueError('装备完整编辑词缀顺序异常')
        initial = normalized.get('initial_context', False)
        if not initial:
            old_view = decode_context_records(expected, normalized['item_type'])
            if old_view['affix_count'] != normalized['stars']:
                raise ValueError('装备原词缀数量未确认')
            allowed_keys = {1, 21, *range(2, 8), *(r['type'] for r in old_view['affixes'])}
            if any((r['key'] not in allowed_keys for r in expected)):
                raise ValueError('装备含未知字段，暂不能完整修改')
            snapshot = bytes.fromhex(normalized['raw_item_snapshot'])
            if len(snapshot) != 96:
                raise ValueError('装备完整属性快照异常')
        self.token = secrets.randbelow(2147483646) + 1
        words = [0, self.token, hero, uid, owner_slot, normalized['tag'], normalized['context_id'], normalized['item_id'], normalized['item_type'], len(expected), 0, 0, 0, normalized['context_pointer'], 0, 0, 3 if initial else 2, normalized['active_count'], normalized.get('expected_packed_context', 0), normalized.get('raw_item_context', 0), 0, 0, normalized.get('item_pointer', 0), normalized.get('bag_index', 0), 0, len(effects)]
        self.memory.write(self.page + HEADER, struct.pack('<26I', *words))
        self.memory.write(self.page + EXPECTED, b''.join((struct.pack('<4I', r['key'], r['value'], _meta(r), 0) for r in expected)))
        self.memory.write(self.page + REBUILD_AFFIXES, b''.join((struct.pack('<4I', *r) for r in tuples)))
        self.memory.write(self.page + ITEM_SNAPSHOT, snapshot)
        self.memory.write(self.page + HEADER, struct.pack('<I', 1))
        return self.token

    def result(self, token=None):
        if self.page is None:
            return {'status': 0, 'token': 0, 'warning': '装备词缀扩展尚未安装'}
        status, done = struct.unpack('<2I', self.memory.read(self.page + HEADER + 44, 8))
        warnings = {0: '装备词缀请求尚未执行', 1: '', 2: '当前角色或词缀参数验证失败', 3: '装备已经移动或词缀已变化，请重新读取', 4: '词缀修改未完整确认，请重新读取装备'}
        if token is not None and done != token:
            return {'status': 0, 'token': done, 'warning': '装备词缀请求尚未确认，请重新读取后再试'}
        result = {'status': status, 'token': done, 'warning': warnings.get(status, '装备词缀请求状态异常'), 'save_requested': status == 1}
        if status == 1 and self.memory.u32(self.page + HEADER + 64) & 1:
            context_id = self.memory.u32(self.page + HEADER + 80)
            result.update(created_context_id=context_id, created_context_pointer=self.memory.u32(self.page + HEADER + 96), packed_context=self.memory.u32(self.page + HEADER + 72) & 4294901760 | context_id)
        return result

    def cancel(self):
        '''Keep a pending payload immutable; the dispatcher must unbind it.

        A host-side read-then-clear would race the native CAS from armed to
        running. After a timeout an armed page therefore remains busy until
        its native request completes, or a reconnect replaces the broker.
        '''

        if self.page is not None:
            return self.memory.u32(self.page + HEADER)
        return 0

    def close(self):
        self.cancel()


