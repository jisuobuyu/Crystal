"""Send GM requests through the game's own client, on its window thread.

The native sender supplies the current CRC and session cipher. No executable
on disk is patched, and packets never use an independently guessed cipher key.
"""

from __future__ import annotations
import ctypes as C
from ctypes import wintypes as W
import struct
from win32_memory import (ProcessMemory, _check, k32)
u32 = C.WinDLL('user32', use_last_error=True)
u32.GetWindowThreadProcessId.argtypes = [W.HWND, C.POINTER(W.DWORD)]
u32.GetWindowThreadProcessId.restype = W.DWORD
u32.IsWindowVisible.argtypes = [W.HWND]
u32.IsWindowVisible.restype = W.BOOL
u32.GetWindowTextLengthW.argtypes = [W.HWND]
u32.GetWindowTextLengthW.restype = C.c_int
u32.GetWindowTextW.argtypes = [W.HWND, W.LPWSTR, C.c_int]
u32.GetWindowTextW.restype = C.c_int
u32.GetWindowLongPtrW = getattr(u32, 'GetWindowLongPtrW' if C.sizeof(C.c_void_p) == 8 else 'GetWindowLongW')
u32.GetWindowLongPtrW.argtypes = [W.HWND, C.c_int]
u32.GetWindowLongPtrW.restype = C.c_ssize_t
u32.SendMessageTimeoutW.argtypes = [W.HWND, W.UINT, W.WPARAM, W.LPARAM, W.UINT, W.UINT, C.POINTER(C.c_size_t)]
u32.SendMessageTimeoutW.restype = C.c_ssize_t
WNDENUM = C.WINFUNCTYPE(W.BOOL, W.HWND, W.LPARAM)
u32.EnumWindows.argtypes = [WNDENUM, W.LPARAM]
u32.EnumWindows.restype = W.BOOL

def find_window(pid):
    windows = []
    @WNDENUM
    def callback(hwnd, _):
        found = W.DWORD()
        u32.GetWindowThreadProcessId(hwnd, C.byref(found))
        if found.value == pid and u32.IsWindowVisible(hwnd):
            length = u32.GetWindowTextLengthW(hwnd)
            text = C.create_unicode_buffer(length + 1)
            u32.GetWindowTextW(hwnd, text, length + 1)
            if text.value.lower().startswith('backmir-'):
                windows.append(int(hwnd))
        return True

    _check(u32.EnumWindows(callback, 0), '读取游戏窗口失败')
    if len(windows) != 1:
        raise OSError('请先进入本目录的游戏角色，保持游戏窗口打开')
    return windows[0]

def export_address(memory: ProcessMemory, module: dict, name: str):
    base = module['base']
    header = memory.read(base, 4096)
    nt = struct.unpack_from('<I', header, 60)[0]
    optional = nt + 24
    if struct.unpack_from('<H', header, optional)[0] != 267:
        raise OSError('游戏模块不是预期的 32 位版本')
    rva, length = struct.unpack_from('<II', header, optional + 96)
    export = memory.read(base + rva, 40)
    ordinal_base, count, n_names, functions, names, ordinals = struct.unpack_from('<6I', export, 16)
    if not n_names or n_names > 10000 or count > 20000:
        raise OSError('游戏系统模块导出表异常')
    pointers = struct.unpack('<' + 'I' * n_names, memory.read(base + names, n_names * 4))
    for index, nrva in enumerate(pointers):
        if memory.cstring(base + nrva, 128, 'ascii') != name:
            continue
        ordinal = struct.unpack('<H', memory.read(base + ordinals + index * 2, 2))[0]
        function = memory.u32(base + functions + ordinal * 4)
        if rva <= function < rva + length:
            raise OSError('系统模块使用转发导出，需要更新助手适配')
        return function
    raise OSError('缺少系统接口：' + name)

def _dword(value):
    return struct.pack('<I', value & 4294967295)

def _push(value):
    return b'h' + _dword(value)

def _mov_eax(value):
    return b'\xb8' + _dword(value)

class ClientTransport:
    MESSAGE = 33969
    COOKIE = 3004236033
    RELEASE = 3004236034
    CALL = 3004236035
    STOP = 3004236036
    def __init__(self, pid, client_base, client_modules):
        self.memory = ProcessMemory(pid, writable=True)
        self.base = client_base
        self.hwnd = find_window(pid)
        self.buffer = None
        self.installed = False
        self.failed = False
        self._native_wrappers = set()
        self.set_proc = export_address(self.memory, client_modules['user32.dll'], 'SetWindowLongA')
        self.get_proc = export_address(self.memory, client_modules['user32.dll'], 'GetWindowLongA')
        self.call_proc = export_address(self.memory, client_modules['user32.dll'], 'CallWindowProcA')

    def _message(self, cookie, value=0):
        result = C.c_size_t()
        C.set_last_error(0)
        status = u32.SendMessageTimeoutW(self.hwnd, self.MESSAGE, cookie, value, 3, 5000, C.byref(result))
        if not status:
            self.failed = True
            raise TimeoutError('游戏窗口未确认操作。为避免重复执行，请先查看游戏结果再重新连接')
        return result.value & 4294967295

    def install(self):
        if self.installed:
            return
        self.buffer = self.memory.allocate(4096)
        old_addr = self.buffer + 496
        query = _push(-4) + _push(self.hwnd) + _mov_eax(self.get_proc) + b'\xff\xd0\xc2\x04\x00'
        self.memory.write(self.buffer + 848, query)
        try:
            original = self.memory.run(self.buffer + 848)
        except TimeoutError:
            self.failed = True
            raise
        if not original:
            raise OSError('读取游戏窗口处理函数失败')
        self.memory.write(old_addr, _dword(original))
        code = bytearray(b'U\x8b\xec')
        labels, fixups = {}, []
        def mark(label):
            labels[label] = len(code)

        def jump(condition, label):
            code.extend(condition)
            fixups.append((len(code), label))
            code.extend(b'\x00\x00\x00\x00')

        code.extend(b'\x81}\x0c' + _dword(self.MESSAGE))
        jump(b'\x0f\x85', 'forward')
        code.extend(b'\x81}\x10' + _dword(self.COOKIE))
        jump(b'\x0f\x85', 'release_check')
        code.extend(b'\xffu\x14' + _mov_eax(self.base + 548720) + b'\xff\xd0\x83\xc4\x04\xc9\xc2\x10\x00')
        mark('release_check')
        code.extend(b'\x81}\x10' + _dword(self.RELEASE))
        jump(b'\x0f\x85', 'call_check')
        code.extend(_push(-4) + b'\xffu\x08' + _mov_eax(self.get_proc) + b'\xff\xd0=' + _dword(self.buffer))
        jump(b'\x0f\x85', 'release_failed')
        code.extend(b'\xff5' + _dword(old_addr) + _push(-4) + b'\xffu\x08' + _mov_eax(self.set_proc) + b'\xff\xd0')
        code.extend(b'=' + _dword(self.buffer) + b'\x0f\x94\xc0\x0f\xb6\xc0\xc9\xc2\x10\x00')
        mark('release_failed')
        code.extend(b'3\xc0\xc9\xc2\x10\x00')
        mark('call_check')
        code.extend(b'\x81}\x10' + _dword(self.CALL))
        jump(b'\x0f\x85', 'stop_check')
        code.extend(b'SV\x8bu\x14\x8bN\x04\x8b^\x08\x83\xfb\x04')
        jump(b'\x0f\x87', 'call_failed')
        code.extend(b'\x85\xdb')
        jump(b'\x0f\x84', 'call_native')
        mark('call_args')
        code.extend(b'K\xfft\x9e\x0c\x85\xdb')
        jump(b'\x0f\x85', 'call_args')
        mark('call_native')
        code.extend(b'\xff\x16\x89F \xc7F$\x01\x00\x00\x00^[')
        code.extend(_mov_eax(1) + b'\xc9\xc2\x10\x00')
        mark('call_failed')
        code.extend(b'^[3\xc0\xc9\xc2\x10\x00')
        mark('stop_check')
        code.extend(b'\x81}\x10' + _dword(self.STOP))
        jump(b'\x0f\x85', 'forward')
        code.extend(b'V\x8b5' + _dword(self.base + 3707488) + b'\x85\xf6')
        jump(b'\x0f\x84', 'stop_failed')
        code.extend(_push(0) + _push(0) + b'\x8b\xce' + _mov_eax(self.base + 1039920) + b'\xff\xd0')
        code.extend(b'\x8b\xce' + _mov_eax(self.base + 1587120) + b'\xff\xd0^')
        code.extend(_mov_eax(1) + b'\xc9\xc2\x10\x00')
        mark('stop_failed')
        code.extend(b'^3\xc0\xc9\xc2\x10\x00')
        mark('forward')
        code.extend(b'\xffu\x14\xffu\x10\xffu\x0c\xffu\x08\xff5' + _dword(old_addr))
        code.extend(_mov_eax(self.call_proc) + b'\xff\xd0\xc9\xc2\x10\x00')
        for at, label in fixups:
            struct.pack_into('<i', code, at, labels[label] - at - 4)
        if len(code) >= 496:
            raise OSError('窗口动作入口大小异常')
        self.memory.write(self.buffer, code)
        installer = _push(self.buffer) + _push(-4) + _push(self.hwnd) + _mov_eax(self.set_proc) + b'\xff\xd0\xa3' + _dword(old_addr) + b'\xc2\x04\x00'
        self.memory.write(self.buffer + 768, installer)
        try:
            previous = self.memory.run(self.buffer + 768)
        except TimeoutError:
            self.failed = True
            raise
        if not previous:
            self.memory.free(self.buffer)
            self.buffer = None
            raise OSError('安装本地命令入口失败')
        self.installed = True

    def send(self, handler_id, operation, parameter=0):
        return self.send_frame(struct.pack('<6I', 24, 1051, 0, handler_id, operation, parameter & 4294967295))

    def send_frame(self, payload):
        if self.failed:
            raise OSError('上次操作结果不确定，请重新连接后再操作')
        if isinstance(payload, bytes):
            if 20 <= len(payload) <= 96:
                if struct.unpack_from('<I', payload)[0] != len(payload):
                    raise ValueError('游戏请求格式无效')
        self.install()
        payload_addr = self.buffer + 576
        obj_addr = self.buffer + 512
        self.memory.write(payload_addr, payload + b'\x00' * (128 - len(payload)))
        self.memory.write(obj_addr, struct.pack('<5I', 0, payload_addr, len(payload), 0, 128))
        sent = self._message(self.COOKIE, obj_addr)
        if sent < len(payload) or sent > 128:
            raise OSError('游戏没有成功发送操作，请确认已进入单机角色')
        return sent

    def call_this(self, function, instance, arguments=()):
        """Call a verified x86 thiscall method on the game's window thread."""

        if self.failed:
            raise OSError('上次操作结果不确定，请重新连接后再操作')
        if self.base <= function < self.base + 9437184 or not function not in self._native_wrappers:
            if not instance or len(arguments) > 4:
                raise ValueError('原生游戏动作参数无效')
        self.install()
        address = self.buffer + 1024
        args = [int(value) & 4294967295 for value in arguments]
        frame = struct.pack('<10I', function, instance, len(args), *(args + [0] * (4 - len(args))), 0, 0, 0)
        self.memory.write(address, frame)
        if self._message(self.CALL, address) != 1 or self.memory.u32(address + 36) != 1:
            raise OSError('游戏未确认原生动作')
        return self.memory.u32(address + 32)

    def register_wrapper(self, code, offset=1792):
        self.install()
        if 1792 <= offset <= 3072:
            if not 0 < len(code) <= 3328 - offset:
                raise ValueError('原生动作包装大小无效')
        address = self.buffer + offset
        self.memory.write(address, code)
        _check(k32.FlushInstructionCache(self.memory.handle, address, len(code)), '刷新原生动作失败')
        self._native_wrappers.add(address)
        return address

    def stop_player(self):
        if not self.installed:
            if self.failed:
                raise OSError('游戏入口未确认安装，请先等待窗口响应')
            self.install()
        if self._message(self.STOP) != 1:
            raise OSError('游戏未确认停止挂机')
        self.failed = False

    def close(self):
        if self.memory.handle and self.memory.alive() and self.installed:
            if self.failed:
                self.memory.close()
                return
            result = self._message(self.RELEASE)
            if result != 1:
                self.memory.close()
                return
            self.installed = False
        self.buffer = None
        self.memory.close()


