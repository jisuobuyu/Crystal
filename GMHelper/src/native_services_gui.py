'''Native services panel. The enclosing app owns dispatch, busy state and logs.'''

from __future__ import annotations
import tkinter as tk
from tkinter import ttk
from native_features import SUPPORTED_ACTIONS

class NativeServicesFrame(ttk.Frame):
    def __init__(self, parent, app):
        super().__init__(parent, padding=12)
        self.state, self.app = {}, app
        self.rows = {}
        self.filter = tk.StringVar()
        self.summary = tk.StringVar(value='读取角色后显示背包、称号及任务次数。')
        ttk.Label(self, textvariable=self.summary, wraplength=780).pack(anchor='w', fill='x')
        bar = ttk.Frame(self)
        bar.pack(fill='x', pady=8)
        ttk.Button(bar, text='重新读取原生服务', command=(lambda: self.run('read_native_features', '读取原生服务'))).pack(side='left')
        ttk.Button(bar, text='重置全部战斗与生活技能', command=(lambda: self.run('reset_skills', '重置全部技能'))).pack(side='left', padx=8)
        ttk.Button(bar, text='背包扩展8格', command=(lambda: self.run('expand_backpack', '扩展8格主背包'))).pack(side='left')
        ttk.Button(bar, text='按原版扩到80格', command=(lambda: self.run('expand_backpack80', '按原版扩到80格'))).pack(side='left', padx=6)
        ttk.Label(self, text='扩包按原版消耗1张667背包扩展凭证，最高80格。技能重置会清空等级和生活经验。', wraplength=780).pack(anchor='w')
        attrs = ttk.LabelFrame(self, text='称号、试炼点及坐骑人物造型', padding=8)
        attrs.pack(fill='x', pady=8)
        self.title = tk.IntVar(value=0)
        self.points = tk.IntVar(value=0)
        self.rider = tk.IntVar(value=0)
        for label, var, maximum, action in ('江湖称号ID', self.title, 15, 'set_title'), ('试炼点数', self.points, 65535, 'set_trial_points'), ('坐骑人物造型ID', self.rider, 27, 'set_rider_appearance'):
            row = ttk.Frame(attrs)
            row.pack(fill='x', pady=3)
            ttk.Label(row, text=label, width=18).pack(side='left')
            ttk.Spinbox(row, from_=0, to=maximum, textvariable=var, width=12).pack(side='left')
            ttk.Button(row, text='设置并读取结果', command=(lambda v=var, a=action, lbl=label: self.run(a, '设置' + lbl, value=v.get()))).pack(side='left', padx=8)
        daily = ttk.Frame(attrs)
        daily.pack(fill='x', pady=3)
        self.daily_kind = tk.StringVar(value='每日任务')
        self.daily_count = tk.IntVar(value=0)
        ttk.Combobox(daily, textvariable=self.daily_kind, values=('每日任务', '试炼任务'), state='readonly', width=16).pack(side='left')
        ttk.Spinbox(daily, from_=0, to=255, textvariable=self.daily_count, width=12).pack(side='left', padx=8)
        ttk.Button(daily, text='设置当前日期次数', command=(lambda: self.run('set_daily_count', '设置任务次数', kind='round' if self.daily_kind.get() == '每日任务' else 'trial', value=self.daily_count.get()))).pack(side='left')
        ttk.Label(attrs, text='造型显示资源以本版游戏为准。任务次数保留当前日期，设置次数不会自动领取或生成奖励。', wraplength=760).pack(anchor='w', pady=4)
        pets = ttk.LabelFrame(self, text='本角色召唤宠物（原版控制，最多15只）', padding=6)
        pets.pack(fill='x', pady=6)
        self.pet_summary = tk.StringVar(value='读取后显示当前地图中本角色的宠物。')
        ttk.Label(pets, textvariable=self.pet_summary, wraplength=760).pack(anchor='w')
        pet_bar = ttk.Frame(pets)
        pet_bar.pack(fill='x', pady=4)
        ttk.Button(pet_bar, text='全部攻击', command=(lambda: self.run('set_pet_mode', '宠物全部攻击', value=2))).pack(side='left')
        ttk.Button(pet_bar, text='全部休息', command=(lambda: self.run('set_pet_mode', '宠物全部休息', value=0))).pack(side='left', padx=6)
        ttk.Button(pet_bar, text='召回角色身边', command=(lambda: self.run('recall_pets', '原版召回宠物'))).pack(side='left')
        ttk.Label(pets, text='召回按原版相邻可通行位置执行；死亡、换图或未跟踪的宠物会拒绝操作。', wraplength=760).pack(anchor='w')
        chest = ttk.LabelFrame(self, text='宝箱指定奖励（1102–1105）', padding=6)
        chest.pack(fill='x', pady=6)
        self.reward = tk.StringVar()
        self.reward_labels, self.reward_quality = {}, tk.IntVar(value=0)
        self.reward_combo = ttk.Combobox(chest, textvariable=self.reward, width=40)
        self.reward_combo.pack(side='left', fill='x', expand=True)
        self.reward.trace_add('write', (lambda *_: self.filter_rewards()))
        ttk.Spinbox(chest, from_=0, to=8, textvariable=self.reward_quality, width=5).pack(side='left', padx=5)
        ttk.Button(chest, text='写入所选宝箱', command=self.set_chest_reward).pack(side='left')
        ttk.Label(self, text='输入名称/ID搜索奖励；品质0–8。修改宝箱本身的预存奖励，仍须原版匹配钥匙开启。', wraplength=780).pack(anchor='w')
        shop = ttk.LabelFrame(self, text='原地原版商店交易', padding=6)
        shop.pack(fill='x', pady=6)
        self.shop = tk.StringVar()
        self.goods = tk.StringVar()
        self.shop_quantity = tk.IntVar(value=1)
        self.shop_labels, self.shop_budget = {}, tk.IntVar(value=10000)
        self.goods_labels = {}
        self.shop_combo = ttk.Combobox(shop, textvariable=self.shop, width=32, state='readonly')
        self.shop_combo.pack(side='left', fill='x', expand=True)
        self.goods_combo = ttk.Combobox(shop, textvariable=self.goods, width=30)
        self.goods_combo.pack(side='left', fill='x', expand=True, padx=4)
        self.shop.trace_add('write', (lambda *_: self.select_shop()))
        self.goods.trace_add('write', (lambda *_: self.filter_goods()))
        controls = ttk.Frame(self)
        controls.pack(fill='x')
        ttk.Label(controls, text='数量').pack(side='left')
        ttk.Spinbox(controls, from_=1, to=99, textvariable=self.shop_quantity, width=5).pack(side='left', padx=4)
        ttk.Label(controls, text='本次金币预算').pack(side='left')
        ttk.Entry(controls, textvariable=self.shop_budget, width=12).pack(side='left', padx=4)
        ttk.Button(controls, text='原价购买并读回', command=self.buy_item).pack(side='left')
        ttk.Button(controls, text='向所选商店出售背包所选物品', command=self.sell_item).pack(side='left', padx=6)
        ttk.Label(self, text='按原版商品、价格、绑定币规则交易；金币不足、没空格或锁定会拒绝。非堆叠商品一次1件。', wraplength=780).pack(anchor='w')
        search = ttk.Frame(self)
        search.pack(fill='x', pady=4)
        ttk.Label(search, text='搜索物品').pack(side='left')
        ttk.Entry(search, textvariable=self.filter).pack(side='left', fill='x', expand=True, padx=8)
        self.filter.trace_add('write', (lambda *_: self.render_items()))
        lists = ttk.Frame(self)
        lists.pack(fill='both', expand=True)
        self.trees = {}
        for source, title in (('inventory', '主背包'), ('storage', '普通仓库（80格）')):
            frame = ttk.LabelFrame(lists, text=title, padding=6)
            frame.pack(side='left', fill='both', expand=True, padx=3)
            tree = ttk.Treeview(frame, columns=('name', 'id', 'count', 'dura', 'locked'), show='headings', selectmode='browse', height=10)
            for name, label, width in (('name', '名称', 150), ('id', 'ID', 60), ('count', '数量', 50), ('dura', '耐久', 80), ('locked', '锁定', 45)):
                tree.heading(name, text=label)
                tree.column(name, width=width, stretch=name == 'name')
            scroll = ttk.Scrollbar(frame, orient='vertical', command=tree.yview)
            tree.configure(yscrollcommand=scroll.set)
            scroll.pack(side='right', fill='y')
            tree.pack(fill='both', expand=True)
            self.trees[source] = tree
            actions = ttk.Frame(frame)
            actions.pack(fill='x', pady=5)
            if source == 'inventory':
                ttk.Button(actions, text='修复所选耐久', command=(lambda: self.selected('inventory', 'repair_bag_item', '修复背包装备'))).pack(side='left')
                ttk.Button(actions, text='存入普通仓库', command=(lambda: self.selected('inventory', 'store_item', '存入普通仓库'))).pack(side='left', padx=4)
                ttk.Button(actions, text='原版使用', command=(lambda: self.selected('inventory', 'use_item', '原版使用物品'))).pack(side='left')
                mounts = ttk.Frame(frame)
                mounts.pack(fill='x', pady=3)
                ttk.Button(mounts, text='骑乘所选坐骑', command=(lambda: self.selected('inventory', 'ride_mount', '骑乘坐骑'))).pack(side='left')
                ttk.Button(mounts, text='原版下马（选择坐骑）', command=(lambda: self.selected('inventory', 'dismount', '原版下马'))).pack(side='left', padx=4)
                ttk.Button(frame, text='用所选钥匙批量开匹配宝箱（最多80个）', command=(lambda: self.selected('inventory', 'open_chests', '批量匹配开箱'))).pack(anchor='w', pady=4)
            else:
                ttk.Button(actions, text='取回主背包', command=(lambda: self.selected('storage', 'fetch_item', '取回主背包'))).pack(side='left')
                ttk.Button(actions, text='修复所选耐久', command=(lambda: self.selected('storage', 'repair_storage_item', '修复仓库装备'))).pack(side='left', padx=4)
            ttk.Button(frame, text='修复本列表全部普通装备', command=(lambda s=source: self.run('repair_all_items', '批量修复普通装备', source=s))).pack(anchor='w', pady=4)
            continue
        self.result = tk.StringVar()
        ttk.Label(self, textvariable=self.result, wraplength=780).pack(anchor='w', pady=6)

    def run(self, action, label, **params):
        if action != 'read_native_features':
            identity = self.state.get('actor_identity')
            current = getattr(self.app, 'snapshot', {}).get('actor_identity')
            if identity and len(identity) == 3:
                if tuple(identity) != tuple(current or ()):
                    self.result.set('原生服务列表属于旧角色或尚未读取，请重新读取后操作。')
                    return
            params['expected_actor_identity'] = list(identity)
        self.app._execute(action, label, **params)

    def select_shop(self):
        self.goods_labels, row = {}, self.shop_labels.get(self.shop.get())
        if row:
            self.goods_labels = {f'{item['name']} [{item['id']}] · {item['price']:,}金币': item for item in row['goods']}
        self.filter_goods()

    def filter_goods(self):
        query = self.goods.get().strip().casefold()
        self.goods_combo.configure(values=tuple((label for label in self.goods_labels if not query or query in label.casefold()))[:300])

    def shop_params(self):
        row = self.shop_labels.get(self.shop.get())
        if row is None:
            raise ValueError('请读取并选择一个原版商店。')
        return {'shop_map_id': row['map_id'], 'shop_handler': row['handler']}

    def buy_item(self):
        try:
            params = self.shop_params()
            value = self.goods.get().strip()
            row = self.goods_labels.get(value)
            if row is None:
                matches = [item for item in self.goods_labels.values() if value == str(item['id']) if value == item['name']]
                if len(matches) != 1:
                    raise ValueError('请搜索并选择该商店的商品。')
                row = matches[0]
        except (ValueError, tk.TclError) as error:
            self.result.set(str(error))
        params.update(item_id=row['id'], quantity=self.shop_quantity.get(), max_cost=self.shop_budget.get())
        self.run('buy_item', '原版商店购买', **params)

    def sell_item(self):
        try:
            params = self.shop_params()
        except ValueError as error:
            self.result.set(str(error))
        if selected:
            selected = self.trees['inventory'].selection()
        row = None
        if row is None:
            self.result.set('请先选择一个主背包物品。')
            return
        self.run('sell_item', '原版商店出售', **params, **{'tag': row['tag'], 'item_id': row['id'], 'expected_item': row['raw_item_snapshot']})

    def filter_rewards(self):
        query = self.reward.get().strip().casefold()
        self.reward_combo.configure(values=tuple((label for label in self.reward_labels if not query or query in label.casefold()))[:300])

    def set_chest_reward(self):
        if selected:
            selected = self.trees['inventory'].selection()
        row = None
        if row is None:
            self.result.set('请先选择一个主背包宝箱。')
            return
        try:
            value = self.reward.get().strip()
            reward_id = self.reward_labels[value] if value in self.reward_labels else int(value)
            quality = self.reward_quality.get()
        except (ValueError, tk.TclError):
            self.result.set('请搜索并选择有效奖励物品，品质须为0–8。')
        else:
            self.run('set_chest_reward', '设置宝箱预存奖励', tag=row['tag'], item_id=row['id'], expected_item=row['raw_item_snapshot'], reward_id=reward_id, quality=quality)

    def selected(self, source, action, label):
        selected = self.trees[source].selection()
        if not selected:
            self.result.set('请先选择一个物品。')
            return
        row = self.rows.get((source, selected[0]))
        if row:
            self.run(action, label, tag=row['tag'], item_id=row['id'], quantity=row['count'], expected_count=row['count'], expected_item=row['raw_item_snapshot'])

    def set_state(self, state):
        self.state = state or {}
        daily = self.state.get('daily_counts', {})
        pets = self.state.get('pets', [])
        self.pet_summary.set(f'当前地图召唤宠物{len(pets)}只：' + '；'.join((f'#{row['id']} HP {row['hp']}/{row['max_hp']} · {'攻击' if row['state'] == 2 else '休息' if row['state'] == 0 else row['state']}' for row in pets)) if self.state.get('pets_verified') else self.state.get('pet_warning') or '尚未核准当前宠物列表。')
        self.summary.set(f'主背包 {self.state.get('bag_capacity', '?')} 格 · 江湖称号 {self.state.get('jianghu_title', '?')} · 试炼点 {self.state.get('trial_points', '?')} · 每日任务 {daily.get('round', {}).get('count', '?')} 次 · 试炼任务 {daily.get('trial', {}).get('count', '?')} 次')
        for var, name in (self.title, 'jianghu_title'), (self.points, 'trial_points'), (self.rider, 'rider_appearance'):
            if name in self.state:
                var.set(self.state[name])
        self.reward_labels = {f'{row.get('name') or row['id']} [{row['id']}]': row['id'] for row in getattr(self.app, 'item_catalog', []) if type(row.get('id')) is int if 1 <= row['id'] if row['id'] <= 65535}
        self.filter_rewards()
        self.shop_labels = {f'{row['name']} · 地图{row['map_id']} [{row['handler']}]': row for row in self.state.get('merchants', [])}
        self.shop_combo.configure(values=tuple(self.shop_labels))
        if self.shop.get() not in self.shop_labels:
            self.shop.set(next(iter(self.shop_labels), ''))
        self.select_shop()
        self.render_items()

    def render_items(self):
        query = self.filter.get().strip().casefold()
        self.rows.clear()
        for source, tree in self.trees.items():
            tree.delete(*tree.get_children())
            for row in self.state.get(source, []):
                if query:
                    if query not in f'{row.get('name', '')} {row['id']}'.casefold():
                        continue
                key = str(row['tag'])
                self.rows[source, key] = row
                detail = f'奖励{row['maximum']}/{row['current']}星' if row['type'] == 10 else f'{row['current']}/{row['maximum']}' if row['maximum'] else '—'
                tree.insert('', 'end', iid=key, values=(row.get('name', ''), row['id'], row['count'], detail, '是' if row['locked'] else ''))

    def apply_result(self, action, result):
        if action not in SUPPORTED_ACTIONS and action != 'read_native_features':
            return
        if '_ui_error' in result:
            self.result.set(result.get('message') or result['_ui_error'] or '原生操作失败，请重新读取后确认。')
            return
        if result.get('confirmed') is False:
            self.result.set(result.get('message') or result.get('warning') or '原生操作未确认，请重新读取后确认。')
            return
        state = result.get('after') or result.get('native_features')
        if state:
            self.set_state(state)
        if result.get('warning'):
            if result.get('message'):
                if result.get('confirmed'):
                    self.result.set('原生操作已执行，读回已确认。')
                    return
        self.result.set('读取完成。')


# WARNING: Decompyle incomplete
