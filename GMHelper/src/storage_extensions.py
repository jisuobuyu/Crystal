'''Temporary, explicitly authorized extended-storage distance gates.

Only two already verified ShopOpReq conditional branches are intercepted. The
original item lookup, capacity, bag transfer and synchronization code executes
on its ordinary server request thread. Opening a window does not unlock pages.
Callers must pass the existing current executable fingerprint/loopback gates.
Executable pages are retained after removal to protect in-flight callbacks.
'''

from __future__ import annotations
import struct
from gm_extensions import _Code
from win32_memory import (ProcessMemory, k32, _check)

def _jump(address, target):
    return b'\xe9' + struct.pack('<i', target - address - 5)

def default_storage():
    return {'active': False, 'installed': False, 'verified': True, 'store_bypasses': 0, 'fetch_bypasses': 0, 'warning': ''}

class StorageExtensions:
    SITES = (4822583, 4823233)
    ORIGINALS = bytes.fromhex('0f843f050000'), bytes.fromhex('0f84b5020000')
    REJECT = 4823932
    def __init__(self, pid, base, hero, handler):
        if type(hero) is int and type(handler) is int:
            if 65536 <= hero < 4294967295:
                if not 0 < handler < 4294967295:
                    raise ValueError('扩展仓库授权角色无效')
        self.memory = ProcessMemory(pid, writable=True)
        self.base, self.hero, self.handler = base, hero, handler
        self.page, self.data, self.closed = None, None, False
        self.flags = [False, False]
        self.sites = tuple((self.va(address) for address in self.SITES))
        try:
            slots = struct.unpack('<16I', self.memory.read(self.va(6085088), 64))
            if slots.count(hero) == 1:
                if sum((bool(pointer) for pointer in slots)) != 1:
                    raise OSError('扩展仓库要求单机服务端只有当前一个角色')
            self.hero_slot = self.va(6085088) + slots.index(hero) * 4
            self._identity(hero, handler)
            return
        except Exception:
            self.memory.close()
            raise

    def va(self, preferred):
        return self.base + preferred - 4194304

    @property
    def installed(self):
        return all(self.flags)

    def _identity(self, hero, handler):
        if self.closed:
            raise OSError('扩展仓库连接已关闭')
        if (hero, handler) != (self.hero, self.handler):
            raise OSError('扩展仓库授权角色已变化')
        if self.memory.u32(self.va(6155108)) != 1:
            raise OSError('扩展仓库临时服务仅适用于普通单机模式')
        if self.memory.u32(self.hero_slot) != self.hero:
            raise OSError('扩展仓库角色已退出或切换')
        if self.memory.u32(hero) != self.va(5884676) or self.memory.u32(hero + 4) != handler or self.memory.u32(hero + 12) != 1:
            raise OSError('扩展仓库角色身份与当前版本不一致')
        if self.memory.u8(hero + 372) != 1:
            raise OSError('扩展仓库远程存取需要开启 GM')
        if not 1 <= self.memory.u8(hero + 386) <= 6:
            raise OSError('角色尚未解锁有效扩展仓库，打开服务不会自动扩容')

    def _gate_code(self, index):
        c = _Code(self.page + index * 512)
        c.branch(b'\x0f\x85', 'pass')
        c.emit(b'\x9c`')
        c.emit(b'\x81=')
        c.u32(self.va(6155108))
        c.u32(1)
        c.branch(b'\x0f\x85', 'reject')
        c.emit(b'\x83=')
        c.u32(self.data + 8)
        c.emit(b'\x01')
        c.branch(b'\x0f\x85', 'reject')
        c.emit(b';\x1d')
        c.u32(self.data)
        c.branch(b'\x0f\x85', 'reject')
        c.emit(b';\x1d')
        c.u32(self.hero_slot)
        c.branch(b'\x0f\x85', 'reject')
        c.emit(b'\x85\xdb')
        c.branch(b'\x0f\x84', 'reject')
        c.emit(b'\x81;')
        c.u32(self.va(5884676))
        c.branch(b'\x0f\x85', 'reject')
        c.emit(b'\x8bC\x04;\x05')
        c.u32(self.data + 4)
        c.branch(b'\x0f\x85', 'reject')
        c.emit(b'\x83{\x0c\x01')
        c.branch(b'\x0f\x85', 'reject')
        c.emit(b'\x80\xbb')
        c.u32(372)
        c.emit(b'\x01')
        c.branch(b'\x0f\x85', 'reject')
        c.emit(b'\x80\xbb')
        c.u32(386)
        c.emit(b'\x00')
        c.branch(b'\x0f\x84', 'reject')
        c.emit(b'\x80\xbb')
        c.u32(386)
        c.emit(b'\x06')
        c.branch(b'\x0f\x87', 'reject')
        c.emit(b'\xff\x05')
        c.u32(self.data + 12 + index * 4)
        c.emit(b'a\x9d')
        c.branch(b'\xe9', 'pass')
        c.mark('reject')
        c.emit(b'a\x9d')
        c.emit(_jump(c.base + len(c.data), self.va(self.REJECT)))
        c.mark('pass')
        c.emit(_jump(c.base + len(c.data), self.sites[index] + 6))
        code = c.finish()
        if len(code) >= 512:
            raise OSError('扩展仓库代码大小异常')
        return code

    def _prepare(self):
        if self.page:
            return
        self.page = self.memory.allocate(4096)
        self.data = self.page + 3840
        self.memory.write(self.data, struct.pack('<5I', self.hero, self.handler, 0, 0, 0))
        self.install_trampolines, self.patches = [], []
        self.retire_trampolines = []
        for index, site in enumerate(self.sites):
            wrapper = self.page + index * 512
            original_trampoline = self.page + 3072 + index * 64
            retire_trampoline = self.page + 3328 + index * 64
            self.memory.write(wrapper, self._gate_code(index))
            old = b'\x0f\x84' + struct.pack('<i', self.va(self.REJECT) - original_trampoline - 6)
            old += _jump(original_trampoline + 6, site + 6)
            retired = _jump(retire_trampoline, wrapper) + b'\x90' + _jump(retire_trampoline + 6, site + 6)
            self.memory.write(original_trampoline, old)
            self.memory.write(retire_trampoline, retired)
            self.patches.append(_jump(site, wrapper) + b'\x90')
            self.install_trampolines.append(original_trampoline)
            self.retire_trampolines.append(retire_trampoline)
            continue
        _check(k32.FlushInstructionCache(self.memory.handle, self.page, 4096), '刷新扩展仓库代码失败')

    def authorize(self):
        """Explicitly allow this Hero's distant extended-store requests.

        Call immediately before op249 opens the already unlocked warehouse;
        revoke if opening fails. Maintenance must call snapshot periodically.
        """

        try:
            self._identity(self.hero, self.handler)
            for index, site in enumerate(self.sites):
                expected = self.patches[index] if self.flags[index] else self.ORIGINALS[index]
                if not self.memory.read(site, 6) != expected:
                    continue
                raise OSError('扩展仓库存取入口已变化，请重启游戏后重新连接')
            self._prepare()
            for index, site in enumerate(self.sites):
                if self.flags[index]:
                    continue
                self.memory.patch_code(site, self.ORIGINALS[index], self.patches[index], self.install_trampolines[index])
                self.flags[index] = True
            self._identity(self.hero, self.handler)
            self.memory.write(self.data + 8, struct.pack('<I', 1))
            if self.memory.u32(self.data + 8) != 1:
                raise OSError('扩展仓库授权未确认')
        except Exception:
            self.revoke()
            raise
        state = self.snapshot(self.hero, self.handler)
        if not state['active']:
            raise OSError(state['warning'] or '扩展仓库授权未激活')
        return state

    def snapshot(self, hero, handler):
        state = default_storage()
        if not any(self.flags):
            return state
        state['installed'] = self.installed
        try:
            if not self.memory.alive():
                raise OSError('游戏已退出')
            if not self.installed:
                raise OSError('扩展仓库存取入口安装不完整')
            for index, site in enumerate(self.sites):
                if not self.memory.read(site, 6) != self.patches[index]:
                    continue
                raise OSError('扩展仓库存取入口已变化')
            self._identity(hero, handler)
            hero_value, id_value, auth, stores, fetches = struct.unpack('<5I', self.memory.read(self.data, 20))
            if (hero_value, id_value) != (self.hero, self.handler) or auth != 1:
                raise OSError('扩展仓库临时授权已失效')
        except Exception as exc:
            warning = str(exc)
            try:
                self.revoke()
            except Exception as restore:
                warning += '；' + str(restore)
        return {**state, 'active': True, 'store_bypasses': stores, 'fetch_bypasses': fetches}

    def revoke(self):
        '''Disable authorization, restore both branches, retain remote pages.'''

        if self.closed:
            return
        errors = []
        if self.memory.alive():
            if self.page:
                try:
                    self.memory.write(self.data + 8, struct.pack('<I', 0))
                except Exception as exc:
                    errors.append(exc)
            for index, site in enumerate(self.sites):
                if self.flags[index]:
                    try:
                        self.memory.patch_code(site, self.patches[index], self.ORIGINALS[index], self.retire_trampolines[index])
                        self.flags[index] = False
                    except Exception as exc:
                        errors.append(exc)
                        continue
        else:
            self.flags[:] = [False, False]
        if errors:
            raise OSError('恢复扩展仓库存取门槛失败：' + '；'.join((str(exc) for exc in errors)))

    def close(self):
        if self.closed:
            return
        try:
            self.revoke()
        finally:
            self.memory.close()
            self.closed = True


