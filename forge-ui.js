// 炼器台界面
const FG = window.Forge;
const WXC = [[230, 211, 138], [111, 207, 127], [90, 169, 255], [255, 107, 90], [196, 154, 108]];
const col = (e, a = 1) => `rgba(${WXC[e].join(',')},${a})`;
const VAULT_KEY = 'fabao.v1';
const st = { parts: {}, shape: 'rod', ins: [], active: 0, shenshi: 100 };
let vault = (() => { try { return JSON.parse(localStorage.getItem(VAULT_KEY)) || []; } catch (_) { return []; } })();
const saveVault = () => localStorage.setItem(VAULT_KEY, JSON.stringify(vault));

function el(tag, props, ...children) {
  const e = document.createElement(tag);
  if (props) Object.assign(e, props);
  for (const c of children) if (c !== null && c !== undefined && c !== false) e.append(c);
  return e;
}
function btn(text, onClick, cls) {
  const b = el('button', { textContent: text, className: cls || '' });
  b.onmousedown = (ev) => ev.preventDefault();
  b.onclick = onClick;
  return b;
}
function sel(options, value, onChange) {
  const s = el('select');
  for (const [v, label] of options) s.append(el('option', { value: v, textContent: label, selected: String(v) === String(value) }));
  s.onchange = () => { onChange(s.value); s.blur(); };
  return s;
}
function num(value, min, max, step, onChange) {
  const i = el('input', { type: 'number', value, min, max, step });
  i.onchange = () => { onChange(Math.max(min, Math.min(max, parseFloat(i.value) || 0))); i.blur(); };
  return i;
}
const partsList = () => Object.entries(st.parts).filter(([, n]) => n > 0).map(([id, n]) => ({ id, n }));
const affText = (aff) => aff.map((a, e) => (a > 0.05 ? `${FG.WX5[e]}${a.toFixed(1)}` : '')).filter(Boolean).join(' ') || '无';

// ---------- 顶栏 ----------
const topbar = document.getElementById('topbar');
(function () {
  const ss = el('input', { type: 'number', value: st.shenshi, min: 10, max: 400, step: 10 });
  ss.onchange = () => { st.shenshi = Math.max(10, +ss.value || 100); ss.blur(); refresh(); };
  topbar.append(el('h2', { textContent: '炼器台' }), '炼器者神识 ', ss,
    el('span', { className: 'muted', textContent: '　只定材料属性与熔炼、存灵、烙印规则；不定任何法宝种类。器物能做什么，看你怎么选材、定形、刻纹。' }),
    el('a', { href: 'index.html', textContent: '→ 去功法沙盒试用法宝', style: 'color:#8fd3ff;margin-left:auto' }));
})();

// ---------- 材料库 ----------
const matsEl = document.getElementById('mats');
const countEls = {};
for (const m of FG.MATERIALS) {
  const cnt = el('span', { textContent: '0 份', style: 'min-width:36px;display:inline-block;text-align:center' });
  countEls[m.id] = cnt;
  const change = (d) => { st.parts[m.id] = Math.max(0, (st.parts[m.id] || 0) + d); cnt.textContent = `${st.parts[m.id]} 份`; refresh(); };
  matsEl.append(el('div', { className: 'mat' },
    el('div', { className: 'row1' }, el('b', { textContent: m.name }), el('span', null, btn('−', () => change(-1)), cnt, btn('+', () => change(1)))),
    el('div', { className: 'props', textContent: `密度 ${m.density}　灵容 ${m.cap}　灵导 ${m.conduct}　亲和 ${affText(m.aff)}　熔点 ${m.melt}°` })));
}
function syncCounts() { for (const m of FG.MATERIALS) countEls[m.id].textContent = `${st.parts[m.id] || 0} 份`; }

// ---------- 坩埚 ----------
const crucibleEl = document.getElementById('crucibleBody');
function renderCrucible(alloy) {
  crucibleEl.innerHTML = '';
  const parts = partsList();
  crucibleEl.append(el('div', { className: 'line', textContent: parts.length ? `坩埚：${parts.map((p) => `${FG.matById[p.id].name}×${p.n}`).join('　')}` : '坩埚是空的，从左边加材料' }));
  if (parts.length) {
    if (!alloy.ok) crucibleEl.append(el('div', { className: 'line bad', textContent: alloy.reason }));
    else {
      crucibleEl.append(el('div', { className: 'line', textContent: `合金：体积 ${alloy.vol}　质量 ${alloy.mass.toFixed(1)}　灵容 ${alloy.cap.toFixed(0)}　灵导 ${alloy.conduct.toFixed(2)}　亲和 ${affText(alloy.aff)}` }));
      for (const n of alloy.notes) crucibleEl.append(el('div', { className: 'line muted', textContent: '· ' + n }));
    }
  }
  crucibleEl.append(el('div', { className: 'line' }, '器形 ', sel(Object.entries(FG.SHAPES).map(([k, v]) => [k, v.name]), st.shape, (v) => { st.shape = v; refresh(); }),
    '　', btn('清空坩埚', () => { st.parts = {}; syncCounts(); refresh(); })));
}

// ---------- 器物图与刻纹 ----------
const cv = document.getElementById('diagram');
const cx2 = cv.getContext('2d');
const TRIG = [['key', '按键催动'], ['always', '常驻'], ['pulse', '定时'], ['free', '离手时']];
function currentGeom(alloy) {
  const vol = alloy && alloy.ok ? alloy.vol : Math.max(1, partsList().reduce((s, p) => s + p.n, 0)) || 2;
  return FG.SHAPES[st.shape].make(vol);
}
function extent(g) {
  return g.shape === 'circle' ? { x: g.radius, y: g.radius } : { x: g.half + g.radius, y: g.radius };
}
function frame(g) {
  const e = extent(g);
  const S = Math.min((cv.width - 60) / (2 * e.x), (cv.height - 50) / (2 * Math.max(e.y, 4)), 9);
  return { S, cx: cv.width / 2, cy: cv.height / 2 + 6 };
}
function clampPt(g, x, y) {
  if (g.shape === 'circle') {
    const d = Math.hypot(x, y);
    if (d > g.radius) { x *= g.radius / d; y *= g.radius / d; }
  } else {
    x = Math.max(-g.half - g.radius, Math.min(g.half + g.radius, x));
    y = Math.max(-g.radius, Math.min(g.radius, y));
  }
  return { x: Math.round(x * 10) / 10, y: Math.round(y * 10) / 10 };
}
function drawDiagram(alloy) {
  const g = currentGeom(alloy), { S, cx, cy } = frame(g);
  const c = cx2;
  c.clearRect(0, 0, cv.width, cv.height);
  const dom = alloy && alloy.ok ? alloy.aff.indexOf(Math.max(...alloy.aff)) : -1;
  const body = dom >= 0 && alloy.aff[dom] > 0.05 ? col(dom, 0.55) : 'rgba(180,185,195,0.55)';
  c.save(); c.translate(cx, cy); c.scale(S, S);
  c.fillStyle = body; c.strokeStyle = 'rgba(230,235,245,0.8)'; c.lineWidth = 1 / S;
  if (g.shape === 'circle') {
    c.beginPath(); c.arc(0, 0, g.radius, 0, Math.PI * 2); c.fill(); c.stroke();
    if (st.shape === 'block') { c.strokeRect(-g.radius * 0.6, -g.radius * 0.6, g.radius * 1.2, g.radius * 1.2); }
  } else {
    c.beginPath(); c.rect(-g.half, -g.radius, g.half * 2, g.radius * 2); c.fill(); c.stroke();
    if (st.shape === 'rod') { c.beginPath(); c.moveTo(g.half, -g.radius); c.lineTo(g.half + g.radius * 1.6, 0); c.lineTo(g.half, g.radius); c.fill(); }
  }
  c.restore();
  c.fillStyle = '#6f7890'; c.font = '12px -apple-system, "PingFang SC", sans-serif';
  c.fillText('前（局部 0°）→', cv.width - 110, cv.height - 8);
  c.fillText('点击器物设定当前纹路的位置', 8, 16);
  st.ins.forEach((ins, i) => {
    const x = cx + ins.px * S, y = cy + ins.py * S;
    const r = (ins.angle * Math.PI) / 180;
    const dx = Math.cos(r), dy = -Math.sin(r);
    const active = i === st.active;
    c.strokeStyle = c.fillStyle = active ? '#ffd27a' : ins.kind === 'force' ? '#82d2ff' : '#ff9f6b';
    c.lineWidth = 2;
    const len = 16 + (ins.kind === 'force' ? ins.flow : ins.amount) * 1.2;
    c.beginPath(); c.moveTo(x, y); c.lineTo(x + dx * len, y + dy * len); c.stroke();
    const a = Math.atan2(dy, dx), ex = x + dx * len, ey = y + dy * len;
    c.beginPath(); c.moveTo(ex, ey); c.lineTo(ex - 7 * Math.cos(a - 0.4), ey - 7 * Math.sin(a - 0.4)); c.lineTo(ex - 7 * Math.cos(a + 0.4), ey - 7 * Math.sin(a + 0.4)); c.fill();
    if (ins.kind === 'emit') { c.beginPath(); c.arc(x, y, 6, 0, Math.PI * 2); c.stroke(); }
    c.beginPath(); c.arc(x, y, 4, 0, Math.PI * 2); c.fill();
    c.fillStyle = '#e6e9f0'; c.fillText(`${i + 1}`, x - 3, y - 8);
    c.lineWidth = 1;
  });
}
cv.addEventListener('click', (ev) => {
  const alloy = FG.smelt(partsList());
  const g = currentGeom(alloy), { S, cx, cy } = frame(g);
  const r = cv.getBoundingClientRect();
  const mx = (ev.clientX - r.left) * (cv.width / r.width), my = (ev.clientY - r.top) * (cv.height / r.height);
  for (let i = 0; i < st.ins.length; i++) {
    if (i !== st.active && Math.hypot(cx + st.ins[i].px * S - mx, cy + st.ins[i].py * S - my) < 7) { st.active = i; refresh(); return; }
  }
  const ins = st.ins[st.active];
  if (!ins) return;
  const p = clampPt(g, (mx - cx) / S, (my - cy) / S);
  ins.px = p.x; ins.py = p.y;
  refresh();
});

const insEl = document.getElementById('insTable');
function renderIns() {
  insEl.innerHTML = '';
  const t = el('table');
  t.append(el('tr', null, ...['#', '纹路', '位置', '方向°', '强度/灵力', '凝形', '触发', '周期s', ''].map((h) => el('th', { textContent: h }))));
  st.ins.forEach((ins, i) => {
    const isF = ins.kind === 'force';
    t.append(el('tr', { className: i === st.active ? 'active' : '' },
      el('td', { textContent: String(i + 1) }),
      el('td', { textContent: isF ? '推力纹' : '释放纹' }),
      el('td', null, btn(`(${ins.px}, ${ins.py})`, () => { st.active = i; refresh(); })),
      el('td', null, num(ins.angle, -180, 180, 15, (v) => { ins.angle = v; refresh(); })),
      el('td', null, isF ? num(ins.flow, 1, 60, 1, (v) => { ins.flow = v; refresh(); }) : num(ins.amount, 1, 40, 1, (v) => { ins.amount = v; refresh(); })),
      el('td', null, isF ? '—' : sel([['ball', '气团'], ['blade', '剑气']], ins.eshape, (v) => { ins.eshape = v; refresh(); })),
      el('td', null, sel(TRIG, ins.trigger, (v) => { ins.trigger = v; refresh(); })),
      el('td', null, ins.trigger === 'pulse' ? num(ins.period, 0.2, 10, 0.1, (v) => { ins.period = v; refresh(); }) : '—'),
      el('td', null, btn('删', () => { st.ins.splice(i, 1); st.active = Math.max(0, st.active - 1); refresh(); })),
    ));
  });
  insEl.append(t, el('div', { style: 'margin-top:6px;display:flex;gap:6px' },
    btn('+ 推力纹', () => { st.ins.push({ kind: 'force', px: 0, py: 0, angle: 0, flow: 10, trigger: 'key', period: 1 }); st.active = st.ins.length - 1; refresh(); }),
    btn('+ 释放纹', () => { st.ins.push({ kind: 'emit', px: 0, py: 0, angle: 0, amount: 8, eshape: 'ball', trigger: 'key', period: 1 }); st.active = st.ins.length - 1; refresh(); }),
    el('span', { className: 'muted', textContent: '　推力纹：沿器物自身方向施力　释放纹：把器物所存灵力凝成气团/剑气放出（属性随所存灵力）' })));
}

// ---------- 预览与炼成 ----------
const previewEl = document.getElementById('preview');
let lastForge = null;
function renderPreview() {
  previewEl.innerHTML = '';
  const r = FG.forge({ parts: partsList(), shape: st.shape, ins: st.ins, shenshi: st.shenshi });
  lastForge = r;
  if (!r.ok) { previewEl.append(el('div', { className: 'bad line', textContent: r.reason })); return; }
  const it = r.item;
  const lines = [
    `${FG.SHAPES[it.shape].name}　质量 ${it.mass.toFixed(1)}　体积 ${it.vol}`,
    `灵导 ${it.conduct.toFixed(2)}（纹路运转损耗 ×${(1 / Math.sqrt(it.conduct)).toFixed(2)}）`,
  ];
  for (const l of lines) previewEl.append(el('div', { className: 'line', textContent: l }));
  previewEl.append(el('div', { className: 'line', textContent: '各属性灵力可存：' }));
  const mx = Math.max(...it.capByElem, 1);
  it.capByElem.forEach((c, e) => previewEl.append(el('div', { style: 'display:flex;align-items:center;gap:6px' },
    el('span', { textContent: FG.WX5[e], style: 'width:14px' }),
    el('div', { className: 'meter', style: 'flex:1' }, el('span', { style: `width:${(100 * c) / mx}%;background:${col(e)}` })),
    el('span', { textContent: c.toFixed(0), style: 'width:30px;text-align:right' }))));
  const ratio = it.complexity / it.maxComplexity;
  previewEl.append(el('div', { className: 'line', textContent: `纹路繁复度 ${it.complexity.toFixed(0)} / 器物可承受 ${it.maxComplexity.toFixed(0)}` }),
    el('div', { className: 'meter' }, el('span', { style: `width:${Math.min(100, ratio * 100)}%;background:${ratio > 0.85 ? '#ff9f6b' : '#7fd19b'}` })));
  if (it.ins.length) previewEl.append(el('div', { className: 'line', textContent: `刻纹耗神识 ${it.shenshiCost.toFixed(0)}（炼器者 ${st.shenshi}）　纹路品质 ${(it.quality * 100).toFixed(0)}%` }));
  const nm = el('input', { placeholder: '给这件器物起名', style: 'width:150px' });
  previewEl.append(el('div', { style: 'margin-top:8px;display:flex;gap:6px' }, nm, btn('炼　成', () => {
    const rr = FG.forge({ parts: partsList(), shape: st.shape, ins: JSON.parse(JSON.stringify(st.ins)), shenshi: st.shenshi, name: nm.value.trim() });
    if (!rr.ok) return alert(rr.reason);
    vault.push(rr.item); saveVault(); renderVault();
    nm.value = '';
  }, 'primary')));
}

// ---------- 法宝库 ----------
const vaultEl = document.getElementById('vault');
// 试炼法宝：原型测试用的设计（不是官方法宝，正式世界不提供）
const TRIAL_DESIGNS = [
  { name: '试炼·精钢自飞剑', parts: [{ id: 'jinggang', n: 2 }], shape: 'rod', ins: [{ kind: 'force', px: -15, py: 0, angle: 0, flow: 20, trigger: 'key', period: 1 }] },
  { name: '试炼·雷击木轻剑', parts: [{ id: 'leijimu', n: 2 }], shape: 'rod', ins: [{ kind: 'force', px: -15, py: 0, angle: 0, flow: 3, trigger: 'key', period: 1 }] },
  { name: '试炼·赤铜托举盘', parts: [{ id: 'chitong', n: 2 }], shape: 'disc', ins: [
    { kind: 'force', px: 0, py: 0, angle: 90, flow: 14, trigger: 'key', period: 1 }] },
  // 失败示范：推力纹刻在器物上，器物一转，"向上"的推力也跟着转，悬浮推力被转没了
  { name: '试炼·赤铜飞轮（失败示范）', parts: [{ id: 'chitong', n: 2 }], shape: 'disc', ins: [
    { kind: 'force', px: 0, py: 0, angle: 90, flow: 11, trigger: 'always', period: 1 },
    { kind: 'force', px: 9, py: 0, angle: 90, flow: 1.2, trigger: 'always', period: 1 },
    { kind: 'force', px: -9, py: 0, angle: -90, flow: 1.2, trigger: 'always', period: 1 }] },
  { name: '试炼·火晶剑气符', parts: [{ id: 'huojing', n: 1 }], shape: 'plate', ins: [{ kind: 'emit', px: 9, py: 0, angle: 0, amount: 12, eshape: 'blade', trigger: 'key', period: 1 }] },
  { name: '试炼·灵玉自鸣火炮（阵法雏形）', parts: [{ id: 'lingyu', n: 4 }], shape: 'block', ins: [{ kind: 'emit', px: 15, py: 0, angle: 0, amount: 8, eshape: 'ball', trigger: 'pulse', period: 1.2 }] },
];
function loadTrials() {
  for (const d of TRIAL_DESIGNS) {
    if (vault.some((v) => v.name === d.name)) continue;
    const r = FG.forge({ ...d, shenshi: 100 });
    if (r.ok) vault.push(r.item); else console.warn(d.name, r.reason);
  }
  saveVault(); renderVault();
}
function renderVault() {
  vaultEl.innerHTML = '';
  vaultEl.append(btn('载入试炼法宝（测试用）', loadTrials));
  if (!vault.length) vaultEl.append(el('div', { className: 'muted line', textContent: '还没有炼成的器物' }));
  const io = el('textarea', { rows: 2, placeholder: '传器：导出得到文本；或粘贴别人的器物文本后导入', style: 'width:100%;box-sizing:border-box;margin-top:6px' });
  vault.forEach((it, i) => {
    const trig = it.ins.map((x) => `${x.kind === 'force' ? '推' : '放'}·${TRIG.find(([k]) => k === x.trigger)[1]}`).join(' ');
    vaultEl.append(el('div', { className: 'line', style: 'margin-top:6px' },
      el('b', { textContent: it.name }), ' ',
      btn('载入编辑', () => {
        st.parts = Object.fromEntries(it.parts.map((p) => [p.id, p.n])); st.shape = it.shape; st.ins = JSON.parse(JSON.stringify(it.ins)); st.active = 0;
        syncCounts(); refresh();
      }),
      btn('导出', () => { io.value = JSON.stringify({ name: it.name, parts: it.parts, shape: it.shape, ins: it.ins }); io.select(); }),
      btn('删', () => { if (confirm(`销毁「${it.name}」？`)) { vault.splice(i, 1); saveVault(); renderVault(); } }),
      el('div', { className: 'muted', textContent: `${FG.SHAPES[it.shape].name} 质量${it.mass.toFixed(1)} 灵容${it.cap.toFixed(0)} 灵导${it.conduct.toFixed(2)} 品质${(it.quality * 100).toFixed(0)}%　纹路：${trig || '无'}` })));
  });
  vaultEl.append(io, btn('导入（按你的神识重新炼成）', () => {
    try {
      const d = JSON.parse(io.value);
      const r = FG.forge({ parts: d.parts, shape: d.shape, ins: d.ins || [], shenshi: st.shenshi, name: d.name });
      if (!r.ok) throw new Error(r.reason);
      vault.push(r.item); saveVault(); renderVault();
    } catch (err) { alert('导入失败：' + err.message); }
  }));
}

function refresh() {
  const alloy = FG.smelt(partsList());
  renderCrucible(alloy);
  drawDiagram(alloy);
  renderIns();
  renderPreview();
}
refresh();
renderVault();
