// 世界模拟 · 查看面板：丹方、法宝、功法
inspectHooks.push((a) => {
  const out = [];
  if (a.recipes && a.recipes.length) {
    const r = a.recipes[0];
    out.push(`丹方 ${a.recipes.length} 种；最得意：${recipeText(r)}（${r.origin === a.name ? '自创' : r.origin + ' 所创'}${r.from ? '，得自 ' + r.from : ''}）`);
  }
  if (a.pills && a.pills.length) out.push(`随身丹药 ${a.pills.length} 颗　丹毒 ${(a.toxin || 0).toFixed(1)}`);
  if (a.arts && a.arts.length) {
    out.push(`法宝：${a.arts.map((it) => `${TEMPLATE_NAME[it.template]}（${it.parts.map((p) => Forge.matById[p.id].name).join('')}，${it.maker === a.name ? '自炼' : it.maker + ' 所炼'}，存灵 ${(it.stored || 0).toFixed(0)}，斗法实测增益 ${artValue(a, it).toFixed(2)}）`).join('；')}`);
  }
  if (a.formation) out.push(`布有守地阵：${nearestPlaceName(a.formation.x, a.formation.y)}，斗法实测增益 ${a.formation.value.toFixed(2)}`);
  if (a.techs && a.techs.length) {
    out.push(`功法：${a.techs.map((k) => {
      const t = techRegistry.get(k.id);
      if (!t) return '';
      const usable = canUseTech(a, t);
      return `「${t.name}」${TYPE_NAME[t.type]} 品质${(t.q * 100).toFixed(0)}% 熟练${(k.mastery * 100).toFixed(0)}%${usable ? '' : '（灵根不合，用不出）'}${t.creator === a.name ? ' 自创' : k.from ? ' 得自' + k.from : ''}`;
    }).join('；')}`);
  }
  return out;
});
