// 世界模拟 · 功法（抽象版：几百人无法实时跑物理，用功法原型里验证过的规则推出的几个数值代表一门功法）
// 一门功法 = { 类型, 属性, 品质 }，每人另有自己的熟练度
//   出手（凝形攻击）：用某属性灵力；该属性窍穴越少，越发挥不出（原型：灵力池上限 ∝ 该属性窍穴数）
//   轮转（五行轮转）：须至少三种属性各占 5 个以上窍穴才用得了；属性越多越强（原型：五池合一）
//   身法（推力遁走/追击）：败时更易脱身
// 修士行为：
//   筑基以上偶尔琢磨新招（品质随机，神识越高上限越高），比会的更好就留下
//   会的功法每月练，熟练度渐长；斗法也涨熟练度；同时能精修的功法数受神识限制（境界 + 1 门）
//   师父传给徒弟、至交偶尔互传，学到时熟练度只有 20%（抄到功法不等于会用）；杀人可能夺得功法玉简
const gongfaStats = { invented: 0, taught: 0, looted: 0 };
const techRegistry = new Map(); // id → { id, name, type, e, q, creator, year }
let techNextId = 1;
const TYPE_NAME = { strike: '出手', combo: '轮转', body: '身法' };

const validElems = (a) => a.counts.filter((c) => c >= 5).length;
function canUseTech(a, t) {
  if (t.type === 'combo') return validElems(a) >= 3;
  if (t.type === 'strike') return a.counts[t.e] > 0;
  return true;
}
function techName(a, type, e) {
  const sur = a.name[0];
  if (type === 'combo') return `${sur}氏${['三才', '四象', '五行'][Math.min(2, validElems(a) - 3)]}轮转诀`;
  if (type === 'strike') return `${sur}氏${ELEMENTS[e]}${['诀', '剑诀', '掌', '印', '指'][randInt(0, 4)]}`;
  return `${sur}氏${['流云步', '踏风行', '缩地术', '游龙身法', '惊鸿步'][randInt(0, 4)]}`;
}

function learnTech(a, id, mastery, from) {
  const have = a.techs.find((k) => k.id === id);
  if (have) return false;
  a.techs.push({ id, mastery, from: from || null });
  // 神识有限：攻击类（出手/轮转）与身法各自只精修一门最好的；按"品质"比（熟练度可以练）
  const cat = (k) => (techRegistry.get(k.id)?.type === 'body' ? 'body' : 'atk');
  // 哪门更好：斗法实测（见 w-duel.js 的 techValue），不再用加权
  const potential = (k) => { const t = techRegistry.get(k.id); return t && canUseTech(a, t) && typeof techValue === 'function' ? techValue(a, t) : -Infinity; };
  const keep = [];
  for (const c of ['atk', 'body']) {
    const best = a.techs.filter((k) => cat(k) === c).sort((x, y) => potential(y) - potential(x))[0];
    if (best) keep.push(best);
  }
  a.techs = keep.slice(0, 1 + a.realm);
  return a.techs.some((k) => k.id === id);
}

function tryInvent(a) {
  if (a.isPlayer) return; // 玩家闭关参悟
  if (a.realm < 1 || rand() > 1 / 120) return;
  const types = ['strike', 'body'];
  if (validElems(a) >= 3) types.push('combo');
  const type = types[randInt(0, types.length - 1)];
  // 出手类挑自己窍穴最多的属性
  const e = dominantElem(a);
  const q = Math.min(1, rand() * (0.35 + 0.2 * a.realm));
  const same = a.techs.map((k) => techRegistry.get(k.id)).filter((t) => t && (t.type === 'body') === (type === 'body'));
  if (same.length && same.every((t) => t.q >= q)) return; // 不如已会的，作罢
  const t = { id: techNextId++, name: techName(a, type, e), type, e, q, creator: a.name, year: Math.floor(world.tick / 12) };
  techRegistry.set(t.id, t);
  gongfaStats.invented++;
  learnTech(a, t.id, 0.5);
  if (q >= 0.7) logEvent(`${a.name}（${REALMS[a.realm]}）自创「${t.name}」（${TYPE_NAME[type]}，品质 ${(q * 100).toFixed(0)}%）`, a, q >= 0.85);
}

function practice(a) {
  for (const k of a.techs) k.mastery = Math.min(1, k.mastery + 0.01 * (1 - k.mastery));
}

function teachTechs() {
  for (const a of agents) {
    const m = liveMaster(a);
    if (m && m.techs.length && rand() < 0.5) {
      const k = m.techs[randInt(0, m.techs.length - 1)];
      if (learnTech(a, k.id, 0.2, m.name)) gongfaStats.taught++;
    }
    if (a.techs.length && rand() < 0.05) {
      for (const [id, v] of a.trust) {
        if (v < 0.7) continue;
        const b = agentById.get(id);
        if (b && b.alive && getTrust(b, a) > 0.7) { if (learnTech(b, a.techs[0].id, 0.2, a.name)) gongfaStats.taught++; break; }
      }
    }
  }
}

// ---------- 参战 ----------
// 功法在斗法中的作用由斗法核心直接模拟（出手效率决定凝形速度与追踪，身法决定闪避与遁速），不再用加成系数
fightHooks.push((w, l) => {
  for (const x of [w, l]) for (const k of x.techs || []) k.mastery = Math.min(1, k.mastery + 0.03);
});
deathHooks.push((a, killer) => {
  if (!killer || !a.techs || !a.techs.length || rand() > 0.4) return;
  const k = a.techs[0];
  if (learnTech(killer, k.id, 0.1, a.name + '（夺）')) {
    gongfaStats.looted++;
    const t = techRegistry.get(k.id);
    if (t && t.q >= 0.7) logEvent(`${killer.name} 从 ${a.name} 身上夺得功法玉简「${t.name}」`, killer, true);
  }
});

const _newAgentGf = newAgent;
newAgent = function (...args) { const a = _newAgentGf(...args); a.techs = []; return a; };
agentMonthHooks.push((a) => { tryInvent(a); practice(a); });

// ---------- 观察 ----------
function techSpread() {
  const count = new Map();
  for (const a of agents) for (const k of a.techs) count.set(k.id, (count.get(k.id) || 0) + 1);
  return [...count.entries()].map(([id, n]) => ({ ...techRegistry.get(id), n })).sort((x, y) => y.n - x.n);
}
function gongfaStatsLines() {
  const holders = agents.filter((a) => a.techs.length).length;
  const spread = techSpread().slice(0, 3).map((t) => `「${t.name}」${t.creator}创·${TYPE_NAME[t.type]}·品质${(t.q * 100).toFixed(0)}%·${t.n}人会`);
  const comboUsers = agents.filter((a) => a.techs.some((k) => techRegistry.get(k.id)?.type === 'combo' && canUseTech(a, techRegistry.get(k.id)))).length;
  return [
    `功法：自创 ${gongfaStats.invented} 门　传授 ${gongfaStats.taught} 次　夺得 ${gongfaStats.looted} 次　会功法者 ${holders} 人　能用轮转者 ${comboUsers} 人`,
    spread.length ? `流传最广：${spread.join('；')}` : '',
  ].filter(Boolean);
}
hooks.init.push(() => {
  Object.assign(gongfaStats, { invented: 0, taught: 0, looted: 0 });
  techRegistry.clear(); techNextId = 1;
  for (const a of agents) a.techs = a.techs || [];
});
hooks.step.push(() => { if (world.tick % 12 === 8) teachTechs(); });
hooks.stats.push(gongfaStatsLines);
