require('../duel-core.js');
const D = globalThis.Duel;
const pools = (c, t) => c.map((x) => (t * x) / 36);
const mk = (id, counts) => ({ id, counts, pools: pools(counts, 300), S: 100, hpMax: 100, aggr: 0.5, caution: 0.5, killIntent: 0.5, arts: [], wuxing: true });
let seed = 7; const rng = () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296; };
// 统计命中/闪避：给 duel 打一个计数钩子
let hits = 0, dodges = 0, launches = 0;
const orig = Math.sign;
for (const T of [0.5, 1, 1.5, 2, 3]) {
  D.C.MAX_T = T; seed = 7;
  const r = D.duel([mk('水', [0, 0, 36, 0, 0])], [mk('火', [0, 0, 0, 36, 0])], rng);
  console.log(`${T}秒：` + r.states.map((s) => `${s.id} 护体${s.shield.toFixed(0)} 余灵${s.pools.reduce((a, b) => a + b, 0).toFixed(0)} 血${s.hp.toFixed(0)}`).join('　|　'));
}
