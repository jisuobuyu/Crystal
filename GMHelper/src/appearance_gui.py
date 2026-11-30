'''Original current-game rider artwork previews, using Tk PNG support only.'''

import tkinter as tk
from tkinter import ttk
from appearance_data import DATA

class AppearanceFrame(ttk.Frame):
    def __init__(self, parent, app):
        super().__init__(parent, padding=12)
        self.app = app
        self.pending = False
        self.actor_identity = None
        self.current_appearance = None
        ttk.Label(self, text='本版28种坐骑人物造型，预览直接取自原游戏资源的第一帧。只更换人物造型；实际坐骑种类由游戏另行记录。', wraplength=850).pack(anchor='w')
        row = ttk.Frame(self)
        row.pack(fill='both', expand=True, pady=12)
        self.tree = ttk.Treeview(row, columns=('name',), show='headings', height=18, selectmode='browse')
        self.tree.heading('name', text='原版造型')
        self.tree.column('name', width=260)
        scroll = ttk.Scrollbar(row, orient='vertical', command=self.tree.yview)
        self.tree.configure(yscrollcommand=scroll.set)
        self.tree.pack(side='left', fill='y')
        scroll.pack(side='left', fill='y')
        for item in DATA:
            self.tree.insert('', 'end', iid=str(item['id']), values=(item['name'],))
        self.tree.bind('<<TreeviewSelect>>', self.preview)
        preview = ttk.Frame(row, padding=20)
        preview.pack(side='left', fill='both', expand=True)
        self.canvas = tk.Canvas(preview, background='#24352e', highlightthickness=0, height=340)
        self.canvas.pack(fill='both', expand=True)
        self.detail = tk.StringVar(value='选择造型查看原版人物图像。')
        ttk.Label(preview, textvariable=self.detail, wraplength=450).pack(anchor='w', pady=10)
        self.apply = ttk.Button(preview, text='设置所选人物造型', command=self.set_appearance)
        self.apply.pack(anchor='w')
        self.status = tk.StringVar(value='连接后读取当前造型。')
        ttk.Label(self, textvariable=self.status, wraplength=850).pack(anchor='w')
        self.image = None
        self.tree.selection_set('0')
        self.sync(getattr(app, 'snapshot', {}) or {})

    def preview(self, _event=None):
        selected = self.tree.selection()
        if not selected:
            return
        item = DATA[int(selected[0])]
        self.image = tk.PhotoImage(data=item['png']).zoom(3, 3)
        self.canvas.delete('all')
        self.canvas.create_image(max(200, self.canvas.winfo_width() // 2), 160, image=self.image)
        self.detail.set(f'{item['name']} · 原版 {item['width']}×{item['height']} · {item['frames']} 帧；显示第一帧静态预览。')

    def set_appearance(self):
        if getattr(self.app, 'busy', False) is True or getattr(self.app, 'closing', False) is True:
            self.status.set('助手正在执行另一项操作，请等待完成后再设置造型。')
            self.sync(getattr(self.app, 'snapshot', {}) or {})
            return False
        selected = self.tree.selection()
        if not selected:
            self.status.set('请先选择一种人物造型。')
            return False
        self.pending = True
        self.status.set('正在设置所选人物造型，等待原版读回确认。')
        accepted = self.app._execute('set_rider_appearance', '设置坐骑人物造型', value=int(selected[0]))
        if accepted is False:
            self.pending = False
            message = getattr(self.app, 'status', None)
            self.status.set(message.get() if message is not None else '设置未提交，请等待当前操作完成或重新连接。')
        self.sync(getattr(self.app, 'snapshot', {}) or {})
        return accepted

    def sync(self, snapshot):
        identity = snapshot.get('actor_identity')
        identity = tuple(identity) if isinstance(identity, (list, tuple)) and len(identity) == 3 else None
        if snapshot.get('connected'):
            if self.actor_identity is not None and self.actor_identity != identity:
                pass
        self.actor_identity = None
        self.current_appearance = None
        self.pending = False
        self.status.set('当前角色造型尚未读取；进入此页后读取原生状态。')
        enabled = snapshot.get('connected') and snapshot.get('gm_enabled') and 'set_rider_appearance' in snapshot.get('capabilities', []) and getattr(self.app, 'busy', False) is not True and getattr(self.app, 'closing', False) is not True and not self.pending
        self.apply.configure(state='normal' if enabled else 'disabled')

    def apply_result(self, result):
        action = result.get('_ui_action') or result.get('action')
        if action and action not in ('read_native_features', 'set_rider_appearance'):
            return
        if '_ui_error' in result:
            if not result.get('_ui_rejected'):
                self.pending = False
            self.status.set(result.get('message') or result['_ui_error'] or '造型操作失败，请重新读取原生状态。')
            self.sync(result.get('snapshot') or getattr(self.app, 'snapshot', {}) or {})
            return
        if result.get('confirmed') is False:
            self.pending = False
            self.status.set(result.get('message') or result.get('warning') or '造型设置未确认，请重新读取原生状态。')
            self.sync(result.get('snapshot') or getattr(self.app, 'snapshot', {}) or {})
            return
        if action == 'set_rider_appearance':
            self.pending = False
        state = result.get('after') or result.get('native_features') or {}
        snapshot = result.get('snapshot') or getattr(self.app, 'snapshot', {}) or {}
        actual = snapshot.get('actor_identity')
        binding = state.get('actor_identity')
        if binding is not None:
            if tuple(binding) != tuple(actual or ()):
                self.status.set('造型读回属于旧角色，请重新读取当前角色原生状态。')
                self.sync(snapshot)
                return
        if type(state.get('rider_appearance')) is int:
            self.current_appearance = state['rider_appearance']
            self.actor_identity = tuple(actual) if isinstance(actual, (list, tuple)) else None
            self.status.set('当前原版读回造型：' + str(self.current_appearance))
        elif result.get('message'):
            self.status.set(result['message'])
        self.sync(snapshot)


