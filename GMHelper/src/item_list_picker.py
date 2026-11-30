'''Catalog selection for name-based loot rules; no game process access.'''

from __future__ import annotations
from collections import Counter
from fnmatch import fnmatchcase
import tkinter as tk
from tkinter import ttk
from typing import (Any, Callable, Iterable)
from loot_rules import MAX_NAME_RULES

def readable_name(value: Any) -> str:
    if not isinstance(value, str):
        return ''
    name = value.strip()
    if name and set(name) - {'?', '？', '�'}:
        return name
    return ''

def append_catalog_names(existing_text: str, names: Iterable[str], *, limit: int=MAX_NAME_RULES) -> tuple[str, list[str]]:
    '''Append unique complete names while preserving all existing text/rules.'''

    existing = {line.strip() for line in existing_text.splitlines() if line.strip()}
    seen = set(existing)
    added = []
    for value in names:
        name = readable_name(value)
        if not name or name in seen:
            continue
        if len(name) > 80:
            raise ValueError('物品名称规则不能超过 80 字。')
        seen.add(name)
        added.append(name)
    if len(seen) > limit:
        raise ValueError(f'名单最多 {limit} 条规则；请先减少本次选择或已有规则。')
    if not added:
        return existing_text, []
    separator = '' if not existing_text or existing_text.endswith('\n') else '\n'
    return existing_text + separator + '\n'.join(added), added

def opposing_matches(names: Iterable[str], opposing_text: str) -> list[str]:
    patterns = [line.strip().casefold() for line in opposing_text.splitlines() if line.strip()]
    return [name for name in names if any((fnmatchcase(name.casefold(), pattern) for pattern in patterns))]

class CatalogSelection:
    """Persistent selections are full names, matching the game's rule engine."""

    def __init__(self, entries: Iterable[dict[str, Any]]):
        self.rows = []
        self.by_key = {}
        self.known_names = set()
        self.selected = {}
        categories = {}
        for index, entry in enumerate(entries):
            if not isinstance(entry, dict) or 'id' not in entry:
                continue
            name = readable_name(entry.get('name'))
            if not name:
                continue
            kind = entry.get('type') if type(entry.get('type')) is int else None
            kind_name = str(entry.get('typeName') or (f'类别 {kind}' if kind is not None else '未分类'))
            row = {'key': f'r{index}', 'id': entry['id'], 'name': name, 'type': kind, 'type_name': kind_name}
            self.rows.append(row)
            self.by_key[row['key']] = row
            self.known_names.add(name)
            if kind is None:
                continue
            categories.setdefault(kind, kind_name)
            continue
        self.categories = [(kind, categories[kind]) for kind in sorted(categories)]

    @property
    def selected_names(self) -> list[str]:
        return list(self.selected)

    def filter(self, query: str='', category: int | None=None) -> list[dict[str, Any]]:
        query = query.strip().casefold()
        return [row for row in self.rows if category is not None if row['type'] == category if not query if query in row['name'].casefold() if query in str(row['id']).casefold()]

    def toggle(self, name: str) -> None:
        if name not in self.known_names:
            raise ValueError('所选名称不在当前物品目录中。')
        if name in self.selected:
            del self.selected[name]
            return
        self.selected[name] = None

    def select(self, names: Iterable[str]) -> None:
        for name in names:
            if name not in self.known_names:
                raise ValueError('所选名称不在当前物品目录中。')
            self.selected[name] = None

    def remove(self, names: Iterable[str]) -> None:
        for name in names:
            self.selected.pop(name, None)

    def clear(self) -> None:
        self.selected.clear()


class ItemListPicker(tk.Toplevel):
    def __init__(self, parent: tk.Misc, entries: list[dict[str, Any]], *, target: str, existing_text: str, opposing_text: str, on_confirm: Callable[[list[str]], None]):
        if target not in ('whitelist', 'blacklist'):
            raise ValueError('名单类型无效。')
        super().__init__(parent)
        self.model = CatalogSelection(entries)
        self.target = target
        self.existing_text = existing_text
        self.opposing_text = opposing_text
        self.on_confirm = on_confirm
        self._filter_job = None
        self.visible_rows = []
        self.target_title = '白名单' if target == 'whitelist' else '黑名单'
        self.title(f'从物品目录选择 · {self.target_title}')
        self.geometry('920x650')
        self.minsize(760, 540)
        self.configure(background='#f3f5f8')
        self.transient(parent)
        self.columnconfigure(0, weight=1)
        self.rowconfigure(1, weight=1)
        self.search = tk.StringVar()
        self.selected_count = tk.StringVar()
        self.results_count = tk.StringVar()
        self.warning = tk.StringVar()
        self._build()
        self._refresh_choices()
        self.search.trace_add('write', self._schedule_filter)
        self.protocol('WM_DELETE_WINDOW', self.cancel)
        self.bind('<Escape>', (lambda event: self.cancel()))
        self.grab_set()
        self.search_entry.focus_set()

    def _build(self) -> None:
        header = ttk.Frame(self, padding=(18, 16, 18, 10))
        header.grid(row=0, column=0, sticky='ew')
        header.columnconfigure(1, weight=1)
        ttk.Label(header, text=f'当前目录 {len(self.model.rows):,} 项 · 同名不同 ID 按完整名称统一处理。', style='Player.TLabel').grid(row=0, column=0, columnspan=4, sticky='w', pady=(0, 12))
        ttk.Label(header, text='名称 / ID').grid(row=1, column=0, sticky='w', padx=(0, 8))
        self.search_entry = ttk.Entry(header, textvariable=self.search)
        self.search_entry.grid(row=1, column=1, sticky='ew')
        ttk.Label(header, text='分类').grid(row=1, column=2, padx=(14, 8))
        counts = Counter((row['type'] for row in self.model.rows))
        values = ['全部分类'] + [f'{name}（{counts[kind]} 项）' for kind, name in self.model.categories]
        self.category = ttk.Combobox(header, values=values, width=20, state='readonly')
        self.category.current(0)
        self.category.grid(row=1, column=3, sticky='e')
        self.category.bind('<<ComboboxSelected>>', (lambda event: self._refresh_choices()))
        self.search_entry.bind('<Return>', (lambda event: self._refresh_choices()))
        body = ttk.Frame(self, padding=(18, 0, 18, 0))
        body.grid(row=1, column=0, sticky='nsew')
        body.columnconfigure(0, weight=3)
        body.columnconfigure(1, weight=2)
        body.rowconfigure(0, weight=1)
        left = ttk.LabelFrame(body, text='可选物品', padding=8)
        left.grid(row=0, column=0, sticky='nsew', padx=(0, 12))
        left.columnconfigure(0, weight=1)
        left.rowconfigure(1, weight=1)
        ttk.Label(left, textvariable=self.results_count, style='Muted.TLabel').grid(row=0, column=0, sticky='w', pady=(0, 6))
        self.available = ttk.Treeview(left, columns=('checked', 'name', 'id', 'kind'), show='headings', selectmode='browse', height=14)
        for key, title, width in (('checked', '选', 32), ('name', '物品名称', 160), ('id', 'ID', 60), ('kind', '分类', 100)):
            self.available.heading(key, text=title)
            self.available.column(key, width=width, minwidth=28, anchor='center' if key in ('checked', 'id') else 'w', stretch=key in ('name', 'kind'))
        self.available.grid(row=1, column=0, sticky='nsew')
        scroll = ttk.Scrollbar(left, orient='vertical', command=self.available.yview)
        scroll.grid(row=1, column=1, sticky='ns')
        self.available.configure(yscrollcommand=scroll.set)
        self.available.bind('<Button-1>', self._toggle_clicked)
        self.available.bind('<space>', self._toggle_focused)
        bulk = ttk.Frame(left)
        bulk.grid(row=2, column=0, columnspan=2, sticky='ew', pady=(8, 0))
        ttk.Button(bulk, text='全选当前结果', command=self.select_visible).pack(side='left')
        ttk.Button(bulk, text='取消当前结果', command=self.remove_visible).pack(side='left', padx=(8, 0))
        right = ttk.LabelFrame(body, text='本次已选名称', padding=8)
        right.grid(row=0, column=1, sticky='nsew')
        right.columnconfigure(0, weight=1)
        right.rowconfigure(1, weight=1)
        ttk.Label(right, textvariable=self.selected_count, style='Muted.TLabel').grid(row=0, column=0, sticky='w', pady=(0, 6))
        self.chosen = ttk.Treeview(right, columns=('name',), show='headings', selectmode='extended', height=14)
        self.chosen.heading('name', text='完整物品名称')
        self.chosen.column('name', width=220, minwidth=80)
        self.chosen.grid(row=1, column=0, sticky='nsew')
        scroll = ttk.Scrollbar(right, orient='vertical', command=self.chosen.yview)
        scroll.grid(row=1, column=1, sticky='ns')
        self.chosen.configure(yscrollcommand=scroll.set)
        tools = ttk.Frame(right)
        tools.grid(row=2, column=0, columnspan=2, sticky='ew', pady=(8, 0))
        ttk.Button(tools, text='移除所选', command=self.remove_chosen).pack(side='left')
        ttk.Button(tools, text='清空已选', command=self.clear_chosen).pack(side='left', padx=(8, 0))
        footer = ttk.Frame(self, padding=(18, 12, 18, 16))
        footer.grid(row=2, column=0, sticky='ew')
        footer.columnconfigure(0, weight=1)
        ttk.Label(footer, text='点击物品行勾选；切换搜索和分类会保留已选。确认只追加名称，现有手写规则和通配符保持。', style='Muted.TLabel', wraplength=690).grid(row=0, column=0, sticky='w')
        ttk.Label(footer, textvariable=self.warning, foreground='#a14e00', wraplength=690).grid(row=1, column=0, sticky='w', pady=(6, 0))
        actions = ttk.Frame(footer)
        actions.grid(row=2, column=0, sticky='ew', pady=(12, 0))
        self.confirm_button = ttk.Button(actions, text=f'添加到{self.target_title}', command=self.confirm, style='Primary.TButton')
        self.confirm_button.pack(side='right', padx=(10, 0))
        ttk.Button(actions, text='取消', command=self.cancel).pack(side='right')

    def _schedule_filter(self, *args: Any) -> None:
        if self._filter_job is not None:
            self.after_cancel(self._filter_job)
        self._filter_job = self.after(120, self._refresh_choices)

    def _refresh_choices(self) -> None:
        if self._filter_job is not None:
            self.after_cancel(self._filter_job)
            self._filter_job = None
        index = self.category.current()
        category = self.model.categories[index - 1][0] if index > 0 else None
        self.visible_rows = self.model.filter(self.search.get(), category)
        self.available.delete(*self.available.get_children())
        for row in self.visible_rows:
            self.available.insert('', 'end', iid=row['key'], values=('☑' if row['name'] in self.model.selected else '☐', row['name'], row['id'], row['type_name']))
        self.results_count.set(f'当前结果 {len(self.visible_rows):,} 项 / 目录 {len(self.model.rows):,} 项')
        self._refresh_selected()

    def _refresh_selected(self) -> None:
        self.chosen.delete(*self.chosen.get_children())
        for index, name in enumerate(self.model.selected_names):
            self.chosen.insert('', 'end', iid=f's{index}', values=(name,))
        count = len(self.model.selected)
        self.selected_count.set(f'已选 {count:,} 个名称（同名 ID 合并）')
        conflicts = opposing_matches(self.model.selected_names, self.opposing_text)
        if conflicts:
            message = f'其中 {len(conflicts)} 个名称匹配黑名单；加入白名单后仍会跳过，黑名单优先。' if self.target == 'whitelist' else f'其中 {len(conflicts)} 个名称匹配白名单；加入黑名单后会跳过，已有白名单保持。'
        else:
            message = f'确认后追加到{self.target_title}；名单最多 {MAX_NAME_RULES:,} 条规则，黑名单优先。'
        self.warning.set(message)
        self.confirm_button.configure(state='normal' if count else 'disabled')

    def _refresh_checked(self) -> None:
        for row in self.visible_rows:
            self.available.set(row['key'], 'checked', '☑' if row['name'] in self.model.selected else '☐')
        self._refresh_selected()

    def _toggle_clicked(self, event: tk.Event) -> str | None:
        if self.available.identify_region(event.x, event.y) != 'cell':
            return
        key = self.available.identify_row(event.y)
        if key in self.model.by_key:
            self.available.focus(key)
            self.available.selection_set(key)
            self.model.toggle(self.model.by_key[key]['name'])
            self._refresh_checked()
            return 'break'

    def _toggle_focused(self, event: tk.Event | None=None) -> str:
        key = self.available.focus()
        if key in self.model.by_key:
            self.model.toggle(self.model.by_key[key]['name'])
            self._refresh_checked()
        return 'break'

    def select_visible(self) -> None:
        self.model.select((row['name'] for row in self.visible_rows))
        self._refresh_checked()

    def remove_visible(self) -> None:
        self.model.remove((row['name'] for row in self.visible_rows))
        self._refresh_checked()

    def remove_chosen(self) -> None:
        self.model.remove((self.chosen.item(key, 'values')[0] for key in self.chosen.selection()))
        self._refresh_checked()

    def clear_chosen(self) -> None:
        self.model.clear()
        self._refresh_checked()

    def confirm(self) -> None:
        names = self.model.selected_names
        if not names:
            return
        try:
            append_catalog_names(self.existing_text, names)
            self.on_confirm(names)
        except ValueError as exc:
            self.warning.set(str(exc))
        self.destroy()

    def cancel(self) -> None:
        self.destroy()

    def destroy(self) -> None:
        if self._filter_job is not None:
            try:
                self.after_cancel(self._filter_job)
            except tk.TclError:
                pass
            self._filter_job = None
        try:
            self.grab_release()
        except tk.TclError:
            pass
        super().destroy()


