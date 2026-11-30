/* BackMir GM Assistant v20 — Extra Pages: Character, World, Catalog & Services, System & Diagnostics */

/* ============================================================
 * 4. CHARACTER & BOOSTS (角色与强化)
 * ============================================================ */
App.pages.character = function renderCharacter(el) {
  if (!App.connected) {
    el.innerHTML = requireConnHtml("角色与强化", "等级金币经验、技能重练、伤害倍率、特戒参数、宠物控制与 28 种坐骑造型图鉴");
    return;
  }
  const tab = App.subtabs.character || "base";
  const gmOn = !!App.snapshot.gm_enabled;
  const p = App.snapshot.player || {};
  const boosts = App.snapshot.class_boosts || {};
  const rp = boosts.ring_parameters || {};
  const skills = (App.catalogs.skills || []).filter(s => s.job === p.job);
  const lifeNames = App.boot?.life_skill_names || ["冶炼矿石", "冶炼木材", "冶炼布料", "冶炼宝石", "制作装备"];
  const appearances = App.boot?.appearance_data || [];

  el.innerHTML = `
    <div class="page-header">
      <div>
        <h1 class="page-title">角色与强化</h1>
        <p class="page-desc">角色数值、技能管理、特戒与伤害微调、宠物指挥及 28 种原版坐骑人物造型预览</p>
      </div>
      <div class="page-actions">
        <button class="btn btn-sm btn-secondary" onclick="loadNativeFeatures()">↻ 刷新原生状态</button>
      </div>
    </div>
    ${gmGuardBanner()}

    <div class="subtabs">
      <button class="subtab ${tab === "base" ? "active" : ""}" onclick="setSubtab('character','base')">👤 基础与生活技能</button>
      <button class="subtab ${tab === "skills" ? "active" : ""}" onclick="setSubtab('character','skills')">📖 战斗技能管理</button>
      <button class="subtab ${tab === "power" ? "active" : ""}" onclick="setSubtab('character','power')">🔥 伤害倍率与特戒参数</button>
      <button class="subtab ${tab === "appearance" ? "active" : ""}" onclick="setSubtab('character','appearance')">🐎 28种坐骑造型图鉴</button>
    </div>

    ${tab === "base" ? `
      <div class="grid grid-2">
        <div class="card">
          <div class="card-header"><div class="card-title">📊 等级、金币与经验</div></div>
          <div class="form-row">
            <div class="field" style="flex:1;">
              <label>设置角色等级 (1–85)</label>
              <input type="number" id="ch-level" min="1" max="85" value="${p.level || 1}" />
            </div>
            <button class="btn btn-primary btn-sm" style="margin-top:18px;" onclick="execAction('set_level',{level:parseInt(document.getElementById('ch-level').value,10)})" ${gmOn ? "" : "disabled"}>设置等级</button>
          </div>
          <div class="form-row">
            <div class="field" style="flex:1;">
              <label>增加金币数量</label>
              <input type="number" id="ch-gold" min="1" max="150000000" value="1000000" />
            </div>
            <div class="field" style="width:120px;">
              <label>币种</label>
              <select id="ch-gold-type"><option value="4">普通金币</option><option value="5">绑定金币</option></select>
            </div>
            <button class="btn btn-primary btn-sm" style="margin-top:18px;" onclick="execAction('add_gold',{amount:parseInt(document.getElementById('ch-gold').value,10),money_type:parseInt(document.getElementById('ch-gold-type').value,10)})" ${gmOn ? "" : "disabled"}>增加金币</button>
          </div>
          <div class="form-row">
            <div class="field" style="flex:1;">
              <label>增加经验值</label>
              <input type="number" id="ch-exp" min="1" max="100000000" value="100000" />
            </div>
            <button class="btn btn-secondary btn-sm" style="margin-top:18px;" onclick="execAction('add_exp',{amount:parseInt(document.getElementById('ch-exp').value,10)})" ${gmOn ? "" : "disabled"}>增加经验</button>
          </div>
        </div>

        <div class="card">
          <div class="card-header"><div class="card-title">🏅 称号、试炼点与生活技能</div></div>
          <div class="form-row">
            <div class="field" style="flex:1;">
              <label>江湖称号等级 (0–15)</label>
              <input type="number" id="ch-title" min="0" max="15" value="0" />
            </div>
            <button class="btn btn-secondary btn-sm" style="margin-top:18px;" onclick="execAction('set_title',{value:parseInt(document.getElementById('ch-title').value,10)})" ${gmOn ? "" : "disabled"}>设置称号</button>
            <div class="field" style="flex:1;">
              <label>试炼荣誉点 (0–65535)</label>
              <input type="number" id="ch-trial" min="0" max="65535" value="1000" />
            </div>
            <button class="btn btn-secondary btn-sm" style="margin-top:18px;" onclick="execAction('set_trial_points',{value:parseInt(document.getElementById('ch-trial').value,10)})" ${gmOn ? "" : "disabled"}>设置荣誉点</button>
          </div>
          <div class="form-row">
            <div class="field" style="flex:1;">
              <label>生活技能</label>
              <select id="ch-life-id">
                ${lifeNames.map((n, i) => `<option value="${i}">${esc(n)}</option>`).join("")}
              </select>
            </div>
            <div class="field" style="width:100px;">
              <label>目标等级</label>
              <input type="number" id="ch-life-lv" min="0" max="10" value="7" />
            </div>
            <button class="btn btn-secondary btn-sm" style="margin-top:18px;" onclick="execAction('set_life_skill',{skill_index:parseInt(document.getElementById('ch-life-id').value,10),level:parseInt(document.getElementById('ch-life-lv').value,10)})" ${gmOn ? "" : "disabled"}>设置生活技能</button>
          </div>
          <div class="form-row" style="margin-top:6px;">
            <button class="btn btn-xs btn-secondary" onclick="execAction('set_daily_count',{kind:'trial',value:0})" ${gmOn ? "" : "disabled"}>重置每日试炼次数</button>
            <button class="btn btn-xs btn-secondary" onclick="execAction('set_daily_count',{kind:'round',value:0})" ${gmOn ? "" : "disabled"}>重置每日环任务次数</button>
          </div>
          <hr style="border:none;border-top:1px solid var(--border);margin:12px 0;" />
          <div style="font-size:12.5px;font-weight:600;margin-bottom:8px;">🎨 其他原版 GM 实用设置</div>
          <div class="form-row">
            <div class="field" style="flex:1;">
              <label>角色亮度 (0–255)</label>
              <input type="number" id="ch-light" min="0" max="255" value="10" />
            </div>
            <button class="btn btn-xs btn-secondary" style="margin-top:18px;" onclick="execAction('set_light',{value:parseInt(document.getElementById('ch-light').value,10)||0})" ${gmOn ? "" : "disabled"}>设置亮度</button>
          </div>
          <div class="form-row">
            <div class="field" style="flex:2;">
              <label>领取指定品质素材（类型10偶数子类型）</label>
              <select id="ch-mat-item">
                ${(App.catalogs.items || []).filter(it => it.type === 10 && typeof it.subtype === "number" && it.subtype % 2 === 0).slice(0, 120).map(it => `<option value="${it.id}">${esc(it.name)} [${it.id}]</option>`).join("") || `<option value="">暂无可用素材</option>`}
              </select>
            </div>
            <div class="field" style="width:92px;">
              <label>品质 (1–100)</label>
              <input type="number" id="ch-mat-grade" min="1" max="100" value="25" />
            </div>
            <button class="btn btn-xs btn-secondary" style="margin-top:18px;" onclick="doGiveMaterialGrade()" ${gmOn ? "" : "disabled"}>领取素材</button>
          </div>
          <div class="btn-wrap" style="margin-top:6px;">
            <button class="btn btn-xs btn-secondary" onclick="execAction('set_auto_reset',{enabled:true})" ${gmOn ? "" : "disabled"}>开启自动重置</button>
            <button class="btn btn-xs btn-secondary" onclick="execAction('set_auto_reset',{enabled:false})" ${gmOn ? "" : "disabled"}>关闭自动重置</button>
          </div>
        </div>
      </div>
    ` : ""}

    ${tab === "skills" ? `
      <div class="card">
        <div class="card-header">
          <div>
            <div class="card-title">📖 当前职业（${esc(jobName(p.job))}）战斗技能</div>
            <div class="card-sub">一键解锁全技能，或单独指定等级；也支持一键清空重练</div>
          </div>
          <div class="page-actions">
            <button class="btn btn-sm btn-primary" onclick="execAction('unlock_all_skills',{level:'max'})" ${gmOn ? "" : "disabled"}>✨ 一键全技能满级</button>
            <button class="btn btn-sm btn-secondary" onclick="execAction('unlock_all_skills',{level:1})" ${gmOn ? "" : "disabled"}>解锁全技能 (1级)</button>
            <button class="btn btn-sm btn-danger" onclick="if(confirm('确定清空全部战斗与生活技能？')) execAction('reset_skills')" ${gmOn ? "" : "disabled"}>🗑️ 清空全部技能重练</button>
          </div>
        </div>
        <div class="form-row">
          <select id="ch-skill-id" style="flex:2;">
            ${skills.map(s => `<option value="${s.id}">${esc(s.name)} [${s.id}] (最高 ${s.maxLevel} 级)</option>`).join("")}
          </select>
          <input type="number" id="ch-skill-lv" min="1" max="10" value="3" style="width:90px;" />
          <button class="btn btn-sm btn-primary" onclick="execAction('learn_skill',{skill_id:parseInt(document.getElementById('ch-skill-id').value,10),level:parseInt(document.getElementById('ch-skill-lv').value,10)})" ${gmOn ? "" : "disabled"}>学习/升级技能</button>
        </div>
      </div>
    ` : ""}

    ${tab === "power" ? `
      <div class="grid grid-2">
        <div class="card">
          <div class="card-header">
            <div>
              <div class="card-title">🔥 人物输出伤害倍率</div>
              <div class="card-sub">原版伤害系数 10%–10000%（即 0.1–100 倍），0 表示恢复原版 1 倍</div>
            </div>
          </div>
          <div class="form-row">
            <div class="field" style="flex:1;">
              <label>伤害百分比 (0=原版, 10–10000)</label>
              <input type="number" id="ch-dmg-pct" min="0" max="10000" step="50" value="${boosts.damage_percent || 0}" />
            </div>
            <button class="btn btn-primary btn-sm" style="margin-top:18px;" onclick="execAction('set_damage_multiplier',{damage_percent:parseInt(document.getElementById('ch-dmg-pct').value,10)||0})" ${gmOn ? "" : "disabled"}>应用伤害倍率</button>
          </div>
          <div class="chip-list" style="margin-top:8px;">
            ${[[0,"原版 1×"],[200,"2×"],[500,"5×"],[1000,"10×"],[5000,"50×"],[10000,"100×"]].map(([v,lbl]) =>
              `<button class="btn btn-xs btn-secondary" onclick="document.getElementById('ch-dmg-pct').value=${v}" ${gmOn ? "" : "disabled"}>${lbl}</button>`
            ).join("")}
          </div>
        </div>

        <div class="card">
          <div class="card-header">
            <div>
              <div class="card-title">💍 特戒特性参数微调</div>
              <div class="card-sub">留空或 0 使用原版默认值</div>
            </div>
          </div>
          <div class="grid grid-2" style="gap:8px;margin-bottom:10px;">
            <div class="field"><label>麻痹概率 (0–100%)</label><input type="number" id="rp-para-rate" min="0" max="100" value="${rp.paralysis_probability ?? ""}" placeholder="原版" /></div>
            <div class="field"><label>麻痹时长 (100–60000ms)</label><input type="number" id="rp-para-ms" min="100" max="60000" value="${rp.paralysis_duration_ms ?? ""}" placeholder="原版" /></div>
            <div class="field"><label>复活冷却 (0–600000ms)</label><input type="number" id="rp-revive-ms" min="0" max="600000" value="${rp.revive_cooldown_ms ?? ""}" placeholder="原版" /></div>
            <div class="field"><label>护身抵伤比例 (10–500%)</label><input type="number" id="rp-shield-pct" min="10" max="500" value="${rp.shield_cost_percent ?? ""}" placeholder="原版" /></div>
          </div>
          <button class="btn btn-primary btn-sm" onclick="saveRingParams()" ${gmOn ? "" : "disabled"}>应用特戒参数</button>
        </div>

        <div class="card" style="grid-column:1 / -1;">
          <div class="card-header">
            <div class="card-title">🐾 已召唤宠物快捷控制</div>
            <div class="page-actions">
              <button class="btn btn-xs btn-secondary" onclick="execAction('set_pet_mode',{value:2})" ${gmOn ? "" : "disabled"}>⚔️ 全部攻击</button>
              <button class="btn btn-xs btn-secondary" onclick="execAction('set_pet_mode',{value:0})" ${gmOn ? "" : "disabled"}>💤 全部休息</button>
              <button class="btn btn-xs btn-secondary" onclick="execAction('recall_pets')" ${gmOn ? "" : "disabled"}>📍 召回到身边</button>
            </div>
          </div>
          <div class="muted" style="font-size:12.5px;">支持最多 15 只宠物一键切换攻击/休息或召回至角色邻格。</div>
        </div>
      </div>
    ` : ""}

    ${tab === "appearance" ? `
      <div class="card">
        <div class="card-header">
          <div>
            <div class="card-title">🐎 28 种原版坐骑人物造型图鉴</div>
            <div class="card-sub">预览直接取自游戏原始素材第一帧；点击任意造型卡片即可直接应用</div>
          </div>
          <div class="page-actions">
            <button class="btn btn-xs btn-secondary" onclick="doMountAction('ride_mount')" ${gmOn ? "" : "disabled"}>骑乘背包坐骑</button>
            <button class="btn btn-xs btn-secondary" onclick="doMountAction('dismount')" ${gmOn ? "" : "disabled"}>下马</button>
          </div>
        </div>
        <div class="gallery-grid">
          ${appearances.map(item => `
            <div class="gallery-card" onclick="applyAppearance(${item.id}, '${esc(item.name)}')">
              <div class="gallery-img-box"><img src="data:image/png;base64,${item.png}" alt="${esc(item.name)}" loading="lazy" /></div>
              <div style="font-weight:600;font-size:12.5px;">${esc(item.name)}</div>
              <div class="dim" style="font-size:11px;">#${item.id} · ${item.width}×${item.height}</div>
            </div>
          `).join("")}
        </div>
      </div>
    ` : ""}
  `;
};

async function loadNativeFeatures() {
  const res = await execAction("read_native_features");
  if (res?.native_features) App.cache.nativeFeatures = res.native_features;
}

async function saveRingParams() {
  const rp = {};
  const readOpt = id => { const v = document.getElementById(id)?.value; return v === "" || v == null ? null : parseInt(v, 10); };
  const pr = readOpt("rp-para-rate"); if (pr != null) rp.paralysis_probability = pr;
  const pm = readOpt("rp-para-ms"); if (pm != null) rp.paralysis_duration_ms = pm;
  const rc = readOpt("rp-revive-ms"); if (rc != null) rp.revive_cooldown_ms = rc;
  const sp = readOpt("rp-shield-pct"); if (sp != null) rp.shield_cost_percent = sp;
  await execAction("set_ring_parameters", { ring_parameters: rp });
}

async function applyAppearance(id, name) {
  if (!App.snapshot.gm_enabled) return toast("请先开启 GM 模式", "err");
  await execAction("set_rider_appearance", { value: id });
}

async function doGiveMaterialGrade() {
  const item_id = parseInt(document.getElementById("ch-mat-item")?.value || "0", 10);
  const grade = Math.min(100, Math.max(1, parseInt(document.getElementById("ch-mat-grade")?.value || "25", 10) || 25));
  if (!item_id) return toast("请先选择素材物品", "err");
  await execAction("set_material_grade", { item_id, grade });
}

async function doMountAction(action) {
  const nf = await execAction("read_native_features", {}, { silentSuccess: true, rerender: false });
  const inv = nf?.native_features?.inventory || [];
  const mount = inv.find(it => {
    if (it.type !== 10) return false;
    const cat = (App.catalogs.items || []).find(c => c.id === it.id);
    return cat && cat.subtype === 10;
  }) || inv.find(it => it.type === 10 && /马|狼|虎|狮|龙|麒麟|坐骑|兽/.test(it.name || ""));
  if (!mount) return toast("主背包中未找到可用的原版坐骑物品（类型10/子类型10）", "err", 4800);
  await execAction(action, {
    tag: mount.tag,
    item_id: mount.id,
    expected_item: mount.raw_item_snapshot,
  });
}


/* ============================================================
 * 5. WORLD, TELEPORT & MONSTERS (刷怪与传送)
 * ============================================================ */
App.pages.world = function renderWorld(el) {
  if (!App.connected) {
    el.innerHTML = requireConnHtml("刷怪与传送", "地图传送、地点收藏、刷怪波次、试炼副本、一键清怪与远程拾取、极品点数权重");
    return;
  }
  const tab = App.subtabs.world || "teleport";
  const gmOn = !!App.snapshot.gm_enabled;
  const maps = App.catalogs.maps || [];
  const monsters = App.catalogs.monsters || [];
  const bookmarks = App.cache.plans?.bookmarks || [];
  const mapQuery = (App._mapSearch || "").toLowerCase();
  const filteredMaps = maps.filter(m => !mapQuery || (m.name || "").toLowerCase().includes(mapQuery) || String(m.id).includes(mapQuery)).slice(0, 120);
  const monQuery = (App._monSearch || "").toLowerCase();
  const filteredMons = monsters.filter(m => !monQuery || (m.name || "").toLowerCase().includes(monQuery) || String(m.id).includes(monQuery)).slice(0, 120);
  const mt = App.cache.monsterTools;
  const presets = App.boot?.point_weight_presets || [];

  el.innerHTML = `
    <div class="page-header">
      <div>
        <h1 class="page-title">刷怪与传送</h1>
        <p class="page-desc">全地图搜索传送、地点收藏、单次刷怪、清怪与远程拾取、极品点数权重调节</p>
      </div>
      <div class="page-actions">
        <button class="btn btn-sm btn-secondary" onclick="execAction('return_previous_location')" ${gmOn ? "" : "disabled"}>↩ 返回上一传送点</button>
        <button class="btn btn-sm btn-secondary" onclick="loadMonsterToolsNow()">↻ 扫描当前地图怪物/掉落</button>
      </div>
    </div>
    ${gmGuardBanner()}

    <div class="subtabs">
      <button class="subtab ${tab === "teleport" ? "active" : ""}" onclick="setSubtab('world','teleport')">🧭 传送与地点收藏</button>
      <button class="subtab ${tab === "spawn" ? "active" : ""}" onclick="setSubtab('world','spawn')">👹 刷怪与清怪/远程拾取</button>
      <button class="subtab ${tab === "weights" ? "active" : ""}" onclick="setSubtab('world','weights')">🎲 极品附加点数权重</button>
    </div>

    ${tab === "teleport" ? `
      <div class="grid grid-2">
        <div class="card">
          <div class="card-header"><div class="card-title">🗺️ 地图传送</div></div>
          <div class="form-row">
            <input type="text" placeholder="搜索地图名称或 ID…" value="${esc(App._mapSearch || "")}" style="flex:1;"
              oninput="App._mapSearch=this.value;renderCurrentPage();" />
          </div>
          <div class="form-row">
            <select id="wd-map-id" style="flex:2;">
              ${filteredMaps.map(m => `<option value="${m.id}">${esc(m.name)} [${m.id}]</option>`).join("")}
            </select>
            <input type="number" id="wd-map-x" placeholder="X (可空)" style="width:92px;" />
            <input type="number" id="wd-map-y" placeholder="Y (可空)" style="width:92px;" />
            <button class="btn btn-primary btn-sm" onclick="doTeleport()" ${gmOn ? "" : "disabled"}>立即传送</button>
          </div>
        </div>

        <div class="card">
          <div class="card-header">
            <div class="card-title">⭐ 常用地点收藏</div>
            <button class="btn btn-xs btn-secondary" onclick="loadPlansCache()">↻ 刷新收藏</button>
          </div>
          <div class="form-row">
            <input type="text" id="wd-bm-name" placeholder="给当前位置起个名字…" style="flex:1;" />
            <input type="text" id="wd-bm-note" placeholder="备注（可选）" style="flex:1;" />
            <button class="btn btn-sm btn-primary" onclick="saveCurrentBookmark()">收藏当前位置</button>
          </div>
          <div class="item-list" style="max-height:240px;margin-top:8px;">
            ${bookmarks.length ? bookmarks.map(b => `
              <div class="toggle-row">
                <div>
                  <div class="toggle-label">${esc(b.name)}</div>
                  <div class="toggle-hint mono">${esc(mapName(b.map))} (${b.x}, ${b.y}) ${b.note ? "· " + esc(b.note) : ""}</div>
                </div>
                <div style="display:flex;gap:6px;">
                  <button class="btn btn-xs btn-primary" onclick="execAction('teleport',{map:${b.map},x:${b.x},y:${b.y}})" ${gmOn ? "" : "disabled"}>传送</button>
                  <button class="btn btn-xs btn-danger" onclick="removeBookmark('${esc(b.name)}')">删</button>
                </div>
              </div>
            `).join("") : `<div class="muted" style="font-size:12px;">暂无收藏地点，点「收藏当前位置」即可保存。</div>`}
          </div>
        </div>
      </div>
    ` : ""}

    ${tab === "spawn" ? `
      <div class="grid grid-2">
        <div class="card">
          <div class="card-header"><div class="card-title">👹 快捷刷怪 & 原版试炼房</div></div>
          <div class="form-row">
            <input type="text" placeholder="搜索怪物名称或 ID…" value="${esc(App._monSearch || "")}" style="flex:1;"
              oninput="App._monSearch=this.value;renderCurrentPage();" />
          </div>
          <div class="form-row">
            <select id="wd-mon-id" style="flex:2;">
              ${filteredMons.map(m => `<option value="${m.id}">${esc(m.name)} [${m.id}]</option>`).join("")}
            </select>
            <select id="wd-mon-kind" style="width:120px;">
              <option value="0">普通怪</option>
              <option value="1">精英怪</option>
              <option value="2">首领怪</option>
            </select>
            <input type="number" id="wd-mon-cnt" min="1" max="30" value="1" style="width:72px;" />
            <button class="btn btn-primary btn-sm" onclick="doSpawnMonster()" ${gmOn ? "" : "disabled"}>刷怪</button>
          </div>
          <hr style="border:none;border-top:1px solid var(--border);margin:12px 0;" />
          <div style="font-size:12.5px;font-weight:600;margin-bottom:8px;">🏛️ 创建/进入原版试炼副本房 (64/11) & 野怪攻防倍率</div>
          <div class="form-row">
            <div class="field" style="flex:1;"><label>野怪攻击倍率 (0.1–100)</label><input type="number" id="wd-trial-atk" step="0.5" min="0.1" max="100" value="1.0" /></div>
            <div class="field" style="flex:1;"><label>野怪防御倍率 (0.1–100)</label><input type="number" id="wd-trial-def" step="0.5" min="0.1" max="100" value="1.0" /></div>
            <button class="btn btn-secondary btn-sm" style="margin-top:18px;" onclick="execAction('create_challenge_room',{attack_multiplier:parseFloat(document.getElementById('wd-trial-atk').value)||1,defence_multiplier:parseFloat(document.getElementById('wd-trial-def').value)||1})" ${gmOn ? "" : "disabled"}>创建并进入试炼房</button>
          </div>
          <div class="btn-wrap" style="margin-top:8px;">
            <button class="btn btn-xs btn-secondary" onclick="execAction('pause_monster_waves')" ${gmOn ? "" : "disabled"}>⏸ 暂停波次</button>
            <button class="btn btn-xs btn-secondary" onclick="execAction('resume_monster_waves')" ${gmOn ? "" : "disabled"}>▶ 继续波次</button>
            <button class="btn btn-xs btn-danger" onclick="execAction('stop_monster_waves')" ${gmOn ? "" : "disabled"}>⏹ 停止波次</button>
          </div>
        </div>

        <div class="card">
          <div class="card-header">
            <div class="card-title">💥 当前地图一键清怪 & 远程拾取</div>
            <button class="btn btn-xs btn-secondary" onclick="loadMonsterToolsNow()">↻ 扫描当前地图</button>
          </div>
          <div class="form-row">
            <button class="btn btn-danger btn-sm" onclick="execAction('clear_monsters',{radius:12})" ${gmOn ? "" : "disabled"}>清理周围 12 格怪物（原版掉落结算）</button>
            <button class="btn btn-danger btn-sm" onclick="if(confirm('清理当前全图普通/精英/首领怪？')) execAction('clear_monsters',{radius:0})" ${gmOn ? "" : "disabled"}>清理当前全图怪物</button>
          </div>
          ${mt ? `
            <div class="muted" style="font-size:12px;margin:8px 0;">当前地图怪物：<b>${(mt.monsters || []).length}</b> 只 · 地面物品：<b>${(mt.items || []).length}</b> 件</div>
            <div class="table-wrap" style="max-height:220px;">
              <table>
                <thead><tr><th>地面物品</th><th>星数</th><th>坐标</th><th>操作</th></tr></thead>
                <tbody>
                  ${(mt.items || []).slice(0, 60).map(it => `
                    <tr>
                      <td><b>${esc(it.name)}</b></td>
                      <td>${it.quality != null ? esc(qualityName(it.quality)) : "-"}</td>
                      <td class="mono">(${it.x},${it.y})</td>
                      <td><button class="btn btn-xs btn-primary" onclick="execAction('remote_pickup',{tag:${it.tag}})" ${gmOn ? "" : "disabled"}>远程拾取</button></td>
                    </tr>
                  `).join("") || `<tr><td colspan="4" class="muted">地面暂无物品</td></tr>`}
                </tbody>
              </table>
            </div>
          ` : `<div class="muted" style="font-size:12px;margin-top:8px;">点击「扫描当前地图」查看怪物列表与可远程拾取的地面物品。</div>`}
        </div>
      </div>
    ` : ""}

    ${tab === "weights" ? `
      <div class="card">
        <div class="card-header">
          <div>
            <div class="card-title">🎲 极品附加点数概率预设 (1–8点)</div>
            <div class="card-sub">控制装备掉落时 1–8 个极品附加点数的权重分配；支持设置当前地图或全服世界</div>
          </div>
          <div class="page-actions">
            <button class="btn btn-xs btn-secondary" onclick="execAction('reset_scene_weights')" ${gmOn ? "" : "disabled"}>恢复本图原版权重</button>
            <button class="btn btn-xs btn-secondary" onclick="execAction('reset_world_weights')" ${gmOn ? "" : "disabled"}>恢复世界原版权重</button>
          </div>
        </div>
        <div class="grid grid-3" style="gap:10px;">
          ${(Array.isArray(presets) ? presets : Object.entries(presets).map(([name, weights]) => ({ name, weights }))).map(pr => {
            const w = pr.weights || pr.values || [];
            const name = pr.name || pr.label || "预设";
            return `
              <div class="card" style="background:var(--bg-input);padding:12px;">
                <div style="font-weight:700;margin-bottom:4px;">${esc(name)}</div>
                <div class="mono dim" style="font-size:11px;margin-bottom:10px;">[${w.join(", ")}]</div>
                <div style="display:flex;gap:6px;">
                  <button class="btn btn-xs btn-primary" onclick="applyPointWeights(${JSON.stringify(w)}, 'scene')" ${gmOn ? "" : "disabled"}>应用到当前地图</button>
                  <button class="btn btn-xs btn-secondary" onclick="applyPointWeights(${JSON.stringify(w)}, 'world')" ${gmOn ? "" : "disabled"}>应用到世界</button>
                </div>
              </div>
            `;
          }).join("")}
        </div>
      </div>
    ` : ""}
  `;
};

async function doTeleport() {
  const map = parseInt(document.getElementById("wd-map-id")?.value, 10);
  const xv = document.getElementById("wd-map-x")?.value;
  const yv = document.getElementById("wd-map-y")?.value;
  const params = { map };
  if (xv !== "" && yv !== "") { params.x = parseInt(xv, 10); params.y = parseInt(yv, 10); }
  await execAction("teleport", params);
}

async function doSpawnMonster() {
  const monster_id = parseInt(document.getElementById("wd-mon-id")?.value, 10);
  const kind = parseInt(document.getElementById("wd-mon-kind")?.value || "0", 10);
  const quantity = Math.min(30, Math.max(1, parseInt(document.getElementById("wd-mon-cnt")?.value || "1", 10) || 1));
  await execAction("spawn_monster", { monster_id, kind, quantity });
}

async function loadMonsterToolsNow() {
  const res = await execAction("read_monster_tools");
  if (res?.monster_tools) { App.cache.monsterTools = res.monster_tools; renderCurrentPage(); }
}

async function applyPointWeights(weights, scope) {
  await execAction("set_point_weights", { weights, scope });
}

async function loadPlansCache() {
  const res = await execAction("list_user_plans", {}, { silent: true, rerender: false });
  if (res?.plans) { App.cache.plans = res.plans; renderCurrentPage(); }
}

async function saveCurrentBookmark() {
  const name = (document.getElementById("wd-bm-name")?.value || "").trim();
  const note = (document.getElementById("wd-bm-note")?.value || "").trim();
  if (!name) return toast("请输入地点名称", "err");
  const res = await execAction("save_bookmark", { name, note });
  if (res?.plans) { App.cache.plans = res.plans; renderCurrentPage(); }
}

async function removeBookmark(name) {
  const res = await execAction("remove_user_entry", { group: "bookmarks", name });
  if (res?.plans) { App.cache.plans = res.plans; renderCurrentPage(); }
}


/* ============================================================
 * 6. CATALOG & SERVICES (物品与图鉴)
 * ============================================================ */
App.pages.catalog = function renderCatalog(el) {
  if (!App.connected) {
    el.innerHTML = requireConnHtml("物品与图鉴", "极速搜物品发放、套装补缺、制作炼制图鉴、扩包开箱与任务进度查询");
    return;
  }
  const tab = App.subtabs.catalog || "items";
  const gmOn = !!App.snapshot.gm_enabled;
  const items = App.catalogs.items || [];
  const q = (App._itemSearch || "").toLowerCase();
  const filteredItems = items.filter(it => !q || (it.name || "").toLowerCase().includes(q) || String(it.id) === q).slice(0, 120);

  el.innerHTML = `
    <div class="page-header">
      <div>
        <h1 class="page-title">物品发放、图鉴与便捷服务</h1>
        <p class="page-desc">全物品搜索发放、53套套装缺件一键补齐、制作/炼制配方图鉴、原版80格扩包与批量开箱</p>
      </div>
    </div>
    ${gmGuardBanner()}

    <div class="subtabs">
      <button class="subtab ${tab === "items" ? "active" : ""}" onclick="setSubtab('catalog','items')">🎁 物品搜索与发放</button>
      <button class="subtab ${tab === "suits" ? "active" : ""}" onclick="loadContentTab('suits')">👑 套装图鉴与补缺</button>
      <button class="subtab ${tab === "crafting" ? "active" : ""}" onclick="loadContentTab('crafting')">🔨 装备制作配方</button>
      <button class="subtab ${tab === "refining" ? "active" : ""}" onclick="loadContentTab('refining')">⚗️ 装备炼制配方</button>
      <button class="subtab ${tab === "quests" ? "active" : ""}" onclick="loadContentTab('quests')">📜 任务进度图鉴</button>
      <button class="subtab ${tab === "services" ? "active" : ""}" onclick="setSubtab('catalog','services')">🏪 扩包/开箱/原版服务</button>
    </div>

    ${tab === "items" ? `
      <div class="card">
        <div class="form-row">
          <input type="text" placeholder="输入物品名或编号实时搜索（支持全库 ${items.length} 件物品）…" value="${esc(App._itemSearch || "")}" style="flex:2;"
            oninput="App._itemSearch=this.value;renderCurrentPage();" />
          <div class="field" style="width:130px;">
            <select id="cat-give-quality">
              ${[0,1,2,3,4,5,6,7,8].map(s => `<option value="${s}">${esc(qualityName(s))}</option>`).join("")}
            </select>
          </div>
          <input type="number" id="cat-give-qty" min="1" max="99" value="1" style="width:80px;" title="发放数量" />
        </div>
        <div class="table-wrap" style="margin-top:10px;max-height:460px;">
          <table>
            <thead><tr><th>ID</th><th>物品名称</th><th>类型</th><th>操作</th></tr></thead>
            <tbody>
              ${filteredItems.map(it => `
                <tr>
                  <td class="mono muted">${it.id}</td>
                  <td><b>${esc(it.name)}</b></td>
                  <td class="muted">${esc(typeName(it.type))}</td>
                  <td>
                    <button class="btn btn-xs btn-primary" onclick="giveItemQuick(${it.id})" ${gmOn ? "" : "disabled"}>发放</button>
                  </td>
                </tr>
              `).join("")}
            </tbody>
          </table>
        </div>
      </div>
    ` : ""}

    ${(tab === "suits" || tab === "crafting" || tab === "refining" || tab === "quests") ? _renderContentSection(tab, gmOn) : ""}

    ${tab === "services" ? `
      <div class="grid grid-2">
        <div class="card">
          <div class="card-header"><div class="card-title">🎒 背包与仓库原版服务</div></div>
          <div class="form-row">
            <button class="btn btn-primary btn-sm" onclick="execAction('expand_backpack80')" ${gmOn ? "" : "disabled"}>一键按原版规则扩主包至 80 格</button>
            <button class="btn btn-secondary btn-sm" onclick="execAction('expand_warehouse')" ${gmOn ? "" : "disabled"}>扩展仓库格数</button>
          </div>
          <div class="form-row" style="margin-top:10px;">
            <button class="btn btn-secondary btn-sm" onclick="execAction('open_service',{service:'warehouse'})" ${gmOn ? "" : "disabled"}>打开随身仓库</button>
            <button class="btn btn-secondary btn-sm" onclick="execAction('open_service',{service:'shop'})" ${gmOn ? "" : "disabled"}>打开随身商店</button>
            <button class="btn btn-secondary btn-sm" onclick="execAction('repair_equipment',{scope:'equipped',mode:'free'})" ${gmOn ? "" : "disabled"}>免费修理全身</button>
          </div>
        </div>

        <div class="card">
          <div class="card-header"><div class="card-title">🗝️ 宝箱钥匙匹配批量开箱 & 线上商城</div></div>
          <p class="card-sub" style="margin-bottom:10px;">自动匹配背包内 1181–1184 钥匙与 1102–1105 宝箱，按原版脚本逐件开启并读回确认（单次最多 80 个）。</p>
          <div class="form-row">
            <select id="srv-chest-id" style="flex:1;">
              <option value="1102">宝箱 1102（配钥匙 1181）</option>
              <option value="1103">宝箱 1103（配钥匙 1182）</option>
              <option value="1104">宝箱 1104（配钥匙 1183）</option>
              <option value="1105">宝箱 1105（配钥匙 1184）</option>
            </select>
            <input type="number" id="srv-chest-cnt" min="1" max="80" value="10" style="width:85px;" />
            <button class="btn btn-primary btn-sm" onclick="doOpenChests()" ${gmOn ? "" : "disabled"}>批量开箱</button>
          </div>
          <hr style="border:none;border-top:1px solid var(--border);margin:12px 0;" />
          <div class="form-row">
            <button class="btn btn-xs btn-secondary" onclick="openOnlineShopModal()" ${gmOn ? "" : "disabled"}>🛒 管理原版线上商城条目</button>
          </div>
        </div>
      </div>
    ` : ""}
  `;
};

async function doOpenChests() {
  const boxId = parseInt(document.getElementById("srv-chest-id")?.value || "1102", 10);
  const limit = Math.min(80, Math.max(1, parseInt(document.getElementById("srv-chest-cnt")?.value || "10", 10) || 10));
  const keyMap = { 1102: 1181, 1103: 1182, 1104: 1183, 1105: 1184 };
  const keyId = keyMap[boxId];
  const nf = await execAction("read_native_features", {}, { silentSuccess: true, rerender: false });
  const inv = nf?.native_features?.inventory || [];
  const key = inv.find(it => it.id === keyId);
  if (!key) return toast(`主背包中未找到匹配钥匙（ID ${keyId}）`, "err", 4800);
  await execAction("open_chests", {
    tag: key.tag,
    item_id: key.id,
    expected_count: key.count,
    expected_item: key.raw_item_snapshot,
    limit,
  });
}

async function giveItemQuick(itemId) {
  const quantity = parseInt(document.getElementById("cat-give-qty")?.value || "1", 10) || 1;
  const quality = parseInt(document.getElementById("cat-give-quality")?.value || "0", 10) || 0;
  await execAction("give_item", { item_id: itemId, quantity, quality });
}

async function loadContentTab(section) {
  App.subtabs.catalog = section;
  renderCurrentPage();
  const res = await execAction("read_content", { section, text: "" }, { silent: true, rerender: false });
  if (res?.content) {
    App.cache.content[section] = res.content;
    renderCurrentPage();
  }
}

function _renderContentSection(section, gmOn) {
  const rows = App.cache.content[section];
  if (!rows) {
    return `<div class="card"><div class="loading-state">正在读取本版原版图鉴…</div></div>`;
  }
  const q = (App._contentSearch || "").toLowerCase();
  const filtered = rows.filter(r => !q || JSON.stringify(r).toLowerCase().includes(q)).slice(0, 120);

  return `
    <div class="card">
      <div class="form-row" style="margin-bottom:10px;">
        <input type="text" placeholder="搜索图鉴条目…" value="${esc(App._contentSearch || "")}" style="flex:1;"
          oninput="App._contentSearch=this.value;renderCurrentPage();" />
        <button class="btn btn-sm btn-secondary" onclick="loadContentTab('${section}')">↻ 重新核对背包缺料/进度</button>
      </div>
      <div class="table-wrap" style="max-height:480px;">
        <table>
          <thead>
            <tr>
              <th>名称 / ID</th>
              <th>详情与缺口</th>
              <th>操作</th>
            </tr>
          </thead>
          <tbody>
            ${filtered.map(r => {
              if (section === "suits") {
                const parts = (r.items || []).map(it => `${esc(it.name)}(${it.owned ?? "?"}/${it.required_count ?? 1})`).join("、");
                return `
                  <tr>
                    <td><b>${esc(r.name || ("套装#" + r.id))}</b></td>
                    <td class="muted" style="font-size:12px;">${parts}</td>
                    <td style="white-space:nowrap;">
                      <button class="btn btn-xs btn-primary" onclick="execAction('give_bundle',{section:'suits',record_id:${r.id},only_missing:true})" ${gmOn ? "" : "disabled"}>仅补缺件</button>
                      <button class="btn btn-xs btn-secondary" onclick="execAction('give_bundle',{section:'suits',record_id:${r.id},only_missing:false})" ${gmOn ? "" : "disabled"}>领整套</button>
                    </td>
                  </tr>
                `;
              }
              if (section === "crafting" || section === "refining") {
                const mats = (r.materials || []).map(m => `${esc(m.name)}×${m.count}${m.missing > 0 ? `<span class="text-danger">(缺${m.missing})</span>` : ""}`).join("、");
                return `
                  <tr>
                    <td><b>${esc(r.name)}</b> <span class="dim">Lv.${r.level ?? "-"}</span></td>
                    <td class="muted" style="font-size:12px;">费用 ${fmtNum(r.money)} · ${mats}</td>
                    <td style="white-space:nowrap;">
                      <button class="btn btn-xs btn-secondary" onclick="execAction('give_bundle',{section:'${section}',record_id:${r.id},only_missing:true})" ${gmOn ? "" : "disabled"}>领缺料</button>
                      ${section === "crafting" ? `<button class="btn btn-xs btn-primary" onclick="execAction('craft_recipe',{recipe_id:${r.id}})" ${gmOn ? "" : "disabled"}>原版制作</button>` : ""}
                    </td>
                  </tr>
                `;
              }
              return `
                <tr>
                  <td><b>${esc(r.xQuestName || ("任务#" + r.quest_id))}</b> <span class="pill ${r.is_current ? "pill-emerald" : "pill-muted"}">阶段 ${r.step}</span></td>
                  <td class="muted" style="font-size:12px;">${esc(r.xRequire || "")} · 奖励：${esc(r.xReward || "无")}</td>
                  <td><button class="btn btn-xs btn-secondary" onclick="execAction('set_quest',{quest_id:${r.quest_id},step:${r.step}})" ${gmOn ? "" : "disabled"}>设为此阶段</button></td>
                </tr>
              `;
            }).join("")}
          </tbody>
        </table>
      </div>
    </div>
  `;
}


/* ============================================================
 * 7. SYSTEM, PLANS, BACKUPS & DIAGNOSTICS (方案与诊断)
 * ============================================================ */
App.pages.system = function renderSystem(el) {
  const tab = App.subtabs.system || "plans";
  const plans = App.cache.plans?.profiles || [];
  const backups = App.cache.backups || [];
  const diag = App.cache.diagnose;

  el.innerHTML = `
    <div class="page-header">
      <div>
        <h1 class="page-title">方案管理、存档备份与环境诊断</h1>
        <p class="page-desc">保存多套职业方案重连后一键应用；遇到连接失败时用一键诊断快速排查</p>
      </div>
    </div>

    <div class="subtabs">
      <button class="subtab ${tab === "plans" ? "active" : ""}" onclick="setSubtab('system','plans');loadPlansCache();">💾 多套方案</button>
      <button class="subtab ${tab === "backups" ? "active" : ""}" onclick="setSubtab('system','backups');loadBackupsNow();">🗂️ 存档备份与恢复</button>
      <button class="subtab ${tab === "diagnose" ? "active" : ""}" onclick="setSubtab('system','diagnose');runDiagnoseNow();">🩺 一键环境诊断</button>
      <button class="subtab ${tab === "logs" ? "active" : ""}" onclick="setSubtab('system','logs')">📜 运行日志</button>
    </div>

    ${tab === "plans" ? `
      <div class="card">
        <div class="card-header">
          <div class="card-title">💾 职业/角色配置方案（挂机 + 强化 + 倍率 + 特戒）</div>
          <button class="btn btn-xs btn-secondary" onclick="loadPlansCache()">↻ 刷新方案</button>
        </div>
        <div class="form-row" style="margin-bottom:12px;">
          <input type="text" id="sys-plan-name" placeholder="输入新方案名称（如：战士挂机刷祖玛）…" style="flex:1;" />
          <button class="btn btn-primary btn-sm" onclick="saveCurrentPlan()" ${App.connected ? "" : "disabled"}>保存当前全部设置为方案</button>
        </div>
        <div class="item-list">
          ${plans.length ? plans.map(pl => `
            <div class="toggle-row">
              <div>
                <div class="toggle-label">${esc(pl.name)}</div>
                <div class="toggle-hint">重连后可一键恢复此方案（不会自动开启挂机）</div>
              </div>
              <div style="display:flex;gap:6px;">
                <button class="btn btn-xs btn-primary" onclick="execAction('apply_user_plan',{name:'${esc(pl.name)}'})" ${App.connected ? "" : "disabled"}>一键应用</button>
                <button class="btn btn-xs btn-danger" onclick="removePlan('${esc(pl.name)}')">删除</button>
              </div>
            </div>
          `).join("") : `<div class="empty-state" style="padding:24px;">暂无保存的方案，点击「刷新方案」或新建一个方案。</div>`}
        </div>
      </div>
    ` : ""}

    ${tab === "backups" ? `
      <div class="card">
        <div class="card-header">
          <div>
            <div class="card-title">🗂️ 存档与配置备份列表</div>
            <div class="card-sub">恢复备份前请先完全退出游戏；恢复失败时会自动回退已替换文件</div>
          </div>
          <div class="page-actions">
            <button class="btn btn-sm btn-primary" onclick="execAction('backup')" ${App.connected ? "" : "disabled"}>💾 立即备份当前存档</button>
            <button class="btn btn-sm btn-secondary" onclick="loadBackupsNow()">↻ 刷新列表</button>
          </div>
        </div>
        <div class="item-list">
          ${backups.length ? backups.map(b => `
            <div class="toggle-row">
              <div>
                <div class="toggle-label mono">${esc(b.name)}</div>
                <div class="toggle-hint">${b.valid ? "✅ 文件校验完整" : "⚠️ 校验异常"} · ${b.file_count ?? "-"} 个文件</div>
              </div>
              <button class="btn btn-xs btn-danger" onclick="if(confirm('请确认游戏已退出！确定恢复到备份 ${esc(b.name)}？')) execAction('restore_backup',{name:'${esc(b.name)}'})">恢复此备份</button>
            </div>
          `).join("") : `<div class="empty-state" style="padding:24px;">点击右上角「刷新列表」读取历史备份。</div>`}
        </div>
      </div>
    ` : ""}

    ${tab === "diagnose" ? `
      <div class="card">
        <div class="card-header">
          <div>
            <div class="card-title">🩺 运行环境与游戏版本核查</div>
            <div class="card-sub">快速定位「打不开 / 连不上 / 文件不匹配 / 权限不足」原因</div>
          </div>
          <div class="page-actions">
            <button class="btn btn-sm btn-primary" onclick="runDiagnoseNow()">🔍 重新检测</button>
            <button class="btn btn-sm btn-secondary" onclick="exportFeedbackZip()">📦 导出脱敏反馈包</button>
          </div>
        </div>
        ${diag ? `
          <div class="banner ${diag.supported_game ? "banner-ok" : "banner-warn"}">
            <span>${diag.supported_game ? "✅" : "⚠️"}</span>
            <div><b>诊断结论：</b>${esc(diag.conclusion || "")}</div>
          </div>
          <div class="grid grid-3" style="gap:10px;margin-bottom:12px;">
            <div class="toggle-row"><div class="toggle-label">游戏目录</div><div class="mono muted" style="font-size:12px;">${esc(App.root)}</div></div>
            <div class="toggle-row"><div class="toggle-label">系统 / 助手架构</div><div class="mono muted">${esc(diag.system ? `${diag.system.name} ${diag.system.release} (${diag.system.machine}) · 助手 ${diag.system.helper_bits}位` : "-")}</div></div>
            <div class="toggle-row"><div class="toggle-label">运行进程</div><div class="mono muted">BackMir: ${diag.game_processes?.["backmir.exe"] ?? 0} · GameSvr: ${diag.game_processes?.["gamesvr.exe"] ?? 0}</div></div>
          </div>
          <div class="table-wrap">
            <table>
              <thead><tr><th>核心文件</th><th>校验结果</th><th>实际 SHA256 (前12位)</th></tr></thead>
              <tbody>
                ${(diag.files || []).map(f => `
                  <tr>
                    <td class="mono"><b>${esc(f.file)}</b></td>
                    <td><span class="pill ${f.matches ? "pill-emerald" : "pill-danger"}">${f.matches ? "✓ 匹配" : "✗ 缺失或版本不符"}</span></td>
                    <td class="mono muted">${esc((f.sha256 || "-").slice(0, 12))}</td>
                  </tr>
                `).join("")}
              </tbody>
            </table>
          </div>
        ` : `<div class="empty-state" style="padding:24px;">点击「重新检测」运行一键环境诊断。</div>`}
      </div>
    ` : ""}

    ${tab === "logs" ? `
      <div class="card">
        <div class="card-header">
          <div class="card-title">📜 助手实时运行日志</div>
          <span class="muted" style="font-size:12px;">同步写入 assist/gm_helper.log</span>
        </div>
        <div class="log-box" id="sys-live-logs" style="max-height:500px;">
          ${_renderLogLines()}
        </div>
      </div>
    ` : ""}
  `;
};

function _renderLogLines() {
  const list = (App.logs || []).slice().reverse();
  if (!list.length) return `<div class="muted">暂无日志。</div>`;
  return list.map(l => `
    <div class="log-line">
      <span class="log-time">${esc(l.time)}</span>
      <span class="log-${esc(l.level)}">${esc(l.message)}</span>
    </div>
  `).join("");
}

window.patchLogsLive = function () {
  const box = document.getElementById("sys-live-logs");
  if (box) box.innerHTML = _renderLogLines();
};

async function saveCurrentPlan() {
  const name = (document.getElementById("sys-plan-name")?.value || "").trim();
  if (!name) return toast("请输入方案名称", "err");
  const res = await execAction("save_user_plan", { name });
  if (res?.plans) { App.cache.plans = res.plans; renderCurrentPage(); }
}

async function removePlan(name) {
  const res = await execAction("remove_user_entry", { group: "profiles", name });
  if (res?.plans) { App.cache.plans = res.plans; renderCurrentPage(); }
}

async function loadBackupsNow() {
  const res = await execAction("list_backups", {}, { silent: true, rerender: false });
  if (res?.backups) { App.cache.backups = res.backups; renderCurrentPage(); }
}

async function runDiagnoseNow() {
  const res = await execAction("diagnose", {}, { silent: true, rerender: false });
  if (res?.report) { App.cache.diagnose = res.report; renderCurrentPage(); }
}

async function exportFeedbackZip() {
  const res = await execAction("feedback", {});
  if (res?.path) toast(`反馈包已导出至：${res.path}`, "ok", 6000);
}

async function openOnlineShopModal() {
  const res = await execAction("read_online_shop", {}, { silent: true, rerender: false });
  if (!res?.online_shop) return;
  const rows = res.online_shop.items || [];
  const html = `
    <div class="form-row" style="margin-bottom:10px;">
      <input type="number" id="osh-item-id" placeholder="物品 ID" style="width:120px;" />
      <input type="number" id="osh-val" placeholder="条目值 (0–65535)" value="100" style="width:140px;" />
      <button class="btn btn-primary btn-sm" onclick="execAction('add_online_shop_item',{item_id:parseInt(document.getElementById('osh-item-id').value,10),value:parseInt(document.getElementById('osh-val').value,10)}).then(()=>openOnlineShopModal())">添加条目</button>
    </div>
    <div class="table-wrap" style="max-height:320px;">
      <table>
        <thead><tr><th>物品</th><th>ID</th><th>值</th><th>操作</th></tr></thead>
        <tbody>
          ${rows.map(r => `
            <tr>
              <td><b>${esc(r.name)}</b></td>
              <td class="mono">${r.item_id}</td>
              <td class="mono">${r.value}</td>
              <td><button class="btn btn-xs btn-danger" onclick="execAction('remove_online_shop_item',{item_id:${r.item_id},expected_value:${r.value}}).then(()=>openOnlineShopModal())">删除</button></td>
            </tr>
          `).join("") || `<tr><td colspan="4" class="muted">当前商城无条目</td></tr>`}
        </tbody>
      </table>
    </div>
  `;
  openModal("原版线上商城条目管理（仅本次运行生效）", html);
}


/* ============================================================
 * 8. GAMEPLAY EXPANSION HUB (玩法扩展中心 — 独立开关 Mod)
 * ============================================================ */
App.pages.mods = function renderMods(el) {
  const mods = App.mods || {
    modules: { endless_rift: false, bounty_board: false, kanai_cube: false, ambush_events: false },
    points: 0,
    rift: { best_floor: 0, current_floor: 1, active: false, active_floor: 0, cleared_count: 0, last_reward: "" },
    bounties: [],
    cube: { growth_counts: {}, total_forges: 0 },
    ambush: { interval_minutes: 5, total_triggered: 0, active_boss: "" },
  };
  const m = mods.modules || {};
  const rift = mods.rift || {};
  const bounties = mods.bounties || [];
  const amb = mods.ambush || {};
  const gmOn = App.connected && !!App.snapshot.gm_enabled;
  const bagItems = App.cache.equipment?.items || [];

  el.innerHTML = `
    <div class="page-header">
      <div>
        <h1 class="page-title">✨ 玩法扩展中心（可选单机 Mod）</h1>
        <p class="page-desc">不修改游戏本体文件、不污染原版存档；每个新玩法均带独立开关，想玩哪个开哪个，延长单机刷宝乐趣</p>
      </div>
      <div class="page-actions">
        <div class="status-pill" style="border-color:rgba(229,169,60,0.45);background:var(--accent-soft);color:var(--accent);">
          💎 秘境 / 悬赏点数：<b class="mono" style="font-size:15px;">${fmtNum(mods.points || 0)}</b>
        </div>
      </div>
    </div>
    ${App.connected ? gmGuardBanner() : `<div class="banner banner-info"><span>ℹ️</span><div>你现在就可以预先开关想启用的扩展模块；连接游戏并开启 GM 后即可进入挑战与锻造。</div></div>`}

    <!-- 4 Toggleable Expansion Module Cards -->
    <div class="grid grid-2" style="margin-bottom:16px;">
      <!-- Module 1: Endless Rift -->
      <div class="card">
        <div class="card-header">
          <div>
            <div class="card-title">🗼 无尽秘境 · 1–100 层爬塔挑战</div>
            <div class="card-sub">每层自动递增怪物攻防倍率（1.0× → 15.8×），每 5 层为双首领 Boss 层，通关自动发奖</div>
          </div>
          <label class="switch">
            <input type="checkbox" ${m.endless_rift ? "checked" : ""} onchange="modAction('toggle',{module:'endless_rift',enabled:this.checked})" />
            <span class="slider"></span>
          </label>
        </div>
        <div class="grid grid-3" style="gap:8px;margin-bottom:10px;">
          <div class="stat-card" style="padding:10px;"><div class="stat-label">历史最高层</div><div class="stat-value text-accent mono" style="font-size:17px;">${rift.best_floor || 0} 层</div></div>
          <div class="stat-card" style="padding:10px;"><div class="stat-label">累计通关</div><div class="stat-value mono" style="font-size:17px;">${rift.cleared_count || 0} 次</div></div>
          <div class="stat-card" style="padding:10px;"><div class="stat-label">状态</div><div class="stat-value" style="font-size:14px;">${rift.active ? `<span class="text-emerald">第 ${rift.active_floor} 层激战中</span>` : "待命"}</div></div>
        </div>
        ${rift.last_reward ? `<div class="muted" style="font-size:12px;margin-bottom:10px;">📢 ${esc(rift.last_reward)}</div>` : ""}
        <div class="form-row">
          <div class="field" style="width:120px;">
            <label>挑战层数 (1–100)</label>
            <input type="number" id="mod-rift-floor" min="1" max="100" value="${rift.current_floor || 1}" />
          </div>
          <button class="btn btn-primary btn-sm" style="margin-top:18px;" onclick="modAction('start_rift',{floor:parseInt(document.getElementById('mod-rift-floor').value,10)||1})" ${m.endless_rift && gmOn ? "" : "disabled"}>🚀 开启本层秘境</button>
          ${rift.active ? `<button class="btn btn-danger btn-sm" style="margin-top:18px;" onclick="execAction('stop_monster_waves')">⏹ 放弃当前波次</button>` : ""}
        </div>
      </div>

      <!-- Module 2: Bounty Board -->
      <div class="card">
        <div class="card-header">
          <div>
            <div class="card-title">📜 猎魔悬赏委托板</div>
            <div class="card-sub">刷图挂机/爬塔时自动累计进度，完成即可领取秘境点数与金币奖励</div>
          </div>
          <div style="display:flex;align-items:center;gap:8px;">
            <button class="btn btn-xs btn-secondary" onclick="modAction('refresh_bounties')" ${m.bounty_board ? "" : "disabled"}>↻ 刷新委托</button>
            <label class="switch">
              <input type="checkbox" ${m.bounty_board ? "checked" : ""} onchange="modAction('toggle',{module:'bounty_board',enabled:this.checked})" />
              <span class="slider"></span>
            </label>
          </div>
        </div>
        <div class="grid" style="gap:8px;">
          ${bounties.map(b => {
            const done = (b.progress || 0) >= (b.target || 1);
            const pct = Math.min(100, Math.round(((b.progress || 0) / Math.max(1, b.target || 1)) * 100));
            return `
              <div class="toggle-row" style="flex-direction:column;align-items:stretch;gap:6px;">
                <div style="display:flex;align-items:center;justify-content:space-between;gap:8px;">
                  <div>
                    <div class="toggle-label" style="font-size:12.5px;">${esc(b.title)}</div>
                    <div class="toggle-hint">奖励：+${b.reward_points} 点 · +${fmtNum(b.reward_gold)} 金币</div>
                  </div>
                  ${b.claimed ? `<span class="pill pill-muted">已领取</span>` : `
                    <button class="btn btn-xs ${done ? "btn-emerald" : "btn-secondary"}" onclick="modAction('claim_bounty',{bounty_id:'${esc(b.id)}'})" ${m.bounty_board && done && App.connected ? "" : "disabled"}>
                      ${done ? "领取奖励" : `${b.progress || 0}/${b.target}`}
                    </button>
                  `}
                </div>
                <div class="bar-track" style="margin-top:0;"><div class="bar-fill bar-mp" style="width:${pct}%"></div></div>
              </div>
            `;
          }).join("")}
        </div>
      </div>

      <!-- Module 3: Fair Kanai Cube & Weapon Growth -->
      <div class="card">
        <div class="card-header">
          <div>
            <div class="card-title">🔮 公平消耗型 · 卡奈魔盒 & 装备成长</div>
            <div class="card-sub">拒绝白嫖毁寿命！用刷怪/爬塔/悬赏赚来的秘境点数，一步步升星、抽词缀、喂养武器成长</div>
          </div>
          <label class="switch">
            <input type="checkbox" ${m.kanai_cube ? "checked" : ""} onchange="modAction('toggle',{module:'kanai_cube',enabled:this.checked})" />
            <span class="slider"></span>
          </label>
        </div>
        <div class="form-row">
          <select id="mod-cube-tag" style="flex:2;">
            ${bagItems.length ? bagItems.map(it => {
              const glv = (mods.cube?.growth_counts || {})[String(it.tag)] || 0;
              return `<option value="${it.tag}">${esc(it.name)} (${it.properties?.quality ?? it.quality ?? 0}★ · 词缀${(it.affixes || []).length}/6 · 成长Lv.${glv})</option>`;
            }).join("") : `<option value="">请先点击右侧读取主背包装备</option>`}
          </select>
          <button class="btn btn-xs btn-secondary" onclick="loadEquipmentBag()" ${App.connected ? "" : "disabled"}>↻ 读取主包</button>
        </div>
        <div class="btn-wrap" style="margin-top:10px;">
          <button class="btn btn-sm btn-primary" onclick="runCubeForge('star_up')" ${m.kanai_cube && gmOn && bagItems.length ? "" : "disabled"}>⭐ 装备升星 (+1★)</button>
          <button class="btn btn-sm btn-secondary" onclick="runCubeForge('random_affix')" ${m.kanai_cube && gmOn && bagItems.length ? "" : "disabled"}>🎲 随机词缀 (150点)</button>
          <button class="btn btn-sm btn-emerald" onclick="runCubeForge('weapon_growth')" ${m.kanai_cube && gmOn && bagItems.length ? "" : "disabled"}>🔥 装备成长 (+1主属性)</button>
        </div>
        <div class="dim" style="font-size:11.5px;margin-top:8px;">
          升星消耗：100×目标星数点 · 成长消耗：80×目标成长级数点 · 累计锻造：${mods.cube?.total_forges || 0} 次（挂机击杀怪物也会自动累积点数）
        </div>
      </div>

      <!-- Module 4: Dynamic Ambush Events -->
      <div class="card">
        <div class="card-header">
          <div>
            <div class="card-title">👹 动态乱入 · 宝藏首领事件</div>
            <div class="card-sub">挂机刷图期间定时在你身边乱入一只高掉率首领怪，打破单机刷图单调感</div>
          </div>
          <label class="switch">
            <input type="checkbox" ${m.ambush_events ? "checked" : ""} onchange="modAction('toggle',{module:'ambush_events',enabled:this.checked})" />
            <span class="slider"></span>
          </label>
        </div>
        <div class="form-row">
          <div class="field" style="flex:1;">
            <label>自动乱入间隔（3–30 分钟）</label>
            <input type="number" id="mod-ambush-min" min="3" max="30" value="${amb.interval_minutes || 5}" />
          </div>
          <button class="btn btn-secondary btn-sm" style="margin-top:18px;" onclick="modAction('set_ambush_interval',{minutes:parseInt(document.getElementById('mod-ambush-min').value,10)||5})">保存间隔</button>
          <button class="btn btn-primary btn-sm" style="margin-top:18px;" onclick="modAction('trigger_ambush')" ${m.ambush_events && gmOn ? "" : "disabled"}>⚡ 立即触发一次乱入</button>
        </div>
        <div class="muted" style="font-size:12px;margin-top:8px;">
          累计乱入：<b>${amb.total_triggered || 0}</b> 次 ${amb.active_boss ? `· 最近乱入：<b class="text-accent">${esc(amb.active_boss)}</b>` : ""}
        </div>
      </div>
    </div>
  `;
};

async function modAction(op, extra = {}) {
  const res = await apiPost("/api/mods/action", { op, ...extra });
  if (res.logs) App.logs = res.logs;
  if (res.mods) App.mods = res.mods;
  if (res.snapshot) App.snapshot = res.snapshot;
  if (res.equipment) App.cache.equipment = res.equipment;
  if (!res.ok) {
    toast(res.error || "扩展操作失败", "err", 4800);
    return;
  }
  if (res.message) toast(res.message, "ok");
  updateTopbar();
  renderCurrentPage();
}

async function runCubeForge(forgeOp) {
  const tag = parseInt(document.getElementById("mod-cube-tag")?.value || "0", 10);
  if (!tag) return toast("请先读取主背包并选择一件装备", "err");
  await modAction("cube_forge", { forge_op: forgeOp, tag });
}
