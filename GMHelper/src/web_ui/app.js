/* BackMir GM Assistant v20 — Core State, API Client & Router */
const App = {
  token: window.__GM_TOKEN__ || "",
  page: "dashboard",
  subtabs: {
    automation: "run",
    equipment: "props",
    character: "base",
    world: "teleport",
    catalog: "items",
    system: "plans",
  },
  boot: null,
  connected: false,
  root: "",
  snapshot: { connected: false },
  mods: null,
  catalogs: { items: [], monsters: [], skills: [], maps: [], fireworks: [], events: [] },
  logs: [],
  connectError: null,
  busy: false,
  // Cached page data
  cache: {
    equipment: null,
    selectedEquipTag: null,
    checkedEquipTags: new Set(),
    storage: null,
    equipInventory: null,
    nativeFeatures: null,
    monsterTools: null,
    fireworks: null,
    pointWeights: null,
    plans: null,
    backups: null,
    diagnose: null,
    onlineShop: null,
    content: {},
    itemCollection: null,
  },
  pages: {},
  _pollTimer: null,
};

function esc(str) {
  return String(str ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#39;");
}

function fmtNum(n) {
  if (n === null || n === undefined || Number.isNaN(Number(n))) return "-";
  return Number(n).toLocaleString("zh-CN");
}

function fmtDuration(sec) {
  const s = Math.max(0, Math.floor(sec || 0));
  const h = Math.floor(s / 3600);
  const m = Math.floor((s % 3600) / 60);
  const r = s % 60;
  return h > 0 ? `${h}时${String(m).padStart(2, "0")}分${String(r).padStart(2, "0")}秒` : `${m}分${String(r).padStart(2, "0")}秒`;
}

function jobName(job) {
  return (App.boot?.job_names || { 0: "战士", 1: "法师", 2: "道士", 3: "刺客" })[job] ?? `职业${job}`;
}

function qualityName(stars) {
  const arr = App.boot?.quality_names || ["普通", "良品", "精致", "无暇", "完美", "卓越", "登峰", "传说", "史诗"];
  return `${stars}星·${arr[stars] || ""}`;
}

function mapName(mapId) {
  if (mapId === null || mapId === undefined) return "读取中…";
  const row = (App.catalogs.maps || []).find(m => m.id === mapId);
  return row ? `${row.name} [${mapId}]` : `地图 ${mapId}`;
}

function typeName(t) {
  return (App.boot?.type_names || {})[String(t)] || `类型${t}`;
}

function toast(message, kind = "info", duration = 3600) {
  const stack = document.getElementById("toast-stack");
  const el = document.createElement("div");
  el.className = `toast ${kind === "ok" ? "toast-ok" : kind === "err" ? "toast-err" : ""}`;
  el.textContent = message;
  stack.appendChild(el);
  setTimeout(() => {
    el.style.opacity = "0";
    el.style.transition = "opacity 0.2s";
    setTimeout(() => el.remove(), 220);
  }, duration);
}

function openModal(title, bodyHtml, footerHtml = "") {
  document.getElementById("modal-title").textContent = title;
  document.getElementById("modal-body").innerHTML = bodyHtml;
  document.getElementById("modal-footer").innerHTML = footerHtml || `<button class="btn btn-secondary btn-sm" onclick="closeModal()">关闭</button>`;
  document.getElementById("modal-backdrop").classList.remove("hidden");
}

function closeModal() {
  document.getElementById("modal-backdrop").classList.add("hidden");
}

async function apiGet(path) {
  const res = await fetch(path, {
    headers: { "X-GM-Token": App.token },
    cache: "no-store",
  });
  return await res.json();
}

async function apiPost(path, body = {}) {
  const res = await fetch(path, {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
      "X-GM-Token": App.token,
    },
    body: JSON.stringify(body),
  });
  return await res.json();
}

async function execAction(action, params = {}, opts = {}) {
  const { silent = false, silentSuccess = false, rerender = true } = opts;
  // Crystal 版：服务端没有对应能力时直接提示，避免无意义的请求与重复弹窗
  const unsupported = (App.boot && App.boot.capabilities && App.boot.capabilities.unsupported) || {};
  if (unsupported[action]) {
    if (!silent) toast(`${action} 在 Crystal 版不可用：${unsupported[action]}`, "info", 5200);
    return null;
  }
  App.busy = true;
  try {
    const res = await apiPost("/api/execute", { action, params });
    if (res.logs) App.logs = res.logs;
    if (res.snapshot) {
      App.snapshot = res.snapshot;
      App.connected = !!res.snapshot.connected;
    }
    if (!res.ok) {
      if (!silent) toast(res.error || "操作失败", "err", 4800);
      return null;
    }
    const result = res.result || {};
    if (!silent && !silentSuccess && result.message) {
      toast(result.message, result.confirmed === false ? "info" : "ok");
    }
    updateTopbar();
    if (rerender) renderCurrentPage();
    return result;
  } catch (err) {
    if (!silent) toast(`通信异常：${err.message}`, "err", 4500);
    return null;
  } finally {
    App.busy = false;
  }
}

async function connectGame() {
  const btn = document.getElementById("btn-connect");
  btn.disabled = true;
  btn.textContent = "连接中…";
  App.connectError = null;
  try {
    const res = await apiPost("/api/connect");
    if (res.logs) App.logs = res.logs;
    if (res.ok) {
      App.connected = true;
      App.root = res.root || App.root;
      App.snapshot = res.snapshot || { connected: true };
      App.catalogs = res.catalogs || App.catalogs;
      App._autoDraft = null;
      if (res.mods) App.mods = res.mods;
      toast(App.snapshot.message || "已连接单机角色", "ok");
    } else {
      App.connected = false;
      App.connectError = { error: res.error || "连接失败", hint: res.hint || "" };
      toast(res.error || "连接游戏失败", "err", 5500);
    }
  } catch (err) {
    App.connectError = { error: err.message, hint: "本地服务无响应" };
    toast(`连接异常：${err.message}`, "err");
  } finally {
    btn.disabled = false;
    updateTopbar();
    renderCurrentPage();
  }
}

async function disconnectGame() {
  const res = await apiPost("/api/disconnect");
  if (res.logs) App.logs = res.logs;
  App.connected = false;
  App.snapshot = { connected: false };
  App._autoDraft = null;
  App.cache.equipment = null;
  App.cache.selectedEquipTag = null;
  toast("已断开游戏连接", "info");
  updateTopbar();
  renderCurrentPage();
}

async function toggleGM() {
  if (!App.connected) return toast("请先连接游戏", "err");
  const action = App.snapshot.gm_enabled ? "disable_gm" : "enable_gm";
  await execAction(action);
}

function updateTopbar() {
  const pill = document.getElementById("conn-pill");
  const pillText = document.getElementById("conn-pill-text");
  const summary = document.getElementById("char-summary");
  const btnConn = document.getElementById("btn-connect");
  const btnGm = document.getElementById("btn-gm-toggle");
  const autoBox = document.getElementById("topbar-auto-controls");
  const autoBadge = document.getElementById("nav-auto-badge");
  const rootInfo = document.getElementById("sidebar-root-info");

  if (App.root) {
    rootInfo.textContent = App.root;
    rootInfo.title = App.root;
  }

  if (App.connected && App.snapshot?.player) {
    const p = App.snapshot.player;
    pill.className = "status-pill connected";
    pillText.textContent = "已连接";
    summary.classList.remove("hidden");
    summary.innerHTML = `
      <span><b>${esc(p.name || "角色")}</b> (${esc(jobName(p.job))} Lv.${p.level ?? "-"})</span>
      <span class="mono">HP ${fmtNum(p.hp)}/${fmtNum(p.max_hp)}</span>
      <span class="mono">坐标 ${p.map_id ?? "-"} (${p.x ?? "-"}, ${p.y ?? "-"})</span>
    `;
    btnConn.textContent = "断开";
    btnConn.className = "btn btn-sm btn-ghost";
    btnGm.classList.remove("hidden");
    if (App.snapshot.gm_enabled) {
      btnGm.textContent = "✓ GM：已开启";
      btnGm.className = "btn btn-sm btn-emerald";
    } else {
      btnGm.textContent = "GM：已关闭（点此开启）";
      btnGm.className = "btn btn-sm btn-secondary";
    }
  } else {
    pill.className = "status-pill disconnected";
    pillText.textContent = "未连接游戏";
    summary.classList.add("hidden");
    btnConn.textContent = "连接游戏";
    btnConn.className = "btn btn-sm btn-primary";
    btnGm.classList.add("hidden");
  }

  const auto = App.snapshot?.automation;
  if (App.connected && auto?.running) {
    autoBox.classList.remove("hidden");
    autoBadge.classList.remove("hidden");
    const st = document.getElementById("topbar-auto-status");
    const pauseBtn = document.getElementById("topbar-auto-pause");
    if (auto.paused) {
      st.textContent = "挂机已暂停";
      st.className = "pill pill-accent";
      pauseBtn.textContent = "继续";
      autoBadge.textContent = "已暂停";
    } else {
      st.textContent = auto.mode === "combat_loot" ? "打怪拾取中" : "自动拾取中";
      st.className = "pill pill-emerald";
      pauseBtn.textContent = "暂停";
      autoBadge.textContent = "运行中";
    }
  } else {
    autoBox.classList.add("hidden");
    autoBadge.classList.add("hidden");
  }
}

function setPage(pageId) {
  App.page = pageId;
  document.querySelectorAll(".nav-item").forEach(el => {
    el.classList.toggle("active", el.dataset.page === pageId);
  });
  renderCurrentPage();
}

function setSubtab(pageId, tabId) {
  App.subtabs[pageId] = tabId;
  renderCurrentPage();
}

function renderCurrentPage() {
  const container = document.getElementById("page-container");
  const renderer = App.pages[App.page];
  if (!renderer) {
    container.innerHTML = `<div class="empty-state">页面未加载</div>`;
    return;
  }
  const scrollTop = container.scrollTop;
  renderer(container);
  markUnsupportedControls(container);
  container.scrollTop = scrollTop;
}

// Grey out controls whose action has no Crystal implementation, with the reason as a tooltip.
function markUnsupportedControls(container) {
  const unsupported = (App.boot && App.boot.capabilities && App.boot.capabilities.unsupported) || {};
  const nodes = container.querySelectorAll("[onclick], [data-action]");
  nodes.forEach((node) => {
    const handler = (node.getAttribute("onclick") || "") + " " + (node.getAttribute("data-action") || "");
    const match = handler.match(/execAction\(\s*["']([\w]+)["']/) || handler.match(/^\s*([\w]+)\s*$/);
    if (!match) return;
    const hint = unsupported[match[1]];
    if (!hint) return;
    node.classList.add("is-unsupported");
    node.setAttribute("title", `${match[1]} 在 Crystal 版不可用：${hint}`);
    if (node.tagName === "BUTTON") node.disabled = true;
  });
}

function updateLiveMetricsWithoutRerender() {
  updateTopbar();
  if (App.page === "dashboard" && typeof window.patchDashboardLive === "function") {
    window.patchDashboardLive();
  } else if (App.page === "automation" && App.subtabs.automation === "run" && typeof window.patchAutomationLive === "function") {
    window.patchAutomationLive();
  } else if (App.page === "system" && typeof window.patchLogsLive === "function") {
    window.patchLogsLive();
  }
}

async function pollState() {
  if (App.busy) return;
  try {
    const res = await apiGet("/api/state");
    if (!res.ok) return;
    const wasConnected = App.connected;
    App.connected = !!res.connected;
    if (res.root) App.root = res.root;
    App.snapshot = res.snapshot || { connected: false };
    if (res.mods) App.mods = res.mods;
    if (res.logs) App.logs = res.logs;
    if (wasConnected !== App.connected) {
      if (App.connected && (!App.catalogs.items || App.catalogs.items.length === 0)) {
        const cats = await apiGet("/api/catalogs");
        if (cats.ok) App.catalogs = cats.catalogs;
      }
      updateTopbar();
      renderCurrentPage();
    } else {
      updateLiveMetricsWithoutRerender();
    }
  } catch {
    // Ignore transient poll errors
  }
}

function requireConnHtml(title, desc) {
  return `
    <div class="page-header">
      <div><h1 class="page-title">${esc(title)}</h1><p class="page-desc">${esc(desc)}</p></div>
    </div>
    <div class="empty-state">
      <div style="font-size:28px;margin-bottom:8px;">🔌</div>
      <div style="font-weight:600;color:var(--text);margin-bottom:6px;">请先连接 Crystal 服务端管理接口</div>
      <div style="font-size:12.5px;margin-bottom:14px;">启动游戏并进入角色后，点击右上角「连接游戏」，助手会自动识别游戏目录。</div>
      <button class="btn btn-primary" onclick="connectGame()">立即连接游戏</button>
    </div>
  `;
}

function gmGuardBanner() {
  if (!App.connected || App.snapshot.gm_enabled) return "";
  return `
    <div class="banner banner-warn">
      <span>⚠️</span>
      <div style="flex:1">
        <b>当前未开启 GM 模式</b>：修改属性、装备、倍率、发物品与刷怪需要先开启 GM；仅使用挂机拾取可不开启。
      </div>
      <button class="btn btn-sm btn-primary" onclick="toggleGM()">一键开启 GM</button>
    </div>
  `;
}

async function initApp() {
  // Bind static UI controls
  document.querySelectorAll(".nav-item").forEach(btn => {
    btn.addEventListener("click", () => setPage(btn.dataset.page));
  });
  document.getElementById("btn-connect").addEventListener("click", () => {
    if (App.connected) disconnectGame();
    else connectGame();
  });
  document.getElementById("btn-gm-toggle").addEventListener("click", toggleGM);
  document.getElementById("btn-refresh-now").addEventListener("click", async () => {
    const res = await apiPost("/api/refresh");
    if (res.ok && res.snapshot) {
      App.snapshot = res.snapshot;
      App.connected = !!res.connected;
      if (res.logs) App.logs = res.logs;
      updateTopbar();
      renderCurrentPage();
      toast("状态已刷新", "ok", 1800);
    }
  });
  document.getElementById("topbar-auto-pause").addEventListener("click", async () => {
    const paused = App.snapshot?.automation?.paused;
    await execAction(paused ? "resume_automation" : "pause_automation");
  });
  document.getElementById("topbar-auto-stop").addEventListener("click", () => execAction("stop_automation"));
  document.getElementById("modal-close").addEventListener("click", closeModal);
  document.getElementById("modal-backdrop").addEventListener("click", (e) => {
    if (e.target.id === "modal-backdrop") closeModal();
  });

  // Theme toggle
  const savedTheme = localStorage.getItem("bm_theme") || "dark";
  document.documentElement.setAttribute("data-theme", savedTheme);
  const themeBtn = document.getElementById("btn-theme-toggle");
  const syncThemeBtn = () => {
    const cur = document.documentElement.getAttribute("data-theme");
    themeBtn.textContent = cur === "dark" ? "🌙 深色" : "☀️ 浅色";
  };
  syncThemeBtn();
  themeBtn.addEventListener("click", () => {
    const next = document.documentElement.getAttribute("data-theme") === "dark" ? "light" : "dark";
    document.documentElement.setAttribute("data-theme", next);
    localStorage.setItem("bm_theme", next);
    syncThemeBtn();
  });

  // Bootstrap from server
  try {
    const boot = await apiGet("/api/bootstrap");
    if (boot.ok) {
      App.boot = boot;
      App.root = boot.root || "";
      App.connected = !!boot.connected;
      App.snapshot = boot.snapshot || { connected: false };
      if (boot.mods) App.mods = boot.mods;
      App.logs = boot.logs || [];
      if (App.connected) {
        const cats = await apiGet("/api/catalogs");
        if (cats.ok) App.catalogs = cats.catalogs;
      }
    }
  } catch (err) {
    toast(`初始化失败：${err.message}`, "err");
  }

  updateTopbar();
  renderCurrentPage();
  App._pollTimer = setInterval(pollState, 1200);
}

window.addEventListener("beforeunload", () => {
  try {
    if (navigator.sendBeacon && App.token) {
      navigator.sendBeacon(`/api/bye?token=${encodeURIComponent(App.token)}`, "");
    }
  } catch {}
});

window.addEventListener("DOMContentLoaded", initApp);
