// 世界模拟 · 灵药
// 规则：
//   灵脉周围灵气足够处会长出该属性灵药；灵药生长时从所在格吸收灵气（与修士争资源），年份越久药力越强
//   谁走到跟前谁能采：贪心者见了就采；不贪心者愿意等它长成——但附近有外人时怕被抢先，会提前采
//   服用：只有与自己灵根同属性的部分能吸收，其余散回天地 → 同一株灵药对不同灵根的人价值不同
//   耐药：短时间内连服，药效递减；耐药随时间消退 → 灵药不宜连吃，于是会攒着
//   随身灵药会招人抢；被杀时归凶手，坐化时掉在原地重新成为野生灵药
const HERB_CAP = 260;          // 世上同时存在的野生灵药上限
const HERB_SPAWN = 0.45;       // 每条灵脉每月长出新灵药的概率
const HERB_DRAW = 0.04;        // 每月从所在格吸收的灵气比例
const HERB_MAXP = 300;         // 药力上限
const BAG_MAX = 10;
const TOLERANCE_DECAY = 0.6;   // 耐药每年消退

let herbs = [];                // 野生 { id, x, y, e, p, age }
let herbNextId = 1;
const herbStats = { harvested: 0, consumed: 0, wasted: 0, ages: [], bestAge: 0 };

// 对某人而言，一株某属性灵药能吸收的比例
function herbValueFor(a, e) { return Math.min(1, 1.5 * a.eff[e] + 0.1); }
function herbWorth(a, h) { return h.p * herbValueFor(a, h.e); }

// 药种：与丹房的 12 种基础草药一致，按灵脉属性长出主属性相同的药种
const SPECIES_BY_ELEM = [0, 1, 2, 3, 4].map((e) => Alchemy.HERBS.filter((h) => h.q.indexOf(Math.max(...h.q)) === e).map((h) => h.id));
function pickSpecies(e) { const l = SPECIES_BY_ELEM[e]; return l[randInt(0, l.length - 1)]; }
// 一株灵药折合丹房里的几份药（药力越足份数越多）
function herbUnits(h) { return Math.max(1, Math.min(4, Math.round(h.p / 12))); }

function spawnHerbs() {
  if (herbs.length >= HERB_CAP) return;
  for (const v of world.veins) {
    if (rand() > HERB_SPAWN) continue;
    const ang = rand(0, Math.PI * 2), d = rand(1.5, 8);
    const x = Math.round(v.x + Math.cos(ang) * d), y = Math.round(v.y + Math.sin(ang) * d);
    if (!inMap(x, y) || fieldAt(x, y, v.e) < 0.5) continue;
    if (herbs.some((h) => h.x === x && h.y === y)) continue;
    herbs.push({ id: herbNextId++, x, y, e: v.e, p: 1, age: 0, sp: pickSpecies(v.e) });
  }
}

function growHerbs() {
  for (const h of herbs) {
    h.age += 1 / 12;
    if (h.p < HERB_MAXP) h.p += absorbFrom(h.x, h.y, h.e, fieldAt(h.x, h.y, h.e) * HERB_DRAW);
  }
}

// ---------- 采摘 ----------
function strangerNear(a, r) {
  let found = false;
  forNear(a.x, a.y, r, (c) => {
    if (found || c === a) return;
    if (getTrust(a, c) < 0.3 && liveMaster(a) !== c && liveMaster(c) !== a) found = true;
  });
  return found;
}

function harvest(a) {
  for (let i = herbs.length - 1; i >= 0; i--) {
    const h = herbs[i];
    if (Math.abs(h.x + 0.5 - a.x) > 1.2 || Math.abs(h.y + 0.5 - a.y) > 1.2) continue;
    const patience = a.isPlayer ? (a.harvestAge ?? 1) : 1 + (1 - a.traits.greed) * 12; // 愿意等几年（玩家自定）
    const contested = strangerNear(a, 5);
    if (h.age < 1 || (h.age < patience && !contested)) continue;
    herbs.splice(i, 1);
    a.bag.push(h);
    herbStats.harvested++;
    herbStats.ages.push({ age: h.age, contested, inGroup: typeof groupOf !== 'undefined' && groupOf.has(a.id) });
    if (herbStats.ages.length > 400) herbStats.ages.shift();
    if (h.age > herbStats.bestAge) herbStats.bestAge = h.age;
    if (h.age >= 30) logEvent(`${a.name} 采得 ${Math.floor(h.age)} 年${ELEMENTS[h.e]}属性灵药（药力 ${Math.round(h.p)}）`, a, h.age >= 60);
  }
}

// ---------- 服用 ----------
function consume(a, h) {
  const v = herbValueFor(a, h.e);
  const got = (h.p * v) / (1 + (a.tolerance || 0)); // 耐药：药效打折
  a.tolerance = (a.tolerance || 0) + 1;
  a.qi += got;
  deposit(Math.floor(a.x), Math.floor(a.y), h.e, h.p - got); // 吸收不了的散回天地
  herbStats.consumed++;
  if (v < 0.3) herbStats.wasted++;
}

function manageBag(a) {
  if (!a.bag.length) return;
  for (const h of a.bag) h.held = (h.held || 0) + 1 / 12;
  // 耐药基本消退后，才服用一株对自己最有用的（价值比例 ≥ 0.3）
  if ((a.tolerance || 0) > 0.3) return;
  let best = -1, bv = 0.3;
  a.bag.forEach((h, i) => { const v = herbValueFor(a, h.e); if (v >= bv) { bv = v; best = i; } });
  if (best >= 0) consume(a, a.bag.splice(best, 1)[0]);
  // 用不上的拿了太久（10 年）或包满了：自己勉强服下
  for (let i = a.bag.length - 1; i >= 0; i--) {
    if (a.bag[i].held > 10 || a.bag.length > BAG_MAX) consume(a, a.bag.splice(i, 1)[0]);
  }
}

// ---------- 接入修士行为 ----------
herbLure = (a, x, y) => {
  let v = 0;
  for (const h of herbs) {
    if (Math.abs(h.x - x) <= 1 && Math.abs(h.y - y) <= 1) v += herbWorth(a, h) * 0.1;
  }
  return v;
};
extraCandidates = (a, tryCell) => {
  const vis = REALM_VISION[a.realm];
  let n = 0;
  for (const h of herbs) {
    if (n >= 4) break;
    if (Math.hypot(h.x - a.x, h.y - a.y) <= vis && herbWorth(a, h) > 5) { tryCell(h.x, h.y); n++; }
  }
};
agentMonthHooks.push((a) => {
  a.tolerance = Math.max(0, (a.tolerance || 0) - TOLERANCE_DECAY / 12);
  harvest(a);
  manageBag(a);
});

carriedExtra = (a) => a.bag.reduce((s, h) => s + h.p * 0.5, 0);
onRobbed = (loser, winner) => {
  // 抢走最值钱的一株
  if (!loser.bag.length) return;
  loser.bag.sort((x, y) => y.p - x.p);
  winner.bag.push(loser.bag.shift());
};
deathHooks.push((a, killer) => {
  if (!a.bag.length) return;
  if (killer) { killer.bag.push(...a.bag); }
  else {
    // 坐化：随身灵药掉在原地
    for (const h of a.bag) { h.x = Math.floor(a.x); h.y = Math.floor(a.y); h.held = 0; herbs.push(h); }
  }
  a.bag = [];
});

// 新人带空包
const _newAgent = newAgent;
newAgent = function (...args) { const a = _newAgent(...args); a.bag = []; return a; };

// ---------- 绘制与统计 ----------
function drawHerbs(c) {
  for (const h of herbs) {
    const [r, g, b] = ELEM_RGB[h.e];
    const s = 1.5 + Math.pow(h.p, 0.35);
    const x = (h.x + 0.5) * CELL, y = (h.y + 0.5) * CELL;
    c.fillStyle = `rgba(${r},${g},${b},0.95)`;
    c.beginPath();
    c.moveTo(x, y - s); c.lineTo(x + s * 0.7, y); c.lineTo(x, y + s); c.lineTo(x - s * 0.7, y);
    c.closePath();
    c.fill();
    if (h.age >= 30) { c.strokeStyle = '#fff'; c.lineWidth = 1; c.stroke(); }
  }
}

function herbStatsLines() {
  const ages = herbStats.ages;
  const avg = (arr) => (arr.length ? (arr.reduce((s, x) => s + x.age, 0) / arr.length).toFixed(1) : '-');
  const carriedN = agents.reduce((s, a) => s + (a.bag ? a.bag.length : 0), 0);
  return [
    `野生灵药 ${herbs.length} 株　随身 ${carriedN} 株　累计采摘 ${herbStats.harvested}　最老采到 ${Math.floor(herbStats.bestAge)} 年`,
    `采摘时平均年份：有外人在旁 ${avg(ages.filter((x) => x.contested))} 年 / 无人争抢 ${avg(ages.filter((x) => !x.contested))} 年`,
    `服用 ${herbStats.consumed} 株，其中勉强服下（大半浪费）${herbStats.wasted} 株`,
  ];
}

hooks.init.push(() => {
  herbs = []; herbNextId = 1;
  Object.assign(herbStats, { harvested: 0, consumed: 0, wasted: 0, ages: [], bestAge: 0 });
  for (const a of agents) if (!a.bag) a.bag = [];
  // 开局：灵脉周围已有一些灵药
  for (let i = 0; i < 60; i++) { spawnHerbs(); for (const h of herbs) { h.age += rand(0, 0.6); } }
  for (const h of herbs) h.p = Math.min(HERB_MAXP, h.age * rand(2, 8));
});
hooks.step.push(() => { spawnHerbs(); growHerbs(); });
hooks.draw.push(drawHerbs);
hooks.stats.push(herbStatsLines);
