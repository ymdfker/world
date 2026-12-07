// 世界模拟 · 主循环、绘制、控制
const canvas = document.getElementById('map');
const ctx = canvas.getContext('2d');
canvas.width = GW * CELL;
canvas.height = GH * CELL;

const sim = { running: true, speed: 4 }; // speed = 每帧推进多少个月

// 各模块按需挂载（后续步骤加入）
const hooks = { init: [], step: [], draw: [], stats: [], ui: [] };

function resetWorld() {
  rng = mulberry32(params.seed);
  logEl.innerHTML = '';
  initField();
  for (const f of hooks.init) f();
  render();
}

function stepWorld() {
  world.tick++;
  fieldStep();
  for (const f of hooks.step) f();
}

// ---------- 绘制 ----------
const heat = document.createElement('canvas');
heat.width = GW; heat.height = GH;
const hctx = heat.getContext('2d');
const himg = hctx.createImageData(GW, GH);

function drawField() {
  const d = himg.data;
  for (let i = 0; i < GW * GH; i++) {
    let r = 0, g = 0, b = 0, tot = 0;
    for (let e = 0; e < 5; e++) {
      const v = world.field[e][i];
      tot += v;
      r += ELEM_RGB[e][0] * v; g += ELEM_RGB[e][1] * v; b += ELEM_RGB[e][2] * v;
    }
    const k = tot > 0 ? 1 / tot : 0;
    const bright = Math.min(1, Math.log1p(tot * 6) / Math.log1p(60)); // 对数亮度
    d[i * 4] = 14 + r * k * bright * 0.85;
    d[i * 4 + 1] = 16 + g * k * bright * 0.85;
    d[i * 4 + 2] = 22 + b * k * bright * 0.85;
    d[i * 4 + 3] = 255;
  }
  hctx.putImageData(himg, 0, 0);
  ctx.imageSmoothingEnabled = true;
  ctx.drawImage(heat, 0, 0, canvas.width, canvas.height);
}

function drawLandmarks() {
  ctx.font = '11px -apple-system, "PingFang SC", sans-serif';
  for (const v of world.veins) {
    const [r, g, b] = ELEM_RGB[v.e];
    ctx.strokeStyle = `rgb(${r},${g},${b})`;
    ctx.lineWidth = 1.5;
    ctx.beginPath();
    ctx.arc((v.x + 0.5) * CELL, (v.y + 0.5) * CELL, 6, 0, Math.PI * 2);
    ctx.stroke();
    ctx.fillStyle = 'rgba(230,235,245,0.75)';
    ctx.fillText(`${ELEMENTS[v.e]}脉`, (v.x + 0.5) * CELL + 8, (v.y + 0.5) * CELL - 6);
  }
  ctx.lineWidth = 1;
  for (const t of world.towns) {
    ctx.fillStyle = '#cfc4a8';
    ctx.fillRect(t.x * CELL - 4, t.y * CELL - 4, 8, 8);
    ctx.fillStyle = 'rgba(230,235,245,0.75)';
    ctx.fillText(t.name, t.x * CELL + 7, t.y * CELL + 4);
  }
}

function render() {
  drawField();
  drawLandmarks();
  for (const f of hooks.draw) f(ctx);
  ctx.fillStyle = 'rgba(13,15,20,0.7)';
  ctx.fillRect(0, 0, 150, 22);
  ctx.fillStyle = '#e6e9f0';
  ctx.font = '13px -apple-system, "PingFang SC", sans-serif';
  ctx.fillText(`修仙历 ${Math.floor(world.tick / 12)} 年 ${world.tick % 12 + 1} 月`, 8, 16);
}

// ---------- 大事记 ----------
const logEl = document.getElementById('log');
function logEvent(text, agent, important) {
  const d = document.createElement('div');
  const y = document.createElement('span');
  y.className = 'y';
  y.textContent = `${Math.floor(world.tick / 12)}年`;
  d.append(y, text);
  if (important) d.style.color = '#ffd27a';
  if (agent) { d.style.cursor = 'pointer'; d.onclick = () => { selectAgent(agent.id); }; }
  logEl.prepend(d);
  while (logEl.childElementCount > 300) logEl.lastChild.remove();
}
function selectAgent(id) { if (typeof selectedId !== 'undefined') selectedId = id; }

// ---------- 统计面板 ----------
const statsEl = document.getElementById('stats');
function renderStats() {
  let tot = 0;
  for (let e = 0; e < 5; e++) for (const v of world.field[e]) tot += v;
  const lines = [`天地灵气总量：${Math.round(tot)}　灵脉 ${world.veins.length} 条`];
  for (const f of hooks.stats) lines.push(...f());
  statsEl.innerHTML = '';
  for (const l of lines) { const d = document.createElement('div'); d.textContent = l; statsEl.append(d); }
}

// ---------- 控制栏 ----------
const controls = document.getElementById('controls');
function buildControls() {
  controls.innerHTML = '';
  const play = document.createElement('button');
  const syncPlay = () => { play.textContent = sim.running ? '暂停' : '继续'; };
  play.onclick = () => { sim.running = !sim.running; syncPlay(); };
  syncPlay();
  controls.append(play);

  controls.append('速度');
  for (const [label, v] of [['1月/帧', 1], ['4月/帧', 4], ['1年/帧', 12], ['5年/帧', 60]]) {
    const b = document.createElement('button');
    b.textContent = label;
    b.className = sim.speed === v ? 'on' : '';
    b.onclick = () => { sim.speed = v; buildControls(); };
    controls.append(b);
  }

  const mk = (label, key, step) => {
    const i = document.createElement('input');
    i.type = 'number'; i.value = params[key]; i.step = step;
    i.onchange = () => { params[key] = parseFloat(i.value); };
    controls.append(label, i);
  };
  mk('种子', 'seed', 1);
  mk('灵脉数', 'veins', 1);
  mk('灵脉产出', 'veinOutput', 0.5);
  mk('人口', 'targetPop', 10);
  mk('好斗', 'aggression', 0.1);
  const reset = document.createElement('button');
  reset.textContent = '按参数重开世界';
  reset.onclick = () => { resetWorld(); };
  controls.append(reset);
  for (const f of hooks.ui) f(controls);
}

// ---------- 主循环 ----------
let frame = 0;
function loop() {
  if (sim.running) {
    for (let i = 0; i < sim.speed; i++) { if (!sim.running) break; stepWorld(); }
  }
  render();
  if (++frame % 10 === 0) renderStats();
  requestAnimationFrame(loop);
}

window.addEventListener('load', () => {
  if (window.PLAY_MODE) sim.running = false; // 游玩模式：时间由玩家推进
  buildControls();
  resetWorld();
  renderStats();
  requestAnimationFrame(loop);
});
