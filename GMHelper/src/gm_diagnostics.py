'''Read-only environment diagnostics with a deliberately narrow feedback bundle.'''

from __future__ import annotations
from datetime import datetime
import hashlib
import json
import os
from pathlib import Path
import platform
import re
import struct
import sys
import zipfile
EXPECTED = {'Bin/BackMir.exe': '296ffd484090bf8b1f5b09a65f9bba82ca071e4e6fb39c4783572c3d718c6967', 'Bin/GameSvr.exe': '53dd301ebe8c9cc763f1d649231f46ecf4b9a714b318d907e18fa211854c4e69', 'Script/dog.idx': 'e7228ada3174ea2eca3856ca4cc37cc0552834a38016120756ec1807bf192184'}

def inspect_pe(path):
    with Path(path).open('rb') as stream:
        header = stream.read(64)
        if len(header) < 64 or header[:2] != b'MZ':
            raise ValueError('不是有效Windows程序')
        offset = struct.unpack_from('<I', header, 60)[0]
        if not 64 <= offset <= 16777216:
            raise ValueError('PE头位置无效')
        stream.seek(offset)
        pe = stream.read(6)
        if len(pe) != 6 or pe[:4] != b'PE\x00\x00':
            raise ValueError('PE签名无效')
        machine = struct.unpack_from('<H', pe, 4)[0]
        return {332: 'x86', 34404: 'x64'}.get(machine, f'未知架构{machine:#x}')

def diagnose(root, process_reader=None):
    root = Path(root).resolve()
    checks = []
    for relative, expected in EXPECTED.items():
        path = root / relative
        row = {'file': relative, 'exists': path.is_file(), 'matches': False}
        try:
            if path.is_file():
                with path.open('rb') as stream:
                    row['sha256'] = hashlib.file_digest(stream, 'sha256').hexdigest()
                row['matches'] = row['sha256'] == expected
                if relative.endswith('.exe'):
                    row['architecture'] = inspect_pe(path)
        except (OSError, ValueError) as exc:
            row['error'] = type(exc).__name__
        checks.append(row)
    report = {'created_at': datetime.now().isoformat(timespec='seconds'), 'report_version': 1, 'system': {'name': platform.system(), 'release': platform.release(), 'machine': platform.machine(), 'helper_bits': struct.calcsize('P') * 8}, 'files': checks, 'supported_game': all((row['matches'] for row in checks)), 'permissions': {'game_directory_readable': os.access(root, os.R_OK), 'helper_settings_writable': os.access(root / 'assist', os.W_OK)}, 'notes': ['核对本地3.11.01程序与脚本；系统位数与游戏版本适配分别判断。', '没有读取存档、配置内容、角色名称、环境变量或授权码。']}
    if process_reader is not None:
        try:
            pass
        except OSError:
            report['game_processes'] = {'error': '无法枚举进程'}
        try:
            names = [str(name).casefold() for _, name in process_reader()]
        except OSError:
            report['game_processes'] = {'error': '无法枚举进程'}
        try:
            report['game_processes'] = {name: names.count(name) for name in ('backmir.exe', 'gamesvr.exe')}
        except OSError:
            report['game_processes'] = {'error': '无法枚举进程'}
    if not report['supported_game']:
        report['conclusion'] = '游戏程序或脚本缺失/不匹配，查看具体文件结果。'
        return report
    if any((report.get('game_processes', {}).get(name, 1) != 1 for name in ('backmir.exe', 'gamesvr.exe'))):
        report['conclusion'] = '游戏版本匹配；请启动这份游戏并进入一个单机角色。'
        return report
    report['conclusion'] = '游戏文件匹配。连接失败时核对是否已进入角色及两程序权限是否一致。'
    return report

def feedback_bundle(root, destination, report=None):
    '''Export only sanitized diagnostics; raw logs/saves/settings are never included.'''

    root, destination = Path(root).resolve(), Path(destination).resolve()
    if destination.suffix.casefold() != '.zip' or destination.exists():
        raise ValueError('请选择尚不存在的ZIP反馈包文件')
    if destination.is_relative_to(root / 'Save') or destination.is_relative_to(root / 'Bin'):
        raise ValueError('反馈包不能覆盖存档或游戏程序目录')
    report = report or diagnose(root)
    with zipfile.ZipFile(destination, 'w', compression=zipfile.ZIP_DEFLATED) as package:
        package.writestr('环境诊断.json', json.dumps(report, ensure_ascii=False, indent=2))
        package.writestr('反馈说明.txt', '请说明失败发生在哪一步、看到的错误文字。\n此包不含存档、角色、备份、个人配置或原始日志。\n')
    return destination

