// 丹房界面：药柜、丹炉、火力、实时炉况
const A = window.Alchemy;
const WXC = [[230, 211, 138], [111, 207, 127], [90, 169, 255], [255, 107, 90], [196, 154, 108]];
const col = (e, a = 1) => `rgba(${WXC[e].join(',')},${a})`;
const ui = { speed: 1, running: true, shenshi: 100, msg: '', msgT: 0 };
let f = null;
let actions = [];          // 本炉操作记录（丹方）
let replay = null;         // 正在重炼的丹方 { acts, i, name }
let hist = [];             // 曲线
let rateWin = [];          // 近 1 秒反应量，用于提示
const hooks = { pill: [], reset: [] };

function el(tag, props, ...children) {
  const e = document.createElement(tag);
  if (props) Object.assign(e, props);
  for (const c of children) if (c !== null && c !== undefined) e.append(c);
  return e;
}
function btn(text, onClick, cls) {
  const b = el('button', { textContent: text, className: cls || '' });
  b.onmousedown = (ev) => ev.preventDefault();
  b.onclick = onClick;
  return b;
}
function flash(text) { ui.msg = text; ui.msgT = 4; }

// ---------- 炉 ----------
function newBatch(keepReplay) {
  f = A.newFurnace({ shenshi: ui.shenshi });
  actions = [];
  hist = [];
  rateWin = [];
  if (!keepReplay) replay = null;
  fireSlider.value = 0;
  renderLog();
  for (const h of hooks.reset) h();
}
function record(type, v) {
  const t = +f.t.toFixed(2);
  const last = actions[actions.length - 1];
  if (type === 'fire' && last && last.type === 'fire' && t - last.t < 0.6) { last.v = v; last.t = t; }
  else actions.push({ t, type, v });
  renderLog();
}
function addHerbUI(id) {
  if (f.done || f.exploded) { flash('这一炉已结束，先点"新开一炉"'); return; }
  A.addHerb(f, id, 1);
  record('add', id);
}
function setFire(v) {
  f.fire = v;
  fireSlider.value = v;
  record('fire', v);
}
function doCondense() {
  const r = A.condense(f);
  if (!r.ok) { flash(r.reason); return; }
  record('condense');
  for (const h of hooks.pill) h(r.pill, actions.slice());
}

// ---------- 顶栏 ----------
const topBar = document.getElementById('top');
function buildTop() {
  topBar.innerHTML = '';
  const ss = el('input', { type: 'number', value: ui.shenshi, min: 20, max: 400, step: 10 });
  ss.onchange = () => { ui.shenshi = Math.max(20, +ss.value || 100); f.shenshi = ui.shenshi; ss.blur(); };
  const play = btn(ui.running ? '暂停' : '继续', () => { ui.running = !ui.running; buildTop(); });
  topBar.append(el('h2', { textContent: '丹房' }), '炼丹者神识 ', ss, play, '速度');
  for (const v of [1, 3, 10]) topBar.append(btn(`${v}×`, () => { ui.speed = v; buildTop(); }, ui.speed === v ? 'on' : ''));
  topBar.append(btn('新开一炉', () => newBatch()));
  topBar.append(el('span', { className: 'muted', textContent: '　只定草药与炉中规则，不定丹方。投什么、何时投、火候如何，决定炼出什么。' }));
}

// ---------- 药柜 ----------
const cabinet = document.getElementById('cabinet');
for (const H of A.HERBS) {
  const tot = H.q.reduce((s, x) => s + x, 0);
  const bars = el('div', { className: 'bars' });
  H.q.forEach((q, e) => { if (q > 0) bars.append(el('span', { title: `${A.WX5[e]} ${q}`, style: `width:${q * 6}px;background:${col(e)}` })); });
  bars.append(el('span', { title: `杂质 ${H.imp}`, style: `width:${H.imp * 6}px;background:#666` }));
  const elems = H.q.map((q, e) => (q ? `${A.WX5[e]}${q}` : '')).filter(Boolean).join(' ');
  const temp = H.temp > 0.45 ? '大热' : H.temp > 0.05 ? '温' : H.temp < -0.45 ? '大寒' : H.temp < -0.05 ? '凉' : '平';
  cabinet.append(el('div', { className: 'herb' },
    el('span', { className: 'nm', textContent: H.name }),
    btn('投药', () => addHerbUI(H.id)),
    bars,
    el('span', { className: 'props', textContent: `灵气 ${elems}　杂质 ${H.imp}　药性 ${temp}　化开 ${H.melt}°　焦糊 ${H.burn}°` }),
  ));
}

// ---------- 控制栏 ----------
const ctrl = document.getElementById('ctrl');
const fireSlider = el('input', { type: 'range', min: 0, max: 40, step: 1, value: 0 });
const fireLabel = el('span');
fireSlider.oninput = () => setFire(+fireSlider.value);
ctrl.append('火力', fireSlider, fireLabel,
  btn('文火 12', () => setFire(12)), btn('中火 20', () => setFire(20)), btn('武火 30', () => setFire(30)), btn('熄火', () => setFire(0)),
  btn('收　丹', doCondense, 'primary'));

// ---------- 绘制丹炉 ----------
const cv = document.getElementById('furnace');
const c = cv.getContext('2d');
const vis = [];   // 炉中灵气粒子（纯视觉）
const CX = 220, CY = 230, RX = 150, RY = 95;
function syncParticles() {
  const want = [];
  for (let e = 0; e < 5; e++) want.push(Math.min(160, Math.round(f.pool[e] * 1.6)));
  want.push(Math.min(120, Math.round(f.imp * 1.6))); // 杂质
  for (let k = 0; k < 6; k++) {
    let have = vis.filter((p) => p.k === k);
    while (have.length < want[k]) {
      const a = Math.random() * Math.PI * 2, r = Math.sqrt(Math.random());
      const p = { k, x: CX + Math.cos(a) * RX * 0.85 * r, y: CY + Math.sin(a) * RY * 0.8 * r, vx: 0, vy: 0 };
      vis.push(p); have.push(p);
    }
    for (let i = want[k]; i < have.length; i++) have[i].dead = true;
  }
  for (let i = vis.length - 1; i >= 0; i--) if (vis[i].dead) vis.splice(i, 1);
}

function drawFurnace() {
  c.clearRect(0, 0, cv.width, cv.height);
  // 火焰
  const flames = Math.round(f.fire * 1.2);
  for (let i = 0; i < flames; i++) {
    const x = CX - 110 + Math.random() * 220, h = 15 + Math.random() * (10 + f.fire * 1.5);
    c.fillStyle = `rgba(255, ${120 + Math.random() * 100}, 40, ${0.25 + Math.random() * 0.4})`;
    c.beginPath(); c.moveTo(x - 6, 395); c.quadraticCurveTo(x, 395 - h * 1.4, x + 6, 395); c.fill();
  }
  // 炉身
  const glow = Math.min(1, Math.max(0, (f.T - 100) / 800));
  c.fillStyle = `rgb(${60 + glow * 140}, ${50 + glow * 40}, ${45})`;
  c.beginPath(); c.ellipse(CX, CY + 20, RX + 18, RY + 60, 0, 0, Math.PI); c.fill();
  c.fillRect(CX - 120, CY + 130, 14, 50); c.fillRect(CX + 106, CY + 130, 14, 50); c.fillRect(CX - 7, CY + 150, 14, 40);
  c.fillStyle = '#14100c';
  c.beginPath(); c.ellipse(CX, CY, RX, RY, 0, 0, Math.PI * 2); c.fill();
  c.strokeStyle = `rgb(${120 + glow * 120}, ${100 + glow * 40}, 70)`;
  c.lineWidth = 6;
  c.beginPath(); c.ellipse(CX, CY, RX + 6, RY + 6, 0, 0, Math.PI * 2); c.stroke();
  c.lineWidth = 1;

  // 炉中灵气与杂质
  syncParticles();
  const agit = 0.3 + f.T / 300;
  for (const p of vis) {
    p.vx += (Math.random() - 0.5) * agit; p.vy += (Math.random() - 0.5) * agit;
    p.vx *= 0.9; p.vy *= 0.9;
    p.x += p.vx; p.y += p.vy;
    const dx = (p.x - CX) / (RX * 0.9), dy = (p.y - CY) / (RY * 0.85);
    if (dx * dx + dy * dy > 1) { p.x = CX + (p.x - CX) * 0.95; p.y = CY + (p.y - CY) * 0.95; p.vx *= -0.5; p.vy *= -0.5; }
    c.fillStyle = p.k < 5 ? col(p.k, 0.85) : 'rgba(110,105,100,0.7)';
    c.fillRect(p.x - 1.5, p.y - 1.5, p.k < 5 ? 3 : 2.5, p.k < 5 ? 3 : 2.5);
  }
  // 未化开的药
  c.font = '11px -apple-system, "PingFang SC", sans-serif';
  const shown = f.herbs.slice(0, 14);
  shown.forEach((h, i) => {
    const H = A.herbById[h.id];
    const x = CX - 135 + (i % 7) * 40, y = CY + 32 + Math.floor(i / 7) * 22;
    const main = H.q.indexOf(Math.max(...H.q));
    c.fillStyle = col(main, 0.25 + 0.6 * h.left);
    c.fillRect(x, y, 36, 16);
    c.fillStyle = '#0d0f14';
    c.fillText(`${H.name.slice(0, 2)}${Math.round(h.left * 100)}%`, x + 2, y + 12);
  });
  if (f.herbs.length > 14) { c.fillStyle = '#cfd6e4'; c.fillText(`…另有 ${f.herbs.length - 14} 份`, CX - 40, CY + 85); }

  // 反应提示
  c.font = '13px -apple-system, "PingFang SC", sans-serif';
  let ty = 26;
  const r = recentRates();
  for (let a = 0; a < 5; a++) {
    if (r.sheng[a] > 0.05) { c.fillStyle = col([2, 3, 1, 4, 0][a]); c.fillText(`${A.WX5[a]}生${A.WX5[[2, 3, 1, 4, 0][a]]}  转化 ${r.sheng[a].toFixed(1)}/秒`, 12, ty); ty += 18; }
  }
  for (let a = 0; a < 5; a++) {
    if (r.ke[a] > 0.05) { c.fillStyle = '#ff6b5a'; c.fillText(`${A.WX5[a]}克${A.WX5[[1, 4, 3, 0, 2][a]]}  湮灭放热 ${r.ke[a].toFixed(1)}/秒`, 12, ty); ty += 18; }
  }
  if (r.charred > 0.05) { c.fillStyle = '#c08040'; c.fillText(`药材焦糊！灵气化为杂质 ${r.charred.toFixed(1)}/秒`, 12, ty); ty += 18; }
  if (r.refined > 0.02) { c.fillStyle = '#c9ced8'; c.fillText(`淬炼中：杂质烧去 ${r.refined.toFixed(2)}/秒`, 12, ty); ty += 18; }
  if (f.overload) { c.fillStyle = '#ff6b6b'; c.fillText('神识超载，灵气外逸！', 12, ty); ty += 18; }

  drawThermo();

  if (f.exploded) {
    c.fillStyle = 'rgba(0,0,0,0.6)'; c.fillRect(0, 0, cv.width, cv.height);
    c.fillStyle = '#ff6b5a'; c.font = 'bold 40px -apple-system, "PingFang SC", sans-serif';
    c.fillText('炸　炉', CX - 60, CY);
    c.font = '14px -apple-system, "PingFang SC", sans-serif';
    c.fillText('炉温超过 900°，一炉心血化为乌有。点"新开一炉"重来。', CX - 175, CY + 34);
  } else if (f.done) {
    c.fillStyle = 'rgba(255, 220, 140, 0.9)'; c.font = 'bold 22px -apple-system, "PingFang SC", sans-serif';
    c.fillText('丹成', CX - 22, CY - 110);
  }
  if (ui.msgT > 0) {
    c.font = '13px -apple-system, "PingFang SC", sans-serif';
    const w = c.measureText(ui.msg).width + 16;
    c.fillStyle = 'rgba(40, 30, 10, 0.92)'; c.fillRect(CX - w / 2, 395, w, 26);
    c.fillStyle = '#ffd27a'; c.fillText(ui.msg, CX - w / 2 + 8, 413);
  }
}

function drawThermo() {
  const x = 430, y0 = 30, y1 = 400, W = 22;
  const Y = (T) => y1 - ((y1 - y0) * Math.min(1000, Math.max(0, T))) / 1000;
  c.fillStyle = '#1a1f2c'; c.fillRect(x, y0, W, y1 - y0);
  c.fillStyle = 'rgba(127, 209, 155, 0.18)'; c.fillRect(x - 4, Y(A.C.CONDENSE_TMAX), W + 8, Y(A.C.CONDENSE_TMIN) - Y(A.C.CONDENSE_TMAX));
  const g = c.createLinearGradient(0, y1, 0, y0);
  g.addColorStop(0, '#5ab4ff'); g.addColorStop(0.45, '#ffd25a'); g.addColorStop(0.9, '#ff5a3a');
  c.fillStyle = g; c.fillRect(x + 5, Y(f.T), W - 10, y1 - Y(f.T));
  c.font = '11px -apple-system, "PingFang SC", sans-serif';
  const mark = (T, text, color) => {
    c.strokeStyle = color; c.beginPath(); c.moveTo(x - 6, Y(T)); c.lineTo(x + W + 6, Y(T)); c.stroke();
    c.fillStyle = color; c.fillText(text, x + W + 8, Y(T) + 4);
  };
  mark(A.C.T_MAX, '900 炸炉', '#ff5a3a');
  mark(A.C.CONDENSE_TMAX, '600 收丹上限', '#7fd19b');
  mark(A.C.REFINE_T, '450 淬炼', '#c9ced8');
  mark(A.C.CONDENSE_TMIN, '200 收丹下限', '#7fd19b');
  // 炉中药材的化开温度
  const seen = new Set();
  for (const h of f.herbs) {
    if (seen.has(h.id)) continue;
    seen.add(h.id);
    const H = A.herbById[h.id];
    c.fillStyle = '#8a93a8';
    c.fillRect(x - 10, Y(H.melt) - 1, 6, 2);
    c.fillText(H.name.slice(0, 2) + '化', x - 40, Y(H.melt) + 4);
  }
  c.fillStyle = '#ffffff'; c.font = 'bold 14px sans-serif';
  c.fillText(`${Math.round(f.T)}°`, x - 6, y0 - 10);
}

// 近 1 秒的反应速率
function recentRates() {
  const now = rateWin[rateWin.length - 1], old = rateWin[0];
  const z = { sheng: [0, 0, 0, 0, 0], ke: [0, 0, 0, 0, 0], charred: 0, refined: 0 };
  if (!now || !old || now.t - old.t < 0.2) return z;
  const dt = now.t - old.t;
  for (let a = 0; a < 5; a++) { z.sheng[a] = (now.s.sheng[a] - old.s.sheng[a]) / dt; z.ke[a] = (now.s.ke[a] - old.s.ke[a]) / dt; }
  z.charred = (now.s.charred - old.s.charred) / dt;
  z.refined = (now.s.refined - old.s.refined) / dt;
  return z;
}

// ---------- 曲线 ----------
const chart = document.getElementById('chart');
function drawChart() {
  const g = chart.getContext('2d');
  const Wc = chart.width, Hc = chart.height;
  g.clearRect(0, 0, Wc, Hc);
  if (hist.length < 2) return;
  const t1 = hist[hist.length - 1].t, t0 = Math.max(0, t1 - 120);
  const X = (t) => 30 + ((Wc - 36) * (t - t0)) / Math.max(1, t1 - t0);
  let maxQ = 10;
  for (const h of hist) maxQ = Math.max(maxQ, h.q, h.imp);
  const line = (key, scale, color) => {
    g.strokeStyle = color; g.beginPath();
    let first = true;
    for (const h of hist) { if (h.t < t0) continue; const y = Hc - 10 - ((Hc - 20) * h[key]) / scale; if (first) { g.moveTo(X(h.t), y); first = false; } else g.lineTo(X(h.t), y); }
    g.stroke();
  };
  g.fillStyle = 'rgba(127, 209, 155, 0.08)';
  g.fillRect(30, Hc - 10 - ((Hc - 20) * 600) / 1000, Wc - 36, ((Hc - 20) * 400) / 1000);
  line('T', 1000, '#ff9f4a');
  line('q', maxQ, '#6fe0e8');
  line('imp', maxQ, '#8a8a8a');
  g.fillStyle = '#6f7890'; g.font = '11px sans-serif';
  g.fillText('炉温', 4, 14); g.fillStyle = '#ff9f4a'; g.fillRect(4, 18, 20, 2);
  g.fillStyle = '#6f7890'; g.fillText('灵气', 4, 34); g.fillStyle = '#6fe0e8'; g.fillRect(4, 38, 20, 2);
  g.fillStyle = '#6f7890'; g.fillText('杂质', 4, 54); g.fillStyle = '#8a8a8a'; g.fillRect(4, 58, 20, 2);
  g.fillStyle = '#6f7890'; g.fillText(`${t0.toFixed(0)}s`, 30, Hc - 1); g.fillText(`${t1.toFixed(0)}s`, Wc - 30, Hc - 1);
}

// ---------- 炉况与记录 ----------
const statusEl = document.getElementById('status');
function renderStatus() {
  statusEl.innerHTML = '';
  const steady = Math.round(A.C.AMBIENT + (f.fire * A.C.HEAT_GAIN) / A.C.HEAT_LOSS);
  const lines = [
    `炉温 ${Math.round(f.T)}°　火力 ${f.fire}（稳定约 ${steady}°）　已炼 ${f.t.toFixed(1)} 秒`,
    `炉中灵气：${f.pool.map((q, e) => `${A.WX5[e]} ${q.toFixed(1)}`).join('　')}`,
    `杂质 ${f.imp.toFixed(1)}　未化开的药 ${f.herbs.length} 份`,
    `神识负荷 ${Math.round(f.load)} / ${f.shenshi}${f.overload ? '（超载，灵气外逸）' : ''}`,
    `累计：相生 ${f.stats.sheng.reduce((s, x) => s + x, 0).toFixed(1)}　相克 ${f.stats.ke.reduce((s, x) => s + x, 0).toFixed(1)}　焦糊 ${f.stats.charred.toFixed(1)}　淬去杂质 ${f.stats.refined.toFixed(1)}　逸散 ${f.stats.leaked.toFixed(1)}`,
  ];
  if (replay) lines.push(`正在按丹方「${replay.name}」重炼…`);
  for (const l of lines) statusEl.append(el('div', { textContent: l }));
  fireLabel.textContent = ` ${f.fire}`;
}
const logEl = document.getElementById('log');
function actText(a) {
  if (a.type === 'add') return `投入 ${A.herbById[a.v].name}`;
  if (a.type === 'fire') return `火力调到 ${a.v}`;
  if (a.type === 'explode') return '炸炉';
  return '收丹';
}
function renderLog() {
  logEl.innerHTML = '';
  if (!actions.length) { logEl.append(el('span', { className: 'muted', textContent: '还没有操作' })); return; }
  for (const a of actions) logEl.append(el('div', { textContent: `${a.t.toFixed(1)} 秒　${actText(a)}` }));
  logEl.scrollTop = logEl.scrollHeight;
}

// ---------- 主循环 ----------
let last = performance.now(), frame = 0;
function loop(now) {
  const dtReal = Math.min(0.1, (now - last) / 1000);
  last = now;
  ui.msgT = Math.max(0, ui.msgT - dtReal);
  if (ui.running && !f.exploded && !f.done) {
    let left = dtReal * ui.speed;
    while (left > 1e-6) {
      const d = Math.min(0.05, left);
      // 重炼：按丹方时间点执行
      if (replay) {
        while (replay.i < replay.acts.length && replay.acts[replay.i].t <= f.t + 1e-6) {
          const a = replay.acts[replay.i++];
          if (a.type === 'add') addHerbUI(a.v);
          else if (a.type === 'fire') setFire(a.v);
          else if (a.type === 'condense') { doCondense(); replay = null; break; }
        }
        if (f.done) break;
      }
      A.step(f, d);
      left -= d;
      if (f.exploded) { record('explode'); flash('炸炉！'); break; }
    }
    rateWin.push({ t: f.t, s: JSON.parse(JSON.stringify(f.stats)) });
    while (rateWin.length > 2 && f.t - rateWin[0].t > 1) rateWin.shift();
    if (!hist.length || f.t - hist[hist.length - 1].t >= 0.25) hist.push({ t: f.t, T: f.T, q: A.poolTotal(f), imp: f.imp });
  }
  drawFurnace();
  if (++frame % 6 === 0) { renderStatus(); drawChart(); }
  requestAnimationFrame(loop);
}

buildTop();
newBatch();
renderStatus();
requestAnimationFrame(loop);
