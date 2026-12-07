// 炼丹规则的无界面实验：几种不同炼法，看炼出什么
require('../alchemy-core.js');
const A = globalThis.Alchemy;
const LINGEN = { '单火': [0, 0, 0, 36, 0], '单水': [0, 0, 36, 0, 0], '单木': [0, 36, 0, 0, 0], '五灵根': [8, 7, 7, 7, 7] };

function run(name, plan, opts = {}) {
  const f = A.newFurnace(opts);
  let i = 0, result = null, maxT = 0;
  for (let t = 0; t <= (plan.until || 200); t += 0.1) {
    while (i < plan.acts.length && plan.acts[i][0] <= t + 1e-9) {
      const [, type, v, n] = plan.acts[i++];
      if (type === 'fire') f.fire = v;
      if (type === 'add') A.addHerb(f, v, n || 1);
      if (type === 'condense') { result = A.condense(f); break; }
    }
    if (result) break;
    A.step(f, 0.1);
    maxT = Math.max(maxT, f.T);
    if (f.exploded) break;
  }
  const out = [`【${name}】最高炉温 ${Math.round(maxT)}°`];
  if (f.exploded) out.push(`  炸炉！（${f.t.toFixed(1)} 秒）`);
  else if (!result || !result.ok) out.push(`  收丹失败：${result ? result.reason : '未收丹'}`);
  else {
    const p = result.pill;
    out.push(`  成丹 ${p.count} 颗：${p.label}`);
    out.push(`  过程：相生转化 ${f.stats.sheng.reduce((s, x) => s + x, 0).toFixed(1)}　相克湮灭 ${f.stats.ke.reduce((s, x) => s + x, 0).toFixed(1)}　焦糊 ${f.stats.charred.toFixed(1)}　淬去杂质 ${f.stats.refined.toFixed(1)}　逸散 ${f.stats.leaked.toFixed(1)}`);
    out.push('  服用：' + Object.entries(LINGEN).map(([n, c]) => { const r = A.takePill(p, c); return `${n} 得灵气${r.gained.toFixed(1)} 丹毒${r.toxin.toFixed(1)} 伤经脉${r.harm.toFixed(1)} 净${r.net.toFixed(1)}`; }).join('｜'));
  }
  console.log(out.join('\n'));
}

run('只放赤焰花，文火', { acts: [[0, 'fire', 20], [0, 'add', 'chiyan', 3], [60, 'condense']] });
run('青灵草 + 赤焰花（木生火）', { acts: [[0, 'fire', 20], [0, 'add', 'qingling', 2], [0, 'add', 'chiyan', 2], [90, 'condense']] });
run('寒潭莲 + 赤焰花（水克火）', { acts: [[0, 'fire', 20], [0, 'add', 'hantan', 3], [0, 'add', 'chiyan', 3], [90, 'condense']] });
run('黄精根 文火直收', { acts: [[0, 'fire', 16], [0, 'add', 'huangjing', 3], [80, 'condense']] });
run('黄精根 武火淬炼再降温收', { acts: [[0, 'fire', 30], [0, 'add', 'huangjing', 3], [50, 'fire', 10], [80, 'condense']] });
run('寒潭莲 武火（超焦糊温度）', { acts: [[0, 'fire', 26], [0, 'add', 'hantan', 3], [60, 'fire', 12], [80, 'condense']] });
run('雪参 + 火龙果 同时下炉', { acts: [[0, 'fire', 18], [0, 'add', 'xueshen', 2], [0, 'add', 'huolong', 2], [90, 'condense']] });
run('先化雪参，收丹前再投火龙果', { acts: [[0, 'fire', 14], [0, 'add', 'xueshen', 2], [50, 'fire', 18], [50, 'add', 'huolong', 2], [75, 'condense']] });
run('月华露 小火', { acts: [[0, 'fire', 12], [0, 'add', 'yuehua', 4], [60, 'condense']] });
run('十二味全下（神识 100）', { acts: [[0, 'fire', 20], ...A.HERBS.map((h) => [0, 'add', h.id]), [100, 'condense']] });
run('赤焰花大量（神识 60）', { acts: [[0, 'fire', 20], [0, 'add', 'chiyan', 10], [80, 'condense']] }, { shenshi: 60 });
