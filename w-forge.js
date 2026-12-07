// 世界模拟 · 炼器（用的就是炼器台那套规则核心 forge-core.js）
// 修士行为（个体层面，无"器师"设定）：
//   筑基以上、手里有两份以上矿材时，偶尔开炉炼器；照记得的器方炼，或拿手头材料随意试
//   只会刻最基本的纹路组合：不刻纹（储灵）/ 按键释放（远攻）/ 按键推力（遁走）/ 方墩定时释放（守地）
//   熔点悬殊材料焚毁、纹路太繁复器毁，材料都白费
// 法宝在斗法中的作用（由法宝自身属性推出，斗法是数值结算）：
//   存灵 × 灵导 × 品质 → 增加出手的力量；推力纹 → 败时更易遁走；
//   守地阵（方墩定时释放）布在常驻处 → 在阵旁斗法有加成
const DESIGN_MAX = 4;
const forgeStats = { attempts: 0, burnt: 0, failed: 0, made: 0, formations: 0, looted: 0 };
const designRegistry = new Map();
const TEMPLATES = ['none', 'emit', 'force', 'formation'];
const TEMPLATE_NAME = { none: '储灵器', emit: '远攻器', force: '遁器', formation: '守地阵' };

function designKey(d) {
  return d.parts.map((p) => `${p.id}${p.n}`).sort().join('+') + `|${d.shape}|${d.template}|${d.power}`;
}
function designText(d) {
  return `${d.parts.map((p) => Forge.matById[p.id].name + '×' + p.n).join('、')}，${Forge.SHAPES[d.shape].name.slice(0, 2)}，${TEMPLATE_NAME[d.template]}${d.template !== 'none' ? '（纹力 ' + d.power + '）' : ''}`;
}
function insFor(d, geomHalf) {
  const front = geomHalf * 0.8;
  if (d.template === 'emit') return [{ kind: 'emit', px: front, py: 0, angle: 0, amount: d.power, eshape: 'blade', trigger: 'key', period: 1 }];
  if (d.template === 'force') return [{ kind: 'force', px: -front, py: 0, angle: 0, flow: d.power, trigger: 'key', period: 1 }];
  if (d.template === 'formation') return [{ kind: 'emit', px: front, py: 0, angle: 0, amount: d.power, eshape: 'ball', trigger: 'pulse', period: 1.2 }];
  return [];
}
function realize(a, d) {
  const alloy = Forge.smelt(d.parts);
  if (!alloy.ok) return alloy;
  const g = Forge.SHAPES[d.shape].make(alloy.vol);
  const half = g.shape === 'circle' ? g.radius : g.half;
  return Forge.forge({ parts: d.parts, shape: d.shape, ins: insFor(d, half), shenshi: shenshiOf(a), name: '' });
}

// 法宝对某人的价值：带着它（灌满灵力）与不带它，各与自己的镜像斗法实测（见 w-duel.js 的 itemValue）
function artValue(a, it) { return typeof itemValue === 'function' ? itemValue(a, it) : 0; }
const baseOf = (a) => power(a) / REALM_MULT[a.realm];

const hasOres = (a, parts) => parts.every((p) => (a.ores.find((o) => o.id === p.id)?.n || 0) >= p.n);
function useOres(a, parts) {
  for (const p of parts) { const o = a.ores.find((x) => x.id === p.id); o.n -= p.n; }
  a.ores = a.ores.filter((o) => o.n > 0);
}
function randomDesign(a) {
  const kinds = a.ores.slice().sort(() => rand() - 0.5).slice(0, randInt(1, 3));
  const parts = kinds.map((o) => ({ id: o.id, n: randInt(1, Math.min(3, o.n)) }));
  const template = TEMPLATES[randInt(0, 3)];
  const shape = template === 'formation' ? 'block' : ['rod', 'disc', 'plate'][randInt(0, 2)];
  return { parts, shape, template, power: randInt(4, 20) };
}
function learnDesign(a, d, score, from) {
  const key = designKey(d);
  const have = a.designs.find((x) => x.key === key);
  if (have) { if (!from) have.score = have.score * 0.5 + score * 0.5; return false; }
  a.designs.push({ ...d, key, score, origin: d.origin || a.name });
  a.designs.sort((x, y) => y.score - x.score);
  if (a.designs.length > DESIGN_MAX) a.designs.length = DESIGN_MAX;
  return true;
}

function tryForge(a) {
  if (a.isPlayer) return; // 玩家亲手炼器
  if (a.realm < 1 || oreUnits(a) < 2 || rand() > 1 / 36) return;
  const usable = a.designs.filter((d) => hasOres(a, d.parts));
  let d;
  if (usable.length && rand() < 0.7) { d = { ...usable[0] }; if (rand() < 0.3) d.power = Math.max(2, d.power + randInt(-4, 4)); }
  else d = randomDesign(a);
  if (!hasOres(a, d.parts)) return;
  useOres(a, d.parts);
  forgeStats.attempts++;
  const r = realize(a, d);
  if (!r.ok) {
    if (r.reason.includes('熔点')) forgeStats.burnt++; else forgeStats.failed++;
    return;
  }
  const it = r.item;
  it.template = d.template;
  it.owner = a.id;
  it.maker = a.name;
  it.year = Math.floor(world.tick / 12);
  forgeStats.made++;
  const v = artValue(a, it);
  // 留下最好的几件
  a.arts.push(it);
  a.arts.sort((x, y) => artValue(a, y) - artValue(a, x));
  if (a.arts.length > 3) a.arts.length = 3;
  const score = v;
  const same = a.designs.find((x) => x.template === d.template);
  if (score > 0 && (!same || score > same.score)) {
    learnDesign(a, d, score);
    const key = designKey(d);
    if (!designRegistry.has(key)) {
      designRegistry.set(key, { key, origin: a.name, year: it.year, text: designText(d), template: d.template });
      if (v > 0.8) logEvent(`${a.name} 炼成一件${TEMPLATE_NAME[d.template]}（${designText(d)}），器中可存 ${ELEMENTS[dominantElem(a)]}灵力 ${it.capByElem[dominantElem(a)].toFixed(0)}，斗法实测增益 ${v.toFixed(2)}`, a, v > 1.5);
    }
  }
  // 守地阵：布在常驻处
  if (d.template === 'formation' && (!a.formation || v > a.formation.value)) {
    a.formation = { x: a.tx, y: a.ty, value: v, item: it };
    forgeStats.formations++;
    if (forgeStats.formations <= 3 || v > 1.2) logEvent(`${a.name} 在${nearestPlaceName(a.tx, a.ty)}布下守地阵`, a, true);
  }
}

function nearestPlaceName(x, y) {
  let name = '荒野', bd = 1e9;
  for (const v of world.veins) { const d = Math.hypot(v.x - x, v.y - y); if (d < bd) { bd = d; name = `${ELEMENTS[v.e]}脉`; } }
  return bd < 12 ? name + '旁' : '荒野';
}

// ---------- 参战 ----------
// 法宝在斗法中的作用由斗法核心直接模拟（远攻器放凝形、遁器加速、守地阵定时开火），不再用加成系数

// 杀人夺宝：法宝归凶手；器方可能被夺
deathHooks.push((a, killer) => {
  if (a.formation) a.formation = null;
  if (!killer || !a.arts || !a.arts.length) return;
  const best = a.arts[0];
  killer.arts.push(...a.arts);
  killer.arts.sort((x, y) => artValue(killer, y) - artValue(killer, x));
  if (killer.arts.length > 3) killer.arts.length = 3;
  forgeStats.looted++;
  if (artValue(killer, best) > 0.8) logEvent(`${killer.name} 杀 ${a.name}，夺得其${TEMPLATE_NAME[best.template]}（${best.maker} 所炼）`, killer, true);
  if (a.designs && a.designs.length && rand() < 0.4) learnDesign(killer, a.designs[0], a.designs[0].score * 0.3, a.name + '（夺）');
  a.arts = [];
});
// 旁人眼中的身家：法宝里存着的灵力加上器物本身的灵容
carriedExtra = ((prev) => (a) => prev(a) + (a.arts ? a.arts.reduce((s, it) => s + (it.stored || 0) + it.cap * 0.2, 0) : 0))(carriedExtra);

function teachDesigns() {
  for (const a of agents) {
    const m = liveMaster(a);
    if (m && m.designs && m.designs.length && rand() < 0.4) learnDesign(a, m.designs[0], m.designs[0].score * 0.5, m.name);
  }
}

const _newAgentForge = newAgent;
newAgent = function (...args) { const a = _newAgentForge(...args); a.designs = []; a.arts = []; a.formation = null; return a; };
agentMonthHooks.push(tryForge);

// ---------- 观察 ----------
function designSpread() {
  const count = new Map();
  for (const a of agents) for (const d of a.designs) count.set(d.key, (count.get(d.key) || 0) + 1);
  return [...count.entries()].map(([key, n]) => ({ ...designRegistry.get(key), key, n })).filter((x) => x.origin).sort((x, y) => y.n - x.n);
}
function forgeStatsLines() {
  const owners = agents.filter((a) => a.arts.length).length;
  const forms = agents.filter((a) => a.formation).length;
  const top = designSpread()[0];
  const byT = { none: 0, emit: 0, force: 0, formation: 0 };
  for (const a of agents) for (const it of a.arts) byT[it.template]++;
  return [
    `炼器：开炉 ${forgeStats.attempts}　材料焚毁 ${forgeStats.burnt}　器毁 ${forgeStats.failed}　成器 ${forgeStats.made}　持宝者 ${owners} 人　现存阵 ${forms} 座　夺宝 ${forgeStats.looted} 次`,
    `现存法宝：${Object.entries(byT).map(([k, n]) => `${TEMPLATE_NAME[k]} ${n}`).join('　')}`,
    top ? `流传最广的器方：${top.origin} 所创（${top.text}），${top.n} 人掌握` : '',
  ].filter(Boolean);
}
hooks.init.push(() => {
  Object.assign(forgeStats, { attempts: 0, burnt: 0, failed: 0, made: 0, formations: 0, looted: 0 });
  designRegistry.clear();
  for (const a of agents) { a.designs = a.designs || []; a.arts = a.arts || []; a.formation = null; }
});
hooks.step.push(() => { if (world.tick % 12 === 7) teachDesigns(); });
hooks.draw.push((c) => {
  for (const a of agents) {
    if (!a.formation) continue;
    const f = a.formation, r = 4 * CELL;
    c.strokeStyle = 'rgba(255, 210, 122, 0.55)';
    c.setLineDash([4, 3]);
    c.beginPath(); c.arc(f.x * CELL, f.y * CELL, r, 0, Math.PI * 2); c.stroke();
    c.setLineDash([]);
    c.fillStyle = 'rgba(255, 210, 122, 0.8)';
    c.fillRect(f.x * CELL - 3, f.y * CELL - 3, 6, 6);
  }
});
hooks.stats.push(forgeStatsLines);
