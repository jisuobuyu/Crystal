'''Separate complete equipment workbench; backend owns every game operation.'''

from __future__ import annotations
import tkinter as tk
from tkinter import (ttk, filedialog, simpledialog, messagebox)
from equipment_affixes import schema_for_item
from equipment_workbench import (EquipmentWorkbench, capture_template, load_template, save_template, builtin_template, batch_template_requests, batch_lock_requests, batch_identify_requests, matching_equipment_tags)
from equipment_native import (FIELD_NAMES, POTENTIAL_DEFINITIONS, STOCK_OPERATIONS, TALENT_STONE_RECIPES, validate_item_edit, make_crafting_request, make_talent_stone_request)

def _scrollable_page(notebook, title):
    outer = ttk.Frame(notebook)
    canvas = tk.Canvas(outer, height=190, highlightthickness=0)
    vertical = ttk.Scrollbar(outer, orient='vertical', command=canvas.yview)
    horizontal = ttk.Scrollbar(outer, orient='horizontal', command=canvas.xview)
    canvas.configure(yscrollcommand=vertical.set, xscrollcommand=horizontal.set)
    canvas.grid(row=0, column=0, sticky='nsew')
    vertical.grid(row=0, column=1, sticky='ns')
    horizontal.grid(row=1, column=0, sticky='ew')
    outer.rowconfigure(0, weight=1)
    outer.columnconfigure(0, weight=1)
    inner = ttk.Frame(canvas, padding=10)
    window = canvas.create_window((0, 0), window=inner, anchor='nw')
    inner.bind('<Configure>', (lambda _event: canvas.configure(scrollregion=canvas.bbox('all'))))
    def resize(event):
        canvas.itemconfigure(window, width=max(event.width, inner.winfo_reqwidth()))

    canvas.bind('<Configure>', resize)
    canvas.bind('<MouseWheel>', (lambda event: canvas.yview_scroll(-1, 'units') if event.delta > 0 else canvas.yview_scroll(1, 'units')))
    outer.workbench_inner, outer.workbench_canvas = inner, canvas
    notebook.add(outer, text=title)
    return inner

class EquipmentWorkbenchWindow(tk.Toplevel):
    '''Root integration: construct(app), then accept_result(action, result).

    Read/write actions remain read_equipment and write_equipment_affixes.
    No GUI widget reads memory, sends packets, or bypasses the app worker.
    '''

    def __init__(self, app):
        super().__init__(app)
        self.app = app
        self.workbench = EquipmentWorkbench()
        self.tag = None
        self.stock_inventory = {}
        self.storage_inventory = {}
        self.readback_required = False
        self.definition_rows = []
        self.title('装备完整工作台 · 本人主背包')
        self.geometry('1080x760')
        self.minsize(920, 620)
        self.search = tk.StringVar(self)
        self.status = tk.StringVar(self, '把装备放到主背包后重新读取；修改后重新穿戴以重算人物属性。')
        self.rate = tk.StringVar(self, '100')
        self.dura = tk.StringVar(self, '0')
        self.low = tk.StringVar(self, '1')
        self.high = tk.StringVar(self, '1')
        self.activate = tk.BooleanVar(self, True)
        header = ttk.Frame(self, padding=12)
        header.pack(fill='x')
        ttk.Label(header, text='装备搜索').pack(side='left')
        ttk.Entry(header, textvariable=self.search, width=32).pack(side='left', padx=8)
        ttk.Button(header, text='重新读取装备', command=self.refresh).pack(side='right')
        self.search.trace_add('write', (lambda *_: self.render_items()))
        self.items = ttk.Treeview(self, columns=('name', 'type', 'quality', 'count'), show='headings', height=3)
        for column, title, width in (('name', '装备', 340), ('type', '部位', 90), ('quality', '品质星数', 110), ('count', '词缀 / 激活', 130)):
            self.items.heading(column, text=title)
            self.items.column(column, width=width)
        self.items.pack(fill='x', padx=12)
        self.items.bind('<<TreeviewSelect>>', self.select_item)
        self.affixes = ttk.Treeview(self, columns=('type', 'text', 'tier', 'rate', 'dura'), show='headings', height=3)
        for column, title, width in (('type', '类型', 60), ('text', '原版词缀 / 当前数值', 420), ('tier', '档位', 100), ('rate', '概率%', 90), ('dura', '时长秒', 90)):
            self.affixes.heading(column, text=title)
            self.affixes.column(column, width=width)
        self.affixes.pack(fill='x', padx=12, pady=6)
        self.affixes.bind('<<TreeviewSelect>>', self.select_affix)
        editors = ttk.Notebook(self)
        editors.pack(fill='both', expand=True, padx=12)
        editor = _scrollable_page(editors, '词缀 / 模板')
        ttk.Label(editor, text='词缀').grid(row=0, column=0, sticky='w')
        self.definition = ttk.Combobox(editor, state='readonly', width=48)
        self.definition.grid(row=0, column=1, columnspan=3, sticky='ew', padx=8)
        self.definition.bind('<<ComboboxSelected>>', self.render_tiers)
        ttk.Label(editor, text='档位').grid(row=0, column=4)
        self.tier = ttk.Combobox(editor, state='readonly', width=24)
        self.tier.grid(row=0, column=5, padx=8)
        self.tier.bind('<<ComboboxSelected>>', self.select_tier)
        for column, (label, variable) in enumerate([('下限 / 数值', self.low), ('上限', self.high), ('概率%', self.rate), ('持续秒', self.dura)]):
            ttk.Label(editor, text=label).grid(row=1, column=column * 2, sticky='w', pady=8)
            ttk.Entry(editor, textvariable=variable, width=10).grid(row=1, column=column * 2 + 1, padx=8)
        ttk.Checkbutton(editor, text='应用后激活全部词缀', variable=self.activate).grid(row=2, column=0, columnspan=3, sticky='w')
        ttk.Label(editor, text='Ctrl / Shift 多选装备后，导入模板套用同部位；职业模板按每件合法部位分别生成。', wraplength=980).grid(row=3, column=0, columnspan=8, sticky='w')
        properties = _scrollable_page(editors, '基础 / 品质 / 锁定')
        self.property_name = ttk.Combobox(properties, state='readonly', width=26)
        self.property_name.grid(row=0, column=0, padx=5)
        self.property_value = tk.StringVar(self, '0')
        ttk.Entry(properties, textvariable=self.property_value, width=12).grid(row=0, column=1, padx=5)
        ttk.Button(properties, text='设置这项基础值', command=self.edit_property).grid(row=0, column=2, padx=5)
        self.property_name.bind('<<ComboboxSelected>>', self.select_property)
        self.quality_value = tk.StringVar(self, '0')
        ttk.Label(properties, text='目标品质星数').grid(row=1, column=0, pady=8)
        ttk.Combobox(properties, textvariable=self.quality_value, values=list(range(9)), state='readonly', width=10).grid(row=1, column=1)
        self.random_upgrade = tk.BooleanVar(self, False)
        ttk.Checkbutton(properties, text='按原版随机分配新增极品点', variable=self.random_upgrade).grid(row=1, column=2, columnspan=2, sticky='w')
        ttk.Button(properties, text='应用品质', command=self.edit_quality).grid(row=1, column=4, padx=5)
        ttk.Label(properties, text='未选随机强化：只改变品质星数，保留原基础数值、词缀和其它装备记录。').grid(row=2, column=0, columnspan=5, sticky='w')
        ttk.Button(properties, text='批量锁定所选', command=(lambda: self.batch_lock(True))).grid(row=3, column=0, pady=8)
        ttk.Button(properties, text='批量解锁所选', command=(lambda: self.batch_lock(False))).grid(row=3, column=1, pady=8)
        ttk.Button(properties, text='解除等级 / 职业 / 性别要求', command=(lambda: self.apply_property({'remove_requirements': True}))).grid(row=3, column=2, columnspan=3, padx=5)
        self.lock_rule_types = [None, 2, 3, 4, 5, 6, 7, 9, 14, 15, 16, 17]
        self.lock_rule_type = ttk.Combobox(properties, state='readonly', width=13, values=['所有装备', '衣服', '项链', '手镯', '戒指', '勋章', '头盔', '武器', '鞋子', '腰带', '宝石', '护符'])
        self.lock_rule_type.grid(row=4, column=0, sticky='w')
        self.lock_rule_type.current(0)
        self.lock_rule_quality = tk.StringVar(self, '0')
        self.lock_rule_affixes = tk.StringVar(self, '0')
        ttk.Combobox(properties, textvariable=self.lock_rule_quality, values=list(range(9)), state='readonly', width=5).grid(row=4, column=1, sticky='w')
        ttk.Label(properties, text='星品质以上；词缀 ≥').grid(row=4, column=2, sticky='w')
        ttk.Combobox(properties, textvariable=self.lock_rule_affixes, values=list(range(7)), state='readonly', width=5).grid(row=4, column=3, sticky='w')
        self.lock_rule_potential = tk.BooleanVar(self, False)
        ttk.Checkbutton(properties, text='只选有潜能', variable=self.lock_rule_potential).grid(row=4, column=4, sticky='w')
        ttk.Button(properties, text='按规则预选', command=self.select_lock_rules).grid(row=5, column=0, pady=5)
        ttk.Button(properties, text='锁定符合规则的装备', command=(lambda: self.lock_rules(True))).grid(row=5, column=1, columnspan=2, pady=5)
        ttk.Button(properties, text='解锁符合规则的装备', command=(lambda: self.lock_rules(False))).grid(row=5, column=3, columnspan=2, pady=5)
        ttk.Button(properties, text='当前装备重量设为 0', command=(lambda: self.apply_property({'weight': 0}))).grid(row=6, column=0, columnspan=2, sticky='w')
        ttk.Label(properties, text='改变该件物品真实重量；角色总体承重、背包格数由游戏原版处理。').grid(row=6, column=2, columnspan=3, sticky='w')
        potentials = _scrollable_page(editors, '潜能 / 次数')
        self.potential_definition = ttk.Combobox(potentials, state='readonly', width=44)
        self.potential_definition.grid(row=0, column=0, columnspan=3, sticky='ew', padx=5)
        self.potential_level = tk.StringVar(self, '6')
        self.potential_count = tk.StringVar(self, '0')
        ttk.Label(potentials, text='潜能等级').grid(row=1, column=0, sticky='w')
        ttk.Entry(potentials, textvariable=self.potential_level, width=10).grid(row=1, column=1)
        ttk.Label(potentials, text='已改变次数 0–15').grid(row=1, column=2)
        ttk.Entry(potentials, textvariable=self.potential_count, width=10).grid(row=1, column=3)
        ttk.Button(potentials, text='应用潜能和次数', command=self.edit_potential).grid(row=1, column=4, padx=5)
        self.refine_count = tk.StringVar(self, '0')
        self.refine_limit = tk.StringVar(self, '0')
        ttk.Label(potentials, text='洗炼次数 / 上限').grid(row=2, column=0, sticky='w', pady=8)
        ttk.Entry(potentials, textvariable=self.refine_count, width=10).grid(row=2, column=1)
        ttk.Entry(potentials, textvariable=self.refine_limit, width=10).grid(row=2, column=2)
        ttk.Button(potentials, text='应用洗炼次数', command=self.edit_refine).grid(row=2, column=4, padx=5)
        ttk.Label(potentials, text='潜能与六条装备词缀相互独立；只允许当前原版配置中适用该部位和等级的属性。').grid(row=3, column=0, columnspan=5, sticky='w')
        transfer = _scrollable_page(editors, '转移 / 复制')
        self.transfer_target = ttk.Combobox(transfer, state='readonly', width=48)
        self.transfer_target.grid(row=0, column=1, padx=8)
        ttk.Label(transfer, text='接收装备').grid(row=0, column=0)
        self.transfer_count = tk.StringVar(self, '1')
        ttk.Combobox(transfer, textvariable=self.transfer_count, values=[1, 2, 3], state='readonly', width=8).grid(row=0, column=2)
        ttk.Button(transfer, text='GM 转移老鉴定属性', command=self.transfer).grid(row=0, column=3, padx=8)
        ttk.Label(transfer, text='源需已完全鉴定，目标需无老鉴定属性且为同款装备；成功后源老属性清空、目标需重新鉴定。六条新词缀可用模板复制。').grid(row=1, column=0, columnspan=4, sticky='w', pady=8)
        ttk.Button(transfer, text='生成一件独立复制品', command=self.clone).grid(row=2, column=0, columnspan=2, sticky='w')
        stock = _scrollable_page(editors, '分解 / 合成')
        self.stock_operation = ttk.Combobox(stock, state='readonly', width=32, values=[d['label'] for d in STOCK_OPERATIONS.values()])
        self.stock_operation.grid(row=0, column=0, sticky='w')
        self.stock_operation.current(0)
        ttk.Button(stock, text='读取背包和原版品阶', command=self.refresh_stock).grid(row=0, column=1, padx=8)
        ttk.Button(stock, text='对所选物品执行一次', command=self.execute_stock).grid(row=0, column=2, padx=8)
        self.stock_items = ttk.Treeview(stock, columns=('name', 'count', 'grade', 'locked'), show='headings', height=4)
        for column, title, width in (('name', '装备 / 材料（可多选）', 420), ('count', '数量', 80), ('grade', '原版品阶', 100), ('locked', '锁定', 60)):
            self.stock_items.heading(column, text=title)
            self.stock_items.column(column, width=width)
        self.stock_items.grid(row=1, column=0, columnspan=3, sticky='ew', pady=6)
        ttk.Label(stock, text='按游戏原版资格、金币、材料、熟练度和随机规则结算；消耗及产物不能撤销。原版拒绝时先重新读取，不自动重试。', wraplength=980).grid(row=2, column=0, columnspan=3, sticky='w')
        self.stock_recipe = ttk.Combobox(stock, state='readonly', width=48)
        self.stock_recipe.grid(row=3, column=0, columnspan=2, sticky='w', pady=5)
        ttk.Label(stock, text='手工制作：选配方，按原版背包顺序取料').grid(row=3, column=2, sticky='w')
        self.talent_recipe = ttk.Combobox(stock, state='readonly', width=56, values=[f'{r['input_name']} ×5 → {r['output_name']} ×1 · 金币{r['money']:,}' for r in TALENT_STONE_RECIPES])
        self.talent_recipe.grid(row=4, column=0, columnspan=2, sticky='w', pady=5)
        self.talent_recipe.current(0)
        ttk.Button(stock, text='按所选天赋石配方合成', command=self.execute_talent).grid(row=4, column=2, sticky='w')
        self.stock_iterations = tk.StringVar(self, '1')
        ttk.Label(stock, text='天赋石配方执行次数 1–99').grid(row=5, column=0, sticky='w')
        ttk.Spinbox(stock, textvariable=self.stock_iterations, from_=1, to=99, width=8).grid(row=5, column=1, sticky='w')
        ttk.Label(stock, text='每次重新取料、扣原版费用并回读，首个未确认即停止。').grid(row=5, column=2, sticky='w')
        storage = _scrollable_page(editors, '背包 / 仓库')
        self.storage_search = tk.StringVar(self, '')
        ttk.Entry(storage, textvariable=self.storage_search, width=24).grid(row=0, column=0, padx=5)
        self.storage_source = ttk.Combobox(storage, state='readonly', width=16, values=['全部', '主背包', '普通仓库', '原版第二仓库', '扩展仓库'])
        self.storage_source.grid(row=0, column=1, padx=5)
        self.storage_source.current(0)
        self.storage_type = ttk.Combobox(storage, state='readonly', width=13, values=['全部物品', '装备', '技能书', '材料', '药 / 消耗品'])
        self.storage_type.grid(row=0, column=2, padx=5)
        self.storage_type.current(0)
        self.storage_sort = ttk.Combobox(storage, state='readonly', width=13, values=['原版位置', '名称排序', '类别排序', '数量排序'])
        self.storage_sort.grid(row=0, column=3, padx=5)
        self.storage_sort.current(0)
        ttk.Button(storage, text='读取所有仓库', command=self.refresh_storage).grid(row=0, column=4, padx=5)
        self.storage_items = ttk.Treeview(storage, columns=('source', 'name', 'type', 'count', 'position'), show='headings', height=4)
        for col, title, width in (('source', '所在仓库', 130), ('name', '物品名称', 390), ('type', '类别ID', 80), ('count', '数量', 70), ('position', '原版位置', 100)):
            self.storage_items.heading(col, text=title)
            self.storage_items.column(col, width=width)
        self.storage_items.grid(row=1, column=0, columnspan=5, sticky='ew', pady=5)
        ttk.Button(storage, text='存入已解锁扩展仓库', command=(lambda: self.transfer_storage('store_expanded'))).grid(row=2, column=0, columnspan=2, sticky='w')
        ttk.Button(storage, text='从扩展仓库取到主背包', command=(lambda: self.transfer_storage('fetch_expanded'))).grid(row=2, column=2, columnspan=3, sticky='w')
        ttk.Button(storage, text='修理扩展仓库所选装备', command=(lambda: self.transfer_storage('repair_expanded'))).grid(row=4, column=0, columnspan=3, sticky='w')
        ttk.Label(storage, text='排序只整理此处显示；原版格子不移动。存取逐件执行，保留完整属性，遵守原版容量与存取资格。', wraplength=980).grid(row=3, column=0, columnspan=5, sticky='w', pady=5)
        self.storage_search.trace_add('write', (lambda *_: self.render_storage()))
        for widget in self.storage_source, self.storage_type, self.storage_sort:
            widget.bind('<<ComboboxSelected>>', (lambda *_: self.render_storage()))
        buttons = ttk.Frame(self, padding=12)
        buttons.pack(fill='x')
        for index, (label, command) in enumerate([('新增词缀', self.add), ('修改选中', self.edit), ('替换选中', self.replace), ('删除选中', self.delete), ('导出模板', self.export_template), ('导入套用所选', self.import_template), ('职业模板套用所选', self.class_template), ('原版鉴定一次', self.identify), ('批量鉴定每件一次', self.batch_identify), ('撤销最近修改', self.undo)]):
            ttk.Button(buttons, text=label, command=command).grid(row=index // 5, column=index % 5, sticky='ew', padx=3, pady=3)
        for column in range(5):
            buttons.columnconfigure(column, weight=1)
        self.diff_text = tk.StringVar(self, '本次连接已确认修改的前后差异会显示在这里。')
        ttk.Label(self, textvariable=self.diff_text, wraplength=1020, padding=(12, 0, 12, 8)).pack(fill='x')
        ttk.Label(self, textvariable=self.status, wraplength=1020, padding=(12, 0, 12, 12)).pack(fill='x')
        equipment = getattr(app, 'affix_equipment', None)
        if equipment:
            self.set_equipment(equipment)
        self.refresh()

    def authorize_request(self, request):
        if self.readback_required:
            raise ValueError('上次装备操作未确认，请重新读取装备后继续修改')
        identity = self.workbench.equipment.get('actor_identity')
        current = getattr(self.app, 'snapshot', {}).get('actor_identity')
        if isinstance(identity, (list, tuple)) and len(identity) == 3:
            if not any((type(value) is not int for value in identity)):
                if tuple(identity) != tuple(current or ()):
                    raise ValueError('装备列表属于旧角色或旧连接，请重新读取')
        return {**request, 'expected_actor_identity': list(identity)}

    def refresh(self):
        self.app._execute('read_equipment', '读取装备完整工作台')

    def accept_result(self, action, result):
        if action in ('read_equipment', 'write_equipment_affixes', 'write_equipment_affixes_batch', 'edit_equipment_properties', 'batch_lock_equipment', 'identify_equipment', 'identify_equipment_batch', 'undo_equipment', 'transfer_identification', 'clone_equipment', 'read_equipment_inventory', 'equipment_stock_operation', 'equipment_stock_batch', 'read_all_storage', 'equipment_storage_transfer', 'repair_expanded_equipment'):
            if isinstance(result, dict):
                if '_ui_error' in result:
                    if not result.get('_ui_rejected'):
                        if action in ('read_equipment', 'write_equipment_affixes', 'write_equipment_affixes_batch', 'edit_equipment_properties', 'batch_lock_equipment', 'identify_equipment', 'identify_equipment_batch', 'undo_equipment', 'transfer_identification', 'clone_equipment'):
                            self.readback_required = True
                    message = result.get('message') or result['_ui_error'] or '装备操作失败，请重新读取后确认。'
                    if self.readback_required:
                        message += ' 已保留上次读取内容；请重新读取装备或对应背包/仓库后确认。'
                    self.status.set(message)
                    return
                if result.get('confirmed') is False:
                    self.readback_required = True
                    self.status.set(result.get('message') or result.get('warning') or '装备操作未确认，请重新读取后确认。')
                    return
                if result.get('storage_inventory'):
                    self.set_storage_inventory(result['storage_inventory'])
                inventory = result.get('equipment_inventory') or result.get('inventory')
                if inventory:
                    self.set_stock_inventory(inventory)
                if result.get('equipment'):
                    self.set_equipment(result['equipment'])
                if result.get('message'):
                    self.status.set(result['message'])
                if result.get('diff'):
                    diff = result['diff']
                    changes = [f'{d['field']}：{d['before']} → {d['after']}' for d in diff.get('properties', [])]
                    if diff.get('affixes_changed'):
                        changes.append(f'词缀记录：{len(diff.get('before_records', []))} → {len(diff.get('after_records', []))}')
                    self.diff_text.set('已确认修改：' + '；'.join(changes))

    def set_equipment(self, equipment):
        try:
            self.workbench.update(equipment)
            self.readback_required = False
            self.render_items()
            return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))

    def render_items(self):
        self.items.delete(*self.items.get_children())
        query = self.search.get().strip().casefold()
        for row in self.workbench.equipment.get('items', []):
            if query and query not in str(row.get('name', '')).casefold():
                if query not in str(row.get('id')):
                    continue
            self.items.insert('', 'end', iid=str(row['tag']), values=(row['name'], row['item_type'], row['quality'], f'{row['stars']} / {row['active_count']}'))
        if self.tag is not None and self.items.exists(str(self.tag)):
            self.items.selection_set(str(self.tag))
            self.render_affixes()
            return
        self.tag = None
        self.affixes.delete(*self.affixes.get_children())

    def select_item(self, _event=None):
        selected = self.items.selection()
        self.tag = int(selected[0]) if selected else None
        self.render_affixes()

    def render_affixes(self):
        self.affixes.delete(*self.affixes.get_children())
        if self.tag is None:
            return
        row = self.workbench.selected(self.tag)
        slots = {r['value'] >> 16: r['value'] & 65535 for r in row['records'] if 2 <= r['key'] if r['key'] <= 7 if r['value']}
        for effect in row['affixes']:
            self.affixes.insert('', 'end', iid=str(effect['type']), values=(effect['type'], effect['text'], slots.get(effect['definition_id'], '?'), effect['rate'], effect['dura']))
        self.definition_rows = schema_for_item(row['item_type'])
        self.definition.configure(values=[f'{d['name']} [{d['id']}]' for d in self.definition_rows])
        if self.definition_rows:
            self.definition.current(0)
            self.render_tiers()
        self.base_field_names = row.get('properties', {}).get('allowed_base_fields', [])
        labels = {'max_dc': '攻击上限', 'max_mc': '魔法上限', 'max_sc': '道术上限', 'max_ac': '防御上限', 'max_mac': '魔防上限', 'lucky': '幸运', 'accuracy': '准确', 'agility': '敏捷', 'weight': '物品重量'}
        self.property_name.configure(values=[labels.get(name, name) for name in self.base_field_names])
        if self.base_field_names:
            self.property_name.current(0)
            self.select_property()
        self.quality_value.set(str(row.get('properties', {}).get('quality', row['quality'])))
        properties = row.get('properties', {})
        self.potential_definitions = [d for d in POTENTIAL_DEFINITIONS if row['item_type'] in d['types']]
        self.potential_definition.configure(values=['清除潜能属性'] + [f'{d['name']} · 等级 {d['level']} [{d['id']}]' for d in self.potential_definitions])
        indexes = [i + 1 for i, d in enumerate(self.potential_definitions) if d['id'] == properties.get('potential_id')]
        self.potential_definition.current(indexes[0] if indexes else 0)
        self.potential_level.set(str(properties.get('potential_level') or 6))
        self.potential_count.set(str(properties.get('potential_change_count', 0)))
        self.refine_count.set(str(properties.get('refine_count', 0)))
        self.refine_limit.set(str(properties.get('refine_limit', 0)))
        self.transfer_targets = [r for r in self.workbench.equipment.get('items', []) if r['tag'] != row['tag'] if r['item_id'] == row['item_id']]
        self.transfer_target.configure(values=[f'{r['name']} · 标识 {r['tag']}' for r in self.transfer_targets])
        if self.transfer_targets:
            self.transfer_target.current(0)
        self.status.set(row.get('warning') or f'{row['name']}：品质 {row['quality']} 星，词缀 {row['stars']} / 6；概率和时长只影响本身使用这些字段的词缀。')

    def render_tiers(self, _event=None):
        index = self.definition.current()
        if not 0 <= index < len(self.definition_rows):
            return
        definition = self.definition_rows[index]
        self.tier.configure(values=[f'{b['name']} {b['low']}–{b['high']} [{b['index']}]' for b in definition['bounds']])
        self.tier.current(len(definition['bounds']) - 1)
        self.rate.set(str(definition['rate']))
        self.select_tier()

    def select_tier(self, _event=None):
        index = self.definition.current()
        tier = self.tier.current()
        if 0 <= index < len(self.definition_rows):
            if tier < 0:
                return
        bound = self.definition_rows[index]['bounds'][tier]
        self.low.set(str(bound['low']))
        self.high.set(str(bound['high']))
        self.dura.set(str(bound['dura']))

    def selected_type(self):
        selected = self.affixes.selection()
        if not selected:
            raise ValueError('请先选中需要修改、替换或删除的词缀')
        return int(selected[0])

    def select_affix(self, _event=None):
        if self.tag is None or not self.affixes.selection():
            return
        key = self.selected_type()
        row = self.workbench.selected(self.tag)
        effect = next((r for r in row['affixes'] if r['type'] == key))
        index = next((i for i, d in enumerate(self.definition_rows) if d['id'] == effect['definition_id']), None)
        if index is None:
            return
        self.definition.current(index)
        self.render_tiers()
        slot = next((r for r in row['records'] if 2 <= r['key'] <= 7 if r['value'] >> 16 == effect['definition_id']), None)
        if slot:
            tier_index = slot['value'] & 65535
            for i, bound in enumerate(self.definition_rows[index]['bounds']):
                if bound['index'] == tier_index:
                    self.tier.current(i)
        self.low.set(str(effect['low']))
        self.high.set(str(effect['high']))
        self.rate.set(str(effect['rate']))
        self.dura.set(str(effect['dura']))

    def spec(self):
        index, tier_index = self.definition.current(), self.tier.current()
        if 0 <= index < len(self.definition_rows):
            if tier_index < 0:
                raise ValueError('请选择词缀和合法档位')
        definition = self.definition_rows[index]
        tier = definition['bounds'][tier_index]
        spec = {'definition_id': definition['id'], 'tier_index': tier['index'], 'rate': int(self.rate.get()), 'dura': int(self.dura.get())}
        if definition['range']:
            spec.update(low=int(self.low.get()), high=int(self.high.get()))
            return spec
        spec['value'] = int(self.low.get())
        return spec

    def apply(self, **changes):
        try:
            if self.tag is None:
                raise ValueError('请先选择本人主背包中的装备')
            request = self.workbench.request(self.tag, activate_all=self.activate.get(), **changes)
            preview = self.workbench.preview(request)
            self.status.set(f'{preview['name']}：词缀 {preview['before_count']} → {preview['after_count']}，正在提交并等待服务端完整读回。')
            self.app._execute('write_equipment_affixes', '应用完整装备词缀', request=self.authorize_request(request))
            return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))

    def add(self):
        try:
            self.apply(additions=[self.spec()])
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def edit(self):
        try:
            spec = self.spec()
            spec.pop('definition_id')
            self.apply(edits=[{'type': self.selected_type(), **spec}])
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def replace(self):
        try:
            self.apply(replacements=[{'type': self.selected_type(), **self.spec()}])
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def delete(self):
        try:
            self.apply(deletions=[self.selected_type()])
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def export_template(self):
        try:
            row = self.workbench.selected(self.tag)
            name = simpledialog.askstring('模板名称', '输入模板名称', initialvalue=row['name'], parent=self)
            if not name:
                return
            path = filedialog.asksaveasfilename(parent=self, title='导出装备词缀模板', defaultextension='.json', filetypes=[('词缀模板', '*.json')])
            if path:
                save_template(path, capture_template(row, name))
                self.status.set('模板已导出；模板只包含合法词缀定义和数值，没有进程地址或角色身份。')
                return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))

    def import_template(self):
        path = filedialog.askopenfilename(parent=self, title='导入装备词缀模板', filetypes=[('词缀模板', '*.json')])
        if not path:
            return
        try:
            template = load_template(path)
            self.apply_template(template)
            return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))

    def apply_template(self, template):
        tags = [int(tag) for tag in self.items.selection()]
        if len(tags) > 1:
            requests = batch_template_requests(self.workbench.equipment, tags, template=template)
            requests = [self.authorize_request(request) for request in requests]
            self.status.set(f'已预检查{len(requests)}件同部位装备，逐件应用模板 {template['name']}，首个未确认时停止。')
            self.app._execute('write_equipment_affixes_batch', '批量应用装备词缀模板', requests=requests)
            return
        request = self.workbench.template_request(self.tag, template)
        preview = self.workbench.preview(request)
        self.status.set(f'正在应用模板 {template['name']}：词缀 {preview['before_count']} → {preview['after_count']}。')
        self.app._execute('write_equipment_affixes', '应用装备词缀模板', request=self.authorize_request(request))

    def class_template(self):
        try:
            row = self.workbench.selected(self.tag)
            player = getattr(self.app, 'snapshot', {}).get('player', {})
            job = player.get('job', player.get('profession', 0))
            if type(job) is not int:
                job = 0
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))
        try:
            tags = [int(tag) for tag in self.items.selection()]
            if len(tags) > 1:
                requests = batch_template_requests(self.workbench.equipment, tags, job=job)
                requests = [self.authorize_request(request) for request in requests]
                self.status.set(f'已按各自部位预检查{len(requests)}件装备，逐件套用当前职业合法词缀模板。')
                self.app._execute('write_equipment_affixes_batch', '批量应用职业装备词缀模板', requests=requests)
                return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))
        self.apply_template(builtin_template(row['item_type'], job))

    def select_property(self, _event=None):
        if self.tag is None:
            return
        index = self.property_name.current()
        if 0 <= index < len(self.base_field_names):
            row = self.workbench.selected(self.tag)
            self.property_value.set(str(row.get('properties', {}).get(self.base_field_names[index], 0)))

    def apply_property(self, changes, upgrade_mode='preserve'):
        try:
            row = self.workbench.selected(self.tag)
            request = {'tag': row['tag'], 'expected_item': row['selector']['raw_item_snapshot'], 'changes': changes, 'upgrade_mode': upgrade_mode}
            if upgrade_mode == 'preserve':
                validate_item_edit(request, self.workbench.equipment)
            self.app._execute('edit_equipment_properties', '修改装备基础属性', request=self.authorize_request(request))
            return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))

    def edit_property(self):
        try:
            index = self.property_name.current()
            if not 0 <= index < len(self.base_field_names):
                raise ValueError('这个部位没有已核准的基础属性')
            self.apply_property({self.base_field_names[index]: int(self.property_value.get())})
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def edit_quality(self):
        try:
            self.apply_property({'quality': int(self.quality_value.get())}, 'original_random' if self.random_upgrade.get() else 'preserve')
            return
        except ValueError as exc:
            self.status.set(str(exc))

    def batch_lock(self, locked):
        try:
            pass
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))
        try:
            tags = [int(tag) for tag in self.items.selection()]
            requests = batch_lock_requests(self.workbench.equipment, tags, locked)
            self.app._execute('batch_lock_equipment', '批量设置装备锁定', requests=requests)
            return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))

    def rule_tags(self):
        index = self.lock_rule_type.current()
        if not 0 <= index < len(self.lock_rule_types):
            raise ValueError('请选择装备锁定部位规则')
        kind = self.lock_rule_types[index]
        return matching_equipment_tags(self.workbench.equipment, {'item_types': [kind] if kind is not None else [], 'min_quality': int(self.lock_rule_quality.get()), 'min_affixes': int(self.lock_rule_affixes.get()), 'has_potential': True if self.lock_rule_potential.get() else None, 'name_query': self.search.get().strip()})

    def select_lock_rules(self):
        try:
            tags = self.rule_tags()
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))
        try:
            self.items.selection_set(*[str(tag) for tag in tags])
            self.select_item()
            self.status.set(f'当前已确认装备中有 {len(tags)} 件符合规则；搜索文字也会参与筛选。')
            return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))

    def lock_rules(self, locked):
        try:
            self.authorize_request({})
            tags = self.rule_tags()
            if not tags:
                raise ValueError('当前已确认装备中没有符合规则的装备')
            requests = batch_lock_requests(self.workbench.equipment, tags, locked)
            self.app._execute('batch_lock_equipment', '按规则批量锁定装备', requests=requests)
            return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))

    def identify(self):
        try:
            row = self.workbench.selected(self.tag)
            request = {'tag': row['tag'], 'expected_item': row['selector']['raw_item_snapshot'], 'expected_context': row['expected_context']}
            from equipment_native import validate_identify
            validate_identify(request, self.workbench.equipment)
            self.app._execute('identify_equipment', '按原版费用鉴定一次', request=self.authorize_request(request))
            return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))

    def batch_identify(self):
        try:
            self.authorize_request({})
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))
        try:
            requests = batch_identify_requests(self.workbench.equipment, [int(tag) for tag in self.items.selection()])
            self.app._execute('identify_equipment_batch', '按原版费用逐件鉴定所选装备', requests=requests)
            return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))

    def undo(self):
        try:
            identity = self.authorize_request({})['expected_actor_identity']
            self.app._execute('undo_equipment', '撤销最近一次已确认装备修改', expected_actor_identity=identity)
            return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))

    def edit_potential(self):
        try:
            index = self.potential_definition.current()
            if index < 0:
                raise ValueError('请选择潜能属性')
            identity = None if index == 0 else self.potential_definitions[index - 1]['id']
            self.apply_property({'potential_id': identity, 'potential_level': int(self.potential_level.get()), 'potential_change_count': int(self.potential_count.get())})
            return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))

    def edit_refine(self):
        try:
            self.apply_property({'refine_count': int(self.refine_count.get()), 'refine_limit': int(self.refine_limit.get())})
            return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))

    def transfer(self):
        try:
            source = self.workbench.selected(self.tag)
            index = self.transfer_target.current()
            if not 0 <= index < len(self.transfer_targets):
                raise ValueError('请选择同款接收装备')
            target = self.transfer_targets[index]
            request = {'source_tag': source['tag'], 'target_tag': target['tag'], 'source_item': source['selector']['raw_item_snapshot'], 'target_item': target['selector']['raw_item_snapshot'], 'count': int(self.transfer_count.get())}
            from equipment_native import validate_transfer
            validate_transfer(request, self.workbench.equipment)
            self.app._execute('transfer_identification', 'GM 转移原版老鉴定属性', request=self.authorize_request(request))
            return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))

    def clone(self):
        try:
            row = self.workbench.selected(self.tag)
            request = {'source_tag': row['tag'], 'expected_item': row['selector']['raw_item_snapshot'], 'expected_context': row['expected_context']}
            self.app._execute('clone_equipment', '生成独立装备复制品', request=self.authorize_request(request))
            return
        except (ValueError, OSError) as exc:
            self.status.set(str(exc))

    def refresh_stock(self):
        self.app._execute('read_equipment_inventory', '读取原版装备事务背包')

    def set_stock_inventory(self, inventory):
        if not isinstance(inventory, dict) or inventory.get('verified') is not True:
            self.status.set('装备事务背包读取尚未确认')
            return
        self.stock_inventory = inventory
        self.stock_recipes = inventory.get('crafting', [])
        from content_catalog import selected_record
        labels = []
        for recipe in self.stock_recipes:
            try:
                name = selected_record('crafting', recipe['id'])['name']
            except (ValueError, KeyError):
                name = '原版配方'
            labels.append(f'{name} [{recipe['id']}] · 技能{recipe['level']}级 · 金币{recipe['money']}')
        self.stock_recipe.configure(values=labels)
        if labels:
            self.stock_recipe.current(0)
        self.stock_items.delete(*self.stock_items.get_children())
        for row in inventory.get('items', []):
            self.stock_items.insert('', 'end', iid=str(row['tag']), values=(row['name'], row['count'], row.get('template_grade', '?'), '是' if row['locked'] else '否'))

    def execute_stock(self):
        try:
            index = self.stock_operation.current()
            operations = list(STOCK_OPERATIONS)
            if not 0 <= index < len(operations):
                raise ValueError('请选择原版装备事务')
            identity = self.stock_inventory.get('actor_identity')
            current = getattr(self.app, 'snapshot', {}).get('actor_identity')
            if identity and len(identity) == 3:
                if tuple(identity) != tuple(current or ()):
                    raise ValueError('装备事务列表属于旧角色或旧连接，请重新读取')
            if operations[index] == 'craft':
                chosen = self.stock_recipe.current()
                if not 0 <= chosen < len(self.stock_recipes):
                    raise ValueError('请先读取并选择当前原版手工制作配方')
                request = make_crafting_request(self.stock_inventory, self.stock_recipes[chosen]['id'])
                request['expected_actor_identity'] = list(identity)
                self.app._execute('equipment_stock_operation', '原版手工装备制作', request=request)
                return
            if operations[index] == 'talent_stone':
                self.execute_talent()
                return
        except (ValueError, OSError, KeyError) as exc:
            self.status.set(str(exc))
        try:
            tags = [int(tag) for tag in self.stock_items.selection()]
        except (ValueError, OSError, KeyError) as exc:
            self.status.set(str(exc))
        try:
            rows = {r['tag']: r for r in self.stock_inventory.get('items', [])}
            definition = STOCK_OPERATIONS[operations[index]]
            if not definition['min'] <= len(tags) <= definition['max']:
                raise ValueError(f'该事务需选择 {definition['min']}–{definition['max']} 件不同物品')
            if any((rows[tag]['locked'] for tag in tags)):
                raise ValueError('锁定物品不能消耗，请先解锁')
        except (ValueError, OSError, KeyError) as exc:
            self.status.set(str(exc))
        try:
            request = {'operation': operations[index], 'tags': tags, 'snapshots': [rows[tag]['raw_item_snapshot'] for tag in tags], 'expected_actor_identity': list(identity)}
            self.app._execute('equipment_stock_operation', '执行一次' + definition['label'], request=request)
            return
            chosen
            tag = index
        except (ValueError, OSError, KeyError) as exc:
            self.status.set(str(exc))

    def execute_stock_recipe(self, request, label):
        count = int(self.stock_iterations.get())
        if not 1 <= count <= 99:
            raise ValueError('配方执行次数应为1–99')
        if count == 1:
            self.app._execute('equipment_stock_operation', label, request=request)
            return
        self.app._execute('equipment_stock_batch', '批量' + label, request=request, count=count)

    def execute_talent(self):
        try:
            identity = self.stock_inventory.get('actor_identity')
            current = getattr(self.app, 'snapshot', {}).get('actor_identity')
            if identity and len(identity) == 3:
                if tuple(identity) != tuple(current or ()):
                    raise ValueError('天赋石背包列表属于旧角色或旧连接，请重新读取')
            index = self.talent_recipe.current()
            if not 0 <= index < len(TALENT_STONE_RECIPES):
                raise ValueError('请选择原版匠人天赋石配方')
            request = make_talent_stone_request(self.stock_inventory, TALENT_STONE_RECIPES[index]['id'])
            request['expected_actor_identity'] = list(identity)
            self.execute_stock_recipe(request, '原版匠人天赋石合成')
            return
        except (ValueError, OSError, KeyError) as exc:
            self.status.set(str(exc))

    def refresh_storage(self):
        self.app._execute('read_all_storage', '读取主背包和原版全部仓库')

    def set_storage_inventory(self, inventory):
        if not isinstance(inventory, dict) or inventory.get('verified') is not True:
            self.status.set('全部仓库尚未核准')
            return
        self.storage_inventory = inventory
        self.render_storage()

    def render_storage(self):
        self.storage_items.delete(*self.storage_items.get_children())
        if not self.storage_inventory:
            return
        query = self.storage_search.get().strip().casefold()
        source_index = self.storage_source.current()
        source_ids = [None, 'bag', 'ordinary', 'secondary', 'expanded']
        wanted_source = source_ids[source_index] if 0 <= source_index < len(source_ids) else None
        kind_filter = self.storage_type.current()
        rows = []
        equipment_types = (2, 3, 4, 5, 6, 7, 9, 14, 15, 16, 17)
        for container in self.storage_inventory.get('containers', []):
            if wanted_source:
                if container['id'] != wanted_source:
                    continue
            for row in container['items']:
                if kind_filter == 1 and row['type'] not in equipment_types:
                    pass
                else:
                    if kind_filter in (2, 3, 4):
                        if row['type'] != {2: 1, 3: 10, 4: 11}[kind_filter]:
                            continue
                    rows.append({**row, 'container_label': container['label']})
        mode = self.storage_sort.current()
        if mode == 1:
            rows.sort(key=(lambda r: (r['name'].casefold(), r['source'], r['index'])))
        elif mode == 2:
            rows.sort(key=(lambda r: (r['type'], r['name'].casefold(), r['index'])))
        elif mode == 3:
            rows.sort(key=(lambda r: (-r['count'], r['name'].casefold(), r['index'])))
        for row in rows:
            self.storage_items.insert('', 'end', iid=str(row['tag']), values=(row['container_label'], row['name'], row['type'], row['count'], row['index'] + 1))

    def transfer_storage(self, operation):
        try:
            repair = operation == 'repair_expanded'
            if repair:
                operation = 'fetch_expanded'
            identity = self.storage_inventory.get('actor_identity')
            current = getattr(self.app, 'snapshot', {}).get('actor_identity')
            if identity and len(identity) == 3:
                if tuple(identity) != tuple(current or ()):
                    raise ValueError('仓库列表属于旧角色或旧连接，请重新读取')
            tags = self.storage_items.selection()
            if len(tags) != 1:
                raise ValueError('请选择一件物品，逐件确认原版存取')
            row = next((r for c in self.storage_inventory['containers'] for r in c['items'] if r['tag'] == int(tags[0])))
            request = {'operation': operation, 'tag': row['tag'], 'raw_item_snapshot': row['raw_item_snapshot']}
            from equipment_native import validate_storage_transfer
            validate_storage_transfer(request, self.storage_inventory)
            if repair and row['type'] not in (2, 3, 4, 5, 6, 7, 9, 14, 15, 16, 17):
                raise ValueError('修理需要扩展仓库中的装备')
            request['expected_actor_identity'] = list(identity)
            self.app._execute('repair_expanded_equipment' if repair else 'equipment_storage_transfer', '原版扩展仓库装备取回修理并存回' if repair else '原版扩展仓库存取', request=request)
            return
        except (ValueError, OSError, KeyError, StopIteration) as exc:
            self.status.set(str(exc))


