// 世界模拟 · 修士：灵根天赋、修炼、境界、寿元、生老病死
// 规则：
//   人体 36 个窍穴，每个窍穴有五行归属；同属性窍穴连成该属性灵根
//   只能吸收自己灵根属性的灵气；某属性窍穴占比越高，吸收该属性灵气越高效（单灵根最快）
//   练气：吸收灵气逐个开辟窍穴；灵根种类越多，开辟所需灵气越多
//   筑基：夯实根基（扩容）并把灵气提纯进丹田；主属性越纯，根基上限越高，但持续夯实也能缓慢突破上限
//   丹田灵气浓到阈值 → 尝试结丹（根基越扎实成功率越高）；金丹再反哺周身 → 结婴
//   每个境界有寿元上限；寿尽身死，体内灵气散回天地
const XUE = 36;
const REALMS = ['练气', '筑基', '金丹', '元婴'];
const REALM_LIFE = [100, 180, 400, 900];
const REALM_MULT = [1, 4, 16, 64];
const REALM_SPEED = [0.5, 1, 2, 3.5];       // 每月移动格数
const REALM_VISION = [12, 16, 22, 30];       // 感知范围（格）
const REALM_ABSORB = [1, 1.6, 2.5, 4];      // 吸纳能力
const REALM_COLOR = ['#c9ced8', '#6fe0e8', '#ffd25a', '#c58bff'];
const ABSORB_K = 0.22;                      // 每月可从所在格吸走的灵气比例（单灵根、满窍穴）
const OPEN_BASE = 5;                        // 开辟一个窍穴的基础灵气
const DAN_BASE = 1600;                      // 结丹所需丹田灵气
const YING_BASE = 9000;                     // 结婴所需金丹积累

let agents = [];
const agentById = new Map();
let nextId = 1;
const deathStats = { old: 0, killed: 0, breakthrough: 0 };

const SURNAMES = '李王张刘陈杨赵黄周吴徐孙胡朱高林何郭马罗梁宋郑谢韩唐冯董萧程曹袁邓许傅沈曾彭吕苏卢蒋蔡贾丁魏薛叶阎余潘杜戴夏钟汪田任姜范方石姚谭廖邹熊陆郝孔白崔康毛邱秦江史顾侯邵孟龙段雷钱汤尹黎易常武乔贺赖龚文';
const GIVEN = '青云玄清明远尘风霄阳月星辰华灵寒松竹梅兰雪霜岳川海山逸凡若安宁静致修然墨羽琛瑶珩璃';
function makeName() {
  const s = SURNAMES[randInt(0, SURNAMES.length - 1)];
  const n = rand() < 0.5 ? 1 : 2;
  let g = '';
  for (let i = 0; i < n; i++) g += GIVEN[randInt(0, GIVEN.length - 1)];
  return s + g;
}

function makeTalent() {
  const r = rand();
  const k = r < 0.05 ? 1 : r < 0.2 ? 2 : r < 0.5 ? 3 : r < 0.8 ? 4 : 5;
  const elems = [0, 1, 2, 3, 4].sort(() => rand() - 0.5).slice(0, k);
  const w = elems.map(() => rand(0.3, 1));
  const ws = w.reduce((a, b) => a + b, 0);
  const counts = [0, 0, 0, 0, 0];
  let left = XUE - k;
  elems.forEach((e, i) => { counts[e] = 1; });
  // 剩余窍穴按权重分配
  for (let i = 0; i < left; i++) {
    let t = rand() * ws, j = 0;
    while (t > w[j]) { t -= w[j]; j++; }
    counts[elems[Math.min(j, k - 1)]]++;
  }
  return { counts, k };
}

function talentLabel(a) {
  const parts = a.counts.map((c, e) => [c, e]).filter(([c]) => c > 0).sort((x, y) => y[0] - x[0]);
  const names = ['单', '双', '三', '四', '五'];
  return `${names[a.k - 1]}灵根（${parts.map(([c, e]) => ELEMENTS[e] + c).join(' ')}）`;
}

function newAgent(x, y, age, opts = {}) {
  const { counts, k } = makeTalent();
  const eff = counts.map((c) => (c > 0 ? Math.pow(c / XUE, 1.3) : 0));
  const dom = Math.max(...counts) / XUE;
  const a = {
    id: nextId++, name: makeName(), x, y, tx: x, ty: y, retarget: randInt(0, 5),
    age, realm: 0, opened: 0, counts, k, eff,
    qi: 0, foundation: 0, ceiling: 1500 * Math.pow(dom, 0.6), dantian: 0, core: 0,
    kfactor: 1 + 0.15 * (k - 1),
    traits: { aggr: rand(0.05, 1) ** 2, social: rand(0.2, 1), greed: rand(0.1, 1), caution: rand(0.2, 1) },
    trust: new Map(), master: 0, alive: true, cause: '', bornTick: world.tick, kills: 0, lastGain: 0,
  };
  Object.assign(a, opts);
  a.life = REALM_LIFE[a.realm] * rand(0.85, 1.15);
  agents.push(a);
  agentById.set(a.id, a);
  return a;
}

function power(a) {
  const base = 10 + a.opened + (a.mana ?? a.qi) * 0.5 + a.foundation * 0.3 + a.dantian * 0.5 + a.core;
  // 开启五行时，多属性的好处由斗法时的生克体现；关闭时用一个粗略的配合加成
  return base * REALM_MULT[a.realm] * (params.wuxing ? 1 : 1 + 0.08 * (a.k - 1));
}

// ---------- 空间索引 ----------
const BUCKET = 4;
const BW = Math.ceil(GW / BUCKET), BH = Math.ceil(GH / BUCKET);
let buckets = [];
function rebuildBuckets() {
  buckets = Array.from({ length: BW * BH }, () => []);
  for (const a of agents) {
    const bx = Math.min(BW - 1, Math.max(0, Math.floor(a.x / BUCKET)));
    const by = Math.min(BH - 1, Math.max(0, Math.floor(a.y / BUCKET)));
    buckets[by * BW + bx].push(a);
  }
}
function forNear(x, y, r, fn) {
  const x0 = Math.max(0, Math.floor((x - r) / BUCKET)), x1 = Math.min(BW - 1, Math.floor((x + r) / BUCKET));
  const y0 = Math.max(0, Math.floor((y - r) / BUCKET)), y1 = Math.min(BH - 1, Math.floor((y + r) / BUCKET));
  for (let by = y0; by <= y1; by++) for (let bx = x0; bx <= x1; bx++) {
    for (const b of buckets[by * BW + bx]) {
      if (b.alive && Math.hypot(b.x - x, b.y - y) <= r) fn(b);
    }
  }
}

// ---------- 修炼 ----------
const masterBonus = (a) => (a.master && agentById.get(a.master)?.alive ? 1.4 : 1); // 有师父指点
function absorbRateHint(a, x, y) {
  let v = 0;
  for (let e = 0; e < 5; e++) if (a.eff[e] > 0) v += a.eff[e] * fieldAt(x, y, e);
  return v;
}

// ---------- 灵力储量（与修为分开） ----------
// 灵力：灵根里随时可调用的灵力（与灵气场同一单位），上限由修为决定 = 灵根容量的 1/25（标定值）
// 回灵：打坐吸纳周身两格内的天地灵气（同修炼的吸收规则），从灵气场里扣——灵脉旁回得快、荒地慢、人挤人互相抢
// 修为：窍穴、根基、丹田、金丹、境界——靠长年炼化脚下一格的灵气（a.qi 为待炼化灵气），斗法不消耗修为
const MANA_DIV = 25;
function manaCap(a) {
  const cap = a.realm === 0 ? (20 + a.opened * 2) * 3 : (200 + a.foundation) * (a.realm >= 2 ? 3 : 1) * (a.realm >= 3 ? 2 : 1);
  return cap / MANA_DIV;
}
function refillMana(a) {
  const cap = manaCap(a);
  let gap = cap - (a.mana || 0);
  if (gap <= 0) { a.mana = Math.min(a.mana, cap); return; }
  const k = ABSORB_K * REALM_ABSORB[a.realm];
  const cx = Math.floor(a.x), cy = Math.floor(a.y);
  let got = 0;
  for (let dy = -2; dy <= 2 && gap > 0; dy++) for (let dx = -2; dx <= 2 && gap > 0; dx++) {
    const x = cx + dx, y = cy + dy;
    if (!inMap(x, y)) continue;
    for (let e = 0; e < 5 && gap > 0; e++) {
      if (a.eff[e] <= 0) continue;
      const take = absorbFrom(x, y, e, Math.min(gap, fieldAt(x, y, e) * k * a.eff[e]));
      got += take; gap -= take;
    }
  }
  a.mana = (a.mana || 0) + got;
}

function cultivate(a) {
  const cx = Math.floor(a.x), cy = Math.floor(a.y);
  const openFrac = a.realm === 0 ? 0.4 + 0.6 * (a.opened / XUE) : 1;
  const k = ABSORB_K * REALM_ABSORB[a.realm] * openFrac * masterBonus(a) * absorbFactor(a);
  let got = 0;
  for (let e = 0; e < 5; e++) {
    if (a.eff[e] <= 0) continue;
    got += absorbFrom(cx, cy, e, fieldAt(cx, cy, e) * k * a.eff[e]);
  }
  got = payTribute(a, got);
  a.qi += got;
  a.lastGain = got;
  refillMana(a);

  if (a.realm === 0) {
    // 练气：逐个开辟窍穴
    const cap = 20 + a.opened * 2;
    a.qi = Math.min(a.qi, cap * 3);
    const cost = OPEN_BASE * a.kfactor * (1 + a.opened * 0.04);
    if (a.qi >= cost) {
      a.qi -= cost;
      a.opened++;
      if (a.opened >= XUE) breakthrough(a, 1);
    }
  } else {
    const cap = (200 + a.foundation) * (a.realm >= 2 ? 3 : 1) * (a.realm >= 3 ? 2 : 1);
    if (a.qi > cap) {
      // 满溢的灵气无法存住，散回天地
      deposit(cx, cy, dominantElem(a), a.qi - cap);
      a.qi = cap;
    }
    // 每月把存量灵气的一部分转化：夯实根基（扩容）+ 提纯进丹田 / 壮大金丹
    const flow = a.qi * 0.04;
    a.qi -= flow;
    const below = a.foundation < a.ceiling;
    const fShare = a.realm === 1 ? (below ? 0.5 : 0.15) : a.realm === 2 ? 0.3 : 1;
    a.foundation += flow * fShare * (below ? 1 : 0.2); // 超过天赋上限后，夯实效率大降
    const rest = flow * (1 - fShare);
    if (a.realm === 1) {
      a.dantian += rest;
      if (a.dantian >= DAN_BASE * a.kfactor) {
        const p = 0.4 + 0.6 * Math.min(1, a.foundation / a.ceiling);
        if (rand() < p) breakthrough(a, 2);
        else if (rand() < 0.25) {
          die(a, 'breakthrough');
        } else {
          a.dantian *= 0.5;
          a.life -= 5;
          logEvent(`${a.name} 结丹失败，丹田灵气溃散一半，折寿五年`, a);
        }
      }
    } else if (a.realm === 2) {
      a.core += rest;
      if (a.core >= YING_BASE * a.kfactor) {
        const p = 0.3 + 0.6 * Math.min(1, a.foundation / a.ceiling);
        if (rand() < p) breakthrough(a, 3);
        else if (rand() < 0.4) {
          die(a, 'breakthrough');
        } else {
          a.core *= 0.6;
          a.life -= 20;
          logEvent(`${a.name} 冲击元婴失败，金丹受损，折寿二十年`, a);
        }
      }
    }
  }
}

function dominantElem(a) {
  let best = 0;
  for (let e = 1; e < 5; e++) if (a.counts[e] > a.counts[best]) best = e;
  return best;
}

function breakthrough(a, realm) {
  const oldLife = REALM_LIFE[a.realm];
  a.realm = realm;
  a.life += REALM_LIFE[realm] - oldLife;
  const age = Math.floor(a.age);
  const words = { 1: '窍穴尽开，筑基成功', 2: '丹田灵气凝为实质，结成金丹', 3: '金丹反哺周身，灵体初成，结婴成功' };
  logEvent(`${a.name}（${talentLabel(a)}，${age} 岁）${words[realm]}`, a, realm >= 2);
}

// 修炼效率的其他影响（如丹毒，由炼丹模块覆盖）
let absorbFactor = (a) => 1;

// 拜师后上缴部分灵气（由社会模块覆盖）
let payTribute = (a, got) => got;

// ---------- 行动：选地方 ----------
// 社会模块可加入安全/结伴等考量（乘到灵气收益上）
let socialFactor = (a, x, y) => 1;

function crowdAt(a, x, y) {
  let n = 0;
  forNear(x, y, 2, (b) => { if (b !== a) n++; });
  return n;
}
// 其他模块可挂入的考量：灵药吸引、找人交易
let herbLure = (a, x, y) => 0;
let marketFactor = (a, x, y, crowd) => 1;
let extraCandidates = (a, tryCell) => {};
const agentMonthHooks = [];   // 每人每月行动后
const deathHooks = [];        // 身死时 (a, killer)

function cellValue(a, x, y) {
  const crowd = crowdAt(a, x, y);
  return (absorbRateHint(a, x, y) / (1 + 0.35 * crowd) + herbLure(a, x, y)) * socialFactor(a, x, y) * marketFactor(a, x, y, crowd);
}

function chooseTarget(a) {
  const vis = REALM_VISION[a.realm];
  let bestX = a.tx, bestY = a.ty;
  let bestV = cellValue(a, Math.floor(a.tx), Math.floor(a.ty)) * 1.15; // 惯性：不轻易换地方
  const tryCell = (x, y) => {
    x = Math.max(0, Math.min(GW - 1, Math.round(x)));
    y = Math.max(0, Math.min(GH - 1, Math.round(y)));
    const v = cellValue(a, x, y);
    if (v > bestV) { bestV = v; bestX = x; bestY = y; }
  };
  for (let i = 0; i < 10; i++) {
    const ang = rand(0, Math.PI * 2), d = rand(0, vis);
    tryCell(a.x + Math.cos(ang) * d, a.y + Math.sin(ang) * d);
  }
  // 感知范围内的灵脉附近
  for (const v of world.veins) {
    if (a.eff[v.e] <= 0 || Math.hypot(v.x - a.x, v.y - a.y) > vis + 6) continue;
    tryCell(v.x + rand(-3, 3), v.y + rand(-3, 3));
  }
  extraCandidates(a, tryCell);
  // 周围灵气太稀薄：外出远行探索
  if (bestV < 0.05) {
    const ang = rand(0, Math.PI * 2), d = rand(vis, vis * 2.5);
    bestX = Math.max(0, Math.min(GW - 1, a.x + Math.cos(ang) * d));
    bestY = Math.max(0, Math.min(GH - 1, a.y + Math.sin(ang) * d));
  }
  a.tx = bestX + 0.5; a.ty = bestY + 0.5;
}

function move(a) {
  const dx = a.tx - a.x, dy = a.ty - a.y;
  const d = Math.hypot(dx, dy);
  const sp = REALM_SPEED[a.realm];
  if (d <= sp) { a.x = a.tx; a.y = a.ty; }
  else { a.x += (dx / d) * sp; a.y += (dy / d) * sp; }
  a.x = Math.max(0, Math.min(GW - 0.01, a.x));
  a.y = Math.max(0, Math.min(GH - 0.01, a.y));
}

// ---------- 生死 ----------
function die(a, cause, killer) {
  if (!a.alive) return;
  a.alive = false;
  a.cause = cause;
  a.deathTick = world.tick;
  const total = a.qi + a.dantian + a.core;
  let toKiller = 0;
  if (killer) {
    toKiller = total * 0.4;
    killer.qi += toKiller; // 杀人夺宝
    killer.kills++;
    deathStats.killed++;
  } else if (cause === 'breakthrough') deathStats.breakthrough++;
  else deathStats.old++;
  for (const f of deathHooks) f(a, killer);
  // 其余灵气按灵根属性散回天地（守恒）
  const rest = total - toKiller;
  const cx = Math.floor(a.x), cy = Math.floor(a.y);
  for (let e = 0; e < 5; e++) if (a.counts[e]) deposit(cx, cy, e, rest * (a.counts[e] / XUE));
  if (a.realm >= 1 || killer) {
    const how = killer ? `死于 ${killer.name} 之手` : cause === 'breakthrough' ? `冲击${a.realm === 1 ? '金丹' : '元婴'}失败，身死道消` : '寿元耗尽，坐化';
    logEvent(`${REALMS[a.realm]}修士 ${a.name}（${Math.floor(a.age)} 岁）${how}`, a, a.realm >= 2);
  }
}

function spawnBirths() {
  const alive = agents.length;
  if (alive >= params.targetPop) return;
  const n = Math.min(3, Math.ceil((params.targetPop - alive) * 0.02));
  for (let i = 0; i < n; i++) {
    const t = world.towns[randInt(0, world.towns.length - 1)];
    newAgent(t.x + rand(-2, 2), t.y + rand(-2, 2), rand(12, 18));
  }
}

function initAgents() {
  agents = [];
  agentById.clear();
  nextId = 1;
  deathStats.old = 0; deathStats.killed = 0; deathStats.breakthrough = 0;
  // 开局：世界上已有一批不同境界的修士
  const n = Math.round(params.targetPop * 0.8);
  for (let i = 0; i < n; i++) {
    const r = rand();
    const realm = r < 0.85 ? 0 : r < 0.97 ? 1 : r < 0.995 ? 2 : 3;
    const x = rand(2, GW - 2), y = rand(2, GH - 2);
    const a = newAgent(x, y, 15 + rand(0, 25) + realm * rand(20, 60), { realm });
    a.life = REALM_LIFE[realm] * rand(0.85, 1.15);
    if (realm === 0) a.opened = randInt(0, 30);
    else {
      a.opened = XUE;
      a.foundation = a.ceiling * rand(0.2, 0.9);
      a.qi = 100 + a.foundation * 0.3;
      if (realm >= 2) a.dantian = DAN_BASE;
      if (realm >= 3) a.core = YING_BASE;
    }
    a.age = Math.min(a.age, a.life * 0.8);
    a.mana = manaCap(a);
  }
}

function stepAgents() {
  rebuildBuckets();
  for (const a of agents) {
    if (!a.alive) continue;
    a.age += 1 / 12;
    if (a.age >= a.life) { die(a, 'old'); continue; }
    // 玩家：去处由玩家定（右键地图），其余规则照常
    if (!a.isPlayer && --a.retarget <= 0) { chooseTarget(a); a.retarget = randInt(3, 6); }
    move(a);
    cultivate(a);
    if (!a.alive) continue; // 突破失败身死
    for (const f of agentMonthHooks) f(a);
  }
  if (typeof stepSocial === 'function') stepSocial();
  agents = agents.filter((a) => a.alive);
  // 死者档案保留 50 年后清理
  if (world.tick % 12 === 0) for (const [id, a] of agentById) if (!a.alive && world.tick - a.deathTick > 600) agentById.delete(id);
  spawnBirths();
}

// ---------- 绘制与统计 ----------
let selectedId = 0;
function drawAgents(c) {
  for (const a of agents) {
    const r = 1.8 + a.realm * 1.3;
    c.fillStyle = REALM_COLOR[a.realm];
    c.beginPath();
    c.arc(a.x * CELL, a.y * CELL, r, 0, Math.PI * 2);
    c.fill();
  }
  const s = agentById.get(selectedId);
  if (s && s.alive) {
    c.strokeStyle = '#ffffff';
    c.lineWidth = 1.5;
    c.beginPath();
    c.arc(s.x * CELL, s.y * CELL, 8 + s.realm * 1.3, 0, Math.PI * 2);
    c.stroke();
    c.lineWidth = 1;
  }
}

function agentStats() {
  const byRealm = [0, 0, 0, 0];
  const byK = [0, 0, 0, 0, 0];
  for (const a of agents) { byRealm[a.realm]++; if (a.realm >= 1) byK[a.k - 1]++; }
  return [
    `修士 ${agents.length} 人：${REALMS.map((n, i) => `${n} ${byRealm[i]}`).join('　')}`,
    `筑基以上的灵根分布：${['单', '双', '三', '四', '五'].map((n, i) => `${n} ${byK[i]}`).join('　')}`,
    `累计死亡：寿终 ${deathStats.old}　被杀 ${deathStats.killed}　突破失败身死 ${deathStats.breakthrough}`,
  ];
}

hooks.init.push(initAgents);
hooks.step.push(stepAgents);
hooks.draw.push(drawAgents);
hooks.stats.push(agentStats);
