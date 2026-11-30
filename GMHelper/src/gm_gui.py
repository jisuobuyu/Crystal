'''BackMir 3.11.01 local GM desktop panel.

The panel advertises only operations reported by the backend. All game access
runs on a single worker thread; Tk is updated only by the main thread.
'''

from __future__ import annotations
import argparse
import copy
import json
import logging
import queue
import sys
import threading
import time
from datetime import datetime
from pathlib import Path
import tkinter as tk
from tkinter import ttk
from typing import Any, Callable
from gm_backend import BackMirGM, GMError
from class_boosts import ATTACK_INTERVAL_MIN_MS, ATTACK_INTERVAL_MAX_MS
from game_world import TYPE_NAMES, EQUIPMENT_TYPES
from equipment_affixes import MAX_STARS as MAX_AFFIX_SLOTS, validate_edit as validate_affix_edit
from item_list_picker import (ItemListPicker, append_catalog_names, opposing_matches, readable_name)
from final_tools_gui import ToolsWindow
QUALITY_NAMES = ('普通', '良品', '精致', '无暇', '完美', '卓越', '登峰', '传说', '史诗')
STAR_NAMES = tuple((f'{stars}星（{name}）' for stars, name in enumerate(QUALITY_NAMES)))
MONSTER_KINDS = ('普通', '精英（1–2随机词条）', '首领（3–4随机词条）')
RING_BOOST_KEYS = ('ring_paralysis', 'ring_shield', 'ring_revive', 'ring_teleport', 'normal_damage')
CLASS_OPTION_KEYS = *RING_BOOST_KEYS, 'normal_aggro'

def find_game_root(explicit: str | None=None) -> Path:
    if explicit:
        return Path(explicit).expanduser().resolve()
    origin = Path(sys.executable).resolve().parent if getattr(sys, 'frozen', False) else Path(__file__).resolve().parent
    for candidate in origin, *origin.parents:
        if not (candidate / 'Bin').is_dir():
            continue
        if not (candidate / 'conf').is_dir():
            continue
        return candidate
    return origin.parent

class CatalogPicker(ttk.Frame):
    '''Searchable catalog with explicit ID entry when catalog data is absent.'''

    def __init__(self, parent: tk.Misc, title: str, *, numeric: bool=True):
        super().__init__(parent)
        self.numeric = numeric
        self.entries = []
        self.labels = {}
        self.value = tk.StringVar()
        self.columnconfigure(1, weight=1)
        ttk.Label(self, text=title, width=8).grid(row=0, column=0, sticky='w', padx=(0, 8))
        self.combo = ttk.Combobox(self, textvariable=self.value, width=40, height=14)
        self.combo.grid(row=0, column=1, sticky='ew')
        self.combo.bind('<KeyRelease>', self._filter)
        self.hint = ttk.Label(self, text='连接后读取名称目录；也可直接输入 ID。', style='Muted.TLabel')
        self.hint.grid(row=1, column=1, sticky='w', pady=(5, 0))

    def set_catalog(self, entries: list[dict[str, Any]]) -> None:
        new_entries = list(entries or [])
        if new_entries == self.entries:
            return
        self.entries = new_entries
        self.labels = {f'{row.get('name') or row['id']}  [{row['id']}]': row['id'] for row in self.entries if 'id' in row}
        self.combo.configure(values=tuple(self.labels))
        self.hint.configure(text=f'已读取 {len(self.labels):,} 项；输入名称或 ID 搜索后选择。' if self.labels else '名称目录暂不可用，可输入游戏内部 ID。')

    def _filter(self, event: tk.Event) -> None:
        if event.keysym in ('Up', 'Down', 'Left', 'Right', 'Return', 'Escape', 'Tab'):
            return
        query = self.value.get().strip().casefold()
        if query in (label.casefold() for label in self.labels):
            values = tuple(self.labels)
        else:
            values = tuple((label for label in self.labels if query in label.casefold()))
        self.combo.configure(values=values[:300])

    def selected_id(self) -> int | str:
        value = self.value.get().strip()
        if not value:
            raise ValueError('请先选择名称，或输入游戏内部 ID。')
        if value in self.labels:
            return self._id_value(self.labels[value])
        matches = [row['id'] for row in self.entries if str(row.get('name', '')) == value]
        if len(matches) == 1:
            return self._id_value(matches[0])
        matches = [row['id'] for row in self.entries if str(row['id']) == value]
        if len(matches) == 1:
            return self._id_value(matches[0])
        return self._id_value(value)

    def _id_value(self, value: Any) -> int | str:
        if self.numeric:
            try:
                number = int(str(value), 0) if str(value).lower().startswith('0x') else int(value)
            except ValueError as exc:
                raise ValueError('请从下拉列表选择完整名称，或输入数字 ID。') from exc
            if number < 0:
                raise ValueError('ID 不能为负数。')
            return number
        return value

    def selected_entry(self) -> dict[str, Any]:
        try:
            selected = self.selected_id()
        except ValueError:
            return {}
        return next((row for row in self.entries if str(row.get('id')) == str(selected)), {})


class GMPanel(tk.Tk):
    def __init__(self, game_root: Path):
        super().__init__()
        self.game_root = game_root
        self.title('BackMir · 本地 GM 助手')
        self.geometry('840x760')
        self.minsize(760, 660)
        self.configure(background='#f3f5f8')
        self.backend = None
        self.snapshot = {}
        self.capabilities = set()
        self.busy = False
        self.closing = False
        self.last_auto_error = ''
        self.jobs = queue.Queue()
        self.results = queue.Queue()
        self.capability_widgets = {}
        self.capability_sections = []
        self.action_buttons = []
        self.pages = []
        self.scrollers = {}
        self.catalog_pickers = []
        self.variables = {}
        self.automation_variables = {}
        self.automation_texts = {}
        self.automation_type_variables = {}
        self.combat_skill_rows = []
        self.combat_skill_labels = {'普通攻击 [0]': 0}
        self.item_catalog = []
        self.affix_window = None
        self.affix_equipment = {}
        self.affix_selected_tag = None
        self.affix_definition_labels = {}
        self.affix_actor_identity = None
        self.affix_readback_required = False
        self.catalog_selection_buttons = {}
        self.automation_loading = False
        self.automation_config_loaded = False
        self.automation_preview_key = None
        self.automation_preview_rows = None
        self.automation_last_state = None
        self.automation_status = tk.StringVar(value='未启动；先预览筛选结果，再启动挂机。')
        self.automation_stats = tk.StringVar(value='拾取 0 · 确认击杀 0 · 跳过 0 · 背包空位 —')
        self.status = tk.StringVar(value='先启动游戏并进入角色，再点击「连接游戏」。')
        self.connection_status = tk.StringVar(value='未连接')
        self.player_title = tk.StringVar(value='等待连接角色')
        self.player_details = tk.StringVar(value='连接后显示等级、经验、金币和生命魔法。')
        self.rate_status = {'set_exp_rate': tk.StringVar(value='当前生效：未知（未连接）'), 'set_drop_rate': tk.StringVar(value='当前生效：未知（未连接）')}
        self.class_boost_variables = {key: tk.BooleanVar(value=False) for key in ('no_durability', 'warrior_fire', 'no_mana', 'no_skill_cooldown', *CLASS_OPTION_KEYS)}
        self.class_boost_status = tk.StringVar(value='当前生效：未知（未连接）')
        self.class_ring_status = tk.StringVar(value='戒指特性当前：未知（未连接）')
        self.class_aggro_status = tk.StringVar(value='当前引怪：未知')
        self.class_boost_stats = tk.StringVar(value='连接后显示原生触发统计。')
        self.class_boost_hint = tk.StringVar(value='连接后显示当前职业的强化说明。')
        self.class_attack_status = tk.StringVar(value='普攻当前：未知（未连接）')
        self.class_attack_draft = tk.StringVar(value='0：沿用原版间隔')
        self.auto_refresh = tk.BooleanVar(value=True)
        self.topmost = tk.BooleanVar(value=False)
        self._setup_logging()
        self._setup_style()
        self._build_ui()
        self.bind_all('<MouseWheel>', self._scroll_page, add=True)
        self._sync_controls()
        self.protocol('WM_DELETE_WINDOW', self._close)
        threading.Thread(target=self._worker, name='BackMirGMWorker', daemon=True).start()
        self.after(80, self._drain_results)
        self.after(3000, self._auto_tick)

    def _setup_logging(self) -> None:
        self.logger = logging.getLogger('backmir_gm_ui')
        self.logger.setLevel(logging.INFO)
        if not self.logger.handlers:
            try:
                log_dir = self.game_root / 'assist'
                log_dir.mkdir(exist_ok=True)
                handler = logging.FileHandler(log_dir / 'gm_helper.log', encoding='utf-8')
                handler.setFormatter(logging.Formatter('%(asctime)s %(levelname)s %(message)s'))
                self.logger.addHandler(handler)
                return
            except OSError:
                self.logger.addHandler(logging.NullHandler())

    def _setup_style(self) -> None:
        style = ttk.Style(self)
        if 'clam' in style.theme_names():
            style.theme_use('clam')
        self.option_add('*Font', ('Microsoft YaHei UI', 10))
        style.configure('.', font=('Microsoft YaHei UI', 10), background='#f3f5f8', foreground='#233044')
        style.configure('TFrame', background='#f3f5f8')
        style.configure('TLabel', background='#f3f5f8')
        style.configure('Muted.TLabel', foreground='#65758a', font=('Microsoft YaHei UI', 9))
        style.configure('Heading.TLabel', font=('Microsoft YaHei UI', 19, 'bold'))
        style.configure('Player.TLabel', font=('Microsoft YaHei UI', 12, 'bold'))
        style.configure('TButton', padding=(12, 7))
        style.configure('Primary.TButton', background='#2563eb', foreground='white')
        style.map('Primary.TButton', background=[('disabled', '#d7deea'), ('active', '#1d4ed8')], foreground=[('disabled', '#7e8a9c')])
        style.configure('TLabelframe', background='#f3f5f8', padding=12)
        style.configure('TLabelframe.Label', font=('Microsoft YaHei UI', 10, 'bold'))
        style.configure('TNotebook', background='#f3f5f8', borderwidth=0)
        style.configure('TNotebook.Tab', padding=(18, 8))
        style.configure('TEntry', fieldbackground='white', padding=5)
        style.configure('TCombobox', padding=4, fieldbackground='white')

    def _build_ui(self) -> None:
        self.columnconfigure(0, weight=1)
        self.rowconfigure(2, weight=1)
        header = ttk.Frame(self, padding=(22, 18, 22, 12))
        header.grid(row=0, column=0, sticky='ew')
        header.columnconfigure(0, weight=1)
        ttk.Label(header, text='BackMir 本地 GM', style='Heading.TLabel').grid(row=0, column=0, sticky='w')
        ttk.Label(header, textvariable=self.connection_status, style='Muted.TLabel').grid(row=1, column=0, sticky='w', pady=(5, 0))
        actions = ttk.Frame(header)
        actions.grid(row=0, column=1, rowspan=2, sticky='e')
        self.connect_button = ttk.Button(actions, text='连接游戏', command=self._connect, style='Primary.TButton')
        self.connect_button.grid(row=0, column=0, padx=4)
        self.enable_button = ttk.Button(actions, text='开启 GM', command=self._toggle_gm)
        self.enable_button.grid(row=0, column=1, padx=4)
        self.refresh_button = ttk.Button(actions, text='刷新', command=(lambda: self._refresh(False)))
        self.refresh_button.grid(row=0, column=2, padx=(4, 0))
        card = ttk.LabelFrame(self, text='当前角色', padding=(16, 10))
        card.grid(row=1, column=0, sticky='ew', padx=22, pady=(0, 12))
        ttk.Label(card, textvariable=self.player_title, style='Player.TLabel').pack(anchor='w')
        ttk.Label(card, textvariable=self.player_details, justify='left', wraplength=750).pack(anchor='w', pady=(6, 0))
        self.notebook = ttk.Notebook(self)
        self.notebook.grid(row=2, column=0, sticky='nsew', padx=22)
        home = self._page('开始', '')
        self.home_intro_label = ttk.Label(home, text='1. 启动游戏，进入要修改的角色。\n2. 点击「连接游戏」，查看识别到的角色。\n3. 点击「备份存档」，再「开启 GM」使用功能。', justify='left', font=('Microsoft YaHei UI', 12), wraplength=700)
        self.home_intro_label.pack(anchor='w', pady=(8, 16))
        self.support_label = ttk.Label(home, text='连接后会显示当前版本实际支持的能力。', style='Muted.TLabel', wraplength=700, justify='left')
        self.support_label.pack(anchor='w', pady=(0, 12))
        self.backup_button = ttk.Button(home, text='备份存档', command=(lambda: self._execute('backup', '备份存档')))
        self.backup_button.pack(anchor='w')
        self.action_buttons.append((self.backup_button, 'backup', False))
        self.home_directory_label = ttk.Label(home, text=f'游戏目录：{self.game_root}\n日志：assist\\gm_helper.log', style='Muted.TLabel', wraplength=700, justify='left')
        self.home_directory_label.pack(anchor='w', pady=(20, 0))
        home.bind('<Configure>', self._wrap_home_labels, add=True)
        self._build_character()
        self._build_items()
        self._build_skills()
        self._build_world()
        self._build_automation()
        self._build_extra()
        self._build_advanced()
        footer = ttk.Frame(self, padding=(22, 10, 22, 16))
        footer.grid(row=3, column=0, sticky='ew')
        footer.columnconfigure(0, weight=1)
        self.progress = ttk.Progressbar(footer, mode='indeterminate', length=110)
        self.progress.grid(row=0, column=1, sticky='e')
        ttk.Label(footer, textvariable=self.status, wraplength=640).grid(row=0, column=0, sticky='w', padx=(0, 10))
        options = ttk.Frame(footer)
        options.grid(row=1, column=0, columnspan=2, sticky='w', pady=(9, 7))
        ttk.Checkbutton(options, text='自动刷新角色', variable=self.auto_refresh).pack(side='left')
        ttk.Checkbutton(options, text='窗口置顶', variable=self.topmost, command=(lambda: self.attributes('-topmost', self.topmost.get()))).pack(side='left', padx=(18, 0))
        ttk.Button(options, text='显示日志', command=self._toggle_log).pack(side='left', padx=(18, 0))
        tools = ttk.Frame(footer)
        tools.grid(row=2, column=0, columnspan=2, sticky='w', pady=(0, 8))
        ttk.Button(tools, text='功能中心', command=self._open_tools).pack(side='left')
        ttk.Button(tools, text='完整装备编辑', command=self._open_equipment_workbench).pack(side='left', padx=(10, 0))
        ttk.Button(tools, text='高级挂机规则', command=self._open_automation_options).pack(side='left', padx=(10, 0))
        ttk.Button(tools, text='怪物波次 / 挑战房', command=self._open_monster_tools).pack(side='left', padx=(10, 0))
        self.log_frame = ttk.Frame(footer)
        self.log_frame.grid(row=3, column=0, columnspan=2, sticky='ew')
        self.log_frame.columnconfigure(0, weight=1)
        self.log_box = tk.Text(self.log_frame, height=5, wrap='word', relief='flat', background='white', foreground='#42516a', state='disabled', font=('Microsoft YaHei UI', 9))
        self.log_box.grid(row=0, column=0, sticky='ew')
        scroll = ttk.Scrollbar(self.log_frame, orient='vertical', command=self.log_box.yview)
        scroll.grid(row=0, column=1, sticky='ns')
        self.log_box.configure(yscrollcommand=scroll.set)
        self.log_frame.grid_remove()

    def _open_tools(self) -> None:
        window = getattr(self, 'tools_window', None)
        if window is not None and window.winfo_exists():
            window.deiconify()
            window.lift()
            return
        self.tools_window = ToolsWindow(self)

    def _open_equipment_workbench(self) -> None:
        from equipment_gui import EquipmentWorkbenchWindow
        window = getattr(self, 'equipment_workbench_window', None)
        if window is not None and window.winfo_exists():
            window.deiconify()
            window.lift()
            return
        self.equipment_workbench_window = EquipmentWorkbenchWindow(self)

    def _open_automation_options(self) -> None:
        from automation_gui import AutomationOptionsWindow
        window = getattr(self, 'automation_options_window', None)
        if window is not None and window.winfo_exists():
            window.deiconify()
            window.lift()
            return
        self.automation_options_window = AutomationOptionsWindow(self)

    def _open_monster_tools(self) -> None:
        from monster_tools_gui import MonsterToolsWindow
        window = getattr(self, 'monster_tools_window', None)
        if window is not None and window.winfo_exists():
            window.deiconify()
            window.lift()
            return
        self.monster_tools_window = MonsterToolsWindow(self)

    def _page(self, title: str, capabilities: str) -> ttk.Frame:
        container = ttk.Frame(self.notebook)
        container.columnconfigure(0, weight=1)
        container.rowconfigure(0, weight=1)
        canvas = tk.Canvas(container, background='#f3f5f8', highlightthickness=0, borderwidth=0, width=650, height=300)
        canvas.grid(row=0, column=0, sticky='nsew')
        scrollbar = ttk.Scrollbar(container, orient='vertical', command=canvas.yview)
        scrollbar.grid(row=0, column=1, sticky='ns')
        canvas.configure(yscrollcommand=scrollbar.set)
        page = ttk.Frame(canvas, padding=18)
        window_id = canvas.create_window((0, 0), window=page, anchor='nw')
        page.bind('<Configure>', (lambda event: canvas.configure(scrollregion=canvas.bbox('all'))))
        canvas.bind('<Configure>', (lambda event: canvas.itemconfigure(window_id, width=event.width)))
        page.columnconfigure(0, weight=1)
        self.pages.append((title, container, capabilities))
        self.scrollers[str(page)] = canvas
        return page

    def _wrap_home_labels(self, event: tk.Event) -> None:
        width = max(1, event.width - 36)
        for label in self.home_intro_label, self.support_label, self.home_directory_label:
            if int(label.cget('wraplength')) != width:
                label.configure(wraplength=width)

    def _scroll_page(self, event: tk.Event) -> None:
        widget = self.winfo_containing(event.x_root, event.y_root)
        while widget is not None:
            canvas = self.scrollers.get(str(widget))
            if canvas is not None:
                if canvas.yview() != (0.0, 1.0):
                    canvas.yview_scroll(-int(event.delta / 120), 'units')
                return
            parent_name = widget.winfo_parent()
            widget = self.nametowidget(parent_name) if parent_name else None

    def _section(self, parent: ttk.Frame, title: str, action: str, row: int) -> ttk.LabelFrame:
        section = ttk.LabelFrame(parent, text=title, padding=12)
        section.grid(row=row, column=0, sticky='ew', pady=(0, 12))
        section.columnconfigure(0, weight=1)
        self.capability_sections.append((action, section))
        return section

    def _button(self, parent: tk.Misc, text: str, action: str, params: Callable[[], dict] | None=None, *, gm: bool=True) -> ttk.Button:
        button = ttk.Button(parent, text=text, command=(lambda: self._form_action(action, text, params)))
        self.action_buttons.append((button, action, gm))
        return button

    def _integer_entry(self, parent: tk.Misc, label: str, key: str, default: str, row: int=0, width: int=13) -> ttk.Frame:
        frame = ttk.Frame(parent)
        frame.grid(row=row, column=0, sticky='ew', pady=(0, 5))
        ttk.Label(frame, text=label, width=10).pack(side='left', padx=(0, 8))
        variable = tk.StringVar(value=default)
        self.variables[key] = variable
        ttk.Entry(frame, textvariable=variable, width=width).pack(side='left')
        return frame

    def _number(self, key: str, *, minimum: int=0, maximum: int | None=None, label: str='数值') -> int:
        try:
            value = int(str(self.variables[key].get()).strip())
        except (ValueError, tk.TclError) as exc:
            raise ValueError(f'{label}需要填写整数。') from exc
        if not value < minimum:
            if maximum is not None and value > maximum:
                pass
        bounds = f'{minimum} 至 {maximum}' if maximum is not None else f'不小于 {minimum}'
        raise ValueError(f'{label}应为 {bounds}。')
        return value

    def _picker(self, section: ttk.Frame, key: str, title: str, row: int=0, *, numeric: bool=True) -> CatalogPicker:
        picker = CatalogPicker(section, title, numeric=numeric)
        picker.grid(row=row, column=0, sticky='ew', pady=(0, 10))
        self.catalog_pickers.append((key, picker))
        return picker

    def _build_character(self) -> None:
        page = self._page('角色', 'set_level add_exp add_gold heal invincible set_exp_rate set_drop_rate set_normal_aggro')
        sec = self._section(page, 'GM 引怪设置', 'set_normal_aggro', 0)
        self.normal_aggro_section = sec
        row = ttk.Frame(sec)
        row.grid(row=0, column=0, sticky='ew')
        self.class_normal_aggro_check = ttk.Checkbutton(row, text='正常引怪（关闭 GM 免索敌）', variable=self.class_boost_variables['normal_aggro'])
        self.class_normal_aggro_check.pack(side='left')
        self.normal_aggro_apply_button = self._button(row, '应用引怪设置', 'set_normal_aggro', (lambda: {'enabled': bool(self.class_boost_variables['normal_aggro'].get())}))
        self.normal_aggro_apply_button.pack(side='right')
        ttk.Label(sec, textvariable=self.class_aggro_status).grid(row=1, column=0, sticky='w', pady=(8, 0))
        ttk.Label(sec, text='勾选后点击应用；取消勾选后应用可恢复 GM 免索敌。引怪与正常受伤独立，只开引怪可保留 GM 原免伤。保留原版范围、隐身和怪物 AI，触龙神仍按原条件出土。应用时保留其他强化和运行中的挂机；关闭全部强化、GM、助手或重连后需重新设置。', style='Muted.TLabel', wraplength=650, justify='left').grid(row=2, column=0, sticky='w', pady=(8, 0))
        sec = self._section(page, '设置等级', 'set_level', 1)
        row = self._integer_entry(sec, '目标等级', 'level', '40')
        ttk.Label(row, text='1–85', style='Muted.TLabel').pack(side='left', padx=12)
        self._button(row, '设置等级', 'set_level', (lambda: {'level': self._number('level', minimum=1, maximum=85, label='等级')})).pack(side='right')
        sec = self._section(page, '增加经验', 'add_exp', 2)
        row = self._integer_entry(sec, '增加经验', 'exp', '100000')
        self._button(row, '增加经验', 'add_exp', (lambda: {'amount': self._number('exp', minimum=1, maximum=100000000, label='经验')})).pack(side='right')
        sec = self._section(page, '增加金币', 'add_gold', 3)
        row = self._integer_entry(sec, '增加数量', 'gold', '100000')
        currency = ttk.Combobox(row, values=('普通金币', '绑定金币'), state='readonly', width=10)
        currency.current(0)
        currency.pack(side='left', padx=10)
        self._button(row, '增加金币', 'add_gold', (lambda: {'amount': self._number('gold', minimum=1, maximum=150000000, label='金币'), 'money_type': (4, 5)[currency.current()]})).pack(side='right')
        sec = self._section(page, '恢复生命和魔法', 'heal', 4)
        self._button(sec, '恢复满状态', 'heal').grid(row=0, column=0, sticky='w')
        sec = self._section(page, '无敌', 'invincible', 5)
        row = ttk.Frame(sec)
        row.grid(row=0, column=0, sticky='ew')
        self._button(row, '开启无敌', 'invincible', (lambda: {'enabled': True})).pack(side='left')
        self._button(row, '关闭无敌', 'invincible', (lambda: {'enabled': False})).pack(side='left', padx=10)
        sec = self._section(page, '杀怪经验倍率', 'set_exp_rate', 6)
        row = self._integer_entry(sec, '目标倍率', 'exp_rate', '1')
        ttk.Label(row, text='1–100 倍', style='Muted.TLabel').pack(side='left', padx=12)
        self._button(row, '设置杀怪经验倍率', 'set_exp_rate', (lambda: {'multiplier': self._number('exp_rate', minimum=1, maximum=100, label='杀怪经验倍率')})).pack(side='right')
        ttk.Label(sec, textvariable=self.rate_status['set_exp_rate'], wraplength=650).grid(row=1, column=0, sticky='w', pady=(8, 0))
        ttk.Label(sec, text='在礼花等原有杀怪经验加成之后再乘；任务奖励和 GM 手动加经验不受影响。只作用于当前角色和本次助手连接，关闭 GM、关闭助手、断开或重启后恢复 1 倍，需要重新设置。', style='Muted.TLabel', wraplength=650, justify='left').grid(row=2, column=0, sticky='w', pady=(8, 0))
        sec = self._section(page, '怪物掉落概率倍率', 'set_drop_rate', 7)
        row = self._integer_entry(sec, '目标倍率', 'drop_rate', '1')
        ttk.Label(row, text='1–10 倍', style='Muted.TLabel').pack(side='left', padx=12)
        self._button(row, '设置怪物掉落概率倍率', 'set_drop_rate', (lambda: {'multiplier': self._number('drop_rate', minimum=1, maximum=10, label='怪物掉落概率倍率')})).pack(side='right')
        ttk.Label(sec, textvariable=self.rate_status['set_drop_rate'], wraplength=650).grid(row=1, column=0, sticky='w', pady=(8, 0))
        ttk.Label(sec, text='提高怪物掉落概率，不改变品质，也不保证每只怪爆出相应倍数的物品件数。只作用于当前角色和本次助手连接，关闭 GM、关闭助手、断开或重启后恢复 1 倍，需要重新设置。', style='Muted.TLabel', wraplength=650, justify='left').grid(row=2, column=0, sticky='w', pady=(8, 0))

    def _build_items(self) -> None:
        page = self._page('装备 / 物品', 'repair_equipment open_service expand_warehouse give_item set_material_grade read_equipment write_equipment_affixes')
        sec = self._section(page, '便捷服务', 'repair_equipment open_service expand_warehouse', 0)
        repair = ttk.Frame(sec)
        repair.grid(row=0, column=0, sticky='ew')
        repair.columnconfigure(0, weight=1)
        self.capability_sections.append(('repair_equipment', repair))
        row = ttk.Frame(repair)
        row.grid(row=0, column=0, sticky='ew')
        ttk.Label(row, text='修复方式').pack(side='left', padx=(0, 10))
        self.repair_mode = ttk.Combobox(row, values=('GM 免费修复', '原版收费修理（优先绑定金币）'), state='readonly', width=27)
        self.repair_mode.current(0)
        self.repair_mode.pack(side='left')
        self._button(row, '一键修复穿戴装备', 'repair_equipment', (lambda: {'scope': 'equipped', 'mode': ('free', 'normal')[self.repair_mode.current()]})).pack(side='right', padx=(10, 0))
        self.repair_details = tk.StringVar()
        service = ttk.Frame(sec)
        service.grid(row=1, column=0, sticky='ew', pady=(14, 0))
        service.columnconfigure(0, weight=1)
        self.capability_sections.append(('open_service expand_warehouse', service))
        buttons = ttk.Frame(service)
        buttons.grid(row=0, column=0, sticky='ew')
        self.capability_sections.append(('open_service', buttons))
        self._button(buttons, '原地鉴定', 'open_service', (lambda: {'service': 'identify'})).pack(side='left')
        self._button(buttons, '原地打开仓库', 'open_service', (lambda: {'service': 'warehouse'})).pack(side='left', padx=(10, 0))
        expanded = ttk.Frame(service)
        expanded.grid(row=1, column=0, sticky='ew', pady=(10, 0))
        self.expanded_warehouse_button = self._button(expanded, '原地打开扩展仓库', 'open_service', (lambda: {'service': 'expanded_warehouse'}))
        self.expanded_warehouse_button.pack(side='left')
        self.expand_warehouse_button = self._button(expanded, '扩容一页', 'expand_warehouse')
        self.expand_warehouse_button.pack(side='left', padx=(10, 0))
        self.expanded_warehouse_details = tk.StringVar(value='连接后读取扩展仓库已解锁页数。')
        ttk.Label(service, textvariable=self.expanded_warehouse_details, wraplength=650).grid(row=2, column=0, sticky='w', pady=(8, 0))
        ttk.Label(service, text='打开原版界面后选择装备；鉴定沿用金币、卷轴与随机属性规则。普通仓库和已解锁的扩展仓库可原地存取，请在游戏窗口中手工操作；扩展仓库保留已有页数和库存规则。', style='Muted.TLabel', wraplength=650, justify='left').grid(row=3, column=0, sticky='w', pady=(8, 0))
        ttk.Label(service, text='原地扩容每次消耗扩展仓库凭证；0/1 页需 1 个，2/3 页需 2 个，4/5 页需 3 个，最多 6 页 216 格。凭证可在获取物品中搜索领取。', style='Muted.TLabel', wraplength=650, justify='left').grid(row=4, column=0, sticky='w', pady=(8, 0))
        repair_notes = ttk.Frame(sec)
        repair_notes.grid(row=2, column=0, sticky='ew', pady=(14, 0))
        repair_notes.columnconfigure(0, weight=1)
        self.capability_sections.append(('repair_equipment', repair_notes))
        ttk.Label(repair_notes, textvariable=self.repair_details, wraplength=650).grid(row=0, column=0, sticky='w')
        ttk.Label(repair_notes, text='GM 免费修复不消耗金币；原版收费修理优先使用绑定金币，金币不足时不会修复。仅处理当前穿戴的 13 个位置，恢复可修复装备的当前耐久，不降低最大耐久；复活戒指等原版不允许修理的装备保持不变，不包括背包装备。', style='Muted.TLabel', wraplength=650, justify='left').grid(row=1, column=0, sticky='w', pady=(8, 0))
        sec = self._section(page, '装备词缀', 'read_equipment write_equipment_affixes', 1)
        self.affix_open_button = ttk.Button(sec, text='装备词缀编辑…', command=self._open_affix_editor)
        self.affix_open_button.grid(row=0, column=0, sticky='w')
        self.action_buttons.append((self.affix_open_button, 'read_equipment', False))
        ttk.Label(sec, text='把要编辑的装备放入主背包，然后选择原版支持的词缀与数值。编辑后重新穿戴以刷新属性；没有词缀的装备也可以创建首条。', style='Muted.TLabel', wraplength=650, justify='left').grid(row=1, column=0, sticky='w', pady=(8, 0))
        sec = self._section(page, '获取物品', 'give_item', 2)
        picker = self._picker(sec, 'items', '物品名称')
        row = self._integer_entry(sec, '数量', 'item_quantity', '1', row=1)
        ttk.Label(row, text='品质').pack(side='left', padx=(18, 8))
        quality = ttk.Combobox(row, values=QUALITY_NAMES, state='readonly', width=10)
        quality.current(0)
        quality.pack(side='left')
        self._button(sec, '获取物品', 'give_item', (lambda: {'item_id': picker.selected_id(), 'quantity': self._number('item_quantity', minimum=1, maximum=99, label='物品数量'), 'quality': quality.current()})).grid(row=2, column=0, sticky='e', pady=(10, 0))
        ttk.Label(page, text='品质使用原游戏 GM 的 9 个档位。操作后的实际物品以游戏背包为准。', style='Muted.TLabel', wraplength=700).grid(row=3, column=0, sticky='w')
        sec = self._section(page, '获取指定等级素材', 'set_material_grade', 4)
        material = self._picker(sec, 'materials', '素材名称')
        row = self._integer_entry(sec, '素材等级', 'material_grade', '1', row=1)
        ttk.Label(row, text='1–100', style='Muted.TLabel').pack(side='left', padx=12)
        self._button(row, '获取指定等级素材', 'set_material_grade', (lambda: {'item_id': material.selected_id(), 'grade': self._number('material_grade', minimum=1, maximum=100, label='素材等级')})).pack(side='right')
        ttk.Label(sec, text='原版GM会生成一件指定等级的新素材，需要背包空位。列表仅显示本版原生支持的素材。', wraplength=650, style='Muted.TLabel').grid(row=2, column=0, sticky='w', pady=(8, 0))

    def _build_skills(self) -> None:
        page = self._page('技能', 'learn_skill set_life_skill unlock_all_skills configure_class_boosts reset_class_boosts set_attack_speed')
        self._build_class_boosts(page)
        sec = self._section(page, '学习 / 设置技能', 'learn_skill', 1)
        picker = self._picker(sec, 'skills', '技能名称')
        row = self._integer_entry(sec, '技能等级', 'skill_level', '1', row=1)
        self._button(row, '学习技能', 'learn_skill', (lambda: self._learn_skill_params(picker))).pack(side='right')
        self.skill_requirement = tk.StringVar(value='选择技能后显示各技能等级所需的角色等级。')
        ttk.Label(sec, textvariable=self.skill_requirement, style='Muted.TLabel', wraplength=650).grid(row=2, column=0, sticky='w', pady=(8, 0))
        picker.value.trace_add('write', (lambda *args: self._update_skill_requirement(picker)))
        self.variables['skill_level'].trace_add('write', (lambda *args: self._update_skill_requirement(picker)))
        ttk.Label(page, text='学习技能时，若角色等级不足，会自动提升至目标技能等级的要求；重登后技能仍会保留。', style='Muted.TLabel', wraplength=650, justify='left').grid(row=2, column=0, sticky='w', pady=(0, 12))
        sec = self._section(page, '设置生活技能', 'set_life_skill', 3)
        row = ttk.Frame(sec)
        row.grid(row=0, column=0, sticky='ew', pady=(0, 10))
        ttk.Label(row, text='生活技能', width=10).pack(side='left', padx=(0, 8))
        from content_catalog import LIFE_SKILL_NAMES
        kind = ttk.Combobox(row, values=LIFE_SKILL_NAMES, state='readonly', width=26)
        kind.current(0)
        kind.pack(side='left')
        row = self._integer_entry(sec, '目标等级', 'life_skill_level', '1', row=1)
        ttk.Label(row, text='0–10', style='Muted.TLabel').pack(side='left', padx=12)
        self._button(row, '设置生活技能', 'set_life_skill', (lambda: {'skill_index': kind.current(), 'level': self._number('life_skill_level', minimum=0, maximum=10, label='生活技能等级')})).pack(side='right')
        self.life_skill_status = tk.StringVar(value='当前等级与经验：连接后读取。')
        ttk.Label(sec, textvariable=self.life_skill_status, wraplength=700).grid(row=2, column=0, sticky='w', pady=8)
        sec = self._section(page, '一键解锁本职技能', 'unlock_all_skills', 4)
        ttk.Label(sec, text='只解锁当前职业的技能。若等级不足，会自动提升角色等级以满足技能要求。', style='Muted.TLabel', wraplength=650, justify='left').grid(row=0, column=0, sticky='w', pady=(0, 10))
        row = ttk.Frame(sec)
        row.grid(row=1, column=0, sticky='ew')
        self._button(row, '本职技能全部一级', 'unlock_all_skills', (lambda: {'level': 1})).pack(side='left')
        self._button(row, '本职技能全部满级', 'unlock_all_skills', (lambda: {'level': 'max'})).pack(side='left', padx=10)

    def _affix_window_exists(self) -> bool:
        return self.affix_window is not None and bool(self.affix_window.winfo_exists())

    def _open_affix_editor(self) -> None:
        if not self._affix_window_exists():
            self.affix_window = (window := tk.Toplevel(self))
            window.title('装备词缀编辑 · 主背包')
            window.geometry('940x660')
            window.minsize(840, 600)
            window.transient(self)
            window.columnconfigure(0, weight=1)
            window.rowconfigure(2, weight=1)
            window.rowconfigure(4, weight=1)
            header = ttk.Frame(window, padding=(16, 12))
            header.grid(row=0, column=0, sticky='ew')
            header.columnconfigure(0, weight=1)
            ttk.Label(header, text='先把装备放入主背包；编辑完成后重新穿戴刷新属性。', wraplength=660).grid(row=0, column=0, sticky='w')
            self.affix_refresh_button = ttk.Button(header, text='重新读取装备', command=(lambda: self._execute('read_equipment', '读取背包装备')))
            self.affix_refresh_button.grid(row=0, column=1, padx=(12, 0))
            search = ttk.Frame(window, padding=(16, 0, 16, 8))
            search.grid(row=1, column=0, sticky='ew')
            ttk.Label(search, text='搜索装备').pack(side='left')
            self.affix_search = tk.StringVar()
            entry = ttk.Entry(search, textvariable=self.affix_search, width=28)
            entry.pack(side='left', padx=(8, 14))
            self.affix_search.trace_add('write', (lambda *_args: self._render_affix_equipment()))
            ttk.Label(search, text='品质星数与词缀槽数分别显示。', style='Muted.TLabel').pack(side='left')
            gear_frame = ttk.Frame(window, padding=(16, 0, 16, 8))
            gear_frame.grid(row=2, column=0, sticky='nsew')
            gear_frame.columnconfigure(0, weight=1)
            gear_frame.rowconfigure(0, weight=1)
            self.affix_gear_table = ttk.Treeview(gear_frame, columns=('name', 'kind', 'quality', 'slots', 'support'), show='headings', height=6, selectmode='browse')
            for key, title, width in (('name', '装备', 205), ('kind', '部位', 75), ('quality', '星数 / 品质', 125), ('slots', '词缀槽 / 已激活', 125), ('support', '编辑状态', 280)):
                self.affix_gear_table.heading(key, text=title)
                self.affix_gear_table.column(key, width=width, minwidth=width // 2, stretch=key in ('name', 'support'))
            self.affix_gear_table.grid(row=0, column=0, sticky='nsew')
            scroll = ttk.Scrollbar(gear_frame, command=self.affix_gear_table.yview)
            scroll.grid(row=0, column=1, sticky='ns')
            self.affix_gear_table.configure(yscrollcommand=scroll.set)
            self.affix_gear_table.bind('<<TreeviewSelect>>', self._affix_select_gear)
            self.affix_selected_details = tk.StringVar(value='选择一件背包装备。')
            ttk.Label(window, textvariable=self.affix_selected_details, wraplength=900, justify='left', padding=(16, 4)).grid(row=3, column=0, sticky='ew')
            effects_frame = ttk.Frame(window, padding=(16, 0, 16, 8))
            effects_frame.grid(row=4, column=0, sticky='nsew')
            effects_frame.columnconfigure(0, weight=1)
            effects_frame.rowconfigure(0, weight=1)
            self.affix_effect_table = ttk.Treeview(effects_frame, columns=('name', 'value', 'state'), show='headings', height=5, selectmode='browse')
            for key, title, width in (('name', '现有词缀', 160), ('value', '当前游戏读回效果', 560), ('state', '状态', 130)):
                self.affix_effect_table.heading(key, text=title)
                self.affix_effect_table.column(key, width=width, minwidth=80, stretch=key == 'value')
            self.affix_effect_table.grid(row=0, column=0, sticky='nsew')
            scroll = ttk.Scrollbar(effects_frame, command=self.affix_effect_table.yview)
            scroll.grid(row=0, column=1, sticky='ns')
            self.affix_effect_table.configure(yscrollcommand=scroll.set)
            self.affix_effect_table.bind('<<TreeviewSelect>>', self._affix_select_effect)
            editor = ttk.LabelFrame(window, text='新增 / 修改原版词缀', padding=12)
            editor.grid(row=5, column=0, sticky='ew', padx=16, pady=(0, 8))
            editor.columnconfigure(1, weight=1)
            ttk.Label(editor, text='词缀类型').grid(row=0, column=0, sticky='w', padx=(0, 8))
            self.affix_definition = tk.StringVar()
            self.affix_definition_combo = ttk.Combobox(editor, textvariable=self.affix_definition, state='readonly', width=38)
            self.affix_definition_combo.grid(row=0, column=1, sticky='ew')
            self.affix_definition_combo.bind('<<ComboboxSelected>>', (lambda _event: self._affix_choose_definition()))
            ttk.Label(editor, text='档位').grid(row=0, column=2, padx=(12, 8))
            self.affix_tier = tk.StringVar()
            self.affix_tier_combo = ttk.Combobox(editor, textvariable=self.affix_tier, state='readonly', width=29)
            self.affix_tier_combo.grid(row=0, column=3, sticky='ew')
            self.affix_tier_combo.bind('<<ComboboxSelected>>', (lambda _event: self._affix_choose_tier()))
            values = ttk.Frame(editor)
            values.grid(row=1, column=0, columnspan=4, sticky='ew', pady=(8, 0))
            ttk.Label(values, text='数值 / 下限').pack(side='left')
            self.affix_low = tk.StringVar()
            self.affix_low_entry = ttk.Entry(values, textvariable=self.affix_low, width=9)
            self.affix_low_entry.pack(side='left', padx=(8, 12))
            ttk.Label(values, text='上限（区间词缀）').pack(side='left')
            self.affix_high = tk.StringVar()
            self.affix_high_entry = ttk.Entry(values, textvariable=self.affix_high, width=9)
            self.affix_high_entry.pack(side='left', padx=8)
            self.affix_activate = tk.BooleanVar(value=True)
            self.affix_activate_check = ttk.Checkbutton(values, text='同时激活全部词缀', variable=self.affix_activate)
            self.affix_activate_check.pack(side='left', padx=(12, 0))
            self.affix_edit_hint = tk.StringVar(value='选择原版支持的词缀；新增最多合计 6 个，保留已有词缀。')
            ttk.Label(editor, textvariable=self.affix_edit_hint, style='Muted.TLabel', wraplength=840, justify='left').grid(row=2, column=0, columnspan=4, sticky='w', pady=(6, 0))
            footer = ttk.Frame(window, padding=(16, 0, 16, 12))
            footer.grid(row=6, column=0, sticky='ew')
            footer.columnconfigure(0, weight=1)
            self.affix_result = tk.StringVar(value='请重新读取装备后再选择。')
            ttk.Label(footer, textvariable=self.affix_result, wraplength=550, justify='left').grid(row=0, column=0, sticky='w')
            self.affix_activate_button = ttk.Button(footer, text='只激活全部词缀', command=(lambda: self._submit_affix_edit(activate_only=True)))
            self.affix_activate_button.grid(row=0, column=1, padx=(10, 8))
            self.affix_apply_button = ttk.Button(footer, text='应用此词缀', style='Primary.TButton', command=self._submit_affix_edit)
            self.affix_apply_button.grid(row=0, column=2)
            window.protocol('WM_DELETE_WINDOW', self._close_affix_editor)
            self._render_affix_equipment()
        else:
            self.affix_window.deiconify()
            self.affix_window.lift()
        self._sync_affix_controls()
        self._execute('read_equipment', '读取背包装备')

    def _close_affix_editor(self) -> None:
        if self._affix_window_exists():
            self.affix_window.destroy()
        self.affix_window = None

    @staticmethod
    def _quality_stars_text(quality: Any, *, equipment: bool=True) -> str:
        if not equipment:
            return '—'
        if type(quality) is int:
            if 0 <= quality < len(STAR_NAMES):
                return STAR_NAMES[quality]
        return '未确认'

    def _clear_affix_equipment(self, message: str='连接或角色已变化，请重新读取装备。') -> None:
        self.affix_equipment = {}
        self.affix_selected_tag = None
        self.affix_actor_identity = None
        self.affix_readback_required = False
        if self._affix_window_exists():
            self.affix_result.set(message)
            self._render_affix_equipment()

    def _apply_affix_equipment(self, payload: Any) -> bool:
        if not isinstance(payload, dict) or payload.get('verified') is not True or not isinstance(payload.get('items'), list) or not isinstance(payload.get('schema'), list):
            self._clear_affix_equipment('装备数据尚未确认，请重新读取。')
            return False
        identity = payload.get('actor_identity')
        actual_identity = self.snapshot.get('actor_identity')
        if self.snapshot.get('connected') and isinstance(identity, (tuple, list)) and len(identity) == 3:
            if not any((type(value) is not int for value in identity)):
                if actual_identity is not None and tuple(identity) != tuple(actual_identity):
                    pass
        self._clear_affix_equipment('角色已变化，请重新读取本人装备。')
        return False

    def _render_affix_equipment(self) -> None:
        if not self._affix_window_exists():
            return
        selected = self.affix_selected_tag
        self.affix_gear_table.delete(*self.affix_gear_table.get_children())
        query = self.affix_search.get().strip().casefold()
        for row in self.affix_equipment.get('items', []):
            kind = TYPE_NAMES.get(row.get('item_type', row.get('type')), '未知部位')
            if query and query not in f'{row.get('name', '')} {kind}'.casefold():
                continue
            support = '可编辑' if row.get('editable') else '可创建首条词缀' if row.get('can_create') else row.get('warning') or '暂不能编辑'
            self.affix_gear_table.insert('', 'end', iid=str(row['tag']), values=(row.get('name', '未知装备'), kind, self._quality_stars_text(row.get('quality')), f'{row.get('stars', '—')} / {row.get('active_count', '—')}', support))
            continue
        if selected is not None and self.affix_gear_table.exists(str(selected)):
            self.affix_gear_table.selection_set(str(selected))
            self._affix_select_gear()
        else:
            self.affix_selected_tag = None
            self.affix_effect_table.delete(*self.affix_effect_table.get_children())
            self.affix_selected_details.set('选择一件背包装备。')
            self.affix_definition_labels = {}
            self.affix_definition_combo.configure(values=())
            self.affix_definition.set('')
            self.affix_tier.set('')
            self.affix_low.set('')
            self.affix_high.set('')
            self.affix_edit_hint.set('选择原版支持的词缀；新增最多合计 6 个，保留已有词缀。')
        self._sync_affix_controls()

    def _selected_affix_equipment(self) -> dict[str, Any]:
        return next((row for row in self.affix_equipment.get('items', []) if row.get('tag') == self.affix_selected_tag), {})

    def _affix_select_gear(self, _event: tk.Event | None=None) -> None:
        selection = self.affix_gear_table.selection()
        if not selection:
            return
        tag = int(selection[0])
        self.affix_selected_tag = tag
        row = self._selected_affix_equipment()
        self.affix_effect_table.delete(*self.affix_effect_table.get_children())
        for effect in row.get('affixes', []):
            self.affix_effect_table.insert('', 'end', iid=str(effect['type']), values=(effect.get('name', '未适配词缀'), effect.get('text', '—'), '已激活' if effect.get('active') else '未激活'))
        note = '尚无词缀，可以选择下面的类型新增第一条。' if row.get('can_create') else '修改保留已有词缀；新增只使用空槽。' if row.get('editable') else str(row.get('warning') or '')
        self.affix_selected_details.set(f'{row.get('name', '未知装备')} · {self._quality_stars_text(row.get('quality'))} · 词缀 {row.get('stars', '—')} / {MAX_AFFIX_SLOTS}，已激活 {row.get('active_count', '—')}。 ' + note)
        definitions = [definition for definition in self.affix_equipment.get('schema', []) if row.get('item_type', row.get('type')) in definition.get('poses', [])]
        existing_types = {effect['type'] for effect in row.get('affixes', [])}
        self.affix_definition_labels = {f'{definition['name']}（{'已有' if definition['type'] in existing_types else '新增'}）': definition for definition in definitions}
        self.affix_definition_combo.configure(values=tuple(self.affix_definition_labels))
        first = next((label for label, definition in self.affix_definition_labels.items() if definition['type'] in existing_types), next(iter(self.affix_definition_labels), ''))
        self.affix_definition.set(first)
        self.affix_activate.set(True)
        self._affix_choose_definition()

    def _affix_select_effect(self, _event: tk.Event | None=None) -> None:
        selection = self.affix_effect_table.selection()
        if not selection:
            return
        effect_type = int(selection[0])
        row = self._selected_affix_equipment()
        effect = next((value for value in row.get('affixes', []) if value['type'] == effect_type), {})
        label = next((label for label, definition in self.affix_definition_labels.items() if definition.get('id') == effect.get('definition_id')), '')
        self.affix_definition.set(label)
        self._affix_choose_definition()

    def _affix_edit_selection(self) -> tuple[dict, dict, dict]:
        row = self._selected_affix_equipment()
        definition = self.affix_definition_labels.get(self.affix_definition.get(), {})
        existing = next((effect for effect in row.get('affixes', []) if effect.get('type') == definition.get('type')), {})
        return row, definition, existing

    def _affix_choose_definition(self) -> None:
        row, definition, existing = self._affix_edit_selection()
        bounds = definition.get('bounds', [])
        if existing:
            self.affix_tier_combo.configure(values=('现有档位（保留触发 / 持续时间）',))
            self.affix_tier_combo.current(0)
            self.affix_low.set(str(existing.get('low', existing.get('value', ''))))
            self.affix_high.set(str(existing.get('high', '')) if definition.get('range') else '')
        else:
            self.affix_tier_combo.configure(values=tuple((f'{bound.get('name', '档位')} · {bound['low']}–{bound['high']}' + (f' · {bound['dura']}秒' if bound.get('dura') else '') for bound in bounds)))
            if bounds:
                self.affix_tier_combo.current(len(bounds) - 1)
            else:
                self.affix_tier.set('')
            self._affix_choose_tier()
        self._update_affix_edit_hint()
        self._sync_affix_controls()

    def _affix_choose_tier(self) -> None:
        _row, definition, existing = self._affix_edit_selection()
        if not existing:
            index = self.affix_tier_combo.current()
            bounds = definition.get('bounds', [])
            bound = bounds[index] if 0 <= index < len(bounds) else {}
            self.affix_low.set(str(bound.get('low', '')))
            self.affix_high.set(str(bound.get('high', '')) if definition.get('range') else '')
        self._update_affix_edit_hint()
        self._sync_affix_controls()

    def _update_affix_edit_hint(self) -> None:
        row, definition, existing = self._affix_edit_selection()
        if not (row.get('editable') or row.get('can_create')):
            self.affix_edit_hint.set(str(row.get('warning') or '请先选择可编辑的装备。'))
            return
        if not definition:
            self.affix_edit_hint.set('这件装备的所选词缀暂未适配。')
            return
        bounds = definition.get('bounds', [])
        if existing:
            bounds = [bound for bound in bounds if bound.get('dura') == existing.get('dura')]
            suffix = '修改现有词缀，保留触发几率与持续时间。'
        else:
            index = self.affix_tier_combo.current()
            bounds = bounds[index:index + 1] if index >= 0 else []
            suffix = '创建首条词缀，保留装备原有品质和特性。' if row.get('can_create') else '新增至空槽，保留所有现有词缀。' if len(row.get('affixes', [])) < MAX_AFFIX_SLOTS else '现有 6 个词缀已满，不能新增；可选择已有类型修改。'
        allowed = f'{min((bound['low'] for bound in bounds))}–{max((bound['high'] for bound in bounds))}' if bounds else '未确认'
        form = '下限不能大于上限。' if definition.get('range') else '填写一个整数。'
        effect_hint = definition.get('format', '').replace('%%', '%').replace('{vallow}', '下限').replace('{valhigh}', '上限').replace('{val}', '数值').replace('{dura}', '原版持续时间')
        self.affix_edit_hint.set(f'游戏允许数值：{allowed}。{form} {suffix} 效果：{effect_hint}')

    def _affix_request(self, *, activate_only: bool=False) -> dict[str, Any]:
        row, definition, existing = self._affix_edit_selection()
        if row:
            if row.get('editable') or row.get('can_create'):
                if self.affix_actor_identity is None:
                    raise ValueError('请重新读取并选择一件可编辑的背包装备。')
        if activate_only and not row.get('editable'):
            raise ValueError('这件装备没有现有词缀，请先新增一条。')
        request = {'tag': row['tag'], 'expected_context': row.get('expected_context'), 'edits': [], 'additions': [], 'activate_all': True if activate_only else bool(self.affix_activate.get())}
        item_snapshot = row.get('selector', {}).get('raw_item_snapshot')
        if item_snapshot is not None:
            request['expected_item'] = item_snapshot
        if not activate_only:
            if not definition:
                raise ValueError('请从列表选择这件装备支持的词缀类型。')
            try:
                low = int(self.affix_low.get().strip())
                values = {'low': low, 'high': int(self.affix_high.get().strip())} if definition.get('range') else {'value': low}
            except ValueError as exc:
                raise ValueError('词缀数值需要填写整数。') from exc
            if existing:
                request['edits'] = [{'type': definition['type'], **values}]
            else:
                index = self.affix_tier_combo.current()
                bounds = definition.get('bounds', [])
                if not 0 <= index < len(bounds):
                    raise ValueError('请选择新增词缀的档位。')
                request['additions'] = [{'definition_id': definition['id'], 'tier_index': bounds[index]['index'], **values}]
        validate_affix_edit(request, row)
        request['expected_actor_identity'] = copy.deepcopy(self.affix_actor_identity)
        return request

    def _submit_affix_edit(self, *, activate_only: bool=False) -> None:
        try:
            request = self._affix_request(activate_only=activate_only)
            self.affix_result.set('正在提交并重新读取装备词缀…')
            self._execute('write_equipment_affixes', '激活装备词缀' if activate_only else '应用装备词缀', request=request)
            return
        except ValueError as exc:
            self.affix_result.set(str(exc))
            self.status.set(str(exc))

    def _sync_affix_controls(self) -> None:
        if not self._affix_window_exists():
            return
        connected = bool(self.snapshot.get('connected'))
        available = connected and not self.busy and not self.closing
        self.affix_refresh_button.configure(state='normal' if available and 'read_equipment' in self.capabilities else 'disabled')
        row, definition, existing = self._affix_edit_selection()
        editable = bool(available and not self.affix_readback_required and self.snapshot.get('gm_enabled') and 'write_equipment_affixes' in self.capabilities and (row.get('editable') or row.get('can_create')) and self.affix_actor_identity is not None)
        can_change = bool(editable and definition and (existing or len(row.get('affixes', [])) < MAX_AFFIX_SLOTS))
        apply_text = '修改此词缀' if existing else '创建并新增词缀' if row.get('can_create') else '新增此词缀'
        self.affix_apply_button.configure(state='normal' if can_change else 'disabled', text=apply_text)
        self.affix_activate_button.configure(state='normal' if editable and row.get('editable') and row.get('active_count', 0) < row.get('stars', 0) else 'disabled')
        self.affix_definition_combo.configure(state='readonly' if editable and self.affix_definition_labels else 'disabled')
        self.affix_tier_combo.configure(state='readonly' if can_change and not existing else 'disabled')
        self.affix_low_entry.configure(state='normal' if can_change else 'disabled')
        self.affix_high_entry.configure(state='normal' if can_change and definition.get('range') else 'disabled')
        self.affix_activate_check.configure(state='normal' if editable else 'disabled')

    def _build_class_boosts(self, page: ttk.Frame) -> None:
        sec = self._section(page, '职业强化（本次 GM 连接）', 'configure_class_boosts reset_class_boosts set_attack_speed', 0)
        self.class_boost_section = sec
        attack_row = ttk.Frame(sec)
        attack_row.grid(row=0, column=0, sticky='ew')
        ttk.Label(attack_row, text='攻击 / 施法间隔（ms）').pack(side='left', padx=(0, 10))
        self.variables['attack_interval_ms'] = tk.StringVar(value='0')
        self.class_attack_combo = ttk.Combobox(attack_row, textvariable=self.variables['attack_interval_ms'], values=('0', '500', '300', '150'), width=9)
        self.class_attack_combo.pack(side='left')
        self.class_attack_combo.bind('<<ComboboxSelected>>', (lambda _event: self._update_attack_draft_hint()))
        self.class_attack_combo.bind('<KeyRelease>', (lambda _event: self._update_attack_draft_hint()))
        ttk.Label(attack_row, textvariable=self.class_attack_draft, style='Muted.TLabel').pack(side='left', padx=(12, 0))
        attack_buttons = ttk.Frame(sec)
        attack_buttons.grid(row=1, column=0, sticky='ew', pady=(4, 0))
        self.class_attack_set_button = self._button(attack_buttons, '设置攻速', 'set_attack_speed', (lambda: {'attack_interval_ms': self._attack_interval_value()}))
        self.class_attack_set_button.pack(side='left')
        self.class_attack_reset_button = self._button(attack_buttons, '恢复原版攻速', 'set_attack_speed', (lambda: {'attack_interval_ms': 0}))
        self.class_attack_reset_button.pack(side='left', padx=(10, 0))
        common_row = ttk.Frame(sec)
        common_row.grid(row=3, column=0, sticky='ew', pady=(4, 0))
        self.class_durability_check = ttk.Checkbutton(common_row, text='装备无普通耐久损耗', variable=self.class_boost_variables['no_durability'])
        self.class_durability_check.grid(row=0, column=0, sticky='w')
        self.class_mana_check = ttk.Checkbutton(common_row, text='技能免耗蓝', variable=self.class_boost_variables['no_mana'])
        self.class_mana_check.grid(row=0, column=1, sticky='w', padx=(14, 0))
        self.class_cooldown_check = ttk.Checkbutton(common_row, text='技能自身零冷却（保留攻击 / 施法动作间隔）', variable=self.class_boost_variables['no_skill_cooldown'])
        self.class_cooldown_check.grid(row=1, column=0, columnspan=2, sticky='w', pady=(5, 0))
        self.class_fire_check = ttk.Checkbutton(sec, text='刀刀烈火（须已学烈火剑法）', variable=self.class_boost_variables['warrior_fire'])
        self.class_fire_check.grid(row=4, column=0, sticky='w', pady=(6, 0))
        self.class_summon_row = ttk.Frame(sec)
        self.class_summon_row.grid(row=4, column=0, sticky='ew', pady=(6, 0))
        ttk.Label(self.class_summon_row, text='召唤上限').pack(side='left', padx=(0, 10))
        self.class_summon_combo = ttk.Combobox(self.class_summon_row, values=('0（原版）', *(f'{count} 只' for count in range(1, 16))), state='readonly', width=15)
        self.class_summon_combo.current(0)
        self.class_summon_combo.pack(side='left')
        ring_row = ttk.Frame(sec)
        ring_row.grid(row=5, column=0, sticky='ew', pady=(6, 0))
        self.class_ring_checks = {}
        for index, (key, label) in enumerate((('ring_paralysis', '麻痹特性（免戴戒指）'), ('ring_shield', '护身特性（免戴戒指）'), ('ring_revive', '复活特性（免戴戒指）'), ('ring_teleport', '地图点击 GM 传送（免戴戒指）'))):
            check = ttk.Checkbutton(ring_row, text=label, variable=self.class_boost_variables[key])
            check.grid(row=index // 2, column=index % 2, sticky='w', padx=(0 if index % 2 == 0 else 14, 0), pady=(0, 3))
            self.class_ring_checks[key] = check
        self.class_normal_damage_check = ttk.Checkbutton(sec, text='正常受伤（关闭 GM 原免伤，默认关闭）', variable=self.class_boost_variables['normal_damage'])
        self.class_normal_damage_check.grid(row=6, column=0, sticky='w', pady=(3, 0))
        row = ttk.Frame(sec)
        row.grid(row=2, column=0, sticky='ew', pady=(4, 0))
        self.class_boost_apply_button = self._button(row, '应用职业强化', 'configure_class_boosts', self._class_boost_params)
        self.class_boost_apply_button.pack(side='left')
        self.class_boost_reset_button = self._button(row, '关闭全部强化', 'reset_class_boosts', gm=False)
        self.class_boost_reset_button.pack(side='left', padx=(10, 0))
        ttk.Label(sec, textvariable=self.class_attack_status, wraplength=630, justify='left').grid(row=7, column=0, sticky='w', pady=(10, 0))
        ttk.Label(sec, text=f'0 恢复原版；{ATTACK_INTERVAL_MIN_MS}–{ATTACK_INTERVAL_MAX_MS} ms 越小越快。覆盖普通攻击、烈火、双刀和主动施法，技能释放间隔、冷却与动作同步加速；沿用原版伤害、耗蓝和材料。频率是理论值，实际节奏仍受帧率与游戏状态限制。设置攻速保留当前其他强化、戒指特性和持续移动速度。', style='Muted.TLabel', wraplength=630, justify='left').grid(row=8, column=0, sticky='w', pady=(5, 0))
        ttk.Label(sec, textvariable=self.class_boost_status, wraplength=630, justify='left').grid(row=9, column=0, sticky='w', pady=(8, 0))
        ttk.Label(sec, textvariable=self.class_ring_status, wraplength=630, justify='left').grid(row=10, column=0, sticky='w', pady=(5, 0))
        ttk.Label(sec, text='麻痹默认概率 12%，复活默认间隔 10 分钟；可在功能中心自定义麻痹、护身与复活参数。护身用蓝量抵挡伤害，蓝量不足时继续扣血。地图点击 GM 传送限当前地图的可通行位置，不耗戒指耐久、不受戒指冷却；离开挂机范围可能停止挂机。护身与复活需要实际受伤；勾选正常受伤才关闭 GM 原免伤。世界页的地图传送已免戒指，可直接使用。', style='Muted.TLabel', wraplength=630, justify='left').grid(row=11, column=0, sticky='w', pady=(5, 0))
        ttk.Label(sec, textvariable=self.class_boost_stats, style='Muted.TLabel', wraplength=630, justify='left').grid(row=12, column=0, sticky='w', pady=(5, 0))
        ttk.Label(sec, textvariable=self.class_boost_hint, style='Muted.TLabel', wraplength=630, justify='left').grid(row=13, column=0, sticky='w', pady=(8, 0))
        ttk.Label(sec, text='勾选仅准备配置，点击应用才生效。强化与免戒指特性只作用于当前 GM 角色，不会自动学习技能；沿用原版伤害与材料规则。仅开启免蓝时仍保留原版施法冷却；零冷却开关可单独开启，攻击 / 施法动作间隔另行设置。无普通耐久损耗不会免除真实复活戒指的复活消耗。关闭 GM、退出角色、关闭助手或重启后恢复原版，需重新设置。', style='Muted.TLabel', wraplength=630, justify='left').grid(row=14, column=0, sticky='w', pady=(8, 0))

    def _reset_class_boost_inputs(self) -> None:
        for variable in self.class_boost_variables.values():
            variable.set(False)
        self.class_summon_combo.current(0)
        self.variables['attack_interval_ms'].set('0')
        self._update_attack_draft_hint()

    def _attack_interval_value(self) -> int:
        value = self._number('attack_interval_ms', maximum=ATTACK_INTERVAL_MAX_MS, label='攻击 / 施法间隔')
        if value != 0 and value < ATTACK_INTERVAL_MIN_MS:
            raise ValueError(f'攻击 / 施法间隔应为 0（原版）或 {ATTACK_INTERVAL_MIN_MS}–{ATTACK_INTERVAL_MAX_MS} ms。')
        return value

    def _update_attack_draft_hint(self) -> None:
        try:
            value = self._attack_interval_value()
        except ValueError:
            self.class_attack_draft.set(f'填 0 或 {ATTACK_INTERVAL_MIN_MS}–{ATTACK_INTERVAL_MAX_MS} ms')
        else:
            if value:
                self.class_attack_draft.set(f'待设置：理论约 {1000 / value:.2f} 次/秒')
                return
            self.class_attack_draft.set('0：沿用原版间隔')

    def _class_boost_params(self) -> dict[str, Any]:
        player = self.snapshot.get('player') or {}
        job = player.get('job')
        if type(job) is not int or job not in range(4):
            raise ValueError('当前职业尚未确认，请重新连接。')
        fire = job == 0 and bool(self.class_boost_variables['warrior_fire'].get())
        if fire and not self._learned_fire(player):
            raise ValueError('请先在游戏中学习烈火剑法，再应用刀刀烈火。')
        limit = self.class_summon_combo.current() if job == 2 else 0
        if not 0 <= limit <= 15:
            raise ValueError('召唤上限应为原版或 1–15 只。')
        return {'no_durability': bool(self.class_boost_variables['no_durability'].get()), 'warrior_fire': fire, 'no_mana': bool(self.class_boost_variables['no_mana'].get()), 'no_skill_cooldown': bool(self.class_boost_variables['no_skill_cooldown'].get()), 'summon_limit': limit, 'attack_interval_ms': self._attack_interval_value(), **{key: bool(self.class_boost_variables[key].get()) for key in RING_BOOST_KEYS}}

    @staticmethod
    def _learned_fire(player: dict[str, Any]) -> bool:
        return any((isinstance(row, dict) and row.get('id') == 6 and type(row.get('level')) is int and row['level'] > 0 for row in player.get('skills') or []))

    @staticmethod
    def _class_boost_state(snapshot: dict[str, Any]) -> tuple[dict[str, Any] | None, str]:
        boosts = snapshot.get('class_boosts')
        warning = str(boosts.get('warning') or '').strip() if isinstance(boosts, dict) else ''
        if not snapshot.get('connected'):
            return None, warning or '未连接'
        if not isinstance(boosts, dict) or boosts.get('verified') is not True:
            return None, warning or '当前强化状态尚未验证，请刷新或重新连接。'
        if not any((type(boosts.get(key)) is not bool for key in ('active', 'no_durability', 'warrior_fire', 'no_mana'))) and type(boosts.get('summon_limit')) is int:
            if 0 <= boosts['summon_limit']:
                if not boosts['summon_limit'] <= 15:
                    return None, warning or '强化读回值无效。'
        interval = boosts.get('attack_interval_ms', 0)
        if type(interval) is int:
            if interval != 0:
                if ATTACK_INTERVAL_MIN_MS <= interval:
                    if not interval <= ATTACK_INTERVAL_MAX_MS:
                        return None, warning or '攻击 / 施法间隔读回值无效。'
        move_speed = boosts.get('move_speed', 0)
        if type(move_speed) is int:
            if 0 <= move_speed:
                if not move_speed <= 10:
                    return None, warning or '持续移动速度读回值无效。'
        no_cooldown = boosts.get('no_skill_cooldown', False)
        if type(no_cooldown) is not bool:
            return None, warning or '技能零冷却读回值无效。'
        if any((key in boosts and type(boosts[key]) is not bool for key in RING_BOOST_KEYS)):
            return None, warning or '戒指特性读回值无效。'
        if 'normal_aggro' in boosts and type(boosts['normal_aggro']) is not bool:
            return None, warning or '正常引怪读回值无效。'
        boosts = dict(boosts, attack_interval_ms=interval, move_speed=move_speed, no_skill_cooldown=no_cooldown, normal_aggro=boosts.get('normal_aggro', False), _aggro_field_verified=type(boosts.get('normal_aggro')) is bool, _ring_fields_verified=all((type(boosts.get(key)) is bool for key in RING_BOOST_KEYS)))
        enabled = any((boosts[key] for key in ('no_durability', 'warrior_fire', 'no_mana', 'no_skill_cooldown', 'normal_aggro'))) or boosts['summon_limit'] > 0 or interval > 0 or move_speed > 0 or any((boosts.get(key, False) for key in RING_BOOST_KEYS))
        if bool(boosts['active']) != enabled or enabled and not snapshot.get('gm_enabled'):
            return None, warning or '强化激活状态与当前 GM 角色不一致。'
        return boosts, warning

    def _apply_class_boosts(self, snapshot: dict[str, Any]) -> None:
        player = snapshot.get('player') or {}
        job = player.get('job') if snapshot.get('connected') else None
        self.class_mana_check.configure(text='双刀斩免耗蓝（须在游戏中启用双刀斩）' if job == 3 else '技能免耗蓝')
        self.class_fire_check.grid() if job == 0 else self.class_fire_check.grid_remove()
        self.class_summon_row.grid() if job == 2 else self.class_summon_row.grid_remove()
        hints = {0: '刀刀烈火需已学烈火剑法，沿用原版伤害；未开启免蓝时仍需足够魔法。战士免蓝目前作用于烈火剑法。', 1: '法师已学技能免耗蓝；攻击 / 施法间隔可同步加速施法，仍沿用原版伤害、目标与材料限制。', 2: '召唤上限可设为 1–15 只，所有召唤种类合计；设置后自行施放已学召唤技能。仍保留原版护符等材料消耗。关闭召唤扩容、GM 或助手时清退第 4 只以后的随从，前三只保留。', 3: '双刀斩免耗蓝仅作用于已学双刀斩；请先在游戏中启用该技能。不会提高双刀段数或替代原版技能开关。'}
        self.class_boost_hint.set(hints.get(job, '连接后显示当前职业的强化说明。'))
        state, warning = self._class_boost_state(snapshot)
        if state is None:
            self.class_boost_status.set('当前生效：未知（未连接）' if not snapshot.get('connected') else '当前生效：未知。 ' + warning)
            self.class_boost_stats.set('原生触发统计尚未确认。')
            self.class_attack_status.set('攻击 / 施法当前：未知（未连接）' if not snapshot.get('connected') else '攻击 / 施法当前：未知。 ' + warning)
            self.move_speed_status.set('移动速度当前：未知。 ' + warning)
            self.class_ring_status.set('戒指特性当前：未知（未连接）' if not snapshot.get('connected') else '戒指特性当前：未知。 ' + warning)
            self.class_aggro_status.set('当前引怪：未知')
            return
        interval = state['attack_interval_ms']
        self.class_attack_status.set(f'攻击 / 施法当前：{interval} ms，理论约 {1000 / interval:.2f} 次/秒' if interval else '攻击 / 施法当前：原版间隔（0）')
        movement = state['move_speed']
        self.move_speed_status.set(f'移动速度当前：持续锁定 {movement}，切图、换装备后保持。' if movement else '移动速度当前：原版属性（未锁定）。')
        enabled = []
        if state['no_durability']:
            enabled.append('无普通耐久损耗')
        if state['warrior_fire']:
            enabled.append('刀刀烈火')
        if state['no_mana']:
            enabled.append('双刀斩免耗蓝' if job == 3 else '技能免耗蓝')
        if state['no_skill_cooldown']:
            enabled.append('技能自身零冷却（动作间隔保留）')
        if state['summon_limit']:
            enabled.append(f'召唤上限 {state['summon_limit']} 只')
        if interval:
            enabled.append(f'攻击 / 施法间隔 {interval} ms')
        if movement:
            enabled.append(f'持续移动速度 {movement}')
        aggro_text = '当前引怪：已开启' if state['normal_aggro'] else '当前引怪：原版 GM 规则'
        if not snapshot.get('gm_enabled'):
            aggro_text = '当前引怪：原版规则（GM 已关闭）'
        if not state['_aggro_field_verified']:
            aggro_text = '当前引怪：未完整读回'
        aggro_count = state.get('aggro_count')
        if state['_aggro_field_verified'] and type(aggro_count) is int and aggro_count >= 0:
            aggro_text += f' · 主动索敌检查 {aggro_count:,}'
        self.class_aggro_status.set(aggro_text)
        text = '当前生效：' + ('、'.join(enabled) if enabled else '全部关闭（原版规则）')
        ring_labels = {'ring_paralysis': '麻痹', 'ring_shield': '护身', 'ring_revive': '复活', 'ring_teleport': '地图点击 GM 传送', 'normal_damage': '正常受伤（GM 原免伤已关闭）'}
        if state['_ring_fields_verified']:
            ring_enabled = [label for key, label in ring_labels.items() if state[key]]
            self.class_ring_status.set('戒指特性当前：' + ('、'.join(ring_enabled) if ring_enabled else '全部关闭；正常受伤未开启'))
            if ring_enabled:
                text = '当前生效：' + '、'.join(enabled + ring_enabled)
        else:
            self.class_ring_status.set('戒指特性当前：未知，后端未提供完整读回值。')
            text += '；戒指特性尚未确认'
        if state['normal_aggro']:
            text += '；正常引怪已在角色页开启'
        if warning:
            text += '。 ' + warning
        self.class_boost_status.set(text)
        stats = []
        for key, label in (('fire_count', '烈火触发'), ('mana_count', '免蓝计算'), ('durability_count', '耐久保护'), ('summon_count', '召唤检查'), ('speed_count', '服务端普攻门槛检查'), ('client_speed_count', '客户端普攻门槛检查')):
            value = state.get(key)
            if type(value) is not int:
                continue
            if value >= 0:
                stats.append(f'{label} {value:,}')
        for key, label in (('spell_interval_count', '服务端施法检查'), ('client_spell_interval_count', '客户端施法检查'), ('spell_cooldown_count', '技能冷却检查'), ('move_count', '服务端移动检查'), ('client_move_count', '客户端移动检查')):
            value = state.get(key)
            if type(value) is not int:
                continue
            if value >= 0:
                stats.append(f'{label} {value:,}')
        if job == 2 and type(state.get('pet_count')) is int:
            if 0 <= state['pet_count'] <= 15:
                stats.append(f'当前随从 {state['pet_count']} / {state['summon_limit'] or 3}')
        self.class_boost_stats.set(' · '.join(stats) or '原生触发统计尚未提供。')

    @classmethod
    def _class_boost_result_message(cls, action: str, requested: dict[str, Any], snapshot: dict[str, Any], message: str) -> str:
        state, warning = cls._class_boost_state(snapshot)
        if state is None:
            return '职业强化尚未确认生效：' + warning
        expected = {'normal_aggro': requested.get('enabled')} if action == 'set_normal_aggro' else {'move_speed': requested.get('speed')} if action == 'set_speed' else requested if action in ('configure_class_boosts', 'set_attack_speed') else {'no_durability': False, 'warrior_fire': False, 'no_mana': False, 'no_skill_cooldown': False, 'summon_limit': 0, 'attack_interval_ms': 0, 'move_speed': 0, **dict.fromkeys(CLASS_OPTION_KEYS, False)}
        if 'normal_aggro' in expected and not state['_aggro_field_verified']:
            return '职业强化尚未确认生效：正常引怪尚未完整读回。'
        if any((key in expected for key in RING_BOOST_KEYS)) and not state['_ring_fields_verified']:
            return '职业强化尚未确认生效：戒指特性尚未完整读回。'
        if any((state.get(key) != value for key, value in expected.items())):
            return '职业强化读回与请求不一致，请查看当前生效状态。'
        return message or {'set_normal_aggro': '引怪设置已读回确认。', 'configure_class_boosts': '已应用当前角色的职业强化。', 'set_attack_speed': '已读回当前角色的攻击 / 施法间隔。', 'set_speed': '已读回当前角色的持续移动速度。'}.get(action, '已关闭全部职业强化，恢复原版规则。')

    @staticmethod
    def _skill_requirements(entry: dict[str, Any]) -> list[int]:
        levels = entry.get('requiredLevels') or []
        if not isinstance(levels, (list, tuple)):
            return []
        return [int(level) for level in levels if isinstance(level, (int, float)) if level > 0]

    def _learn_skill_params(self, picker: CatalogPicker) -> dict[str, Any]:
        skill_id = picker.selected_id()
        requirements = self._skill_requirements(picker.selected_entry())
        level = self._number('skill_level', minimum=1, maximum=len(requirements) if requirements else 20, label='技能等级')
        return {'skill_id': skill_id, 'level': level}

    def _update_skill_requirement(self, picker: CatalogPicker) -> None:
        requirements = self._skill_requirements(picker.selected_entry())
        if not requirements:
            self.skill_requirement.set('选择技能后显示各技能等级所需的角色等级。')
            return
        details = ' / '.join((f'{index + 1} 级需角色 {level} 级' for index, level in enumerate(requirements)))
        learned = (self.snapshot.get('player') or {}).get('skills')
        selected = picker.selected_entry().get('id')
        if isinstance(learned, list) and selected is not None:
            current = next((row.get('level', 0) for row in learned if isinstance(row, dict) if str(row.get('id')) == str(selected)), 0)
            details = f'当前已学 {current} 级。' + details
        self.skill_requirement.set(details)

    def _build_world(self) -> None:
        page = self._page('世界', 'spawn_monster teleport give_item set_exp_rate')
        sec = self._section(page, '生成怪物', 'spawn_monster', 0)
        picker = self._picker(sec, 'monsters', '怪物名称')
        row = self._integer_entry(sec, '数量', 'monster_quantity', '1', row=1, width=6)
        ttk.Label(row, text='类型').pack(side='left', padx=(18, 8))
        kind = ttk.Combobox(row, values=MONSTER_KINDS, state='readonly', width=23)
        self.monster_kind = kind
        kind.current(0)
        kind.pack(side='left')
        self.monster_affixes_only = tk.BooleanVar(value=False)
        def select_affixed_kind(*args: Any) -> None:
            if self.monster_affixes_only.get():
                if kind.current() == 0:
                    kind.current(2)

        self.monster_affixes_only.trace_add('write', select_affixed_kind)
        kind.bind('<<ComboboxSelected>>', select_affixed_kind)
        ttk.Checkbutton(sec, text='只生成词条怪', variable=self.monster_affixes_only).grid(row=2, column=0, sticky='w', pady=(8, 0))
        ttk.Label(sec, text='词条品级按原表随机；神兽、变异骷髅、上古神兽、圣兽不支持词条生成。首领具有更多随机词条，并不保证最高品级。', style='Muted.TLabel', wraplength=650).grid(row=3, column=0, sticky='w', pady=(8, 0))
        self._button(sec, '在附近生成', 'spawn_monster', (lambda: {'monster_id': picker.selected_id(), 'quantity': self._number('monster_quantity', minimum=1, maximum=30, label='怪物数量'), 'kind': kind.current(), 'affixes_only': bool(self.monster_affixes_only.get())})).grid(row=4, column=0, sticky='e', pady=(10, 0))
        sec = self._section(page, '地图传送', 'teleport', 1)
        map_picker = self._picker(sec, 'maps', '目标地图', numeric=True)
        row = self._integer_entry(sec, '坐标 X', 'map_x', '', row=1, width=8)
        ttk.Label(row, text='坐标 Y').pack(side='left', padx=(18, 8))
        self.variables['map_y'] = tk.StringVar(value='')
        ttk.Entry(row, textvariable=self.variables['map_y'], width=8).pack(side='left')
        ttk.Label(sec, text='坐标可同时留空，使用地图默认位置；指定坐标范围为 1–998。', style='Muted.TLabel', wraplength=650).grid(row=2, column=0, sticky='w', pady=(8, 0))
        self._button(sec, '传送', 'teleport', (lambda: self._teleport_params(map_picker))).grid(row=3, column=0, sticky='e', pady=(10, 0))
        sec = self._section(page, '礼花与世界加成', 'give_item', 2)
        firework = self._picker(sec, 'fireworks', '礼花名称', numeric=False)
        self.firework_effect = tk.StringVar(value='选择礼花查看游戏内基础加成。')
        ttk.Label(sec, textvariable=self.firework_effect, wraplength=650).grid(row=1, column=0, sticky='w', pady=(0, 10))
        firework.value.trace_add('write', (lambda *args: self.firework_effect.set(str(firework.selected_entry().get('effect') or '选择礼花查看游戏内基础加成。'))))
        row = self._integer_entry(sec, '数量', 'firework_quantity', '1', row=2)
        self._button(row, '获取礼花', 'give_item', (lambda: {'item_id': firework.selected_id(), 'quantity': self._number('firework_quantity', minimum=1, maximum=99, label='礼花数量'), 'quality': 0})).pack(side='right')
        ttk.Label(sec, text='获取后在游戏背包右键燃放，持续 1 小时；礼花效果按当前游戏模式与已有加成结算。助手的杀怪经验倍率在这些原有杀怪加成之后再乘；掉落概率倍率提高概率，不改变礼花或装备品质。', style='Muted.TLabel', wraplength=650, justify='left').grid(row=3, column=0, sticky='w', pady=(8, 0))
        sec = self._section(page, '世界活动说明（只读）', 'set_exp_rate', 3)
        event = self._picker(sec, 'events', '活动名称', numeric=False)
        event.combo.configure(state='readonly')
        self.event_details = tk.StringVar(value='连接后显示本包活动定义和注册状态。')
        ttk.Label(sec, textvariable=self.event_details, wraplength=650, justify='left').grid(row=1, column=0, sticky='w', pady=(0, 8))
        event.value.trace_add('write', (lambda *args: self._update_event_details(event)))
        ttk.Label(sec, text='礼花可在上方获取并在背包使用；这里列的是世界活动脚本定义。当前包未注册活动处理函数，活动暂不可激活，本界面仅提供说明。', style='Muted.TLabel', wraplength=650, justify='left').grid(row=2, column=0, sticky='w')

    def _update_event_details(self, picker: CatalogPicker) -> None:
        entry = picker.selected_entry()
        if not entry:
            self.event_details.set('连接后显示本包活动定义和注册状态。')
            return
        supported = bool(entry.get('supported'))
        status = str(entry.get('status') or ('活动定义已登记' if supported else '脚本定义未注册'))
        lines = [f'活动 ID {entry['id']} · {status}' if supported else f'活动 ID {entry['id']} · 暂不可激活（{status}）']
        if entry.get('description'):
            lines.append(str(entry['description']))
        duration = entry.get('durationSeconds')
        if isinstance(duration, int) and duration > 0:
            duration_text = f'{duration // 3600} 小时' if duration % 3600 == 0 else f'{duration} 秒'
            lines.append(f'脚本定义持续时间：{duration_text}（当前未启用）')
        if entry.get('reason'):
            lines.append('原因：' + str(entry['reason']))
        self.event_details.set('\n'.join(lines))

    def _teleport_params(self, picker: CatalogPicker) -> dict[str, Any]:
        params = {'map': picker.selected_id()}
        x_text = str(self.variables['map_x'].get()).strip()
        y_text = str(self.variables['map_y'].get()).strip()
        if bool(x_text) != bool(y_text):
            raise ValueError('横纵坐标需要同时填写，或同时留空。')
        if x_text:
            params.update(x=self._number('map_x', minimum=1, maximum=998, label='X 坐标'), y=self._number('map_y', minimum=1, maximum=998, label='Y 坐标'))
        return params

    def _build_automation(self) -> None:
        page = self._page('挂机拾取', 'automation_preview configure_automation configure_automation_combat start_automation stop_automation')
        sec = self._section(page, '挂机控制', 'start_automation', 0)
        sec.columnconfigure(0, weight=1)
        ttk.Label(sec, textvariable=self.automation_status, style='Player.TLabel', wraplength=660).grid(row=0, column=0, sticky='w')
        ttk.Label(sec, textvariable=self.automation_stats, style='Muted.TLabel').grid(row=1, column=0, sticky='w', pady=(6, 10))
        controls = ttk.Frame(sec)
        controls.grid(row=2, column=0, sticky='ew')
        self._automation_check(controls, 'attack_enabled', '自动找怪', False).pack(side='left')
        self._automation_check(controls, 'loot_enabled', '自动拾取', True).pack(side='left', padx=(16, 0))
        self.automation_roam_check = self._automation_check(controls, 'roam_enabled', '无怪时巡逻找怪', True)
        self.automation_roam_check.pack(side='left', padx=(16, 0))
        skill_row = ttk.Frame(sec)
        skill_row.grid(row=4, column=0, sticky='ew', pady=(10, 0))
        skill_row.columnconfigure(1, weight=1)
        ttk.Label(skill_row, text='战斗方式').grid(row=0, column=0, sticky='w', padx=(0, 10))
        self.combat_skill_value = tk.StringVar(value='普通攻击 [0]')
        self.combat_skill_combo = ttk.Combobox(skill_row, textvariable=self.combat_skill_value, values=('普通攻击 [0]',), state='readonly', width=23)
        self.combat_skill_combo.grid(row=0, column=1, sticky='ew')
        self.combat_skill_combo.bind('<<ComboboxSelected>>', self._combat_skill_selected)
        self.automation_variables['combat_skill_id'] = tk.IntVar(value=0)
        self.automation_variables['combat_skill_id'].trace_add('write', self._combat_skill_changed)
        self.skill_fallback_check = self._automation_check(sec, 'skill_fallback', '技能暂不可用时回退普通攻击', True)
        self.skill_fallback_check.grid(row=5, column=0, sticky='w', pady=(7, 0))
        self.combat_skill_details = tk.StringVar(value='普通攻击。技能列表仅提供当前职业已学习且支持自动施放的技能。')
        ttk.Label(sec, textvariable=self.combat_skill_details, style='Muted.TLabel', wraplength=650, justify='left').grid(row=6, column=0, sticky='w', pady=(7, 0))
        actions = ttk.Frame(sec)
        actions.grid(row=3, column=0, sticky='ew', pady=(10, 0))
        self.automation_combat_apply_button = self._button(actions, '应用战斗设置', 'configure_automation_combat', (lambda: {'config': {key: self.automation_variables[key].get() for key in ('combat_skill_id', 'skill_fallback')}}), gm=False)
        self.automation_combat_apply_button.pack(side='left')
        self.automation_start_button = ttk.Button(actions, text='开始挂机', style='Primary.TButton', command=self._automation_start)
        self.automation_start_button.pack(side='right', padx=(10, 0))
        self.action_buttons.append((self.automation_start_button, 'start_automation', False))
        self.automation_stop_button = self._button(actions, '停止挂机', 'stop_automation', gm=False)
        self.automation_stop_button.pack(side='right')
        self.automation_combat_actual = tk.StringVar(value='实际战斗设置：未连接。')
        ttk.Label(sec, textvariable=self.automation_combat_actual, style='Muted.TLabel', wraplength=650, justify='left').grid(row=8, column=0, sticky='w', pady=(7, 0))
        ttk.Label(sec, text='战斗方式和巡逻仅在自动找怪开启时生效。巡逻围绕当前位置搜索和拾取，不跨地图；关闭巡逻后以启动位置为中心定点挂机。低血或背包满暂停等待处理，不会自动丢弃或出售。重开助手不会自动启动。', style='Muted.TLabel', wraplength=650, justify='left').grid(row=7, column=0, sticky='w', pady=(10, 0))
        sec = self._section(page, '装备筛选', 'configure_automation', 1)
        row = ttk.Frame(sec)
        row.grid(row=0, column=0, sticky='ew')
        ttk.Label(row, text='最低需求等级').pack(side='left')
        self._automation_entry(row, 'min_level', '0', width=6).pack(side='left', padx=(8, 18))
        ttk.Label(row, text='最低星数').pack(side='left')
        self.automation_quality = ttk.Combobox(row, values=tuple((f'{name}及以上' for name in STAR_NAMES)), state='readonly', width=19)
        self.automation_quality.current(1)
        self.automation_quality.pack(side='left', padx=8)
        self.automation_quality.bind('<<ComboboxSelected>>', self._automation_changed)
        self._automation_check(sec, 'only_job', '本职业装备门槛（白名单可绕过）', False).grid(row=1, column=0, sticky='w', pady=(10, 0))
        self._automation_check(sec, 'only_usable', '仅拾取当前职业与性别可用装备（白名单也生效）', False).grid(row=2, column=0, sticky='w', pady=(8, 0))
        self._automation_check(sec, 'quality_applies_to_whitelist', '白名单装备也需满足星数门槛', False).grid(row=3, column=0, sticky='w', pady=(8, 0))
        ttk.Label(sec, text='星数就是游戏显示的装备品质：0 星普通，最高 8 星史诗。装备需满足等级和星数门槛；设为 0 可关闭对应门槛。白名单默认绕过这两项，勾选上方选项后也需满足星数。职业与性别硬限制始终生效。', style='Muted.TLabel', wraplength=650).grid(row=4, column=0, sticky='w', pady=(8, 0))
        sec = self._section(page, '保留的物品类别', 'configure_automation', 2)
        kinds = ttk.Frame(sec)
        kinds.grid(row=0, column=0, sticky='w')
        for index, (key, title) in enumerate((('pick_gold', '金币'), ('pick_potions', '药品'), ('pick_materials', '材料/杂物'), ('pick_skill_books', '技能书'))):
            self._automation_check(kinds, key, title, True).grid(row=0, column=index, sticky='w', padx=(0, 22))
        self._automation_check(sec, 'only_job_skill_books', '仅拾取本职业技能书（白名单也生效）', False).grid(row=1, column=0, sticky='w', pady=(10, 0))
        potion_row = ttk.Frame(sec)
        potion_row.grid(row=2, column=0, sticky='ew', pady=(10, 0))
        ttk.Label(potion_row, text='每种药品携带上限').pack(side='left')
        self._automation_entry(potion_row, 'potion_limit', '0', width=7).pack(side='left', padx=(10, 10))
        ttk.Label(potion_row, text='0–9999；0 关闭上限', style='Muted.TLabel').pack(side='left')
        ttk.Label(sec, text='药品按物品 ID 分别计数，数量上限优先于白名单；药包不折算成拆包后的药品数量。', style='Muted.TLabel', wraplength=650).grid(row=3, column=0, sticky='w', pady=(8, 0))
        sec = self._section(page, '名称白名单 / 黑名单', 'configure_automation', 3)
        names = ttk.Frame(sec)
        names.grid(row=0, column=0, sticky='ew')
        names.columnconfigure(0, weight=1)
        names.columnconfigure(1, weight=1)
        for column, (key, title) in enumerate((('whitelist', '白名单：优先保留'), ('blacklist', '黑名单：跳过'))):
            ttk.Label(names, text=title).grid(row=0, column=column, sticky='w', padx=(0 if column == 0 else 10, 0))
            box = tk.Text(names, height=3, width=24, wrap='none', relief='solid', borderwidth=1, background='white', font=('Microsoft YaHei UI', 9), undo=True)
            box.grid(row=1, column=column, sticky='ew', pady=(5, 0), padx=(0 if column == 0 else 10, 0))
            box.bind('<<Modified>>', self._automation_text_changed)
            self.automation_texts[key] = box
            button = ttk.Button(names, text='从物品目录选择', command=(lambda target=key: self._open_name_picker(target)))
            button.grid(row=2, column=column, sticky='w', pady=(8, 0), padx=(0 if column == 0 else 10, 0))
            self.catalog_selection_buttons[key] = button
        self._automation_check(sec, 'whitelist_only', '仅拾取名称或分类白名单中的物品', False).grid(row=1, column=0, sticky='w', pady=(8, 0))
        ttk.Label(sec, text='每行一个完整物品名，可用 * 通配符。名称与分类白名单默认绕过等级、星数及常规类别开关；装备可选择仍受星数门槛限制。任何黑名单始终优先。职业与性别、本职技能书和药品数量限制均不能绕过。', style='Muted.TLabel', wraplength=650).grid(row=2, column=0, sticky='w', pady=(8, 0))
        sec = self._section(page, '分类白名单 / 黑名单（整类规则）', 'configure_automation', 4)
        type_columns = ttk.Frame(sec)
        type_columns.grid(row=0, column=0, sticky='ew')
        type_columns.columnconfigure(0, weight=1)
        type_columns.columnconfigure(1, weight=1)
        for column, (key, title) in enumerate((('whitelist_types', '分类白名单：整类保留'), ('blacklist_types', '分类黑名单：整类跳过'))):
            group = ttk.LabelFrame(type_columns, text=title, padding=8)
            group.grid(row=0, column=column, sticky='nsew', padx=(0 if column == 0 else 10, 0))
            group.columnconfigure(0, weight=1)
            group.columnconfigure(1, weight=1)
            variables = {}
            for index, (type_id, name) in enumerate(sorted(TYPE_NAMES.items())):
                if type_id == 0:
                    continue
                variable = tk.BooleanVar(value=False)
                variable.trace_add('write', self._automation_changed)
                variables[type_id] = variable
                ttk.Checkbutton(group, text=name, variable=variable).grid(row=(index - 1) // 2, column=(index - 1) % 2, sticky='w', pady=3)
            self.automation_type_variables[key] = variables
            continue
        ttk.Label(sec, text='勾选会对整个游戏物品类别应用规则，与上方名称名单分别保存。分类黑名单优先；分类白名单与名称白名单可一起配合「仅拾取白名单」。金币用上方类别开关控制；分类名单不包含空槽。', style='Muted.TLabel', wraplength=650, justify='left').grid(row=1, column=0, sticky='w', pady=(8, 0))
        sec = self._section(page, '范围与暂停条件', 'configure_automation', 5)
        row = ttk.Frame(sec)
        row.grid(row=0, column=0, sticky='ew')
        for index, (key, title, default) in enumerate((('loot_radius', '拾取范围', '12'), ('attack_radius', '攻击范围', '10'), ('low_hp_percent', '低血暂停 %', '20'))):
            ttk.Label(row, text=title).pack(side='left', padx=(0 if index == 0 else 16, 0))
            self._automation_entry(row, key, default, width=5).pack(side='left', padx=(7, 0))
        actions = ttk.Frame(sec)
        actions.grid(row=1, column=0, sticky='ew', pady=(12, 0))
        self._button(actions, '保存筛选设置', 'configure_automation', (lambda: {'config': self._automation_config()}), gm=False).pack(side='left')
        self.automation_preview_button = ttk.Button(actions, text='预览附近掉落', command=self._automation_preview)
        self.automation_preview_button.pack(side='left', padx=10)
        self.action_buttons.append((self.automation_preview_button, 'automation_preview', False))
        ttk.Label(sec, text='范围为 1–30 格。修改筛选设置后，请先重新预览，再开始挂机。', style='Muted.TLabel', wraplength=650).grid(row=2, column=0, sticky='w', pady=(8, 0))
        sec = self._section(page, '附近掉落预览', 'automation_preview', 6)
        self.automation_preview_hint = tk.StringVar(value='还未预览。点击「预览附近掉落」检查哪些会被拾取。')
        ttk.Label(sec, textvariable=self.automation_preview_hint, style='Muted.TLabel', wraplength=650).grid(row=0, column=0, sticky='w', pady=(0, 8))
        table_frame = ttk.Frame(sec)
        table_frame.grid(row=1, column=0, sticky='ew')
        table_frame.columnconfigure(0, weight=1)
        columns = ('name', 'level', 'quality', 'distance', 'decision', 'reason')
        self.automation_table = ttk.Treeview(table_frame, columns=columns, show='headings', height=8)
        for key, title, width in (('name', '物品', 140), ('level', '需求等级', 65), ('quality', '星数 / 品质', 110), ('distance', '距离', 50), ('decision', '决定', 55), ('reason', '原因', 160)):
            self.automation_table.heading(key, text=title)
            self.automation_table.column(key, width=width, minwidth=45, anchor='w' if key in ('name', 'reason') else 'center', stretch=key in ('name', 'reason'))
        self.automation_table.grid(row=0, column=0, sticky='ew')
        scroll = ttk.Scrollbar(table_frame, orient='vertical', command=self.automation_table.yview)
        scroll.grid(row=0, column=1, sticky='ns')
        self.automation_table.configure(yscrollcommand=scroll.set)

    def _automation_check(self, parent: tk.Misc, key: str, title: str, default: bool) -> ttk.Checkbutton:
        variable = tk.BooleanVar(value=default)
        self.automation_variables[key] = variable
        variable.trace_add('write', self._automation_changed)
        return ttk.Checkbutton(parent, text=title, variable=variable)

    def _automation_entry(self, parent: tk.Misc, key: str, default: str, width: int) -> ttk.Entry:
        variable = tk.StringVar(value=default)
        self.automation_variables[key] = variable
        variable.trace_add('write', self._automation_changed)
        return ttk.Entry(parent, textvariable=variable, width=width)

    def _combat_skill_selected(self, event: tk.Event | None=None) -> None:
        selected = self.combat_skill_labels.get(self.combat_skill_value.get())
        if selected is not None:
            self.automation_variables['combat_skill_id'].set(selected)

    def _combat_skill_changed(self, *args: Any) -> None:
        self._render_combat_skill()
        self._automation_changed()

    def _update_combat_skills(self, snapshot: dict[str, Any]) -> None:
        rows = snapshot.get('combat_skills')
        job = (snapshot.get('player') or {}).get('job')
        self.combat_skill_rows = [dict(row) for row in rows if isinstance(row, dict) if type(row.get('id')) is int if row['id'] > 0 if job is None if row.get('job') is None if str(row.get('job')) == str(job)] if snapshot.get('connected') and isinstance(rows, list) else []
        self.combat_skill_labels = {'普通攻击 [0]': 0}
        for row in self.combat_skill_rows:
            if row.get('supported') is not True:
                continue
            if type(row.get('level')) is not int:
                continue
            if not row['level'] > 0:
                continue
            self.combat_skill_labels[f'{row.get('name') or '技能 ' + str(row['id'])} [{row['id']}]'] = row['id']
        self.combat_skill_combo.configure(values=tuple(self.combat_skill_labels))
        self._render_combat_skill()

    def _render_combat_skill(self) -> None:
        try:
            selected = int(self.automation_variables['combat_skill_id'].get())
        except (ValueError, tk.TclError):
            selected = -1
        label = next((label for label, skill_id in self.combat_skill_labels.items() if skill_id == selected), None)
        self.combat_skill_value.set(label or f'技能 ID {selected}（当前不可用）')
        if selected == 0:
            message = '普通攻击。列表仅含当前职业已学习且支持自动施放的技能。'
        elif label is None:
            row = next((row for row in self.combat_skill_rows if row['id'] == selected), {})
            message = '已保存的战斗技能当前不可用；请选择普通攻击或可用技能。'
            if row.get('reason'):
                message += ' ' + str(row['reason'])
        else:
            row = next((row for row in self.combat_skill_rows if row['id'] == selected))
            parts = [f'{row.get('name') or '技能'} · 已学 {row['level']} 级']
            mana = row.get('cost_mp', row.get('mana_cost'))
            if type(mana) in (int, float) and mana >= 0:
                parts.append(f'耗蓝 {mana:g}')
            else:
                base_mana = row.get('base_cost_mp')
                if type(base_mana) in (int, float) and base_mana >= 0:
                    parts.append(f'基础耗蓝 {base_mana:g}，实际施放前由游戏核准')
                else:
                    parts.append('耗蓝由游戏核准')
            cooldown = row.get('cooldown_ms')
            if row.get('no_skill_cooldown') is True:
                parts.append(f'技能自身冷却 0 秒；施法动作间隔 {row['action_interval_ms'] / 1000:g} 秒')
            elif type(cooldown) in (int, float) and cooldown >= 0:
                parts.append(f'{'当前加速间隔' if row.get('cooldown_overridden') is True else '基础冷却'} {cooldown / 1000:g} 秒')
            distance = row.get('range')
            if type(distance) in (int, float) and distance >= 0:
                parts.append(f'范围 {distance:g} 格')
            message = ' · '.join(parts)
        self.combat_skill_details.set(message)

    def _automation_changed(self, *args: Any) -> None:
        if self.automation_loading:
            return
        self.automation_preview_key = None
        if hasattr(self, 'automation_preview_hint'):
            self.automation_preview_hint.set('设置已更改；请重新预览筛选结果，再开始挂机。')
        if hasattr(self, 'automation_start_button'):
            self._sync_controls()

    def _automation_text_changed(self, event: tk.Event) -> None:
        if event.widget.edit_modified():
            event.widget.edit_modified(False)
            self._automation_changed()

    def _open_name_picker(self, target: str) -> ItemListPicker | None:
        if not self.item_catalog:
            self.status.set('请先连接游戏，读取完整物品目录。')
            return
        opposite = 'blacklist' if target == 'whitelist' else 'whitelist'
        return ItemListPicker(self, self.item_catalog, target=target, existing_text=self.automation_texts[target].get('1.0', 'end-1c'), opposing_text=self.automation_texts[opposite].get('1.0', 'end-1c'), on_confirm=(lambda selected: self._append_name_selection(target, selected)))

    def _append_name_selection(self, target: str, selected: list[str]) -> None:
        box = self.automation_texts[target]
        updated, added = append_catalog_names(box.get('1.0', 'end-1c'), selected)
        target_title = '白名单' if target == 'whitelist' else '黑名单'
        opposite = 'blacklist' if target == 'whitelist' else 'whitelist'
        conflicts = opposing_matches(selected, self.automation_texts[opposite].get('1.0', 'end-1c'))
        if added:
            box.delete('1.0', 'end')
            box.insert('1.0', updated)
            box.edit_modified(False)
            self._automation_changed()
            message = f'已向{target_title}追加 {len(added)} 个完整物品名；请保存设置并重新预览。'
        else:
            message = f'所选名称已在{target_title}中，没有新增规则。'
        if conflicts:
            message += f' {len(conflicts)} 项匹配对方名单，黑名单优先；原有规则保持。'
        self.status.set(message)
        self._log(message)

    def _automation_config(self) -> dict[str, Any]:
        config = dict((getattr(self, 'snapshot', {}).get('automation') or {}).get('config') or {})
        numeric = {'min_level': (0, 85, '最低需求等级'), 'loot_radius': (1, 30, '拾取范围'), 'attack_radius': (1, 30, '攻击范围'), 'low_hp_percent': (0, 100, '低血暂停比例'), 'potion_limit': (0, 9999, '药品携带上限'), 'combat_skill_id': (0, 65535, '战斗技能 ID')}
        for key, variable in self.automation_variables.items():
            if key in numeric:
                low, high, label = numeric[key]
                try:
                    value = int(str(variable.get()).strip())
                except (ValueError, tk.TclError) as exc:
                    raise ValueError(f'{label}需要填写整数。') from exc
                if not low <= value <= high:
                    raise ValueError(f'{label}应为 {low} 至 {high}。')
                config[key] = value
            else:
                config[key] = bool(variable.get())
        config['min_quality'] = self.automation_quality.current()
        for key, box in self.automation_texts.items():
            config[key] = list(dict.fromkeys((line.strip() for line in box.get('1.0', 'end').splitlines() if line.strip())))
        for key, variables in self.automation_type_variables.items():
            config[key] = [type_id for type_id, variable in variables.items() if variable.get()]
        if config['attack_enabled'] and config['combat_skill_id'] not in self.combat_skill_labels.values():
            raise ValueError('战斗技能当前不可用，请选择普通攻击或当前职业已学技能。')
        if not config['attack_enabled'] and not config['loot_enabled']:
            raise ValueError('至少开启自动打怪或自动拾取中的一项。')
        return config

    @staticmethod
    def _automation_key(config: dict[str, Any]) -> str:
        return json.dumps(config, ensure_ascii=False, sort_keys=True)

    def _load_automation_config(self, config: dict[str, Any]) -> None:
        self.automation_loading = True
        try:
            for key, variable in self.automation_variables.items():
                if key in config:
                    variable.set(config[key])
            quality = config.get('min_quality')
            if isinstance(quality, int):
                if 0 <= quality < len(QUALITY_NAMES):
                    self.automation_quality.current(quality)
            for key, box in self.automation_texts.items():
                if key not in config:
                    continue
                if isinstance(config[key], (list, tuple)):
                    box.delete('1.0', 'end')
                    box.insert('1.0', '\n'.join((str(line) for line in config[key])))
                    box.edit_modified(False)
            for key, variables in self.automation_type_variables.items():
                if key not in config:
                    continue
                if isinstance(config[key], (list, tuple)):
                    selected = set(config[key])
                    for type_id, variable in variables.items():
                        variable.set(type_id in selected)
            self._render_combat_skill()
            self.automation_config_loaded = True
        finally:
            self.automation_loading = False

    def _automation_preview(self) -> None:
        try:
            config = self._automation_config()
            self._submit('automation_preview', '预览附近掉落', {'config': config})
            return
        except ValueError as exc:
            self.status.set(str(exc))
            self._log(str(exc), error=True)

    def _automation_start(self) -> None:
        try:
            config = self._automation_config()
            if self.automation_preview_key != self._automation_key(config):
                raise ValueError('请先预览当前设置的筛选结果，再开始挂机。')
            mode = 'combat_loot' if config['attack_enabled'] else 'loot'
            self._submit('start_automation', '开始挂机', {'config': config, 'mode': mode})
            return
        except ValueError as exc:
            self.status.set(str(exc))
            self._log(str(exc), error=True)

    def _apply_automation(self, snapshot: dict[str, Any], *, notify: bool=False) -> None:
        config = snapshot.get('automation_config')
        if isinstance(config, dict) and snapshot.get('connected'):
            actual_id = config.get('combat_skill_id', 0)
            row = next((row for row in snapshot.get('combat_skills', ()) if row.get('id') == actual_id), {})
            name = row.get('name') or (f'技能 [{actual_id}]' if actual_id else '普通攻击')
            fallback = '允许暂时回普攻' if config.get('skill_fallback', True) else '只用所选技能，不回普攻'
            self.automation_combat_actual.set(f'实际战斗设置：{name} · {fallback}。修改上方后点“应用战斗设置”，挂机会继续。')
        else:
            self.automation_combat_actual.set('实际战斗设置：未连接。')
        if isinstance(config, dict) and not self.automation_config_loaded:
            self._load_automation_config(config)
        automation = snapshot.get('automation') or {}
        running = bool(snapshot.get('connected') and automation.get('running'))
        state = str(automation.get('status') or ('运行中' if running else '未启动；先预览筛选结果，再启动挂机。'))
        if not snapshot.get('connected'):
            if automation.get('running'):
                state = '连接已中断；重新连接后需重新启动。'
        pause_reason = None
        if running:
            if '血量' in state:
                if '低于' in state or '暂停' in state:
                    pause_reason = 'hp'
                elif '背包' in state:
                    if '满' in state or '暂停' in state:
                        pause_reason = 'bag'
                    elif '等待重读' in state:
                        pause_reason = 'scene'
                    elif automation.get('paused') or '暂停' in state:
                        pause_reason = 'paused'
        previous = self.automation_last_state
        current = running, pause_reason
        self.automation_last_state = current
        transition = None
        if previous is not None and previous[0] and not running:
            transition = state if '挂机已停止' in state else f'挂机已停止：{state}'
        elif previous is not None and running and pause_reason and current != previous:
            transition = f'挂机已暂停：{state}'
        elif previous is not None and previous[0] and previous[1] and running and not pause_reason:
            transition = f'挂机已恢复：{state}'
        if transition and notify:
            self.status.set(transition)
            self._log(transition)
        prefix = '● 挂机运行 · ' if running else '○ 已停止 · '
        if pause_reason:
            prefix = '◐ 挂机暂停 · '
        self.automation_status.set(prefix + state)
        self.automation_stats.set(f'拾取 {automation.get('picked', 0)} · 确认击杀 {automation.get('killed', 0)} · 跳过 {automation.get('skipped', 0)} · 背包空位 {automation.get('bag_free', '—')}')
        preview = automation.get('preview')
        if isinstance(preview, list):
            if preview != self.automation_preview_rows:
                self.automation_preview_rows = [dict(row) if isinstance(row, dict) else row for row in preview]
                self.automation_table.delete(*self.automation_table.get_children())
                selected = 0
                for row in preview:
                    if not isinstance(row, dict):
                        continue
                    accepted = bool(row.get('pick', row.get('accepted', False)))
                    selected += int(accepted)
                    quality = row.get('quality')
                    equipment = row.get('isEquipment') is True or row.get('type', row.get('item_type')) in EQUIPMENT_TYPES
                    quality_name = self._quality_stars_text(quality, equipment=equipment)
                    distance = row.get('distance')
                    distance_text = f'{distance:.1f}' if isinstance(distance, float) else str(distance if distance is not None else '—')
                    self.automation_table.insert('', 'end', values=(row.get('name', '未知物品'), row.get('required_level', row.get('level', '—')), quality_name, distance_text, '拾取' if accepted else '跳过', row.get('reason', '')))
                    continue
                if self.automation_preview_key is not None:
                    self.automation_preview_hint.set(f'附近 {len(preview)} 项掉落，其中 {selected} 项符合当前筛选。')

    def _build_extra(self) -> None:
        '''Optional operations: visible only after explicit backend support.'''

        page = self._page('其他', 'set_speed clear_monsters summon_pet')
        sec = self._section(page, '移动速度', 'set_speed', 0)
        self.move_speed_status = tk.StringVar(value='移动速度当前：未知（未连接）')
        row = self._integer_entry(sec, '速度数值', 'speed', '0')
        self.move_speed_set_button = self._button(row, '持续设置速度', 'set_speed', (lambda: {'speed': self._number('speed', minimum=0, maximum=10, label='速度')}))
        self.move_speed_set_button.pack(side='right')
        self.move_speed_reset_button = self._button(row, '恢复原版速度', 'set_speed', (lambda: {'speed': 0}))
        self.move_speed_reset_button.pack(side='right', padx=(8, 8))
        ttk.Label(sec, textvariable=self.move_speed_status, wraplength=650, justify='left').grid(row=1, column=0, sticky='w', pady=(8, 0))
        ttk.Label(sec, text='1–10 持续锁定，数值越大越快；切图、换装备和技能属性重算后继续生效，无需重新设置。0 恢复原版装备与角色属性。仅本次 GM 连接生效；关闭全部强化、关闭 GM、助手或重连后恢复原版。', style='Muted.TLabel', wraplength=650, justify='left').grid(row=2, column=0, sticky='w', pady=(8, 0))
        sec = self._section(page, '清理附近怪物', 'clear_monsters', 1)
        self._button(sec, '清理怪物', 'clear_monsters').grid(row=0, column=0, sticky='w')
        sec = self._section(page, '召唤宠物', 'summon_pet', 2)
        picker = self._picker(sec, 'monsters', '宠物名称')
        row = self._integer_entry(sec, '数量', 'pet_quantity', '1', row=1)
        self._button(row, '召唤宠物', 'summon_pet', (lambda: {'monster_id': picker.selected_id(), 'quantity': self._number('pet_quantity', minimum=1, maximum=5, label='宠物数量')})).pack(side='right')

    def _build_advanced(self) -> None:
        page = self._page('高级', 'set_quest set_appearance set_colors set_light set_auto_reset set_world_weight set_scene_weight reset_world_weights reset_scene_weights show_world_weights show_scene_weights')
        sec = self._section(page, '设置任务进度', 'set_quest', 0)
        row = self._integer_entry(sec, '任务 ID', 'quest_id', '0')
        ttk.Label(row, text='0–99', style='Muted.TLabel').pack(side='left', padx=12)
        row = self._integer_entry(sec, '任务步骤', 'quest_step', '0', row=1)
        self._button(row, '设置任务进度', 'set_quest', (lambda: {'quest_id': self._number('quest_id', maximum=99, label='任务 ID'), 'step': self._number('quest_step', maximum=255, label='任务步骤')})).pack(side='right')
        sec = self._section(page, '设置外观', 'set_appearance', 2)
        row = ttk.Frame(sec)
        row.grid(row=0, column=0, sticky='ew', pady=(0, 10))
        ttk.Label(row, text='外观类型', width=10).pack(side='left', padx=(0, 8))
        appearance = ttk.Combobox(row, values=('翅膀', '武器', '发型', '衣服'), state='readonly', width=18)
        appearance.current(0)
        appearance.pack(side='left')
        row = self._integer_entry(sec, '外观编号', 'appearance_id', '0', row=1)
        ttk.Label(row, text='0–255', style='Muted.TLabel').pack(side='left', padx=12)
        self._button(row, '设置外观', 'set_appearance', (lambda: {'kind': ('wing', 'weapon', 'hair', 'clothes')[appearance.current()], 'value': self._number('appearance_id', maximum=255, label='外观编号')})).pack(side='right')
        sec = self._section(page, '设置颜色', 'set_colors', 3)
        row = ttk.Frame(sec)
        row.grid(row=0, column=0, sticky='ew', pady=(0, 10))
        ttk.Label(row, text='颜色类型', width=10).pack(side='left', padx=(0, 8))
        color_kind = ttk.Combobox(row, values=('名称背景', '聊天背景', '聊天文字'), state='readonly', width=18)
        color_kind.current(0)
        color_kind.pack(side='left')
        row = self._integer_entry(sec, 'ARGB 颜色', 'argb_color', 'FFFFFFFF', row=1)
        self._button(row, '设置颜色', 'set_colors', (lambda: {'kind': ('name_background', 'chat_background', 'chat_text')[color_kind.current()], 'color': self._color()})).pack(side='right')
        ttk.Label(sec, text='输入 8 位十六进制 ARGB，例如 FFFFFFFF 为白色，FFFF0000 为红色。', style='Muted.TLabel', wraplength=650).grid(row=2, column=0, sticky='w')
        sec = self._section(page, '设置光照', 'set_light', 4)
        row = self._integer_entry(sec, '光照值', 'light_value', '0')
        ttk.Label(row, text='0–255', style='Muted.TLabel').pack(side='left', padx=12)
        self._button(row, '设置光照', 'set_light', (lambda: {'value': self._number('light_value', maximum=255, label='光照值')})).pack(side='right')
        sec = self._section(page, '怪物自动重置', 'set_auto_reset', 5)
        row = ttk.Frame(sec)
        row.grid(row=0, column=0, sticky='ew')
        self._button(row, '开启自动重置', 'set_auto_reset', (lambda: {'enabled': True})).pack(side='left')
        self._button(row, '关闭自动重置', 'set_auto_reset', (lambda: {'enabled': False})).pack(side='left', padx=10)
        for index, (action, title, prefix) in enumerate((('set_world_weight', '世界权重', 'world'), ('set_scene_weight', '当前场景权重', 'scene'))):
            sec = self._section(page, title, action, 6 + index)
            row = self._integer_entry(sec, '极品附加点数', f'{prefix}_category', '1')
            ttk.Label(row, text='1–8', style='Muted.TLabel').pack(side='left', padx=12)
            row = self._integer_entry(sec, '权重值', f'{prefix}_weight', '100', row=1)
            ttk.Label(row, text='0–65535', style='Muted.TLabel').pack(side='left', padx=12)
            self._button(row, f'设置{title}', action, (lambda prefix=prefix: {'category': self._number(f'{prefix}_category', minimum=1, maximum=8, label='极品附加点数'), 'weight': self._number(f'{prefix}_weight', maximum=65535, label='权重')})).pack(side='right')
        sec = self._section(page, '重置世界权重', 'reset_world_weights', 8)
        self._button(sec, '重置世界权重', 'reset_world_weights').grid(row=0, column=0, sticky='w')
        sec = self._section(page, '重置当前场景权重', 'reset_scene_weights', 9)
        self._button(sec, '重置当前场景权重', 'reset_scene_weights').grid(row=0, column=0, sticky='w')
        for index, (action, title) in enumerate((('show_world_weights', '查看世界极品点数权重'), ('show_scene_weights', '查看当前场景极品点数权重'))):
            sec = self._section(page, title, action, 10 + index)
            self._button(sec, title, action).grid(row=0, column=0, sticky='w')
            ttk.Label(sec, text='查询结果会显示在游戏聊天窗口。', style='Muted.TLabel').grid(row=1, column=0, sticky='w', pady=(8, 0))

    def _color(self) -> str:
        value = str(self.variables['argb_color'].get()).strip().upper()
        if value.startswith('0X'):
            value = value[2:]
        elif value.startswith('#'):
            value = value[1:]
        if len(value) == 8:
            if any((char not in '0123456789ABCDEF' for char in value)):
                raise ValueError('颜色需要填写 8 位十六进制 ARGB，例如 FFFFFFFF。')
        return value

    def _toggle_log(self) -> None:
        if self.log_frame.winfo_ismapped():
            self.log_frame.grid_remove()
            return
        self.log_frame.grid()

    def _log(self, message: str, *, error: bool=False) -> None:
        self.logger.error(message) if error else self.logger.info(message)
        self.log_box.configure(state='normal')
        self.log_box.insert('end', f'{datetime.now():%H:%M:%S}  {message}\n')
        if int(self.log_box.index('end-1c').split('.')[0]) > 300:
            self.log_box.delete('1.0', '51.0')
        self.log_box.see('end')
        self.log_box.configure(state='disabled')

    def _sync_controls(self) -> None:
        connected = bool(self.snapshot.get('connected'))
        gm = bool(self.snapshot.get('gm_enabled'))
        self.connect_button.configure(state='disabled' if self.busy else 'normal', text='重新连接' if connected else '连接游戏')
        self.refresh_button.configure(state='normal' if connected and not self.busy else 'disabled')
        toggle_action = 'disable_gm' if gm else 'enable_gm'
        self.enable_button.configure(state='normal' if connected and not self.busy and toggle_action in self.capabilities else 'disabled', text='关闭 GM' if gm else '开启 GM')
        for button, action, needs_gm in self.action_buttons:
            usable = connected and not self.busy and action in self.capabilities and (gm or not needs_gm)
            button.configure(state='normal' if usable else 'disabled')
        boost_editable = connected and not self.busy and 'configure_class_boosts' in self.capabilities
        for check in self.class_durability_check, self.class_mana_check, self.class_fire_check, self.class_cooldown_check, self.class_normal_damage_check, *self.class_ring_checks.values():
            check.configure(state='normal' if boost_editable else 'disabled')
        self.class_normal_aggro_check.configure(state='normal' if connected and gm and not self.busy and 'set_normal_aggro' in self.capabilities else 'disabled')
        self.class_summon_combo.configure(state='readonly' if boost_editable else 'disabled')
        self.class_attack_combo.configure(state='normal' if connected and not self.busy and 'set_attack_speed' in self.capabilities else 'disabled')
        expanded_pages = self._expanded_warehouse_pages(self.snapshot)
        expanded_usable = connected and gm and not self.busy and 'open_service' in self.capabilities and expanded_pages is not None and expanded_pages > 0
        self.expanded_warehouse_button.configure(state='normal' if expanded_usable else 'disabled')
        expand_usable = connected and gm and not self.busy and 'expand_warehouse' in self.capabilities and expanded_pages is not None and expanded_pages < 6
        self.expand_warehouse_button.configure(state='normal' if expand_usable else 'disabled')
        self.combat_skill_combo.configure(state='readonly' if connected and not self.busy else 'disabled')
        self.skill_fallback_check.configure(state='normal' if connected and not self.busy else 'disabled')
        automation_running = bool((self.snapshot.get('automation') or {}).get('running'))
        if hasattr(self, 'automation_start_button'):
            try:
                previewed = self.automation_preview_key == self._automation_key(self._automation_config())
            except ValueError:
                previewed = False
            can_start = connected and not self.busy and not automation_running and previewed and 'start_automation' in self.capabilities
            self.automation_start_button.configure(state='normal' if can_start else 'disabled')
            self.automation_stop_button.configure(state='normal' if connected and not self.busy and automation_running and 'stop_automation' in self.capabilities else 'disabled')
            self.automation_roam_check.configure(state='normal' if self.automation_variables['attack_enabled'].get() else 'disabled')
        for button in self.catalog_selection_buttons.values():
            button.configure(state='normal' if connected and not self.busy and self.item_catalog else 'disabled')
        current = set(self.notebook.tabs())
        for title, page, operations in self.pages:
            supported = not operations or connected and bool(self.capabilities.intersection(operations.split()))
            if supported:
                self.notebook.add(page, text=title)
            else:
                if supported:
                    continue
                if str(page) in current:
                    self.notebook.hide(page)
        for operations, section in self.capability_sections:
            if self.capabilities.intersection(operations.split()):
                section.grid()
            else:
                section.grid_remove()
        self._sync_affix_controls()
        if self.busy:
            self.progress.start(12)
            return
        self.progress.stop()

    @staticmethod
    def _rate_value(snapshot: dict[str, Any], action: str) -> tuple[int | None, str]:
        rates = snapshot.get('rates')
        if not isinstance(rates, dict):
            return (None, '当前连接未提供倍率验证结果。')
        warning = str(rates.get('warning') or '').strip()
        if rates.get('verified') is not True:
            return None, warning or '游戏倍率尚未验证。'
        key, maximum = ('exp_multiplier', 100) if action == 'set_exp_rate' else ('drop_multiplier', 10)
        value = rates.get(key)
        if type(value) is int:
            if 1 <= value:
                if not value <= maximum:
                    return None, warning or '游戏倍率读回无效。'
        if not rates.get('active'):
            if value != 1:
                return None, warning or '倍率激活状态与读回值不一致。'
        return value, warning

    def _apply_rates(self, snapshot: dict[str, Any]) -> None:
        if not snapshot.get('connected'):
            rates = snapshot.get('rates') or {}
            warning = str(rates.get('warning') or '').strip() if isinstance(rates, dict) else ''
            for variable in self.rate_status.values():
                variable.set('当前生效：未知（未连接）' + ('\n' + warning if warning else ''))
            return
        for action, variable in self.rate_status.items():
            value, warning = self._rate_value(snapshot, action)
            if value is None:
                message = '当前生效：未知（尚未验证）'
            else:
                scope = '当前角色临时效果' if snapshot['rates'].get('active') else '原版结算'
                message = f'当前生效：{value} 倍（{scope}，已验证）'
            if warning:
                message += '\n' + warning
            variable.set(message)

    @classmethod
    def _rate_result_message(cls, action: str, requested: Any, snapshot: dict[str, Any]) -> str:
        name = '杀怪经验倍率' if action == 'set_exp_rate' else '怪物掉落概率倍率'
        if not snapshot.get('connected'):
            return f'{name}请求已发送；连接已断开，当前生效值未知。'
        value, warning = cls._rate_value(snapshot, action)
        if value is None:
            return f'{name}请求已发送，尚未确认生效。' + (' ' + warning if warning else '')
        if value != requested:
            message = f'{name}设置结果与请求不一致；已验证游戏当前为 {value} 倍。'
        elif snapshot['rates'].get('active'):
            message = f'{name}当前生效 {value} 倍，已读取确认。'
        else:
            message = f'{name}当前为 {value} 倍（原版结算），已读取确认。'
        return message + (' ' + warning if warning else '')

    @staticmethod
    def _expanded_warehouse_pages(snapshot: dict[str, Any]) -> int | None:
        services = snapshot.get('services')
        expanded = services.get('expanded_warehouse') if isinstance(services, dict) else None
        if isinstance(expanded, dict) and expanded.get('verified') is True:
            pages = expanded.get('pages')
            if type(pages) is int:
                if 0 <= pages:
                    if pages <= 6:
                        return pages

    def _apply_services(self, snapshot: dict[str, Any]) -> None:
        if not snapshot.get('connected'):
            self.repair_details.set('未连接，装备耐久未知。')
            self.expanded_warehouse_details.set('未连接，扩展仓库解锁状态未知。')
            return
        services = snapshot.get('services')
        repair = services.get('repair') if isinstance(services, dict) else None
        if not isinstance(repair, dict):
            repair = {}
        details = []
        if repair.get('verified') is True:
            for key, pattern in (('equipped_count', '当前穿戴 {} 件'), ('damaged_count', '待修复 {} 件'), ('cost', '原版修理费用：{} 金币')):
                value = repair.get(key)
                if type(value) is not int:
                    continue
                if value >= 0:
                    details.append(pattern.format(value))
        elif repair.get('verified') is False:
            details.append('装备耐久尚未确认')
        warning = repair.get('warning')
        if isinstance(warning, str) and warning.strip():
            details.append(warning.strip())
        self.repair_details.set(' · '.join(details))
        pages = self._expanded_warehouse_pages(snapshot)
        if pages == 0:
            message = '扩展仓库尚未解锁，可点击「扩容一页」。'
        elif pages == 6:
            message = '扩展仓库已解锁 6 页（216 格），已达到上限。'
        elif pages is not None:
            message = f'扩展仓库已解锁 {pages} 页，可在原版窗口手工存取。'
        else:
            message = '扩展仓库解锁状态未确认，请刷新后重试。'
        expanded = services.get('expanded_warehouse') if isinstance(services, dict) else None
        warning = expanded.get('warning') if isinstance(expanded, dict) else None
        if isinstance(warning, str) and warning.strip():
            message += ' ' + warning.strip()
        self.expanded_warehouse_details.set(message)

    def _apply_snapshot(self, snapshot: dict[str, Any], catalogs: dict | None=None, *, notice_automation: bool=False) -> None:
        previous_identity = self.snapshot.get('actor_identity')
        self.snapshot = snapshot or {}
        self.capabilities = set(self.snapshot.get('capabilities') or [])
        connected = bool(self.snapshot.get('connected'))
        current_identity = self.snapshot.get('actor_identity')
        if connected:
            if previous_identity is not None and current_identity is not None and tuple(previous_identity) != tuple(current_identity):
                self._clear_affix_equipment()
        gm = bool(self.snapshot.get('gm_enabled'))
        player = self.snapshot.get('player') or {}
        if connected:
            self.connection_status.set(f'已连接 · {'GM 已开启' if gm else 'GM 已关闭'} · 客户端 {self.snapshot.get('pid', '—')} / 服务端 {self.snapshot.get('server_pid', '—')}')
            name = player.get('name') or '当前角色'
            job = f' · {player['job_name']}' if player.get('job_name') else ''
            self.player_title.set(f'{name}{job}    等级 {player.get('level', '—')}')
            def formatted(value: Any) -> str:
                if isinstance(value, int):
                    return f'{value:,}'
                return str(value if value is not None else '—')

            details = f'经验 {formatted(player.get('exp'))} / {formatted(player.get('max_exp'))}    普通金币 {formatted(player.get('gold'))}    绑定金币 {formatted(player.get('bound_gold'))}\n生命 {formatted(player.get('hp'))} / {formatted(player.get('max_hp'))}    魔法 {formatted(player.get('mp'))} / {formatted(player.get('max_mp'))}'
            if all((player.get(key) is not None for key in ('map', 'x', 'y'))):
                details += f'    地图 {player['map']} ({player['x']}, {player['y']})'
            self.player_details.set(details)
        else:
            self.connection_status.set('未连接 · 请进入游戏角色后连接')
            self.player_title.set('等待连接角色')
            self.player_details.set('角色退出或游戏重启后，请重新连接。')
        names = {'set_level': '设置等级', 'add_exp': '增加经验', 'add_gold': '增加金币', 'set_exp_rate': '杀怪经验倍率', 'set_drop_rate': '怪物掉落概率倍率', 'heal': '恢复状态', 'invincible': '无敌', 'give_item': '获取物品', 'repair_equipment': '修复穿戴装备', 'read_equipment': '读取背包装备词缀', 'write_equipment_affixes': '编辑装备词缀', 'open_service': '原地便捷窗口', 'expand_warehouse': '扩展仓库扩容', 'learn_skill': '学习技能', 'unlock_all_skills': '一键解锁本职技能', 'configure_class_boosts': '职业强化', 'set_life_skill': '生活技能', 'spawn_monster': '生成怪物', 'teleport': '地图传送', 'set_speed': '移动速度', 'clear_monsters': '清理怪物', 'summon_pet': '召唤宠物', 'set_material_grade': '素材等级', 'set_quest': '任务进度', 'set_appearance': '外观', 'set_colors': '颜色', 'set_light': '光照', 'set_auto_reset': '怪物自动重置', 'set_world_weight': '世界权重', 'set_scene_weight': '场景权重', 'reset_world_weights': '重置世界权重', 'reset_scene_weights': '重置场景权重', 'show_world_weights': '查看世界权重', 'show_scene_weights': '查看场景权重', 'backup': '存档备份', 'start_automation': '自动打怪 / 拾取', 'automation_preview': '掉落筛选预览'}
        supported = [names[key] for key in names if key in self.capabilities]
        self.support_label.configure(text='当前可用：' + '、'.join(supported) if supported else '连接后会显示当前版本实际支持的能力。')
        if catalogs is not None:
            self.item_catalog = [dict(row) for row in catalogs.get('items') or [] if isinstance(row, dict) if 'id' in row if readable_name(row.get('name'))]
            for key, picker in self.catalog_pickers:
                entries = catalogs.get('items' if key == 'materials' else key) or []
                if key == 'materials':
                    entries = [row for row in entries if row.get('type') == 10 if type(row.get('subtype')) is int if row['subtype'] % 2 == 0]
                if key in ('items', 'materials'):
                    entries = [row for row in entries if str(row.get('name', '')).strip() if set(str(row['name']).strip()) - {'?', '？', '�'}]
                elif key == 'monsters':
                    entries = [row for row in entries if str(row.get('id', '')).isdigit() if int(row['id']) < 10000]
                elif key == 'skills':
                    if player.get('job') is not None:
                        original_entries = entries
                        previous = picker.selected_entry()
                        entries = [row for row in entries if str(row.get('job')) == str(player['job'])]
                        if original_entries and previous:
                            if not any((str(row.get('id')) == str(previous.get('id')) for row in entries)):
                                picker.value.set('')
                picker.set_catalog(entries)
                if key == 'skills':
                    self._update_skill_requirement(picker)
                    continue
                if key != 'events':
                    continue
                picker.hint.configure(text=f'当前包 {len(picker.entries)} 条活动定义，仅供查看。')
                if picker.labels and not picker.value.get():
                    picker.value.set(next(iter(picker.labels)))
                self._update_event_details(picker)
                continue
        self._apply_rates(self.snapshot)
        self._apply_services(self.snapshot)
        self._apply_class_boosts(self.snapshot)
        self._update_combat_skills(self.snapshot)
        self._apply_automation(self.snapshot, notify=notice_automation)
        if hasattr(self, 'life_skill_status'):
            from content_catalog import LIFE_SKILL_NAMES
            rows = player.get('life_skills')
            self.life_skill_status.set('；'.join((f'{LIFE_SKILL_NAMES[row['index']]} {row['level']}级 / {row['experience']}经验' for row in rows)) if rows else '当前等级与经验：尚未确认。')
        for attribute in ('tools_window', 'automation_options_window', 'monster_tools_window'):
            window = getattr(self, attribute, None)
            if window is None:
                continue
            if window.winfo_exists():
                window.sync(self.snapshot)
        self._sync_controls()

    @staticmethod
    def _needs_connection_maintenance(snapshot: dict[str, Any]) -> bool:
        rates = snapshot.get('rates')
        services = snapshot.get('services')
        expanded = services.get('expanded_warehouse') if isinstance(services, dict) else None
        remote = expanded.get('remote') if isinstance(expanded, dict) else None
        boosts = snapshot.get('class_boosts')
        return bool(isinstance(rates, dict) and rates.get('active') or isinstance(remote, dict) and (remote.get('active') or remote.get('installed')) or isinstance(boosts, dict) and (boosts.get('active') or boosts.get('installed')))

    def _worker(self) -> None:
        worker_snapshot = {}
        last_rates_maintenance = 0.0
        while True:
            try:
                boosts, _ = self._class_boost_state(worker_snapshot)
                interval = (boosts or {}).get('attack_interval_ms', 0)
                if boosts is not None and type(interval) is int:
                    pass
                timeout = interval if ATTACK_INTERVAL_MIN_MS <= interval <= ATTACK_INTERVAL_MAX_MS else max(0.02, min(0.1, interval / 5000)) if (worker_snapshot.get('automation') or {}).get('running') else 0.25
                job = self.jobs.get(timeout=timeout)
            except queue.Empty:
                if self.backend is not None and worker_snapshot.get('connected'):
                    if not (worker_snapshot.get('automation') or {}).get('running'):
                        if (worker_snapshot.get('monster_waves') or {}).get('running'):
                            try:
                                tick_result = self.backend.automation_tick()
                                if isinstance(tick_result, dict):
                                    snapshot = tick_result.get('snapshot', tick_result)
                                    if isinstance(snapshot, dict):
                                        worker_snapshot = snapshot
                                        self.results.put(('automation_tick', snapshot))
                            except Exception as exc:
                                try:
                                    self.backend.execute('stop_automation')
                                    self.backend.execute('stop_monster_waves')
                                except Exception:
                                    pass
                                worker_snapshot = dict(worker_snapshot, automation={'running': False, 'status': str(exc)}, monster_waves={'running': False, 'status': str(exc)})
                                self.results.put(('automation_error', str(exc), worker_snapshot))
                            worker_snapshot = dict(worker_snapshot, automation={'running': False, 'status': str(exc)}, monster_waves={'running': False, 'status': str(exc)})
                            self.results.put(('automation_error', str(exc), worker_snapshot))
                            exc = None
                            del exc, exc
                            exc = None
                        elif self.backend is not None and worker_snapshot.get('connected') and self._needs_connection_maintenance(worker_snapshot) and time.monotonic() - last_rates_maintenance >= 1:
                            last_rates_maintenance = time.monotonic()
                            try:
                                maintained = self.backend.maintain_rates()
                                snapshot = maintained.get('snapshot', maintained) if isinstance(maintained, dict) else None
                                if not isinstance(snapshot, dict):
                                    raise RuntimeError('后台临时功能校验未返回角色状态')
                                worker_snapshot = snapshot
                                self.results.put(('automation_tick', snapshot))
                            except Exception as exc:
                                warning = f'临时功能生存期校验失败，请重新连接：{exc}'
                                worker_snapshot = dict(worker_snapshot, connected=False, gm_enabled=False, rates={'active': False, 'verified': False, 'warning': warning}, class_boosts={'active': False, 'verified': False, 'warning': warning})
                                self.results.put(('rates_maintenance_error', warning, worker_snapshot))
            if job is None:
                if self.backend is not None:
                    try:
                        self.backend.close()
                    except Exception as exc:
                        self.logger.error('关闭助手连接失败：%s', exc)
                        self.results.put(('close_error', str(exc)))
                self.results.put(('closed',))
                return
            operation, label, params, silent = job
            try:
                if self.backend is None:
                    self.backend = BackMirGM(self.game_root)
                if operation == 'connect':
                    snapshot = self.backend.connect()
                    result = {'message': snapshot.get('message') or '连接成功。'}
                elif operation == 'refresh':
                    snapshot = self.backend.refresh()
                    result = {}
                else:
                    if operation in ('automation_preview', 'start_automation') and isinstance(params.get('config'), dict):
                        config_action = 'configure_automation_hot' if (worker_snapshot.get('automation') or {}).get('running') else 'configure_automation'
                        self.backend.execute(config_action, config=params['config'])
                        operation_params = {key: value for key, value in params.items() if key != 'config'}
                    else:
                        operation_params = params
                    result = self.backend.execute(operation, **operation_params) or {}
                    if operation == 'automation_preview':
                        result = dict(result, automation_preview_config=params.get('config'))
                    snapshot = result.get('snapshot')
                    if not isinstance(snapshot, dict):
                        pass
                    if operation in self.rate_status:
                        result = dict(result, _ui_rate_action=operation, _ui_rate_requested=params.get('multiplier'))
                    if operation in ('configure_class_boosts', 'reset_class_boosts', 'set_attack_speed', 'set_speed', 'set_normal_aggro'):
                        result = dict(result, _ui_boost_action=operation, _ui_boost_requested=dict(params))
                    if operation in ('read_equipment', 'write_equipment_affixes'):
                        result = dict(result, _ui_affix_action=operation)
            except Exception as exc:
                failure_snapshot = None
                if (operation in self.rate_status or operation in ('configure_class_boosts', 'reset_class_boosts', 'set_attack_speed', 'set_speed', 'set_normal_aggro', 'read_equipment', 'write_equipment_affixes')) and self.backend is not None:
                    try:
                        failure_snapshot = self.backend.refresh()
                        worker_snapshot = failure_snapshot
                    except Exception:
                        pass
                result = {'_ui_action': operation, '_ui_error': str(exc), 'confirmed': False, '_ui_actor_identity': copy.deepcopy(params.get('expected_actor_identity')), 'message': f'{label}失败：{exc}'}
                self.results.put((False, label, result, failure_snapshot, None, silent))
            result = dict(result, _ui_action=operation, _ui_actor_identity=copy.deepcopy(params.get('expected_actor_identity')))
            if result.get('confirmed') is False:
                detail = result.get('warning') or result.get('message') or '请重新读取后确认结果。'
                result = dict(result, _ui_unconfirmed=True, message=f'{label}未确认：{detail}')
            worker_snapshot = snapshot
            catalogs = dict(self.backend.catalogs or {})
            self.results.put((True, label, result, snapshot, catalogs, silent))
        worker_snapshot = dict(worker_snapshot, automation={'running': False, 'status': str(exc)}, monster_waves={'running': False, 'status': str(exc)})
        self.results.put(('automation_error', str(exc), worker_snapshot))
        exc = None
        del exc, exc
        exc = None
        if self.backend is not None and worker_snapshot.get('connected') and self._needs_connection_maintenance(worker_snapshot) and time.monotonic() - last_rates_maintenance >= 1:
            last_rates_maintenance = time.monotonic()
            try:
                maintained = self.backend.maintain_rates()
                snapshot = maintained.get('snapshot', maintained) if isinstance(maintained, dict) else None
                if not isinstance(snapshot, dict):
                    raise RuntimeError('后台临时功能校验未返回角色状态')
                worker_snapshot = snapshot
                self.results.put(('automation_tick', snapshot))
            except Exception as exc:
                warning = f'临时功能生存期校验失败，请重新连接：{exc}'
                worker_snapshot = dict(worker_snapshot, connected=False, gm_enabled=False, rates={'active': False, 'verified': False, 'warning': warning}, class_boosts={'active': False, 'verified': False, 'warning': warning})
                self.results.put(('rates_maintenance_error', warning, worker_snapshot))
        result = {'_ui_action': operation, '_ui_error': str(exc), 'confirmed': False, '_ui_actor_identity': copy.deepcopy(params.get('expected_actor_identity')), 'message': f'{label}失败：{exc}'}
        self.results.put((False, label, result, failure_snapshot, None, silent))
        exc = None
        del exc, exc
        exc = None

    def _notify_action_result(self, action: str, result: dict) -> None:
        for attribute, method in (('tools_window', 'apply_result'), ('equipment_workbench_window', 'accept_result'), ('automation_options_window', 'accept_result'), ('monster_tools_window', 'accept_result')):
            window = getattr(self, attribute, None)
            if window is None:
                continue
            if window.winfo_exists():
                getattr(window, method)(action, result)
        if '_ui_error' in result or result.get('confirmed') is False:
            if action in ('read_equipment', 'write_equipment_affixes'):
                if self._affix_window_exists():
                    if not result.get('_ui_rejected'):
                        self.affix_readback_required = True
                    message = result.get('message') or result.get('_ui_error') or '装备操作未确认，请重新读取。'
                    if self.affix_equipment and self.affix_readback_required:
                        message += ' 已保留上次读取的列表；最新状态未确认，请重新读取装备后继续修改。'
                    self.affix_result.set(message)

    def _reject_action(self, action: str, label: str, reason: str, params: dict | None=None) -> bool:
        message = f'{label}未提交：{reason}'
        result = {'_ui_action': action, '_ui_error': reason, '_ui_rejected': True, 'confirmed': False, 'message': message, '_ui_actor_identity': copy.deepcopy((params or {}).get('expected_actor_identity'))}
        self.status.set(message)
        self._notify_action_result(action, result)
        self._log(message, error=True)
        return False

    def _submit(self, operation: str, label: str, params: dict | None=None, *, silent: bool=False) -> bool:
        if self.busy or self.closing:
            return self._reject_action(operation, label, '助手正在执行另一项操作，请等待完成后再试。', params)
        params = dict(params or {})
        identity = self.snapshot.get('actor_identity')
        if self.snapshot.get('connected') and identity and operation not in ('connect', 'refresh'):
            params.setdefault('expected_actor_identity', list(identity))
        self.busy = True
        if not silent:
            self.status.set(f'正在{label}…')
            def public(value):
                if isinstance(value, dict):
                    return {key: public(item) for key, item in value.items() if not key.startswith('expected_') if key not in ('raw_item_snapshot', 'context_pointer', 'item_pointer', 'bag_raw')}
                if isinstance(value, list):
                    return [public(item) for item in value]
                return value

            shown = public(params)
            self._log(f'{label}：开始' + (f'，参数 {json.dumps(shown, ensure_ascii=False)}' if shown else ''))
        self._sync_controls()
        self.jobs.put((operation, label, params or {}, silent))
        return True

    def _connect(self) -> None:
        self._submit('connect', '连接游戏')

    def _toggle_gm(self) -> None:
        if self.snapshot.get('gm_enabled'):
            self._execute('disable_gm', '关闭 GM')
            return
        self._execute('enable_gm', '开启 GM')

    def _refresh(self, silent: bool=True) -> None:
        self._submit('refresh', '刷新角色', silent=silent)

    def _execute(self, action: str, label: str, **params: Any) -> bool:
        if action not in self.capabilities:
            return self._reject_action(action, label, '当前连接未提供这项能力，请重新连接。', params)
        return self._submit(action, label, params)

    def _form_action(self, action: str, label: str, params: Callable[[], dict] | None) -> None:
        try:
            self._execute(action, label, **params() if params else {})
            return
        except ValueError as exc:
            self.status.set(str(exc))
            self._log(str(exc), error=True)

    def _drain_results(self) -> None:
        while True:
            try:
                payload = self.results.get_nowait()
            except queue.Empty:
                break
            if payload == ('closed',):
                self.progress.stop()
                self.destroy()
                return
            if payload[0] == 'close_error':
                self.closing = self.busy = False
                message = '关闭尚未完成，已保留游戏连接，请稍后重试：' + str(payload[1])
                self.status.set(message)
                self._log(message, error=True)
                self._sync_controls()
                continue
            if self.closing:
                continue
            if payload[0] == 'automation_tick':
                self._apply_snapshot(payload[1], notice_automation=True)
                continue
            if payload[0] == 'automation_error':
                self._apply_snapshot(payload[2])
                message = f'挂机已停止：{payload[1]}'
                self.status.set(message)
                self._log(message, error=True)
                continue
            if payload[0] == 'rates_maintenance_error':
                self._apply_snapshot(payload[2])
                self.status.set(payload[1])
                self._log(payload[1], error=True)
                continue
            success, label, result, snapshot, catalogs, silent = payload
            self.busy = False
            if success:
                self.last_auto_error = ''
                if label == '连接游戏':
                    self.automation_config_loaded = False
                    self.automation_preview_key = None
                    self._reset_class_boost_inputs()
                    self._clear_affix_equipment('已重新连接，请读取装备。')
                preview_config = result.get('automation_preview_config')
                if isinstance(preview_config, dict):
                    self.automation_preview_key = self._automation_key(preview_config)
                    self.automation_preview_rows = None
                self._apply_snapshot(snapshot, catalogs)
                action = result.get('_ui_action', result.get('_tool_action', ''))
                self._notify_action_result(action, result)
                if result.get('_ui_affix_action') in ('read_equipment', 'write_equipment_affixes') and self._affix_window_exists() and result.get('confirmed') is not False and not self._apply_affix_equipment(result.get('equipment')):
                    result = dict(result, message='装备词缀尚未完整读回，请重新读取后确认。')
                if not silent:
                    message = result.get('message') or result.get('detail') or f'{label}完成。'
                    if result.get('_ui_rate_action') in self.rate_status:
                        message = self._rate_result_message(result['_ui_rate_action'], result.get('_ui_rate_requested'), snapshot)
                    if result.get('_ui_boost_action') in ('configure_class_boosts', 'reset_class_boosts', 'set_attack_speed', 'set_speed', 'set_normal_aggro'):
                        message = self._class_boost_result_message(result['_ui_boost_action'], result.get('_ui_boost_requested') or {}, snapshot, str(message))
                    if isinstance(message, (dict, list)):
                        message = json.dumps(message, ensure_ascii=False)
                    if label == '备份存档' and result.get('path'):
                        message = f'已备份：{result['path']}'
                    self.status.set(str(message))
                    self._log(str(message))
                    if result.get('_ui_affix_action') in ('read_equipment', 'write_equipment_affixes') and self._affix_window_exists() and self.affix_equipment:
                        self.affix_result.set(str(message))
            else:
                if isinstance(snapshot, dict):
                    self._apply_snapshot(snapshot)
                if isinstance(result, dict):
                    action = result.get('_ui_action', '')
                    message = result.get('message') or f'{label}失败：{result.get('_ui_error', '未知错误')}'
                else:
                    action = ''
                    message = f'{label}失败：{result}'
                    result = {'_ui_action': action, '_ui_error': str(result), 'confirmed': False, 'message': message}
                self._notify_action_result(action, result)
                self.status.set(message)
                if not silent or message != self.last_auto_error:
                    self._log(message, error=True)
                self.last_auto_error = message if silent else ''
                if label in ('连接游戏', '刷新角色'):
                    disconnected = dict(self.snapshot, connected=False, gm_enabled=False)
                    self._apply_snapshot(disconnected)
            self._sync_controls()
            continue
        self.after(80, self._drain_results)

    def _auto_tick(self) -> None:
        if self.closing:
            return
        if self.auto_refresh.get() and self.snapshot.get('connected') and not self.busy:
            self._refresh(True)
        self.after(3000, self._auto_tick)

    def _close(self) -> None:
        if self.closing:
            return
        self.closing = True
        self.busy = True
        self.status.set('正在关闭助手连接…')
        self._sync_controls()
        self.jobs.put(None)


def main() -> None:
    parser = argparse.ArgumentParser(description='BackMir 本地 GM 助手')
    parser.add_argument('--root', help='游戏根目录；默认自动识别')
    parser.add_argument('--connect', action='store_true', help='打开后自动执行只读连接')
    args = parser.parse_args()
    app = GMPanel(find_game_root(args.root))
    if args.connect:
        app.after(300, app._connect)
    app.mainloop()

if __name__ == '__main__':
    main()
# WARNING: Decompyle incomplete
