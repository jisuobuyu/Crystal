"""Open verified local game service dialogs on the client's window thread."""

from __future__ import annotations
BASE = 4194304
UI_SINGLETON = 13181796
IDENTIFY = {'ui_offset': 224, 'vtable': 7127736, 'set_item': 5154816, 'set_mode': 5154720, 'show': 5062192}
WAREHOUSE = {'ui_offset': 244, 'vtable': 7097868, 'show': 5062192}
EXPANDED_WAREHOUSE = {'ui_offset': 184, 'vtable': 7180984, 'show': 5062192}

def _va(base, preferred):
    return base + preferred - BASE

def _dialog(memory, base, definition):
    ui = memory.u32(_va(base, UI_SINGLETON))
    if 65536 <= ui <= 2147483647:
        if ui & 3:
            raise OSError('游戏服务窗口尚未就绪，请进入角色后重试')
    dialog = memory.u32(ui + definition['ui_offset'])
    if 65536 <= dialog <= 2147483647:
        if dialog & 3:
            raise OSError('游戏服务窗口尚未就绪')
    vtable = _va(base, definition['vtable'])
    if memory.u32(dialog) != vtable or memory.u32(vtable + 80) != _va(base, definition['show']):
        raise OSError('服务窗口与当前适配的版本不一致，未执行操作')
    return dialog

def open_identify(memory, transport, base):
    '''Match the current type-5 NPC response without constructing a fake NPC.'''

    dialog = _dialog(memory, base, IDENTIFY)
    transport.call_this(_va(base, IDENTIFY['set_item']), dialog, (0,))
    transport.call_this(_va(base, IDENTIFY['set_mode']), dialog, (0,))
    transport.call_this(_va(base, IDENTIFY['show']), dialog)
    if not memory.u8(dialog + 4) or memory.u32(dialog + 232) != 0 or memory.u32(dialog + 236) != 0:
        raise OSError('游戏未确认鉴定窗口已打开，请先查看游戏界面')
    return {'service': 'identify', 'visible': True, 'mode': 0, 'dialog': dialog}

def read_warehouse(memory, base):
    '''The current StoreDataAck handler sets ordinary store mode to byte 1.'''

    try:
        dialog = _dialog(memory, base, WAREHOUSE)
        return {'verified': True, 'visible': bool(memory.u8(dialog + 4)), 'mode': memory.u8(dialog + 7924), 'warning': ''}
    except OSError as exc:
        return {'verified': False, 'visible': False, 'mode': None, 'warning': str(exc)}

def read_expanded_warehouse(memory, base):
    try:
        dialog = _dialog(memory, base, EXPANDED_WAREHOUSE)
        return {'verified': True, 'visible': bool(memory.u8(dialog + 4)), 'mode': memory.u32(dialog + 248), 'window_pages': memory.u32(dialog + 244), 'warning': ''}
    except OSError as exc:
        return {'verified': False, 'visible': False, 'mode': None, 'window_pages': None, 'warning': str(exc)}

