// 世界模拟 · 斗法：每一场都用斗法核心（duel-core.js）结算
// 修士 → 斗法者：
//   可调动灵力 = 灵力储量（上限由修为决定，打坐从灵气场回灵），按窍穴属性分到各属性；斗法只耗灵力，不耗修为
//   守恒：斗法中用掉的灵力（含法宝放出的）按属性散回斗法所在地的灵气场
//   单位换算：灵气场 1 点 = 斗法中 MANA_TO_DUEL 点灵力（斗法用功法原型的物理单位；标定值）
//   神识 = 40 + 60 × 境界；肉身 = 100 + 金丹灵气（结丹后灵气融于骨肉）
//   功法：攻击类取最好的一门（效率 = 品质 × 熟练），身法取最好的一门
//   法宝：远攻器、遁器用器中自存灵力；守地阵在阵旁才起作用
//   法宝灵力靠修士每月从自身灌注（耗自己的灵气）
const duelStats = { fights: 0, deaths: 0, escapes: 0, imagined: 0, evals: 0, returned: 0 };

function bestTech(a, wantBody) {
  let best = null, bv = -1;
  for (const k of a.techs || []) {
    const t = techRegistry.get(k.id);
    if (!t || !canUseTech(a, t) || (t.type === 'body') !== wantBody) continue;
    const v = t.q * k.mastery;
    if (v > bv) { bv = v; best = { t, eff: v }; }
  }
  return best;
}
function insOf(it) { return it.ins && it.ins[0]; }
function artForDuel(it) {
  const ins = insOf(it);
  if (!ins || !(it.stored > 0.5)) return null;
  if (it.template === 'emit') return { kind: 'emit', amount: ins.amount, e: it.storedE, stored: it.stored, cost: Forge.runCost(it, ins.amount), ref: it };
  if (it.template === 'force') return { kind: 'force', accel: (ins.flow * FORCE_K * it.quality) / (60 + it.mass), stored: it.stored, cost: Forge.runCost(it, ins.flow * 0.15), ref: it };
  return null;
}
const FORCE_K = 3600;
const MANA_TO_DUEL = 40;

function agentFighter(a, killIntent, opts = {}) {
  const pool = Math.max(0, a.mana || 0) * MANA_TO_DUEL;
  const atkT = opts.noAtkTech ? null : bestTech(a, false);
  const bodyT = opts.noBodyTech ? null : bestTech(a, true);
  const atk = opts.forceAtk || (atkT ? { eff: atkT.eff, e: atkT.t.type === 'strike' ? atkT.t.e : -1, combo: atkT.t.type === 'combo' } : null);
  const body = opts.forceBody || (bodyT ? { eff: bodyT.eff } : null);
  const arts = [];
  for (const it of a.arts || []) {
    if (opts.withoutItem === it) continue;
    const d = artForDuel(it);
    if (d) arts.push(d);
  }
  if (opts.withItem) { const d = artForDuel(opts.withItem); if (d) arts.push(d); }
  let formation = null, home = false;
  const fm = opts.formation !== undefined ? opts.formation : a.formation;
  if (fm && fm.item && fm.item.stored > 0.5 && (opts.atHome || Math.hypot(fm.x - a.x, fm.y - a.y) < 4)) {
    const ins = insOf(fm.item);
    formation = { amount: ins.amount, e: fm.item.storedE, stored: fm.item.stored, cost: Forge.runCost(fm.item, ins.amount), period: ins.period || 1.2, ref: fm.item };
    home = true;
  }
  return {
    id: a.id, agent: a, counts: a.counts, pools: a.counts.map((c) => (pool * c) / XUE),
    S: shenshiOf(a), hpMax: 100 + (a.core || 0), aggr: a.traits.aggr, caution: a.traits.caution, killIntent,
    atk, body,
    arts, formation, home, wuxing: params.wuxing,
  };
}

// 把斗法中的消耗落到人身上
function applyDuel(res, fighters) {
  res.states.forEach((s, i) => {
    const f = fighters[i], a = f.agent;
    const spentWorld = Math.max(0, s.spent) / MANA_TO_DUEL;
    a.mana = Math.max(0, (a.mana || 0) - spentWorld);
    // 法宝、阵放出去的灵力
    let artWorld = 0;
    for (let k = 0; k < f.arts.length; k++) { artWorld += Math.max(0, f.arts[k].ref.stored - s.arts[k].stored) / MANA_TO_DUEL; f.arts[k].ref.stored = s.arts[k].stored; }
    if (f.formation && s.formation) { artWorld += Math.max(0, f.formation.ref.stored - s.formation.stored) / MANA_TO_DUEL; f.formation.ref.stored = s.formation.stored; }
    // 守恒：散回斗法所在地的灵气场（按此人的灵根属性比例）
    const back = spentWorld + artWorld;
    if (back > 0) {
      const cx = Math.floor(a.x), cy = Math.floor(a.y);
      for (let e = 0; e < 5; e++) if (a.counts[e]) deposit(cx, cy, e, (back * a.counts[e]) / XUE);
      duelStats.returned += back;
    }
  });
}

resolveFight = (A, D, killA, killD) => {
  const fa = A.map((c, i) => agentFighter(c, i === 0 ? killA : 0.2));
  const fd = D.map((c, i) => agentFighter(c, i === 0 ? killD : 0.2));
  const res = Duel.duel(fa, fd, rand);
  applyDuel(res, [...fa, ...fd]);
  duelStats.fights++;
  const attWin = res.winner === 0;
  const lose = attWin ? fd : fa;
  if (res.loserDied) duelStats.deaths++; else duelStats.escapes++;
  const alliesDead = [];
  res.states.forEach((s, i) => { const f = [...fa, ...fd][i]; if (s.dead && f !== lose[0]) alliesDead.push(f.agent); });
  return { attWin, loserDied: res.loserDied, alliesDead };
};

// 动手前心中推演：按双方现状模拟一场（不真的消耗）；谨慎的人要推演两次都赢才动手
judgeAttack = (a, b) => {
  const A = gatherSide(a, b, true), D = gatherSide(b, a, false);
  const tries = a.traits.caution > 0.6 ? 2 : 1;
  for (let i = 0; i < tries; i++) {
    duelStats.imagined++;
    const r = Duel.duel(A.map((c) => agentFighter(c, 0.5)), D.map((c) => agentFighter(c, 0.15)), rand);
    if (r.winner !== 0) return false;
  }
  return true;
};

// 每月用自身灵力给法宝、阵灌注（灵力很快就能回满）
function chargeArts(a) {
  const items = [...(a.arts || [])];
  if (a.formation && a.formation.item && !items.includes(a.formation.item)) items.push(a.formation.item);
  const e = dominantElem(a);
  for (const it of items) {
    if (it.template === 'none') continue;
    if (it.storedE !== undefined && it.storedE !== e) { it.stored = 0; }
    it.storedE = e;
    const cap = it.capByElem[e];
    it.stored = it.stored || 0;
    if (it.stored >= cap) continue;
    const amt = Math.min((cap - it.stored) / MANA_TO_DUEL, (a.mana || 0) * 0.5); // 灵气场单位
    a.mana -= amt;
    it.stored += amt * MANA_TO_DUEL;
  }
}
agentMonthHooks.push(chargeArts);

hooks.init.push(() => { Object.assign(duelStats, { fights: 0, deaths: 0, escapes: 0, imagined: 0, evals: 0, returned: 0 }); techValCache.clear(); });
hooks.stats.push(() => [`斗法（按斗法核心结算）：${duelStats.fights} 场　败者身死 ${duelStats.deaths}　败者逃脱 ${duelStats.escapes}　动手前推演 ${duelStats.imagined} 次　法宝/功法实测 ${duelStats.evals} 场　斗法散回天地的灵力 ${Math.round(duelStats.returned)}`]);

// ---------- 实测：法宝、功法值多少，不再用主观系数 ----------
// 带着（灌满灵力的）法宝 / 学成（熟练）的功法，与"没有它的自己"斗法 3 场：胜 +1 负 −1，再加上伤害差（以肉身计）
function duelGain(a, optsWith, optsWithout, n = 3) {
  let g = 0;
  for (let i = 0; i < n; i++) {
    const fa = agentFighter(a, 0.3, optsWith), fb = agentFighter(a, 0.3, optsWithout);
    const r = Duel.duel([fa], [fb], rand);
    const s = r.states[0];
    g += (r.winner === 0 ? 1 : -1) + (s.dealt - s.taken) / fa.hpMax;
  }
  duelStats.evals += n;
  return g / n;
}
function chargedClone(a, it) { const e = dominantElem(a); return { ...it, stored: it.capByElem[e], storedE: e }; }
function itemValue(a, it) {
  const key = `${a.id}:${a.realm}`;
  if (it._val && it._val.key === key) return it._val.v;
  let v = 0;
  if (it.template === 'emit' || it.template === 'force') v = duelGain(a, { withItem: chargedClone(a, it), withoutItem: it }, { withoutItem: it });
  else if (it.template === 'formation') v = duelGain(a, { formation: { x: a.x, y: a.y, item: chargedClone(a, it) }, atHome: true }, { formation: null });
  it._val = { key, v };
  return v;
}
const techValCache = new Map();
function techValue(a, t) {
  const key = `${a.id}:${a.realm}:${t.id}`;
  if (techValCache.has(key)) return techValCache.get(key);
  let v;
  if (t.type === 'body') v = duelGain(a, { forceBody: { eff: t.q } }, { noBodyTech: true });
  else v = duelGain(a, { forceAtk: { eff: t.q, e: t.type === 'strike' ? t.e : -1, combo: t.type === 'combo' } }, { noAtkTech: true });
  techValCache.set(key, v);
  if (techValCache.size > 20000) techValCache.clear();
  return v;
}
