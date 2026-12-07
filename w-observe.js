// 世界模拟 · 观察工具（只识别和展示，不参与模拟）
//   群体识别：师徒关系 + 互信 > 0.5 的人连成一片，3 人以上算一个群体；首领 = 群体中实力最强者
//   这只是观察者的"放大镜"，模拟里没有任何"群体/宗门"的概念
const view = { groups: true, lines: true };
let groupList = [];               // [{ id, leader, members, color, veins, cx, cy }]
const groupOf = new Map();        // agentId → group
const seenGroups = new Map();     // 首领 id → 历史最大人数（用于大事记）

function groupColor(id) {
  const h = (id * 137.508) % 360;
  return `hsl(${h}, 75%, 62%)`;
}

function detectGroups() {
  const parent = new Map();
  const find = (x) => { while (parent.get(x) !== x) { parent.set(x, parent.get(parent.get(x))); x = parent.get(x); } return x; };
  const link = (a, b) => parent.set(find(a.id), find(b.id));
  for (const a of agents) parent.set(a.id, a.id);
  for (const a of agents) {
    const m = liveMaster(a);
    if (m) link(a, m);
    for (const [id, v] of a.trust) {
      if (v <= 0.5) continue;
      const b = agentById.get(id);
      if (b && b.alive && getTrust(b, a) > 0.5) link(a, b);
    }
  }
  const sets = new Map();
  for (const a of agents) {
    const r = find(a.id);
    if (!sets.has(r)) sets.set(r, []);
    sets.get(r).push(a);
  }
  const prevLeaders = new Set(groupList.map((g) => g.leader.id));
  groupList = [];
  groupOf.clear();
  for (const members of sets.values()) {
    if (members.length < 3) continue;
    let leader = members[0];
    for (const m of members) if (power(m) > power(leader)) leader = m;
    const cx = members.reduce((s, m) => s + m.x, 0) / members.length;
    const cy = members.reduce((s, m) => s + m.y, 0) / members.length;
    // 占据的灵脉：灵脉 5 格内过半的人属于本群体
    const veins = [];
    for (const v of world.veins) {
      let mine = 0, all = 0;
      forNear(v.x, v.y, 5, (c) => { all++; if (members.includes(c)) mine++; });
      if (all >= 2 && mine / all > 0.5) veins.push(`${ELEMENTS[v.e]}脉`);
    }
    const g = { id: leader.id, leader, members, color: groupColor(leader.id), veins, cx, cy };
    groupList.push(g);
    for (const m of members) groupOf.set(m.id, g);
    // 大事记：首次成形为 5 人以上
    const best = seenGroups.get(leader.id) || 0;
    if (members.length >= 5 && best < 5) {
      logEvent(`以 ${REALMS[leader.realm]}修士 ${leader.name} 为首的 ${members.length} 人群体成形${veins.length ? `，占据${veins.join('、')}` : ''}`, leader, true);
    }
    seenGroups.set(leader.id, Math.max(best, members.length));
  }
  groupList.sort((a, b) => b.members.length - a.members.length);
  // 首领陨落
  for (const id of prevLeaders) {
    const l = agentById.get(id);
    if (l && !l.alive && (seenGroups.get(id) || 0) >= 5 && !l.fallLogged) {
      l.fallLogged = true;
      logEvent(`群体首领 ${l.name} 陨落（${l.cause === 'killed' ? '被杀' : '坐化'}），其麾下群体面临重组`, l, true);
    }
  }
}

// ---------- 绘制 ----------
function drawObserve(c) {
  if (view.lines) {
    c.lineWidth = 1;
    for (const a of agents) {
      const m = liveMaster(a);
      if (!m) continue;
      const g = groupOf.get(a.id);
      c.strokeStyle = g ? g.color : 'rgba(255,255,255,0.4)';
      c.globalAlpha = 0.55;
      c.beginPath();
      c.moveTo(a.x * CELL, a.y * CELL);
      c.lineTo(m.x * CELL, m.y * CELL);
      c.stroke();
    }
    c.globalAlpha = 1;
  }
  if (view.groups) {
    c.font = '11px -apple-system, "PingFang SC", sans-serif';
    for (const g of groupList) {
      c.strokeStyle = g.color;
      c.lineWidth = 1.5;
      for (const m of g.members) {
        c.beginPath();
        c.arc(m.x * CELL, m.y * CELL, 4 + m.realm * 1.3, 0, Math.PI * 2);
        c.stroke();
      }
      // 首领
      const L = g.leader;
      c.lineWidth = 2;
      c.beginPath();
      c.arc(L.x * CELL, L.y * CELL, 8 + L.realm * 1.5, 0, Math.PI * 2);
      c.stroke();
      if (g.members.length >= 4) {
        const label = `${L.name}·${g.members.length}人`;
        const w = c.measureText(label).width;
        c.fillStyle = 'rgba(13,15,20,0.7)';
        c.fillRect(L.x * CELL + 10, L.y * CELL - 18, w + 8, 15);
        c.fillStyle = g.color;
        c.fillText(label, L.x * CELL + 14, L.y * CELL - 7);
      }
    }
    c.lineWidth = 1;
  }
}

// ---------- 点选查看 ----------
const inspectEl = document.getElementById('inspect');
const inspectHooks = []; // 其他模块往查看面板加内容
canvas.addEventListener('click', (e) => {
  const r = canvas.getBoundingClientRect();
  const mx = ((e.clientX - r.left) * (canvas.width / r.width)) / CELL;
  const my = ((e.clientY - r.top) * (canvas.height / r.height)) / CELL;
  let best = null, bd = 1.5;
  for (const a of agents) {
    const d = Math.hypot(a.x - mx, a.y - my);
    if (d < bd) { bd = d; best = a; }
  }
  if (best) { selectedId = best.id; renderInspect(); }
});

function nameOf(id) {
  const b = agentById.get(id);
  return b ? `${b.name}${b.alive ? `（${REALMS[b.realm]}）` : '（已故）'}` : '（已故）';
}

function renderInspect() {
  const a = agentById.get(selectedId);
  inspectEl.innerHTML = '';
  if (!a) { inspectEl.textContent = '—'; return; }
  const lines = [];
  lines.push(`${a.name}　${a.alive ? REALMS[a.realm] : '已故（' + (a.cause === 'killed' ? '被杀' : '坐化') + '）'}　${Math.floor(a.age)} / ${Math.floor(a.life)} 岁`);
  lines.push(`${talentLabel(a)}　实力 ${Math.round(power(a))}`);
  if (a.realm === 0) lines.push(`已开窍穴 ${a.opened} / ${XUE}　存灵气 ${Math.round(a.qi)}`);
  else lines.push(`灵气 ${Math.round(a.qi)}　根基 ${Math.round(a.foundation)} / 天赋上限 ${Math.round(a.ceiling)}　丹田 ${Math.round(a.dantian)}${a.realm >= 2 ? `　金丹 ${Math.round(a.core)}` : ''}`);
  lines.push(`灵力 ${(a.mana || 0).toFixed(1)} / ${manaCap(a).toFixed(1)}（斗法所用，打坐从周身灵气回补）　近月炼化 ${a.lastGain.toFixed(2)}　击杀 ${a.kills}`);
  const t = a.traits;
  lines.push(`性情：好斗 ${t.aggr.toFixed(2)}　贪心 ${t.greed.toFixed(2)}　合群 ${t.social.toFixed(2)}　谨慎 ${t.caution.toFixed(2)}`);
  const m = liveMaster(a);
  lines.push(`师父：${a.master ? nameOf(a.master) : '无'}`);
  const disc = agents.filter((c) => c.master === a.id);
  lines.push(`弟子：${disc.length ? disc.map((d) => d.name).join('、') : '无'}`);
  const g = groupOf.get(a.id);
  lines.push(`所属群体：${g ? `以 ${g.leader.name} 为首，${g.members.length} 人${g.veins.length ? '，占据' + g.veins.join('、') : ''}` : '无'}`);
  const rel = [...a.trust.entries()].filter(([id]) => agentById.get(id)?.alive);
  const friends = rel.filter(([, v]) => v > 0.3).sort((x, y) => y[1] - x[1]).slice(0, 5);
  const foes = rel.filter(([, v]) => v < -0.3).sort((x, y) => x[1] - y[1]).slice(0, 5);
  lines.push(`亲近：${friends.length ? friends.map(([id, v]) => `${nameOf(id)} ${v.toFixed(2)}`).join('、') : '无'}`);
  lines.push(`仇怨：${foes.length ? foes.map(([id, v]) => `${nameOf(id)} ${v.toFixed(2)}`).join('、') : '无'}`);
  for (const f of inspectHooks) lines.push(...f(a));
  for (const l of lines) { const d = document.createElement('div'); d.textContent = l; inspectEl.append(d); }
}

// ---------- 演化曲线 ----------
const history = [];
const chartsEl = document.getElementById('charts');
const chart = document.createElement('canvas');
chart.width = GW * CELL; chart.height = 160;
chart.style.maxWidth = '100%';
chartsEl.append(chart);
const legend = document.createElement('div');
legend.className = 'legend';
const SERIES = [
  ['筑基', '#6fe0e8', (h) => h.zj], ['金丹', '#ffd25a', (h) => h.jd], ['元婴', '#c58bff', (h) => h.yy],
  ['群体数', '#7fd19b', (h) => h.groups], ['最大群体人数', '#ff9f6b', (h) => h.biggest], ['近十年被杀', '#ff6b6b', (h) => h.kills10],
];
for (const [n, col] of SERIES) {
  const s = document.createElement('span');
  const dot = document.createElement('span');
  dot.className = 'dot'; dot.style.background = col;
  s.append(dot, n);
  legend.append(s);
}
chartsEl.append(legend);

function recordHistory() {
  const r = [0, 0, 0, 0];
  for (const a of agents) r[a.realm]++;
  history.push({
    year: Math.floor(world.tick / 12), zj: r[1], jd: r[2], yy: r[3],
    groups: groupList.length, biggest: groupList[0]?.members.length || 0, killed: deathStats.killed,
  });
  const n = history.length;
  history[n - 1].kills10 = n > 10 ? history[n - 1].killed - history[n - 11].killed : history[n - 1].killed;
  if (history.length > 1000) history.shift();
}

function drawChart() {
  const c = chart.getContext('2d');
  const Wc = chart.width, Hc = chart.height;
  c.clearRect(0, 0, Wc, Hc);
  c.fillStyle = '#0d0f14';
  c.fillRect(0, 0, Wc, Hc);
  if (history.length < 2) return;
  let max = 5;
  for (const h of history) for (const [, , f] of SERIES) max = Math.max(max, f(h));
  const pad = 28;
  c.strokeStyle = '#2a3042';
  c.fillStyle = '#6f7890';
  c.font = '11px sans-serif';
  for (let i = 0; i <= 4; i++) {
    const y = Hc - 18 - ((Hc - 28) * i) / 4;
    c.beginPath(); c.moveTo(pad, y); c.lineTo(Wc, y); c.stroke();
    c.fillText(String(Math.round((max * i) / 4)), 2, y + 4);
  }
  const x0 = history[0].year, x1 = history[history.length - 1].year || 1;
  c.fillText(`${x0}年`, pad, Hc - 4);
  c.fillText(`${x1}年`, Wc - 40, Hc - 4);
  for (const [, col, f] of SERIES) {
    c.strokeStyle = col;
    c.lineWidth = 1.5;
    c.beginPath();
    history.forEach((h, i) => {
      const x = pad + ((Wc - pad - 4) * (h.year - x0)) / Math.max(1, x1 - x0);
      const y = Hc - 18 - ((Hc - 28) * f(h)) / max;
      if (i === 0) c.moveTo(x, y); else c.lineTo(x, y);
    });
    c.stroke();
  }
  c.lineWidth = 1;
}

function observeStats() {
  const top = groupList.slice(0, 4).map((g) => `${g.leader.name}（${REALMS[g.leader.realm]}）${g.members.length} 人${g.veins.length ? ' · ' + g.veins.join('、') : ''}`);
  return [`群体（观察识别）${groupList.length} 个${top.length ? '：' : ''}`, ...top.map((t) => '　' + t)];
}

function observeUI(ctrl) {
  const mk = (label, key) => {
    const b = document.createElement('button');
    b.textContent = label;
    b.className = view[key] ? 'on' : '';
    b.onclick = () => { view[key] = !view[key]; b.className = view[key] ? 'on' : ''; };
    ctrl.append(b);
  };
  mk('群体圈', 'groups');
  mk('师徒线', 'lines');
}

hooks.init.push(() => { groupList = []; groupOf.clear(); seenGroups.clear(); history.length = 0; selectedId = 0; renderInspect(); });
hooks.step.push(() => { if (world.tick % 12 === 0) { rebuildBuckets(); detectGroups(); recordHistory(); } });
hooks.draw.push(drawObserve);
hooks.stats.push(observeStats);
hooks.stats.push(() => { drawChart(); if (selectedId) renderInspect(); return []; });
hooks.ui.push(observeUI);
