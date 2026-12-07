require('../duel-core.js');
const D = globalThis.Duel;
// 打补丁式观察：复制 duel 内部状态不方便，这里直接跑短时间切片
const pools = (c, t) => c.map((x) => (t * x) / 36);
const mk = (id, counts) => ({ id, counts, pools: pools(counts, 300), S: 100, hpMax: 100, aggr: 0.5, caution: 0.5, killIntent: 0.5, arts: [], wuxing: true });
let seed = 7; const rng = () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296; };
for (const T of [1, 2, 3, 4, 6, 10]) {
  D.C.MAX_T = T;
  seed = 7;
  const r = D.duel([mk('水', [0, 0, 36, 0, 0])], [mk('火', [0, 0, 0, 36, 0])], rng);
  console.log(`${T}秒：` + r.states.map((s) => `${s.id} 血${s.hp.toFixed(0)} 已耗${s.spent.toFixed(0)} 造成伤害${s.dealt.toFixed(0)}`).join('　|　') + `　胜者 ${r.winner === 0 ? '水' : '火'}`);
}
