// 功法沙盒 · 法宝：从炼器台的法宝库取出，放进世界运转
// 规则（与炼器台同一套）：
//   法宝是实体：可被右键抓取、可被功法作用、可撞木桩
//   法宝存灵：按 F 灌注（须右键抓住它），上限由材料与灵力属性决定，不同属性按五行汇合；几乎不外泄
//   纹路自动运转：消耗法宝自存的灵力，不占神识；"按键催动"须法宝在神识范围内
//     推力纹：沿器物自身方向施力　释放纹：把所存灵力凝成气团/剑气放出（属性随所存灵力）
//     触发：常驻 / 按键（T、Y、U）/ 定时 / 离手（未被右键抓住时）
const FABAO_KEY = 'fabao.v1';
const ART_KEYS = ['KeyT', 'KeyY', 'KeyU'];
const artifacts = [];
const EMIT_SPEED = 380;

function loadVault() {
  try { return JSON.parse(localStorage.getItem(FABAO_KEY)) || []; } catch (_) { return []; }
}

function takeOut(item) {
  if (artifacts.length >= ART_KEYS.length) return alert('最多同时取出 3 件');
  const g = item.geom;
  const b = new Body({
    name: item.name, x: player.x + 50 * player.facing, y: GROUND_Y - (g.shape === 'circle' ? g.radius : g.radius) - 1,
    mass: Math.max(0.5, item.mass), shape: g.shape, axis: g.axis || 'x', half: g.half || 0, radius: g.radius,
    drag: 0.0225 / Math.max(0.5, item.mass), angDrag: 1.5, restitution: 0.2, friction: item.shape === 'block' ? 0.9 : 0.5,
  });
  b.art = item;
  b.leak = 0.05;                     // 法宝存灵几乎不外泄
  b.keyCode = ART_KEYS.find((k) => !artifacts.some((a) => a.keyCode === k));
  b.timers = item.ins.map(() => 0);
  b.keyPrev = false;
  artifacts.push(b);
  objects.push(b);
  renderBag();
}

function putBack(b) {
  const i = artifacts.indexOf(b);
  if (i >= 0) artifacts.splice(i, 1);
  const j = objects.indexOf(b);
  if (j >= 0) objects.splice(j, 1);
  if (manual.held === b) manual.held = null;
  renderBag();
}

// 从法宝的存灵中支取，返回实际比例
function artSpend(b, amt) {
  if (amt <= 0) return 1;
  const take = Math.min(b.charge, amt);
  b.charge -= take;
  return take / amt;
}

function emitFrom(b, ins) {
  if (b.charge < 0.5 || b.chargeE === undefined) return;
  const it = b.art;
  const need = Forge.runCost(it, ins.amount);
  const ratio = artSpend(b, need);
  const amt = ins.amount * ratio;
  if (amt < 1) return;
  const wp = b.toWorld(ins.px, ins.py);
  const r = (ins.angle * Math.PI) / 180;
  const d = b.dirToWorld(Math.cos(r), -Math.sin(r));
  const blade = ins.eshape === 'blade';
  const c = new Body({
    name: blade ? '剑气' : '气团', x: wp.x, y: wp.y,
    vx: b.vx + d.x * EMIT_SPEED, vy: b.vy + d.y * EMIT_SPEED,
    mass: 1 + amt * 0.4, shape: blade ? 'segment' : 'circle', axis: 'x',
    half: blade ? 6 + amt * 0.6 : 0, radius: blade ? 2.5 : 3 + amt * 0.25,
    gravity: false, drag: 0.002, angDrag: 3, restitution: 0, friction: 0,
    construct: true, charge: amt, angle: Math.atan2(d.y, d.x),
  });
  c.amount0 = amt;
  c.e = b.chargeE;
  constructs.push(c);
  burst(wp.x, wp.y, 6);
}

worldHooks.push((dt) => {
  for (const b of artifacts) {
    const it = b.art;
    const held = mouse.rdown && manual.held === b;
    const linked = Math.hypot(b.x - player.x, b.y - player.y) <= SHENSHI_MAX;
    const keyNow = !!keys[b.keyCode] && linked;
    const keyEdge = keyNow && !b.keyPrev;
    b.keyPrev = keyNow;
    b.active = false;
    it.ins.forEach((ins, i) => {
      let on = false, pulse = false;
      if (ins.trigger === 'always') on = true;
      else if (ins.trigger === 'free') on = !held;
      else if (ins.trigger === 'key') { on = ins.kind === 'force' ? keyNow : keyEdge; }
      else if (ins.trigger === 'pulse') {
        b.timers[i] += dt;
        if (b.timers[i] >= ins.period) { b.timers[i] = 0; pulse = true; }
        on = ins.kind === 'force' ? b.timers[i] < 0.15 : pulse;
      }
      if (!on || b.charge <= 0.01) return;
      b.active = true;
      if (ins.kind === 'emit') { emitFrom(b, ins); return; }
      // 推力纹
      const ratio = artSpend(b, Forge.runCost(it, ins.flow * HOLD_COST) * dt);
      if (ratio <= 0) return;
      const wp = b.toWorld(ins.px, ins.py);
      const r = (ins.angle * Math.PI) / 180;
      const d = b.dirToWorld(Math.cos(r), -Math.sin(r));
      const F = ins.flow * FORCE_PER_FLOW * it.quality * ratio;
      b.applyForce(d.x * F, d.y * F, wp.x, wp.y, dt);
      spawnQiParticles(wp.x, wp.y, d.x, d.y, 1, b.chargeE);
    });
  }
});

// ---------- 绘制 ----------
function affColor(it, a = 0.9) {
  const e = it.aff.indexOf(Math.max(...it.aff));
  return it.aff[e] > 0.05 ? wxColor(e, a) : `rgba(190,195,205,${a})`;
}
drawHooks.push((c) => {
  for (const b of artifacts) {
    const it = b.art;
    c.save();
    c.translate(b.x, b.y);
    c.rotate(b.angle);
    if (b.charge > 0.5) { c.shadowColor = wxColor(b.chargeE ?? 0); c.shadowBlur = 6 + Math.min(20, b.charge * 0.5); }
    c.fillStyle = affColor(it);
    c.strokeStyle = 'rgba(240,240,250,0.8)';
    if (b.shape === 'circle') {
      c.beginPath(); c.arc(0, 0, b.radius, 0, Math.PI * 2); c.fill(); c.stroke();
      c.beginPath(); c.moveTo(-b.radius, 0); c.lineTo(b.radius, 0); c.moveTo(0, -b.radius); c.lineTo(0, b.radius); c.stroke(); // 看转动
    } else {
      c.fillRect(-b.half, -b.radius, b.half * 2, b.radius * 2);
      if (it.shape === 'rod') { c.beginPath(); c.moveTo(b.half, -b.radius); c.lineTo(b.half + 5, 0); c.lineTo(b.half, b.radius); c.fill(); }
    }
    // 纹路
    c.shadowBlur = 0;
    for (const ins of it.ins) {
      c.fillStyle = b.active ? '#ffd27a' : 'rgba(255,210,122,0.5)';
      c.fillRect(ins.px - 1.5, ins.py - 1.5, 3, 3);
    }
    c.restore();
    c.fillStyle = '#cfd6e4';
    c.font = '11px -apple-system, "PingFang SC", sans-serif';
    const k = b.keyCode.slice(3);
    c.fillText(`${it.name.replace('试炼·', '')}[${k}] ${b.charge > 0.5 ? WX[b.chargeE ?? 0] + b.charge.toFixed(0) : '无灵'}`, b.x - 30, b.y - (b.radius + (b.half ? 0 : 0)) - 12);
  }
});

// ---------- 法宝囊面板 ----------
const bagEl = document.getElementById('fabao');
function renderBag() {
  if (!bagEl) return;
  bagEl.innerHTML = '';
  const vault = loadVault();
  const head = document.createElement('div');
  head.className = 'bag-head';
  head.textContent = vault.length
    ? `法宝囊（来自炼器台，最多同时取出 3 件；右键抓住法宝 + F 灌注灵力；T/Y/U 催动）`
    : '法宝囊是空的：先去炼器台炼器（或在炼器台点"载入试炼法宝"）';
  bagEl.append(head);
  const link = document.createElement('a');
  link.href = 'forge.html'; link.textContent = '→ 去炼器台'; link.style.color = '#8fd3ff'; link.style.marginLeft = '8px';
  head.append(link);
  for (const item of vault) {
    const out = artifacts.find((a) => a.art.name === item.name && a.art.mass === item.mass);
    const b = document.createElement('button');
    b.textContent = out ? `收回「${item.name}」[${out.keyCode.slice(3)}]` : `取出「${item.name}」`;
    b.className = out ? 'on' : '';
    b.onmousedown = (ev) => ev.preventDefault();
    b.onclick = () => { if (out) putBack(out); else takeOut(item); };
    bagEl.append(b);
  }
}
renderBag();
window.addEventListener('focus', renderBag); // 从炼器台回来时刷新
