// 一场斗法的灵气去向（筑基 vs 筑基，同属性；以及水 vs 火）
require('../duel-core.js');
const D = globalThis.Duel;
let seed = 99; const rng = () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296; };
const mk = (id, counts, qi) => ({ id, counts, pools: counts.map((c) => (qi * c) / 36), S: 100, hpMax: 100, aggr: 0.5, caution: 0.5, killIntent: 0.5, arts: [], wuxing: true });
for (const [name, A, B] of [['火 vs 火', [0, 0, 0, 36, 0], [0, 0, 0, 36, 0]], ['水 vs 火', [0, 0, 36, 0, 0], [0, 0, 0, 36, 0]]]) {
  const agg = [{}, {}]; let t = 0, n = 50, hp = [0, 0], shieldLeft = [0, 0], spent = [0, 0], dmg = [0, 0];
  for (let i = 0; i < n; i++) {
    const r = D.duel([mk("甲", A, 900)], [mk("乙", B, 900)], rng);
    t += r.time;
    r.states.forEach((s, k) => { for (const [c, v] of Object.entries(s.use)) agg[k][c] = (agg[k][c] || 0) + v / n; spent[k] += s.spent / n; shieldLeft[k] += s.shield / n; dmg[k] += s.dealt / n; });
  }
  console.log(`【${name}】平均 ${(t / n).toFixed(1)} 秒`);
  agg.forEach((a, k) => console.log(`  ${k ? '乙' : '甲'}：共耗 ${spent[k].toFixed(0)} / 900　` + Object.entries(a).map(([c, v]) => `${c} ${v.toFixed(0)}`).join('　') + `　｜结束时护体还剩 ${shieldLeft[k].toFixed(0)}　造成伤害 ${dmg[k].toFixed(0)}`));
}
