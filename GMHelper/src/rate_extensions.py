"""Temporary, actor-scoped kill reward/drop probability hooks for verified 3.11.01.

Legacy GM op15/op16 are ignored by ordinary singleplayer (server mode 1).
These hooks preserve native bonuses, reward packets and team distribution, and
run on the server's ordinary game thread. No file or game mode is modified.
Executable pages stay allocated after removal so in-flight calls remain safe.
"""

from __future__ import annotations
import struct
import os
import ctypes as C
from gm_extensions import _Code
from win32_memory import (ProcessMemory, k32, _check)

def _relative(opcode, address, target):
    return opcode + struct.pack('<i', target - address - 5)

def default_rates():
    return {'exp_multiplier': 1, 'drop_multiplier': 1, 'active': False, 'verified': True, 'warning': ''}

class RateExtensions:
    EXP_SITE = 5033927
    EXP_TARGET = 4745056
    EXP_ORIGINAL = bytes.fromhex('e89497fbff')
    DROP_ENTRY = 4466512
    DROP_ORIGINAL = bytes.fromhex('558bec6aff')
    MAX_AWARD = 100000000
    PAGE_SIZE = 4096
    MARKER_OFFSET = 3968
    MARKER_MAGIC = b'BMRATE31'
    MARKER_VERSION = 1
    def __init__(self, pid, base, hero, handler):
        self.memory = ProcessMemory(pid, writable=True)
        self.base, self.hero, self.handler = base, hero, handler
        self.page = None
        self.installed_exp = self.installed_drop = False
        self._thread_cleanup_error = None
        self.exp_site, self.drop_entry = self.va(self.EXP_SITE), self.va(self.DROP_ENTRY)
        slots = struct.unpack('<16I', self.memory.read(self.va(6085088), 64))
        if slots.count(hero) == 1:
            if sum((bool(pointer) for pointer in slots)) != 1:
                self.memory.close()
                raise OSError('倍率功能要求单机服务端只有当前一个角色，已停止操作')
        self.hero_slot = self.va(6085088) + 4 * slots.index(hero)

    def va(self, preferred):
        return self.base + preferred - 4194304

    @property
    def installed(self):
        return self.installed_exp and self.installed_drop

    def _alive(self):
        if not self.memory.handle:
            return False
        code = C.c_uint32()
        _check(k32.GetExitCodeProcess(self.memory.handle, C.byref(code)), '查询倍率进程状态失败')
        return code.value == 259

    def _remember_thread_cleanup_failure(self, error):
        if any((operation in ('恢复游戏线程运行', '恢复游戏线程位置') for operation, _ in getattr(error, 'cleanup_errors', ()))):
            self._thread_cleanup_error = error

    def _entry_state(self):
        '''Read both before any restoration write, including uncertain commits.'''

        states = {}
        for flag, address, patch, original in ('installed_exp', self.exp_site, self.exp_patch, self.EXP_ORIGINAL), ('installed_drop', self.drop_entry, self.drop_patch, self.DROP_ORIGINAL):
            actual = self.memory.read(address, 5)
            if actual == original:
                states[flag] = False
            elif actual == patch:
                states[flag] = True
            else:
                raise OSError('倍率结算入口出现未知修改，未覆盖；请先检查游戏与其他工具')
        return states

    def recover_owned(self):
        """Disable and retire exact orphaned 3.11.01 hooks after mutex ownership.

        No allocation or execution occurs here. Full code/trampoline/data
        fingerprints are mandatory, including legacy pages without a marker.
        A half-restored pair is accepted only when its remaining page contains
        both complete wrappers. Success keeps this instance's memory open.
        """

        if self._thread_cleanup_error is not None:
            raise OSError('游戏线程恢复未确认，请退出游戏后重启；保留倍率恢复状态') from self._thread_cleanup_error
        entries = self.memory.read(self.exp_site, 5), self.memory.read(self.drop_entry, 5)
        native = self.EXP_ORIGINAL, self.DROP_ORIGINAL
        if entries == native:
            return False
        pages = []
        for raw, original, opcode, entry, offset in (entries[0], native[0], 232, self.exp_site, 0), (entries[1], native[1], 233, self.drop_entry, 512):
            if raw == original:
                continue
            if raw[0] != opcode:
                raise OSError('倍率结算入口出现未知修改，未覆盖；请先检查游戏与其他工具')
            page = entry + 5 + struct.unpack('<i', raw[1:])[0] - offset
            if page < 65536 or page > 2147418112 or page % self.PAGE_SIZE or self.base <= page < self.base + 3145728:
                raise OSError('倍率结算入口出现未知修改，未覆盖；未找到可验证的本助手代码页')
            pages.append(page)
        if not pages or len(set(pages)) != 1:
            raise OSError('倍率结算入口出现未知修改，未覆盖；两个入口未指向同一助手代码页')
        page = pages[0]
        try:
            raw_page = self.memory.read(page, self.PAGE_SIZE)
        except OSError as exc:
            raise OSError('倍率结算入口出现未知修改，未覆盖；助手代码页无法完整核对') from exc
        saved_hero, saved_handler, exp, drop, authorized = struct.unpack_from('<3IfI', raw_page, 3840)
        if 65536 <= saved_hero < 2147483648 and not saved_hero % 4:
            if 1 <= saved_handler <= 2147483647:
                if 1 <= exp <= 100:
                    if drop not in range(1, 11) or authorized not in (0, 1):
                        raise OSError('倍率旧页数据无效，未覆盖；请重启游戏后重连')
        marker = raw_page[self.MARKER_OFFSET:self.MARKER_OFFSET + 20]
        if marker != b'\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00':
            magic, version, owner_pid, server_pid = struct.unpack('<8s3I', marker)
            if magic != self.MARKER_MAGIC or version != self.MARKER_VERSION or not owner_pid or server_pid != self.memory.pid:
                raise OSError('倍率代码页标识不符合本助手，未覆盖')
        probe = RateExtensions.__new__(RateExtensions)
        probe.base, probe.page, probe.data = self.base, page, page + 3840
        probe.exp_site, probe.drop_entry = self.exp_site, self.drop_entry
        probe.exp_trampoline, probe.exp_retire = page + 3072, page + 3104
        probe.drop_trampoline = page + 3328
        expected_trampolines = (3072, _relative(b'\xe8', page + 3072, self.va(self.EXP_TARGET)) + _relative(b'\xe9', page + 3077, self.exp_site + 5)), (3104, _relative(b'\xe8', page + 3104, page) + _relative(b'\xe9', page + 3109, self.exp_site + 5)), (3328, self.DROP_ORIGINAL + _relative(b'\xe9', page + 3333, self.drop_entry + 5))
        if any((raw_page[offset:offset + len(code)] != code for offset, code in expected_trampolines)):
            raise OSError('倍率旧页原生跳板不匹配，未覆盖')
        matching_slot = None
        for index in range(16):
            probe.hero_slot = self.va(6085088) + index * 4
            exp_code, drop_code = probe._exp_code(), probe._drop_code()
            if raw_page[:len(exp_code)] != exp_code:
                continue
            if not raw_page[512:512 + len(drop_code)] == drop_code:
                continue
            matching_slot = probe.hero_slot
            exp
            break
        if matching_slot is None:
            raise OSError('倍率结算入口出现未知修改，未覆盖；完整代码不属于本版助手')
        self.page, self.data = page, page + 3840
        self.exp_trampoline, self.exp_retire = probe.exp_trampoline, probe.exp_retire
        self.drop_trampoline = probe.drop_trampoline
        self.exp_patch = _relative(b'\xe8', self.exp_site, page)
        self.drop_patch = _relative(b'\xe9', self.drop_entry, page + 512)
        self.installed_exp = entries[0] == self.exp_patch
        self.installed_drop = entries[1] == self.drop_patch
        self._uninstall(close_memory=False)
        return True

    def _exp_code(self):
        c = _Code(self.page)
        c.emit(b'\x81=')
        c.u32(self.va(6155108))
        c.u32(1)
        c.branch(b'\x0f\x85', 'original')
        c.emit(b'\x83=')
        c.u32(self.data + 16)
        c.emit(b'\x01')
        c.branch(b'\x0f\x85', 'original')
        c.emit(b';\r')
        c.u32(self.data)
        c.branch(b'\x0f\x85', 'original')
        c.emit(b';\r')
        c.u32(self.hero_slot)
        c.branch(b'\x0f\x85', 'original')
        c.emit(b'\x8bA\x04;\x05')
        c.u32(self.data + 4)
        c.branch(b'\x0f\x85', 'original')
        c.emit(b'\x80\xb9')
        c.u32(372)
        c.emit(b'\x01')
        c.branch(b'\x0f\x85', 'original')
        c.emit(b'\x8bD$\x04\x85\xc0')
        c.branch(b'\x0f\x8e', 'original')
        c.emit(b'\xa3')
        c.u32(self.data + 36)
        c.emit(b'\x83=')
        c.u32(self.data + 8)
        c.emit(b'\x01')
        c.branch(b'\x0f\x84', 'award')
        c.emit(b'\xf7%')
        c.u32(self.data + 8)
        c.emit(b'\x85\xd2')
        c.branch(b'\x0f\x85', 'clamp')
        c.emit(b'=')
        c.u32(self.MAX_AWARD)
        c.branch(b'\x0f\x86', 'room')
        c.mark('clamp')
        c.emit(b'\xb8')
        c.u32(self.MAX_AWARD)
        c.emit(b'\xff\x05')
        c.u32(self.data + 44)
        c.mark('room')
        c.emit(b'QP')
        c.call(self.va(4490704))
        c.emit(b'\xba')
        c.u32(2147483647)
        c.emit(b';\xc2')
        c.branch(b'\x0f\x83', 'no_room')
        c.emit(b'+\xd0')
        c.branch(b'\xe9', 'room_checked')
        c.mark('no_room')
        c.emit(b'3\xd2')
        c.mark('room_checked')
        c.emit(b'XY;\xc2')
        c.branch(b'\x0f\x86', 'award')
        c.emit(b'\x8b\xc2\xff\x05')
        c.u32(self.data + 44)
        c.mark('award')
        c.emit(b'\x89D$\x04\xa3')
        c.u32(self.data + 40)
        c.emit(b'\xff\x05')
        c.u32(self.data + 32)
        c.emit(b'\x85\xc0')
        c.branch(b'\x0f\x85', 'original')
        c.emit(b'\xc2\x04\x00')
        c.mark('original')
        c.emit(_relative(b'\xe9', c.base + len(c.data), self.va(self.EXP_TARGET)))
        return c.finish()

    def _drop_code(self):
        c = _Code(self.page + 512)
        c.emit(b'S\x8b\xd9')
        c.call(self.drop_trampoline)
        c.emit(b'\xff\x05')
        c.u32(self.data + 64)
        c.emit(b'\xf3\x0f\x11\x05')
        c.u32(self.data + 72)
        c.emit(b'\x8b\x03\x85\xc0')
        c.branch(b'\x0f\x84', 'complete')
        c.emit(b'\x8b@\x18\xa3')
        c.u32(self.data + 68)
        c.emit(b'\x81=')
        c.u32(self.va(6155108))
        c.u32(1)
        c.branch(b'\x0f\x85', 'complete')
        c.emit(b'\x83=')
        c.u32(self.data + 16)
        c.emit(b'\x01')
        c.branch(b'\x0f\x85', 'complete')
        c.emit(b'\x8b\x03\x85\xc0')
        c.branch(b'\x0f\x84', 'complete')
        c.emit(b'\x83x\x18\x00')
        c.branch(b'\x0f\x85', 'complete')
        c.emit(b'\x8b\x15')
        c.u32(self.hero_slot)
        c.emit(b';\x15')
        c.u32(self.data)
        c.branch(b'\x0f\x85', 'complete')
        c.emit(b'\x85\xd2')
        c.branch(b'\x0f\x84', 'complete')
        for index in range(16):
            address = self.va(6085088) + 4 * index
            if address == self.hero_slot:
                continue
            c.emit(b'\x83=')
            c.u32(address)
            c.emit(b'\x00')
            c.branch(b'\x0f\x85', 'complete')
        c.emit(b'\xf3\x0f\x11\x05')
        c.u32(self.data + 52)
        c.emit(b'\xf3\x0fY\x05')
        c.u32(self.data + 12)
        c.emit(b'\xf3\x0f\x11\x05')
        c.u32(self.data + 56)
        c.emit(b'\xff\x05')
        c.u32(self.data + 48)
        c.mark('complete')
        c.emit(b'[\xc3')
        return c.finish()

    def install(self):
        if self._thread_cleanup_error is not None:
            raise OSError('游戏线程恢复未确认，请退出游戏后重启；已停止设置倍率') from self._thread_cleanup_error
        if self.installed:
            states = self._entry_state()
            for flag, value in states.items():
                setattr(self, flag, value)
            if self.installed:
                return
        if self.memory.u32(self.va(6155108)) != 1:
            raise OSError('临时倍率仅适用于当前普通单机模式')
        for address, original in (self.exp_site, self.EXP_ORIGINAL), (self.drop_entry, self.DROP_ORIGINAL):
            if not self.memory.read(address, len(original)) != original:
                continue
            raise OSError('倍率结算入口已被其他工具修改，请重启游戏后重连')
        self.page = self.memory.allocate(4096)
        self.data = self.page + 3840
        self.exp_trampoline, self.exp_retire = self.page + 3072, self.page + 3104
        self.drop_trampoline = self.page + 3328
        self.exp_patch = _relative(b'\xe8', self.exp_site, self.page)
        self.drop_patch = _relative(b'\xe9', self.drop_entry, self.page + 512)
        self.memory.write(self.data, struct.pack('<3IfI', self.hero, self.handler, 1, 1.0, 1) + b'\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00')
        self.memory.write(self.page + self.MARKER_OFFSET, struct.pack('<8s3I', self.MARKER_MAGIC, self.MARKER_VERSION, os.getpid(), self.memory.pid))
        self.memory.write(self.page, self._exp_code())
        self.memory.write(self.page + 512, self._drop_code())
        for trampoline, target in (self.exp_trampoline, self.va(self.EXP_TARGET)), (self.exp_retire, self.page):
            self.memory.write(trampoline, _relative(b'\xe8', trampoline, target) + _relative(b'\xe9', trampoline + 5, self.exp_site + 5))
        self.memory.write(self.drop_trampoline, self.DROP_ORIGINAL + _relative(b'\xe9', self.drop_trampoline + 5, self.drop_entry + 5))
        _check(k32.FlushInstructionCache(self.memory.handle, self.page, 4096), '刷新倍率代码失败')
        try:
            self.memory.patch_code(self.exp_site, self.EXP_ORIGINAL, self.exp_patch, self.exp_trampoline)
            self.installed_exp = True
            self.memory.patch_code(self.drop_entry, self.DROP_ORIGINAL, self.drop_patch, self.drop_trampoline)
            self.installed_drop = True
            return
        except Exception as install_error:
            self._remember_thread_cleanup_failure(install_error)
            try:
                self._uninstall(close_memory=False)
            except Exception as cleanup_error:
                raise OSError(f'安装倍率结算失败：{install_error}；恢复失败：{cleanup_error}') from install_error
            raise

    def set(self, kind, multiplier):
        if kind in ('exp', 'drop') and type(multiplier) is int:
            if 1 <= multiplier:
                if not multiplier <= (100 if kind == 'exp' else 10):
                    raise ValueError('倍率参数无效')
        self.install()
        if self.memory.u32(self.hero_slot) != self.hero or self.memory.u32(self.hero + 4) != self.handler or self.memory.u8(self.hero + 372) != 1:
            raise OSError('角色或 GM 状态已变化，请重新连接')
        address = self.data + (8 if kind == 'exp' else 12)
        value = struct.pack('<I' if kind == 'exp' else '<f', multiplier)
        self.memory.write(address, value)
        self.memory.write(self.data + 16, struct.pack('<I', 1))
        if self.memory.read(address, 4) != value:
            raise OSError('游戏未确认倍率值，请重新连接')
        state = self.snapshot(self.hero, self.handler)
        if not state['verified'] or not state['active'] or state[kind + '_multiplier'] != multiplier:
            raise OSError(state['warning'] or '倍率结算入口验证失败')
        return state

    def snapshot(self, hero, handler):
        state = default_rates()
        if not self._alive():
            return {**state, 'verified': False, 'warning': '游戏已退出，倍率状态未知'}
        if self._thread_cleanup_error is not None:
            return {**state, 'verified': False, 'warning': '游戏线程恢复未确认，请退出游戏后重启；倍率恢复状态已保留。'}
        if not self.installed:
            if self.memory.read(self.exp_site, 5) != self.EXP_ORIGINAL or self.memory.read(self.drop_entry, 5) != self.DROP_ORIGINAL:
                return {**state, 'verified': False, 'warning': '倍率入口仍有未确认或未恢复的补丁，当前倍率未知；请重新连接'}
            return state
        if self.memory.read(self.exp_site, 5) != self.exp_patch or self.memory.read(self.drop_entry, 5) != self.drop_patch:
            return {**state, 'verified': False, 'warning': '倍率结算入口已变化，请重启游戏后重连'}
        exp = self.memory.u32(self.data + 8)
        drop = struct.unpack('<f', self.memory.read(self.data + 12, 4))[0]
        if 1 <= exp <= 100:
            if drop not in range(1, 11):
                self.reset()
                return {**state, 'verified': False, 'warning': '倍率值异常，请重启游戏后重连'}
        authorized = self.memory.u32(self.data + 16) == 1
        active = authorized and self.memory.u32(self.va(6155108)) == 1 and (hero, handler) == (self.hero, self.handler) and self.memory.u32(self.hero_slot) == hero and self.memory.u32(hero + 4) == handler and self.memory.u8(hero + 372) == 1 and sum((bool(pointer) for pointer in struct.unpack('<16I', self.memory.read(self.va(6085088), 64)))) == 1
        if authorized and not active:
            self.reset()
        if active:
            return {**state, 'exp_multiplier': exp if active else 1, 'drop_multiplier': int(drop) if active else 1, 'active': active, 'warning': ''}
        return {'exp_multiplier': None, 'drop_multiplier': None, 'active': exp, 'warning': '临时倍率未作用于当前角色；开启 GM 后重新设置。'}

    def observations(self):
        if not self.installed:
            return {}
        hits, base, award, capped, drop_hits = struct.unpack('<5I', self.memory.read(self.data + 32, 20))
        drop_base, drop_scaled = struct.unpack('<2f', self.memory.read(self.data + 52, 8))
        all_drop_hits, last_drop_owner, all_drop_base = struct.unpack('<2If', self.memory.read(self.data + 64, 12))
        return {'exp_hits': hits, 'last_exp_base': base, 'last_exp_award': award, 'exp_capped': capped, 'drop_hits': drop_hits, 'last_drop_base': drop_base, 'last_drop_ratio': drop_scaled, 'all_drop_hits': all_drop_hits, 'last_drop_owner': last_drop_owner, 'all_drop_base': all_drop_base}

    def reset(self):
        if self.page:
            if self._alive():
                self._entry_state()
                self._reset_values()

    def _reset_values(self):
        self.memory.write(self.data + 16, struct.pack('<I', 0))
        self.memory.write(self.data + 8, struct.pack('<If', 1, 1.0))

    def _uninstall(self, close_memory):
        errors = []
        if self.page and self._alive():
            states = self._entry_state()
            for flag, value in states.items():
                setattr(self, flag, value)
            try:
                self._reset_values()
            except Exception as exc:
                errors.append(exc)
            for flag, address, patched, original, trampoline in ('installed_exp', self.exp_site, self.exp_patch, self.EXP_ORIGINAL, self.exp_retire), ('installed_drop', self.drop_entry, self.drop_patch, self.DROP_ORIGINAL, self.drop_trampoline):
                if getattr(self, flag):
                    try:
                        self.memory.patch_code(address, patched, original, trampoline)
                        setattr(self, flag, False)
                    except Exception as exc:
                        self._remember_thread_cleanup_failure(exc)
                        errors.append(exc)
                        continue
            if self._thread_cleanup_error is not None:
                errors.append(OSError('游戏线程恢复未确认，请退出游戏后重启；已保留倍率恢复状态'))
        if errors:
            raise OSError('恢复倍率结算失败：' + '; '.join((str(exc) for exc in errors))) from errors[0]
        if close_memory:
            self.memory.close()
            self.installed_exp = self.installed_drop = False

    def close(self):
        self._uninstall(close_memory=True)


# WARNING: Decompyle incomplete
