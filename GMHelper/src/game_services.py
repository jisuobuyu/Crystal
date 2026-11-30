'''Verified 3.11.01 equipment/storage services and read-only snapshots.

Callers must pass the existing executable fingerprint gate. Native repair code
is appended to ServerExtensions and runs on its normal authenticated Hero thread.
No function here opens a process, patches memory, or invokes a remote thread.
'''

from __future__ import annotations
import struct
SERVER_SHA256 = '53dd301ebe8c9cc763f1d649231f46ecf4b9a714b318d907e18fa211854c4e69'
CLIENT_SHA256 = '296ffd484090bf8b1f5b09a65f9bba82ca071e4e6fb39c4783572c3d718c6967'
REPAIR_OPERATION = 247
OPEN_STORE_OPERATION = 248
OPEN_FLEX_STORE_OPERATION = 249
EXTEND_FLEX_STORE_OPERATION = 250
FLEX_VOUCHER_ID = 1690
FLEX_RESULT_FIELDS = {'before_pages': 40, 'after_pages': 44, 'before_vouchers': 48, 'after_vouchers': 52, 'required_vouchers': 56, 'extend_error_code': 60}
FLEX_ERRORS = {0: '', 1: '扩容参数无效，未执行扩容', 2: '扩展仓库已达原版 6 页上限，未消耗凭证', 3: '扩展仓库凭证不足，未执行扩容', 4: '原生扩容未确认成功，未消耗凭证', 5: '扩容或凭证结果未一致，请查看仓库页数和背包；不要自动重试', 6: '扩展仓库页数异常，已停止扩容', 7: '原价扩容仅适用于本地普通单机模式', 9: '原生凭证数量异常，已停止扩容', 10: '需要先开启 GM'}
REPAIR_MODES = {'normal': 0, 'free': 1}
SLOT_NAMES = ('武器', '衣服', '头盔', '项链', '左手镯', '右手镯', '左戒指', '右戒指', '勋章', '腰带', '鞋子', '宝石', '护符')
SERVICE_FIELDS = {'repaired_count': 12, 'native_cost': 16, 'charged_cost': 20, 'error_code': 24, 'repaired_mask': 28, 'mode_value': 32, 'cost_mask': 36}
SERVICE_ERRORS = {0: '', 1: '修理模式无效', 2: '普通及绑定金币不足，未修理任何装备', 3: '需要先开启 GM', 4: '原生修理费用异常，已停止操作'}
NATIVE = {'get_cost': 4774112, 'dura_full': 4774512, 'minus_money': 4729632, 'notify_equipment': 4618384, 'show_shop_dialog': 4704000, 'count_item': 4709104, 'clear_item': 4709632, 'extend_flex': 4739888}

def _decode(encoded, key):
    encoded &= 4294967295
    if key < 255:
        if encoded & 128:
            encoded ^= 32
    elif key < 65535:
        if encoded & 16384:
            encoded ^= 4160
    elif key < 4294967295 and encoded & 134217728:
        encoded ^= 1074266112
    return (encoded ^ key) & 4294967295

def read_repair(memory, hero, catalog_items=None):
    '''Read thirteen server equipment slots; cost awaits the native quote.

    The authenticated current-version Hero vtable determines loaded image base.
    Every ItemAttrib field read here is verified against its current accessors.
    '''

    base = memory.u32(hero) - 1690372
    if base < 65536 or base > 2147483647 or base & 4095:
        raise OSError('装备修理对象不符合当前版本')
    if memory.read(base + 580208, 6) != bytes.fromhex('558bec518b45'):
        raise OSError('装备修理方法与当前适配不一致')
    keys = memory.u8(base + 1894931), struct.unpack('<H', memory.read(base + 1894936, 2))[0], memory.u32(base + 1894996)
    raw = memory.read(hero + 408, 1248)
    if memory.u32(hero) != base + 1690372:
        raise OSError('读取装备时角色已变化')
    values = catalog_items.values() if isinstance(catalog_items, dict) else catalog_items or []
    catalog = {int(row['id']): row for row in values}
    slots = []
    valid = True
    for index in range(13):
        item = raw[index * 96:(index + 1) * 96]
        encoded = bool(item[86] & 1)
        kind = _decode(item[36], keys[0]) if encoded else item[36]
        item_id = struct.unpack_from('<I', item)[0]
        packed = struct.unpack_from('<I', item, 60)[0]
        if encoded:
            item_id, packed = _decode(item_id, keys[2]), _decode(packed, keys[1])
        maximum, current = packed & 65535, packed >> 16
        present = kind != 0
        consistent = not present or kind <= 255 and current <= maximum
        valid = valid and consistent
        repairable = present and maximum > 0 and item_id != 175 and consistent
        name = catalog.get(item_id, {}).get('name')
        if not name:
            name = item[4:20].split(b'\x00', 1)[0].decode('gbk', errors='replace')
        slots.append({'slot': index, 'slot_name': SLOT_NAMES[index], 'id': item_id, 'tag': struct.unpack_from('<I', item, 92)[0], 'name': name, 'type': kind, 'present': present, 'repairable': repairable, 'current': current, 'maximum': maximum, 'packed': packed, 'damaged': repairable and current < maximum})
        continue
    unsupported = [row for row in slots if row['present'] if row['current'] < row['maximum'] if not row['repairable']]
    warning = '' if valid else '装备耐久数据异常，请重新读取后操作。'
    if unsupported:
        warning += '原版不允许修复的装备保持不变：' + '、'.join((row['name'] or row['slot_name'] for row in unsupported)) + '。'
    return {'equipped_count': sum((row['present'] for row in slots)), 'damaged_count': sum((row['damaged'] for row in slots)), 'cost': None, 'verified': valid, 'warning': warning, 'unsupported': unsupported, 'unsupported_count': len(unsupported), 'slots': slots}

def read_client_repair(memory, player, catalog_items=None, client_base=4194304):
    '''Read the received equipment snapshot from the verified client.

    Current GetPlayerItem (RVA E3910) returns player+238+slot*60. Server
    serialization decodes ItemAttrib and clears encoding bit 0 before sending;
    the tag at +5C is never encoded. Refuse unexpected encoded client records.
    '''

    if memory.read(client_base + 932112, 8) != bytes.fromhex('558bec51894dfc6b'):
        raise OSError('客户端装备布局与当前适配不一致')
    if memory.u32(client_base + 3707488) != player:
        raise OSError('客户端角色已变化')
    raw = memory.read(player + 568, 1248)
    if memory.u32(client_base + 3707488) != player:
        raise OSError('读取客户端装备时角色已变化')
    values = catalog_items.values() if isinstance(catalog_items, dict) else catalog_items or []
    catalog = {int(row['id']): row for row in values}
    slots, valid = [], True
    for index in range(13):
        item = raw[index * 96:(index + 1) * 96]
        item_id, packed = struct.unpack_from('<I', item)[0], struct.unpack_from('<I', item, 60)[0]
        maximum, current, kind = packed & 65535, packed >> 16, item[36]
        present = kind != 0
        consistent = not bool(item[86] & 1) and (not present or current <= maximum)
        valid = valid and consistent
        repairable = present and maximum > 0 and item_id != 175 and consistent
        name = catalog.get(item_id, {}).get('name') or item[4:20].split(b'\x00', 1)[0].decode('gbk', errors='replace')
        slots.append({'slot': index, 'slot_name': SLOT_NAMES[index], 'id': item_id, 'tag': struct.unpack_from('<I', item, 92)[0], 'name': name, 'type': kind, 'present': present, 'repairable': repairable, 'current': current, 'maximum': maximum, 'packed': packed, 'damaged': repairable and current < maximum})
        continue
    unsupported = [row for row in slots if row['present'] if row['current'] < row['maximum'] if not row['repairable']]
    return {'equipped_count': sum((row['present'] for row in slots)), 'damaged_count': sum((row['damaged'] for row in slots)), 'cost': None, 'verified': valid, 'warning': '' if valid else '客户端装备数据尚未同步或与当前版本不一致。', 'unsupported': unsupported, 'unsupported_count': len(unsupported), 'slots': slots}

def emit_service_init(code, result):
    '''Reset operation-specific details before the shared GM gate.'''

    code.emit(b'=')
    code.u32(REPAIR_OPERATION)
    code.branch(b'\x0f\x85', 'service_init_flex')
    for offset in SERVICE_FIELDS.values():
        code.emit(b'\xc7\x05')
        code.u32(result + offset)
        code.u32(3 if offset == SERVICE_FIELDS['error_code'] else 0)
    code.branch(b'\xe9', 'service_init_done')
    code.mark('service_init_flex')
    code.emit(b'=')
    code.u32(EXTEND_FLEX_STORE_OPERATION)
    code.branch(b'\x0f\x85', 'service_init_done')
    for offset in FLEX_RESULT_FIELDS.values():
        code.emit(b'\xc7\x05')
        code.u32(result + offset)
        code.u32(10 if offset == FLEX_RESULT_FIELDS['extend_error_code'] else 0)
    code.mark('service_init_done')

def emit_repair(code, va, result):
    '''ESI=Hero, EDI=mode, preserving existing wrapper/complete/success ABI.'''

    c = code
    c.mark('repair_equipment')
    c.emit(b'\xc7\x05')
    c.u32(result + 24)
    c.u32(1)
    c.emit(b'\x83\xff\x01')
    c.branch(b'\x0f\x87', 'complete')
    c.emit(b'\x89=')
    c.u32(result + 32)
    c.emit(b'3\xdb')
    c.mark('repair_cost_loop')
    c.emit(b'S')
    c.native(va(NATIVE['get_cost']))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x88', 'repair_bad_cost')
    c.branch(b'\x0f\x84', 'repair_next_cost')
    c.emit(b'\x01\x05')
    c.u32(result + 16)
    c.branch(b'\x0f\x80', 'repair_bad_cost')
    c.emit(b'\x0f\xab\x1d')
    c.u32(result + 36)
    c.mark('repair_next_cost')
    c.emit(b'C\x83\xfb\r')
    c.branch(b'\x0f\x82', 'repair_cost_loop')
    c.emit(b'\x85\xff')
    c.branch(b'\x0f\x85', 'repair_begin')
    c.emit(b'\xa1')
    c.u32(result + 16)
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'repair_begin')
    c.push(3)
    c.emit(b'P')
    c.native(va(NATIVE['minus_money']))
    c.emit(b'\x84\xc0')
    c.branch(b'\x0f\x84', 'repair_no_money')
    c.emit(b'\xa1')
    c.u32(result + 16)
    c.emit(b'\xa3')
    c.u32(result + 20)
    c.mark('repair_begin')
    c.emit(b'3\xdb')
    c.mark('repair_slot_loop')
    c.emit(b'\x85\xff')
    c.branch(b'\x0f\x85', 'repair_slot')
    c.emit(b'\x0f\xa3\x1d')
    c.u32(result + 36)
    c.branch(b'\x0f\x83', 'repair_next_slot')
    c.mark('repair_slot')
    c.emit(b'k\xc3`\x03\xc6\x05')
    c.u32(408)
    c.emit(b'\xffp<S')
    c.native(va(NATIVE['dura_full']))
    c.emit(b'k\xc3`\x03\xc6\x05')
    c.u32(408)
    c.emit(b'Z;P<')
    c.branch(b'\x0f\x84', 'repair_next_slot')
    c.emit(b'\xff\x05')
    c.u32(result + 12)
    c.emit(b'\x0f\xab\x1d')
    c.u32(result + 28)
    c.mark('repair_next_slot')
    c.emit(b'C\x83\xfb\r')
    c.branch(b'\x0f\x82', 'repair_slot_loop')
    c.emit(b'\xc7\x05')
    c.u32(result + 24)
    c.u32(0)
    c.branch(b'\xe9', 'success')
    c.mark('repair_no_money')
    c.emit(b'\xc7\x05')
    c.u32(result + 24)
    c.u32(2)
    c.branch(b'\xe9', 'complete')
    c.mark('repair_bad_cost')
    c.emit(b'\xc7\x05')
    c.u32(result + 24)
    c.u32(4)
    c.branch(b'\xe9', 'complete')

def service_result(memory, result):
    count, status, operation = struct.unpack('<3I', memory.read(result, 12))
    if operation == EXTEND_FLEX_STORE_OPERATION:
        fields = {name: memory.u32(result + offset) for name, offset in FLEX_RESULT_FIELDS.items()}
        error = fields['extend_error_code']
        warning = FLEX_ERRORS.get(error, '扩容结果异常，请查看仓库页数和背包；不要自动重试')
        if error == 3:
            warning = f'需要 {fields['required_vouchers']} 张扩展仓库凭证，当前只有 {fields['before_vouchers']} 张；未扩容'
        return {'counter': count, 'success': status == 1, 'operation': operation, **fields, 'error_code': error, 'warning': warning, 'voucher_id': FLEX_VOUCHER_ID, 'page_changed': fields['after_pages'] != fields['before_pages'], 'consumed_vouchers': max(0, fields['before_vouchers'] - fields['after_vouchers'])}
    fields = {name: memory.u32(result + offset) for name, offset in SERVICE_FIELDS.items()}
    return {'counter': count, 'success': status == 1, 'operation': operation, **fields, 'mode': 'free' if fields['mode_value'] == 1 else 'normal', 'repair_slot_mask': fields['repaired_mask'], 'total_cost': fields['native_cost'], 'actual_cost': fields['charged_cost'], 'warning': SERVICE_ERRORS.get(fields['error_code'], '修理结果异常')}

def emit_open_store(code, va):
    '''Open ordinary storage; native type 2 takes no NPC or extra parameter.'''

    code.mark('open_store')
    code.emit(b'\x85\xff')
    code.branch(b'\x0f\x85', 'complete')
    code.push(2)
    code.push(0)
    code.native(va(NATIVE['show_shop_dialog']))
    code.emit(b'\x84\xc0')
    code.branch(b'\x0f\x84', 'complete')
    code.branch(b'\xe9', 'success')

def emit_open_flex_store(code, va):
    '''Open already unlocked extended storage; never allocate/expand pages.'''

    code.mark('open_flex_store')
    code.emit(b'\x85\xff')
    code.branch(b'\x0f\x85', 'complete')
    code.emit(b'\x80\xbe')
    code.u32(386)
    code.emit(b'\x00')
    code.branch(b'\x0f\x84', 'complete')
    code.emit(b'\x80\xbe')
    code.u32(386)
    code.emit(b'\x06')
    code.branch(b'\x0f\x87', 'complete')
    code.push(9)
    code.push(0)
    code.native(va(NATIVE['show_shop_dialog']))
    code.emit(b'\x84\xc0')
    code.branch(b'\x0f\x84', 'complete')
    code.branch(b'\xe9', 'success')

def emit_extend_flex_store(code, va, result):
    '''Original-price explicit extension, then void ClearItem and read-back.

    ESI=authenticated Hero. Existing common gate requires GM. Only parameter0
    is valid; there is no retry, rollback, free mode or automatic window open.
    '''

    c = code
    def error(value):
        c.emit(b'\xc7\x05')
        c.u32(result + 60)
        c.u32(value)

    c.mark('extend_flex_store')
    error(1)
    c.emit(b'\x85\xff')
    c.branch(b'\x0f\x85', 'complete')
    error(7)
    c.emit(b'\x81=')
    c.u32(va(6155108))
    c.u32(1)
    c.branch(b'\x0f\x85', 'complete')
    c.emit(b'\x0f\xb6\x9e')
    c.u32(386)
    for offset in (40, 44):
        c.emit(b'\x89\x1d')
        c.u32(result + offset)
    c.emit(b'\x83\xfb\x06')
    c.branch(b'\x0f\x87', 'extend_bad_pages')
    c.push(FLEX_VOUCHER_ID)
    c.native(va(NATIVE['count_item']))
    for offset in (48, 52):
        c.emit(b'\xa3')
        c.u32(result + offset)
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x88', 'extend_bad_count')
    c.emit(b'\x83\xfb\x06')
    c.branch(b'\x0f\x84', 'extend_at_limit')
    c.emit(b'\x8b\xfb\xd1\xefG\x89=')
    c.u32(result + 56)
    c.emit(b';\xc7')
    c.branch(b'\x0f\x8c', 'extend_no_vouchers')
    c.native(va(NATIVE['extend_flex']))
    c.emit(b'\x8b\xd0\x0f\xb6\x86')
    c.u32(386)
    c.emit(b'\xa3')
    c.u32(result + 44)
    c.emit(b'\x84\xd2')
    c.branch(b'\x0f\x84', 'extend_native_refused')
    c.emit(b'\x8dS\x01;\xc2')
    c.branch(b'\x0f\x85', 'extend_inconsistent')
    c.emit(b'W')
    c.push(FLEX_VOUCHER_ID)
    c.native(va(NATIVE['clear_item']))
    c.push(FLEX_VOUCHER_ID)
    c.native(va(NATIVE['count_item']))
    c.emit(b'\xa3')
    c.u32(result + 52)
    c.emit(b'\x8b\x15')
    c.u32(result + 48)
    c.emit(b'+\xd7;\xc2')
    c.branch(b'\x0f\x85', 'extend_inconsistent')
    error(0)
    c.branch(b'\xe9', 'success')
    for label, value in (('extend_at_limit', 2), ('extend_no_vouchers', 3), ('extend_native_refused', 4), ('extend_inconsistent', 5), ('extend_bad_pages', 6), ('extend_bad_count', 9)):
        c.mark(label)
        error(value)
        c.branch(b'\xe9', 'complete')

