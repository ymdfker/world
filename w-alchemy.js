// 世界模拟 · 炼丹（用的就是丹房那套规则核心 alchemy-core.js）
// 修士行为（个体层面，无"丹师"设定）：
//   筑基以上、手里有两株以上灵药时，偶尔开炉
//   有用得上的丹方就照着炼（偶尔改动一点），没有就拿手头的药随意配伍、随意定火候去试
//   成丹后按"这丹对自己灵根有多大用"评价；比记得的更好就记下来（丹方）；炸炉则损失灵气
//   服丹：受耐药限制；丹毒拖慢修炼并慢慢排出；寒热伤经脉折损寿元
//   传承：师父每年把最好的丹方传给徒弟；至交偶尔互传；杀人可能夺得对方丹方
const RECIPE_MAX = 5;
const alchemyStats = { attempts: 0, exploded: 0, pills: 0, eaten: 0 };
const recipeRegistry = new Map(); // 丹方指纹 → { key, origin, year, label, kind }
let alchemyLog = [];

const shenshiOf = (a) => 40 + 60 * a.realm;
function recipeKey(r) {
  return r.herbs.map((h) => `${h.sp}${h.n}`).sort().join('+') + `|${r.fire1}/${r.t1}|${r.fire2}/${r.tc}`;
}
function recipeText(r) {
  const herbs = r.herbs.map((h) => `${Alchemy.herbById[h.sp].name}×${h.n}`).join('、');
  return `${herbs}；火力 ${r.fire1} 炼 ${r.t1} 秒，转火力 ${r.fire2} 再 ${r.tc} 秒收丹`;
}

// 包里各药种可用份数
function bagUnits(a) {
  const m = {};
  for (const h of a.bag) m[h.sp] = (m[h.sp] || 0) + herbUnits(h);
  return m;
}
function canUse(a, r) {
  const u = bagUnits(a);
  return r.herbs.every((h) => (u[h.sp] || 0) >= h.n);
}
function takeHerbs(a, r) {
  for (const need of r.herbs) {
    let left = need.n;
    for (let i = a.bag.length - 1; i >= 0 && left > 0; i--) {
      if (a.bag[i].sp !== need.sp) continue;
      left -= herbUnits(a.bag[i]);
      a.bag.splice(i, 1);
    }
  }
}

function randomRecipe(a) {
  const u = bagUnits(a);
  const sps = Object.keys(u).sort(() => rand() - 0.5).slice(0, randInt(1, 3));
  return {
    herbs: sps.map((sp) => ({ sp, n: randInt(1, Math.min(3, u[sp])) })),
    fire1: randInt(10, 32), t1: randInt(20, 70), fire2: randInt(8, 22), tc: randInt(10, 40),
  };
}
function mutate(r) {
  const m = JSON.parse(JSON.stringify(r));
  const k = randInt(0, 3);
  if (k === 0) m.fire1 = Math.max(6, Math.min(36, m.fire1 + randInt(-4, 4)));
  if (k === 1) m.t1 = Math.max(10, Math.min(90, m.t1 + randInt(-10, 10)));
  if (k === 2) m.fire2 = Math.max(4, Math.min(30, m.fire2 + randInt(-4, 4)));
  if (k === 3) m.tc = Math.max(5, Math.min(60, m.tc + randInt(-8, 8)));
  return m;
}

// 跑一炉（丹房规则）
function brew(a, r) {
  const f = Alchemy.newFurnace({ shenshi: shenshiOf(a) });
  for (const h of r.herbs) Alchemy.addHerb(f, h.sp, h.n);
  f.fire = r.fire1;
  const dt = 0.25;
  for (let t = 0; t < r.t1; t += dt) { Alchemy.step(f, dt); if (f.exploded) return { exploded: true }; }
  f.fire = r.fire2;
  for (let t = 0; t < r.tc; t += dt) { Alchemy.step(f, dt); if (f.exploded) return { exploded: true }; }
  return Alchemy.condense(f);
}

function learnRecipe(a, r, score, from) {
  const key = recipeKey(r);
  const have = a.recipes.find((x) => x.key === key);
  if (have) { if (!from) have.score = have.score * 0.5 + score * 0.5; return false; } // 亲手炼过才更新评价
  a.recipes.push({ ...r, key, score, origin: r.origin || a.name, from: from || null });
  a.recipes.sort((x, y) => y.score - x.score);
  if (a.recipes.length > RECIPE_MAX) a.recipes.length = RECIPE_MAX;
  return true;
}

function tryAlchemy(a) {
  if (a.isPlayer) return; // 玩家亲手炼丹
  if (a.realm < 1 || a.bag.length < 2) return;
  if (rand() > 1 / 24) return; // 平均两年开一次炉
  const usable = a.recipes.filter((r) => canUse(a, r));
  let r, explore = false;
  if (usable.length && rand() < 0.75) {
    r = rand() < 0.3 ? mutate(usable[0]) : usable[0];
    r.origin = usable[0].origin;
    explore = r !== usable[0];
  } else { r = randomRecipe(a); explore = true; }
  if (!canUse(a, r)) return;
  takeHerbs(a, r);
  alchemyStats.attempts++;
  const res = brew(a, r);
  if (res.exploded) {
    alchemyStats.exploded++;
    a.qi *= 0.85;
    if (a.realm >= 2) logEvent(`${a.name} 开炉炼丹，炸炉，元气受损`, a);
    return;
  }
  if (!res.ok) return;
  const p = res.pill;
  const per = Alchemy.takePill(p, a.counts).net;
  const score = per * p.count;
  alchemyStats.pills += p.count;
  if (per > 0) for (let i = 0; i < p.count; i++) a.pills.push(p);
  // 记下更好的做法
  const sameHerbs = a.recipes.find((x) => x.herbs.map((h) => h.sp).sort().join() === r.herbs.map((h) => h.sp).sort().join());
  if (score > 0 && (!sameHerbs || score > sameHerbs.score)) {
    if (sameHerbs && explore) a.recipes.splice(a.recipes.indexOf(sameHerbs), 1);
    const isNew = learnRecipe(a, r, score);
    const key = recipeKey(r);
    if (isNew && !recipeRegistry.has(key)) {
      recipeRegistry.set(key, { key, origin: a.name, year: Math.floor(world.tick / 12), label: p.label, kind: p.kind, text: recipeText(r) });
      if (p.purity >= 0.9 && per >= 15) logEvent(`${a.name} 摸索出新丹方，炼成「${p.kind}」丹（${recipeText(r)}）`, a, true);
    }
  }
}

function eatPills(a) {
  if (!a.pills.length || (a.tolerance || 0) > 0.3) return;
  const p = a.pills.shift();
  const r = Alchemy.takePill(p, a.counts);
  a.qi += r.gained / (1 + (a.tolerance || 0));
  a.toxin = (a.toxin || 0) + r.toxin;
  a.life -= r.harm * 0.1; // 寒热伤经脉，折损寿元
  a.tolerance = (a.tolerance || 0) + 1;
  alchemyStats.eaten++;
}

absorbFactor = (a) => 1 / (1 + (a.toxin || 0) / 40);

// ---------- 传承 ----------
function teachRecipes() {
  for (const a of agents) {
    const m = liveMaster(a);
    if (m && m.recipes.length && rand() < 0.5) {
      const r = m.recipes[0];
      if (learnRecipe(a, r, r.score * 0.5, m.name)) a.recipesFromMaster = (a.recipesFromMaster || 0) + 1; // 先信师父几分
    }
    // 至交偶尔互传
    if (a.recipes.length && rand() < 0.1) {
      for (const [id, v] of a.trust) {
        if (v < 0.7) continue;
        const b = agentById.get(id);
        if (b && b.alive && b.realm >= 1 && getTrust(b, a) > 0.7) { learnRecipe(b, a.recipes[0], a.recipes[0].score * 0.3, a.name); break; }
      }
    }
  }
}

// 杀人夺丹方、丹药
deathHooks.push((a, killer) => {
  if (!killer) return;
  if (a.pills && a.pills.length) killer.pills.push(...a.pills);
  if (a.recipes && a.recipes.length && rand() < 0.5) learnRecipe(killer, a.recipes[0], a.recipes[0].score * 0.3, a.name + '（夺）');
});
carriedExtra = ((prev) => (a) => prev(a) + (a.pills ? a.pills.reduce((s, p) => s + p.total * 0.5, 0) : 0))(carriedExtra);

const _newAgentAlc = newAgent;
newAgent = function (...args) { const a = _newAgentAlc(...args); a.recipes = []; a.pills = []; a.toxin = 0; return a; };
agentMonthHooks.push((a) => {
  a.toxin = Math.max(0, (a.toxin || 0) * 0.98);
  tryAlchemy(a);
  eatPills(a);
});

// ---------- 观察 ----------
function recipeSpread() {
  // 每个丹方现在有多少活人掌握
  const count = new Map();
  for (const a of agents) for (const r of a.recipes) count.set(r.key, (count.get(r.key) || 0) + 1);
  return [...count.entries()].map(([key, n]) => ({ ...recipeRegistry.get(key), key, n })).filter((x) => x.origin).sort((x, y) => y.n - x.n);
}
function alchemyStatsLines() {
  const holders = agents.filter((a) => a.recipes.length).length;
  const spread = recipeSpread();
  const top = spread[0];
  const best = agents.filter((a) => a.recipes.length).sort((x, y) => y.recipes[0].score - x.recipes[0].score)[0];
  return [
    `炼丹：开炉 ${alchemyStats.attempts} 次　炸炉 ${alchemyStats.exploded}　成丹 ${alchemyStats.pills} 颗　服丹 ${alchemyStats.eaten}　掌握丹方者 ${holders} 人　世上丹方 ${recipeRegistry.size} 种`,
    top ? `流传最广的丹方：${top.origin} 所创「${top.kind}」，${top.n} 人掌握` : '流传最广的丹方：暂无',
    best ? `丹道最高：${best.name}（${REALMS[best.realm]}）「${best.recipes[0].key.split('|')[0]}」评分 ${best.recipes[0].score.toFixed(0)}` : '',
  ].filter(Boolean);
}

hooks.init.push(() => {
  Object.assign(alchemyStats, { attempts: 0, exploded: 0, pills: 0, eaten: 0 });
  recipeRegistry.clear();
  for (const a of agents) { a.recipes = a.recipes || []; a.pills = a.pills || []; a.toxin = a.toxin || 0; }
});
hooks.step.push(() => { if (world.tick % 12 === 6) teachRecipes(); });
hooks.stats.push(alchemyStatsLines);
