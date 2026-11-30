'''Monster waves, native trial room and readback-based GM actions.'''

from __future__ import annotations
import copy
import tkinter as tk
from tkinter import ttk
from automation_gui import CatalogChoice
from monster_waves import validate_wave_config

class MonsterToolsWindow(tk.Toplevel):
    def __init__(self, app):
        super().__init__(app)
        self.app = app
        self.title('怪物波次与挑战房')
        self.geometry('1040x820')
        self.minsize(940, 700)
        self.rows, self.state = [], {}
        self.items, self.monsters = {}, {}
        self.gated = {}
        self.status = tk.StringVar(self, '先读取当前地图，所有生成与拾取按真实对象读回确认。')
        self.summary = tk.StringVar(self, '尚未开始波次。')
        ttk.Label(self, textvariable=self.summary, wraplength=1000).pack(fill='x', padx=12, pady=8)
        self.notebook, tabs = tabs, ttk.Notebook(self)
        tabs.pack(fill='both', expand=True, padx=12)
        waves = ttk.Frame(tabs, padding=12)
        tools = ttk.Frame(tabs, padding=12)
        tabs.add(waves, text='刷怪波次')
        tabs.add(tools, text='试炼房 / 清怪 / 远程拾取')
        self._build_waves(waves)
        self._build_tools(tools)
        ttk.Label(self, textvariable=self.status, wraplength=1000).pack(fill='x', padx=12, pady=8)
        self.sync(getattr(app, 'snapshot', {}))

    def _button(self, parent, text, action, label, command=None, **params):
        button = ttk.Button(parent, text=text, command=command or (lambda: self._run(action, label, **params)))
        button.pack(side='left', padx=4)
        self.gated.setdefault(action, []).append(button)
        return button

    def _run(self, action, label, **params):
        self.app._execute(action, label, **params)

    def _catalog(self, kind):
        return next((picker.entries for name, picker in getattr(self.app, 'catalog_pickers', []) if name == kind), [])

    def _tree(self, parent, columns, headings, height):
        frame = ttk.Frame(parent)
        frame.pack(fill='both', expand=True, pady=8)
        tree = ttk.Treeview(frame, columns=columns, show='headings', selectmode='extended', height=height)
        for column, title in zip(columns, headings):
            tree.heading(column, text=title)
            tree.column(column, width=120, stretch=True)
        scroll = ttk.Scrollbar(frame, orient='vertical', command=tree.yview)
        tree.configure(yscrollcommand=scroll.set)
        scroll.pack(side='right', fill='y')
        tree.pack(fill='both', expand=True)
        return tree

    def _build_waves(self, parent):
        ttk.Label(parent, text='清完本组已确认生成的怪物后，才按等待秒数开始下一组；原图自然刷出的怪物不阻止波次。', wraplength=960).pack(anchor='w')
        bar = ttk.Frame(parent)
        bar.pack(fill='x', pady=8)
        self.quantity = tk.StringVar(self, '5')
        self.kind = tk.StringVar(self, '精英')
        self.delay = tk.StringVar(self, '5')
        self.affixes_only = tk.BooleanVar(self, True)
        self.repetitions = tk.StringVar(self, '1')
        for label, var in ('每组数量', self.quantity), ('本组结束后等秒', self.delay), ('计划循环次数', self.repetitions):
            ttk.Label(bar, text=label).pack(side='left')
            ttk.Entry(bar, textvariable=var, width=7).pack(side='left', padx=5)
        ttk.Combobox(bar, textvariable=self.kind, values=('普通', '精英', '首领'), state='readonly', width=8).pack(side='left', padx=5)
        selection = ttk.Frame(parent)
        selection.pack(fill='x', pady=(0, 4))
        ttk.Checkbutton(selection, text='只生成词条怪', variable=self.affixes_only).pack(side='left')
        self._button(selection, '搜索怪物并加入一组', 'start_monster_waves', '加入波次', command=self._choose_monsters)
        self.wave_table = self._tree(parent, ('name', 'quantity', 'kind', 'affix', 'delay'), ('怪物', '数量', '级别', '仅词条怪', '结束后等待秒'), 10)
        controls = ttk.Frame(parent)
        controls.pack(fill='x')
        ttk.Button(controls, text='删除所选组', command=self._delete_waves).pack(side='left')
        ttk.Button(controls, text='上移所选组', command=(lambda: self._move(-1))).pack(side='left', padx=6)
        ttk.Button(controls, text='下移所选组', command=(lambda: self._move(1))).pack(side='left')
        self._button(controls, '开始波次', 'start_monster_waves', '开始波次', command=self._start)
        self._button(controls, '暂停', 'pause_monster_waves', '暂停波次')
        self._button(controls, '继续', 'resume_monster_waves', '继续波次')
        self._button(controls, '停止', 'stop_monster_waves', '停止波次')
        ttk.Label(parent, text='每组最多30只、最多100组、循环最多100次。地图切换、角色变化或死亡会停止；未完整确认生成时不自动补刷。停止保留已经生成的怪物。', wraplength=960).pack(anchor='w', pady=12)

    def _choose_monsters(self):
        try:
            quantity = int(self.quantity.get())
            delay = int(self.delay.get())
            kind = ('普通', '精英', '首领').index(self.kind.get())
            template = {'monster_id': 1, 'quantity': quantity, 'kind': kind, 'affixes_only': self.affixes_only.get(), 'delay_seconds': delay}
            validate_wave_config({'waves': [template], 'repetitions': int(self.repetitions.get())})
        except (ValueError, TypeError) as exc:
            self.status.set(str(exc))
        entries = self._catalog('monsters')
        if not entries:
            self.status.set('当前版本怪物目录尚未读取。')
            return
        def selected(rows):
            if len(self.rows) + len(rows) > 100:
                self.status.set('最多安排100组波次。')
                return
            self.rows.extend(({**template, 'monster_id': row['id'], 'name': row['name']} for row in rows))
            self._render_waves()

        CatalogChoice(self, entries, selected, '搜索并选择波次怪物')

    def _render_waves(self):
        self.wave_table.delete(*self.wave_table.get_children())
        for index, row in enumerate(self.rows):
            self.wave_table.insert('', 'end', iid=str(index), values=(row['name'], row['quantity'], ('普通', '精英', '首领')[row['kind']], '是' if row['affixes_only'] else '否', row['delay_seconds']))

    def _delete_waves(self):
        selected = {int(value) for value in self.wave_table.selection()}
        self.rows = [row for index, row in enumerate(self.rows) if index not in selected]
        self._render_waves()

    def _move(self, direction):
        selected = self.wave_table.selection()
        if len(selected) != 1:
            self.status.set('请先选择一组波次。')
            return
        index = int(selected[0])
        other = index + direction
        if not 0 <= other < len(self.rows):
            return
        self.rows[index] = self.rows[other]
        self.rows[other] = self.rows[index]
        self._render_waves()
        self.wave_table.selection_set(str(other))

    def _start(self):
        try:
            pass
        except (ValueError, TypeError) as exc:
            self.status.set(str(exc))
        try:
            config = validate_wave_config({'waves': [{key: value for key, value in row.items() if key != 'name'} for row in self.rows], 'repetitions': int(self.repetitions.get())})
        except (ValueError, TypeError) as exc:
            self.status.set(str(exc))
        self._run('start_monster_waves', '开始怪物波次', config=config)

    def _build_tools(self, parent):
        bar = ttk.Frame(parent)
        bar.pack(fill='x')
        self._button(bar, '读取当前地图', 'read_monster_tools', '读取当前怪物与地面物品')
        self.attack_multiplier = tk.StringVar(self, '1')
        self.defence_multiplier = tk.StringVar(self, '1')
        for label, var in ('后续野怪攻击倍数', self.attack_multiplier), ('防御倍数', self.defence_multiplier):
            ttk.Label(bar, text=label).pack(side='left')
            ttk.Entry(bar, textvariable=var, width=6).pack(side='left', padx=4)
        self._button(bar, '新建并进入原版试炼房', 'create_challenge_room', '创建并进入原版试炼房', command=self._trial)
        ttk.Label(parent, text='试炼房沿用原脚本模板和挑战初始化；不会重置仍有角色的实例。攻击/防御倍率0.1–100倍，仅作用随后新生成的野怪，宠物与初始化已有怪不变。确认进入后再开始自选波次。', wraplength=960).pack(anchor='w', pady=5)
        clear = ttk.Frame(parent)
        clear.pack(fill='x', pady=3)
        self.radius = tk.StringVar(self, '8')
        ttk.Label(clear, text='范围（格）').pack(side='left')
        ttk.Entry(clear, textvariable=self.radius, width=7).pack(side='left', padx=5)
        self._button(clear, '秒杀所选怪物', 'clear_monsters', '原版结算秒杀所选怪物', command=(lambda: self._clear(True)))
        self._button(clear, '秒杀范围内怪物', 'clear_monsters', '原版结算范围秒杀', command=(lambda: self._clear(False)))
        self._button(clear, '当前全图清怪', 'clear_monsters', '原版结算当前全图清怪', command=(lambda: self._clear(False, all_map=True)))
        self.monster_table = self._tree(parent, ('name', 'hp', 'position', 'type'), ('当前怪物', '生命 / 上限', '坐标', '目标状态'), 7)
        ttk.Label(parent, text='保护NPC和宠物；按原版伤害、死亡、经验和掉落链结算。一次最多128只，复活/独立结算机制或超高血量会如实报告未完成。', wraplength=960).pack(anchor='w')
        self.item_table = self._tree(parent, ('name', 'position', 'quality'), ('当前地面物品', '坐标', '星数 / 品质'), 5)
        pickup = ttk.Frame(parent)
        pickup.pack(fill='x')
        self._button(pickup, '远程拾取所选物品（一次1件）', 'remote_pickup', '原版远程拾取', command=self._pickup)
        ttk.Label(parent, text='省去同格移动；仍遵守物品归属、保护期、容量和原版拾取资格。读回物品删除和实际库存/金币后才确认。', wraplength=960).pack(anchor='w', pady=5)

    def _trial(self):
        try:
            from native_monster_features import _multiplier
            attack, _ = _multiplier(float(self.attack_multiplier.get()), '后续野怪攻击倍率')
            defence, _ = _multiplier(float(self.defence_multiplier.get()), '后续野怪防御倍率')
        except (ValueError, TypeError) as exc:
            self.status.set(str(exc))
        self._run('create_challenge_room', '创建并进入原版试炼房', base_map=64, challenge_id=11, x=100, y=100, attack_multiplier=attack, defence_multiplier=defence)

    def _clear(self, selected, all_map=False):
        try:
            radius = 0 if all_map else int(self.radius.get())
        except ValueError:
            self.status.set('范围须为整数。')
        if not 0 <= radius <= 128:
            self.status.set('范围须为0–128格；0为当前全图。')
            return
        if not self.state.get('verified'):
            self.status.set('请先读取当前地图。')
            return
        params = {'radius': radius, 'expected_map_id': self.state['map_id']}
        if selected:
            ids = [int(value) for value in self.monster_table.selection()]
            if not ids:
                self.status.set('请在当前怪物列表选择目标。')
                return
            if any((not self.monsters.get(value, {}).get('hostile') for value in ids)):
                self.status.set('只能选择本次已确认的活跃非宠怪物。')
                return
            params['monster_ids'] = ids
            params['expected_monsters'] = [{key: self.monsters[value][key] for key in ('id', 'ptr', 'template_id')} for value in ids]
        self._run('clear_monsters', '原版结算秒杀怪物', **params)

    def _pickup(self):
        selected = self.item_table.selection()
        if len(selected) != 1:
            self.status.set('每次选择1件地面物品，再读回结果。')
            return
        row = self.items.get(int(selected[0]))
        if not row:
            self.status.set('物品已经变化，请重新读取。')
            return
        self._run('remote_pickup', '原版远程拾取物品', tag=row['tag'], item_id=row.get('id'), expected_map_id=self.state['map_id'])

    @staticmethod
    def _identity(value):
        if isinstance(value, (tuple, list)) and len(value) == 3:
            if all((type(part) is int and part > 0 for part in value)):
                return tuple(value)

    def sync(self, snapshot):
        if not isinstance(snapshot, dict):
            return
        capabilities = set(snapshot.get('capabilities', []))
        connected = snapshot.get('connected') is True
        for action, buttons in self.gated.items():
            available = connected and action in capabilities and (action == 'read_monster_tools' or snapshot.get('gm_enabled') is True)
            for button in buttons:
                button.configure(state='normal' if available else 'disabled')
        wave = snapshot.get('monster_waves') or {}
        self.summary.set(wave.get('status', '尚未开始波次。') + f' 已生成 {wave.get('spawned', 0)}；完成 {wave.get('completed_groups', 0)} 组；本波剩余 {wave.get('remaining', 0)}。')
        tools = snapshot.get('monster_tools')
        if connected and self._identity(snapshot.get('actor_identity')) is not None and isinstance(tools, dict) and tools.get('verified') is True and self._identity(tools.get('actor_identity')) == self._identity(snapshot.get('actor_identity')):
            self._apply_tools(tools)
            return
        if self.state:
            if not connected or self._identity(self.state.get('actor_identity')) != self._identity(snapshot.get('actor_identity')):
                self.monsters, self.state = {}, {}
                self.items = {}
                self.monster_table.delete(*self.monster_table.get_children())
                self.item_table.delete(*self.item_table.get_children())

    def _apply_tools(self, state):
        self.state = copy.deepcopy(state)
        names = {row['id']: row.get('name', '') for row in self._catalog('monsters')}
        self.monsters = {row['id']: row for row in state.get('monsters', []) if row.get('binding_verified') is True}
        self.items = {row['tag']: row for row in state.get('items', []) if type(row.get('tag')) is int}
        self.monster_table.delete(*self.monster_table.get_children())
        self.item_table.delete(*self.item_table.get_children())
        for row in self.monsters.values():
            self.monster_table.insert('', 'end', iid=str(row['id']), values=(names.get(row['template_id'], '已确认模板怪物'), f'{row['hp']}/{row.get('max_hp', '—')}', f'{row['x']},{row['y']}', '宠物（保护）' if row.get('owned_pet') else '可选目标' if row.get('hostile') else '已死亡'))
        for row in self.items.values():
            self.item_table.insert('', 'end', iid=str(row['tag']), values=(row.get('name', '地面物品'), f'{row['x']},{row['y']}', row.get('quality', '—')))

    def accept_result(self, action, result):
        if not isinstance(result, dict):
            return
        if action not in self.gated:
            return
        if '_ui_error' in result:
            if action in self.gated:
                self.status.set(result.get('message') or result['_ui_error'] or '怪物操作失败，请重新读取当前地图。')
            return
        if result.get('confirmed') is False:
            if action in self.gated:
                self.status.set(result.get('message') or result.get('warning') or '怪物操作未确认，请重新读取当前地图。')
            return
        snapshot = result.get('snapshot') or getattr(self.app, 'snapshot', {})
        self.sync(snapshot)
        tools = result.get('monster_tools')
        if snapshot.get('connected') is True and self._identity(snapshot.get('actor_identity')) is not None and isinstance(tools, dict) and tools.get('verified') is True and self._identity(tools.get('actor_identity')) == self._identity(snapshot.get('actor_identity')):
            self._apply_tools(tools)
        if result.get('message') or result.get('warning'):
            self.status.set(result.get('message', '') + result.get('warning', ''))


