'''Audited native service state and transactions for BackMir 3.11.01.

No process is opened here. A caller supplies an already fingerprint-gated
memory handle and dispatches an opaque token on the native Hero request thread.
'''

from __future__ import annotations
import struct
from game_services import _decode
from native_monster_features import (MONSTER_ACTIONS, prepare_monster_feature, post_confirm_monster_feature)
from native_pet_features import (PET_ACTIONS, read_pets, prepare_pet_feature, post_confirm_pet_feature)
SUPPORTED_ACTIONS = {'reset_skills': 1, 'set_rider_appearance': 2, 'set_title': 3, 'set_trial_points': 4, 'expand_backpack': 5, 'repair_bag_item': 6, 'store_item': 7, 'fetch_item': 8, 'use_item': 9, 'set_daily_count': 10, 'revive': 11, 'open_chest': 12, 'open_chests': 12, 'set_chest_reward': 13, 'repair_storage_item': 14, 'repair_all_items': 6, 'expand_backpack80': 5, 'buy_item': 15, 'sell_item': 16, 'ride_mount': 9, 'dismount': 9}
SUPPORTED_ACTIONS.update(MONSTER_ACTIONS)
SUPPORTED_ACTIONS.update(PET_ACTIONS)
CHEST_KEYS = {1181: 1102, 1182: 1103, 1183: 1104, 1184: 1105}
NATIVE_BLOCKERS = {'backpack_over_80': '原版扩容及初始化同时限制80格；双端UI、序列化和快捷引用完整适配未核准。', 'pet_edit': '召唤数量现有增强可用；已召宠物属性/经验与主人的持久化映射尚未完整核准。', 'damage_attributes': '基础属性会被46A900重新计算，尚未核准持久叠加和所有伤害结算分支。', 'materials_weight': '耗符、毒、消耗品、负重分属多条原生事务，不能用免蓝替代。', 'identity': '姓名/职业/性别影响技能、穿戴、账号列表和存档；原生外观修改不能替代身份事务。', 'gameplay_mode': '角色创建模式与长期存档状态仍需核准，禁止仅写一处布尔标志。', 'world_activity': '活动定义没有注册日程和处理器，op27只调度已注册活动；当前包没有完整世界活动执行链。', 'monster_reward_control': '宝箱预存奖励编辑已支持；怪物、节日和脚本奖励池仍须分别适配，不能以掉落概率倍率保证指定物品或品质。'}

def _int(value, low, high, label):
    if type(value) is int:
        if not low <= value <= high:
            raise ValueError(f'{label}须为{low}–{high}的整数')
    return value

def _tree_nodes(memory, head, maximum):
    '''Read the current MSVC map layout; reject cycles and changing roots.'''

    if head < 65536:
        return []
    root = memory.u32(head + 4)
    stack = [root]
    seen = set()
    nodes = []
    while stack:
        node = stack.pop()
        if node == head or memory.u8(node + 13):
            continue
        if node < 65536 or node in seen or len(seen) >= maximum:
            raise OSError('原生列表发生变化或范围异常')
        seen.add(node)
        nodes.append(node)
        stack.extend((memory.u32(node), memory.u32(node + 8)))
    if memory.u32(head + 4) != root:
        raise OSError('原生列表读取过程中发生变化')
    return nodes

def read_template(memory, base, item_id):
    va = lambda p: base + p - 4194304
    head = memory.u32(va(6092692))
    count = memory.u32(va(6092696))
    if not head or not count:
        return
    if count > 65536:
        raise OSError('原版物品目录范围异常')
    node = memory.u32(head + 4)
    seen = set()
    while node != head and not memory.u8(node + 13):
        if node in seen or len(seen) > 64:
            raise OSError('原版物品目录树异常')
        seen.add(node)
        key = memory.u32(node + 16)
        if item_id == key:
            raw = memory.read(node + 20, 96)
            encoded = raw[86] & 1
            kind = _decode(raw[36], memory.u8(va(6089235))) if encoded else raw[36]
            name = bytearray(raw[4:23])
            if encoded:
                key_bytes = memory.read(va(5847688), 6)
                for i in range(len(name)):
                    name[i] ^= key_bytes[i % 6]
            price = int.from_bytes(raw[90:92], 'little')
            if item_id in (1694, 1732, 851):
                price *= 500000
            if memory.u32(va(6092692)) != head or memory.u32(va(6092696)) != count:
                raise OSError('原版物品目录发生变化')
            return {'id': item_id, 'type': kind, 'name': bytes(name).split(b'\x00', 1)[0].decode('gbk', errors='replace'), 'price': price, 'template_raw': raw.hex()}
        node = memory.u32(node + (0 if item_id < key else 8))

def read_merchants(memory, base):
    va = lambda p: base + p - 4194304
    manager = memory.u32(va(6085084))
    merchants = []
    if manager < 65536:
        return merchants
    for map_id in range(100):
        scene = memory.u32(manager + map_id * 4)
        if scene < 65536:
            continue
        head = memory.u32(scene + 60)
        count = memory.u32(scene + 64)
        if not head or not count:
            continue
        if count > 20000:
            raise OSError('场景原生对象列表范围异常')
        nodes = _tree_nodes(memory, head, count + 1)
        if len(nodes) != count:
            raise OSError('场景原生对象数量与列表不一致')
        for node in nodes:
            actor = memory.u32(node + 20)
            handler = memory.u32(node + 16)
            if not actor < 65536:
                if memory.u32(actor + 12) != 2 or memory.u32(actor + 4) != handler:
                    pass
        continue
        stock = memory.read(actor + 368, 144)
        ids = sorted(set(struct.unpack('<72H', stock)) - {0})
        selling = bool(memory.u8(actor + 518))
        if not ids and not selling:
            continue
        name_raw = bytearray(memory.read(actor + 40, 19))
        if memory.u8(actor + 122) & 1:
            key_bytes = memory.read(va(5847688), 6)
            for i in range(len(name_raw)):
                name_raw[i] ^= key_bytes[i % 6]
        name = bytes(name_raw).split(b'\x00', 1)[0].decode('gbk', errors='replace')
        goods = [row for item_id in ids if (row := read_template(memory, base, item_id)) is not None if row['price'] > 0]
        if memory.read(actor + 368, 144) != stock:
            raise OSError('商店商品读取过程中发生变化')
        merchants.append({'map_id': map_id, 'handler': handler, 'name': name or f'商店{handler}', 'selling': selling, 'goods': goods})
        continue
        if memory.u32(scene + 60) == head and memory.u32(scene + 64) == count:
            continue
        raise OSError('场景对象列表读取过程中发生变化')
    if memory.u32(va(6085084)) != manager:
        raise OSError('场景管理器读取过程中发生变化')
    return merchants

def read_items(memory, hero, base, *, storage=False):
    '''Decode an immutable snapshot of the true main bag or ordinary 80-slot store.'''

    va = lambda p: base + p - 4194304
    if memory.u32(hero) != va(5884676) or memory.u32(hero + 12) != 1:
        raise OSError('当前角色对象已经变化')
    if storage:
        begin, end = hero + 1656, hero + 9336
    else:
        begin, end = memory.u32(hero + 388), memory.u32(hero + 392)
        if not (begin < 65536 or end < begin or (end - begin) % 96):
            if not 40 <= (end - begin) // 96 <= 80:
                raise OSError('主背包容量或范围异常')
    raw = memory.read(begin, end - begin)
    keys = {0: (va(6089300), 4), 36: (va(6089235), 1), 28: (va(6089254), 1), 30: (va(6089258), 1), 60: (va(6089240), 2)}
    keys = {off: int.from_bytes(memory.read(addr, width), 'little') for off, (addr, width) in keys.items()}
    name_key = memory.read(va(5847688), 6)
    rows = []
    for index in range((end - begin) // 96):
        item = raw[index * 96:(index + 1) * 96]
        encoded = item[86] & 1
        def field(off, width):
            value = int.from_bytes(item[off:off + width], 'little')
            if encoded:
                return _decode(value, keys[off])
            return value

        kind = field(36, 1)
        if not kind:
            continue
        item_id = field(0, 4)
        count = field(28, 1) if kind == 11 else 1
        flags = field(30, 1)
        dura = field(60, 4)
        if 1 <= kind <= 255:
            if not 1 <= count <= 255:
                raise OSError('背包物品类型或数量异常')
        name = bytearray(item[4:23])
        if encoded:
            for i in range(len(name)):
                name[i] ^= name_key[i % 6]
        rows.append({'tag': int.from_bytes(item[92:96], 'little'), 'id': item_id, 'type': kind, 'count': count, 'locked': bool(flags & 4), 'flags': flags, 'bag_index': index, 'pointer': begin + index * 96, 'current': dura >> 16, 'maximum': dura & 65535, 'packed_dura': dura, 'raw_item_snapshot': item.hex(), 'name': bytes(name).split(b'\x00', 1)[0].decode('gbk', errors='replace')})
        continue
    if memory.u32(hero) == va(5884676):
        if not storage:
            if memory.u32(hero + 388) != begin or memory.u32(hero + 392) != end or memory.read(begin, end - begin) != raw:
                raise OSError('读取过程中背包或角色发生变化，请重新读取')
    return rows

class NativeFeatures:
    def __init__(self, memory, base, broker=None):
        self.memory, self.base, self.broker = memory, base, broker

    def read(self, hero):
        m = self.memory
        va = lambda p: self.base + p - 4194304
        if m.u32(hero) != va(5884676):
            raise OSError('当前角色对象已经变化')
        start, end = m.u32(hero + 17056), m.u32(hero + 17060)
        if end < start or (end - start) % 8 or end - start > 640:
            raise OSError('技能向量异常')
        raw = m.read(start, end - start) if start else b''
        skills = [{'id': int.from_bytes(raw[x:x + 4], 'little'), 'level': raw[x + 4]} for x in range(0, len(raw), 8)]
        life = [{'index': i, 'level': m.u8(hero + off), 'experience': int.from_bytes(m.read(hero + off + 2, 2), 'little')} for i, off in enumerate((17234, 17238, 17242, 17246, 17250))]
        quest = m.u32(hero + 17028)
        quest_raw = m.read(quest, 200) if quest >= 65536 else None
        daily = {kind: {'count': m.u8(hero + off + 3), 'packed': m.u32(hero + off), 'date_packed': m.u32(hero + off) & 16777215} for kind, off in (('round', 17504), ('trial', 17508))}
        hp = m.u32(hero + 100)
        if m.u8(hero + 122) & 1:
            hp = _decode(hp, int.from_bytes(m.read(va(6089236), 2), 'little'))
        mp = m.u32(hero + 108)
        if m.u8(hero + 122) & 1:
            mp = _decode(mp, int.from_bytes(m.read(va(6089304), 2), 'little'))
        wallet_raw = m.read(hero + 400, 8)
        wallet = struct.unpack('<2I', wallet_raw)
        if m.u8(hero + 122) & 1:
            wallet = tuple((_decode(value, 2099287018) for value in wallet))
        try:
            merchants = read_merchants(m, self.base)
            merchant_warning = ''
        except OSError as error:
            merchants = []
            merchant_warning = str(error)
        pets = read_pets(m, self.base, hero, int.from_bytes(m.read(hero + 22, 2), 'little'))
        pet_warning = ''
        return {'rider_appearance': m.u8(hero + 17284), 'mount_id': m.u8(hero + 384), 'jianghu_title': m.u32(hero + 17296), 'gold': wallet[0], 'bound_gold': wallet[1], 'wallet_raw': wallet_raw.hex(), 'merchants': merchants, 'merchant_warning': merchant_warning, 'pets': pets['pets'], 'pets_verified': pets['verified'], 'pet_warning': pet_warning, 'hp': hp, 'mp': mp, 'potion_effects_raw': m.read(hero + 224, 32).hex(), 'actor_state': m.u32(hero + 28), 'map_id': int.from_bytes(m.read(hero + 22, 2), 'little'), 'x': int.from_bytes(m.read(hero + 18, 2), 'little'), 'y': int.from_bytes(m.read(hero + 20, 2), 'little'), 'trial_points': int.from_bytes(m.read(hero + 17512, 2), 'little'), 'bag_capacity': (m.u32(hero + 392) - m.u32(hero + 388)) // 96, 'skills': skills, 'life_skills': life, 'skills_raw': raw.hex(), 'skills_begin': start, 'skills_end': end, 'quest_steps': {i: quest_raw[i * 2] for i in range(100)} if quest_raw else {}, 'quest_counters': {i: quest_raw[i * 2 + 1] for i in range(100)} if quest_raw else {}, 'daily_counts': daily, 'life_raw': m.read(hero + 17234, 20).hex(), 'inventory': read_items(m, hero, self.base), 'storage': read_items(m, hero, self.base, storage=True), 'supported': sorted(SUPPORTED_ACTIONS), 'blocked': dict(NATIVE_BLOCKERS)}

    def prepare(self, action, params, hero):
        if action not in SUPPORTED_ACTIONS:
            raise ValueError(NATIVE_BLOCKERS.get(action, '未支持的原生服务动作'))
        before = self.read(hero)
        n = {'action': SUPPORTED_ACTIONS[action], 'name': action, 'before': before, 'value': 0}
        if action in MONSTER_ACTIONS:
            return prepare_monster_feature(action, params, hero, before, self.memory, self.base)
        if action in PET_ACTIONS:
            return prepare_pet_feature(action, params, hero, before, self.memory, self.base)
        if action == 'set_rider_appearance':
            n['value'] = _int(params.get('value'), 0, 27, '坐骑人物造型')
        elif action == 'set_title':
            n['value'] = _int(params.get('value'), 0, 15, '江湖称号编号')
        elif action == 'set_trial_points':
            n['value'] = _int(params.get('value'), 0, 65535, '试炼点数')
        elif action == 'set_daily_count':
            if params.get('kind') not in ('round', 'trial'):
                raise ValueError('次数类型只能选择每日任务或试炼任务')
            n['kind'], n['value'] = params['kind'], _int(params.get('value'), 0, 255, '任务次数')
            n['expected_packed'] = before['daily_counts'][n['kind']]['packed']
        elif action == 'revive':
            if before['actor_state'] != 5 or before['hp'] != 0:
                raise ValueError('当前角色没有处于原版死亡状态')
            n['value'] = 2
        if action in ('buy_item', 'sell_item'):
            shop_map = _int(params.get('shop_map_id'), 0, 99, '商店地图')
            shop_handler = _int(params.get('shop_handler'), 1, 2147483647, '商店对象编号')
            shop = next((row for row in before['merchants'] if row['map_id'] == shop_map if row['handler'] == shop_handler), None)
            if shop is None:
                raise ValueError('所选原版商店已经变化，请重新读取')
            n.update(shop_map_id=shop_map, shop_handler=shop_handler)
            if action == 'sell_item' and not shop['selling']:
                raise ValueError('原版商店不接受出售')
            if action == 'buy_item':
                item_id = _int(params.get('item_id'), 1, 65535, '商品ID')
                quantity = _int(params.get('quantity', 1), 1, 99, '购买数量')
                row = next((row for row in shop['goods'] if row['id'] == item_id), None)
                if row is None:
                    raise ValueError('该商店没有出售此商品')
                if row['type'] != 11 and quantity != 1:
                    raise ValueError('非堆叠商品须逐件购买')
                cost = row['price'] * quantity
                budget = _int(params.get('max_cost', cost), 1, 2147483647, '本次购买预算')
                if cost > budget:
                    raise ValueError('商品当前原版价格超过本次预算')
                if cost > before['gold'] + before['bound_gold']:
                    raise ValueError('普通和绑定金币不足')
                if before['bag_capacity'] - len(before['inventory']) < 1:
                    raise ValueError('原版商品生成至少需要一个主背包空格')
                n.update(item={'id': item_id, 'type': row['type'], 'count': quantity}, quantity=quantity, max_cost=budget, unit_price=row['price'])
                bag_begin = self.memory.u32(hero + 388)
                bag_end = self.memory.u32(hero + 392)
                bag_raw = self.memory.read(bag_begin, bag_end - bag_begin)
                if any((bag_raw[r['bag_index'] * 96:(r['bag_index'] + 1) * 96].hex() != r['raw_item_snapshot'] for r in before['inventory'])):
                    raise ValueError('购买准备时背包发生变化')
                n.update(bag_begin=bag_begin, bag_end=bag_end, bag_raw=bag_raw.hex())
        if action in ('expand_backpack', 'repair_bag_item', 'repair_storage_item', 'store_item', 'fetch_item', 'use_item', 'open_chest', 'set_chest_reward', 'sell_item', 'ride_mount', 'dismount'):
            source = before['storage'] if action in ('fetch_item', 'repair_storage_item') else before['inventory']
            tag = params.get('tag')
            if action == 'expand_backpack':
                if before['bag_capacity'] >= 80:
                    raise ValueError('主背包已达原版80格上限')
                tag = next((r['tag'] for r in source if r['id'] == 667 if r['type'] == 11), None)
                if tag is None:
                    raise ValueError('需要主背包中的667「背包扩展凭证」，每次原版消耗1张扩展8格')
            row = next((r for r in source if r['tag'] == tag), None)
            if row is None:
                raise ValueError('该物品已经移动，请重新读取')
            expected = params.get('expected_item') or params.get('raw_item_snapshot')
            if expected is not None and expected != row['raw_item_snapshot']:
                raise ValueError('物品快照已经变化，请重新读取')
            if params.get('item_id', row['id']) != row['id'] or params.get('expected_count', row['count']) != row['count']:
                raise ValueError('物品ID或数量已经变化')
            if action in ('repair_bag_item', 'repair_storage_item'):
                if row['id'] != 175 and row['type'] in (2, 3, 4, 5, 6, 7, 9, 14, 15, 16, 17):
                    if 0 <= row['current'] <= row['maximum']:
                        if not row['maximum']:
                            raise ValueError('该物品不允许修复耐久')
            if action in ('store_item', 'fetch_item'):
                if row['locked']:
                    raise ValueError('锁定物品禁止自动仓存，请先由用户解锁')
                if params.get('quantity', row['count']) != row['count']:
                    raise ValueError('普通仓存只支持整件或整栈，部分栈操作尚未核准')
            if action == 'sell_item' and row['locked']:
                raise ValueError('锁定物品禁止出售')
            if action == 'use_item' and row['type'] not in (1, 11):
                raise ValueError('仅支持原版技能书和消耗品使用')
            if action == 'use_item':
                raw = bytes.fromhex(row['raw_item_snapshot'])
                subtype = _decode(raw[25], self.memory.u8(self.base + 1890755)) if raw[86] & 1 else raw[25]
                n['potion'] = row['type'] == 11 and subtype == 0
            if action in ('ride_mount', 'dismount'):
                raw = bytes.fromhex(row['raw_item_snapshot'])
                encoded = raw[86] & 1
                subtype = _decode(raw[25], self.memory.u8(self.base + 1890755)) if encoded else raw[25]
                mount_id = _decode(raw[26], self.memory.u8(self.base + 1894955)) if encoded else raw[26]
                if row['type'] != 10 or subtype != 10 or not mount_id:
                    raise ValueError('请选择原版坐骑物品（类型10、子类型10、有效坐骑ID）')
                if action == 'ride_mount' and before['mount_id'] != 0:
                    raise ValueError('当前已骑乘，请先下马再切换坐骑')
                if action == 'dismount' and before['mount_id'] == 0:
                    raise ValueError('当前尚未骑乘')
                n.update(value=1 if action == 'ride_mount' else 2, mount_id=mount_id, expected_mount_id=before['mount_id'])
            if action == 'set_chest_reward':
                if row['type'] != 10 or row['id'] not in CHEST_KEYS.values():
                    raise ValueError('请选择1102–1105对应的原版宝箱')
                if row['locked']:
                    raise ValueError('宝箱已锁定，请先解锁后编辑奖励')
                reward = _int(params.get('reward_id'), 1, 65535, '奖励物品ID')
                quality = _int(params.get('quality', 0), 0, 8, '奖励品质')
                n['reward_quality'], n['reward_id'], n['value'] = quality, reward, reward | quality << 16
            if action == 'open_chest':
                chest_id = CHEST_KEYS.get(row['id'])
                if chest_id is None or row['type'] != 11:
                    raise ValueError('请选择本版1181–1184宝箱钥匙')
                if row['locked']:
                    raise ValueError('钥匙已锁定，禁止批量消耗')
                chest = next((r for r in source if r['id'] == chest_id), None)
                if chest is None:
                    raise ValueError(f'没有匹配的宝箱（ID {chest_id}）')
                if chest['locked']:
                    raise ValueError('匹配宝箱已锁定，禁止批量消耗')
                if not chest['maximum'] or chest['current'] > 8:
                    raise ValueError('单机宝箱没有有效预存奖励，原版开箱可能只消耗宝箱；本助手拒绝开箱')
                n['reward_quality'], n['reward_id'], n['chest'] = chest['current'], chest['maximum'], dict(chest)
                bag_begin = self.memory.u32(hero + 388)
                bag_end = self.memory.u32(hero + 392)
                if bag_end - bag_begin != before['bag_capacity'] * 96:
                    raise ValueError('准备开箱时背包范围发生变化')
                bag_raw = self.memory.read(bag_begin, bag_end - bag_begin)
                if any((bag_raw[r['bag_index'] * 96:(r['bag_index'] + 1) * 96].hex() != r['raw_item_snapshot'] for r in source)):
                    raise ValueError('准备开箱时背包物品发生变化')
                n.update(bag_begin=bag_begin, bag_end=bag_end, bag_raw=bag_raw.hex())
            n['item'] = dict(row)
        return n

    def execute(self, action, params, hero, uid, owner_slot, dispatch):
        if action == 'expand_backpack80':
            initial = self.read(hero)
            used = 0
            warning = ''
            while self.read(hero)['bag_capacity'] < 80:
                try:
                    step = self.execute('expand_backpack', {}, hero, uid, owner_slot, dispatch)
                except (ValueError, OSError) as error:
                    warning = str(error)
                    break
                if not step.get('confirmed'):
                    warning = step.get('warning') or '扩包未确认，已停止'
                    break
                used += 1
            after = self.read(hero)
            complete = after['bag_capacity'] == 80
            return {'confirmed': complete, 'action': action, 'before': initial, 'after': after, 'used_vouchers': used, 'warning': warning, 'message': f'已确认主背包{after['bag_capacity']}格，原版消耗{used}张凭证。'}
        if action == 'repair_all_items':
            source = params.get('source', 'inventory')
            if source not in ('inventory', 'storage', 'both'):
                raise ValueError('修复范围须为主背包、普通仓库或两者')
            before = self.read(hero)
            plans = []
            repaired = []
            warning = ''
            for origin in ('inventory', 'storage'):
                if source not in (origin, 'both'):
                    continue
                for row in before[origin]:
                    if row['id'] == 175:
                        continue
                    if row['type'] in (2, 3, 4, 5, 6, 7, 9, 14, 15, 16, 17):
                        if 0 <= row['current'] < row['maximum']:
                            plans.append((origin, dict(row)))
            for origin, row in plans:
                try:
                    step = self.execute('repair_bag_item' if origin == 'inventory' else 'repair_storage_item', {'tag': row['tag'], 'item_id': row['id'], 'expected_item': row['raw_item_snapshot']}, hero, uid, owner_slot, dispatch)
                except (ValueError, OSError) as error:
                    warning = str(error)
                    break
                if not step.get('confirmed'):
                    warning = step.get('warning') or '本件修复未确认，已停止'
                    break
                repaired.append({'tag': row['tag'], 'id': row['id'], 'source': origin})
            return {'confirmed': not warning, 'action': action, 'before': before, 'after': self.read(hero), 'repaired': repaired, 'planned': len(plans), 'warning': warning, 'message': f'逐件读回确认修复{len(repaired)}/{len(plans)}件装备。'}
        if action == 'open_chests':
            limit = _int(params.get('limit', 80), 1, 80, '本次最大开箱数量')
            opened = 0
            last = None
            warning = ''
            for index in range(limit):
                state = self.read(hero)
                if index == 0:
                    chosen = next((r for r in state['inventory'] if r['tag'] == params.get('tag')), None)
                    if chosen is None or chosen['id'] not in CHEST_KEYS:
                        raise ValueError('请选择1181–1184宝箱钥匙')
                    key_id = chosen['id']
                    step = dict(params)
                else:
                    chosen = next((r for r in state['inventory'] if r['id'] == key_id), None)
                    if chosen is None:
                        break
                step = {'tag': chosen['tag'], 'item_id': key_id, 'expected_count': chosen['count'], 'expected_item': chosen['raw_item_snapshot']}
                if not any((r['id'] == CHEST_KEYS[key_id] for r in state['inventory'])):
                    break
                try:
                    last = self.execute('open_chest', step, hero, uid, owner_slot, dispatch)
                except (ValueError, OSError) as error:
                    warning = str(error)
                    break
                if not last.get('confirmed'):
                    warning = last.get('warning') or '本次开箱没有确认，批量已经停止'
                    break
                opened += 1
            after = self.read(hero)
            if opened < limit and not warning:
                return {'confirmed': opened > 0 and not warning, 'action': action, 'opened': opened, 'limit': limit, 'after': after, 'warning': warning, 'message': f'已逐件读回确认开启{opened}个宝箱。' + '匹配库存已用完。'}
            return {'confirmed': None, 'action': None, 'opened': None, 'limit': None, 'after': None, 'warning': None, 'message': None + ''}
        if self.broker is None:
            from native_feature_broker import NativeFeatureBroker
            self.broker = NativeFeatureBroker(self.memory, self.base)
        n = self.prepare(action, params, hero)
        token = self.broker.prepare(hero, uid, owner_slot, n)
        dispatch(token)
        native = self.broker.result(token)
        if native['status'] != 1:
            return {**native, 'confirmed': False}
        after = self.read(hero)
        before = n['before']
        ok = False
        if action in MONSTER_ACTIONS:
            return post_confirm_monster_feature(before, after, n, native, self.memory, self.base)
        if action in PET_ACTIONS:
            return post_confirm_pet_feature(before, after, n, native, self.memory, self.base)
        if action == 'set_rider_appearance':
            ok = after['rider_appearance'] == n['value']
        elif action == 'set_title':
            ok = after['jianghu_title'] == n['value']
        elif action == 'set_trial_points':
            ok = after['trial_points'] == n['value']
        elif action == 'set_daily_count':
            ok = after['daily_counts'][n['kind']]['count'] == n['value'] and after['daily_counts'][n['kind']]['date_packed'] == n['expected_packed'] & 16777215
        elif action == 'reset_skills':
            ok = not any((r['level'] or r['id'] for r in after['skills'])) and not any((r['level'] or r['experience'] for r in after['life_skills']))
        elif action == 'revive':
            ok = after['actor_state'] != 5 and after['hp'] > 0
        elif action == 'buy_item':
            count = lambda state: sum((row['count'] for row in state['inventory'] if row['id'] == n['item']['id']))
            cost = n['unit_price'] * n['quantity']
            ok = count(after) == count(before) + n['quantity'] and before['gold'] + before['bound_gold'] - after['gold'] - after['bound_gold'] == cost
        else:
            item = n['item']
            target = next((r for r in after['storage'] if r['tag'] == item['tag']), None) if action == 'repair_storage_item' else next((r for r in after['inventory'] if r['tag'] == item['tag']), None)
            if action == 'repair_bag_item':
                ok = target is not None and target['current'] == target['maximum'] == item['maximum']
            elif action == 'repair_storage_item':
                ok = target is not None and target['current'] == target['maximum'] == item['maximum']
            elif action == 'set_chest_reward':
                ok = target is not None and target['packed_dura'] == n['value']
            elif action == 'sell_item':
                ok = target is None and after['gold'] + after['bound_gold'] >= before['gold'] + before['bound_gold']
            elif action == 'expand_backpack':
                old = sum((r['count'] for r in before['inventory'] if r['id'] == 667))
                new = sum((r['count'] for r in after['inventory'] if r['id'] == 667))
                ok = after['bag_capacity'] == before['bag_capacity'] + 8 and new == old - 1
            elif action == 'use_item':
                old = sum((r['count'] for r in before['inventory'] if r['id'] == item['id']))
                new = sum((r['count'] for r in after['inventory'] if r['id'] == item['id']))
                effect_changed = after['hp'] > before['hp'] or after['mp'] > before['mp'] or after['potion_effects_raw'] != before['potion_effects_raw']
                ok = new == old - 1 or n.get('potion') and new == old and native.get('use_native_result') == 1 and target is not None and target['raw_item_snapshot'] == item['raw_item_snapshot'] and effect_changed
            elif action in ('ride_mount', 'dismount'):
                ok = after['mount_id'] == (n['mount_id'] if action == 'ride_mount' else 0) and target is not None and target['raw_item_snapshot'] == item['raw_item_snapshot']
            elif action == 'open_chest':
                count = lambda state, item_id: sum((r['count'] for r in state['inventory'] if r['id'] == item_id))
                ok = count(after, item['id']) == count(before, item['id']) - 1 and count(after, n['chest']['id']) == count(before, n['chest']['id']) - 1 and count(after, n['reward_id']) >= count(before, n['reward_id']) + 1
            elif action in ('store_item', 'fetch_item'):
                warehouse = next((r for r in after['storage'] if r['tag'] == item['tag']), None)
                moved = warehouse if action == 'store_item' else target
                ok = (target is None if action == 'store_item' else warehouse is None) and moved is not None and moved['id'] == item['id'] and moved['count'] == item['count']
        result = {**native, 'confirmed': ok, 'action': action, 'before': before, 'after': after, 'warning': '' if ok else '原生请求已执行，但物品/数值读回未确认；请重新读取，不要自动重试。'}
        if action in ('buy_item', 'sell_item'):
            result['bound_gold_change'], result['gold_change'] = after['bound_gold'] - before['bound_gold'], after['gold'] - before['gold']
            if ok:
                result['message'] = f'原版交易已确认；普通金币{result['gold_change']:+,}，绑定金币{result['bound_gold_change']:+,}。'
        return result

    def close(self):
        if self.broker:
            self.broker.close()


# WARNING: Decompyle incomplete
