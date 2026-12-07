// 灵力沙盒 原型
// 基本规则：
//   1. 灵力炼化后可被神识操控，对任意物体的任意一点施力（力同时产生平移和转动）
//   2. 施力消耗灵力；顺着力的方向运动越快，消耗越大
//   3. 神识带宽有限：同时操控的总负荷有上限；操控外物随距离衰减，超出范围失去联系
//   4. 灵力互斥：附着灵力与护体灵气相遇时 1:1 抵消
//   5. 灵力可在体外凝聚成形（凝形），脱离神识维持后逐渐逸散
const canvas = document.getElementById('c');
const ctx = canvas.getContext('2d');
const W = (canvas.width = 1200);
const H = (canvas.height = 600);

const GROUND_Y = 520;
const CEIL_Y = 40;
const G = 1800; // 重力加速度 px/s^2
const DT = 1 / 60;

// ---------- 调试开关 ----------
const debug = { infiniteQi: true, infiniteShenshi: false };

// ---------- 规则常量 ----------
const BODY_MASS = 60;
const FORCE_PER_FLOW = 60 * BODY_MASS; // 1 灵力/秒 的力；对人体约 60 px/s^2，30 灵力/秒 ≈ 抵消重力
const HOLD_COST = 0.02;                // 施力消耗：每 1 灵力/秒的施力每秒消耗 0.02
const WORK_REF_SPEED = 300;            // 作用点顺着力方向每多 300 px/s，消耗翻一倍
const REGEN = 4;                       // 平时炼化天地灵气 灵力/秒
const REGEN_MEDITATE = 15;             // 静止站立（打坐）灵力/秒
const SHENSHI_CAP = 60;                // 神识容量
const SHENSHI_R = 200;                 // 距离衰减参考：每远 200px，负荷 +100%、出力打对折
const SHENSHI_MAX = 650;               // 神识最远可及
const CONSTRUCT_HOLD_LOAD = 0.3;       // 维持凝形：每点灵力占用的神识
const CONSTRUCT_DECAY_HELD = 0.01;     // 凝形被神识维持时每秒逸散比例
const CONSTRUCT_DECAY_FREE = 0.35;     // 凝形脱离维持后每秒逸散比例
const CHARGE_MAX = 30, CHARGE_RATE = 12, CHARGE_LEAK = 1.5; // 外物附灵
const KINETIC_K = 1 / 200000;          // 动能 → 冲击伤害
const MIN_IMPACT_SPEED = 180;

// 凡人肌肉
const WALK_SPEED = 200, WALK_ACCEL = 1500, JUMP_V = 560, AIR_CONTROL = 0.25, GROUND_FRICTION = 900;

// ---------- 刚体 ----------
// 局部坐标：原点在物体质心，x 向"前"，y 向下。mirror=-1 时左右镜像（人转身）
class Body {
  constructor(o) {
    Object.assign(this, {
      name: '', x: 0, y: 0, vx: 0, vy: 0, angle: 0, omega: 0,
      mass: 1, shape: 'circle', axis: 'x', half: 0, radius: 5,
      gravity: true, drag: 0.0006, angDrag: 1.5, restitution: 0.2, friction: 0.6,
      mirror: 1, charge: 0, onGround: false, construct: false, dead: false,
      held: false, hitCd: 0, life: 0, px: 0, py: 0,
    }, o);
    this.inertia = this.shape === 'segment'
      ? (this.mass * (2 * this.half) ** 2) / 12 + 0.5 * this.mass * this.radius ** 2
      : 0.5 * this.mass * this.radius ** 2;
    this.home = { x: this.x, y: this.y, angle: this.angle };
  }
  toWorld(lx, ly) {
    lx *= this.mirror;
    const c = Math.cos(this.angle), s = Math.sin(this.angle);
    return { x: this.x + lx * c - ly * s, y: this.y + lx * s + ly * c };
  }
  toLocal(wx, wy) {
    const dx = wx - this.x, dy = wy - this.y;
    const c = Math.cos(-this.angle), s = Math.sin(-this.angle);
    return { x: (dx * c - dy * s) * this.mirror, y: dx * s + dy * c };
  }
  dirToWorld(dx, dy) {
    dx *= this.mirror;
    const c = Math.cos(this.angle), s = Math.sin(this.angle);
    return { x: dx * c - dy * s, y: dx * s + dy * c };
  }
  pointVel(px, py) {
    const rx = px - this.x, ry = py - this.y;
    return { x: this.vx - this.omega * ry, y: this.vy + this.omega * rx };
  }
  applyForce(fx, fy, px, py, dt) {
    this.vx += (fx / this.mass) * dt;
    this.vy += (fy / this.mass) * dt;
    const rx = px - this.x, ry = py - this.y;
    this.omega += ((rx * fy - ry * fx) / this.inertia) * dt;
  }
  ends() {
    if (this.shape === 'circle') return [{ x: this.x, y: this.y }];
    return this.axis === 'y'
      ? [this.toWorld(0, -this.half), this.toWorld(0, this.half)]
      : [this.toWorld(-this.half, 0), this.toWorld(this.half, 0)];
  }
  samples() {
    if (this.shape === 'circle') return [{ x: this.x, y: this.y }];
    const [a, b] = this.ends();
    return [a, { x: this.x, y: this.y }, b];
  }
  // 把局部点限制在物体范围内
  clampLocal(lx, ly) {
    if (this.shape === 'circle') {
      const d = Math.hypot(lx, ly);
      if (d > this.radius) { lx *= this.radius / d; ly *= this.radius / d; }
      return { x: lx, y: ly };
    }
    const r = this.radius;
    if (this.axis === 'y') {
      return { x: Math.max(-r, Math.min(r, lx)), y: Math.max(-this.half - r, Math.min(this.half + r, ly)) };
    }
    return { x: Math.max(-this.half - r, Math.min(this.half + r, lx)), y: Math.max(-r, Math.min(r, ly)) };
  }
}

// ---------- 世界中的物体 ----------
const player = new Body({
  name: '自身', x: 200, y: GROUND_Y - 34, mass: BODY_MASS,
  shape: 'segment', axis: 'y', half: 26, radius: 8,
  restitution: 0, friction: 0, angDrag: 1,
});
Object.assign(player, { facing: 1, spent: 0, flow: 40, costRate: 0, casting: false, pool: [0, 0, 0, 0, 0], curE: -1 });
function resetPools() { for (let e = 0; e < 5; e++) player.pool[e] = poolMax(e); }
function curElem() { return hasElem(resolveElem(player.curE)) ? resolveElem(player.curE) : domElem(); }
// 从某属性灵力池支取，返回实际支取比例
function spendQi(e, amt) {
  if (amt <= 0) return 1;
  if (debug.infiniteQi) { player.spent += amt; return 1; }
  const take = Math.min(player.pool[e], amt);
  player.pool[e] -= take;
  player.spent += take;
  return take / amt;
}
resetPools();

const sword = new Body({
  name: '剑', x: 420, y: GROUND_Y - 2, mass: 15,
  shape: 'segment', axis: 'x', half: 17, radius: 2,
  drag: 0.0015, angDrag: 3, restitution: 0.2, friction: 0.5,
});
const stoneA = new Body({ name: '小石块', x: 560, y: GROUND_Y - 10, mass: 20, radius: 10, drag: 0.001, restitution: 0.25 });
const stoneB = new Body({ name: '大石块', x: 690, y: GROUND_Y - 22, mass: 150, radius: 22, drag: 0.001, restitution: 0.1 });
const objects = [sword, stoneA, stoneB];
// 其他模块（如法宝）挂入的每帧逻辑与绘制
const worldHooks = [];
const drawHooks = [];
// 外物存灵上限：法宝按器物属性，其余为固定值
const chargeCap = (b, e) => (b.art ? b.art.capByElem[e] : CHARGE_MAX);
let constructs = [];
const NAMED_TARGETS = { self: player, sword, stoneA, stoneB };

const dummy = {
  x: 980, y: GROUND_Y, w: 28, h: 72,
  hp: 100, hpMax: 100, shield: 40, shieldMax: 40, shieldRegen: 4, flash: 0, shieldE: 1, // 护体属性（G 切换）
};

function resetWorld() {
  for (const b of [player, ...objects]) {
    Object.assign(b, { x: b.home.x, y: b.home.y, angle: b.home.angle, vx: 0, vy: 0, omega: 0, charge: 0 });
  }
  player.facing = 1; player.mirror = 1;
  resetPools(); player.spent = 0;
  constructs = [];
  dummy.hp = dummy.hpMax; dummy.shield = dummy.shieldMax;
}

// ---------- 输入 ----------
const keys = {};
const mouse = { x: 0, y: 0, down: false, rdown: false };
const manual = { objFlow: 25, held: null, lx: 0, ly: 0 }; // 右键御物：抓住的物体与抓点

addEventListener('keydown', (e) => {
  if (e.target.closest && e.target.closest('input, select, textarea')) return;
  keys[e.code] = true;
  if (e.code === 'Space') e.preventDefault();
  if (e.code === 'KeyR') resetWorld();
  if (e.code === 'KeyQ') {
    let n = curElem();
    for (let i = 0; i < 5; i++) { n = (n + 1) % 5; if (hasElem(n)) break; }
    player.curE = n;
  }
  if (e.code === 'KeyG') { dummy.shieldE = (dummy.shieldE + 1) % 5; }
  const k = gongfaKey(e.code);
  if (k && !e.repeat) for (const g of library) if (g.key === k) startCast(g);
});
addEventListener('keyup', (e) => {
  keys[e.code] = false;
  const k = gongfaKey(e.code);
  if (k) for (const [g, s] of castState) if (g.key === k) s.held = false;
});
canvas.addEventListener('mousemove', (e) => {
  const r = canvas.getBoundingClientRect();
  mouse.x = (e.clientX - r.left) * (W / r.width);
  mouse.y = (e.clientY - r.top) * (H / r.height);
});
canvas.addEventListener('mousedown', (e) => {
  if (document.activeElement && document.activeElement !== document.body) document.activeElement.blur();
  if (e.button === 0) mouse.down = true;
  if (e.button === 2) {
    mouse.rdown = true;
    // 抓住鼠标处的物体（抓点就是灵力作用点）；附近没有就抓剑的中心
    const picked = pickObjectAt(mouse.x, mouse.y, 120);
    if (picked) {
      const loc = picked.toLocal(mouse.x, mouse.y);
      const l = picked.clampLocal(loc.x, loc.y);
      manual.held = picked; manual.lx = l.x; manual.ly = l.y;
    } else {
      manual.held = sword; manual.lx = 0; manual.ly = 0;
    }
  }
});
addEventListener('mouseup', (e) => {
  if (e.button === 0) mouse.down = false;
  if (e.button === 2) { mouse.rdown = false; manual.held = null; }
});
canvas.addEventListener('contextmenu', (e) => e.preventDefault());
canvas.addEventListener('wheel', (e) => {
  e.preventDefault();
  const d = -Math.sign(e.deltaY) * 5;
  if (e.shiftKey) manual.objFlow = Math.max(5, Math.min(100, manual.objFlow + d));
  else player.flow = Math.max(5, Math.min(120, player.flow + d));
}, { passive: false });

// 可绑定功法的按键：数字 1–0 与 Z X C V B
function gongfaKey(code) {
  if (code.startsWith('Digit')) return code.slice(5);
  if (['KeyZ', 'KeyX', 'KeyC', 'KeyV', 'KeyB'].includes(code)) return code.slice(3);
  return null;
}

// 鼠标附近最近的外物（不含自身）
function pickObjectAt(x, y, maxDist) {
  let best = null, bd = maxDist;
  for (const b of [...objects, ...constructs]) {
    let d;
    if (b.shape === 'circle') d = Math.max(0, Math.hypot(b.x - x, b.y - y) - b.radius);
    else {
      const l = b.toLocal(x, y);
      const c = b.clampLocal(l.x, l.y);
      d = Math.hypot(l.x - c.x, l.y - c.y);
    }
    if (d < bd) { bd = d; best = b; }
  }
  return best;
}

// ---------- 功法运行 ----------
const castState = new Map(); // 功法 → 本次施展的状态
function startCast(g) {
  castState.set(g, {
    held: true, t: 0, running: true,
    constructs: new Map(),
    mouseObj: pickObjectAt(mouse.x, mouse.y, 150),
  });
}

function spawnConstruct(L) {
  const e = resolveElem(L.elem);
  if (!hasElem(e)) return null; // 没有该属性灵根，凝不出该属性灵力
  let amt = Math.max(1, L.amount || 10);
  amt *= spendQi(e, amt);
  if (amt < 1) return null;
  const pos = player.toWorld(L.ox || 0, L.oy || 0);
  const blade = L.shape === 'blade';
  const c = new Body({
    name: blade ? '剑气' : '气团', x: pos.x, y: pos.y, vx: player.vx, vy: player.vy,
    mass: 1 + amt * 0.4, shape: blade ? 'segment' : 'circle', axis: 'x',
    half: blade ? 6 + amt * 0.6 : 0, radius: blade ? 2.5 : 3 + amt * 0.25,
    gravity: false, drag: 0.002, angDrag: 3, restitution: 0, friction: 0,
    construct: true, charge: amt, angle: player.facing > 0 ? 0 : Math.PI,
  });
  c.amount0 = amt;
  c.e = e;
  constructs.push(c);
  return c;
}

function collectGongfaIntents(dt, out) {
  for (const [g, s] of castState) {
    if (!s.running) { castState.delete(g); continue; }
    s.t += dt;
    let maxEnd = 0;
    g.layers.forEach((L, i) => {
      const timed = L.duration > 0;
      const end = timed ? L.delay + L.duration : Infinity;
      if (timed) maxEnd = Math.max(maxEnd, end);
      const inWindow = s.t >= L.delay && s.t < end && (timed || s.held);
      if (!inWindow) return;
      if (L.trigger === 'ground' && !player.onGround) return;
      if (L.trigger === 'air' && player.onGround) return;
      let body, lx = L.px || 0, ly = L.py || 0;
      if (L.target === 'construct') {
        if (L.ref > 0) {
          body = s.constructs.get(L.ref - 1); // 操控第 ref 层凝出的凝形
        } else {
          body = s.constructs.get(i);
          if (!body) {
            body = spawnConstruct(L);
            if (!body) return;
            s.constructs.set(i, body);
          }
        }
        while (body && body.dead && body.mergedInto) body = body.mergedInto;
        if (!body || body.dead) return;
        lx = 0; ly = 0;
      } else if (L.target === 'mouseObj') {
        body = s.mouseObj;
        if (!body || body.dead) return;
        lx = 0; ly = 0;
      } else {
        body = NAMED_TARGETS[L.target];
        if (!body) return;
      }
      const e = resolveElem(L.elem);
      if (!hasElem(e)) return;
      out.push({ body, lx, ly, dirMode: L.dirMode, angle: L.angle, flow: L.flow, e });
    });
    if (!s.held && s.t >= maxEnd) s.running = false;
  }
}

function resolveDir(it, wp) {
  let x, y;
  const rad = ((it.angle || 0) * Math.PI) / 180;
  switch (it.dirMode) {
    case 'mouse': x = mouse.x - wp.x; y = mouse.y - wp.y; break;
    case 'facing': x = Math.cos(rad) * player.facing; y = -Math.sin(rad); break;
    case 'local': { const d = it.body.dirToWorld(Math.cos(rad), -Math.sin(rad)); x = d.x; y = d.y; break; }
    case 'toSelf':
      if (it.body === player) return null;
      x = player.x - wp.x; y = player.y - wp.y; break;
    case 'around': // 绕自己旋转（切向，顺时针）
      if (it.body === player) return null;
      x = -(player.y - wp.y); y = player.x - wp.x; break;
    default: return null;
  }
  const len = Math.hypot(x, y);
  if (len < 1e-6) return null;
  return { x: x / len, y: y / len };
}

// ---------- 特效 ----------
const particles = [];
function spawnQiParticles(x, y, dx, dy, n, e) {
  for (let i = 0; i < n; i++) {
    const s = 60 + Math.random() * 140;
    particles.push({ e,
      x: x + (Math.random() - 0.5) * 6, y: y + (Math.random() - 0.5) * 6,
      vx: -dx * s + (Math.random() - 0.5) * 40, vy: -dy * s + (Math.random() - 0.5) * 40,
      life: 0.3 + Math.random() * 0.25,
    });
  }
}
function burst(x, y, n = 14) {
  for (let i = 0; i < n; i++) {
    const a = Math.random() * Math.PI * 2, s = 60 + Math.random() * 160;
    particles.push({ x, y, vx: Math.cos(a) * s, vy: Math.sin(a) * s, life: 0.3 + Math.random() * 0.3 });
  }
}
const floatTexts = [];
function floatText(x, y, text, color) { floatTexts.push({ x, y, text, color, life: 1.2 }); }
const castMarks = [];

// ---------- 撞击结算：五行相遇（护体 vs 附着灵力）→ 护体吸收动能 → 剩余伤及本体 ----------
const REL_TEXT = {
  same: (a, b, x) => `互斥抵消 ${x}`,
  ke: (a, b, x) => `${WX[a]}克${WX[b]}，破盾 ${x}`,
  beike: (a, b, x) => `${WX[b]}克${WX[a]}，攻势被化去 ${x}`,
  sheng: (a, b, x) => `${WX[a]}生${WX[b]}，反哺护体 +${x}`,
  beisheng: (a, b, x) => `${WX[b]}生${WX[a]}，吞噬护体 +${x}`,
};
function resolveImpact(mass, speed, charge, chargeE, atX, atY) {
  const d = dummy;
  let kinetic = speed >= MIN_IMPACT_SPEED ? 0.5 * mass * speed * speed * KINETIC_K : 0;
  let y = atY;
  if (charge > 0.05 && d.shield > 0.05) {
    const r = wxClash(chargeE, charge, d.shieldE, d.shield);
    charge = r.q1;
    d.shield = Math.min(d.shieldMax * 3, r.q2);
    const col = r.rel === 'sheng' || r.rel === 'beike' ? '#ff9f6b' : wxColor(chargeE);
    floatText(atX, y, REL_TEXT[r.rel](chargeE, d.shieldE, r.amt.toFixed(1)), col); y -= 16;
  }
  const absorb = Math.min(d.shield, kinetic);
  if (absorb > 0.05) {
    d.shield -= absorb; kinetic -= absorb;
    floatText(atX, y, `护体吸收冲击 ${absorb.toFixed(1)}`, '#5ab4ff'); y -= 16;
  }
  const dmg = kinetic + charge * 0.8;
  if (dmg > 0.05) {
    d.hp = Math.max(0, d.hp - dmg);
    floatText(atX, y, `伤害 ${dmg.toFixed(1)}`, '#ff6b6b');
  }
  d.flash = 0.15;
}

function hitsDummy(b) {
  const d = dummy;
  if (d.hp <= 0) return false;
  const l = d.x - d.w / 2 - b.radius, r = d.x + d.w / 2 + b.radius, t = d.y - d.h - b.radius, bt = d.y;
  const mvx = b.x - b.px, mvy = b.y - b.py;
  const steps = Math.max(1, Math.ceil(Math.hypot(mvx, mvy) / 8));
  for (const s of b.samples()) {
    for (let k = 0; k <= steps; k++) {
      const f = k / steps;
      const x = s.x - mvx * (1 - f), y = s.y - mvy * (1 - f);
      if (x > l && x < r && y > t && y < bt) return true;
    }
  }
  return false;
}

// ---------- 物理 ----------
function normAngle(a) {
  while (a > Math.PI) a -= 2 * Math.PI;
  while (a < -Math.PI) a += 2 * Math.PI;
  return a;
}

function collideWorld(b) {
  b.onGround = false;
  for (let pass = 0; pass < 2; pass++) {
    const ends = b.ends();
    let worst = null, pen = -Infinity;
    for (const p of ends) {
      const d = p.y + b.radius - GROUND_Y;
      if (d > pen) { pen = d; worst = p; }
    }
    if (pen > -1.5) b.onGround = true;
    if (pen <= 0) break;
    if (b.construct) { b.dead = true; burst(b.x, b.y); return; }
    b.y -= pen;
    worst.y -= pen;
    const rx = worst.x - b.x, ry = worst.y - b.y;
    const vc = b.pointVel(worst.x, worst.y);
    if (vc.y > 0) {
      const kN = 1 / b.mass + (rx * rx) / b.inertia;
      const jn = (-(1 + b.restitution) * vc.y) / kN;
      b.vy += jn / b.mass;
      b.omega += (rx * jn) / b.inertia;
      if (b.friction > 0) {
        const vc2 = b.pointVel(worst.x, worst.y);
        const kT = 1 / b.mass + (ry * ry) / b.inertia;
        const maxF = b.friction * Math.abs(jn);
        const jt = Math.max(-maxF, Math.min(maxF, -vc2.x / kT));
        b.vx += jt / b.mass;
        b.omega -= (ry * jt) / b.inertia;
      }
    }
  }
  // 墙与天花板
  for (const p of b.ends()) {
    if (p.x - b.radius < 0) {
      if (b.construct) { b.dead = true; return; }
      b.x += b.radius - p.x; b.vx = Math.abs(b.vx) * 0.3;
    } else if (p.x + b.radius > W) {
      if (b.construct) { b.dead = true; return; }
      b.x -= p.x + b.radius - W; b.vx = -Math.abs(b.vx) * 0.3;
    }
    if (p.y - b.radius < CEIL_Y) {
      if (b.construct) { b.dead = true; return; }
      b.y += CEIL_Y - (p.y - b.radius); if (b.vy < 0) b.vy = 0;
    }
  }
}

function integrate(b, dt) {
  b.px = b.x; b.py = b.y;
  if (b.gravity) b.vy += G * dt;
  const sp = Math.hypot(b.vx, b.vy);
  if (sp > 0) {
    const d = Math.min(sp, b.drag * sp * sp * dt);
    b.vx -= (b.vx / sp) * d;
    b.vy -= (b.vy / sp) * d;
  }
  b.omega *= Math.max(0, 1 - b.angDrag * dt);
  b.omega = Math.max(-40, Math.min(40, b.omega));
  b.x += b.vx * dt;
  b.y += b.vy * dt;
  b.angle += b.omega * dt;
  // 剑气沿飞行方向
  if (b.construct && b.shape === 'segment' && sp > 40) { b.angle = Math.atan2(b.vy, b.vx); b.omega = 0; }
  collideWorld(b);
}

function collidePlayerCircle(s) {
  const p = player;
  const [a, b] = p.ends();
  const abx = b.x - a.x, aby = b.y - a.y;
  const t = Math.max(0, Math.min(1, ((s.x - a.x) * abx + (s.y - a.y) * aby) / (abx * abx + aby * aby)));
  const cx = a.x + abx * t, cy = a.y + aby * t;
  let nx = s.x - cx, ny = s.y - cy;
  const dist = Math.hypot(nx, ny);
  const minD = p.radius + s.radius;
  if (dist >= minD || dist < 1e-6) return;
  nx /= dist; ny /= dist;
  const pen = minD - dist;
  const wp = 1 / p.mass, ws = 1 / s.mass, wt = wp + ws;
  p.x -= nx * pen * (wp / wt); p.y -= ny * pen * (wp / wt);
  s.x += nx * pen * (ws / wt); s.y += ny * pen * (ws / wt);
  const rv = (s.vx - p.vx) * nx + (s.vy - p.vy) * ny;
  if (rv < 0) {
    const j = (-1.1 * rv) / wt;
    p.vx -= (j * wp) * nx; p.vy -= (j * wp) * ny;
    s.vx += (j * ws) * nx; s.vy += (j * ws) * ny;
  }
}

// 自己的凝形相遇：按五行汇合（同属性合并、相生转化、相克抵消），动量守恒
function constructsMeet() {
  for (let i = 0; i < constructs.length; i++) {
    const a = constructs[i];
    if (a.dead) continue;
    for (let j = i + 1; j < constructs.length; j++) {
      const b = constructs[j];
      if (b.dead || a.dead) continue;
      const ra = a.shape === 'circle' ? a.radius : a.half * 0.6;
      const rb = b.shape === 'circle' ? b.radius : b.half * 0.6;
      if (Math.hypot(a.x - b.x, a.y - b.y) > ra + rb) continue;
      const mix = wxMix(a.e, a.charge, b.e, b.charge);
      const [keep, gone] = a.charge > b.charge || (a.charge === b.charge && a.life < b.life) ? [a, b] : [b, a];
      const m = keep.mass + gone.mass;
      keep.vx = (keep.vx * keep.mass + gone.vx * gone.mass) / m;
      keep.vy = (keep.vy * keep.mass + gone.vy * gone.mass) / m;
      keep.mass = m;
      const before = keep.charge;
      keep.charge = mix.q;
      keep.e = mix.e;
      keep.amount0 = Math.max(keep.amount0 || 0, mix.q);
      if (keep.shape === 'circle') keep.radius = 3 + keep.charge * 0.25;
      gone.dead = true;
      gone.mergedInto = keep;
      let txt;
      if (mix.rel === 'same') txt = `${WX[mix.e]}气合流 → ${mix.q.toFixed(0)}`;
      else if (mix.rel === 'sheng') txt = `${WX[a.e]}生${WX[b.e]} → ${WX[mix.e]} ${mix.q.toFixed(0)}`;
      else if (mix.rel === 'beisheng') txt = `${WX[b.e]}生${WX[a.e]} → ${WX[mix.e]} ${mix.q.toFixed(0)}`;
      else if (mix.rel === 'ke') txt = `${WX[a.e]}克${WX[b.e]}，相消剩 ${mix.q.toFixed(0)}`;
      else txt = `${WX[b.e]}克${WX[a.e]}，相消剩 ${mix.q.toFixed(0)}`;
      floatText(keep.x, keep.y - 14, txt, wxColor(mix.e));
      burst(keep.x, keep.y, 8);
      if (mix.q < 0.5) keep.dead = true;
    }
  }
}

// ---------- 主循环 ----------
const shenshi = { load: 0, precision: 1 };

function step(dt) {
  const p = player;

  // 1. 肌肉：走、跳、保持平衡
  let dir = 0;
  if (keys.KeyA) dir -= 1;
  if (keys.KeyD) dir += 1;
  if (dir && dir !== p.facing) {
    p.facing = dir;
    p.angle = -p.angle; p.omega = -p.omega; // 转身：姿态镜像
  }
  p.mirror = p.facing;
  p.angle = normAngle(p.angle);
  const upright = Math.abs(p.angle) < 0.7;
  if (dir && (!p.onGround || upright)) {
    if (p.vx * dir < WALK_SPEED) p.vx += dir * WALK_ACCEL * (p.onGround ? 1 : AIR_CONTROL) * dt;
  } else if (p.onGround) {
    const dec = GROUND_FRICTION * dt;
    p.vx = Math.abs(p.vx) <= dec ? 0 : p.vx - Math.sign(p.vx) * dec;
  }
  if (keys.Space && p.onGround && upright) { p.vy = -JUMP_V; p.onGround = false; }
  // 平衡：地面上肌肉强，空中很弱（所以空中可以被灵力翻转）
  if (p.onGround && Math.abs(p.angle) > 0.6) {
    // 倒地：自己爬起来
    p.angle -= Math.sign(p.angle) * Math.min(Math.abs(p.angle), 5 * dt);
    p.omega = 0;
  } else {
    const K = p.onGround ? 300 : 3, C = p.onGround ? 35 : 0.5, MAXA = p.onGround ? 300 : 6;
    const alpha = Math.max(-MAXA, Math.min(MAXA, -K * p.angle - C * p.omega));
    p.omega += alpha * dt;
  }

  // 2. 收集本帧所有灵力操控意图（手动 + 功法）
  for (const c of constructs) c.held = false;
  const intents = [];
  const ce = curElem();
  if (mouse.down) intents.push({ body: p, lx: 0, ly: 0, dirMode: 'mouse', angle: 0, flow: p.flow, e: ce });
  if (mouse.rdown && manual.held && !manual.held.dead) {
    intents.push({ body: manual.held, lx: manual.lx, ly: manual.ly, dirMode: 'mouse', angle: 0, flow: manual.objFlow, e: ce });
  }
  collectGongfaIntents(dt, intents);

  // 3. 神识负荷
  let load = 0;
  const resolved = [];
  for (const it of intents) {
    const ext = it.body !== p;
    const dist = ext ? Math.hypot(it.body.x - p.x, it.body.y - p.y) : 0;
    if (dist > SHENSHI_MAX) continue; // 超出神识范围
    const df = 1 + dist / SHENSHI_R;
    const wp = it.body.toWorld(it.lx, it.ly);
    const d = resolveDir(it, wp);
    if (!d) continue;
    if (it.body.construct) it.body.held = true;
    load += it.flow * df;
    resolved.push({ it, df, wp, d });
  }
  for (const c of constructs) {
    if (c.held) load += c.charge * CONSTRUCT_HOLD_LOAD * (1 + Math.hypot(c.x - p.x, c.y - p.y) / SHENSHI_R);
  }
  const precision = debug.infiniteShenshi || load <= SHENSHI_CAP ? 1 : SHENSHI_CAP / load;
  const jitter = (1 - precision) * 0.9;
  shenshi.load = load;
  shenshi.precision = precision;

  // 4. 施力
  p.costRate = 0;
  castMarks.length = 0;
  for (const r of resolved) {
    const ja = (Math.random() - 0.5) * 2 * jitter;
    const jc = Math.cos(ja), js = Math.sin(ja);
    const dx = r.d.x * jc - r.d.y * js, dy = r.d.x * js + r.d.y * jc;
    const pv = r.it.body.pointVel(r.wp.x, r.wp.y);
    const along = Math.max(0, pv.x * dx + pv.y * dy);
    const costRate = r.it.flow * HOLD_COST * r.df * (1 + along / WORK_REF_SPEED);
    const cost = costRate * dt;
    const ratio = spendQi(r.it.e, cost);
    if (ratio <= 0) continue;
    const F = ((r.it.flow * FORCE_PER_FLOW) / r.df) * precision * ratio;
    r.it.body.applyForce(dx * F, dy * F, r.wp.x, r.wp.y, dt);
    p.costRate += costRate;
    castMarks.push({ x: r.wp.x, y: r.wp.y, dx, dy, flow: r.it.flow });
    spawnQiParticles(r.wp.x, r.wp.y, dx, dy, Math.ceil(r.it.flow / 15), r.it.e);
  }

  // 5. F：给外物灌注灵力（右键抓着的物体，否则是剑）
  let charging = false;
  const chargeTarget = mouse.rdown && manual.held && !manual.held.construct ? manual.held : sword;
  const ctDist = Math.hypot(chargeTarget.x - p.x, chargeTarget.y - p.y);
  if (keys.KeyF && ctDist <= SHENSHI_MAX && chargeTarget.charge < chargeCap(chargeTarget, ce)) {
    let amt = Math.min(CHARGE_RATE * dt, chargeCap(chargeTarget, ce) - chargeTarget.charge);
    amt *= spendQi(ce, amt);
    // 同一人的灵力汇合：同属性相加、相生转化、相克抵消
    const mix = wxMix(chargeTarget.chargeE ?? ce, chargeTarget.charge, ce, amt);
    chargeTarget.charge = mix.q;
    chargeTarget.chargeE = mix.e;
    p.costRate += CHARGE_RATE;
    charging = true;
  }
  p.casting = resolved.length > 0 || charging;

  // 6. 灵力恢复
  if (!p.casting && !debug.infiniteQi) {
    const still = p.onGround && Math.abs(p.vx) < 1 && !dir;
    const rate = (still ? REGEN_MEDITATE : REGEN) * dt;
    for (let e = 0; e < 5; e++) if (hasElem(e)) p.pool[e] = Math.min(poolMax(e), p.pool[e] + (rate * lingen.counts[e]) / 36);
  }

  for (const f of worldHooks) f(dt);

  // 7. 积分与碰撞
  integrate(p, dt);
  for (const b of objects) {
    integrate(b, dt);
    b.charge = Math.max(0, b.charge - (b.leak ?? CHARGE_LEAK) * dt);
  }
  for (const c of constructs) {
    integrate(c, dt);
    c.charge *= Math.max(0, 1 - (c.held ? CONSTRUCT_DECAY_HELD : CONSTRUCT_DECAY_FREE) * dt);
    c.life += dt;
    if (c.charge < 0.5 || c.life > 10) { c.dead = true; burst(c.x, c.y, 6); }
  }

  constructsMeet();

  // 7.5 人与石块碰撞（胶囊 vs 圆）
  for (const s of [stoneA, stoneB]) collidePlayerCircle(s);

  // 8. 木桩
  const d = dummy;
  d.flash = Math.max(0, d.flash - dt);
  if (d.hp > 0 && d.shield < d.shieldMax) d.shield = Math.min(d.shieldMax, d.shield + d.shieldRegen * dt);
  for (const b of [...objects, ...constructs]) {
    if (b.dead) continue;
    b.hitCd = Math.max(0, b.hitCd - dt);
    if (b.hitCd > 0 || !hitsDummy(b)) continue;
    const sp = Math.hypot(b.vx, b.vy);
    if (sp >= MIN_IMPACT_SPEED || b.charge > 0.5) {
      resolveImpact(b.mass, sp, b.charge, b.construct ? b.e : (b.chargeE ?? 0), d.x, d.y - d.h - 10);
      b.charge = 0;
    }
    if (b.construct) { b.dead = true; burst(b.x, b.y); continue; }
    b.x = b.px; b.y = b.py;
    b.vx = -b.vx * 0.3; b.vy *= 0.3;
    b.hitCd = 0.2;
  }
  p.hitCd = Math.max(0, p.hitCd - dt);
  if (hitsDummy(p)) {
    const sp = Math.abs(p.vx);
    if (p.hitCd === 0 && sp >= MIN_IMPACT_SPEED) {
      resolveImpact(BODY_MASS, sp, 0, 0, d.x, d.y - d.h - 10);
      p.hitCd = 0.25;
    }
    p.x = p.px;
    p.vx = -p.vx * 0.2;
  }
  constructs = constructs.filter((c) => !c.dead);
  if (manual.held && manual.held.dead) manual.held = null;

  // 9. 特效
  for (let i = particles.length - 1; i >= 0; i--) {
    const q = particles[i];
    q.life -= dt;
    if (q.life <= 0) { particles.splice(i, 1); continue; }
    q.x += q.vx * dt; q.y += q.vy * dt;
  }
  for (let i = floatTexts.length - 1; i >= 0; i--) {
    const t = floatTexts[i];
    t.life -= dt; t.y -= 30 * dt;
    if (t.life <= 0) floatTexts.splice(i, 1);
  }
}

// ---------- 绘制 ----------
const FONT = '13px -apple-system, "PingFang SC", sans-serif';

function drawPlayer() {
  const p = player;
  ctx.save();
  ctx.translate(p.x, p.y);
  ctx.rotate(p.angle);
  ctx.scale(p.mirror, 1);
  ctx.fillStyle = '#e8d9b5';
  ctx.beginPath();
  ctx.arc(0, -24, 9, 0, Math.PI * 2);       // 头
  ctx.fill();
  ctx.fillRect(-7, -15, 14, 23);            // 躯干
  ctx.fillStyle = '#b9a986';
  ctx.fillRect(-6, 8, 12, 26);              // 腿
  ctx.fillStyle = '#0d0f14';
  ctx.fillRect(3, -26, 3, 3);               // 眼（朝前）
  ctx.restore();
}

function drawSword(s) {
  ctx.save();
  ctx.translate(s.x, s.y);
  ctx.rotate(s.angle);
  ctx.scale(s.mirror, 1);
  if (s.charge > 0.5) { ctx.shadowColor = wxColor(s.chargeE ?? 0); ctx.shadowBlur = 8 + s.charge; }
  ctx.fillStyle = '#d7e3f4';
  ctx.fillRect(-4, -1.5, 21, 3);            // 剑身（剑尖在 +x）
  ctx.beginPath();
  ctx.moveTo(17, -1.5); ctx.lineTo(19, 0); ctx.lineTo(17, 1.5); ctx.fill();
  ctx.fillStyle = '#a07c4a';
  ctx.fillRect(-6, -4, 3, 8);               // 护手
  ctx.fillRect(-17, -1.5, 11, 3);           // 剑柄
  ctx.restore();
}

function drawStone(s) {
  ctx.save();
  ctx.translate(s.x, s.y);
  ctx.rotate(s.angle);
  if (s.charge > 0.5) { ctx.shadowColor = '#c9a6ff'; ctx.shadowBlur = 8 + s.charge; }
  ctx.fillStyle = '#7d7f88';
  ctx.beginPath();
  ctx.arc(0, 0, s.radius, 0, Math.PI * 2);
  ctx.fill();
  ctx.strokeStyle = '#5b5d66';
  ctx.beginPath(); ctx.moveTo(0, 0); ctx.lineTo(s.radius * 0.8, 0); ctx.stroke(); // 看转动
  ctx.restore();
}

function drawConstruct(c) {
  const a = Math.min(1, c.charge / (c.amount0 || 10));
  ctx.save();
  ctx.translate(c.x, c.y);
  ctx.rotate(c.angle);
  ctx.shadowColor = wxColor(c.e);
  ctx.shadowBlur = 16;
  ctx.fillStyle = wxColor(c.e, 0.35 + 0.6 * a);
  if (c.shape === 'segment') {
    const h = c.half * (0.6 + 0.4 * a);
    ctx.beginPath();
    ctx.moveTo(-h, 0); ctx.lineTo(0, -3.5); ctx.lineTo(h, 0); ctx.lineTo(0, 3.5);
    ctx.fill();
  } else {
    ctx.beginPath();
    ctx.arc(0, 0, c.radius * (0.5 + 0.5 * a), 0, Math.PI * 2);
    ctx.fill();
  }
  ctx.restore();
}

function drawDummy() {
  const d = dummy;
  const top = d.y - d.h;
  if (d.hp > 0 && d.shield > 0.5) {
    ctx.strokeStyle = wxColor(d.shieldE, Math.min(1, 0.15 + 0.6 * (d.shield / d.shieldMax)));
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.ellipse(d.x, d.y - d.h / 2, d.w / 2 + 12, d.h / 2 + 10, 0, 0, Math.PI * 2);
    ctx.stroke();
    ctx.lineWidth = 1;
  }
  ctx.fillStyle = d.flash > 0 ? '#ffffff' : d.hp > 0 ? '#8a6a45' : '#4a3a28';
  if (d.hp > 0) ctx.fillRect(d.x - d.w / 2, top, d.w, d.h);
  else ctx.fillRect(d.x - d.h / 2, d.y - d.w, d.h, d.w);
  const bx = d.x - 30, by = top - 34;
  ctx.fillStyle = '#2a3042';
  ctx.fillRect(bx, by, 60, 5);
  ctx.fillRect(bx, by + 8, 60, 5);
  ctx.fillStyle = '#5ab4ff';
  ctx.fillRect(bx, by, 60 * (d.shield / d.shieldMax), 5);
  ctx.fillStyle = '#ff6b6b';
  ctx.fillRect(bx, by + 8, 60 * (d.hp / d.hpMax), 5);
  ctx.fillStyle = '#8a93a8';
  ctx.font = '11px -apple-system, "PingFang SC", sans-serif';
  ctx.fillText(d.hp > 0 ? `木桩（${WX[d.shieldE]}属性护体/本体）` : '木桩已毁　按 R 重置', bx - 18, by - 6);
}

function drawMarks() {
  for (const m of castMarks) {
    const len = 10 + m.flow * 0.35;
    ctx.strokeStyle = 'rgba(130, 210, 255, 0.9)';
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.moveTo(m.x, m.y);
    ctx.lineTo(m.x + m.dx * len, m.y + m.dy * len);
    ctx.stroke();
    ctx.lineWidth = 1;
    ctx.fillStyle = 'rgba(190, 235, 255, 0.95)';
    ctx.beginPath();
    ctx.arc(m.x, m.y, 3, 0, Math.PI * 2);
    ctx.fill();
  }
}

function drawShenshi() {
  const p = player;
  const ext = castMarks.length && (mouse.rdown || constructs.some((c) => c.held) || [...castState.keys()].length);
  if (!ext) return;
  ctx.strokeStyle = 'rgba(180, 150, 255, 0.15)';
  ctx.beginPath();
  ctx.arc(p.x, p.y, SHENSHI_MAX, 0, Math.PI * 2);
  ctx.stroke();
  if (mouse.rdown && manual.held) {
    const b = manual.held;
    ctx.strokeStyle = `rgba(180, 150, 255, ${0.5 / (1 + Math.hypot(b.x - p.x, b.y - p.y) / SHENSHI_R)})`;
    ctx.beginPath();
    ctx.moveTo(p.x, p.y - 24);
    ctx.lineTo(b.x, b.y);
    ctx.stroke();
  }
}

function drawParticles() {
  for (const q of particles) {
    ctx.fillStyle = q.e === undefined ? `rgba(130, 210, 255, ${Math.min(1, q.life * 2)})` : wxColor(q.e, Math.min(1, q.life * 2));
    ctx.fillRect(q.x - 1.5, q.y - 1.5, 3, 3);
  }
}

function drawFloatTexts() {
  ctx.font = 'bold 13px -apple-system, "PingFang SC", sans-serif';
  for (const t of floatTexts) {
    ctx.globalAlpha = Math.min(1, t.life);
    ctx.fillStyle = t.color;
    ctx.fillText(t.text, t.x - 30, t.y);
  }
  ctx.globalAlpha = 1;
}

function drawHUD() {
  const p = player;
  ctx.font = FONT;
  let y = 22;
  // 灵根与各属性灵力池
  let x = 16;
  for (let e = 0; e < 5; e++) {
    if (!hasElem(e)) continue;
    const frac = debug.infiniteQi ? 1 : p.pool[e] / Math.max(1, poolMax(e));
    ctx.fillStyle = '#2a3042'; ctx.fillRect(x, y - 10, 50, 12);
    ctx.fillStyle = wxColor(e); ctx.fillRect(x, y - 10, 50 * frac, 12);
    ctx.fillStyle = e === curElem() ? '#ffffff' : '#0d0f14';
    ctx.fillText(WX[e], x + 3, y);
    if (e === curElem()) { ctx.strokeStyle = '#ffffff'; ctx.strokeRect(x - 1, y - 11, 52, 14); }
    x += 58;
  }
  ctx.fillStyle = '#cfd6e4';
  ctx.fillText(`${lingen.name}　当前属性：${WX[curElem()]}（Q 切换）${debug.infiniteQi ? '　灵力∞（调试）' : ''}　累计消耗 ${p.spent.toFixed(1)}　木桩护体：${WX[dummy.shieldE]}（G 切换）`, x + 6, y);
  y += 20;
  ctx.fillStyle = '#8a93a8';
  ctx.fillText(`当前消耗 ${p.costRate.toFixed(1)} 灵力/秒　速度 ${Math.round(Math.hypot(p.vx, p.vy))} px/s　左键强度 ${p.flow}（滚轮）　右键御物强度 ${manual.objFlow}（Shift+滚轮）`, 16, y);
  y += 20;
  if (mouse.rdown && manual.held) {
    ctx.fillText(`右键正在操控：${manual.held.name}（抓点 ${Math.round(manual.lx)}, ${Math.round(manual.ly)}）　附灵 ${manual.held.charge > 0.5 ? WX[manual.held.chargeE ?? 0] : ''}${manual.held.charge.toFixed(1)}`, 16, y);
  } else {
    ctx.fillText(`剑上附灵 ${sword.charge > 0.5 ? WX[sword.chargeE ?? 0] : ''}${sword.charge.toFixed(1)} / ${CHARGE_MAX}（F 用当前属性灌注；不同属性会按生克汇合）`, 16, y);
  }
  y += 14;
  const ratio = shenshi.load / SHENSHI_CAP;
  ctx.fillStyle = '#2a3042'; ctx.fillRect(16, y, 200, 12);
  ctx.fillStyle = ratio > 1 && !debug.infiniteShenshi ? '#ff6b6b' : '#b49bff';
  ctx.fillRect(16, y, 200 * Math.min(1, ratio), 12);
  ctx.fillStyle = '#cfd6e4';
  ctx.fillText(`神识负荷 ${Math.round(shenshi.load)} / ${SHENSHI_CAP}${debug.infiniteShenshi ? '（调试：无限神识）' : ''}`, 224, y + 11);
  y += 32;
  if (ratio > 1 && !debug.infiniteShenshi) {
    ctx.fillStyle = '#ff6b6b';
    ctx.fillText(`神识超载：出力 ${Math.round(shenshi.precision * 100)}%，方向不稳`, 16, y);
    y += 20;
  }
  const running = [...castState.entries()].filter(([, s]) => s.running).map(([g]) => g.name);
  if (running.length) {
    ctx.fillStyle = '#7fd19b';
    ctx.fillText(`运转中：${running.join('、')}`, 16, y);
  }
}

function draw() {
  ctx.clearRect(0, 0, W, H);
  ctx.fillStyle = '#2b3245';
  ctx.fillRect(0, GROUND_Y, W, H - GROUND_Y);
  ctx.fillStyle = '#3a4258';
  for (let x = 0; x < W; x += 100) ctx.fillRect(x, GROUND_Y, 2, 8);

  drawShenshi();
  drawDummy();
  drawParticles();
  drawStone(stoneA);
  drawStone(stoneB);
  drawSword(sword);
  for (const f of drawHooks) f(ctx);
  for (const c of constructs) drawConstruct(c);
  drawPlayer();
  drawMarks();
  drawFloatTexts();
  drawHUD();

  if (mouse.down) {
    ctx.strokeStyle = 'rgba(130, 210, 255, 0.3)';
    ctx.setLineDash([4, 4]);
    ctx.beginPath();
    ctx.moveTo(player.x, player.y);
    ctx.lineTo(mouse.x, mouse.y);
    ctx.stroke();
    ctx.setLineDash([]);
  }
}

let last = performance.now();
let acc = 0;
function loop(now) {
  acc += Math.min(0.1, (now - last) / 1000);
  last = now;
  while (acc >= DT) { step(DT); acc -= DT; }
  draw();
  requestAnimationFrame(loop);
}
requestAnimationFrame(loop);
