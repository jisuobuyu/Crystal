/* BackMir GM Assistant v20 — Core Pages: Dashboard, Automation, Equipment Workbench */

/* ============================================================
 * 1. DASHBOARD (总览与快捷)
 * ============================================================ */
App.pages.dashboard = function renderDashboard(el) {
  if (!App.connected || !App.snapshot?.player) {
    const errHtml = App.connectError ? `
      <div class="banner banner-danger">
        <span>❌</span>
        <div style="flex:1">
          <div style="font-weight:700;margin-bottom:3px;">连接失败：${esc(App.connectError.error)}</div>
          <div style="font-size:12.5px;">${esc(App.connectError.hint)}</div>
        </div>
        <button class="btn btn-sm btn-secondary" onclick="setPage('system')">打开环境诊断</button>
      </div>
    ` : "";

    el.innerHTML = `
      <div class="page-header">
        <div>
          <h1 class="page-title">欢迎使用 Crystal GM 助手</h1>
          <p class="page-desc">直连 Crystal 服务端管理接口 · 未配置时自动回退到聊天指令代理</p>
        </div>
      </div>
      ${errHtml}
      <div class="grid grid-3" style="margin-bottom:16px;">
        <div class="card">
          <div class="card-title">1️⃣ 启动单机游戏</div>
          <p class="card-sub" style="margin-top:6px;">先启动您的梦回传奇 3.11.01 单机版，并登录进入游戏角色画面。</p>
        </div>
        <div class="card">
          <div class="card-title">2️⃣ 一键自动连接</div>
          <p class="card-sub" style="margin-top:6px;">无需纠结解压位置，助手会自动扫描正在运行的 BackMir.exe 与 GameSvr.exe。</p>
        </div>
        <div class="card">
          <div class="card-title">3️⃣ 按需开启 GM</div>
          <p class="card-sub" style="margin-top:6px;">仅挂机拾取无需开 GM；改装备、调倍率、职业强化或发物品时一键开启即可。</p>
        </div>
      </div>
      <div class="card" style="text-align:center;padding:34px 20px;">
        <div style="font-size:32px;margin-bottom:10px;">⚡</div>
        <div style="font-size:16px;font-weight:700;margin-bottom:6px;">准备好连接游戏了吗？</div>
        <div class="muted" style="font-size:12.5px;margin-bottom:18px;">如果游戏是以管理员权限启动的，请右键「以管理员身份运行」本助手。</div>
        <div style="display:flex;gap:10px;justify-content:center;">
          <button class="btn btn-primary" onclick="connectGame()">立即连接游戏</button>
          <button class="btn btn-secondary" onclick="setPage('system')">先跑环境诊断</button>
        </div>
      </div>
    `;
    return;
  }

  const p = App.snapshot.player;
  const boosts = App.snapshot.class_boosts || {};
  const rates = App.snapshot.rates || {};
  const gmOn = !!App.snapshot.gm_enabled;
  const hpPct = p.max_hp ? Math.min(100, Math.round((p.hp / p.max_hp) * 100)) : 0;
  const mpPct = p.max_mp ? Math.min(100, Math.round((p.mp / p.max_mp) * 100)) : 0;
  const curAttackMs = boosts.attack_interval_ms || 0;
  const curMove = boosts.move_speed || 0;
  const curSummon = boosts.summon_limit || 0;

  el.innerHTML = `
    <div class="page-header">
      <div>
        <h1 class="page-title">总览与快捷控制</h1>
        <p class="page-desc">实时角色状态与最高频的爽玩开关集中在这里，改完即刻读回确认</p>
      </div>
      <div class="page-actions">
        <button class="btn btn-sm btn-secondary" onclick="execAction('heal')" ${gmOn ? "" : "disabled"}>❤️ 满血满蓝</button>
        <button class="btn btn-sm btn-secondary" onclick="execAction('repair_equipment', {scope:'equipped', mode:'free'})" ${gmOn ? "" : "disabled"}>🔧 免费修全身</button>
        <button class="btn btn-sm btn-secondary" onclick="execAction('open_service', {service:'warehouse'})" ${gmOn ? "" : "disabled"}>🏦 随身仓库</button>
        <button class="btn btn-sm btn-secondary" onclick="execAction('backup')">💾 立即备份存档</button>
      </div>
    </div>
    ${gmGuardBanner()}

    <!-- 4 Live Stat Cards -->
    <div class="grid grid-4" style="margin-bottom:16px;">
      <div class="stat-card">
        <div class="stat-label">${esc(p.name || "角色")} · ${esc(jobName(p.job))}</div>
        <div class="stat-value" id="hud-level">Lv.${p.level ?? "-"}</div>
        <div class="stat-sub mono" id="hud-exp">经验 ${fmtNum(p.exp)} / ${fmtNum(p.max_exp)}</div>
      </div>
      <div class="stat-card">
        <div class="stat-label">生命 / 魔法</div>
        <div class="stat-value mono" style="font-size:15px;" id="hud-hpmp">${fmtNum(p.hp)}/${fmtNum(p.max_hp)} · ${fmtNum(p.mp)}/${fmtNum(p.max_mp)}</div>
        <div class="bar-track"><div class="bar-fill bar-hp" id="hud-hp-bar" style="width:${hpPct}%"></div></div>
        <div class="bar-track"><div class="bar-fill bar-mp" id="hud-mp-bar" style="width:${mpPct}%"></div></div>
      </div>
      <div class="stat-card">
        <div class="stat-label">金币 / 绑定金币</div>
        <div class="stat-value text-accent mono" style="font-size:17px;" id="hud-gold">${fmtNum(p.gold)}</div>
        <div class="stat-sub mono" id="hud-bgold">绑定金币：${fmtNum(p.bound_gold)}</div>
      </div>
      <div class="stat-card">
        <div class="stat-label">当前位置</div>
        <div class="stat-value" style="font-size:16px;" id="hud-map">${esc(mapName(p.map_id))}</div>
        <div class="stat-sub mono" id="hud-coords">坐标 (${p.x ?? "-"}, ${p.y ?? "-"}) · 背包空位 ${p.bag_free ?? App.snapshot.automation?.bag_free ?? "-"}</div>
      </div>
    </div>

    <!-- High-Frequency Toggles & Sliders -->
    <div class="grid grid-2">
      <!-- Left: Combat & Convenience Boosts -->
      <div class="card">
        <div class="card-header">
          <div>
            <div class="card-title">⚡ 职业与便捷强化</div>
            <div class="card-sub">临时生效，关闭 GM 或退出助手后自动恢复原版入口</div>
          </div>
          <button class="btn btn-xs btn-ghost" onclick="execAction('reset_class_boosts')" ${gmOn ? "" : "disabled"}>全部恢复原版</button>
        </div>

        <div class="grid grid-2" style="gap:8px;margin-bottom:12px;">
          ${_boostToggle("no_durability", "装备不掉耐久", "武器衣服不损耗", !!boosts.no_durability)}
          ${_boostToggle("no_mana", "技能免蓝耗", "施法不消耗 MP", !!boosts.no_mana)}
          ${_boostToggle("no_skill_cooldown", "技能零冷却", "无视技能 CD", !!boosts.no_skill_cooldown)}
          ${_boostToggle("warrior_fire", "刀刀烈火（100% 触发）", "须已学烈火剑法，刀刀必出烈火", !!boosts.warrior_fire)}
          ${_boostToggle("gm_stealth", "GM 怪物隐身", "默认关闭；开启后怪物不会主动引怪（打触龙神勿开）", gmOn ? !boosts.normal_aggro : false)}
          ${_boostToggle("gm_godmode", "GM 无敌免伤", "默认关闭；开启后免疫伤害（护身/复活戒不触发）", gmOn ? !boosts.normal_damage : false)}
        </div>

        <div class="form-row" style="margin-top:8px;">
          <div class="field" style="flex:1;">
            <label>道士召唤上限 (0=原版, 1–15)</label>
            <input type="number" id="dash-summon" min="0" max="15" value="${curSummon}" />
          </div>
          <div class="field" style="flex:1;">
            <label>攻速/施法间隔 ms (越小越快，0=原版)</label>
            <input type="number" id="dash-atkms" min="0" max="1000" step="20" value="${curAttackMs}" />
          </div>
          <div class="field" style="flex:1;">
            <label>持续移速加成 (0=原版, 1–10)</label>
            <input type="number" id="dash-move" min="0" max="10" value="${curMove}" />
          </div>
        </div>
        <div class="chip-list" style="margin:6px 0 10px;">
          <span class="dim" style="font-size:11.5px;align-self:center;">快捷攻速：</span>
          <button class="btn btn-xs btn-ghost" onclick="document.getElementById('dash-atkms').value=0">原版</button>
          <button class="btn btn-xs btn-ghost" onclick="document.getElementById('dash-atkms').value=350">2倍攻速</button>
          <button class="btn btn-xs btn-ghost" onclick="document.getElementById('dash-atkms').value=200">3倍攻速</button>
          <button class="btn btn-xs btn-ghost" onclick="document.getElementById('dash-atkms').value=120">极速(120ms)</button>
          <span class="dim" style="font-size:11.5px;align-self:center;margin-left:6px;">快捷移速：</span>
          <button class="btn btn-xs btn-ghost" onclick="document.getElementById('dash-move').value=0">原版</button>
          <button class="btn btn-xs btn-ghost" onclick="document.getElementById('dash-move').value=4">翻倍(+4)</button>
          <button class="btn btn-xs btn-ghost" onclick="document.getElementById('dash-move').value=7">飞步(+7)</button>
          <button class="btn btn-xs btn-ghost" onclick="document.getElementById('dash-move').value=10">极速(+10)</button>
        </div>

        <div style="margin-top:10px;display:flex;gap:8px;flex-wrap:wrap;">
          <button class="btn btn-primary btn-sm" onclick="applyDashBoosts()" ${gmOn ? "" : "disabled"}>应用上述强化设置</button>
          <button class="btn btn-secondary btn-sm" onclick="togglePotionSaving()" ${gmOn ? "" : "disabled"}>
            🧪 普通恢复药免消耗：${boosts.no_potion_cost ? "已开启" : "已关闭"}
          </button>
        </div>
      </div>

      <!-- Right: Rings + Rates -->
      <div class="grid" style="gap:14px;">
        <div class="card">
          <div class="card-header">
            <div>
              <div class="card-title">💍 免戴四大特戒效果</div>
              <div class="card-sub">无需装备特戒即可生效；详细参数可在「角色与强化」中微调</div>
            </div>
          </div>
          <div class="grid grid-2" style="gap:8px;margin-bottom:10px;">
            ${_boostToggle("ring_paralysis", "麻痹戒指效果", "攻击概率麻痹目标", !!boosts.ring_paralysis)}
            ${_boostToggle("ring_shield", "护身戒指效果", "优先消耗魔法抵伤", !!boosts.ring_shield)}
            ${_boostToggle("ring_revive", "复活戒指效果", "致命伤害原地复活", !!boosts.ring_revive)}
            ${_boostToggle("ring_teleport", "传送戒指效果", "允许使用传送指令", !!boosts.ring_teleport)}
          </div>
          <button class="btn btn-primary btn-sm" onclick="applyDashBoosts()" ${gmOn ? "" : "disabled"}>应用特戒开关</button>
        </div>

        <div class="card">
          <div class="card-header">
            <div>
              <div class="card-title">📈 经验与掉率倍率</div>
              <div class="card-sub">当前：经验 ${rates.exp_multiplier || 1}× · 掉率 ${rates.drop_multiplier || 1}×（掉率概率上限 100%）</div>
            </div>
          </div>
          <div class="form-row">
            <div class="field" style="flex:1;">
              <label>经验倍率 (1–100)</label>
              <input type="number" id="dash-exp-rate" min="1" max="100" value="${rates.exp_multiplier || 1}" />
            </div>
            <button class="btn btn-secondary btn-sm" style="margin-top:18px;" onclick="setDashRate('exp')" ${gmOn ? "" : "disabled"}>应用经验倍率</button>
            <div class="field" style="flex:1;">
              <label>掉率倍率 (1–10)</label>
              <input type="number" id="dash-drop-rate" min="1" max="10" value="${rates.drop_multiplier || 1}" />
            </div>
            <button class="btn btn-secondary btn-sm" style="margin-top:18px;" onclick="setDashRate('drop')" ${gmOn ? "" : "disabled"}>应用掉率倍率</button>
          </div>
        </div>
      </div>
    </div>
  `;
};

function _boostToggle(key, label, hint, checked) {
  return `
    <div class="toggle-row">
      <div class="toggle-info">
        <div class="toggle-label">${esc(label)}</div>
        <div class="toggle-hint">${esc(hint)}</div>
      </div>
      <label class="switch">
        <input type="checkbox" data-boost-key="${key}" ${checked ? "checked" : ""} />
        <span class="slider"></span>
      </label>
    </div>
  `;
}

window.patchDashboardLive = function () {
  const p = App.snapshot?.player;
  if (!p) return;
  const setTxt = (id, v) => { const n = document.getElementById(id); if (n) n.textContent = v; };
  setTxt("hud-level", `Lv.${p.level ?? "-"}`);
  setTxt("hud-exp", `经验 ${fmtNum(p.exp)} / ${fmtNum(p.max_exp)}`);
  setTxt("hud-hpmp", `${fmtNum(p.hp)}/${fmtNum(p.max_hp)} · ${fmtNum(p.mp)}/${fmtNum(p.max_mp)}`);
  setTxt("hud-gold", fmtNum(p.gold));
  setTxt("hud-bgold", `绑定金币：${fmtNum(p.bound_gold)}`);
  setTxt("hud-map", mapName(p.map_id));
  setTxt("hud-coords", `坐标 (${p.x ?? "-"}, ${p.y ?? "-"}) · 背包空位 ${p.bag_free ?? App.snapshot.automation?.bag_free ?? "-"}`);
  const hpBar = document.getElementById("hud-hp-bar");
  const mpBar = document.getElementById("hud-mp-bar");
  if (hpBar && p.max_hp) hpBar.style.width = `${Math.min(100, Math.round((p.hp / p.max_hp) * 100))}%`;
  if (mpBar && p.max_mp) mpBar.style.width = `${Math.min(100, Math.round((p.mp / p.max_mp) * 100))}%`;
};

async function applyDashBoosts() {
  const cur = App.snapshot.class_boosts || {};
  const payload = {
    no_durability: !!cur.no_durability,
    warrior_fire: !!cur.warrior_fire,
    no_mana: !!cur.no_mana,
    no_skill_cooldown: !!cur.no_skill_cooldown,
    ring_paralysis: !!cur.ring_paralysis,
    ring_shield: !!cur.ring_shield,
    ring_revive: !!cur.ring_revive,
    ring_teleport: !!cur.ring_teleport,
    normal_damage: !!cur.normal_damage,
    normal_aggro: !!cur.normal_aggro,
    summon_limit: parseInt(document.getElementById("dash-summon")?.value || "0", 10) || 0,
    attack_interval_ms: parseInt(document.getElementById("dash-atkms")?.value || "0", 10) || 0,
    move_speed: parseInt(document.getElementById("dash-move")?.value || "0", 10) || 0,
    damage_percent: cur.damage_percent || 0,
    no_potion_cost: !!cur.no_potion_cost,
    ring_parameters: cur.ring_parameters || {},
  };
  document.querySelectorAll("[data-boost-key]").forEach(el => {
    const k = el.dataset.boostKey;
    if (k === "gm_stealth") payload.normal_aggro = !el.checked;
    else if (k === "gm_godmode") payload.normal_damage = !el.checked;
    else payload[k] = el.checked;
  });
  await execAction("configure_class_boosts", payload);
}

async function togglePotionSaving() {
  const enabled = !(App.snapshot.class_boosts?.no_potion_cost);
  await execAction("set_potion_saving", { enabled });
}

async function setDashRate(kind) {
  const id = kind === "exp" ? "dash-exp-rate" : "dash-drop-rate";
  const maxVal = kind === "exp" ? 100 : 10;
  const raw = parseInt(document.getElementById(id)?.value || "1", 10) || 1;
  const multiplier = Math.min(maxVal, Math.max(1, raw));
  await execAction(kind === "exp" ? "set_exp_rate" : "set_drop_rate", { multiplier });
}


/* ============================================================
 * 2. AUTOMATION (挂机与拾取)
 * ============================================================ */
function _getAutoDraft() {
  if (!App._autoDraft) {
    const base = App.boot?.default_automation_config || {};
    const cur = App.snapshot?.automation?.config || App.snapshot?.automation_config || {};
    App._autoDraft = JSON.parse(JSON.stringify({ ...base, ...cur }));
  }
  return App._autoDraft;
}

App.pages.automation = function renderAutomation(el) {
  if (!App.connected) {
    el.innerHTML = requireConnHtml("挂机与拾取", "后台自动打怪、精细拾取筛选、自动存仓补给与收益统计");
    return;
  }
  const auto = App.snapshot.automation || {};
  const cfg = _getAutoDraft();
  const tab = App.subtabs.automation || "run";
  const running = !!auto.running;
  const paused = !!auto.paused;

  el.innerHTML = `
    <div class="page-header">
      <div>
        <h1 class="page-title">挂机与拾取中心</h1>
        <p class="page-desc">无需开启 GM 即可使用基础挂机与拾取 · 支持后台运行 · 规则修改可热生效，切号自动跳过未学技能</p>
      </div>
      <div class="page-actions">
        ${!running ? `
          <button class="btn btn-emerald" onclick="startAutoMode('combat_loot')">▶ 开始打怪 + 拾取</button>
          <button class="btn btn-primary" onclick="startAutoMode('loot')">🧲 仅自动拾取</button>
        ` : `
          <button class="btn btn-secondary" onclick="execAction('${paused ? "resume_automation" : "pause_automation"}')">${paused ? "▶ 继续挂机" : "⏸ 暂停挂机"}</button>
          <button class="btn btn-danger" onclick="execAction('stop_automation')">⏹ 停止挂机</button>
        `}
        <button class="btn btn-secondary" onclick="previewGroundDrops()">🔍 预览附近掉落</button>
        <button class="btn btn-secondary" onclick="saveAutoConfig(${running})">💾 ${running ? "热应用规则" : "保存规则"}</button>
      </div>
    </div>

    <div class="subtabs">
      <button class="subtab ${tab === "run" ? "active" : ""}" onclick="setSubtab('automation','run')">📊 运行与收益</button>
      <button class="subtab ${tab === "loot" ? "active" : ""}" onclick="setSubtab('automation','loot')">🧲 拾取与词缀筛选</button>
      <button class="subtab ${tab === "combat" ? "active" : ""}" onclick="setSubtab('automation','combat')">⚔️ 战斗、增益与补给</button>
      <button class="subtab ${tab === "route" ? "active" : ""}" onclick="setSubtab('automation','route')">🧭 路线与停止条件</button>
    </div>

    <div id="auto-tab-body">
      ${tab === "run" ? _renderAutoRun(auto) : ""}
      ${tab === "loot" ? _renderAutoLoot(cfg) : ""}
      ${tab === "combat" ? _renderAutoCombat(cfg) : ""}
      ${tab === "route" ? _renderAutoRoute(cfg) : ""}
    </div>
  `;
};

function _renderAutoRun(auto) {
  const earn = auto.earnings || {};
  const events = (auto.events || []).slice().reverse();
  const fw = auto.fireworks_state || App.cache.fireworks;
  return `
    <div class="banner ${auto.running ? (auto.paused ? "banner-warn" : "banner-ok") : "banner-info"}">
      <span>${auto.running ? (auto.paused ? "⏸" : "🤖") : "ℹ️"}</span>
      <div style="flex:1">
        <b>当前状态：</b><span id="auto-live-status">${esc(auto.status || "就绪，点击上方「开始打怪 + 拾取」或「仅自动拾取」即可直接启动。")}</span>
        ${auto.pause_reason ? `<span class="pill pill-accent" style="margin-left:8px;">原因：${esc(auto.pause_reason)}</span>` : ""}
      </div>
    </div>

    <div class="grid grid-4" style="margin-bottom:14px;">
      <div class="stat-card">
        <div class="stat-label">已运行时长</div>
        <div class="stat-value mono" id="auto-live-dur">${fmtDuration(earn.elapsed_seconds || 0)}</div>
        <div class="stat-sub">模式：${auto.running ? (auto.mode === "combat_loot" ? "打怪+拾取" : "仅拾取") : "未运行"}</div>
      </div>
      <div class="stat-card">
        <div class="stat-label">击杀 / 拾取 / 跳过</div>
        <div class="stat-value mono" id="auto-live-counts">${auto.killed || 0} / ${auto.picked || 0} / ${auto.skipped || 0}</div>
        <div class="stat-sub">背包剩余空位：${auto.bag_free ?? "-"}</div>
      </div>
      <div class="stat-card">
        <div class="stat-label">观察经验收益</div>
        <div class="stat-value text-emerald mono" id="auto-live-exp">${earn.exp_gain != null ? "+" + fmtNum(earn.exp_gain) : "观察中"}</div>
        <div class="stat-sub">挂机期间实时统计</div>
      </div>
      <div class="stat-card">
        <div class="stat-label">观察金币变化</div>
        <div class="stat-value text-accent mono" id="auto-live-gold">${earn.gold_delta != null ? (earn.gold_delta >= 0 ? "+" : "") + fmtNum(earn.gold_delta) : "0"}</div>
        <div class="stat-sub">补给花费：${fmtNum(auto.supply_spent || 0)}</div>
      </div>
    </div>

    <div class="grid grid-2">
      <div class="card">
        <div class="card-header">
          <div class="card-title">📜 挂机事件日志</div>
          <span class="muted" style="font-size:12px;">最近 32 条</span>
        </div>
        <div class="log-box" id="auto-live-events">
          ${events.length ? events.map(ev => `
            <div class="log-line">
              <span class="log-time">${new Date((ev.at || 0) * 1000).toLocaleTimeString("zh-CN", { hour12: false })}</span>
              <span class="log-INFO">${esc(ev.message)}</span>
            </div>
          `).join("") : `<div class="muted">暂无挂机事件记录。</div>`}
        </div>
      </div>

      <div class="card">
        <div class="card-header">
          <div class="card-title">🎆 礼花加成监控</div>
          <button class="btn btn-xs btn-secondary" onclick="refreshFireworks()">读取礼花剩余时间</button>
        </div>
        ${fw?.groups?.length ? `
          <div class="grid" style="gap:8px;">
            ${fw.groups.map(g => `
              <div class="toggle-row">
                <div>
                  <div class="toggle-label">礼花分组 #${g.type}</div>
                  <div class="toggle-hint">物品 ID：${(g.item_ids || []).join(" / ")}</div>
                </div>
                <span class="pill ${g.remaining_seconds > 0 ? "pill-emerald" : "pill-muted"} mono">
                  ${g.remaining_seconds > 0 ? "剩余 " + fmtDuration(g.remaining_seconds) : "未生效"}
                </span>
              </div>
            `).join("")}
          </div>
        ` : `<div class="muted" style="font-size:12.5px;">点击右上角「读取礼花剩余时间」查看 3 组原版礼花效果。</div>`}
      </div>
    </div>
  `;
}

window.patchAutomationLive = function () {
  const auto = App.snapshot?.automation;
  if (!auto) return;
  const earn = auto.earnings || {};
  const setTxt = (id, v) => { const n = document.getElementById(id); if (n) n.textContent = v; };
  setTxt("auto-live-status", auto.status || "就绪");
  setTxt("auto-live-dur", fmtDuration(earn.elapsed_seconds || 0));
  setTxt("auto-live-counts", `${auto.killed || 0} / ${auto.picked || 0} / ${auto.skipped || 0}`);
  setTxt("auto-live-exp", earn.exp_gain != null ? "+" + fmtNum(earn.exp_gain) : "观察中");
  setTxt("auto-live-gold", earn.gold_delta != null ? (earn.gold_delta >= 0 ? "+" : "") + fmtNum(earn.gold_delta) : "0");
};

function _renderAutoLoot(cfg) {
  const affixDefs = App.boot?.affix_definitions || [];
  const potentials = App.boot?.potential_definitions || [];
  const reqs = cfg.affix_requirements || [];
  const potIds = new Set(cfg.potential_ids || []);

  return `
    <div class="grid grid-2">
      <div class="card">
        <div class="card-header"><div class="card-title">🧲 基础拾取门槛</div></div>
        <div class="grid grid-2" style="gap:8px;margin-bottom:12px;">
          ${_cfgSwitch("loot_enabled", "开启自动拾取", cfg.loot_enabled)}
          ${_cfgSwitch("pick_gold", "拾取金币", cfg.pick_gold)}
          ${_cfgSwitch("pick_potions", "拾取药品", cfg.pick_potions)}
          ${_cfgSwitch("pick_materials", "拾取材料", cfg.pick_materials)}
          ${_cfgSwitch("pick_skill_books", "拾取技能书", cfg.pick_skill_books)}
          ${_cfgSwitch("pick_equipment", "拾取装备", cfg.pick_equipment !== false)}
          ${_cfgSwitch("only_job_skill_books", "技能书仅限本职", cfg.only_job_skill_books)}
          ${_cfgSwitch("only_useful_skill_books", "只捡未学/还能升级的书", cfg.only_useful_skill_books)}
          ${_cfgSwitch("only_usable", "装备只捡本职本性别", cfg.only_usable)}
          ${_cfgSwitch("only_currently_wearable", "只捡当前角色真能穿的", cfg.only_currently_wearable)}
          ${_cfgSwitch("quality_applies_to_whitelist", "白名单也受星数门槛限制", cfg.quality_applies_to_whitelist)}
        </div>
        <div class="form-row">
          <div class="field" style="flex:1;">
            <label>最低装备星级 (0–5)</label>
            <select onchange="updateAutoField('min_quality', parseInt(this.value,10))">
              ${[0,1,2,3,4,5].map(s => `<option value="${s}" ${cfg.min_quality === s ? "selected" : ""}>${esc(qualityName(s))}</option>`).join("")}
            </select>
          </div>
          <div class="field" style="flex:1;">
            <label>最低穿戴等级 (0–85)</label>
            <input type="number" min="0" max="85" value="${cfg.min_level || 0}" onchange="updateAutoField('min_level', parseInt(this.value,10)||0)" />
          </div>
          <div class="field" style="flex:1;">
            <label>拾取半径 (1–6格，服务端按规则直接拾取)</label>
            <input type="number" min="1" max="30" value="${cfg.loot_radius || 12}" onchange="updateAutoField('loot_radius', parseInt(this.value,10)||12)" />
          </div>
        </div>
        <div class="form-row">
          <div class="field" style="flex:1;">
            <label>拾取优先级</label>
            <select onchange="updateAutoField('loot_priority', this.value)">
              <option value="nearest" ${cfg.loot_priority === "nearest" ? "selected" : ""}>就近优先</option>
              <option value="quality" ${cfg.loot_priority === "quality" ? "selected" : ""}>高星品质优先</option>
              <option value="whitelist" ${cfg.loot_priority === "whitelist" ? "selected" : ""}>白名单优先</option>
            </select>
          </div>
          <div class="field" style="flex:1;">
            <label>单种药品库存上限 (0=不限)</label>
            <input type="number" min="0" max="9999" value="${cfg.potion_limit || 0}" onchange="updateAutoField('potion_limit', parseInt(this.value,10)||0)" />
          </div>
        </div>
      </div>

      <div class="card">
        <div class="card-header">
          <div>
            <div class="card-title">✨ 高级词缀与鉴定筛选</div>
            <div class="card-sub">Crystal 版的“词缀”即装备附加属性（附加 DC/MC/AC 等）；条件由服务端按真实物品数据判定</div>
          </div>
        </div>
        <div class="form-row">
          <div class="field" style="flex:1;">
            <label>装备最低词缀条数 (0–6)</label>
            <input type="number" min="0" max="6" value="${cfg.min_affix_count || 0}" onchange="updateAutoField('min_affix_count', parseInt(this.value,10)||0)" />
          </div>
          <div class="field" style="flex:1;">
            <label>鉴定状态要求</label>
            <select onchange="updateAutoField('identification_filter', this.value)">
              <option value="any" ${cfg.identification_filter === "any" ? "selected" : ""}>不限</option>
              <option value="identified" ${cfg.identification_filter === "identified" ? "selected" : ""}>无需再鉴定（已全激活）</option>
              <option value="unidentified" ${cfg.identification_filter === "unidentified" ? "selected" : ""}>仍有未鉴定属性</option>
            </select>
          </div>
        </div>

        <div style="margin:10px 0 6px;font-size:12px;color:var(--text-muted);font-weight:600;">指定词缀条件（满足其一或全部）</div>
        <div class="form-row">
          <select id="auto-new-affix-id" style="flex:2;">
            ${affixDefs.map(d => `<option value="${d.id}">${esc(d.name)} [${d.id}]</option>`).join("")}
          </select>
          <input type="number" id="auto-new-affix-min" placeholder="最低值" style="width:82px;" value="0" />
          <button class="btn btn-sm btn-secondary" onclick="addAutoAffixReq()">+ 添加条件</button>
        </div>
        <div class="chip-list" style="margin-top:6px;">
          ${reqs.length ? reqs.map((r, i) => {
            const def = affixDefs.find(d => d.type === r.type);
            return `<span class="chip checked">${esc(def?.name || ("词缀类型#" + r.type))} ≥ ${r.min_value ?? 0} <b style="cursor:pointer;margin-left:4px;" onclick="removeAutoAffixReq(${i})">✕</b></span>`;
          }).join("") : `<span class="muted" style="font-size:12px;">未添加指定词缀条件</span>`}
        </div>

        <div style="margin:12px 0 6px;font-size:12px;color:var(--text-muted);font-weight:600;">限定觉醒类型（Crystal 的觉醒，对应原版潜能；不选则不限）</div>
        <div class="chip-list" style="max-height:110px;overflow-y:auto;">
          ${potentials.slice(0, 35).map(pt => `
            <label class="chip ${potIds.has(pt.id) ? "checked" : ""}">
              <input type="checkbox" ${potIds.has(pt.id) ? "checked" : ""} onchange="toggleAutoPotential(${pt.id}, this.checked)" />
              ${esc(pt.name)}
            </label>
          `).join("")}
        </div>
      </div>

      <div class="card">
        <div class="card-header">
          <div class="card-title">📋 物品白名单 / 黑名单</div>
          <label class="chip ${cfg.whitelist_only ? "checked" : ""}">
            <input type="checkbox" ${cfg.whitelist_only ? "checked" : ""} onchange="updateAutoField('whitelist_only', this.checked)" />
            只捡白名单
          </label>
        </div>
        <div class="grid grid-2" style="gap:10px;">
          <div class="field">
            <label>白名单（每行一个名称，支持 * 通配符）</label>
            <textarea onchange="updateAutoList('whitelist', this.value)">${esc((cfg.whitelist || []).join("\n"))}</textarea>
          </div>
          <div class="field">
            <label>黑名单（命中绝不拾取）</label>
            <textarea onchange="updateAutoList('blacklist', this.value)">${esc((cfg.blacklist || []).join("\n"))}</textarea>
          </div>
        </div>
      </div>

      <div class="card">
        <div class="card-header"><div class="card-title">📦 物品独立库存上限</div></div>
        <p class="card-sub" style="margin-bottom:8px;">为任意物品设置背包最大持有数，达到上限后即使在白名单也不会继续拾取（按服务端真实背包数量判定）。</p>
        <div class="form-row">
          <input type="text" id="auto-limit-search" placeholder="输入物品名或 ID…" style="flex:1;" list="catalog-items-datalist" />
          <input type="number" id="auto-limit-max" min="1" max="9999" value="20" style="width:90px;" />
          <button class="btn btn-sm btn-secondary" onclick="addAutoItemLimit()">添加上限</button>
        </div>
        <datalist id="catalog-items-datalist">
          ${(App.catalogs.items || []).slice(0, 600).map(it => `<option value="${esc(it.name)} [${it.id}]"></option>`).join("")}
        </datalist>
        <div class="chip-list" style="margin-top:8px;">
          ${Object.entries(cfg.item_limits || {}).map(([id, lim]) => {
            const it = (App.catalogs.items || []).find(x => String(x.id) === String(id));
            return `<span class="chip checked">${esc(it?.name || ("物品" + id))} ≤ ${lim} <b style="cursor:pointer;margin-left:4px;" onclick="removeAutoItemLimit('${id}')">✕</b></span>`;
          }).join("") || `<span class="muted" style="font-size:12px;">暂未设置物品独立上限</span>`}
        </div>
      </div>
    </div>
  `;
}

function _renderAutoCombat(cfg) {
  const skills = App.snapshot.combat_skills || [];
  const atkSkills = skills.filter(s => s.supported);
  const supSkills = skills.filter(s => s.support_supported && s.target_mode !== "summon");
  const sumSkills = skills.filter(s => s.support_supported && s.target_mode === "summon");
  const selectedSup = new Set(cfg.support_skills || []);
  const selectedRot = new Set(cfg.combat_rotation || []);
  const supplies = Array.isArray(cfg.auto_supply) ? cfg.auto_supply : [];

  return `
    <div class="grid grid-2">
      <div class="card">
        <div class="card-header"><div class="card-title">⚔️ 战斗与巡逻设置</div></div>
        <div class="grid grid-2" style="gap:8px;margin-bottom:12px;">
          ${_cfgSwitch("attack_enabled", "开启自动打怪", cfg.attack_enabled)}
          ${_cfgSwitch("roam_enabled", "自动巡逻漫游找怪", cfg.roam_enabled)}
          ${_cfgSwitch("combat_before_loot", "优先清怪再拾取", cfg.combat_before_loot)}
          ${_cfgSwitch("skill_fallback", "蓝不够/CD时自动平A", cfg.skill_fallback)}
          ${_cfgSwitch("alerts_enabled", "死亡/满包/卡住提示音", cfg.alerts_enabled)}
        </div>
        <div class="form-row">
          <div class="field" style="flex:1;">
            <label>索敌半径 (1–30)</label>
            <input type="number" min="1" max="30" value="${cfg.attack_radius || 10}" onchange="updateAutoField('attack_radius', parseInt(this.value,10)||10)" />
          </div>
          <div class="field" style="flex:1;">
            <label>低血暂停阈值 (%)</label>
            <input type="number" min="0" max="100" value="${cfg.low_hp_percent || 20}" onchange="updateAutoField('low_hp_percent', parseInt(this.value,10)||0)" />
          </div>
          <div class="field" style="flex:1;">
            <label>目标优先级</label>
            <select onchange="updateAutoField('monster_priority', this.value)">
              <option value="nearest" ${cfg.monster_priority === "nearest" ? "selected" : ""}>最近优先</option>
              <option value="boss" ${cfg.monster_priority === "boss" ? "selected" : ""}>首领/精英优先</option>
              <option value="level" ${cfg.monster_priority === "level" ? "selected" : ""}>高等级优先</option>
            </select>
          </div>
        </div>
        <div class="form-row">
          <div class="field" style="flex:1;">
            <label>主攻技能（仅已学技能可用）</label>
            <select onchange="updateAutoField('combat_skill_id', parseInt(this.value,10)||0)">
              <option value="0" ${!cfg.combat_skill_id ? "selected" : ""}>仅普通攻击</option>
              ${atkSkills.map(s => `<option value="${s.id}" ${cfg.combat_skill_id === s.id ? "selected" : ""}>${esc(s.name)} (${s.level > 0 ? "已学 Lv." + s.level : "未学"})</option>`).join("")}
            </select>
          </div>
        </div>
        <div style="margin-top:8px;">
          <div style="font-size:12px;color:var(--text-muted);margin-bottom:6px;">多技能轮换（可选）</div>
          <div class="chip-list">
            ${atkSkills.map(s => `
              <label class="chip ${selectedRot.has(s.id) ? "checked" : ""}">
                <input type="checkbox" ${selectedRot.has(s.id) ? "checked" : ""} onchange="toggleAutoArrayInt('combat_rotation', ${s.id}, this.checked)" />
                ${esc(s.name)} <span class="dim">${s.level > 0 ? "Lv." + s.level : "未学"}</span>
              </label>
            `).join("") || `<span class="muted">当前职业无已核准攻击技能</span>`}
          </div>
        </div>
      </div>

      <div class="card">
        <div class="card-header">
          <div>
            <div class="card-title">✨ 自动增益与道士补召唤</div>
            <div class="card-sub">v20 已修复切号报错：切换其他职业时会自动跳过未学技能</div>
          </div>
        </div>
        <div style="font-size:12px;color:var(--text-muted);margin-bottom:6px;">自动维持增益 / 治疗</div>
        <div class="chip-list" style="margin-bottom:12px;">
          ${supSkills.map(s => `
            <label class="chip ${selectedSup.has(s.id) ? "checked" : ""}">
              <input type="checkbox" ${selectedSup.has(s.id) ? "checked" : ""} onchange="toggleAutoArrayInt('support_skills', ${s.id}, this.checked)" />
              ${esc(s.name)} <span class="${s.level > 0 ? "text-emerald" : "dim"}">${s.level > 0 ? "已学 Lv." + s.level : "未学"}</span>
            </label>
          `).join("") || `<span class="muted">当前职业无可用增益技能</span>`}
        </div>
        <div class="form-row">
          <div class="field" style="flex:1;">
            <label>自动补召唤目标只数 (0=关闭, 1–15)</label>
            <input type="number" min="0" max="15" value="${cfg.summon_target || 0}" onchange="updateAutoField('summon_target', parseInt(this.value,10)||0)" />
          </div>
          <div class="field" style="flex:1;">
            <label>召唤技能</label>
            <select onchange="updateAutoField('summon_skill_id', parseInt(this.value,10)||0)">
              <option value="0" ${!cfg.summon_skill_id ? "selected" : ""}>自动选择已学召唤技</option>
              ${sumSkills.map(s => `<option value="${s.id}" ${cfg.summon_skill_id === s.id ? "selected" : ""}>${esc(s.name)} (${s.level > 0 ? "已学 Lv." + s.level : "未学"})</option>`).join("")}
            </select>
          </div>
        </div>

        <hr style="border:none;border-top:1px solid var(--border);margin:14px 0;" />
        <div class="card-title" style="margin-bottom:8px;">🏦 满包存仓与自动补给</div>
        <div class="grid" style="gap:8px;margin-bottom:10px;">
          ${_cfgSwitch("auto_store", "背包满时自动存仓（需开 GM）", cfg.auto_store)}
        </div>
        <div class="form-row">
          <div class="field" style="flex:1;">
            <label>单次挂机补给总预算（金币，0=不限）</label>
            <input type="number" min="0" value="${cfg.supply_budget || 0}" onchange="updateAutoField('supply_budget', parseInt(this.value,10)||0)" />
          </div>
        </div>
        <div style="font-size:12px;color:var(--text-muted);margin:8px 0 4px;">自动补给药品/卷轴条目（不足下限时自动购至目标数，需开 GM）</div>
        <div class="form-row">
          <input type="text" id="auto-supply-item" placeholder="药品/卷轴名或 ID…" style="flex:2;" list="catalog-items-datalist-combat" />
          <input type="number" id="auto-supply-min" min="0" max="999" value="5" placeholder="下限" style="width:74px;" title="低于此数量触发补给" />
          <input type="number" id="auto-supply-target" min="1" max="999" value="20" placeholder="目标" style="width:74px;" title="补给至目标数量" />
          <button class="btn btn-xs btn-secondary" onclick="addAutoSupplyRule()">+ 添加补给</button>
        </div>
        <datalist id="catalog-items-datalist-combat">
          ${(App.catalogs.items || []).filter(it => it.type === 11 || it.type === 12).slice(0, 300).map(it => `<option value="${esc(it.name)} [${it.id}]"></option>`).join("")}
        </datalist>
        <div class="chip-list" style="margin-top:6px;">
          ${supplies.length ? supplies.map((r, i) => {
            const it = (App.catalogs.items || []).find(x => x.id === r.item_id);
            return `<span class="chip checked">${esc(it?.name || ("物品" + r.item_id))} &lt;${r.minimum} → ${r.target} <b style="cursor:pointer;margin-left:4px;" onclick="removeAutoSupplyRule(${i})">✕</b></span>`;
          }).join("") : `<span class="muted" style="font-size:12px;">未配置自动补给条目</span>`}
        </div>
      </div>
    </div>
  `;
}

function _renderAutoRoute(cfg) {
  const stopMinutes = Math.floor((cfg.stop_after_seconds || 0) / 60);
  return `
    <div class="grid grid-2">
      <div class="card">
        <div class="card-header"><div class="card-title">⚰️ 死亡复活与自动返回</div></div>
        <div class="grid" style="gap:8px;">
          ${_cfgSwitch("auto_revive_return", "死亡后原版回城复活并返回原挂机点（需开 GM）", cfg.auto_revive_return)}
        </div>
      </div>
      <div class="card">
        <div class="card-header"><div class="card-title">⏱️ 定时与目标达成自动停止</div></div>
        <div class="form-row">
          <div class="field" style="flex:1;">
            <label>最大挂机分钟数 (0=不限)</label>
            <input type="number" min="0" max="10080" value="${stopMinutes}" onchange="updateAutoField('stop_after_seconds', Math.min(604800, Math.max(0, (parseInt(this.value,10)||0) * 60)))" />
          </div>
          <div class="field" style="flex:1;">
            <label>达到指定等级停止 (0=不限)</label>
            <input type="number" min="0" max="85" value="${cfg.stop_at_level || 0}" onchange="updateAutoField('stop_at_level', parseInt(this.value,10)||0)" />
          </div>
        </div>
        <div class="form-row">
          <div class="field" style="flex:1;">
            <label>达到击杀数停止 (0=不限)</label>
            <input type="number" min="0" value="${cfg.stop_after_kills || 0}" onchange="updateAutoField('stop_after_kills', parseInt(this.value,10)||0)" />
          </div>
          <div class="field" style="flex:1;">
            <label>达到拾取数停止 (0=不限)</label>
            <input type="number" min="0" value="${cfg.stop_after_pickups || 0}" onchange="updateAutoField('stop_after_pickups', parseInt(this.value,10)||0)" />
          </div>
        </div>
      </div>
    </div>
  `;
}

function _cfgSwitch(key, label, val) {
  return `
    <div class="toggle-row">
      <div class="toggle-label" style="font-size:12.5px;">${esc(label)}</div>
      <label class="switch">
        <input type="checkbox" ${val ? "checked" : ""} onchange="updateAutoField('${key}', this.checked)" />
        <span class="slider"></span>
      </label>
    </div>
  `;
}

function updateAutoField(key, val) {
  _getAutoDraft()[key] = val;
}
function updateAutoList(key, text) {
  _getAutoDraft()[key] = text.split(/\r?\n/).map(s => s.trim()).filter(Boolean);
}
function toggleAutoPotential(id, checked) {
  const d = _getAutoDraft();
  const s = new Set(d.potential_ids || []);
  if (checked) s.add(id); else s.delete(id);
  d.potential_ids = [...s];
  renderCurrentPage();
}
function toggleAutoArrayInt(key, id, checked) {
  const d = _getAutoDraft();
  const s = new Set(d[key] || []);
  if (checked) s.add(id); else s.delete(id);
  d[key] = [...s];
  renderCurrentPage();
}
function addAutoAffixReq() {
  const id = parseInt(document.getElementById("auto-new-affix-id")?.value, 10);
  const minVal = Math.max(0, Math.min(65535, parseInt(document.getElementById("auto-new-affix-min")?.value || "0", 10) || 0));
  const def = (App.boot?.affix_definitions || []).find(d => d.id === id);
  if (!def) return;
  const d = _getAutoDraft();
  d.affix_requirements = d.affix_requirements || [];
  if (d.affix_requirements.some(r => r.type === def.type)) {
    return toast("该词缀类型已存在筛选条件，请勿重复添加", "err");
  }
  if (d.affix_requirements.length >= 6) {
    return toast("最多添加 6 项词缀筛选条件", "err");
  }
  d.affix_requirements.push({ type: def.type, min_value: minVal, max_value: 65535 });
  renderCurrentPage();
}
function removeAutoAffixReq(idx) {
  const d = _getAutoDraft();
  (d.affix_requirements || []).splice(idx, 1);
  renderCurrentPage();
}
function addAutoSupplyRule() {
  const raw = (document.getElementById("auto-supply-item")?.value || "").trim();
  const minVal = Math.max(0, parseInt(document.getElementById("auto-supply-min")?.value || "5", 10) || 0);
  const targetVal = Math.max(minVal + 1, parseInt(document.getElementById("auto-supply-target")?.value || "20", 10) || (minVal + 1));
  if (!raw) return toast("请输入要补给的药品或卷轴名称/ID", "err");
  const m = raw.match(/\[(\d+)\]\s*$/) || raw.match(/^(\d+)$/);
  let itemId = m ? parseInt(m[1], 10) : null;
  if (itemId == null) {
    const row = (App.catalogs.items || []).find(it => it.name === raw);
    if (row) itemId = row.id;
  }
  if (itemId == null) return toast("未找到对应物品 ID", "err");
  const d = _getAutoDraft();
  d.auto_supply = Array.isArray(d.auto_supply) ? d.auto_supply : [];
  if (d.auto_supply.some(r => r.item_id === itemId)) {
    return toast("该补给物品已在列表中", "err");
  }
  d.auto_supply.push({ item_id: itemId, minimum: minVal, target: targetVal, shop_id: 0 });
  renderCurrentPage();
}
function removeAutoSupplyRule(idx) {
  const d = _getAutoDraft();
  if (Array.isArray(d.auto_supply)) d.auto_supply.splice(idx, 1);
  renderCurrentPage();
}
function _cleanAutoConfig(raw) {
  const allowed = App.boot?.default_automation_config;
  const src = JSON.parse(JSON.stringify(raw || {}));
  const out = {};
  const keys = allowed ? Object.keys(allowed) : Object.keys(src);
  for (const k of keys) {
    if (Object.prototype.hasOwnProperty.call(src, k)) out[k] = src[k];
  }
  if (Array.isArray(out.affix_requirements)) {
    out.affix_requirements = out.affix_requirements.map(r => ({
      type: r.type,
      min_value: r.min_value ?? 0,
      max_value: r.max_value ?? 65535,
    }));
  }
  return out;
}
function addAutoItemLimit() {
  const raw = (document.getElementById("auto-limit-search")?.value || "").trim();
  const maxVal = parseInt(document.getElementById("auto-limit-max")?.value || "0", 10);
  if (!raw || !maxVal) return toast("请输入物品和上限数量", "err");
  const m = raw.match(/\[(\d+)\]\s*$/) || raw.match(/^(\d+)$/);
  let itemId = m ? parseInt(m[1], 10) : null;
  if (itemId == null) {
    const row = (App.catalogs.items || []).find(it => it.name === raw);
    if (row) itemId = row.id;
  }
  if (itemId == null) return toast("未找到对应物品 ID", "err");
  const d = _getAutoDraft();
  d.item_limits = d.item_limits || {};
  d.item_limits[String(itemId)] = maxVal;
  renderCurrentPage();
}
function removeAutoItemLimit(id) {
  const d = _getAutoDraft();
  if (d.item_limits) delete d.item_limits[id];
  renderCurrentPage();
}

async function saveAutoConfig(hot = false) {
  const cfg = _cleanAutoConfig(_getAutoDraft());
  const res = await execAction(hot ? "configure_automation_hot" : "configure_automation", { config: cfg });
  if (res) App._autoDraft = JSON.parse(JSON.stringify(App.snapshot?.automation?.config || cfg));
}

async function startAutoMode(mode) {
  const draft = _getAutoDraft();
  if (mode === "loot") {
    // 仅自动拾取：显式关掉攻击，避免沿用上次的「打怪」开关
    draft.attack_enabled = false;
    draft.loot_enabled = true;
  } else {
    if (!draft.attack_enabled) draft.attack_enabled = true;
    if (!draft.loot_enabled) draft.loot_enabled = true;
  }
  const cfg = _cleanAutoConfig(draft);
  const saved = await execAction("configure_automation", { config: cfg }, { silentSuccess: true, rerender: false });
  if (!saved) return;
  await execAction("start_automation", { mode });
}

async function previewGroundDrops() {
  const cfg = _cleanAutoConfig(_getAutoDraft());
  const saved = await execAction("configure_automation", { config: cfg }, { silentSuccess: true, rerender: false });
  if (!saved) return;
  const res = await execAction("automation_preview", {}, { silentSuccess: true, rerender: false });
  if (!res) return;
  const rows = App.snapshot?.automation?.preview || [];
  const body = rows.length ? `
    <div style="margin-bottom:10px;" class="muted">附近共检测到 <b>${rows.length}</b> 件掉落，其中 <b class="text-emerald">${rows.filter(r => r.pick).length}</b> 件符合当前拾取规则。</div>
    <div class="table-wrap">
      <table>
        <thead><tr><th>物品名称</th><th>星数</th><th>距离</th><th>判定</th><th>原因</th></tr></thead>
        <tbody>
          ${rows.map(r => `
            <tr>
              <td><b>${esc(r.name)}</b></td>
              <td>${r.quality != null ? esc(qualityName(r.quality)) : "-"}</td>
              <td class="mono">${r.distance ?? "-"}</td>
              <td><span class="pill ${r.pick ? "pill-emerald" : "pill-muted"}">${r.pick ? "拾取" : "跳过"}</span></td>
              <td class="muted">${esc(r.reason || "")}</td>
            </tr>
          `).join("")}
        </tbody>
      </table>
    </div>
  ` : `<div class="empty-state">当前拾取范围内没有地面掉落物品。</div>`;
  openModal("附近地面掉落预览", body);
}

async function refreshFireworks() {
  const res = await execAction("read_fireworks_state");
  if (res?.fireworks_state) {
    App.cache.fireworks = res.fireworks_state;
    renderCurrentPage();
  }
}


/* ============================================================
 * 3. EQUIPMENT WORKBENCH (装备工坊)
 * ============================================================ */
App.pages.equipment = function renderEquipment(el) {
  if (!App.connected) {
    el.innerHTML = requireConnHtml("装备工坊", "主背包装备基础属性、星数、0–6条词缀、35种潜能、批量锁定鉴定与仓库存取");
    return;
  }
  const gmOn = !!App.snapshot.gm_enabled;
  const eq = App.cache.equipment;
  const items = eq?.items || [];
  const filterText = (App._equipFilter || "").toLowerCase();
  const filtered = items.filter(it => !filterText || (it.name || "").toLowerCase().includes(filterText) || typeName(it.item_type).includes(filterText));
  const selected = items.find(it => it.tag === App.cache.selectedEquipTag) || filtered[0] || null;
  if (selected) App.cache.selectedEquipTag = selected.tag;
  const tab = App.subtabs.equipment || "props";
  const checkedCount = App.cache.checkedEquipTags.size;

  el.innerHTML = `
    <div class="page-header">
      <div>
        <h1 class="page-title">装备工坊</h1>
        <p class="page-desc">修改装备前请先卸到主背包；修改确认后重新穿戴刷新面板属性，正常退出游戏保存</p>
      </div>
      <div class="page-actions">
        <button class="btn btn-primary btn-sm" onclick="loadEquipmentBag()">↻ 读取主背包装备</button>
        <button class="btn btn-secondary btn-sm" onclick="undoEquipmentEdit()" ${gmOn ? "" : "disabled"}>↩ 撤销上次修改</button>
        <button class="btn btn-secondary btn-sm" onclick="loadAllStorageView()">🏦 查看全部仓库</button>
      </div>
    </div>
    ${gmGuardBanner()}

    <div class="split-pane">
      <!-- Left: Bag Equipment List -->
      <div class="card">
        <div class="form-row" style="margin-bottom:8px;">
          <input type="text" placeholder="搜索背包装备名称或部位…" value="${esc(App._equipFilter || "")}" style="flex:1;"
            oninput="App._equipFilter=this.value;renderCurrentPage();" />
        </div>
        ${checkedCount > 0 ? `
          <div class="batch-bar">
            <div class="batch-bar-top">
              <span>已勾选 <b>${checkedCount}</b> 件装备</span>
              <button class="btn btn-xs btn-ghost" onclick="App.cache.checkedEquipTags.clear();renderCurrentPage();">清空勾选</button>
            </div>
            <div class="batch-bar-actions">
              <button class="btn btn-xs btn-secondary" onclick="batchLockSelected(true)" ${gmOn ? "" : "disabled"}>🔒 锁定</button>
              <button class="btn btn-xs btn-secondary" onclick="batchLockSelected(false)" ${gmOn ? "" : "disabled"}>🔓 解锁</button>
              <button class="btn btn-xs btn-secondary" onclick="batchIdentifySelected()" ${gmOn ? "" : "disabled"}>🔎 批量鉴定</button>
              <button class="btn btn-xs btn-primary" onclick="batchApplyClassAffix()" ${gmOn ? "" : "disabled"}>✨ 职业6词缀</button>
            </div>
          </div>
        ` : ""}

        <div class="item-list">
          ${filtered.length ? filtered.map(it => {
            const isSel = selected && selected.tag === it.tag;
            const isChk = App.cache.checkedEquipTags.has(it.tag);
            const stars = it.properties?.quality ?? it.quality ?? 0;
            const affixCnt = (it.affixes || []).length;
            return `
              <div class="item-row ${isSel ? "active" : ""}" onclick="selectEquipItem(${it.tag})">
                <input type="checkbox" ${isChk ? "checked" : ""} onclick="event.stopPropagation();toggleEquipCheck(${it.tag}, this.checked)" />
                <div class="item-row-main">
                  <div class="item-row-title">
                    <span>${it.properties?.locked ? "🔒 " : ""}${esc(it.name)}</span>
                    <span class="pill pill-accent">${stars}★</span>
                  </div>
                  <div class="item-row-meta">${esc(typeName(it.item_type))} · 词缀 ${affixCnt}/6 · 格#${it.bag_index ?? "-"}</div>
                </div>
              </div>
            `;
          }).join("") : `
            <div class="empty-state" style="padding:24px 12px;">
              ${eq ? "主背包中没有匹配的可编辑装备。" : "点击上方「读取主背包装备」加载列表。"}
            </div>
          `}
        </div>
      </div>

      <!-- Right: Selected Item Editor -->
      <div class="card">
        ${selected ? _renderEquipEditor(selected, tab, gmOn) : `
          <div class="empty-state" style="padding:56px 20px;">
            <div style="font-size:28px;margin-bottom:8px;">⚔️</div>
            <div>请先点击「读取主背包装备」，再在左侧选择一件装备进行编辑</div>
          </div>
        `}
      </div>
    </div>
  `;
};

function _renderEquipEditor(item, tab, gmOn) {
  const props = item.properties || {};
  const affixes = item.affixes || [];
  const defs = (App.boot?.affix_definitions || []).filter(d => !d.poses || d.poses.includes(item.item_type));
  const potentials = (App.boot?.potential_definitions || []).filter(p => !p.types || p.types.includes(item.item_type));

  return `
    <div class="card-header" style="border-bottom:1px solid var(--border);padding-bottom:12px;">
      <div>
        <div class="card-title" style="font-size:16px;">
          ${props.locked ? "🔒 " : ""}${esc(item.name)}
          <span class="pill pill-accent">${esc(qualityName(props.quality ?? item.quality ?? 0))}</span>
          <span class="pill pill-blue">${esc(typeName(item.item_type))}</span>
        </div>
        <div class="card-sub mono">Tag: ${item.tag} · 词缀 ${affixes.length}/6 · 重量 ${props.weight ?? "-"}</div>
      </div>
      <div class="page-actions">
        <button class="btn btn-xs btn-secondary" onclick="cloneSelectedEquip()" ${gmOn ? "" : "disabled"}>📋 复制装备</button>
        <button class="btn btn-xs btn-secondary" onclick="identifySelectedEquip()" ${gmOn ? "" : "disabled"}>🔎 原版鉴定</button>
        <button class="btn btn-xs btn-secondary" onclick="applySingleClassAffix()" ${gmOn ? "" : "disabled"}>✨ 一键职业6词缀</button>
      </div>
    </div>

    <div class="subtabs" style="margin-top:10px;">
      <button class="subtab ${tab === "props" ? "active" : ""}" onclick="setSubtab('equipment','props')">基础属性与品质</button>
      <button class="subtab ${tab === "affixes" ? "active" : ""}" onclick="setSubtab('equipment','affixes')">词缀编辑 (${affixes.length}/6)</button>
      <button class="subtab ${tab === "potential" ? "active" : ""}" onclick="setSubtab('equipment','potential')">独立潜能</button>
      <button class="subtab ${tab === "stock" ? "active" : ""}" onclick="setSubtab('equipment','stock')">分解/天赋石/仓库</button>
    </div>

    ${tab === "props" ? `
      <div class="grid grid-3" style="gap:10px;margin-bottom:12px;">
        ${_renderDynamicBaseFields(props)}
        <div class="field">
          <label>品质星数 (0–8)</label>
          <select id="eq-quality">
            ${[0,1,2,3,4,5,6,7,8].map(s => `<option value="${s}" ${(props.quality ?? item.quality ?? 0) === s ? "selected" : ""}>${esc(qualityName(s))}</option>`).join("")}
          </select>
        </div>
      </div>
      <div class="form-row">
        <label class="chip"><input type="checkbox" id="eq-unlock-req" /> 同时解除穿戴等级/职业/性别门槛</label>
        <label class="chip"><input type="checkbox" id="eq-locked" ${props.locked ? "checked" : ""} /> 锁定装备防误卖</label>
      </div>
      ${item.item_type === 9 ? `
        <div class="chip-list" style="margin-top:8px;">
          <span class="dim" style="font-size:11.5px;align-self:center;">快捷武器成长值：</span>
          <button class="btn btn-xs btn-ghost" onclick="setEqField('weapon_growth', 600)">Lv.3 (600)</button>
          <button class="btn btn-xs btn-ghost" onclick="setEqField('weapon_growth', 4000)">Lv.6 (4000)</button>
          <button class="btn btn-xs btn-ghost" onclick="setEqField('weapon_growth', 16000)">Lv.8 (16000)</button>
          <button class="btn btn-xs btn-ghost" onclick="setEqField('weapon_growth', 35000)">Lv.9 满级 (35000)</button>
        </div>
      ` : ""}
      <div class="dim" style="font-size:11.5px;margin-top:8px;">
        提示：「保存基础属性与品质」按上面填写的数值精确保存（只改星数不会自动改攻魔道）；若希望升星时按原版随机加极品点，请点「升星并原版随机加点」。
      </div>
      <div class="btn-wrap" style="margin-top:12px;">
        <button class="btn btn-primary" onclick="saveEquipProps()" ${gmOn ? "" : "disabled"}>💾 保存基础属性与品质</button>
        <button class="btn btn-emerald" onclick="upgradeEquipOriginalRandom()" ${gmOn ? "" : "disabled"}>⭐ 升星并原版随机加点</button>
      </div>
    ` : ""}

    ${tab === "affixes" ? `
      <div style="margin-bottom:12px;">
        ${affixes.length ? affixes.map((rec, idx) => {
          const def = (App.boot?.affix_definitions || []).find(d => d.type === rec.key || d.id === rec.definition_id);
          return `
            <div class="toggle-row" style="margin-bottom:6px;">
              <div>
                <div class="toggle-label">${idx + 1}. ${esc(rec.text || def?.name || ("词缀类型 " + rec.key))}</div>
                <div class="toggle-hint mono">数值: ${rec.value} · 概率: ${rec.rate ?? "-"}% · 时长: ${rec.dura ?? 0}</div>
              </div>
              <button class="btn btn-xs btn-danger" onclick="deleteEquipAffix(${idx})" ${gmOn ? "" : "disabled"}>删除</button>
            </div>
          `;
        }).join("") : `<div class="empty-state" style="padding:18px;">该装备当前为 0 词缀；可直接下方新增，或点右上角「一键职业6词缀」。</div>`}
      </div>
      ${affixes.length < 6 ? `
        <div class="card" style="background:var(--bg-input);">
          <div class="card-title" style="font-size:13px;margin-bottom:8px;">➕ 新增一条原版合法词缀（支持 0 词缀装备直接创建）</div>
          <div class="form-row">
            <select id="eq-add-affix-id" style="flex:2;" onchange="syncAffixTierOptions()">
              ${defs.map(d => `<option value="${d.id}">${esc(d.name)} [${d.id}]</option>`).join("")}
            </select>
            <select id="eq-add-affix-tier" style="width:130px;"></select>
            <input type="number" id="eq-add-affix-val" placeholder="数值" style="width:88px;" />
            <button class="btn btn-sm btn-primary" onclick="addEquipAffix()" ${gmOn ? "" : "disabled"}>添加词缀</button>
          </div>
        </div>
      ` : `<div class="muted">已达原版上限 6 条词缀，如需替换请先删除一条。</div>`}
    ` : ""}

    ${tab === "potential" ? `
      <div class="form-row">
        <div class="field" style="flex:2;">
          <label>独立潜能（仅列出当前部位合法潜能）</label>
          <select id="eq-pot-id">
            <option value="">不修改</option>
            ${potentials.map(pt => `<option value="${pt.id}" ${props.potential_id === pt.id ? "selected" : ""}>${esc(pt.name)} (Lv.${pt.level})</option>`).join("")}
          </select>
        </div>
        <div class="field" style="flex:1;">
          <label>潜能等级</label>
          <input type="number" id="eq-pot-lv" min="0" max="15" value="${props.potential_level ?? 0}" />
        </div>
        <div class="field" style="flex:1;">
          <label>已改造次数 (0–15)</label>
          <input type="number" id="eq-pot-cnt" min="0" max="15" value="${props.potential_change_count ?? 0}" />
        </div>
      </div>
      <button class="btn btn-primary" style="margin-top:10px;" onclick="saveEquipPotential()" ${gmOn ? "" : "disabled"}>保存独立潜能设置</button>
    ` : ""}

    ${tab === "stock" ? `
      <div class="grid" style="gap:12px;">
        <div class="card" style="background:var(--bg-input);">
          <div class="card-title" style="font-size:13.5px;margin-bottom:8px;">⚒️ 原版装备分解、洗炼、强化与老鉴定转移</div>
          <div class="btn-wrap">
            <button class="btn btn-xs btn-danger" onclick="if(confirm('确定按原版规则分解当前选中装备？不可撤销！')) runEquipStockOp('decompose')" ${gmOn ? "" : "disabled"}>原版分解当前装备</button>
            <button class="btn btn-xs btn-secondary" onclick="runEquipStockOp('combine_essence')" ${gmOn ? "" : "disabled"}>20 精华合成</button>
            <button class="btn btn-xs btn-secondary" onclick="promptTransferIdent()" ${gmOn ? "" : "disabled"}>老鉴定属性转移</button>
          </div>
        </div>
        <div class="card" style="background:var(--bg-input);">
          <div class="card-title" style="font-size:13.5px;margin-bottom:8px;">💎 天赋石批量合成（原版 5 合 1 配方）</div>
          <div class="form-row">
            <select id="eq-talent-recipe" style="flex:2;">
              ${(App.boot?.talent_stone_recipes || []).map(r => `<option value="${r.id}">${esc(r.name || ("配方#" + r.id))}（费用 ${fmtNum(r.money)} 金币）</option>`).join("")}
            </select>
            <input type="number" id="eq-talent-count" min="1" max="99" value="1" style="width:90px;" />
            <button class="btn btn-sm btn-primary" onclick="runTalentStoneBatch()" ${gmOn ? "" : "disabled"}>逐次合成</button>
          </div>
        </div>
        <div class="card" style="background:var(--bg-input);">
          <div class="card-title" style="font-size:13.5px;margin-bottom:8px;">🔧 主背包与仓库快捷修理</div>
          <div class="btn-wrap">
            <button class="btn btn-sm btn-secondary" onclick="execAction('repair_all_items', {source:'inventory'})" ${gmOn ? "" : "disabled"}>修理主背包全部普通装备</button>
            <button class="btn btn-sm btn-secondary" onclick="execAction('repair_all_items', {source:'storage'})" ${gmOn ? "" : "disabled"}>修理普通仓库全部普通装备</button>
          </div>
        </div>
      </div>
    ` : ""}
  `;
}

const BASE_FIELD_LABELS = {
  max_dc: "攻击上限",
  max_mc: "魔法上限",
  max_sc: "道术上限",
  max_ac: "防御上限",
  max_mac: "魔防上限",
  lucky: "幸运",
  accuracy: "准确",
  agility: "敏捷",
  weight: "单件重量 (0–255)",
  weapon_growth: "武器成长值 (0–65535)",
};

function _renderDynamicBaseFields(props) {
  const allowed = props.allowed_base_fields || [];
  if (!allowed.length) return `<div class="muted" style="grid-column:1 / -1;">此部位暂无可编辑基础数值字段</div>`;
  return allowed.map(key => {
    const extra = key === "weapon_growth" ? ` <span class="pill pill-emerald" style="margin-left:4px;">成长 Lv.${props.weapon_growth_level ?? 0}</span>` : "";
    return `
      <div class="field">
        <label>${esc(BASE_FIELD_LABELS[key] || key)}${extra}</label>
        <input type="number" data-eq-base-field="${esc(key)}" value="${props[key] ?? 0}" />
      </div>
    `;
  }).join("");
}

async function loadEquipmentBag() {
  const res = await execAction("read_equipment");
  if (res?.equipment) {
    App.cache.equipment = res.equipment;
    renderCurrentPage();
    setTimeout(syncAffixTierOptions, 20);
  }
}

function selectEquipItem(tag) {
  App.cache.selectedEquipTag = tag;
  renderCurrentPage();
  setTimeout(syncAffixTierOptions, 20);
}

function toggleEquipCheck(tag, checked) {
  if (checked) App.cache.checkedEquipTags.add(tag);
  else App.cache.checkedEquipTags.delete(tag);
  renderCurrentPage();
}

function syncAffixTierOptions() {
  const sel = document.getElementById("eq-add-affix-id");
  const tierSel = document.getElementById("eq-add-affix-tier");
  const valInput = document.getElementById("eq-add-affix-val");
  if (!sel || !tierSel) return;
  const def = (App.boot?.affix_definitions || []).find(d => String(d.id) === String(sel.value));
  if (!def) return;
  const bounds = def.bounds || [];
  tierSel.innerHTML = bounds.map(b => `<option value="${b.index}">${esc(b.name)} (${b.low}–${b.high})</option>`).join("");
  if (bounds.length) {
    tierSel.value = String(bounds[bounds.length - 1].index);
    if (valInput) valInput.value = bounds[bounds.length - 1].high;
  }
}

function _selectedEquip() {
  return (App.cache.equipment?.items || []).find(it => it.tag === App.cache.selectedEquipTag);
}

function _equipSnapshot(item) {
  return item?.selector?.raw_item_snapshot || item?.raw_item_snapshot || "";
}

function _equipContext(item) {
  return item?.expected_context ?? item?.context_id ?? 0;
}

function setEqField(key, val) {
  const inp = document.querySelector(`[data-eq-base-field="${key}"]`);
  if (inp) inp.value = String(val);
}

async function saveEquipProps() {
  const item = _selectedEquip();
  if (!item) return;
  const props = item.properties || {};
  const changes = {};
  document.querySelectorAll("[data-eq-base-field]").forEach(inp => {
    const key = inp.dataset.eqBaseField;
    if (inp.value !== "") {
      const v = parseInt(inp.value, 10);
      if (!Number.isNaN(v) && v !== props[key]) changes[key] = v;
    }
  });
  const qEl = document.getElementById("eq-quality");
  if (qEl) {
    const q = parseInt(qEl.value, 10);
    if (q !== (props.quality ?? item.quality ?? 0)) changes.quality = q;
  }
  const lockEl = document.getElementById("eq-locked");
  if (lockEl && lockEl.checked !== !!props.locked) changes.locked = lockEl.checked;
  if (document.getElementById("eq-unlock-req")?.checked) {
    changes.remove_requirements = true;
  }
  if (Object.keys(changes).length === 0) return toast("没有检测到属性改动", "info");
  const res = await execAction("edit_equipment_properties", {
    request: {
      tag: item.tag,
      expected_item: _equipSnapshot(item),
      expected_actor_identity: App.snapshot.actor_identity,
      changes,
    }
  });
  if (res?.equipment) { App.cache.equipment = res.equipment; renderCurrentPage(); }
}

async function upgradeEquipOriginalRandom() {
  const item = _selectedEquip();
  if (!item) return;
  const props = item.properties || {};
  const curQ = props.quality ?? item.quality ?? 0;
  const targetQ = parseInt(document.getElementById("eq-quality")?.value || "0", 10);
  if (targetQ <= curQ) {
    return toast(`原版随机升星需要目标星数大于当前星数（当前 ${curQ}★，请先在下拉框选更高星数）`, "err", 4200);
  }
  const res = await execAction("edit_equipment_properties", {
    request: {
      tag: item.tag,
      expected_item: _equipSnapshot(item),
      expected_actor_identity: App.snapshot.actor_identity,
      upgrade_mode: "original_random",
      changes: { quality: targetQ },
    }
  });
  if (res?.equipment) { App.cache.equipment = res.equipment; renderCurrentPage(); }
}

async function saveEquipPotential() {
  const item = _selectedEquip();
  if (!item) return;
  const potId = document.getElementById("eq-pot-id")?.value;
  const potLv = parseInt(document.getElementById("eq-pot-lv")?.value || "0", 10);
  const potCnt = parseInt(document.getElementById("eq-pot-cnt")?.value || "0", 10);
  const changes = { potential_level: potLv, potential_change_count: potCnt };
  if (potId !== "") changes.potential_id = parseInt(potId, 10);
  const res = await execAction("edit_equipment_properties", {
    request: {
      tag: item.tag,
      expected_item: _equipSnapshot(item),
      expected_actor_identity: App.snapshot.actor_identity,
      changes,
    }
  });
  if (res?.equipment) { App.cache.equipment = res.equipment; renderCurrentPage(); }
}

async function addEquipAffix() {
  const item = _selectedEquip();
  if (!item) return;
  const defId = parseInt(document.getElementById("eq-add-affix-id")?.value, 10);
  const tierIdx = parseInt(document.getElementById("eq-add-affix-tier")?.value || "0", 10);
  const val = parseInt(document.getElementById("eq-add-affix-val")?.value || "1", 10);
  const def = (App.boot?.affix_definitions || []).find(d => d.id === defId);
  if (!def) return;
  const tier = (def.bounds || []).find(b => b.index === tierIdx) || (def.bounds || [])[0] || { low: val, high: val, dura: 0 };
  const newSpec = { definition_id: def.id, tier_index: tier.index, rate: def.rate ?? 100, dura: tier.dura ?? 0 };
  if (def.range) { newSpec.low = Math.min(val, tier.high); newSpec.high = Math.max(val, tier.low); }
  else { newSpec.value = val; }

  const res = await execAction("write_equipment_affixes", {
    request: {
      tag: item.tag,
      expected_actor_identity: App.snapshot.actor_identity,
      expected_item: _equipSnapshot(item),
      expected_context: _equipContext(item),
      additions: [newSpec],
      activate_all: true,
    }
  });
  if (res?.equipment) { App.cache.equipment = res.equipment; renderCurrentPage(); }
}

async function deleteEquipAffix(idx) {
  const item = _selectedEquip();
  if (!item) return;
  const rec = (item.affixes || [])[idx];
  if (!rec) return;
  const res = await execAction("write_equipment_affixes", {
    request: {
      tag: item.tag,
      expected_actor_identity: App.snapshot.actor_identity,
      expected_item: _equipSnapshot(item),
      expected_context: _equipContext(item),
      deletions: [rec.key],
    }
  });
  if (res?.equipment) { App.cache.equipment = res.equipment; renderCurrentPage(); }
}

async function applySingleClassAffix() {
  const item = _selectedEquip();
  if (!item) return;
  const res = await apiPost("/api/equipment/apply_class_template", { tags: [item.tag] });
  if (!res.ok) return toast(res.error || "套用失败", "err", 4800);
  if (res.result?.equipment) App.cache.equipment = res.result.equipment;
  toast(res.result?.message || "已套用职业高档词缀", "ok");
  renderCurrentPage();
}

async function batchApplyClassAffix() {
  const tags = [...App.cache.checkedEquipTags];
  if (!tags.length) return;
  const res = await apiPost("/api/equipment/apply_class_template", { tags });
  if (!res.ok) return toast(res.error || "批量套用失败", "err", 4800);
  if (res.result?.equipment) App.cache.equipment = res.result.equipment;
  toast(res.result?.message || "批量词缀已应用", "ok");
  renderCurrentPage();
}

async function batchLockSelected(locked) {
  const items = App.cache.equipment?.items || [];
  const requests = [...App.cache.checkedEquipTags].map(tag => {
    const it = items.find(x => x.tag === tag);
    return it ? { tag: it.tag, expected_item: _equipSnapshot(it), expected_actor_identity: App.snapshot.actor_identity, changes: { locked } } : null;
  }).filter(Boolean);
  if (!requests.length) return;
  const res = await execAction("batch_lock_equipment", { requests });
  if (res?.equipment) { App.cache.equipment = res.equipment; renderCurrentPage(); }
}

async function batchIdentifySelected() {
  const items = App.cache.equipment?.items || [];
  const requests = [...App.cache.checkedEquipTags].map(tag => {
    const it = items.find(x => x.tag === tag);
    return it ? { tag: it.tag, expected_item: _equipSnapshot(it), expected_context: _equipContext(it), expected_actor_identity: App.snapshot.actor_identity } : null;
  }).filter(Boolean);
  if (!requests.length) return;
  const res = await execAction("identify_equipment_batch", { requests });
  if (res?.equipment) { App.cache.equipment = res.equipment; renderCurrentPage(); }
}

async function runEquipStockOp(op) {
  const item = _selectedEquip();
  if (op === "decompose" && !item) return toast("请先选择一件装备", "err");
  const req = { operation: op, expected_actor_identity: App.snapshot.actor_identity };
  if (op === "decompose") { req.tags = [item.tag]; req.snapshots = [_equipSnapshot(item)]; }
  const res = await execAction("equipment_stock_operation", { request: req });
  if (res?.equipment) { App.cache.equipment = res.equipment; renderCurrentPage(); }
}

function promptTransferIdent() {
  const src = _selectedEquip();
  if (!src) return toast("请先在左侧选择源装备", "err");
  const others = (App.cache.equipment?.items || []).filter(it => it.tag !== src.tag && it.item_id === src.item_id);
  if (!others.length) return toast("主背包中没有同款目标装备可供老鉴定转移", "err");
  const html = `
    <p class="muted" style="margin-bottom:10px;">将 <b>${esc(src.name)} (Tag:${src.tag})</b> 的老鉴定属性转移到同款装备：</p>
    <select id="tr-ident-target" style="width:100%;">
      ${others.map(o => `<option value="${o.tag}">${esc(o.name)} (Tag:${o.tag} · 格#${o.bag_index})</option>`).join("")}
    </select>
  `;
  openModal("老鉴定属性转移", html, `
    <button class="btn btn-secondary btn-sm" onclick="closeModal()">取消</button>
    <button class="btn btn-primary btn-sm" onclick="doTransferIdent(${src.tag})">确认转移</button>
  `);
}

async function doTransferIdent(srcTag) {
  const dstTag = parseInt(document.getElementById("tr-ident-target")?.value || "0", 10);
  closeModal();
  if (!dstTag) return;
  const items = App.cache.equipment?.items || [];
  const src = items.find(x => x.tag === srcTag);
  const dst = items.find(x => x.tag === dstTag);
  if (!src || !dst) return;
  const res = await execAction("transfer_identification", {
    request: {
      source_tag: srcTag,
      target_tag: dstTag,
      source_item: _equipSnapshot(src),
      target_item: _equipSnapshot(dst),
      expected_actor_identity: App.snapshot.actor_identity,
    }
  });
  if (res?.equipment) { App.cache.equipment = res.equipment; renderCurrentPage(); }
}

async function cloneSelectedEquip() {
  const item = _selectedEquip();
  if (!item) return;
  const res = await execAction("clone_equipment", {
    request: {
      source_tag: item.tag,
      expected_item: _equipSnapshot(item),
      expected_context: _equipContext(item),
      expected_actor_identity: App.snapshot.actor_identity,
    }
  });
  if (res?.equipment) { App.cache.equipment = res.equipment; renderCurrentPage(); }
}

async function identifySelectedEquip() {
  const item = _selectedEquip();
  if (!item) return;
  const res = await execAction("identify_equipment", {
    request: {
      tag: item.tag,
      expected_item: _equipSnapshot(item),
      expected_context: _equipContext(item),
      expected_actor_identity: App.snapshot.actor_identity,
    }
  });
  if (res?.equipment) { App.cache.equipment = res.equipment; renderCurrentPage(); }
}

async function undoEquipmentEdit() {
  const res = await execAction("undo_equipment", { expected_actor_identity: App.snapshot.actor_identity });
  if (res?.equipment) { App.cache.equipment = res.equipment; renderCurrentPage(); }
}

async function runTalentStoneBatch() {
  const recipeId = parseInt(document.getElementById("eq-talent-recipe")?.value, 10);
  const count = parseInt(document.getElementById("eq-talent-count")?.value || "1", 10);
  const invRes = await execAction("read_equipment_inventory", {}, { silent: true, rerender: false });
  if (!invRes?.equipment_inventory) return;
  await execAction("equipment_stock_batch", {
    count,
    request: { operation: "talent_stone", recipe_id: recipeId, expected_actor_identity: App.snapshot.actor_identity }
  });
}

async function loadAllStorageView() {
  const res = await execAction("read_all_storage", {}, { silent: true, rerender: false });
  if (!res?.storage_inventory) return;
  const st = res.storage_inventory;
  const containers = [
    ["主背包", st.bag || []],
    ["普通仓库 (80格)", st.warehouse || []],
    ["第二仓库 (只读)", st.second_warehouse || []],
    ["扩展仓库 (最高216格)", st.expanded || []],
  ];
  const html = containers.map(([title, list]) => `
    <div style="margin-bottom:14px;">
      <div style="font-weight:700;margin-bottom:6px;">${esc(title)} <span class="pill pill-muted">${list.length} 件</span></div>
      ${list.length ? `<div class="chip-list">${list.slice(0, 80).map(x => `<span class="chip">${esc(x.name || ("物品" + x.id))}${x.count > 1 ? " ×" + x.count : ""}</span>`).join("")}</div>` : `<div class="muted" style="font-size:12px;">空</div>`}
    </div>
  `).join("");
  openModal("主背包与全部仓库总览", html);
}
