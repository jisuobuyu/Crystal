'''Desktop tools: user plans, bookmarks, original tables and offline recovery.'''

from __future__ import annotations
from datetime import datetime
import json
import tkinter as tk
from tkinter import (ttk, filedialog, messagebox, font as tkfont)
from content_catalog import (SECTION_NAMES, POINT_PRESETS, point_probabilities, query as query_content)

class ToolsWindow(tk.Toplevel):
    def __init__(self, app):
        super().__init__(app)
        self.app = app
        self.title('BackMir · 功能中心')
        self.geometry('1020x730')
        self.minsize(850, 610)
        style = ttk.Style(self)
        body_font = tkfont.Font(root=self, font=style.lookup('Treeview', 'font') or 'TkDefaultFont')
        heading_font = tkfont.Font(root=self, font=style.lookup('Treeview.Heading', 'font') or 'TkDefaultFont')
        self.content_row_height = max(20, body_font.metrics('linespace') + 6)
        self.content_tree_min_height = max(60, heading_font.metrics('linespace') + self.content_row_height + 18)
        self.content_detail_min_height = max(44, body_font.metrics('linespace') + 10)
        style.configure('Catalog.Treeview', rowheight=self.content_row_height)
        self.plans = {'profiles': [], 'bookmarks': []}
        self.content_rows = []
        self.content_source_rows = []
        self.content_section = None
        self.collection = []
        self.collection_rows = []
        self.backups = []
        self._read_pending = {}
        self._read_timer = None
        self._appearance_read_identity = None
        self.status = tk.StringVar(value='方案和图鉴可在未连接游戏时使用；游戏操作由当前连接执行。')
        self.status_label = ttk.Label(self, textvariable=self.status, wraplength=960)
        self.status_label.pack(side='bottom', fill='x', padx=18, pady=(0, 12))
        self.notebook = ttk.Notebook(self)
        self.notebook.pack(fill='both', expand=True, padx=14, pady=12)
        self._profiles()
        self._bookmarks()
        self._items()
        self._encyclopedia()
        self._weights()
        self._native_services()
        self._online_shop()
        from appearance_gui import AppearanceFrame
        self.appearance = AppearanceFrame(self._tab('外观图鉴'), self.app)
        self.appearance.pack(fill='both', expand=True)
        self._ring_parameters()
        self._recovery()
        self.sync(getattr(self.app, 'snapshot', {}) or {})
        self._submit('read_item_collection', '自动读取物品目录')
        self._category_changed()
        self.notebook.bind('<<NotebookTabChanged>>', self._tab_changed)

    def _tab(self, name):
        frame = ttk.Frame(self.notebook, padding=16)
        self.notebook.add(frame, text=name)
        return frame

    def destroy(self):
        if self._read_timer is not None:
            try:
                self.after_cancel(self._read_timer)
            except tk.TclError:
                pass
            self._read_timer = None
        self._read_pending.clear()
        super().destroy()

    def _tree(self, parent, columns, headings):
        box = ttk.Frame(parent)
        box.pack(fill='both', expand=True, pady=10)
        tree = ttk.Treeview(box, columns=columns, show='headings', selectmode='browse')
        for column, heading in zip(columns, headings):
            tree.heading(column, text=heading)
            tree.column(column, width=150, stretch=True)
        scroll = ttk.Scrollbar(box, orient='vertical', command=tree.yview)
        tree.configure(yscrollcommand=scroll.set)
        scroll.pack(side='right', fill='y')
        tree.pack(side='left', fill='both', expand=True)
        return tree

    def _submit(self, action, label, **params):
        if action in {'read_content', 'list_user_plans', 'read_online_shop', 'read_item_collection', 'read_native_features'}:
            self._read_pending[action] = label, dict(params)
            self._drain_reads()
            return
        try:
            self.app._submit(action, label, params)
            return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))

    def _drain_reads(self):
        if not self.winfo_exists():
            return
        if self._read_timer is not None:
            self.after_cancel(self._read_timer)
            self._read_timer = None
        if self._read_pending and getattr(self.app, 'busy', False) is not True:
            action = next(iter(self._read_pending))
            label, params = self._read_pending.pop(action)
            try:
                self.app._submit(action, label, params)
            except (ValueError, OSError) as exc:
                self.status.set(str(exc))
        if self._read_pending:
            self._read_timer = self.after(100, self._drain_reads)

    def _selected(self, tree, rows):
        selected = tree.selection()
        if not selected:
            raise ValueError('请先选择一行')
        return rows[int(selected[0])]

    def _profiles(self):
        page = self._tab('方案')
        ttk.Label(page, text='分别保存不同职业、角色的挂机规则、强化和倍率；重连后手动应用。', wraplength=850).pack(anchor='w')
        row = ttk.Frame(page)
        row.pack(fill='x', pady=12)
        self.plan_name = tk.StringVar(value='我的方案')
        ttk.Entry(row, textvariable=self.plan_name, width=28).pack(side='left', padx=(0, 10))
        ttk.Button(row, text='保存当前方案', command=self._save_profile).pack(side='left')
        ttk.Button(row, text='刷新列表', command=(lambda: self._submit('list_user_plans', '读取方案'))).pack(side='left', padx=8)
        self.profile_tree = self._tree(page, ('name', 'job', 'character', 'parts'), ('方案', '职业', '角色', '包含设置'))
        controls = ttk.Frame(page)
        controls.pack(fill='x')
        for label, callback in ('预览', self._preview_profile), ('应用所选方案', self._apply_profile), ('删除所选', (lambda: self._remove('profiles'))), ('导入', self._import), ('导出', self._export):
            ttk.Button(controls, text=label, command=callback).pack(side='left', padx=(0, 8))

    def _save_profile(self):
        try:
            automation = self.app._automation_config()
            self._submit('save_user_plan', '保存方案', name=self.plan_name.get(), automation=automation)
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def _preview_profile(self):
        try:
            row = self._selected(self.profile_tree, self.plans['profiles'])
            plan = row['plan']
            lines = [f'方案：{row['name']}']
            if 'job' in plan:
                lines.append('职业：' + ('战士', '法师', '道士', '刺客')[plan['job']])
            if 'automation' in plan:
                lines.append('包含挂机筛选、技能与结束条件；应用后不会自动开始挂机。')
            if 'boosts' in plan:
                lines.append('包含职业强化与速度设置；只在当前助手连接期间生效。')
            if 'rates' in plan:
                lines.append(f'杀怪经验：{plan['rates'].get('exp_multiplier', '保持')}；掉落概率：{plan['rates'].get('drop_multiplier', '保持')}')
            messagebox.showinfo('方案预览', '\n'.join(lines), parent=self)
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def _apply_profile(self):
        try:
            row = self._selected(self.profile_tree, self.plans['profiles'])
            self._submit('apply_user_plan', '应用方案', name=row['name'])
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def _remove(self, group):
        try:
            tree = self.profile_tree if group == 'profiles' else self.bookmark_tree
            row = self._selected(tree, self.plans[group])
            self._submit('remove_user_entry', '移除条目', group=group, name=row['name'])
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def _import(self):
        path = filedialog.askopenfilename(parent=self, title='导入方案和地点', filetypes=[('配置方案', '*.json')])
        if path:
            self._submit('import_user_plans', '导入方案', path=path, merge=True)

    def _export(self):
        path = filedialog.asksaveasfilename(parent=self, title='导出方案和地点', defaultextension='.json', initialfile='BackMir配置方案.json', filetypes=[('配置方案', '*.json')])
        if path:
            self._submit('export_user_plans', '导出方案', path=path)

    def _bookmarks(self):
        page = self._tab('地点')
        ttk.Label(page, text='收藏当前地点，之后按名称传送；跨图会结束现有挂机。').pack(anchor='w')
        row = ttk.Frame(page)
        row.pack(fill='x', pady=12)
        self.bookmark_name = tk.StringVar(value='我的练级点')
        self.bookmark_note = tk.StringVar()
        ttk.Entry(row, textvariable=self.bookmark_name, width=25).pack(side='left')
        ttk.Entry(row, textvariable=self.bookmark_note, width=35).pack(side='left', padx=8)
        ttk.Button(row, text='收藏当前位置', command=(lambda: self._submit('save_bookmark', '收藏地点', name=self.bookmark_name.get(), note=self.bookmark_note.get()))).pack(side='left')
        self.bookmark_tree = self._tree(page, ('name', 'map', 'coords', 'note'), ('地点', '地图', '坐标', '备注'))
        search = ttk.Frame(page)
        search.pack(fill='x')
        self.bookmark_search = tk.StringVar()
        ttk.Label(search, text='搜索地点 / 地图 / 备注').pack(side='left')
        entry = ttk.Entry(search, textvariable=self.bookmark_search, width=35)
        entry.pack(side='left', padx=8)
        entry.bind('<KeyRelease>', (lambda _event: self._render_bookmarks()))
        row = ttk.Frame(page)
        row.pack(fill='x')
        ttk.Button(row, text='传送到所选地点', command=self._teleport_bookmark).pack(side='left')
        ttk.Button(row, text='删除所选', command=(lambda: self._remove('bookmarks'))).pack(side='left', padx=8)
        ttk.Button(row, text='刷新列表', command=(lambda: self._submit('list_user_plans', '读取地点'))).pack(side='left')
        self.previous_location = ttk.Button(row, text='返回上一次传送地点', command=(lambda: self._submit('return_previous_location', '返回上一次传送地点')))
        self.previous_location.pack(side='left', padx=8)
        ttk.Label(page, text='上次地点只保留在当前角色连接中，确认传送成功后更新。已经关闭的临时副本不能返回。', wraplength=850).pack(anchor='w', pady=8)

    def _render_bookmarks(self):
        self.bookmark_tree.delete(*self.bookmark_tree.get_children())
        query = self.bookmark_search.get().strip().casefold()
        for index, row in enumerate(self.plans.get('bookmarks', [])):
            if query:
                if query not in f'{row['name']} {row['map']} {row.get('note', '')}'.casefold():
                    continue
            self.bookmark_tree.insert('', 'end', iid=str(index), values=(row['name'], row['map'], f'{row['x']},{row['y']}', row.get('note', '')))

    def _teleport_bookmark(self):
        try:
            row = self._selected(self.bookmark_tree, self.plans['bookmarks'])
            self._submit('teleport', '传送到收藏地点', map=row['map'], x=row['x'], y=row['y'])
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def _encyclopedia(self):
        page = self._tab('游戏图鉴')
        self.content_page = page
        page.columnconfigure(0, weight=1)
        page.rowconfigure(2, weight=3, minsize=self.content_tree_min_height)
        page.rowconfigure(3, weight=2, minsize=self.content_detail_min_height)
        bar = ttk.Frame(page)
        bar.grid(row=0, column=0, sticky='ew')
        bar.columnconfigure(3, weight=1)
        self.section = tk.StringVar(value='装备制作')
        self.search = tk.StringVar()
        ttk.Label(bar, text='分类').grid(row=0, column=0, sticky='w')
        self.section_picker = ttk.Combobox(bar, textvariable=self.section, values=list(SECTION_NAMES.values()), state='readonly', width=10)
        self.section_picker.grid(row=0, column=1, sticky='w', padx=8)
        self.section_picker.bind('<<ComboboxSelected>>', self._category_changed)
        ttk.Label(bar, text='条目').grid(row=0, column=2, sticky='w')
        self.content_name = tk.StringVar()
        self.content_picker = ttk.Combobox(bar, textvariable=self.content_name, state='readonly', width=12)
        self.content_picker.grid(row=0, column=3, columnspan=3, sticky='ew', padx=(8, 0))
        self.content_picker.bind('<<ComboboxSelected>>', self._choose_content_name)
        ttk.Label(bar, text='搜索（可选）').grid(row=1, column=0, columnspan=2, sticky='w', pady=8)
        entry = ttk.Entry(bar, textvariable=self.search, width=12)
        entry.grid(row=1, column=2, columnspan=2, sticky='ew')
        entry.bind('<Return>', (lambda _event: self._query_content()))
        entry.bind('<KeyRelease>', (lambda _event: self._render_content()))
        ttk.Button(bar, text='搜索', command=self._query_content).grid(row=1, column=4, padx=8)
        ttk.Button(bar, text='显示全部', command=self._clear_content_search).grid(row=1, column=5)
        self.content_count = tk.StringVar()
        ttk.Label(page, textvariable=self.content_count).grid(row=1, column=0, sticky='w', pady=(0, 4))
        box = ttk.Frame(page)
        box.grid(row=2, column=0, sticky='nsew')
        self.content_tree = ttk.Treeview(box, columns=('name', 'condition', 'summary'), show='headings', height=5, selectmode='browse', style='Catalog.Treeview')
        for key, name in zip(('name', 'condition', 'summary'), ('名称', '等级/条件', '内容')):
            self.content_tree.heading(key, text=name)
            self.content_tree.column(key, width=150, stretch=True)
        scroll = ttk.Scrollbar(box, orient='vertical', command=self.content_tree.yview)
        self.content_tree.configure(yscrollcommand=scroll.set)
        scroll.pack(side='right', fill='y')
        self.content_tree.pack(side='left', fill='both', expand=True)
        self.content_tree.bind('<<TreeviewSelect>>', self._show_content)
        detail_box = ttk.Frame(page)
        detail_box.grid(row=3, column=0, sticky='nsew', pady=2)
        self.content_detail = tk.Text(detail_box, height=4, wrap='word', font=('Microsoft YaHei UI', 10), state='disabled')
        self.content_detail_scroll = ttk.Scrollbar(detail_box, orient='vertical', command=self.content_detail.yview)
        self.content_detail.configure(yscrollcommand=self.content_detail_scroll.set)
        self.content_detail_scroll.pack(side='right', fill='y')
        self.content_detail.pack(side='left', fill='both', expand=True)
        bar = ttk.Frame(page)
        bar.grid(row=4, column=0, sticky='ew')
        bar.columnconfigure(0, weight=1)
        bar.columnconfigure(1, weight=1)
        numbers = ttk.Frame(bar)
        numbers.grid(row=0, column=0, columnspan=2, sticky='w')
        self.repetitions = tk.StringVar(value='1')
        ttk.Label(numbers, text='份数').pack(side='left')
        ttk.Entry(numbers, textvariable=self.repetitions, width=6).pack(side='left', padx=8)
        self.content_actions = []
        for index, (label, callback) in enumerate((('领取配方材料 / 套装', self._give_bundle), ('只补齐缺少物品', (lambda: self._give_bundle(only_missing=True))), ('按所选任务阶段设置', self._set_quest), ('原版制作一次（扣费）', self._craft_recipe))):
            button = ttk.Button(bar, text=label, command=callback)
            button.grid(row=1 + index // 2, column=index % 2, sticky='ew', padx=(0, 8) if index % 2 == 0 else 0, pady=(6, 0))
            self.content_actions.append(button)

    def _items(self):
        page = self._tab('物品收藏')
        page.columnconfigure(0, weight=1)
        page.rowconfigure(3, weight=1)
        bar = ttk.Frame(page)
        bar.grid(row=0, column=0, sticky='ew')
        bar.columnconfigure(1, weight=1)
        self.collection_search = tk.StringVar()
        self.collection_scope = tk.StringVar(value='全部')
        self.collection_type = tk.StringVar(value='全部类型')
        ttk.Label(bar, text='名称搜索（可选）').grid(row=0, column=0, sticky='w')
        entry = ttk.Entry(bar, textvariable=self.collection_search, width=10)
        entry.grid(row=0, column=1, sticky='ew', padx=8)
        entry.bind('<Return>', (lambda _event: self._render_collection()))
        entry.bind('<KeyRelease>', (lambda _event: self._render_collection()))
        filters = ttk.Frame(bar)
        filters.grid(row=1, column=0, columnspan=2, sticky='w', pady=(8, 0))
        scope = ttk.Combobox(filters, textvariable=self.collection_scope, values=('全部', '收藏', '最近领取'), state='readonly', width=10)
        scope.pack(side='left', padx=(0, 8))
        scope.bind('<<ComboboxSelected>>', (lambda _event: self._render_collection()))
        self.collection_types = ttk.Combobox(filters, textvariable=self.collection_type, values=('全部类型',), state='readonly', width=10)
        self.collection_types.pack(side='left')
        self.collection_types.bind('<<ComboboxSelected>>', (lambda _event: self._render_collection()))
        picker_bar = ttk.Frame(page)
        picker_bar.grid(row=1, column=0, sticky='ew', pady=8)
        picker_bar.columnconfigure(1, weight=1)
        ttk.Label(picker_bar, text='按名称选择').grid(row=0, column=0)
        self.collection_name = tk.StringVar()
        self.collection_picker = ttk.Combobox(picker_bar, textvariable=self.collection_name, state='readonly', width=10)
        self.collection_picker.grid(row=0, column=1, sticky='ew', padx=8)
        self.collection_picker.bind('<<ComboboxSelected>>', self._choose_collection_name)
        ttk.Button(picker_bar, text='全部', command=self._clear_collection_search).grid(row=0, column=2)
        ttk.Button(picker_bar, text='刷新目录', command=(lambda: self._submit('read_item_collection', '读取物品目录'))).grid(row=0, column=3, padx=(8, 0))
        self.collection_summary = tk.StringVar(value='正在自动读取完整物品目录……')
        ttk.Label(page, textvariable=self.collection_summary).grid(row=2, column=0, sticky='w')
        box = ttk.Frame(page)
        box.grid(row=3, column=0, sticky='nsew')
        self.collection_tree = self._tree(box, ('name', 'id', 'type', 'favorite'), ('名称', '编号', '类型', '收藏'))
        self.collection_tree.bind('<<TreeviewSelect>>', self._show_collection_name)
        bar = ttk.Frame(page)
        bar.grid(row=4, column=0, sticky='ew')
        for column in range(6):
            bar.columnconfigure(column, weight=1)
        ttk.Button(bar, text='收藏所选', command=(lambda: self._favorite(True))).grid(row=0, column=0, columnspan=2, sticky='ew', pady=4)
        ttk.Button(bar, text='取消收藏', command=(lambda: self._favorite(False))).grid(row=0, column=2, columnspan=2, sticky='ew', padx=8, pady=4)
        self.collection_count = tk.StringVar(value='1')
        self.collection_quality = tk.StringVar(value='0')
        ttk.Label(bar, text='数量').grid(row=1, column=0, sticky='e', padx=4)
        ttk.Entry(bar, textvariable=self.collection_count, width=6).grid(row=1, column=1, sticky='w')
        ttk.Label(bar, text='装备星数').grid(row=1, column=2, sticky='e', padx=4)
        ttk.Spinbox(bar, from_=0, to=8, textvariable=self.collection_quality, width=6).grid(row=1, column=3, sticky='w')
        self.collection_give = ttk.Button(bar, text='领取所选物品', command=self._give_collection)
        self.collection_give.grid(row=0, column=4, columnspan=2, sticky='ew', pady=4)
        hint = ttk.Label(page, text='目录自动列出，可按名称选择或搜索。收藏可离线使用；领取需要当前游戏连接与 GM。非装备按原版领取。', wraplength=760)
        hint.grid(row=5, column=0, sticky='ew', pady=(8, 0))
        page.bind('<Configure>', (lambda event: hint.configure(wraplength=max(300, event.width - 32))))

    def _render_collection(self):
        selected = self.collection_tree.selection()
        previous = self.collection_rows[int(selected[0])]['id'] if selected and int(selected[0]) < len(self.collection_rows) else None
        query = self.collection_search.get().strip().casefold()
        scope = self.collection_scope.get()
        favorites = set(self.plans.get('favorites', []))
        recent = self.plans.get('recent_items', [])
        self.collection_rows = [row for row in self.collection if query if query in f'{row['id']} {row['name']}'.casefold() if self.collection_type.get() != '全部类型' if row.get('typeName') == self.collection_type.get() if scope == '全部' if scope == '收藏' if row['id'] in favorites if scope == '最近领取' if row['id'] in recent]
        if scope == '最近领取':
            self.collection_rows.sort(key=(lambda row: recent.index(row['id'])))
        self.collection_tree.delete(*self.collection_tree.get_children())
        selected_index = 0
        for index, row in enumerate(self.collection_rows):
            self.collection_tree.insert('', 'end', iid=str(index), values=(row['name'], row['id'], row.get('typeName', ''), '★' if row['id'] in favorites else ''))
            if row['id'] == previous:
                selected_index = index
        self.collection_picker.configure(values=tuple((f'{row['name']} [{row['id']}]' for row in self.collection_rows)))
        self.collection_summary.set(f'显示{len(self.collection_rows)} / {len(self.collection)}件；可直接选择名称或列表。')
        if self.collection_rows:
            self.collection_tree.selection_set(str(selected_index))
            self._show_collection_name()
            return
        self.collection_name.set('')

    def _clear_collection_search(self):
        self.collection_search.set('')
        self.collection_scope.set('全部')
        self.collection_type.set('全部类型')
        self._render_collection()

    def _choose_collection_name(self, _event=None):
        index = self.collection_picker.current()
        if 0 <= index < len(self.collection_rows):
            self.collection_tree.selection_set(str(index))
            self.collection_tree.see(str(index))

    def _show_collection_name(self, _event=None):
        try:
            row = self._selected(self.collection_tree, self.collection_rows)
            self.collection_name.set(f'{row['name']} [{row['id']}]')
            return
        except ValueError:
            return

    def _favorite(self, enabled):
        try:
            row = self._selected(self.collection_tree, self.collection_rows)
            self._submit('set_favorite', '更新收藏', item_id=row['id'], enabled=enabled)
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def _give_collection(self):
        try:
            row = self._selected(self.collection_tree, self.collection_rows)
            self._submit('give_item', '领取收藏物品', item_id=row['id'], quantity=int(self.collection_count.get()), quality=int(self.collection_quality.get()) if row.get('isEquipment') else 0)
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def _section_key(self):
        return next((key for key, value in SECTION_NAMES.items() if value == self.section.get()))

    @staticmethod
    def _content_key(row):
        if 'quest_id' in row:
            return 'quest', row.get('quest_id'), row.get('step'), row.get('_ui_catalog_index')
        return 'id', row.get('id')

    @staticmethod
    def _content_name(row):
        name = row.get('name', row.get('xQuestName', ''))
        if 'step' in row:
            return f'{name} · 阶段{row['step']} [任务{row.get('quest_id', '')}–{row.get('_ui_catalog_index', 0) + 1}]'
        return f'{name} [{row.get('id', '')}]'

    @staticmethod
    def _content_sources(rows):
        return [dict(row, _ui_catalog_index=index) if 'quest_id' in row else row for index, row in enumerate(rows)]

    def _category_changed(self, _event=None):
        section = self._section_key()
        self.search.set('')
        self.content_section = section
        self.content_source_rows = self._content_sources(query_content(section))
        self.content_rows = []
        self._render_content()
        self._query_content()

    def _clear_content_search(self):
        self.search.set('')
        self._render_content()

    def _render_content(self):
        selected = self.content_tree.selection()
        previous = self._content_key(self.content_rows[int(selected[0])]) if selected and int(selected[0]) < len(self.content_rows) else None
        query = self.search.get().strip().casefold()
        self.content_rows = [row for row in self.content_source_rows if not query if query in str({key: value for key, value in row.items() if key != '_ui_catalog_index'}).casefold()]
        self.content_tree.delete(*self.content_tree.get_children())
        selected_index = 0
        for index, row in enumerate(self.content_rows):
            name = row.get('name', row.get('xQuestName', ''))
            condition = ('★当前阶段' if row.get('is_current') else '阶段') + str(row['step']) if 'step' in row else row.get('level', '')
            summary = row.get('xRequire', '') or (f'{len(row['materials'])}种材料' if 'materials' in row else f'{len(row['items'])}种部件' if 'items' in row else '')
            self.content_tree.insert('', 'end', iid=str(index), values=(name, condition, summary))
            if self._content_key(row) == previous:
                selected_index = index
        self.content_picker.configure(values=tuple((self._content_name(row) for row in self.content_rows)))
        self.content_count.set(f'{self.section.get()}：{len(self.content_rows)} / {len(self.content_source_rows)}项；选择名称或列表查看详情。')
        if self.content_rows:
            self.content_tree.selection_set(str(selected_index))
            self.content_tree.see(str(selected_index))
            self._show_content()
            return
        self.content_name.set('')
        self._set_content_detail('没有匹配条目。点击“显示全部”恢复当前分类的完整列表。')

    def _choose_content_name(self, _event=None):
        index = self.content_picker.current()
        if 0 <= index < len(self.content_rows):
            self.content_tree.selection_set(str(index))
            self.content_tree.see(str(index))
            self._show_content()

    def _set_content_detail(self, text):
        self.content_detail.configure(state='normal')
        self.content_detail.delete('1.0', 'end')
        self.content_detail.insert('1.0', text)
        self.content_detail.yview_moveto(0)
        self.content_detail.configure(state='disabled')

    def _tab_changed(self, _event=None):
        selected = self.notebook.select()
        snapshot = getattr(self.app, 'snapshot', {}) or {}
        if selected == str(self.shop_page) and snapshot.get('connected'):
            self._submit('read_online_shop', '自动读取商城列表')
        if selected == str(self.appearance.master):
            if snapshot.get('connected'):
                identity = tuple(snapshot.get('actor_identity') or ())
                if self._appearance_read_identity != identity:
                    self._appearance_read_identity = identity
                    self._submit('read_native_features', '读取当前人物造型')

    def _selected_section(self):
        section = self._section_key()
        if section != self.content_section:
            raise ValueError('图鉴分类已变更，请重新选择条目')
        return section

    def _query_content(self):
        self._render_content()
        self._submit('read_content', '读取游戏图鉴', section=self._section_key(), text='')

    def _show_content(self, _event=None):
        try:
            row = self._selected(self.content_tree, self.content_rows)
        except ValueError:
            return
        self.content_name.set(self._content_name(row))
        lines = [row.get('name', row.get('xQuestName', ''))]
        if 'materials' in row:
            lines += [f'费用：{row.get('money', 0):,} 金币；生活技能等级：{row.get('level', '未知')}', '所需材料：']
            lines += [f'  {item['name']} × {item['count']}' + (f'；已有{item['owned']}，缺{item['missing']}' if item.get('owned') is not None else '') for item in row['materials']]
        if 'items' in row:
            lines += ['套装部件：'] + ['  ' + item['name'] + (f'；本职业所需{item['required_count']}，背包已有{item['owned']}，缺{item['missing']}' if item.get('owned') is not None and 'required_count' in item else '') for item in row['items']]
            lines += ['激活件数：' + '、'.join((str(item['count']) for item in row['active_counts']))]
            if row.get('ownership_scope'):
                lines.append(row['ownership_scope'])
        if row.get('attribs'):
            lines.append('原版潜能属性记录：' + str(row['attribs']))
        if row.get('attributes'):
            lines.append('原版套装属性记录：' + str(row['attributes']))
        for key, label in (('xDescript', '说明'), ('xRequire', '要求'), ('xReward', '奖励'), ('cost', '升级所需荣誉点')):
            if key in row:
                lines.append(f'{label}：{row[key]}')
        if 'xQuestName' in row:
            lines.append(f'当前角色阶段：{row.get('current_step', '未连接')}；当前计数：{row.get('current_counter', '未连接')}。')
            lines.append('设置阶段只修改进度，不自动发奖励或补齐前置；按原版要求补齐材料后到对应NPC交付。')
        self._set_content_detail('\n'.join(lines))

    def _give_bundle(self, *, only_missing=False):
        try:
            row = self._selected(self.content_tree, self.content_rows)
            section = self._selected_section()
            if section not in ('crafting', 'refining', 'suits'):
                raise ValueError('请先选择制作、炼制配方或套装')
            repetitions = int(self.repetitions.get())
            self._submit('give_bundle', '补齐组合物品' if only_missing else '领取组合物品', section=section, record_id=row['id'], repetitions=repetitions, only_missing=only_missing)
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def _set_quest(self):
        try:
            row = self._selected(self.content_tree, self.content_rows)
            if self._selected_section() != 'quests' or type(row.get('step')) is not int:
                raise ValueError('请先选择有明确阶段的任务')
            self._submit('set_quest', '设置任务阶段', quest_id=row['quest_id'], step=row['step'])
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def _craft_recipe(self):
        try:
            row = self._selected(self.content_tree, self.content_rows)
            if self._selected_section() != 'crafting':
                raise ValueError('请选择装备制作配方；炼制请在完整装备编辑中选择材料')
            self._submit('craft_recipe', '按原版配方制作一次', recipe_id=int(row['id']))
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def _weights(self):
        page = self._tab('极品点数概率')
        ttk.Label(page, text='调整装备抽取1–8个极品附加点数时的权重；不控制武器、衣服等物品类别。', wraplength=850).pack(anchor='w')
        row = ttk.Frame(page)
        row.pack(fill='x', pady=12)
        self.point_preset = tk.StringVar(value='原版')
        combo = ttk.Combobox(row, textvariable=self.point_preset, values=list(POINT_PRESETS), state='readonly')
        combo.pack(side='left')
        combo.bind('<<ComboboxSelected>>', (lambda _event: self._set_point_preset()))
        self.point_scope = tk.StringVar(value='当前地图')
        ttk.Combobox(row, textvariable=self.point_scope, values=('当前地图', '整个世界'), state='readonly').pack(side='left', padx=8)
        self.point_inputs = []
        grid = ttk.Frame(page)
        grid.pack(fill='x')
        for index, value in enumerate(POINT_PRESETS['原版']):
            variable = tk.StringVar(value=str(value))
            self.point_inputs.append(variable)
            ttk.Label(grid, text=f'{index + 1}点').grid(row=0, column=index, padx=4)
            ttk.Entry(grid, textvariable=variable, width=9).grid(row=1, column=index, padx=4, pady=8)
        ttk.Button(page, text='预览概率', command=self._preview_points).pack(anchor='w', pady=8)
        self.point_result = tk.StringVar()
        ttk.Label(page, textvariable=self.point_result, wraplength=900).pack(anchor='w', pady=8)
        ttk.Button(page, text='应用所选范围', command=self._apply_points).pack(anchor='w')
        ttk.Button(page, text='读取当前生效权重', command=(lambda: self._submit('read_point_weights', '读取极品点数权重', scope='scene') if self.point_scope.get() == '当前地图' else self._submit('read_point_weights', '读取极品点数权重', scope='world'))).pack(anchor='w', pady=8)
        self._preview_points()

    def _set_point_preset(self):
        for variable, value in zip(self.point_inputs, POINT_PRESETS[self.point_preset.get()]):
            variable.set(str(value))
        self._preview_points()

    def _weights_value(self):
        weights = [int(variable.get()) for variable in self.point_inputs]
        point_probabilities(weights)
        return weights

    def _preview_points(self):
        try:
            probabilities = point_probabilities(self._weights_value())
            self.point_result.set('；'.join((f'{row['points']}点 {row['probability']:.2%}' for row in probabilities)))
            return
        except ValueError as exc:
            self.point_result.set(str(exc))

    def _apply_points(self):
        try:
            self._submit('set_point_weights', '设置极品点数概率', weights=self._weights_value(), scope='scene' if self.point_scope.get() == '当前地图' else 'world')
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def _recovery(self):
        page = self._tab('备份与诊断')
        row = ttk.Frame(page)
        row.pack(fill='x')
        ttk.Button(row, text='检查运行环境', command=(lambda: self._submit('diagnose', '检查环境'))).pack(side='left')
        ttk.Button(row, text='导出反馈包', command=self._feedback).pack(side='left', padx=8)
        ttk.Button(row, text='读取备份列表', command=(lambda: self._submit('list_backups', '校验备份'))).pack(side='left')
        self.backup_tree = self._tree(page, ('name', 'time', 'files', 'state'), ('备份', '时间', '文件数', '校验状态'))
        ttk.Label(page, text='恢复只处理已落盘文件，需退出游戏。恢复前会另留一份当前文件备份。', wraplength=850).pack(anchor='w', pady=8)
        ttk.Button(page, text='恢复所选备份', command=self._restore).pack(anchor='w')
        self.diagnostic_text = tk.Text(page, height=7, wrap='word', font=('Microsoft YaHei UI', 10), state='disabled')
        self.diagnostic_text.pack(fill='x', pady=12)

    def _native_services(self):
        from native_services_gui import NativeServicesFrame
        page = self._tab('原生服务')
        canvas = tk.Canvas(page, highlightthickness=0)
        scroll = ttk.Scrollbar(page, orient='vertical', command=canvas.yview)
        canvas.configure(yscrollcommand=scroll.set)
        scroll.pack(side='right', fill='y')
        canvas.pack(fill='both', expand=True)
        self.native_services = NativeServicesFrame(canvas, self.app)
        handle = canvas.create_window(0, 0, window=self.native_services, anchor='nw')
        self.native_services.bind('<Configure>', (lambda _event: canvas.configure(scrollregion=canvas.bbox('all'))))
        canvas.bind('<Configure>', (lambda event: canvas.itemconfigure(handle, width=event.width)))

    def _ring_parameters(self):
        host = self._tab('战斗参数')
        canvas = tk.Canvas(host, highlightthickness=0)
        scroll = ttk.Scrollbar(host, orient='vertical', command=canvas.yview)
        canvas.configure(yscrollcommand=scroll.set)
        scroll.pack(side='right', fill='y')
        canvas.pack(fill='both', expand=True)
        page = ttk.Frame(canvas)
        handle = canvas.create_window(0, 0, window=page, anchor='nw')
        page.bind('<Configure>', (lambda _event: canvas.configure(scrollregion=canvas.bbox('all'))))
        canvas.bind('<Configure>', (lambda event: canvas.itemconfigure(handle, width=event.width)))
        self.combat_parameters_canvas = canvas
        ttk.Label(page, text='调整已经开启或已佩戴的戒指特性。保留原版目标抗性；護身、复活需角色能正常受伤才容易观察。', wraplength=850).pack(anchor='w')
        self.ring_variables = {}
        rows = (('paralysis_probability', '麻痹概率（%）', 12, 0, 100), ('paralysis_duration_ms', '麻痹时长（毫秒）', 4000, 100, 60000), ('revive_cooldown_ms', '复活冷却（毫秒）', 600000, 0, 600000), ('shield_cost_percent', '护身耗蓝（原版成本%）', 100, 10, 500))
        for key, label, value, lower, upper in rows:
            row = ttk.Frame(page)
            row.pack(fill='x', pady=10)
            enabled = tk.BooleanVar(value=False)
            number = tk.StringVar(value=str(value))
            self.ring_variables[key] = enabled, number
            ttk.Checkbutton(row, text=label, variable=enabled, width=30).pack(side='left')
            ttk.Entry(row, textvariable=number, width=16).pack(side='left', padx=8)
            ttk.Label(row, text=f'{lower}–{upper}').pack(side='left')
        ttk.Label(page, text='勾选的参数才覆盖原版；未勾选的使用原版规则。护身耗蓝100%表示保持当前职业的原转换成本。', wraplength=850).pack(anchor='w', pady=12)
        bar = ttk.Frame(page)
        bar.pack(fill='x')
        ttk.Button(bar, text='应用戒指参数', command=self._apply_ring_parameters).pack(side='left')
        ttk.Button(bar, text='全部恢复原版参数', command=(lambda: self._submit('set_ring_parameters', '恢复戒指参数', ring_parameters={}))).pack(side='left', padx=8)
        self.ring_status = tk.StringVar(value='连接角色后显示当前参数。')
        ttk.Label(page, textvariable=self.ring_status, wraplength=850).pack(anchor='w', pady=16)
        ttk.Separator(page).pack(fill='x', pady=6)
        ttk.Label(page, text='人物输出伤害系数：0沿用原版；10–10000%（0.1–100倍）。只影响当前人物直接造成的伤害，召唤物保持原版。', wraplength=850).pack(anchor='w')
        row = ttk.Frame(page)
        row.pack(fill='x', pady=8)
        self.damage_percent = tk.StringVar(value='100')
        ttk.Entry(row, textvariable=self.damage_percent, width=12).pack(side='left')
        ttk.Button(row, text='设置人物伤害系数', command=self._set_damage).pack(side='left', padx=8)
        ttk.Button(row, text='恢复原版伤害', command=(lambda: self._submit('set_damage_multiplier', '恢复原版人物伤害', damage_percent=0))).pack(side='left')
        self.damage_status = tk.StringVar(value='当前：未连接')
        ttk.Label(page, textvariable=self.damage_status, wraplength=850).pack(anchor='w')
        self.no_potion_cost = tk.BooleanVar(value=False)
        ttk.Checkbutton(page, text='使用普通恢复药品不减少数量（药效和原版冷却保留）', variable=self.no_potion_cost, command=(lambda: self._submit('set_potion_saving', '设置恢复药品免消耗', enabled=self.no_potion_cost.get()))).pack(anchor='w', pady=8)

    def _set_damage(self):
        try:
            self._submit('set_damage_multiplier', '设置人物伤害系数', damage_percent=int(self.damage_percent.get()))
            return
        except ValueError:
            self.status.set('伤害系数需要填写整数百分比')

    def _online_shop(self):
        page = self._tab('商城管理')
        self.shop_page = page
        page.columnconfigure(0, weight=1)
        page.rowconfigure(2, weight=1)
        hint = ttk.Label(page, text='原版GM线上商城；修改只在本次游戏运行生效。条目参数与单机商店价格是独立设置。', wraplength=760)
        hint.grid(row=0, column=0, sticky='ew')
        page.bind('<Configure>', (lambda event: hint.configure(wraplength=max(300, event.width - 32))))
        bar = ttk.Frame(page)
        bar.grid(row=1, column=0, sticky='ew', pady=8)
        bar.columnconfigure(1, weight=1)
        ttk.Label(bar, text='名称搜索').grid(row=0, column=0)
        self.shop_search = tk.StringVar()
        entry = ttk.Entry(bar, textvariable=self.shop_search, width=10)
        entry.grid(row=0, column=1, sticky='ew', padx=8)
        entry.bind('<KeyRelease>', (lambda _event: self._render_shop_catalog()))
        entry.bind('<Return>', (lambda _event: self._render_shop_catalog()))
        ttk.Button(bar, text='全部', command=self._clear_shop_search).grid(row=0, column=2)
        ttk.Button(bar, text='刷新列表', command=(lambda: self._submit('read_online_shop', '读取商城列表'))).grid(row=0, column=3, padx=(8, 0))
        self.shop_rows = []
        self.shop_catalog_rows = []
        box = ttk.Frame(page)
        box.grid(row=2, column=0, sticky='nsew')
        self.shop_tree = self._tree(box, ('name', 'id', 'value'), ('当前商城物品', '编号', '原版条目参数'))
        self.shop_summary = tk.StringVar(value='连接后读取当前商城。')
        ttk.Label(page, textvariable=self.shop_summary, wraplength=760).grid(row=3, column=0, sticky='w')
        row = ttk.Frame(page)
        row.grid(row=4, column=0, sticky='ew', pady=8)
        row.columnconfigure(1, weight=1)
        ttk.Label(row, text='添加物品').grid(row=0, column=0)
        self.shop_item = tk.StringVar()
        self.shop_picker = ttk.Combobox(row, textvariable=self.shop_item, state='readonly', width=20)
        self.shop_picker.grid(row=0, column=1, sticky='ew', padx=8)
        self.shop_catalog_count = tk.StringVar(value='目录读取中')
        ttk.Label(row, textvariable=self.shop_catalog_count).grid(row=0, column=2)
        controls = ttk.Frame(page)
        controls.grid(row=5, column=0, sticky='ew')
        self.shop_value = tk.StringVar(value='0')
        ttk.Label(controls, text='条目参数').grid(row=0, column=0)
        ttk.Entry(controls, textvariable=self.shop_value, width=8).grid(row=0, column=1, padx=8)
        ttk.Label(controls, text='0–65535').grid(row=0, column=2)
        ttk.Button(controls, text='添加所选物品', command=self._add_shop).grid(row=1, column=0, columnspan=2, sticky='ew', pady=(8, 0))
        ttk.Button(controls, text='删除当前商城所选条目', command=self._remove_shop).grid(row=1, column=2, padx=8, pady=(8, 0))
        footer = ttk.Label(page, text='物品目录自动列出；在本页独立搜索后按名称选择。编号由助手带入，无需手填。已有商城条目不会自动覆盖。', wraplength=760)
        footer.grid(row=6, column=0, sticky='ew', pady=(8, 0))
        page.bind('<Configure>', (lambda event: (hint.configure(wraplength=max(300, event.width - 32)), footer.configure(wraplength=max(300, event.width - 32)))))

    def _clear_shop_search(self):
        self.shop_search.set('')
        self._render_shop_catalog()

    def _render_shop_catalog(self):
        selected_index = self.shop_picker.current()
        previous = self.shop_catalog_rows[selected_index]['id'] if 0 <= selected_index < len(self.shop_catalog_rows) else None
        query = self.shop_search.get().strip().casefold()
        self.shop_catalog_rows = [row for row in self.collection if not query if query in f'{row['name']} {row['id']}'.casefold()]
        self.shop_picker.configure(values=tuple((f'{row['name']} [{row['id']}]' for row in self.shop_catalog_rows)))
        self.shop_catalog_count.set(f'{len(self.shop_catalog_rows)}件可选')
        if self.shop_catalog_rows:
            index = next((index for index, row in enumerate(self.shop_catalog_rows) if row['id'] == previous), 0)
            self.shop_picker.current(index)
            return
        self.shop_item.set('')

    def _add_shop(self):
        try:
            index = self.shop_picker.current()
            if not 0 <= index < len(self.shop_catalog_rows):
                raise ValueError('没有匹配物品，请显示全部或更换搜索内容。')
            self._submit('add_online_shop_item', '添加商城条目', item_id=self.shop_catalog_rows[index]['id'], value=int(self.shop_value.get()))
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def _remove_shop(self):
        try:
            row = self._selected(self.shop_tree, self.shop_rows)
            self._submit('remove_online_shop_item', '删除商城条目', item_id=row['item_id'], expected_value=row['value'])
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def _apply_ring_parameters(self):
        try:
            pass
        except ValueError:
            self.status.set('戒指参数需要填写整数。')
        try:
            values = {key: int(number.get()) for key, (enabled, number) in self.ring_variables.items() if enabled.get()}
            self._submit('set_ring_parameters', '设置戒指参数', ring_parameters=values)
            return
        except ValueError:
            self.status.set('戒指参数需要填写整数。')

    def sync(self, snapshot):
        self.appearance.sync(snapshot)
        if not snapshot.get('connected'):
            self._appearance_read_identity = None
        self.previous_location.configure(state='normal' if snapshot.get('connected') and snapshot.get('gm_enabled') and snapshot.get('previous_location') else 'disabled')
        identity = snapshot.get('actor_identity')
        previous = self.native_services.state.get('actor_identity')
        if snapshot.get('connected'):
            if previous:
                if tuple(previous) != tuple(identity or ()):
                    self.native_services.set_state({})
        values = (snapshot.get('class_boosts') or {}).get('ring_parameters')
        labels = {'paralysis_probability': '麻痹概率%', 'paralysis_duration_ms': '麻痹毫秒', 'revive_cooldown_ms': '复活冷却毫秒', 'shield_cost_percent': '护身耗蓝%'}
        self.ring_status.set('当前读回：' + ('；'.join((f'{labels[key]}：{value}' for key, value in (values or {}).items())) if values else '使用原版参数' if snapshot.get('connected') else '未连接'))
        boosts = snapshot.get('class_boosts') or {}
        self.no_potion_cost.set(boosts.get('no_potion_cost', False))
        percent = boosts.get('damage_percent', 0)
        self.damage_status.set('当前人物伤害：' + (f'{percent}%（{percent / 100:g}倍）；原版单次伤害上限65535。' if percent else '沿用原版' if boosts.get('verified') else '未确认'))
        self.collection_give.configure(state='normal' if snapshot.get('connected') and snapshot.get('gm_enabled') and 'give_item' in snapshot.get('capabilities', []) else 'disabled')

    def _feedback(self):
        path = filedialog.asksaveasfilename(parent=self, title='保存反馈包', initialfile='BackMir反馈_' + datetime.now().strftime('%Y%m%d_%H%M%S') + '.zip', defaultextension='.zip', filetypes=[('反馈包', '*.zip')])
        if path:
            self._submit('feedback', '生成反馈包', path=path)

    def _restore(self):
        try:
            row = self._selected(self.backup_tree, self.backups)
            if row.get('verified') is not True:
                raise ValueError('该备份校验未通过，不能恢复')
            if messagebox.askyesno('恢复备份', '恢复这份备份会替换当前已保存进度。程序会先备份当前文件；请确认游戏已退出。', parent=self):
                self._submit('restore_backup', '恢复备份', name=row['name'])
                return
        except ValueError as exc:
            self.status.set(str(exc))

    def apply_result(self, action, result):
        if not self.winfo_exists():
            return
        if '_ui_error' in result or result.get('_ui_unconfirmed'):
            failed = dict(result)
            failed['message'] = failed.get('message') or ('操作未确认，请重新读取后检查。' if failed.get('_ui_unconfirmed') else '操作失败，请查看日志。')
            if failed.get('snapshot'):
                self.sync(failed['snapshot'])
            if action == 'read_native_features':
                self._appearance_read_identity = None
            self.status.set(failed['message'])
            self.native_services.apply_result(action, failed)
            self.appearance.apply_result(failed)
            return
        if 'plans' in result:
            self.plans = result['plans']
            for tree in self.profile_tree, self.bookmark_tree:
                tree.delete(*tree.get_children())
            for index, row in enumerate(self.plans['profiles']):
                plan = row['plan']
                self.profile_tree.insert('', 'end', iid=str(index), values=(row['name'], ('战士', '法师', '道士', '刺客')[plan['job']] if 'job' in plan else '通用', plan.get('character', ''), '、'.join(({'automation': '挂机', 'boosts': '强化', 'rates': '倍率'}[key] for key in ('automation', 'boosts', 'rates') if key in plan))))
            self._render_bookmarks()
        if 'item_collection' in result:
            self.collection = result['item_collection']
            self.collection_types.configure(values=('全部类型', *sorted({row['typeName'] for row in self.collection if row.get('typeName')})))
        if 'item_collection' in result or 'plans' in result:
            self._render_collection()
            self._render_shop_catalog()
        if 'online_shop' in result:
            self.shop_rows, shop = shop['items'], result['online_shop']
            self.shop_tree.delete(*self.shop_tree.get_children())
            for index, row in enumerate(self.shop_rows):
                self.shop_tree.insert('', 'end', iid=str(index), values=(row['name'], row['item_id'], row['value']))
            self.shop_summary.set(f'当前列表{len(self.shop_rows)}件；游戏运行模式{shop['mode']}。' + ('商城已初始化。' if shop['initialized'] else '商城尚未初始化。'))
        if 'point_weights' in result:
            actual = result['point_weights']
            self.point_result.set('当前读回：' + ('；'.join((f'{i}点={value}' for i, value in enumerate(actual['weights'], 1))) if actual.get('weights') is not None else '当前场景尚未独立设置权重，原版使用世界权重。'))
        stale_content = 'content' in result and result.get('section') != self._section_key()
        if 'content' in result and not stale_content:
            self.content_section = result['section']
            self.content_source_rows = self._content_sources(result['content'])
            self._render_content()
        if 'backups' in result:
            self.backups = result['backups']
            self.backup_tree.delete(*self.backup_tree.get_children())
            for index, row in enumerate(self.backups):
                self.backup_tree.insert('', 'end', iid=str(index), values=(row['name'], row.get('created_at', ''), row.get('files', ''), '通过' if row.get('verified') else row.get('warning', '未通过')))
        if 'report' in result:
            report = result['report']
            lines = [report['conclusion'], f'系统：{report['system']['name']} {report['system']['release']}；助手{report['system']['helper_bits']}位']
            lines += [row['file'] + '：' + ('匹配' if row['matches'] else '缺失或版本不同') for row in report['files']]
            self.diagnostic_text.configure(state='normal')
            self.diagnostic_text.delete('1.0', 'end')
            self.diagnostic_text.insert('1.0', '\n'.join(lines))
            self.diagnostic_text.configure(state='disabled')
        if 'native_features' in result or result.get('action') in self.native_services.state.get('supported', []) or 'after' in result:
            self.native_services.apply_result(action, result)
        self.appearance.apply_result(result)
        if result.get('snapshot'):
            self.sync(result['snapshot'])
        if result.get('message'):
            if not stale_content:
                self.status.set(result['message'])


