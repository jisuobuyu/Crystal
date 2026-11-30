'''Editable automation policies using worker snapshots, never game memory.'''

from __future__ import annotations
from copy import deepcopy
import tkinter as tk
from tkinter import ttk
from automation_features import FEATURE_DEFAULTS
from loot_rules import validate_config
from game_world import TYPE_NAMES

class CatalogChoice(tk.Toplevel):
    '''Search and category selection preserve distinct item IDs.'''

    def __init__(self, parent, entries, callback, title='选择物品'):
        super().__init__(parent)
        self.title(title)
        self.geometry('750x510')
        self.minsize(600, 400)
        self.transient(parent)
        self.callback = callback
        self.entries = [dict(r) for r in entries if isinstance(r, dict) if type(r.get('id')) is int if r.get('name')]
        self.by_key = {}
        self.query = tk.StringVar(self)
        self.category = tk.StringVar(self, '全部')
        bar = ttk.Frame(self, padding=12)
        bar.pack(fill='x')
        ttk.Label(bar, text='搜索名称').pack(side='left')
        ttk.Entry(bar, textvariable=self.query).pack(side='left', fill='x', expand=True, padx=8)
        types = sorted({r.get('type') for r in self.entries if type(r.get('type')) is int})
        self.categories = {'全部': None, **{TYPE_NAMES.get(k, f'类别 {k}'): k for k in types}}
        ttk.Combobox(bar, textvariable=self.category, values=list(self.categories), state='readonly', width=15).pack(side='left')
        body = ttk.Frame(self, padding=(12, 0))
        body.pack(fill='both', expand=True)
        self.tree = ttk.Treeview(body, columns=('name', 'type'), show='headings', selectmode='extended')
        self.tree.heading('name', text='名称')
        self.tree.heading('type', text='类别')
        self.tree.column('name', width=400)
        self.tree.column('type', width=160)
        scroll = ttk.Scrollbar(body, command=self.tree.yview)
        self.tree.configure(yscrollcommand=scroll.set)
        self.tree.pack(side='left', fill='both', expand=True)
        scroll.pack(side='right', fill='y')
        footer = ttk.Frame(self, padding=12)
        footer.pack(fill='x')
        self.hint = ttk.Label(footer)
        self.hint.pack(side='left')
        ttk.Button(footer, text='加入所选物品', command=self.confirm).pack(side='right')
        self.query.trace_add('write', (lambda *_: self.render()))
        self.category.trace_add('write', (lambda *_: self.render()))
        self.tree.bind('<Double-1>', (lambda _: self.confirm()))
        self.bind('<Escape>', (lambda _: self.destroy()))
        self.render()

    def render(self):
        self.tree.delete(*self.tree.get_children())
        self.by_key.clear()
        query = self.query.get().strip().casefold()
        category = self.categories.get(self.category.get())
        matches = [r for r in self.entries if category is not None if r.get('type') == category if not query if query in str(r['name']).casefold() if query == str(r['id'])]
        for index, row in enumerate(matches[:2000]):
            key = f'r{index}'
            self.by_key[key] = row
            self.tree.insert('', 'end', iid=key, values=(row['name'], row.get('typeName') or TYPE_NAMES.get(row.get('type'), '')))
        self.hint.configure(text=f'找到 {len(matches):,} 项；可按 Ctrl 多选。' + ('请缩小搜索范围。' if len(matches) > 2000 else ''))

    def confirm(self):
        selected = [self.by_key[k] for k in self.tree.selection() if k in self.by_key]
        if selected:
            self.callback(deepcopy(selected))
            self.destroy()


class AutomationOptionsWindow(tk.Toplevel):
    """Hot policy editor; applying is a single serialized worker operation.

    Native-dependent controls use snapshot.automation.feature_support booleans.
    Optional support rows come from automation.combat_state.skills or the main
    app's combat_skill_rows. Missing evidence keeps those controls disabled.
    """

    def __init__(self, app):
        super().__init__(app)
        self.app = app
        self.title('挂机规则、补给与收益')
        self.geometry('1000x770')
        self.minsize(850, 620)
        self.transient(app)
        self.tables, self.variables = {}, {}
        self.gated, self.lists = {}, {}
        self.support_skills, self.skills = {}, {}
        self.rank_variables = {}
        self.support_widgets, self.skill_widgets = {}, {}
        self.scroll_pages = {}
        self.status = tk.StringVar(self, '规则编辑后点击应用；运行中的挂机会保留位置与统计。')
        self.run_status = tk.StringVar(self)
        self.earnings_text = tk.StringVar(self)
        self.config = validate_config((getattr(app, 'snapshot', {}).get('automation') or {}).get('config') or {})
        self.notebook = ttk.Notebook(self)
        self.notebook.pack(fill='both', expand=True, padx=12, pady=(12, 4))
        loot = self._page('拾取与数量')
        combat = self._page('战斗与技能')
        maintenance = self._page('入仓、补给与路线')
        goals = self._page('停止目标与收益')
        self._build_loot(loot)
        self._build_combat(combat)
        self._build_maintenance(maintenance)
        self._build_goals(goals)
        footer = ttk.Frame(self, padding=12)
        footer.pack(fill='x')
        ttk.Label(footer, textvariable=self.status, wraplength=640).pack(side='left', fill='x', expand=True)
        ttk.Button(footer, text='应用当前规则', command=self.apply).pack(side='right')
        ttk.Button(footer, text='重读已保存规则', command=self.reload).pack(side='right', padx=8)
        self._load()
        self.sync(getattr(app, 'snapshot', {}))
        self.bind('<Escape>', (lambda _: self.destroy()))
        self.bind('<MouseWheel>', self._mousewheel)

    def _page(self, label):
        outer = ttk.Frame(self.notebook)
        self.notebook.add(outer, text=label)
        canvas = tk.Canvas(outer, highlightthickness=0)
        scroll = ttk.Scrollbar(outer, orient='vertical', command=canvas.yview)
        canvas.configure(yscrollcommand=scroll.set)
        canvas.pack(side='left', fill='both', expand=True)
        scroll.pack(side='right', fill='y')
        body = ttk.Frame(canvas, padding=12)
        window = canvas.create_window(0, 0, window=body, anchor='nw')
        body.bind('<Configure>', (lambda _: canvas.configure(scrollregion=canvas.bbox('all'))))
        canvas.bind('<Configure>', (lambda event: canvas.itemconfigure(window, width=event.width)))
        body.columnconfigure(0, weight=1)
        self.scroll_pages[str(body)] = canvas
        return body

    def _mousewheel(self, event):
        if isinstance(event.widget, (ttk.Combobox, ttk.Treeview)):
            return
        widget = event.widget
        while widget is not self:
            canvas = self.scroll_pages.get(str(widget))
            if canvas is not None:
                canvas.yview_scroll(-int(event.delta / 120), 'units')
                return 'break'
            widget = getattr(widget, 'master', self)

    def _group(self, parent, text):
        box = ttk.LabelFrame(parent, text=text, padding=10)
        box.pack(fill='x', pady=(0, 12))
        return box

    def _check(self, parent, key, label, gate=None):
        var = tk.BooleanVar(self)
        self.variables[key] = var
        widget = ttk.Checkbutton(parent, text=label, variable=var)
        widget.pack(anchor='w', pady=3)
        if gate:
            self.gated.setdefault(gate, []).append(widget)
        return widget

    def _number(self, parent, key, label, note='', width=12):
        row = ttk.Frame(parent)
        row.pack(fill='x', pady=3)
        ttk.Label(row, text=label, width=24).pack(side='left')
        var = tk.StringVar(self)
        self.variables[key] = var
        entry = ttk.Entry(row, textvariable=var, width=width)
        entry.pack(side='left')
        if note:
            ttk.Label(row, text=note).pack(side='left', padx=8)
        return entry

    def _enum(self, parent, key, label, choices):
        row = ttk.Frame(parent)
        row.pack(fill='x', pady=3)
        ttk.Label(row, text=label, width=24).pack(side='left')
        var = tk.StringVar(self)
        self.variables[key] = var
        self.lists[key] = choices
        widget = ttk.Combobox(row, textvariable=var, values=list(choices), state='readonly', width=24)
        widget.pack(side='left')
        return widget

    def _table(self, parent, key, columns, headings, height=4):
        tree = ttk.Treeview(parent, columns=columns, show='headings', height=height, selectmode='extended')
        for col, title in zip(columns, headings):
            tree.heading(col, text=title)
            tree.column(col, width=150 if col == 'name' else 95, stretch=True)
        tree.pack(fill='x', pady=5)
        self.tables[key] = {'tree': tree, 'rows': []}
        return tree

    def _render(self, key):
        table = self.tables[key]
        tree = table['tree']
        tree.delete(*tree.get_children())
        for index, row in enumerate(table['rows']):
            tree.insert('', 'end', iid=str(index), values=[row.get(col, '') for col in tree['columns']])

    def _delete(self, key):
        table = self.tables[key]
        selected = {int(k) for k in table['tree'].selection()}
        table['rows'] = [r for i, r in enumerate(table['rows']) if i not in selected]
        self._render(key)

    def _items(self, key, **values):
        entries = getattr(self.app, 'item_catalog', [])
        if not entries:
            self.status.set('尚未读取物品目录，请先连接游戏。')
            return
        def add(rows):
            table = self.tables[key]
            for row in rows:
                if any((r.get('item_id') == row['id'] for r in table['rows'])):
                    continue
                table['rows'].append({'item_id': row['id'], 'name': row['name'], **values})
            self._render(key)

        CatalogChoice(self, entries, add)

    def _count_table(self, parent, key, label, default, note):
        group = self._group(parent, label)
        ttk.Label(group, text=note, wraplength=900).pack(anchor='w')
        tree = self._table(group, key, ('name', 'count'), ('物品', '数量'))
        bar = ttk.Frame(group)
        bar.pack(fill='x')
        count = tk.StringVar(self, str(default))
        ttk.Label(bar, text='数量').pack(side='left')
        ttk.Entry(bar, textvariable=count, width=10).pack(side='left', padx=5)
        def add():
            try:
                amount = int(count.get())
                self._items(key, count=amount)
                return
            except ValueError:
                self.status.set('数量需要是整数。')

        def change():
            try:
                for index in tree.selection():
                    self.tables[key]['rows'][int(index)]['count'] = int(count.get())
                self._render(key)
                return
            except ValueError:
                self.status.set('数量需要是整数。')

        ttk.Button(bar, text='搜索并加入物品', command=add).pack(side='left', padx=5)
        ttk.Button(bar, text='修改所选数量', command=change).pack(side='left', padx=5)
        ttk.Button(bar, text='删除所选', command=(lambda: self._delete(key))).pack(side='right')

    def _build_loot(self, parent):
        group = self._group(parent, '实用筛选')
        self._check(group, 'only_useful_skill_books', '只拾取本职业当前还能学习或升级的技能书')
        self._check(group, 'only_currently_wearable', '只拾取满足当前职业、性别、属性要求与武器腕力的装备', 'wearability')
        self._enum(group, 'loot_priority', '拾取优先级', {'距离优先': 'nearest', '品质星数优先': 'quality', '白名单优先': 'whitelist'})
        self._check(group, 'combat_before_loot', '有范围内符合规则的怪物时，先战斗再拾取')
        self._count_table(parent, 'item_limits', '逐物品库存上限', 99, '不限物品类别；0 关闭此项上限。库存已达上限时停止拾取该物品。')
        group = self._group(parent, '词缀、潜能与鉴定')
        entry = self._number(group, 'min_affix_count', '最少词缀条数', '0–6；词缀数量与品质星数分别计算')
        self.gated.setdefault('ground_affixes', []).append(entry)
        self._table(group, 'affix_requirements', ('name', 'min_value', 'max_value'), ('必须包含词缀', '最小数值', '最大数值'))
        bar = ttk.Frame(group)
        bar.pack(fill='x')
        from equipment_affixes import AFFIX_DEFINITIONS
        self.affix_labels = {r['name']: r['type'] for r in AFFIX_DEFINITIONS}
        self.affix_name = tk.StringVar(self)
        self.affix_low = tk.StringVar(self, '0')
        self.affix_high = tk.StringVar(self, '65535')
        combo = ttk.Combobox(bar, textvariable=self.affix_name, values=list(self.affix_labels), width=36, state='readonly')
        combo.pack(side='left')
        ttk.Entry(bar, textvariable=self.affix_low, width=8).pack(side='left', padx=3)
        ttk.Entry(bar, textvariable=self.affix_high, width=8).pack(side='left')
        button = ttk.Button(bar, text='加入条件', command=self._add_affix)
        button.pack(side='left', padx=5)
        self.gated.setdefault('ground_affixes', []).extend([combo, button])
        ttk.Button(bar, text='删除所选', command=(lambda: self._delete('affix_requirements'))).pack(side='right')
        widget = self._enum(group, 'identification_filter', '鉴定筛选', {'不限鉴定': 'any', '只要无需再鉴定': 'identified', '只要仍有未激活属性': 'unidentified'})
        self.gated.setdefault('identified', []).append(widget)
        self.potential_holder = ttk.Frame(group)
        self.potential_holder.pack(fill='x', pady=5)
        self.potential_variables = {}
        from equipment_native import POTENTIAL_DEFINITIONS
        ttk.Label(self.potential_holder, text='只要所选潜能（全部不选表示不限）').grid(row=0, column=0, columnspan=5, sticky='w')
        for index, row in enumerate(POTENTIAL_DEFINITIONS):
            var = tk.BooleanVar(self, row['id'] in self.config.get('potential_ids', []))
            self.potential_variables[row['id']] = var
            scope = '护具' if row['types'] == [2, 6, 7, 14, 15] else '首饰' if len(row['types']) > 3 else '/'.join((TYPE_NAMES.get(t, '') for t in row['types']))
            widget = ttk.Checkbutton(self.potential_holder, text=f'{row['name']} · {scope} · {row['level']}阶', variable=var)
            widget.grid(row=1 + index // 3, column=index % 3, sticky='w', padx=8, pady=2)
            self.gated.setdefault('potential', []).append(widget)
            continue
        self.filter_hint = ttk.Label(group, wraplength=900)
        self.filter_hint.pack(anchor='w')

    def _add_affix(self):
        try:
            kind = self.affix_labels[self.affix_name.get()]
            row = {'type': kind, 'name': self.affix_name.get(), 'min_value': int(self.affix_low.get()), 'max_value': int(self.affix_high.get())}
        except (ValueError, KeyError) as exc:
            self.status.set(str(exc) or '请先选择词缀。')
        try:
            rows = [r for r in self.tables['affix_requirements']['rows'] if r['type'] != kind] + [row]
        except (ValueError, KeyError) as exc:
            self.status.set(str(exc) or '请先选择词缀。')
        try:
            validate_config({**self.config, 'affix_requirements': [{k: r[k] for k in ('type', 'min_value', 'max_value')} for r in rows]})
            self.tables['affix_requirements']['rows'] = rows
            self._render('affix_requirements')
            return
        except (ValueError, KeyError) as exc:
            self.status.set(str(exc) or '请先选择词缀。')
        try:
            pass
        except (ValueError, KeyError) as exc:
            self.status.set(str(exc) or '请先选择词缀。')

    def _build_combat(self, parent):
        group = self._group(parent, '怪物目标')
        self._number(group, 'min_monster_level', '最低怪物等级', '0 不限制')
        self._number(group, 'max_monster_level', '最高怪物等级', '0 不限制')
        self._enum(group, 'monster_priority', '攻击优先级', {'距离优先': 'nearest', '高等级优先': 'level', '首领优先': 'boss'})
        bar = ttk.Frame(group)
        bar.pack(fill='x', pady=4)
        for rank, name in enumerate(('无词条怪', '精英词条怪', '首领词条怪')):
            var = tk.BooleanVar(self)
            self.rank_variables[rank] = var
            widget = ttk.Checkbutton(bar, text=name, variable=var)
            widget.pack(side='left', padx=8)
            self.gated.setdefault('monster_ranks', []).append(widget)
        ttk.Label(group, text='按原版词条阶级筛选：0条 / 1–2条 / 3–4条；不选表示不限，名字黑名单优先。').pack(anchor='w')
        for key, title in (('monster_whitelist', '只攻击所选怪物'), ('monster_blacklist', '不攻击所选怪物')):
            self._table(group, key, ('name',), (title,), height=3)
            bar = ttk.Frame(group)
            bar.pack(fill='x')
            ttk.Button(bar, text='搜索怪物并加入', command=(lambda k=key: self._select_monsters(k))).pack(side='left')
            ttk.Button(bar, text='删除所选', command=(lambda k=key: self._delete(k))).pack(side='right')
        group = self._group(parent, '已核准主动技能循环')
        ttk.Label(group, text='勾选技能按列表顺序轮换；原版核准蓝量、材料和冷却。全部不选时沿用主面板战斗方式。', wraplength=900).pack(anchor='w')
        self.skill_holder = ttk.Frame(group)
        self.skill_holder.pack(fill='x')
        self.skill_hint = ttk.Label(group, wraplength=900)
        self.skill_hint.pack(anchor='w')
        group = self._group(parent, '自动增益与补召唤')
        self.support_holder = ttk.Frame(group)
        self.support_holder.pack(fill='x')
        self.summon_choices = {'自动选择已学习召唤技能': 0}
        if self.config.get('summon_skill_id'):
            self.summon_choices['已保存的召唤技能（当前待核准）'] = self.config['summon_skill_id']
        widget = self._enum(group, 'summon_skill_id', '补召唤使用技能', self.summon_choices)
        self.summon_combo = widget
        self.gated.setdefault('support_cast', []).append(widget)
        entry = self._number(group, 'summon_target', '保持召唤物数量', '0 关闭；最大 15，仍受当前已应用职业强化上限限制')
        self.gated.setdefault('support_cast', []).append(entry)
        self.support_hint = ttk.Label(group, wraplength=900)
        self.support_hint.pack(anchor='w')

    def _select_monsters(self, key):
        entries = []
        for kind, picker in getattr(self.app, 'catalog_pickers', []):
            if not kind == 'monsters':
                continue
            entries = picker.entries
            break
        if not entries:
            self.status.set('尚未读取怪物目录，请先连接游戏。')
            return
        def add(rows):
            existing = {r['name'] for r in self.tables[key]['rows']}
            self.tables[key]['rows'].extend(({'name': r['name']} for r in rows if r['name'] not in existing))
            self._render(key)

        CatalogChoice(self, entries, add, '选择怪物')

    def _build_maintenance(self, parent):
        group = self._group(parent, '背包满时自动入普通仓')
        self._check(group, 'auto_store', '按下面明确选择的物品，整件整栈转存普通仓', 'store_items')
        self._check(group, 'allow_task_items', '允许转存已知任务物品（白名单与锁定保护仍有效）', 'store_items')
        ttk.Label(group, text='锁定物品、白名单和保留数量会被保护；仓库空间或读回不足时暂停。', wraplength=900).pack(anchor='w')
        self._table(group, 'store_item_ids', ('name',), ('明确允许转存的物品',))
        bar = ttk.Frame(group)
        bar.pack(fill='x')
        ttk.Button(bar, text='搜索并加入物品', command=(lambda: self._items('store_item_ids'))).pack(side='left')
        ttk.Button(bar, text='删除所选', command=(lambda: self._delete('store_item_ids'))).pack(side='right')
        self._count_table(parent, 'store_keep_counts', '入仓时保留在背包的数量', 99, '整栈数量超过需要保留的差额时，保留该整栈，避免假设支持拆栈。')
        group = self._group(parent, '库存不足时自动补给')
        self._table(group, 'auto_supply', ('name', 'minimum', 'target', 'shop_name'), ('补给品', '低于此数补给', '补到此数', '商店'))
        bar = ttk.Frame(group)
        bar.pack(fill='x')
        self.supply_min = tk.StringVar(self, '10')
        self.supply_target = tk.StringVar(self, '99')
        ttk.Label(bar, text='下限').pack(side='left')
        ttk.Entry(bar, textvariable=self.supply_min, width=8).pack(side='left')
        ttk.Label(bar, text='目标').pack(side='left', padx=5)
        ttk.Entry(bar, textvariable=self.supply_target, width=8).pack(side='left')
        self.shop_choice = tk.StringVar(self, '自动查找原版出售商店')
        self.shop_labels = {'自动查找原版出售商店': 0}
        self.shop_combo = ttk.Combobox(bar, textvariable=self.shop_choice, values=list(self.shop_labels), state='readonly', width=25)
        self.shop_combo.pack(side='left', padx=5)
        button = ttk.Button(bar, text='选择补给品', command=self._add_supply)
        button.pack(side='left')
        self.gated.setdefault('supply', []).append(button)
        ttk.Button(bar, text='删除所选', command=(lambda: self._delete('auto_supply'))).pack(side='right')
        self._number(group, 'supply_budget', '本次挂机补给费用上限', '0 不设上限；超过上限或购买未确认会暂停')
        ttk.Label(group, text='单种补给目标最多 9999；一次最多 80 笔原版购买。已付费用包含部分失败的真实扣款，费用未知时需确认钱包后重新开始。', wraplength=900).pack(anchor='w')
        group = self._group(parent, '礼花到期自动续用')
        self._table(group, 'fireworks_ids', ('name',), ('按原版效果分组选择礼花',), height=3)
        bar = ttk.Frame(group)
        bar.pack(fill='x')
        button = ttk.Button(bar, text='搜索并加入礼花', command=self._select_fireworks)
        button.pack(side='left')
        self.gated.setdefault('fireworks', []).append(button)
        button = ttk.Button(bar, text='读取当前效果与剩余时间', command=(lambda: self.app._execute('read_fireworks_state', '读取原版礼花期限')))
        button.pack(side='left', padx=8)
        self.gated.setdefault('fireworks', []).append(button)
        ttk.Button(bar, text='删除所选', command=(lambda: self._delete('fireworks_ids'))).pack(side='right')
        self._number(group, 'fireworks_renew_seconds', '到期前提醒秒数', '有效果时只提醒；到期后才消耗下一份')
        self.fireworks_hint = ttk.Label(group, text='选择礼花并启动挂机后读取原版剩余时间。', wraplength=900)
        self.fireworks_hint.pack(anchor='w', pady=5)
        group = self._group(parent, '跨图路线与死亡返回')
        self._check(group, 'auto_revive_return', '死亡后原版复活并返回本次挂机地点', 'revive_return')
        self._number(group, 'revive_wait_seconds', '复活等待秒数', '0–600')
        self._table(group, 'route', ('map_name', 'x', 'y', 'dwell_seconds'), ('地图', '横坐标', '纵坐标', '驻留秒数'))
        bar = ttk.Frame(group)
        bar.pack(fill='x')
        self.map_labels, self.map_choice = {}, tk.StringVar(self)
        for kind, picker in getattr(self.app, 'catalog_pickers', []):
            if kind == 'maps':
                self.map_labels = {str(r.get('name') or r['id']): r['id'] for r in picker.entries}
        self.map_combo = ttk.Combobox(bar, textvariable=self.map_choice, values=list(self.map_labels), width=24, state='readonly')
        self.map_combo.pack(side='left')
        self.route_values = [tk.StringVar(self, value) for value in ('100', '100', '60')]
        for title, var in zip(('横', '纵', '秒'), self.route_values):
            ttk.Label(bar, text=title).pack(side='left', padx=3)
            ttk.Entry(bar, textvariable=var, width=7).pack(side='left')
        button = ttk.Button(bar, text='加入路线', command=self._add_route)
        button.pack(side='left', padx=5)
        self.gated.setdefault('route', []).append(button)
        ttk.Button(bar, text='删除所选', command=(lambda: self._delete('route'))).pack(side='right')
        self.maintenance_hint = ttk.Label(group, wraplength=900)
        self.maintenance_hint.pack(anchor='w', pady=5)

    def _add_supply(self):
        try:
            minimum, target = int(self.supply_min.get()), int(self.supply_target.get())
            shop = self.shop_labels[self.shop_choice.get()]
            validate_config({**self.config, 'auto_supply': [{'item_id': 1, 'minimum': minimum, 'target': target, 'shop_id': shop}]})
            self._items('auto_supply', minimum=minimum, target=target, shop_id=shop, shop_name=self.shop_choice.get())
            return
        except (KeyError, ValueError) as exc:
            self.status.set(str(exc))

    def _select_fireworks(self):
        entries = (getattr(self.app, 'snapshot', {}).get('fireworks') or {}).get('items', [])
        if not entries:
            from fireworks import fireworks_catalog
            entries = fireworks_catalog(getattr(self.app, 'item_catalog', []))
        if not entries:
            self.status.set('当前目录没有已核准礼花。')
            return
        def add(rows):
            existing = {r['item_id'] for r in self.tables['fireworks_ids']['rows']}
            self.tables['fireworks_ids']['rows'].extend(({'item_id': r['id'], 'name': r['name']} for r in rows if r['id'] not in existing))
            self._render('fireworks_ids')

        CatalogChoice(self, entries, add, '选择礼花')

    def _add_route(self):
        try:
            row = {'map': self.map_labels[self.map_choice.get()], 'map_name': self.map_choice.get(), **dict(zip(('x', 'y', 'dwell_seconds'), map((lambda v: int(v.get())), self.route_values)))}
        except (KeyError, ValueError) as exc:
            self.status.set(str(exc) or '请选择地图。')
        try:
            validate_config({**self.config, 'route': [{k: row[k] for k in ('map', 'x', 'y', 'dwell_seconds')}]})
            self.tables['route']['rows'].append(row)
            self._render('route')
            return
        except (KeyError, ValueError) as exc:
            self.status.set(str(exc) or '请选择地图。')

    def _build_goals(self, parent):
        group = self._group(parent, '暂停与继续')
        ttk.Label(group, textvariable=self.run_status, wraplength=900).pack(anchor='w')
        bar = ttk.Frame(group)
        bar.pack(fill='x', pady=5)
        ttk.Button(bar, text='暂停挂机', command=(lambda: self.app._execute('pause_automation', '暂停挂机'))).pack(side='left')
        ttk.Button(bar, text='继续挂机', command=(lambda: self.app._execute('resume_automation', '继续挂机'))).pack(side='left', padx=8)
        group = self._group(parent, '达到目标后停止（0 关闭）')
        for key, label, note in (('stop_after_seconds', '运行秒数', '包括手动暂停时间；最多七天'), ('stop_at_level', '达到角色等级', '1–85'), ('stop_after_kills', '本次确认击杀次数', '只统计看到目标死亡的击杀'), ('stop_after_pickups', '本次确认拾取次数', '按拾取事件计数')):
            self._number(group, key, label, note)
        self._count_table(parent, 'stop_item_counts', '取得指定物品后停止', 1, '按本次确认拾取的物品数量；多项同时满足时停止。')
        group = self._group(parent, '收益与提醒')
        self._check(group, 'alerts_enabled', '低血、满包、死亡、卡住或达到目标时播放系统提示音')
        ttk.Label(group, textvariable=self.earnings_text, wraplength=900, justify='left').pack(anchor='w', pady=5)
        self.earnings_tree = self._table(group, 'earnings', ('name', 'count'), ('本次确认取得物品', '数量'), height=6)
        self.events_tree = self._table(group, 'events', ('message',), ('最近提醒',), height=5)

    def _load(self):
        by_id = {r['id']: r.get('name', str(r['id'])) for r in getattr(self.app, 'item_catalog', [])}
        for key, var in self.variables.items():
            value = self.config.get(key, FEATURE_DEFAULTS.get(key))
            if key in self.lists:
                value = next((name for name, raw in self.lists[key].items() if raw == value), next(iter(self.lists[key])))
            var.set(value)
        for key in ('item_limits', 'store_keep_counts', 'stop_item_counts'):
            self.tables[key]['rows'] = [{'item_id': int(k), 'name': by_id.get(int(k), f'物品 {k}'), 'count': v} for k, v in self.config.get(key, {}).items()]
        for key in ('store_item_ids', 'fireworks_ids'):
            self.tables[key]['rows'] = [{'item_id': k, 'name': by_id.get(k, f'物品 {k}')} for k in self.config.get(key, [])]
        for key in ('monster_whitelist', 'monster_blacklist'):
            self.tables[key]['rows'] = [{'name': name} for name in self.config.get(key, [])]
        names = {kind: name for name, kind in self.affix_labels.items()}
        self.tables['affix_requirements']['rows'] = [{**r, 'name': names.get(r['type'], str(r['type']))} for r in self.config.get('affix_requirements', [])]
        self.tables['auto_supply']['rows'] = [{**r, 'name': by_id.get(r['item_id'], str(r['item_id'])), 'shop_name': next((n for n, i in self.shop_labels.items() if i == r['shop_id']), '原版商店')} for r in self.config.get('auto_supply', [])]
        self.tables['route']['rows'] = [{**r, 'map_name': next((n for n, i in self.map_labels.items() if i == r['map']), str(r['map']))} for r in self.config.get('route', [])]
        for key in self.tables:
            if key not in ('earnings', 'events'):
                self._render(key)
        for rank, var in self.rank_variables.items():
            var.set(rank in self.config.get('monster_ranks', []))
        for sid, var in self.skills.items():
            var.set(sid in self.config.get('combat_rotation', []))
        for sid, var in self.support_skills.items():
            var.set(sid in self.config.get('support_skills', []))
        for sid, var in self.potential_variables.items():
            var.set(sid in self.config.get('potential_ids', []))

    def collect(self):
        config = deepcopy(self.config)
        for key, var in self.variables.items():
            value = var.get()
            if key in self.lists:
                value = self.lists[key][value]
            elif type(FEATURE_DEFAULTS.get(key)) is int:
                value = int(value)
            config[key] = value
        for key in ('item_limits', 'store_keep_counts', 'stop_item_counts'):
            config[key] = {str(r['item_id']): r['count'] for r in self.tables[key]['rows']}
        for key in ('store_item_ids', 'fireworks_ids'):
            config[key] = [r['item_id'] for r in self.tables[key]['rows']]
        for key in ('monster_whitelist', 'monster_blacklist'):
            config[key] = [r['name'] for r in self.tables[key]['rows']]
        for key, fields in (('affix_requirements', ('type', 'min_value', 'max_value')), ('auto_supply', ('item_id', 'minimum', 'target', 'shop_id')), ('route', ('map', 'x', 'y', 'dwell_seconds'))):
            config[key] = [{k: r[k] for k in fields} for r in self.tables[key]['rows']]
        config['monster_ranks'] = [rank for rank, var in self.rank_variables.items() if var.get()]
        config['combat_rotation'] = [sid for sid in config.get('combat_rotation', []) if sid not in self.skills] + [sid for sid, var in self.skills.items() if var.get()]
        config['support_skills'] = [sid for sid in config.get('support_skills', []) if sid not in self.support_skills] + [sid for sid, var in self.support_skills.items() if var.get()]
        if self.potential_variables:
            config['potential_ids'] = [sid for sid, var in self.potential_variables.items() if var.get()]
        return validate_config(config)

    def apply(self):
        try:
            config = self.collect()
            self.status.set('等待后台确认规则应用。')
            self.app._submit('configure_automation_hot', '应用挂机规则', {'config': config})
            return
        except (ValueError, KeyError) as exc:
            self.status.set(str(exc))

    def reload(self):
        self.config = validate_config((getattr(self.app, 'snapshot', {}).get('automation') or {}).get('config') or {})
        self._load()
        self.status.set('已重读后台保存的规则。')

    def accept_result(self, action, result):
        if not isinstance(result, dict):
            return
        if '_ui_error' in result:
            if action in ('configure_automation_hot', 'read_fireworks_state'):
                self.status.set(result.get('message') or result['_ui_error'] or '操作失败，请重新读取后确认。')
            return
        if result.get('confirmed') is False:
            if action in ('configure_automation_hot', 'read_fireworks_state'):
                self.status.set(result.get('message') or result.get('warning') or '规则操作未确认，请重读后台保存的规则。')
            return
        if action == 'read_fireworks_state':
            self.sync(result.get('snapshot') or {**getattr(self.app, 'snapshot', {}), 'fireworks_state': result.get('fireworks_state')})
        if action == 'configure_automation_hot':
            state = (result.get('snapshot') or getattr(self.app, 'snapshot', {})).get('automation') or {}
            committed = state.get('config')
            if isinstance(committed, dict):
                self.config = validate_config(committed)
                self.status.set('规则已应用；运行状态与收益请查看下面的读回。')
                return
            self.status.set('操作已返回，但完整规则尚未读回；点击重读已保存规则确认。')

    def sync(self, snapshot):
        state = snapshot.get('automation') or {}
        support = state.get('feature_support') or {}
        for gate, widgets in self.gated.items():
            for widget in widgets:
                enabled = support.get(gate) is True
                widget.configure(state=('readonly' if isinstance(widget, ttk.Combobox) else 'normal') if enabled else 'disabled')
        known = ', '.join((label for key, label in (('ground_affixes', '词缀'), ('potential', '潜能'), ('identified', '鉴定'), ('wearability', '穿戴条件')) if support.get(key) is True))
        self.filter_hint.configure(text='当前已核准筛选：' + known if known else '连接后只开放当前版本已核准的详细属性筛选。')
        skill_rows = (state.get('combat_state') or {}).get('skills') or getattr(self.app, 'combat_skill_rows', [])
        available_combat = set()
        available_support = set()
        for row in skill_rows:
            sid = row.get('id')
            if row.get('supported') is True and row.get('level', 0) > 0:
                available_combat.add(sid)
                if sid not in self.skills:
                    var = tk.BooleanVar(self, sid in self.config.get('combat_rotation', []))
                    self.skills[sid] = var
                    widget = ttk.Checkbutton(self.skill_holder, variable=var)
                    widget.pack(anchor='w', pady=2)
                    self.skill_widgets[sid] = widget
                self.skill_widgets[sid].configure(text=f'{row.get('name', sid)} · {row['level']}级')
            if row.get('support_supported') is True and row.get('level', 0) > 0 and row.get('target_mode') != 'summon':
                available_support.add(sid)
                if sid not in self.support_skills:
                    var = tk.BooleanVar(self, sid in self.config.get('support_skills', []))
                    self.support_skills[sid] = var
                    widget = ttk.Checkbutton(self.support_holder, variable=var)
                    widget.pack(anchor='w')
                    self.support_widgets[sid] = widget
                self.support_widgets[sid].configure(text=row.get('name', str(sid)))
            if row.get('support_supported') is not True:
                continue
            if row.get('target_mode') != 'summon':
                continue
            name = row.get('name', str(sid))
            self.summon_choices[name] = sid
            self.summon_combo.configure(values=list(self.summon_choices))
            if self.config.get('summon_skill_id') != sid:
                continue
            self.variables['summon_skill_id'].set(name)
            continue
        for sid, widget in self.skill_widgets.items():
            widget.configure(state='normal' if sid in available_combat else 'disabled')
        for sid, widget in self.support_widgets.items():
            widget.configure(state='normal' if sid in available_support and support.get('support_cast') is True else 'disabled')
        for kind, picker in getattr(self.app, 'catalog_pickers', []):
            if kind == 'maps':
                self.map_labels = {str(r.get('name') or r['id']): r['id'] for r in picker.entries}
                self.map_combo.configure(values=list(self.map_labels))
        self.skill_hint.configure(text=f'当前核准 {len(available_combat)} 项主动技能。' if available_combat else '当前角色尚无已学习且核准的挂机主动技能。')
        self.support_hint.configure(text='自动增益与召唤状态均从原版效果读回。' if support.get('support_cast') else '当前版本尚未核准增益效果和召唤施法读回，暂不开放自动消耗。')
        missing = [name for key, name in (('store_items', '入仓'), ('supply', '补给'), ('fireworks', '礼花期限'), ('route', '跨图路线'), ('revive_return', '死亡返回')) if support.get(key) is not True]
        self.maintenance_hint.configure(text='当前未核准：' + '、'.join(missing) + '。' if missing else '原版服务入口已核准；操作结果未确认时会暂停。')
        native = snapshot.get('native_features') or {}
        merchants = native.get('merchants') or []
        self.shop_labels = {'自动查找原版出售商店': 0}
        for row in merchants:
            if type(row.get('handler')) is not int:
                continue
            if type(row.get('map_id')) is int:
                label = f'{row.get('name', '商店')} · 地图 {row['map_id']} · {row['handler']}'
                self.shop_labels[label] = row['handler']
        self.shop_combo.configure(values=list(self.shop_labels))
        if self.shop_choice.get() not in self.shop_labels:
            self.shop_choice.set('自动查找原版出售商店')
        fireworks = snapshot.get('fireworks_state') or state.get('fireworks_state')
        if isinstance(fireworks, dict) and fireworks.get('verified') is True:
            names = {1: '爆率礼花', 2: '经验礼花', 3: '魔法装备礼花'}
            lines = []
            for row in fireworks.get('groups', []):
                seconds = row.get('remaining_seconds')
                if row.get('verified') is not True or type(seconds) is not int:
                    continue
                name = names.get(row.get('type'), '所选礼花')
                label = f'{seconds // 60}分{seconds % 60}秒' if seconds > 0 else '到期，等待原版清理' if row.get('active_record') is True else '未生效'
                lines.append(f'{name}：{label}')
            self.fireworks_hint.configure(text='最近原版读回：' + '；'.join(lines) + '。杀怪助手倍率在原版经验加成结算后乘算；掉落概率到100%后饱和。')
        elif isinstance(fireworks, dict):
            self.fireworks_hint.configure(text=fireworks.get('warning') or '礼花效果和期限未完整确认。')
        else:
            self.fireworks_hint.configure(text='选择礼花并启动挂机后读取原版剩余时间。')
        self.run_status.set(state.get('status', '挂机尚未启动。'))
        earnings = state.get('earnings') or {}
        self.earnings_text.set(f'运行 {earnings.get('elapsed_seconds', 0):,.1f} 秒 · 经验 {earnings.get('exp_gained', 0):,} · 金币收入 {earnings.get('gold_gained', 0):,} · 金币支出 {earnings.get('gold_spent', 0):,}\n确认击杀 {state.get('killed', 0):,} · 拾取事件 {state.get('picked', 0):,} · 跳过 {state.get('skipped', 0):,}。GM 操作期间变化单独排除。')
        self.tables['earnings']['rows'] = earnings.get('items') or []
        self._render('earnings')
        self.tables['events']['rows'] = state.get('events') or []
        self._render('events')


