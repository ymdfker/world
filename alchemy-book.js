// 丹房 · 成丹、服用测试、丹方、图鉴
const BOOK_RECIPES = 'dan.recipes.v1';
const BOOK_CODEX = 'dan.codex.v1';
const TEST_LINGEN = [
  ['单灵根·火', [0, 0, 0, 36, 0]], ['单灵根·水', [0, 0, 36, 0, 0]], ['单灵根·木', [0, 36, 0, 0, 0]],
  ['单灵根·金', [36, 0, 0, 0, 0]], ['单灵根·土', [0, 0, 0, 0, 36]], ['双灵根·木火', [0, 18, 0, 18, 0]], ['五灵根', [8, 7, 7, 7, 7]],
];
const load = (k, d) => { try { return JSON.parse(localStorage.getItem(k)) || d; } catch (_) { return d; } };
let recipes = load(BOOK_RECIPES, []);
let codex = load(BOOK_CODEX, {});
const saveRecipes = () => localStorage.setItem(BOOK_RECIPES, JSON.stringify(recipes));
const saveCodex = () => localStorage.setItem(BOOK_CODEX, JSON.stringify(codex));

const pillEl = document.getElementById('pill');
let lastPill = null, lastActs = null;

function elemBars(q) {
  const box = el('div', { className: 'bars', style: 'height:8px;margin:4px 0' });
  const tot = q.reduce((s, x) => s + x, 0) || 1;
  q.forEach((x, e) => { if (x > 0.05) box.append(el('span', { title: `${A.WX5[e]} ${x.toFixed(1)}`, style: `height:8px;width:${(260 * x) / tot}px;background:${col(e)}` })); });
  return box;
}

function renderPill(p, acts) {
  pillEl.innerHTML = '';
  pillEl.append(el('div', { textContent: `得丹 ${p.count} 颗，每颗：` }));
  pillEl.append(el('div', { textContent: p.label }));
  pillEl.append(elemBars(p.q));
  // 服用测试
  const table = el('table');
  table.append(el('tr', null, ...['服用者灵根', '吸收灵气', '丹毒', '伤经脉', '净得'].map((h) => el('th', { textContent: h }))));
  for (const [name, counts] of TEST_LINGEN) {
    const r = A.takePill(p, counts);
    table.append(el('tr', null,
      el('td', { textContent: name }),
      el('td', { textContent: r.gained.toFixed(1) }),
      el('td', { textContent: r.toxin.toFixed(1) }),
      el('td', { textContent: r.harm.toFixed(1), className: r.harm > 0.05 ? 'neg' : '' }),
      el('td', { textContent: r.net.toFixed(1), className: r.net > 0 ? 'pos' : 'neg' }),
    ));
  }
  pillEl.append(el('div', { className: 'muted', textContent: '服用测试（只吸收与灵根相符的部分；杂质成丹毒；寒热过度伤经脉）：' }), table);
  // 命名保存
  const nameIn = el('input', { placeholder: '给这炉丹起个名字', style: 'width:160px' });
  pillEl.append(el('div', { style: 'margin-top:6px;display:flex;gap:6px;align-items:center' }, nameIn,
    btn('保存丹方', () => {
      const name = nameIn.value.trim() || `${p.kind}丹`;
      recipes.push({ name, acts, pill: { label: p.label, kind: p.kind }, shenshi: ui.shenshi, time: Date.now() });
      saveRecipes(); renderRecipes();
      const ce = codex[p.kind]; if (ce && !ce.recipe) { ce.recipe = name; saveCodex(); renderCodex(); }
      flash(`丹方「${name}」已保存`);
      nameIn.value = '';
    })));
}

function onPill(p, acts) {
  lastPill = p; lastActs = acts;
  renderPill(p, acts);
  // 图鉴：按（主属性+次属性·纯度档·寒热）归类；同类记最好的一炉
  const score = p.total * p.purity;
  const ce = codex[p.kind];
  const isNew = !ce;
  if (!ce || score > ce.best) {
    codex[p.kind] = { kind: p.kind, label: p.label, best: score, count: (ce?.count || 0) + 1, first: ce?.first || Date.now(), recipe: ce?.recipe || null };
  } else ce.count++;
  saveCodex(); renderCodex();
  if (isNew) flash(`图鉴新增：${p.kind}`);
}

// 试炼丹方：原型测试用的炼法记录（不是官方丹方，正式世界不提供）
const _add = (t, id, n = 1) => Array.from({ length: n }, () => ({ t, type: 'add', v: id }));
const _fire = (t, v) => ({ t, type: 'fire', v });
const _cond = (t) => ({ t, type: 'condense' });
const TRIALS = [
  ['试炼·木火同炉', [..._add(0, 'qingling', 2), ..._add(0, 'chiyan', 2), _fire(0, 20), _cond(60)]],
  ['试炼·黄精根武火淬炼', [_fire(0, 30), ..._add(0, 'huangjing', 3), _fire(50, 10), _cond(80)]],
  ['试炼·黄精根文火直收（对照）', [_fire(0, 16), ..._add(0, 'huangjing', 3), _cond(80)]],
  ['试炼·地龙根金线藤（土生金）', [_fire(0, 26), ..._add(0, 'dilong', 2), ..._add(0, 'jinxian', 2), _fire(70, 14), _cond(100)]],
  ['试炼·血藤武火淬炼', [_fire(0, 30), ..._add(0, 'xueteng', 3), _fire(45, 14), _cond(75)]],
  ['试炼·紫芝（水生木）', [_fire(0, 20), ..._add(0, 'zizhi', 3), _cond(80)]],
  ['试炼·雪参文火', [_fire(0, 12), ..._add(0, 'xueshen', 3), _cond(60)]],
  ['试炼·月华露小火', [_fire(0, 14), ..._add(0, 'yuehua', 4), _cond(60)]],
  ['试炼·炉中五行轮转（失败示范）', [_fire(0, 20), ..._add(0, 'huangjing', 2), ..._add(15, 'jinxian', 2), ..._add(35, 'hantan', 2), ..._add(55, 'qingling', 2), ..._add(75, 'chiyan', 2), _cond(110)]],
  ['试炼·水火同炉（失败示范）', [_fire(0, 30), ..._add(0, 'hantan', 3), ..._add(0, 'chiyan', 3), _cond(120)]],
  ['试炼·十二味全下（险些炸炉）', [_fire(0, 20), ...A.HERBS.flatMap((h) => _add(0, h.id)), _cond(100)]],
];
function loadTrials() {
  for (const [name, acts] of TRIALS) {
    if (recipes.some((r) => r.name === name)) continue;
    recipes.push({ name, acts, pill: null, shenshi: 100, time: Date.now() });
  }
  saveRecipes(); renderRecipes();
}

const recipesEl = document.getElementById('recipes');
function renderRecipes() {
  recipesEl.innerHTML = '';
  recipesEl.append(btn('载入试炼丹方（测试用）', loadTrials));
  if (!recipes.length) recipesEl.append(el('div', { className: 'muted', textContent: '还没有保存的丹方。收丹后起个名字保存。' }));
  recipes.forEach((r, i) => {
    const steps = r.acts.filter((a) => a.type !== 'explode').map((a) => `${a.t.toFixed(0)}s ${actText(a)}`).join('，');
    recipesEl.append(el('div', null,
      el('b', { textContent: r.name }), ' ',
      btn('重炼', () => { ui.shenshi = r.shenshi || ui.shenshi; buildTop(); newBatch(); replay = { acts: r.acts, i: 0, name: r.name }; }),
      btn('导出', () => { io.value = JSON.stringify(r); io.select(); }),
      btn('删', () => { if (confirm(`删除丹方「${r.name}」？`)) { recipes.splice(i, 1); saveRecipes(); renderRecipes(); } }),
      el('div', { className: 'muted', textContent: `${r.pill?.label || ''}` }),
      el('div', { className: 'muted', textContent: `步骤：${steps}` }),
    ));
  });
  const io = el('textarea', { rows: 2, placeholder: '传丹方：点"导出"得到文本发给别人；或粘贴别人的丹方文本，点"导入"', style: 'width:100%;margin-top:6px;box-sizing:border-box' });
  recipesEl.append(io, btn('导入', () => {
    try {
      const r = JSON.parse(io.value);
      if (!r || !Array.isArray(r.acts)) throw new Error('格式不对');
      for (const a of r.acts) if (a.type === 'add' && !A.herbById[a.v]) throw new Error(`未知草药 ${a.v}`);
      recipes.push({ name: String(r.name || '无名丹方'), acts: r.acts, pill: r.pill || null, shenshi: r.shenshi || 100, time: Date.now() });
      saveRecipes(); renderRecipes();
    } catch (err) { alert('导入失败：' + err.message); }
  }));
}

const codexEl = document.getElementById('codex');
function renderCodex() {
  codexEl.innerHTML = '';
  const list = Object.values(codex).sort((a, b) => b.best - a.best);
  codexEl.append(el('div', { className: 'muted', textContent: `已炼出 ${list.length} 类不同的丹（分类只按属性，不预设丹名）` }));
  for (const c of list) {
    codexEl.append(el('div', null,
      el('b', { textContent: c.kind }), `　炼成 ${c.count} 次`, c.recipe ? `　丹方：${c.recipe}` : '',
      el('div', { className: 'muted', textContent: `最佳一炉：${c.label}` })));
  }
  if (list.length) codexEl.append(btn('清空图鉴', () => { if (confirm('清空图鉴？')) { codex = {}; saveCodex(); renderCodex(); } }));
}

hooks.pill.push(onPill);
hooks.reset.push(() => { pillEl.innerHTML = ''; pillEl.append(el('span', { className: 'muted', textContent: '尚未收丹' })); });
renderRecipes();
renderCodex();
