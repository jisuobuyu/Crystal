'''Small, explicitly scoped Windows process access helpers for BackMir.'''

from __future__ import annotations
import ctypes as C
from ctypes import wintypes as W
import struct
k32 = C.WinDLL('kernel32', use_last_error=True)
POINTER_BITS = C.sizeof(C.c_void_p) * 8
GET_CONTEXT_API = 'Wow64GetThreadContext' if POINTER_BITS == 64 else 'GetThreadContext'
SET_CONTEXT_API = 'Wow64SetThreadContext' if POINTER_BITS == 64 else 'SetThreadContext'
X86_CONTEXT_SIZE = 716
X86_CONTEXT_CONTROL = 65537
X86_CONTEXT_EIP = 184

class PROCESSENTRY32W(C.Structure):
    _fields_ = [('dwSize', W.DWORD), ('cntUsage', W.DWORD), ('th32ProcessID', W.DWORD), ('th32DefaultHeapID', C.c_size_t), ('th32ModuleID', W.DWORD), ('cntThreads', W.DWORD), ('th32ParentProcessID', W.DWORD), ('pcPriClassBase', W.LONG), ('dwFlags', W.DWORD), ('szExeFile', W.WCHAR * 260)]

class MODULEENTRY32W(C.Structure):
    _fields_ = [('dwSize', W.DWORD), ('th32ModuleID', W.DWORD), ('th32ProcessID', W.DWORD), ('GlblcntUsage', W.DWORD), ('ProccntUsage', W.DWORD), ('modBaseAddr', C.c_void_p), ('modBaseSize', W.DWORD), ('hModule', W.HMODULE), ('szModule', W.WCHAR * 256), ('szExePath', W.WCHAR * 260)]

def _declare(name, args, result):
    fn = getattr(k32, name)
    fn.argtypes, fn.restype = args, result
    return fn

_declare('CreateToolhelp32Snapshot', [W.DWORD, W.DWORD], W.HANDLE)
_declare('Process32FirstW', [W.HANDLE, C.POINTER(PROCESSENTRY32W)], W.BOOL)
_declare('Process32NextW', [W.HANDLE, C.POINTER(PROCESSENTRY32W)], W.BOOL)
_declare('Module32FirstW', [W.HANDLE, C.POINTER(MODULEENTRY32W)], W.BOOL)
_declare('Module32NextW', [W.HANDLE, C.POINTER(MODULEENTRY32W)], W.BOOL)
_declare('CloseHandle', [W.HANDLE], W.BOOL)
_declare('OpenProcess', [W.DWORD, W.BOOL, W.DWORD], W.HANDLE)
_declare('ReadProcessMemory', [W.HANDLE, C.c_void_p, C.c_void_p, C.c_size_t, C.POINTER(C.c_size_t)], W.BOOL)
_declare('WriteProcessMemory', [W.HANDLE, C.c_void_p, C.c_void_p, C.c_size_t, C.POINTER(C.c_size_t)], W.BOOL)
_declare('VirtualAllocEx', [W.HANDLE, C.c_void_p, C.c_size_t, W.DWORD, W.DWORD], C.c_void_p)
_declare('VirtualFreeEx', [W.HANDLE, C.c_void_p, C.c_size_t, W.DWORD], W.BOOL)
_declare('VirtualProtectEx', [W.HANDLE, C.c_void_p, C.c_size_t, W.DWORD, C.POINTER(W.DWORD)], W.BOOL)
_declare('OpenThread', [W.DWORD, W.BOOL, W.DWORD], W.HANDLE)
_declare('SuspendThread', [W.HANDLE], W.DWORD)
_declare('ResumeThread', [W.HANDLE], W.DWORD)
_declare(GET_CONTEXT_API, [W.HANDLE, C.c_void_p], W.BOOL)
_declare(SET_CONTEXT_API, [W.HANDLE, C.c_void_p], W.BOOL)
_declare('CreateRemoteThread', [W.HANDLE, C.c_void_p, C.c_size_t, C.c_void_p, C.c_void_p, W.DWORD, C.POINTER(W.DWORD)], W.HANDLE)
_declare('WaitForSingleObject', [W.HANDLE, W.DWORD], W.DWORD)
_declare('GetExitCodeThread', [W.HANDLE, C.POINTER(W.DWORD)], W.BOOL)
_declare('GetExitCodeProcess', [W.HANDLE, C.POINTER(W.DWORD)], W.BOOL)
_declare('FlushInstructionCache', [W.HANDLE, C.c_void_p, C.c_size_t], W.BOOL)
_declare('CreateFileW', [W.LPCWSTR, W.DWORD, W.DWORD, C.c_void_p, W.DWORD, W.DWORD, W.HANDLE], W.HANDLE)
_declare('GetFileSizeEx', [W.HANDLE, C.POINTER(C.c_longlong)], W.BOOL)
_declare('ReadFile', [W.HANDLE, C.c_void_p, W.DWORD, C.POINTER(W.DWORD), C.c_void_p], W.BOOL)
INVALID_HANDLE = C.c_void_p(-1).value

def _check(value, operation):
    if not value or value == INVALID_HANDLE:
        raise OSError(C.get_last_error(), operation)
    return value

class CodePatchError(OSError):
    '''A failed patch may have committed; callers must inspect actual bytes.'''

    def __init__(self, original_error, cleanup_errors, entry_state, commit_uncertain):
        self.original_error = original_error
        self.cleanup_errors = tuple(cleanup_errors)
        self.entry_state = entry_state
        self.commit_uncertain = commit_uncertain
        parts = [str(original_error)] if original_error is not None else ['命令入口写入后清理失败']
        parts.extend((f'{operation}: {error}' for operation, error in cleanup_errors))
        if commit_uncertain:
            parts.append('入口可能已提交，必须核对实际字节；不能按异常认定补丁未安装')
        super().__init__('; '.join(parts))


def processes():
    handle = _check(k32.CreateToolhelp32Snapshot(2, 0), '枚举进程失败')
    try:
        entry = PROCESSENTRY32W()
        entry.dwSize = C.sizeof(entry)
        ok = k32.Process32FirstW(handle, C.byref(entry))
        while ok:
            yield (entry.th32ProcessID, entry.szExeFile)
            ok = k32.Process32NextW(handle, C.byref(entry))
    finally:
        k32.CloseHandle(handle)

def modules(pid):
    handle = _check(k32.CreateToolhelp32Snapshot(24, pid), '读取游戏模块失败')
    try:
        entry = MODULEENTRY32W()
        entry.dwSize = C.sizeof(entry)
        out = {}
        ok = k32.Module32FirstW(handle, C.byref(entry))
        while ok:
            out[entry.szModule.lower()] = {'base': entry.modBaseAddr, 'size': entry.modBaseSize, 'path': entry.szExePath}
            ok = k32.Module32NextW(handle, C.byref(entry))
    finally:
        k32.CloseHandle(handle)
    return out

def read_shared_file(path):
    handle = _check(k32.CreateFileW(str(path), 2147483648, 7, None, 3, 0, None), '读取备份文件失败')
    try:
        size = C.c_longlong()
        _check(k32.GetFileSizeEx(handle, C.byref(size)), '读取文件长度失败')
        result = bytearray()
        while len(result) < size.value:
            count = min(1048576, size.value - len(result))
            buf = C.create_string_buffer(count)
            got = W.DWORD()
            _check(k32.ReadFile(handle, buf, count, C.byref(got), None), '读取文件失败')
            if not got.value:
                break
            result.extend(buf.raw[:got.value])
        if len(result) != size.value:
            raise OSError('备份时文件长度发生变化，请重试')
    finally:
        k32.CloseHandle(handle)
    return bytes(result)

class ProcessMemory:
    def __init__(self, pid, writable=False):
        self.pid, self.writable = pid, writable
        if writable:
            self.handle = _check(k32.OpenProcess(1080 | (34 if writable else 0), False, pid), '无法连接游戏进程')
            return
        self.handle = _check(k32.OpenProcess(1040, False, pid), '无法读取游戏进程')

    def close(self):
        if self.handle:
            k32.CloseHandle(self.handle)
            self.handle = None

    def alive(self):
        code = W.DWORD()
        return bool(self.handle and k32.GetExitCodeProcess(self.handle, C.byref(code)) and code.value == 259)

    def read(self, address, size):
        if address <= 0 or size < 0 or size > 16777216:
            raise ValueError('无效的读取范围')
        buf = C.create_string_buffer(size)
        got = C.c_size_t()
        _check(k32.ReadProcessMemory(self.handle, address, buf, size, C.byref(got)), '读取游戏状态失败')
        if got.value != size:
            raise OSError('游戏状态读取不完整')
        return buf.raw

    def u32(self, address):
        return struct.unpack('<I', self.read(address, 4))[0]

    def i32(self, address):
        return struct.unpack('<i', self.read(address, 4))[0]

    def u8(self, address):
        return self.read(address, 1)[0]

    def cstring(self, address, limit=128, encoding='gbk'):
        return self.read(address, limit).split(b'\x00', 1)[0].decode(encoding, errors='replace')

    def write(self, address, value):
        if not self.writable:
            raise PermissionError('连接为只读')
        data = bytes(value)
        buf = C.create_string_buffer(data)
        got = C.c_size_t()
        _check(k32.WriteProcessMemory(self.handle, address, buf, len(data), C.byref(got)), '发送操作失败')
        if got.value != len(data):
            raise OSError('操作写入不完整')

    def allocate(self, size):
        if not self.writable:
            raise PermissionError('连接为只读')
        return _check(k32.VirtualAllocEx(self.handle, None, size, 12288, 64), '分配命令缓冲区失败')

    def free(self, address):
        _check(k32.VirtualFreeEx(self.handle, address, 0, 32768), '释放命令缓冲区失败')

    def patch_code(self, address, expected, replacement, trampoline=None):
        '''Replace an entry with suspended threads and independent cleanup.

        Trampolines must remain allocated, including on any failure. A
        CodePatchError exposes the original failure, all cleanup failures and
        actual entry state; an exception alone never proves no write occurred.
        '''

        if len(expected) != len(replacement):
            raise ValueError('补丁长度不一致')
        class THREADENTRY32(C.Structure):
            _fields_ = [('dwSize', W.DWORD), ('cntUsage', W.DWORD), ('th32ThreadID', W.DWORD), ('th32OwnerProcessID', W.DWORD), ('tpBasePri', W.LONG), ('tpDeltaPri', W.LONG), ('dwFlags', W.DWORD)]

        _declare('Thread32First', [W.HANDLE, C.POINTER(THREADENTRY32)], W.BOOL)
        _declare('Thread32Next', [W.HANDLE, C.POINTER(THREADENTRY32)], W.BOOL)
        snapshot = _check(k32.CreateToolhelp32Snapshot(4, 0), '枚举游戏线程失败')
        handles, opened, contexts, moved = [], [], [], []
        old = W.DWORD()
        protection_changed = False
        wrote = False
        original_error = None
        cleanup_errors = []
        entry_state = 'unknown'
        def cleanup(operation, action):
            try:
                action()
                return
            except Exception as exc:
                cleanup_errors.append((operation, exc))

        def restore_protection():
            for _ in range(3):
                previous = W.DWORD()
                if k32.VirtualProtectEx(self.handle, address, len(replacement), old.value, C.byref(previous)):
                    return
            raise OSError(C.get_last_error(), '恢复命令入口页保护失败')

        def resume_thread(handle):
            for _ in range(3):
                if k32.ResumeThread(handle) not in (4294967295, -1):
                    return
            raise OSError(C.get_last_error(), '恢复游戏线程运行失败')

        try:
            entry = THREADENTRY32()
            entry.dwSize = C.sizeof(entry)
            ok = k32.Thread32First(snapshot, C.byref(entry))
            while ok:
                if entry.th32OwnerProcessID == self.pid:
                    handle = _check(k32.OpenThread(26, False, entry.th32ThreadID), '无法暂停游戏线程')
                    opened.append(handle)
                    if k32.SuspendThread(handle) in (4294967295, -1):
                        raise OSError('暂停游戏线程失败')
                    handles.append(handle)
                ok = k32.Thread32Next(snapshot, C.byref(entry))
            if not handles:
                raise OSError('未找到游戏线程')
            if self.read(address, len(expected)) != expected:
                raise OSError('游戏命令入口已变化，已停止适配')
            entry_state = 'expected'
            for handle in handles:
                context = C.create_string_buffer(X86_CONTEXT_SIZE)
                struct.pack_into('<I', context, 0, X86_CONTEXT_CONTROL)
                _check(getattr(k32, GET_CONTEXT_API)(handle, context), '读取游戏线程位置失败')
                ip = struct.unpack_from('<I', context, X86_CONTEXT_EIP)[0]
                contexts.append((handle, context, bytes(context), ip))
                if address <= ip < address + len(expected):
                    if not trampoline is None:
                        continue
                raise OSError('游戏正在进入命令处理，请稍后重试')
            _check(k32.VirtualProtectEx(self.handle, address, len(replacement), 64, C.byref(old)), '开启临时命令入口失败')
            protection_changed = True
            for handle, context, original_context, ip in contexts:
                if address <= ip < address + len(expected):
                    redirected_ip = trampoline + ip - address
                    struct.pack_into('<I', context, X86_CONTEXT_EIP, redirected_ip)
                    moved.append((handle, original_context, redirected_ip))
                    _check(getattr(k32, SET_CONTEXT_API)(handle, context), '调整游戏线程位置失败')
            wrote = True
            self.write(address, replacement)
            _check(k32.FlushInstructionCache(self.handle, address, len(replacement)), '刷新游戏命令入口失败')
            entry_state = 'replacement'
        except Exception as exc:
            original_error = exc
            if wrote:
                cleanup('回滚命令入口写入', (lambda: self.write(address, expected)))
                cleanup('回滚命令入口缓存', (lambda: _check(k32.FlushInstructionCache(self.handle, address, len(expected)), '回滚命令入口失败')))
                try:
                    actual = self.read(address, len(expected))
                    entry_state = 'expected' if actual == expected else 'replacement' if actual == replacement else 'unknown'
                except Exception as read_error:
                    entry_state = 'unknown'
                    cleanup_errors.append(('核对回滚命令入口', read_error))
            for handle, original_context, redirected_ip in reversed(moved):
                context = C.create_string_buffer(original_context, len(original_context))
                if entry_state != 'expected':
                    struct.pack_into('<I', context, X86_CONTEXT_EIP, redirected_ip)
                cleanup('恢复游戏线程位置', (lambda handle=handle, context=context: _check(getattr(k32, SET_CONTEXT_API)(handle, context), '恢复线程位置失败')))
            try:
                pass
            finally:
                if protection_changed:
                    cleanup('恢复命令入口页保护', restore_protection)
                for handle in reversed(handles):
                    cleanup('恢复游戏线程运行', (lambda handle=handle: resume_thread(handle)))
                for handle in reversed(opened):
                    cleanup('关闭游戏线程句柄', (lambda handle=handle: _check(k32.CloseHandle(handle), '关闭游戏线程句柄失败')))
                cleanup('关闭线程快照句柄', (lambda: _check(k32.CloseHandle(snapshot), '关闭线程快照句柄失败')))
        if protection_changed:
            cleanup('恢复命令入口页保护', restore_protection)
        for handle in reversed(handles):
            cleanup('恢复游戏线程运行', (lambda handle=handle: resume_thread(handle)))
        for handle in reversed(opened):
            cleanup('关闭游戏线程句柄', (lambda handle=handle: _check(k32.CloseHandle(handle), '关闭游戏线程句柄失败')))
        cleanup('关闭线程快照句柄', (lambda: _check(k32.CloseHandle(snapshot), '关闭线程快照句柄失败')))
        if original_error is not None or cleanup_errors:
            commit_uncertain = wrote and entry_state != 'expected'
            raise CodePatchError(original_error, cleanup_errors, entry_state, commit_uncertain) from original_error

    def run(self, address, param=0, timeout_ms=3000):
        if not self.writable:
            raise PermissionError('连接为只读')
        _check(k32.FlushInstructionCache(self.handle, address, 4096), '刷新指令失败')
        handle = _check(k32.CreateRemoteThread(self.handle, None, 0, address, param, 0, None), '执行游戏命令失败')
        try:
            status = k32.WaitForSingleObject(handle, timeout_ms)
            if status == 258:
                raise TimeoutError('游戏命令超时；请暂停操作并重新连接')
            if status != 0:
                raise OSError('等待游戏命令失败')
            code = W.DWORD()
            _check(k32.GetExitCodeThread(handle, C.byref(code)), '读取命令结果失败')
        finally:
            k32.CloseHandle(handle)
        return code.value


