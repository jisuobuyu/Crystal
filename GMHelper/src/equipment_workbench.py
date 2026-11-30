'''Equipment workbench plans and portable templates; no process access.'''

from __future__ import annotations
import copy
import json
from pathlib import Path
from equipment_affixes import (AFFIX_DEFINITIONS, SCHEMA_SCRIPT_SHA256, MAX_STARS, schema_for_item, validate_edit, _canonical_affix)
TEMPLATE_FORMAT = 'backmir-equipment-affixes'
TEMPLATE_VERSION = 1

def validate_template(template):
    if isinstance(template, dict):
        if set(template) - {'name', 'format', 'affixes', 'version', 'item_type', 'activate_all', 'script_sha256'}:
            raise ValueError('模板格式不符合当前版本')
    if template.get('format') != TEMPLATE_FORMAT or template.get('version') != TEMPLATE_VERSION or template.get('script_sha256') != SCHEMA_SCRIPT_SHA256:
        raise ValueError('模板词缀定义与当前游戏版本不一致')
    name = template.get('name')
    if not isinstance(name, str) or not name.strip() or len(name) > 80:
        raise ValueError('模板名称需要为 1–80 个字符')
    kind = template.get('item_type')
    if type(kind) is not int or not schema_for_item(kind):
        raise ValueError('模板装备部位未适配')
    rows = template.get('affixes')
    if not isinstance(rows, list) or len(rows) > MAX_STARS:
        raise ValueError('模板最多六条词缀')
    normalized = [_canonical_affix(r, kind) for r in rows]
    if len({r['key'] for r in normalized}) != len(normalized):
        raise ValueError('模板不能有重复种类词缀')
    activate = template.get('activate_all', True)
    if type(activate) is not bool:
        raise ValueError('模板激活状态格式错误')
    return {'format': TEMPLATE_FORMAT, 'version': TEMPLATE_VERSION, 'script_sha256': SCHEMA_SCRIPT_SHA256, 'name': name.strip(), 'item_type': kind, 'affixes': [_spec(r) for r in normalized], 'activate_all': activate}

def _spec(row):
    spec = {k: row[k] for k in ('definition_id', 'tier_index', 'rate', 'dura')}
    if row['range']:
        spec.update(low=row['low'], high=row['high'])
        return spec
    spec['value'] = row['value']
    return spec

def capture_template(equipment, name):
    if not (isinstance(equipment, dict) and equipment.get('editable')):
        raise ValueError('请先选择已经核准的装备')
    from equipment_affixes import decode_context_records
    view = decode_context_records(equipment['records'], equipment['item_type'])
    return validate_template({'format': TEMPLATE_FORMAT, 'version': TEMPLATE_VERSION, 'script_sha256': SCHEMA_SCRIPT_SHA256, 'name': name, 'item_type': equipment['item_type'], 'affixes': [_spec(r) for r in view['affixes']], 'activate_all': True})

def save_template(path, template):
    template = validate_template(template)
    destination = Path(path)
    destination.write_text(json.dumps(template, ensure_ascii=False, indent=2) + '\n', encoding='utf8')
    return destination

def load_template(path):
    source = Path(path)
    if source.stat().st_size > 65536:
        raise ValueError('模板文件过大')
    return validate_template(json.loads(source.read_text(encoding='utf-8-sig')))

def builtin_template(item_type, job):
    '''Use only legal per-position definitions; no invented class modifiers.'''

    if type(job) is int:
        if not 0 <= job <= 3:
            raise ValueError('职业参数错误')
    priority = ((10, 41, 19, 20, 53, 71), (18, 23, 29, 47, 56, 71), (48, 57, 58, 72, 73, 74), (10, 41, 19, 20, 53, 71))[job]
    definitions = schema_for_item(item_type)
    chosen = []
    for key in priority:
        definition = next((d for d in definitions if d['type'] == key), None)
        if definition:
            tier = definition['bounds'][-1]
            chosen.append({'definition_id': definition['id'], 'tier_index': tier['index'], 'value': tier['high'], 'rate': definition['rate'], 'dura': tier['dura']})
    if not chosen:
        for definition in definitions[:MAX_STARS]:
            tier = definition['bounds'][-1]
            chosen.append({'definition_id': definition['id'], 'tier_index': tier['index'], 'value': tier['high'], 'rate': definition['rate'], 'dura': tier['dura']})
    return validate_template({'format': TEMPLATE_FORMAT, 'version': TEMPLATE_VERSION, 'script_sha256': SCHEMA_SCRIPT_SHA256, 'name': ('战士', '法师', '道士', '刺客')[job] + '原版高档词缀', 'item_type': item_type, 'affixes': chosen, 'activate_all': True})

class EquipmentWorkbench:
    def __init__(self, equipment=None):
        self.equipment = {}
        if equipment is not None:
            self.update(equipment)

    def update(self, equipment):
        if not isinstance(equipment, dict) or equipment.get('verified') is not True or not isinstance(equipment.get('items'), list):
            raise ValueError('背包装备读取尚未确认')
        self.equipment = copy.deepcopy(equipment)

    def selected(self, tag):
        rows = [r for r in self.equipment.get('items', []) if r.get('tag') == tag]
        if len(rows) != 1:
            raise ValueError('请选择本人主背包中的装备')
        return copy.deepcopy(rows[0])

    def request(self, tag, **changes):
        row = self.selected(tag)
        result = {'tag': tag, 'expected_context': row['expected_context'], 'expected_item': row['selector']['raw_item_snapshot'], **copy.deepcopy(changes)}
        validate_edit(result, self.equipment)
        return result

    def template_request(self, tag, template):
        template = validate_template(template)
        row = self.selected(tag)
        if row['item_type'] != template['item_type']:
            raise ValueError('模板装备部位与当前装备不同')
        return self.request(tag, final_affixes=template['affixes'], activate_all=template['activate_all'])

    def preview(self, request):
        normalized = validate_edit(request, self.equipment)
        row = self.selected(request['tag'])
        return {'tag': row['tag'], 'name': row['name'], 'before_count': row['stars'], 'after_count': normalized['stars_after'], 'active_count': normalized['active_count'], 'before_records': copy.deepcopy(row['records']), 'after_records': copy.deepcopy(normalized['expected_after_records']), 'request': copy.deepcopy(request), 'normalized': normalized}


def batch_template_requests(equipment, tags, *, template=None, job=None):
    '''Preflight every selected piece before dispatching any template write.

    Portable templates retain their exact position. Class templates are built
    separately for each selected position, rather than copying a weapon-only
    definition onto clothing. The owner executes these ordinary guarded writes
    serially, reading each result and stopping at the first unconfirmed piece.
    This edits selected inventory equipment; it never automatically wears it.
    '''

    if isinstance(tags, (tuple, list)):
        if 1 <= len(tags) <= 80:
            if any((type(tag) is not int for tag in tags)) or len(set(tags)) != len(tags):
                raise ValueError('请选择1–80件不同的本人主背包装备')
    if (template is None) == (job is None):
        raise ValueError('请选择一个导入模板或当前职业模板')
    identity = equipment.get('actor_identity')
    if isinstance(identity, (tuple, list)) and len(identity) == 3:
        if any((type(v) is not int for v in identity)):
            raise ValueError('批量模板需要重新读取当前角色身份')
    workbench = EquipmentWorkbench(equipment)
    portable = validate_template(template) if template is not None else None
    requests = []
    for tag in tags:
        row = workbench.selected(tag)
        chosen = portable if portable is not None else builtin_template(row['item_type'], job)
        request = workbench.template_request(tag, chosen)
        requests.append({**request, 'expected_actor_identity': list(identity)})
    return requests

def batch_lock_requests(equipment, tags, locked):
    '''Capture identities once; owner dispatches each against a fresh bag.'''

    if isinstance(tags, (tuple, list)):
        if 1 <= len(tags) <= 216 and len(set(tags)) == len(tags):
            if any((type(tag) is not int for tag in tags)) or type(locked) is not bool:
                raise ValueError('请选择 1–216 件不同的本人背包装备和目标锁定状态')
    workbench = EquipmentWorkbench(equipment)
    identity = equipment.get('actor_identity')
    if isinstance(identity, (tuple, list)) and len(identity) == 3:
        if any((type(v) is not int for v in identity)):
            raise ValueError('批量锁定需要重新读取当前角色身份')
    result = []
    for tag in tags:
        row = workbench.selected(tag)
        if not row.get('properties', {}).get('locked_verified'):
            raise ValueError('装备锁定状态尚未确认')
        result.append({'tag': tag, 'expected_item': row['selector']['raw_item_snapshot'], 'expected_actor_identity': list(identity), 'changes': {'locked': locked}})
    return result

def batch_identify_requests(equipment, tags):
    '''Capture initial per-item identity; owner runs paid native steps serially.

    These are ordinary identify requests, with full actor identity attached.
    A batch does not waive costs, re-use a stale request, or silently skip an
    invalid selected item. For full identification the owner must read fresh
    after each confirmed step and build the next request from that readback.
    '''

    if isinstance(tags, (tuple, list)):
        if 1 <= len(tags) <= 80 and len(tags) == len(set(tags)):
            if any((type(tag) is not int for tag in tags)):
                raise ValueError('请选择1–80件不同的待鉴定主背包装备')
    workbench = EquipmentWorkbench(equipment)
    identity = equipment.get('actor_identity')
    if isinstance(identity, (tuple, list)) and len(identity) == 3:
        if any((type(v) is not int for v in identity)):
            raise ValueError('批量鉴定需要重新读取当前角色身份')
    from equipment_native import validate_identify
    requests = []
    for tag in tags:
        row = workbench.selected(tag)
        request = {'tag': tag, 'expected_item': row['selector']['raw_item_snapshot'], 'expected_context': row['expected_context']}
        validate_identify(request, equipment)
        requests.append({**request, 'expected_actor_identity': list(identity)})
    return requests

def matching_equipment_tags(equipment, rules):
    '''Preview current owned gear using verified numeric fields, no name guesses.'''

    if isinstance(rules, dict):
        if set(rules) - {'item_types', 'name_query', 'min_affixes', 'min_quality', 'has_potential'}:
            raise ValueError('装备锁定规则包含未知字段')
    types = rules.get('item_types', [])
    minimum = rules.get('min_quality', 0)
    affixes = rules.get('min_affixes', 0)
    potential = rules.get('has_potential')
    query = rules.get('name_query', '')
    if isinstance(types, list) and len(types) == len(set(types)):
        if not any((type(t) is not int or t not in (2, 3, 4, 5, 6, 7, 9, 14, 15, 16, 17) for t in types)) and type(minimum) is int:
            if 0 <= minimum <= 8 and type(affixes) is int:
                if 0 <= affixes <= 6 and (potential is None or not type(potential) is not bool):
                    if not isinstance(query, str) or len(query) > 100:
                        raise ValueError('锁定规则的部位、品质、词缀数量或潜能条件异常')
    workbench = EquipmentWorkbench(equipment)
    matched = []
    for row in workbench.equipment['items']:
        props = row.get('properties', {})
        if types and row['item_type'] not in types:
            pass
        else:
            if query.casefold() not in row['name'].casefold():
                continue
            if not props.get('quality_verified') or props['quality'] < minimum:
                continue
            if affixes:
                if not row.get('editable') or row['stars'] < affixes:
                    continue
            if potential is not None:
                if not props.get('potential_verified') or (props['potential_id'] is not None) != potential:
                    continue
            if props.get('locked_verified'):
                matched.append(row['tag'])
    return matched

def equipment_diff(before, after):
    '''Only decoded, supported properties and canonical Context are compared.'''

    if before.get('tag') != after.get('tag') or before.get('id') != after.get('id'):
        raise ValueError('不能比较两件不同身份的装备')
    bp, ap = before.get('properties', {}), after.get('properties', {})
    names = set(bp.get('allowed_base_fields', [])) | {'sex', 'locked', 'quality', 'potential_id', 'refine_count', 'refine_limit', 'require_value', 'require_packed', 'potential_level', 'legacy_identify_packed', 'potential_change_count'}
    properties = [{'field': name, 'before': bp.get(name), 'after': ap.get(name)} for name in sorted(names) if bp.get(name) != ap.get(name)]
    return {'tag': before['tag'], 'name': after['name'], 'properties': properties, 'affixes_changed': before.get('expected_context') != after.get('expected_context'), 'before_records': copy.deepcopy(before.get('records', [])), 'after_records': copy.deepcopy(after.get('records', []))}

class EquipmentHistory:
    '''Session-only limited undo; new Context allocations remain allocated.

    record runs only after backend native readback confirmed. prepare_undo
    rejects any intervening raw item/Context change or actor change. Inventory
    consumption, item creation, original paid identify and legacy transfer are
    intentionally absent: those are not reversible single-equipment edits.
    '''

    def __init__(self, limit=20):
        self.entries, self.limit = [], max(1, min(int(limit), 100))

    def record(self, action, request, before, after, actor_identity):
        if action not in ('write_equipment_affixes', 'edit_equipment_properties'):
            return
        identity = tuple(actor_identity or ())
        if len(identity) == 3:
            if any((type(v) is not int for v in identity)):
                raise ValueError('装备操作历史需要已确认角色身份')
        diff = equipment_diff(before, after)
        if not diff['properties'] and not diff['affixes_changed']:
            return
        if action == 'write_equipment_affixes':
            affixes = capture_template(before, '撤销前原词缀')['affixes'] if before.get('records') else []
            undo = {'final_affixes': affixes, 'active_count': before['active_count']}
        else:
            changes = {}
            for name in request.get('changes', {}):
                if name == 'remove_requirements':
                    for field in ('require_packed', 'require_value', 'sex'):
                        changes[field] = before['properties'][field]
                else:
                    changes[name] = before['properties'][name]
            for field in diff['properties']:
                if field['field'] in before['properties'].get('allowed_base_fields', []):
                    changes[field['field']] = field['before']
            undo = {'changes': changes, 'upgrade_mode': 'preserve'}
        entry = {'action': action, 'tag': after['tag'], 'actor_identity': identity, 'after_item': after['selector']['raw_item_snapshot'], 'after_context': after['expected_context'], 'undo': undo, 'diff': diff}
        self.entries.append(copy.deepcopy(entry))
        del self.entries[:-self.limit]
        return copy.deepcopy(entry)

    def prepare_undo(self, equipment, actor_identity, index=-1):
        if not self.entries:
            raise ValueError('本次连接没有可撤销的装备操作')
        entry = self.entries[index]
        if tuple(actor_identity or ()) != tuple(entry['actor_identity']):
            raise ValueError('角色已经切换，旧角色操作不能撤销')
        row = EquipmentWorkbench(equipment).selected(entry['tag'])
        if row['selector']['raw_item_snapshot'] != entry['after_item'] or row['expected_context'] != entry['after_context']:
            raise ValueError('装备在操作后又发生变化，无法安全撤销；请重新读取')
        request = {'tag': row['tag'], 'expected_item': row['selector']['raw_item_snapshot'], **copy.deepcopy(entry['undo'])}
        if entry['action'] == 'write_equipment_affixes':
            request['expected_context'] = row['expected_context']
            validate_edit(request, equipment)
        else:
            from equipment_native import validate_item_edit
            validate_item_edit(request, equipment)
        request['expected_actor_identity'] = list(entry['actor_identity'])
        return {'action': entry['action'], 'request': request, 'history_index': index, 'diff': copy.deepcopy(entry['diff'])}

    def confirmed_undo(self, index=-1):
        del self.entries[index]


def clone_template_request(source, target, actor_identity):
    '''Fresh target has its own binding; activation remains exactly as source.'''

    if source['tag'] == target['tag'] or source['item_id'] != target['item_id'] or source['item_type'] != target['item_type']:
        raise ValueError('复制词缀的目标必须是同款新装备')
    identity = tuple(actor_identity or ())
    if len(identity) != 3:
        raise ValueError('复制词缀需要当前角色身份')
    if not source.get('records'):
        return
    template = capture_template(source, '独立复制装备词缀')
    return {'tag': target['tag'], 'expected_item': target['selector']['raw_item_snapshot'], 'expected_context': target['expected_context'], 'final_affixes': template['affixes'], 'active_count': source['active_count'], 'expected_actor_identity': list(identity)}

