// 斗法核心对照实验：只改一个条件，看胜率/死亡/逃脱怎么变
require('../duel-core.js');
const D = globalThis.Duel;
let seed = 12345;
const rng = () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296; };
const pools = (counts, total) => counts.map((c) => (total * c) / 36);
function fighter(o) {
  const counts = o.counts || [0, 0, 0, 36, 0];
  return { id: o.id || 'x', counts, pools: pools(counts, o.qi ?? 300), S: o.S ?? 100, hpMax: o.hp ?? 100,
    aggr: 0.5, caution: 0.5, killIntent: o.kill ?? 0.5, atk: o.atk || null, body: o.body || null,
    arts: o.arts || [], formation: o.formation || null, home: o.home || false, wuxing: o.wuxing ?? true };
}
function trial(name, mkA, mkB, n = 300) {
  let win = 0, died = 0, esc = 0, t = 0;
  for (let i = 0; i < n; i++) {
    const r = D.duel([mkA()], [mkB()], rng);
    if (r.winner === 0) { win++; if (r.loserDied) died++; } else if (!r.loserDied) esc++;
    t += r.time;
  }
  console.log(`${name}：甲胜率 ${(100 * win / n).toFixed(0)}%（甲胜时乙身死 ${win ? (100 * died / win).toFixed(0) : 0}%）　甲败时逃脱 ${(n - win) ? (100 * esc / (n - win)).toFixed(0) : '-'}%　平均 ${(t / n).toFixed(1)} 秒`);
}
const FIRE = [0, 0, 0, 36, 0], WATER = [0, 0, 36, 0, 0], METAL = [36, 0, 0, 0, 0], WOOD = [0, 36, 0, 0, 0], FIVE = [8, 7, 7, 7, 7];
trial('同样的单火 vs 单火（基准）', () => fighter({ counts: FIRE }), () => fighter({ counts: FIRE }));
trial('单水 vs 单火（水克火）', () => fighter({ counts: WATER }), () => fighter({ counts: FIRE }));
trial('单木 vs 单火（木生火：资敌）', () => fighter({ counts: WOOD }), () => fighter({ counts: FIRE }));
trial('五灵根（无功法）vs 单金', () => fighter({ counts: FIVE }), () => fighter({ counts: METAL }));
trial('五灵根（轮转诀 品质0.8）vs 单金', () => fighter({ counts: FIVE, atk: { eff: 0.8, combo: true } }), () => fighter({ counts: METAL }));
trial('五行生克关闭：五灵根（轮转）vs 单金', () => fighter({ counts: FIVE, atk: { eff: 0.8, combo: true }, wuxing: false }), () => fighter({ counts: METAL, wuxing: false }));
trial('单火 + 出手诀(0.9) vs 单火', () => fighter({ counts: FIRE, atk: { eff: 0.9, e: 3 } }), () => fighter({ counts: FIRE }));
trial('单火 + 身法(0.9) vs 单火', () => fighter({ counts: FIRE, body: { eff: 0.9 } }), () => fighter({ counts: FIRE }));
const emit = () => [{ kind: 'emit', amount: 12, e: 3, stored: 80, cost: 15 }];
trial('单火 + 远攻法宝 vs 单火', () => fighter({ counts: FIRE, arts: emit() }), () => fighter({ counts: FIRE }));
trial('单火 + 储灵法宝（无纹）vs 单火', () => fighter({ counts: FIRE, arts: [{ kind: 'store', stored: 80 }] }), () => fighter({ counts: FIRE }));
trial('弱者 + 遁器 vs 强者（看逃脱）', () => fighter({ counts: FIRE, qi: 150, arts: [{ kind: 'force', accel: 900, stored: 40, cost: 3 }] }), () => fighter({ counts: FIRE, qi: 400, kill: 1 }));
trial('弱者（无遁器）vs 强者（看逃脱）', () => fighter({ counts: FIRE, qi: 150 }), () => fighter({ counts: FIRE, qi: 400, kill: 1 }));
trial('守地阵旁 vs 单火', () => fighter({ counts: FIRE, home: true, formation: { amount: 8, e: 3, stored: 100, cost: 10, period: 1.2 } }), () => fighter({ counts: FIRE }));
trial('练气（灵力60 神识40）vs 筑基', () => fighter({ counts: FIRE, qi: 60, S: 40 }), () => fighter({ counts: FIRE }));
