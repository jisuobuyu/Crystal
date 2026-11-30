'''Temporary native server extensions, executed by its normal request thread.

The handler only augments unused GM operations in the verified 3.11.01 binary.
It forwards every original operation through an unchanged prologue trampoline.
Retired executable pages remain allocated until process exit to protect callbacks
that could still be returning through them. No executable file is changed.
'''

from __future__ import annotations
import struct
import time
from win32_memory import (ProcessMemory, k32, _check)
from game_services import (emit_service_init, emit_repair, emit_open_store, emit_open_flex_store, emit_extend_flex_store, service_result)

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

    def mark(self, name):
        self.labels[name] = len(self.data)

    def branch(self, opcode, label):
        self.emit(opcode)
        self.fixups.append((len(self.data), label))
        self.u32(0)

    def call(self, address):
        self.emit(b'\xe8')
        self.emit(struct.pack('<i', address - (self.base + len(self.data) + 4)))

    def native(self, address):
        self.emit(b'\x8b\xce')
        self.call(address)

    def finish(self):
        for offset, label in self.fixups:
            struct.pack_into('<i', self.data, offset, self.labels[label] - offset - 4)
        return bytes(self.data)


class SummonLifecycleBusy(RuntimeError):
    '''A live native manager briefly owns the side-storage gate.'''

class ServerExtensions:
    ORIGINAL = bytes.fromhex('558bec83e4f0')
    SIGNATURE = bytes.fromhex('558bec5356578bf18b55088b42103df0000000')
    def __init__(self, pid, base):
        self.memory = ProcessMemory(pid, writable=True)
        self.base, self.page, self.installed = base, None, False
        self.entry = self.va(4828624)
        self.patched = None

    def va(self, preferred):
        return self.base + preferred - 4194304

    def _recover_own_hook(self, current):
        if len(current) != 6 or current[0] != 233 or current[5] != 144:
            return False
        target = self.entry + 5 + struct.unpack_from('<i', current, 1)[0] & 4294967295
        if 65536 <= target <= 2147418112:
            if target & 4095:
                return False
        try:
            head = self.memory.read(target, len(self.SIGNATURE))
            tramp = self.memory.read(target + 3328, 7)
        except OSError:
            return False
        if head != self.SIGNATURE or tramp != self.ORIGINAL + b'\xe9':
            return False
        self.memory.patch_code(self.entry, current, self.ORIGINAL)
        return self.memory.read(self.entry, 6) == self.ORIGINAL

    def install(self):
        if self.installed:
            return
        current = self.memory.read(self.entry, 6)
        if current != self.ORIGINAL and not self._recover_own_hook(current):
            raise OSError('服务端命令入口已被其他工具修改，请重启游戏后重连')
        self.page = self.memory.allocate(4096)
        trampoline = self.page + 3328
        result = self.page + 3840
        original = self.ORIGINAL + b'\xe9' + struct.pack('<i', self.entry + 6 - (trampoline + 11))
        self.memory.write(trampoline, original)
        c = _Code(self.page)
        c.emit(b'U\x8b\xecSVW\x8b\xf1\x8bU\x08\x8bB\x10')
        c.emit(b'=')
        c.u32(240)
        c.branch(b'\x0f\x82', 'original')
        c.emit(b'=')
        c.u32(254)
        c.branch(b'\x0f\x87', 'original')
        c.emit(b'\xa3')
        c.u32(result + 8)
        c.emit(b'\xc7\x05')
        c.u32(result + 4)
        c.u32(0)
        emit_service_init(c, result)
        c.emit(b'=')
        c.u32(252)
        c.branch(b'\x0f\x84', 'summon_cleanup')
        c.emit(b'=')
        c.u32(253)
        c.branch(b'\x0f\x84', 'summon_cleanup')
        c.emit(b'\x80\xbe')
        c.u32(372)
        c.emit(b'\x01')
        c.branch(b'\x0f\x85', 'complete')
        c.emit(b'\x8bz\x14')
        for op, label in ((240, 'exp'), (241, 'gold'), (242, 'heal'), (243, 'skill'), (244, 'subtract'), (245, 'bound'), (246, 'move_speed'), (247, 'repair_equipment'), (248, 'open_store'), (249, 'open_flex_store'), (250, 'extend_flex_store'), (251, 'native_move_speed'), (254, 'equipment_affixes')):
            c.emit(b'=')
            c.u32(op)
            c.branch(b'\x0f\x84', label)
        c.branch(b'\xe9', 'complete')
        c.mark('exp')
        c.emit(b'\x85\xff')
        c.branch(b'\x0f\x8e', 'complete')
        c.emit(b'W')
        c.native(self.va(4732688))
        c.branch(b'\xe9', 'success')
        for label, kind, function in (('gold', 4, 4729120), ('bound', 5, 4729120), ('subtract', 4, 4729632)):
            c.mark(label)
            c.push(kind)
            c.emit(b'W')
            c.native(self.va(function))
            c.emit(b'\x84\xc0')
            c.branch(b'\x0f\x84', 'complete')
            c.branch(b'\xe9', 'success')
        c.mark('heal')
        c.native(self.va(4793152))
        c.emit(b'P')
        c.native(self.va(5050272))
        c.native(self.va(4607808))
        c.emit(b'P')
        c.native(self.va(5050432))
        for getter, subtype in ((4490624, 1), (4607840, 2)):
            c.native(self.va(getter))
            c.push(0)
            c.emit(b'P')
            c.push(subtype)
            c.push(0)
            c.emit(b'\xffv\x04')
            c.push(1022)
            c.push(16)
            c.native(self.va(4556080))
        c.branch(b'\xe9', 'success')
        c.mark('skill')
        c.emit(b'\x0f\xb7\xdf\xc1\xef\x10')
        c.emit(b'\x83\xff\x01')
        c.branch(b'\x0f\x82', 'complete')
        c.emit(b'\x83\xff\x06')
        c.branch(b'\x0f\x87', 'complete')
        c.emit(b'S')
        c.native(self.va(4731440))
        c.emit(b'\x85\xc0')
        c.branch(b'\x0f\x84', 'complete')
        c.emit(b'\x80x\x04\x00')
        c.branch(b'\x0f\x85', 'skill_loop')
        c.emit(b'S')
        c.native(self.va(4731168))
        c.emit(b'\x84\xc0')
        c.branch(b'\x0f\x84', 'complete')
        c.mark('skill_loop')
        c.emit(b'S')
        c.native(self.va(4731440))
        c.emit(b'\x85\xc0')
        c.branch(b'\x0f\x84', 'complete')
        c.emit(b'\x0f\xb6@\x04;\xc7')
        c.branch(b'\x0f\x83', 'skill_notify')
        c.emit(b'S')
        c.native(self.va(4731584))
        c.emit(b'\x84\xc0')
        c.branch(b'\x0f\x84', 'complete')
        c.branch(b'\xe9', 'skill_loop')
        c.mark('skill_notify')
        c.native(self.va(4630784))
        c.emit(b'S')
        c.native(self.va(4731440))
        c.emit(b'\x0f\xb6@\x04')
        c.emit(b'PS')
        c.push(6)
        c.push(0)
        c.emit(b'\xffv\x04')
        c.push(1022)
        c.push(16)
        c.native(self.va(4556080))
        c.branch(b'\xe9', 'success')
        c.mark('move_speed')
        c.emit(b'\x83\xff\n')
        c.branch(b'\x0f\x87', 'complete')
        c.emit(b'W')
        c.native(self.va(4809376))
        c.native(self.va(4607488))
        c.push(0)
        c.emit(b'P')
        c.push(8)
        c.push(0)
        c.emit(b'\xffv\x04')
        c.push(1022)
        c.push(16)
        c.native(self.va(4556080))
        c.branch(b'\xe9', 'success')
        c.mark('native_move_speed')
        c.native(self.va(4630784))
        c.native(self.va(4607488))
        c.emit(b'\xa3')
        c.u32(result + 12)
        c.push(0)
        c.emit(b'P')
        c.push(8)
        c.push(0)
        c.emit(b'\xffv\x04')
        c.push(1022)
        c.push(16)
        c.native(self.va(4556080))
        c.branch(b'\xe9', 'success')
        emit_repair(c, self.va, result)
        emit_open_store(c, self.va)
        emit_open_flex_store(c, self.va)
        emit_extend_flex_store(c, self.va, result)
        c.mark('equipment_affixes')
        c.emit(b'\xa1')
        c.u32(self.page + 3972)
        c.emit(b'\x85\xc0')
        c.branch(b'\x0f\x84', 'complete')
        c.emit(b'W\x8b\xce\xff\xd0')
        c.emit(b'\x83\xf8\x01')
        c.branch(b'\x0f\x85', 'complete')
        c.branch(b'\xe9', 'success')
        c.mark('summon_cleanup')
        c.emit(b'\x8b=')
        c.u32(self.page + 3968)
        c.emit(b'\x85\xff')
        c.branch(b'\x0f\x84', 'complete')
        c.emit(b'\x81=')
        c.u32(self.va(6155108))
        c.u32(1)
        c.branch(b'\x0f\x85', 'complete')
        c.emit(b'97')
        c.branch(b'\x0f\x85', 'complete')
        c.emit(b'\x8bF\x04;G\x04')
        c.branch(b'\x0f\x85', 'complete')
        c.emit(b'\x83~\x0c\x01')
        c.branch(b'\x0f\x85', 'complete')
        for offset, value in ((8, 0), (100, 0)):
            c.emit(b'\x83\x7f' + bytes([offset, value]))
            c.branch(b'\x0f\x85', 'complete')
        c.emit(b'\x8bG\x10=')
        c.u32(self.va(6085088))
        c.branch(b'\x0f\x82', 'complete')
        c.emit(b'=')
        c.u32(self.va(6085088) + 64)
        c.branch(b'\x0f\x83', 'complete')
        c.emit(b'\xa9\x03\x00\x00\x00')
        c.branch(b'\x0f\x85', 'complete')
        c.emit(b'90')
        c.branch(b'\x0f\x85', 'complete')
        c.emit(b'\xbb\x01\x00\x00\x003\xc0\xf0\x0f\xb1_t')
        c.branch(b'\x0f\x85', 'summon_gate_busy')
        c.emit(b'd\xa1$\x00\x00\x00\x89Gx')
        c.emit(b'\x83\x7fp\x00')
        c.branch(b'\x0f\x85', 'summon_gate_release_busy')
        c.emit(b'\x81z\x10')
        c.u32(253)
        c.branch(b'\x0f\x84', 'summon_init')
        c.emit(b'\x83\x7f`\x01')
        c.branch(b'\x0f\x85', 'summon_gate_failed')
        c.emit(b'\xc7Gd\x01\x00\x00\x00')
        c.native(self.va(4736576))
        self.summon_cleanup_return = self.page + len(c.data)
        c.emit(b'\xc7Gd\x00\x00\x00\x00')
        c.emit(b'\x8d\x87')
        c.u32(268)
        c.emit(b'\xb9\x0c\x00\x00\x00')
        c.mark('summon_cleanup_check')
        c.emit(b'\x838\x00')
        c.branch(b'\x0f\x85', 'summon_gate_failed')
        c.emit(b'\x83\xc0\x04I')
        c.branch(b'\x0f\x85', 'summon_cleanup_check')
        c.emit(b'\x83\x7fp\x00')
        c.branch(b'\x0f\x85', 'summon_gate_failed')
        for index in range(3):
            c.emit(b'\x8b\x87')
            c.u32(256 + index * 4)
            c.emit(b';\x86')
            c.u32(17072 + index * 4)
            c.branch(b'\x0f\x85', 'summon_gate_failed')
        c.emit(b'\xc7G`\x00\x00\x00\x00')
        c.branch(b'\xe9', 'summon_gate_success')
        c.mark('summon_init')
        c.emit(b'\x83\x7f`\x00')
        c.branch(b'\x0f\x85', 'summon_gate_failed')
        c.emit(b'\x80\xbe')
        c.u32(372)
        c.emit(b'\x01')
        c.branch(b'\x0f\x85', 'summon_gate_failed')
        c.emit(b'\x80~\x10\x02')
        c.branch(b'\x0f\x85', 'summon_gate_failed')
        c.emit(b'\x8d\x87')
        c.u32(268)
        c.emit(b'\xb9\x0c\x00\x00\x00')
        c.mark('summon_init_existing')
        c.emit(b'\x838\x00')
        c.branch(b'\x0f\x85', 'summon_gate_failed')
        c.emit(b'\x83\xc0\x04I')
        c.branch(b'\x0f\x85', 'summon_init_existing')
        for index in range(3):
            c.emit(b'\x8b\x86')
            c.u32(17072 + index * 4)
            c.emit(b'\x85\xc0')
            c.branch(b'\x0f\x84', f'summon_init_store_{index}')
            c.emit(b'=')
            c.u32(65536)
            c.branch(b'\x0f\x82', 'summon_gate_failed')
            c.emit(b'=')
            c.u32(2147483648)
            c.branch(b'\x0f\x83', 'summon_gate_failed')
            c.emit(b'\xa9\x03\x00\x00\x00')
            c.branch(b'\x0f\x85', 'summon_gate_failed')
            c.emit(b'\x83x\x0c\x03')
            c.branch(b'\x0f\x85', 'summon_gate_failed')
            c.emit(b'9\xb0')
            c.u32(400)
            c.branch(b'\x0f\x85', 'summon_gate_failed')
            c.mark(f'summon_init_store_{index}')
            c.emit(b'\x89\x87')
            c.u32(256 + index * 4)
            continue
        c.emit(b'\x8d\x87')
        c.u32(268)
        c.emit(b'\xb9\x0c\x00\x00\x00')
        c.mark('summon_init_extras')
        c.emit(b'\xc7\x00\x00\x00\x00\x00\x83\xc0\x04I')
        c.branch(b'\x0f\x85', 'summon_init_extras')
        c.emit(b'\xc7G`\x01\x00\x00\x00')
        c.mark('summon_gate_success')
        c.emit(b'\xc7Gx\x00\x00\x00\x00\xc7Gt\x00\x00\x00\x00')
        c.branch(b'\xe9', 'success')
        c.mark('summon_gate_failed')
        c.emit(b'\xc7Gx\x00\x00\x00\x00\xc7Gt\x00\x00\x00\x00')
        c.branch(b'\xe9', 'complete')
        c.mark('summon_gate_release_busy')
        c.emit(b'\xc7Gx\x00\x00\x00\x00\xc7Gt\x00\x00\x00\x00')
        c.mark('summon_gate_busy')
        c.emit(b'\xc7\x05')
        c.u32(result + 4)
        c.u32(2)
        c.branch(b'\xe9', 'complete')
        c.mark('success')
        c.emit(b'\xc7\x05')
        c.u32(result + 4)
        c.u32(1)
        c.mark('complete')
        c.emit(b'\xff\x05')
        c.u32(result)
        c.emit(b'_^[\xc9\xc2\x04\x00')
        c.mark('original')
        c.emit(b'\x8b\xce_^[\xc9')
        c.emit(b'\xe9')
        c.emit(struct.pack('<i', trampoline - (c.base + len(c.data) + 4)))
        code = c.finish()
        if len(code) >= 3328:
            raise OSError('扩展代码大小异常')
        self.memory.write(self.page, code)
        self.memory.write(result, b'\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00')
        self.memory.write(self.page + 3968, b'\x00\x00\x00\x00\x00\x00\x00\x00')
        _check(k32.FlushInstructionCache(self.memory.handle, self.page, 4096), '刷新扩展指令失败')
        self.patched = b'\xe9' + struct.pack('<i', self.page - self.entry - 5) + b'\x90'
        self.memory.patch_code(self.entry, self.ORIGINAL, self.patched, trampoline)
        self.installed = True

    def counter(self):
        self.install()
        return self.memory.u32(self.page + 3840)

    def wait(self, previous, operation, timeout=3):
        until = time.monotonic() + timeout
        while time.monotonic() < until:
            count, status, op = struct.unpack('<3I', self.memory.read(self.page + 3840, 12))
            if count != previous and op == operation:
                if status != 1:
                    if status == 2 and operation in (252, 253):
                        raise SummonLifecycleBusy('召唤原生管理正在运行，请稍后重试')
                    if operation in (247, 250):
                        raise OSError(self.service_result()['warning'] or '游戏服务端拒绝了这项便捷服务请求')
                    if operation == 254:
                        raise OSError('装备或词缀在执行前发生变化，或未通过本版校验；请重新读取装备后再试')
                    raise OSError('游戏服务端拒绝了这项 GM 操作')
                return
            time.sleep(0.02)
        raise TimeoutError('服务端未确认扩展操作，请查看游戏结果后再决定是否重试')

    def service_result(self):
        if not self.installed:
            raise OSError('原生服务扩展尚未安装')
        return service_result(self.memory, self.page + 3840)

    def bind_summon_cleanup(self, header):
        '''Bind only a locally verified data header, never a packet address.'''

        self.install()
        if type(header) is int:
            if 65536 <= header < 2147418112:
                if header % 4:
                    raise ValueError('召唤清理数据页无效')
        self.memory.write(header + 108, struct.pack('<I', self.summon_cleanup_return))
        self.memory.write(self.page + 3968, struct.pack('<I', header))

    def unbind_summon_cleanup(self):
        if self.installed:
            self.memory.write(self.page + 3968, b'\x00\x00\x00\x00')

    def bind_affix_broker(self, entry):
        '''Bind a locally installed broker entry; requests never supply it.'''

        self.install()
        if type(entry) is int:
            if not 65536 <= entry < 2147418112:
                raise ValueError('装备词缀命令页无效')
        self.memory.write(self.page + 3972, struct.pack('<I', entry))

    def unbind_affix_broker(self):
        if self.installed:
            self.memory.write(self.page + 3972, b'\x00\x00\x00\x00')

    def close(self):
        try:
            if self.installed and self.memory.alive():
                self.memory.patch_code(self.entry, self.patched, self.ORIGINAL)
                self.installed = False
        finally:
            self.memory.close()


