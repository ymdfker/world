// 世界模拟 · 五行生克（斗法）
// 规则（与功法原型同一套）：
//   修士的护体是自己主属性的灵力
//   出手时可从自己的灵根中挑选属性：克对方护体 → 1 点抵 2 点；对方护体生我 → 吞噬护体；
//   我生对方护体 → 资敌；被对方护体克 → 攻势被化去
//   某属性窍穴越少，用该属性出手的效果越打折扣
// 五行在斗法中的作用由斗法核心直接按 wxClash 结算（相克 1:2、相生吞噬/资敌），不再用倍率表

// 观察：按灵根种类统计斗法胜负
const wxStats = { fights: [0, 0, 0, 0, 0], wins: [0, 0, 0, 0, 0], killed: [0, 0, 0, 0, 0] };
fightHooks.push((winner, loser, died) => {
  wxStats.fights[winner.k - 1]++; wxStats.fights[loser.k - 1]++;
  wxStats.wins[winner.k - 1]++;
  if (died) wxStats.killed[loser.k - 1]++;
});
hooks.init.push(() => { for (const k of ['fights', 'wins', 'killed']) wxStats[k].fill(0); });
hooks.stats.push(() => {
  const names = ['单', '双', '三', '四', '五'];
  return [`斗法胜率（按灵根）${params.wuxing ? '' : '【五行生克已关闭】'}：${names.map((n, i) => `${n} ${wxStats.fights[i] ? Math.round((100 * wxStats.wins[i]) / wxStats.fights[i]) + '%' : '—'}`).join('　')}`];
});
hooks.ui.push((ctrl) => {
  const b = document.createElement('button');
  const sync = () => { b.textContent = params.wuxing ? '五行生克：开' : '五行生克：关'; b.className = params.wuxing ? 'on' : ''; };
  b.onclick = () => { params.wuxing = !params.wuxing; sync(); };
  sync();
  ctrl.append(b);
});
