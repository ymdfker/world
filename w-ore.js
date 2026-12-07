// 世界模拟 · 矿材（炼器材料，与炼器台的 10 种材料一致）
// 规则：灵脉附近会凝出与灵脉属性相合的矿材；越珍贵（灵容越高）的越少见
//       谁走到跟前谁能采，随身最多 8 份；被杀归凶手，坐化掉落原地
const ORE_CAP = 70;
const ORE_SPAWN = 0.06;      // 每条灵脉每月长出矿材的概率
const ORE_BAG_MAX = 8;
const ORES_BY_ELEM = [0, 1, 2, 3, 4].map((e) => Forge.MATERIALS
  .filter((m) => m.aff.indexOf(Math.max(...m.aff)) === e && Math.max(...m.aff) > 0)
  .map((m) => ({ id: m.id, w: 1 / m.cap })));
let ores = [];
const oreStats = { mined: 0 };

function pickOre(e) {
  const l = ORES_BY_ELEM[e];
  const tot = l.reduce((s, o) => s + o.w, 0);
  let r = rand() * tot;
  for (const o of l) { if ((r -= o.w) <= 0) return o.id; }
  return l[l.length - 1].id;
}
function spawnOres() {
  if (ores.length >= ORE_CAP) return;
  for (const v of world.veins) {
    if (rand() > ORE_SPAWN) continue;
    const ang = rand(0, Math.PI * 2), d = rand(2, 9);
    const x = Math.round(v.x + Math.cos(ang) * d), y = Math.round(v.y + Math.sin(ang) * d);
    if (!inMap(x, y) || ores.some((o) => o.x === x && o.y === y)) continue;
    ores.push({ x, y, id: pickOre(v.e), n: randInt(1, 3) });
  }
}
const oreUnits = (a) => a.ores.reduce((s, o) => s + o.n, 0);
function addOre(a, id, n) {
  const have = a.ores.find((o) => o.id === id);
  if (have) have.n += n; else a.ores.push({ id, n });
}
function mine(a) {
  for (let i = ores.length - 1; i >= 0; i--) {
    const o = ores[i];
    if (Math.abs(o.x + 0.5 - a.x) > 1.2 || Math.abs(o.y + 0.5 - a.y) > 1.2) continue;
    const room = ORE_BAG_MAX - oreUnits(a);
    if (room <= 0) return;
    const take = Math.min(room, o.n);
    addOre(a, o.id, take);
    o.n -= take;
    oreStats.mined += take;
    if (o.n <= 0) ores.splice(i, 1);
  }
}

// 接入行为：能炼器的人（筑基以上）会被矿材吸引
const _herbLure = herbLure;
herbLure = (a, x, y) => {
  let v = _herbLure(a, x, y);
  if (a.realm >= 1 && oreUnits(a) < ORE_BAG_MAX) {
    for (const o of ores) if (Math.abs(o.x - x) <= 1 && Math.abs(o.y - y) <= 1) v += o.n * Forge.matById[o.id].cap * 0.8;
  }
  return v;
};
const _extraCandidates = extraCandidates;
extraCandidates = (a, tryCell) => {
  _extraCandidates(a, tryCell);
  if (a.realm < 1 || oreUnits(a) >= ORE_BAG_MAX) return;
  const vis = REALM_VISION[a.realm];
  let n = 0;
  for (const o of ores) {
    if (n >= 3) break;
    if (Math.hypot(o.x - a.x, o.y - a.y) <= vis) { tryCell(o.x, o.y); n++; }
  }
};
agentMonthHooks.push(mine);
deathHooks.push((a, killer) => {
  if (!a.ores || !a.ores.length) return;
  if (killer) for (const o of a.ores) addOre(killer, o.id, o.n);
  else for (const o of a.ores) ores.push({ x: Math.floor(a.x), y: Math.floor(a.y), id: o.id, n: o.n });
  a.ores = [];
});
const _newAgentOre = newAgent;
newAgent = function (...args) { const a = _newAgentOre(...args); a.ores = []; return a; };

hooks.init.push(() => {
  ores = []; oreStats.mined = 0;
  for (const a of agents) if (!a.ores) a.ores = [];
  for (let i = 0; i < 40; i++) spawnOres();
});
hooks.step.push(spawnOres);
hooks.draw.push((c) => {
  for (const o of ores) {
    const m = Forge.matById[o.id];
    const e = m.aff.indexOf(Math.max(...m.aff));
    c.fillStyle = `rgb(${ELEM_RGB[e].join(',')})`;
    c.strokeStyle = '#0d0f14';
    const s = 3 + o.n;
    c.fillRect(o.x * CELL + 5 - s / 2, o.y * CELL + 5 - s / 2, s, s);
    c.strokeRect(o.x * CELL + 5 - s / 2, o.y * CELL + 5 - s / 2, s, s);
  }
});
hooks.stats.push(() => [`矿材：地上 ${ores.length} 处　随身 ${agents.reduce((s, a) => s + (a.ores ? oreUnits(a) : 0), 0)} 份　累计开采 ${oreStats.mined} 份`]);
