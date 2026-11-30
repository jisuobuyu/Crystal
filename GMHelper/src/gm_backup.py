from __future__ import annotations
from datetime import datetime
from pathlib import Path
import hashlib
import json
import uuid
from win32_memory import read_shared_file

def create_backup(root: Path, snapshot: dict | None=None) -> Path:
    '''Copy already-saved game files; never force a save or stop the game.'''

    root = root.resolve()
    stamp = datetime.now().strftime('%Y%m%d-%H%M%S')
    target = root / 'assist' / 'backups' / (stamp + '-' + uuid.uuid4().hex[:6])
    target.mkdir(parents=True, exist_ok=False)
    paths = [*sorted((root / 'Save').glob('*')), *sorted((root / 'conf').glob('*.ini')), root / 'Help' / 'legend.bm']
    manifest = {'created_at': datetime.now().isoformat(timespec='seconds'), 'game_root': str(root), 'scope': '已落盘存档和配置；运行中的未保存进度另记状态快照', 'files': []}
    for source in paths:
        if source.is_file():
            relative = source.relative_to(root)
            data = read_shared_file(source)
            dest = target / relative
            dest.parent.mkdir(parents=True, exist_ok=True)
            dest.write_bytes(data)
            manifest['files'].append({'path': str(relative), 'size': len(data), 'sha256': hashlib.sha256(data).hexdigest()})
    if snapshot:
        (target / '角色状态.json').write_text(json.dumps(snapshot, ensure_ascii=False, indent=2), encoding='utf-8')
    for name in ('BackMir.exe', 'GameSvr.exe'):
        file = root / 'Bin' / name
        manifest[name + '_sha256'] = hashlib.sha256(file.read_bytes()).hexdigest()
    (target / '备份说明.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding='utf-8')
    return target

