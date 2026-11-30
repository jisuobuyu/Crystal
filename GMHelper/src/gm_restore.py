'''Verified restoration of existing on-disk backups while the game is closed.'''

from __future__ import annotations
import hashlib
import json
import os
from pathlib import Path, PureWindowsPath
import re
import shutil
import uuid

class BackupManager:
    def __init__(self, root, game_running, backup_factory=None):
        self.root = Path(root).resolve()
        self.folder = self.root / 'assist' / 'backups'
        self.game_running = game_running
        self.backup_factory = backup_factory

    def _relative(self, value):
        if not isinstance(value, str):
            raise ValueError('备份文件路径无效')
        path = PureWindowsPath(value)
        if not path.drive and not path.root:
            if path.parts:
                if any((part in ('.', '..') for part in path.parts)):
                    raise ValueError('备份包含绝对路径或目录穿越')
        parts = path.parts
        if not (len(parts) == 2 and parts[0].casefold() in ('save', 'conf')):
            if tuple((part.casefold() for part in parts)) != ('help', 'legend.bm'):
                raise ValueError('备份包含恢复范围以外的文件')
        relative = Path(*parts)
        target = (self.root / relative).resolve()
        if not target.is_relative_to(self.root):
            raise ValueError('恢复路径离开游戏目录')
        return relative

    def verify(self, name):
        if not (isinstance(name, str) and re.fullmatch('[A-Za-z0-9_-]{1,100}', name)):
            raise ValueError('备份编号无效')
        folder = (self.folder / name).resolve()
        if not folder.is_relative_to(self.folder.resolve()) or folder == self.folder.resolve():
            raise ValueError('备份路径无效')
        manifest_path = folder / '备份说明.json'
        if manifest_path.stat().st_size > 2097152:
            raise ValueError('备份清单过大')
        manifest = json.loads(manifest_path.read_text(encoding='utf-8-sig'))
        rows = manifest.get('files')
        if not isinstance(rows, list) or not rows or len(rows) > 2000:
            raise ValueError('备份没有可恢复的文件或数量异常')
        known = set()
        files = []
        for row in rows:
            if isinstance(row, dict):
                if not {'path', 'size', 'sha256'} <= set(row):
                    raise ValueError('备份文件条目无效')
            relative = self._relative(row['path'])
            key = str(relative).casefold()
            if key in known:
                raise ValueError('备份包含重复目标路径')
            known.add(key)
            source = (folder / relative).resolve()
            if not source.is_relative_to(folder):
                raise ValueError('备份源路径离开备份目录')
            if type(row['size']) is int:
                if 0 <= row['size'] <= 1073741824:
                    if not (isinstance(row['sha256'], str) and re.fullmatch('[a-f0-9]{64}', row['sha256'])):
                        raise ValueError('备份大小或校验值无效')
            with source.open('rb') as stream:
                digest = hashlib.file_digest(stream, 'sha256').hexdigest()
            if source.stat().st_size != row['size'] or digest != row['sha256']:
                raise ValueError(f'备份校验失败：{relative}')
            files.append({'relative': relative, 'source': source, 'size': row['size'], 'sha256': digest})
            continue
        for name_exe in ('BackMir.exe', 'GameSvr.exe'):
            expected = manifest.get(name_exe + '_sha256')
            if not isinstance(expected, str):
                raise ValueError('备份缺少游戏版本指纹')
            with (self.root / 'Bin' / name_exe).open('rb') as stream:
                actual = hashlib.file_digest(stream, 'sha256').hexdigest()
            if not actual != expected:
                continue
            raise ValueError('备份所属游戏程序版本与当前目录不同')
        return {'name': folder.name, 'folder': folder, 'created_at': manifest.get('created_at', ''), 'files': files, 'scope': manifest.get('scope', '已落盘文件')}

    def list(self):
        if not self.folder.exists():
            return []
        result = []
        for folder in sorted(self.folder.iterdir(), reverse=True):
            if folder.is_dir():
                try:
                    backup = self.verify(folder.name)
                    result.append({'name': backup['name'], 'created_at': backup['created_at'], 'files': len(backup['files']), 'verified': True, 'scope': backup['scope']})
                except (OSError, ValueError, KeyError, TypeError) as exc:
                    result.append({'name': folder.name, 'verified': False, 'warning': str(exc)})
                    continue
        return result

    def restore(self, name):
        if self.game_running():
            raise ValueError('请退出游戏后恢复存档，运行中的游戏可能重新覆盖恢复结果')
        backup = self.verify(name)
        if self.backup_factory is None:
            from gm_backup import create_backup
            preserved = create_backup(self.root)
        else:
            preserved = self.backup_factory(self.root)
        if self.game_running():
            raise ValueError('游戏在恢复前重新启动，已停止恢复；当前文件已留备份')
        old = []
        staged = []
        try:
            for row in backup['files']:
                relative = self._relative(str(row['relative']))
                target = (self.root / relative).resolve()
                source = row['source']
                target.parent.mkdir(parents=True, exist_ok=True)
                previous = None
                if target.exists():
                    previous = target.with_name(target.name + '.' + uuid.uuid4().hex + '.rollback.tmp')
                    old.append((target, previous))
                    shutil.copyfile(target, previous)
                else:
                    old.append((target, None))
                temporary = target.with_name(target.name + '.' + uuid.uuid4().hex + '.restore.tmp')
                staged.append((temporary, target))
                shutil.copyfile(source, temporary)
                with temporary.open('rb') as stream:
                    digest = hashlib.file_digest(stream, 'sha256').hexdigest()
                if temporary.stat().st_size == row['size'] and digest == row['sha256']:
                    continue
                raise ValueError('备份在恢复准备期间发生变化，已停止')
            if self.game_running():
                raise ValueError('游戏重新启动，已停止恢复')
            committed = []
        finally:
            try:
                for temporary, target in staged:
                    if self.game_running():
                        raise ValueError('游戏在恢复时启动，已回退本次恢复')
                    os.replace(temporary, target)
                    committed.append(target)
            except Exception:
                for target, previous in reversed(old):
                    if target not in committed:
                        continue
                    if previous is None:
                        target.unlink(missing_ok=True)
                    else:
                        os.replace(previous, target)
                raise
        for row in backup['files']:
            target = (self.root / row['relative']).resolve()
            with target.open('rb') as stream:
                if hashlib.file_digest(stream, 'sha256').hexdigest() != row['sha256']:
                    raise ValueError('恢复后文件校验失败')
        for temporary, _ in staged:
            temporary.unlink(missing_ok=True)
        for _, previous in old:
            if previous is not None:
                previous.unlink(missing_ok=True)
        return {'restored': len(backup['files']), 'backup': str(preserved), 'message': f'已恢复并校验{len(backup['files'])}个已落盘文件；恢复前文件另留备份。'}


# WARNING: Decompyle incomplete
