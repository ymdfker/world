// 炼丹实验：寻找不同的炼法，看能炼出多少类丹
require('../alchemy-core.js');
const A = globalThis.Alchemy;
function run(acts, until = 200, shenshi = 100) {
  const f = A.newFurnace({ shenshi });
  let i = 0, res = null, maxT = 0;
  for (let t = 0; t <= until; t = +(t + 0.05).toFixed(2)) {
    while (i < acts.length && acts[i].t <= t + 1e-9) {
      const a = acts[i++];
      if (a.type === 'fire') f.fire = a.v;
      if (a.type === 'add') A.addHerb(f, a.v, 1);
      if (a.type === 'condense') { res = A.condense(f); break; }
    }
    if (res) break;
    A.step(f, 0.05); maxT = Math.max(maxT, f.T);
    if (f.exploded) return { exploded: true, t: f.t, maxT };
  }
  return { res, maxT, f };
}
const add = (t, id, n = 1) => Array.from({ length: n }, () => ({ t, type: 'add', v: id }));
const fire = (t, v) => ({ t, type: 'fire', v });
const cond = (t) => ({ t, type: 'condense' });
const trials = {
  '炉中五行轮转（依次投土金水木火）': [fire(0, 20), ...add(0, 'huangjing', 2), ...add(15, 'jinxian', 2), ...add(35, 'hantan', 2), ...add(55, 'qingling', 2), ...add(75, 'chiyan', 2), cond(110)],
  '紫芝（水生木）': [fire(0, 20), ...add(0, 'zizhi', 3), cond(80)],
  '铁骨草（土生金）武火': [fire(0, 30), ...add(0, 'tiegu', 3), fire(60, 12), cond(90)],
  '雪参文火': [fire(0, 12), ...add(0, 'xueshen', 3), cond(60)],
  '火龙果 + 月华露（以凉制燥）': [fire(0, 16), ...add(0, 'huolong', 2), ...add(0, 'yuehua', 1), cond(70)],
  '血藤武火淬炼': [fire(0, 30), ...add(0, 'xueteng', 3), fire(45, 14), cond(75)],
  '地龙根 + 金线藤（土生金）': [fire(0, 26), ...add(0, 'dilong', 2), ...add(0, 'jinxian', 2), fire(70, 14), cond(100)],
  '水火同炉猛火': [fire(0, 30), ...add(0, 'hantan', 3), ...add(0, 'chiyan', 3), cond(120)],
  '青灵草 + 黄精根（木克土）': [fire(0, 20), ...add(0, 'qingling', 3), ...add(0, 'huangjing', 3), cond(90)],
};
const kinds = new Set();
for (const [name, acts] of Object.entries(trials)) {
  const r = run(acts);
  if (r.exploded) { console.log(`【${name}】炸炉（${r.t.toFixed(1)}s，最高 ${Math.round(r.maxT)}°）`); continue; }
  if (!r.res || !r.res.ok) { console.log(`【${name}】失败：${r.res ? r.res.reason : '未收丹'}（最高 ${Math.round(r.maxT)}°）`); continue; }
  const p = r.res.pill;
  kinds.add(p.kind);
  const best = [['火', [0, 0, 0, 36, 0]], ['水', [0, 0, 36, 0, 0]], ['木', [0, 36, 0, 0, 0]], ['金', [36, 0, 0, 0, 0]], ['土', [0, 0, 0, 0, 36]], ['五灵根', [8, 7, 7, 7, 7]]]
    .map(([n, c]) => [n, A.takePill(p, c).net]).sort((a, b) => b[1] - a[1])[0];
  console.log(`【${name}】${p.count}颗 ${p.label}　→ 最适合 ${best[0]}（净得 ${best[1].toFixed(1)}）　图鉴类：${p.kind}`);
}
console.log(`\n共 ${kinds.size} 类：${[...kinds].join('、')}`);
