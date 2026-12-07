// 世界模拟 · 人与人：只有个体层面的规则，没有任何"组织/宗门"概念
// 规则：
//   信任：每人对熟人有 -1~1 的信任值，随时间淡忘
//   相处：同属性挨着修炼互相争夺灵气 → 生厌；不冲突且相安无事 → 熟络
//   袭击：贪心 × 对方身上灵气 + 旧怨，且自认有把握（算上双方身边的帮手）→ 可能动手
//   帮手：信任被袭者的人会出手；被帮者感激，信任大增；同仇敌忾者彼此信任增加
//   记仇：死者的亲近之人会记恨凶手
//   庇护与供奉：弱者与不敌视自己的强者相处，会因寻求庇护而生好感；强者会因贪图供奉而对弱者生好感
//   拜师：弱者信任强者、强者也信任弱者 → 拜师；徒弟修炼加速、上缴一成所得
//   趋利避害：选修炼地点时，靠近信任的人和师父，远离仇人与危险的强者
const pairHooks = [];    // 两人相遇时，其他模块可挂入的行为
const CONTACT_R = 2;     // 接触范围（格）
const HELP_R = 5;        // 帮手赶来的范围
const TRUST_DECAY = 0.998;

function getTrust(a, b) { return a.trust.get(b.id) || 0; }
function addTrust(a, b, d) {
  if (a === b) return;
  const v = Math.max(-1, Math.min(1, getTrust(a, b) + d));
  a.trust.set(b.id, v);
}
function liveMaster(a) {
  const m = a.master ? agentById.get(a.master) : null;
  return m && m.alive ? m : null;
}
function shareElement(a, b) {
  for (let e = 0; e < 5; e++) if (a.eff[e] > 0.05 && b.eff[e] > 0.05) return true;
  return false;
}
// 身上可抢的东西（灵药模块会加入随身灵药）
let carriedExtra = (a) => 0;
function carried(a) { return a.qi + a.dantian * 0.3 + a.core * 0.3 + carriedExtra(a); }
let onRobbed = (loser, winner) => {};

// 拜师后上缴一成
payTribute = (a, got) => {
  const m = liveMaster(a);
  if (!m || got <= 0) return got;
  const t = got * 0.1;
  m.qi += t;
  return got - t;
};

// 选地点时的社会考量（乘到灵气收益上）
socialFactor = (a, x, y) => {
  let ally = 0, danger = 0;
  const pa = power(a);
  const m = liveMaster(a);
  if (m && Math.hypot(m.x - x, m.y - y) < 4) ally += 0.6;
  forNear(x, y, 5, (c) => {
    if (c === a) return;
    const t = getTrust(a, c);
    if (t > 0.3) ally += 0.25 * t;
    const pc = power(c);
    if (t < -0.2) danger += 0.5 * Math.min(4, pc / pa) * -t;
    else if (t < 0.1 && pc > pa * 2 && c.traits.aggr > 0.4) danger += 0.15 * Math.min(4, pc / pa) * a.traits.caution;
  });
  return (1 + Math.min(1.5, ally)) / (1 + danger);
};

// ---------- 斗法 ----------
function gatherSide(principal, opponent, isAttacker) {
  const side = [principal];
  forNear(principal.x, principal.y, HELP_R, (c) => {
    if (c === principal || c === opponent) return;
    const tp = getTrust(c, principal), to = getTrust(c, opponent);
    const isMaster = liveMaster(principal) === c || liveMaster(c) === principal;
    // 袭击方只有关系很铁的人愿意跟着动手；防守方，信任者就会护着
    const willing = isAttacker ? (tp > 0.5 && to < 0.2) : ((tp > 0.3 || isMaster) && tp > to);
    if (willing) side.push(c);
  });
  return side;
}
// 属性克制倍率（五行模块覆盖）
let matchup = (c, foe) => 1;
// 败者脱身的机会（法宝、身法等模块覆盖）
let escapeChance = (loser, winner) => 0;
const fightHooks = []; // (winner, loser, died)
const sidePower = (side, foe) => side.reduce((s, c, i) => s + power(c) * matchup(c, foe) * (i === 0 ? 1 : 0.7), 0);

// 斗法结算（斗法模块覆盖；为空时用旧的数值比较）
let resolveFight = null;   // (A, D, killIntentA, killIntentD) => { attWin, loserDied, alliesDead: [] }
let judgeAttack = null;    // (a, b, A, D, killIntent) => 是否有把握

function fight(att, def) {
  const A = gatherSide(att, def, true);
  const D = gatherSide(def, att, false);
  // 下不下死手：看袭击者的好斗程度与仇怨；防守方一般只求击退
  const killA = Math.min(0.9, att.traits.aggr * 0.6 + Math.max(0, -getTrust(att, def)) * 0.5);
  const killD = 0.15;
  let attWin, ratio = 1, res = null;
  if (resolveFight) {
    res = resolveFight(A, D, killA, killD);
    attWin = res.attWin;
  } else {
    const pa = sidePower(A, def) * rand(0.7, 1.3);
    const pd = sidePower(D, att) * rand(0.7, 1.3);
    attWin = pa > pd;
    ratio = Math.max(pa, pd) / Math.max(1, Math.min(pa, pd));
  }
  const [W, L] = attWin ? [A, D] : [D, A];
  const winner = W[0], loser = L[0];

  // 恩怨
  for (const l of L) for (const w of W) addTrust(l, w, -0.5);
  for (const w of W) for (const l of L) addTrust(w, l, -0.2);
  for (const x of D) for (const y of D) if (x !== y) addTrust(x, y, 0.25); // 患难与共
  for (const x of A) for (const y of A) if (x !== y) addTrust(x, y, 0.1);
  for (const h of D.slice(1)) addTrust(def, h, 0.35);                     // 被救者感激
  // 旁观者对挑事者的看法变差
  forNear(att.x, att.y, 8, (c) => { if (!A.includes(c) && !D.includes(c)) addTrust(c, att, -0.05); });

  let died = false;
  const killIntent = attWin ? killA : killD;
  if (res) for (const x of res.alliesDead) if (x.alive && x !== loser) die(x, 'killed', winner);
  if (res ? res.loserDied : ratio > 2 && rand() < killIntent && rand() >= escapeChance(loser, winner)) {
    // 败者身死，亲近之人记仇
    forNear(loser.x, loser.y, REALM_VISION[3], (c) => {
      if (c !== loser && getTrust(c, loser) > 0.4) addTrust(c, winner, -0.6);
    });
    die(loser, 'killed', winner);
    died = true;
  } else {
    const take = loser.qi * 0.3;
    loser.qi -= take;
    winner.qi += take;
    onRobbed(loser, winner);
    for (const l of L.slice(1)) l.qi *= 0.9;
    // 败者逃离
    const ang = Math.atan2(loser.y - winner.y, loser.x - winner.x);
    loser.tx = Math.max(0, Math.min(GW - 1, loser.x + Math.cos(ang) * 12));
    loser.ty = Math.max(0, Math.min(GH - 1, loser.y + Math.sin(ang) * 12));
    loser.retarget = 12;
  }
  if (A.length + D.length >= 4 || (died && loser.realm >= 1) || att.realm >= 2) {
    const sideTxt = (S) => (S.length > 1 ? `${S[0].name}等 ${S.length} 人` : S[0].name);
    const result = died ? `${loser.name} 身死` : `${loser.name} 败逃`;
    logEvent(`${sideTxt(A)} 袭击 ${sideTxt(D)}，${attWin ? '得手' : '反被击退'}，${result}`, loser, A.length + D.length >= 6);
  }
  for (const f of fightHooks) f(winner, loser, died);
  stats.fights++;
  if (A.length + D.length >= 6) stats.bigFights++;
}

// ---------- 每月 ----------
const stats = { fights: 0, bigFights: 0, apprentices: 0 };

function considerPair(a, b) {
  // 相处
  if (shareElement(a, b)) {
    // 同属性争夺：只有真吸不饱时才积怨
    const scarce = Math.max(0, 1 - (a.lastGain + b.lastGain) / 2);
    addTrust(a, b, -0.006 * scarce * (0.5 + a.traits.greed));
    addTrust(b, a, -0.006 * scarce * (0.5 + b.traits.greed));
  } else {
    addTrust(a, b, 0.012 * a.traits.social);
    addTrust(b, a, 0.012 * b.traits.social);
  }
  // 庇护与供奉
  const [weak, strong] = power(a) < power(b) ? [a, b] : [b, a];
  if (power(strong) > power(weak) * 2 && getTrust(weak, strong) > -0.2 && getTrust(strong, weak) > -0.2) {
    addTrust(weak, strong, 0.02 * weak.traits.caution);
    if ((discCount.get(strong.id) || 0) < 2 + 3 * strong.realm) addTrust(strong, weak, 0.015 * strong.traits.greed);
  }
  // 同门：师父相同的人互相亲近；师徒彼此亲近
  const ma = liveMaster(a), mb = liveMaster(b);
  if ((ma && ma === mb) || ma === b || mb === a) { addTrust(a, b, 0.02); addTrust(b, a, 0.02); }

  // 其他模块的相遇行为（如交易）
  for (const f of pairHooks) f(a, b);

  // 拜师
  tryApprentice(a, b);
  tryApprentice(b, a);

  // 袭击（双方各自考虑）
  if (!tryAttack(a, b)) tryAttack(b, a);
}

// 有人想拜玩家为师时（游玩模块覆盖）
let onApprenticeRequest = (student, teacher) => {};
function tryApprentice(student, teacher) {
  if (student.isPlayer) return; // 玩家拜师由玩家自己决定
  if (teacher.realm <= student.realm || liveMaster(student)) return;
  if (getTrust(student, teacher) < 0.4 || getTrust(teacher, student) < 0.3) return;
  const n = discCount.get(teacher.id) || 0;
  if (n >= 2 + 3 * teacher.realm) return;
  if (teacher.isPlayer) { onApprenticeRequest(student, teacher); return; } // 收不收徒由玩家决定
  student.master = teacher.id;
  discCount.set(teacher.id, n + 1);
  stats.apprentices++;
  if (teacher.realm >= 2 || n >= 3) logEvent(`${student.name} 拜入 ${REALMS[teacher.realm]}修士 ${teacher.name} 门下（第 ${n + 1} 名弟子）`, teacher);
}

function tryAttack(a, b) {
  if (a.isPlayer) return false; // 玩家动不动手由玩家决定
  const t = getTrust(a, b);
  if (t > 0.2 || liveMaster(a) === b || liveMaster(b) === a) return false;
  const motive = a.traits.greed * Math.min(3, carried(b) / (carried(a) + 20)) + Math.max(0, -t) * 1.2;
  if (rand() >= a.traits.aggr * params.aggression * motive * 0.02) return false; // 没起歹念
  if (judgeAttack) {
    if (!judgeAttack(a, b)) return false; // 心中推演，没把握
  } else {
    const pa = sidePower(gatherSide(a, b, true), b);
    const pb = sidePower(gatherSide(b, a, false), a);
    if (pa < pb * (1 + a.traits.caution)) return false; // 没把握
  }
  fight(a, b);
  return true;
}

const discCount = new Map();
function stepSocial() {
  discCount.clear();
  for (const a of agents) if (a.alive && liveMaster(a)) discCount.set(a.master, (discCount.get(a.master) || 0) + 1);
  for (const a of agents) {
    if (!a.alive) continue;
    forNear(a.x, a.y, CONTACT_R, (b) => {
      if (b.id <= a.id || !a.alive || !b.alive) return;
      considerPair(a, b);
    });
  }
  // 淡忘
  if (world.tick % 12 === 0) {
    for (const a of agents) {
      for (const [id, v] of a.trust) {
        const nv = v * Math.pow(TRUST_DECAY, 12);
        const other = agentById.get(id);
        if (Math.abs(nv) < 0.03 || !other || !other.alive) a.trust.delete(id);
        else a.trust.set(id, nv);
      }
    }
  }
}

function socialStats() {
  let withMaster = 0;
  for (const a of agents) if (liveMaster(a)) withMaster++;
  return [`斗法累计 ${stats.fights} 次（其中 6 人以上混战 ${stats.bigFights} 次）　有师承者 ${withMaster} 人`];
}

hooks.init.push(() => { stats.fights = 0; stats.bigFights = 0; stats.apprentices = 0; });
hooks.stats.push(socialStats);
