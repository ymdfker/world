// 炼器规则无界面实验
require('../forge-core.js');
const F = globalThis.Forge;
const show = (label, r) => {
  if (!r.ok) { console.log(`【${label}】失败：${r.reason}`); return; }
  const it = r.item;
  console.log(`【${label}】质量 ${it.mass.toFixed(1)}　灵容 ${it.cap.toFixed(0)}　灵导 ${it.conduct.toFixed(2)}　纹路 ${it.complexity.toFixed(0)}/${it.maxComplexity.toFixed(0)}　品质 ${(it.quality * 100).toFixed(0)}%`);
  console.log(`   各属性可存：${it.capByElem.map((c, e) => `${F.WX5[e]}${c.toFixed(0)}`).join(' ')}${it.notes.length ? '　｜' + it.notes.join('；') : ''}`);
};
show('精钢 2 份 长条（无纹）', F.forge({ parts: [{ id: 'jinggang', n: 2 }], shape: 'rod' }));
show('赤铜 2 份 长条', F.forge({ parts: [{ id: 'chitong', n: 2 }], shape: 'rod' }));
show('寒铁 2 份 长条', F.forge({ parts: [{ id: 'hantie', n: 2 }], shape: 'rod' }));
show('寒铁 1 + 赤铜 1（水克火）', F.forge({ parts: [{ id: 'hantie', n: 1 }, { id: 'chitong', n: 1 }], shape: 'rod' }));
show('金精 1 + 寒铁 1（金生水）', F.forge({ parts: [{ id: 'jinjing', n: 1 }, { id: 'hantie', n: 1 }], shape: 'rod' }));
show('青灵木 + 精钢（熔点悬殊）', F.forge({ parts: [{ id: 'qingmu', n: 1 }, { id: 'jinggang', n: 1 }], shape: 'rod' }));
show('火晶 2 份 圆盘', F.forge({ parts: [{ id: 'huojing', n: 2 }], shape: 'disc' }));
const selfFly = [{ kind: 'force', px: -10, py: 0, angle: 0, flow: 20, trigger: 'key' }];
show('精钢剑 + 剑柄推力纹（20）', F.forge({ parts: [{ id: 'jinggang', n: 2 }], shape: 'rod', ins: selfFly }));
show('雷击木剑 + 剑柄推力纹（20）', F.forge({ parts: [{ id: 'leijimu', n: 2 }], shape: 'rod', ins: selfFly }));
const turret = [{ kind: 'emit', px: 0, py: 0, angle: 0, amount: 8, elem: 3, eshape: 'ball', trigger: 'pulse', period: 1 }];
show('灵玉方墩 + 定时释放火团', F.forge({ parts: [{ id: 'lingyu', n: 4 }], shape: 'block', ins: turret }));
show('凡铁方墩 + 定时释放火团', F.forge({ parts: [{ id: 'fantie', n: 4 }], shape: 'block', ins: turret }));
show('雷击木剑 + 推力纹，炼器者神识 15', F.forge({ parts: [{ id: 'leijimu', n: 2 }], shape: 'rod', ins: selfFly, shenshi: 15 }));
