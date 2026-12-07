// 炼器 · 规则核心（纯逻辑，不含界面）
// 只定：材料属性 + 熔炼/存灵/烙印的基本规则。不定任何法宝种类。
//
// 规则：
//   1. 材料：密度、灵容（每份能存多少灵力）、灵导（灵力流转效率 0–1）、五行亲和、熔点
//   2. 熔炼：多种材料熔成合金，属性按质量加权；
//      合金中亲和属性相克 → 器物变脆、灵容下降；相生 → 灵力流转顺畅、灵导上升；
//      熔点相差太大不能同炉（低熔点者在高温中焚毁）
//   3. 存灵：器物能存灵力；亲和属性的灵力存得多，被器物亲和所克的属性存得少
//   4. 神识烙印：在器物上刻纹路，灵力流过即自动执行，不占用神识，消耗器物自存的灵力
//        推力纹：在器物某点、沿器物自身某方向施力
//        释放纹：把器物存的灵力凝成气团/剑气放出
//      触发：常驻 / 按键催动 / 定时 / 离手
//   5. 纹路越复杂越需灵导好、体积大的材料；刻纹消耗炼器者神识，神识不足则纹路品质差
(function (root) {
  const WX5 = ['金', '木', '水', '火', '土'];
  const SHENG5 = [2, 3, 1, 4, 0];
  const KE5 = [1, 4, 3, 0, 2];

  // ---------- 基础材料 ----------
  // aff: 五行亲和 [金,木,水,火,土]
  const MATERIALS = [
    { id: 'fantie', name: '凡铁', density: 7.8, cap: 0.5, conduct: 0.3, aff: [0.2, 0, 0, 0, 0], melt: 1500 },
    { id: 'jinggang', name: '精钢', density: 7.8, cap: 0.8, conduct: 0.4, aff: [0.4, 0, 0, 0, 0], melt: 1600 },
    { id: 'hantie', name: '寒铁', density: 8.5, cap: 1.2, conduct: 0.5, aff: [0.2, 0, 0.8, 0, 0], melt: 1700 },
    { id: 'chitong', name: '赤铜', density: 8.9, cap: 1.0, conduct: 0.7, aff: [0, 0, 0, 0.8, 0], melt: 1100 },
    { id: 'jinjing', name: '金精', density: 9.5, cap: 2.0, conduct: 0.6, aff: [1, 0, 0, 0, 0], melt: 1900 },
    { id: 'qingmu', name: '青灵木', density: 0.8, cap: 1.5, conduct: 0.5, aff: [0, 0.9, 0, 0, 0], melt: 600 },
    { id: 'leijimu', name: '雷击木', density: 0.9, cap: 1.0, conduct: 0.95, aff: [0, 0.6, 0, 0.3, 0], melt: 650 },
    { id: 'lingyu', name: '灵玉', density: 3.0, cap: 3.0, conduct: 0.4, aff: [0, 0, 0, 0, 0.8], melt: 1400 },
    { id: 'xuangui', name: '玄龟甲', density: 2.5, cap: 1.2, conduct: 0.3, aff: [0, 0, 0.7, 0, 0.3], melt: 1300 },
    { id: 'huojing', name: '火晶', density: 2.6, cap: 2.5, conduct: 0.6, aff: [0, 0, 0, 1, 0], melt: 1200 },
  ];
  const matById = Object.fromEntries(MATERIALS.map((m) => [m.id, m]));

  // ---------- 器形（只决定几何，不决定用途） ----------
  // 局部坐标：x 向"前"（剑尖方向），y 向下
  const SHAPES = {
    rod: { name: '长条（剑/棍/针）', make: (v) => ({ shape: 'segment', axis: 'x', half: 8 + 4.5 * v, radius: 2 }) },
    disc: { name: '圆盘（环/轮/盾）', make: (v) => ({ shape: 'circle', radius: 5 + 2.2 * v }) },
    plate: { name: '薄板（符/牌/舟）', make: (v) => ({ shape: 'segment', axis: 'x', half: 6 + 3 * v, radius: 3.5 }) },
    block: { name: '方墩（底座/镇物）', make: (v) => ({ shape: 'circle', radius: 7 + 3 * v }) },
  };

  const MELT_GAP = 700; // 熔点差超过此值不能同炉

  // ---------- 熔炼 ----------
  // parts: [{ id, n(份) }]
  function smelt(parts) {
    parts = parts.filter((p) => p.n > 0 && matById[p.id]);
    if (!parts.length) return { ok: false, reason: '没有放入材料' };
    const melts = parts.map((p) => matById[p.id].melt);
    const lo = Math.min(...melts), hi = Math.max(...melts);
    if (parts.length > 1 && hi - lo > MELT_GAP) {
      const burnt = parts.filter((p) => matById[p.id].melt < hi - MELT_GAP).map((p) => matById[p.id].name);
      return { ok: false, reason: `熔点相差太大：${burnt.join('、')}在 ${hi}° 的熔炉中焚毁` };
    }
    let vol = 0, mass = 0, cap = 0, conduct = 0;
    const aff = [0, 0, 0, 0, 0];
    for (const p of parts) {
      const m = matById[p.id];
      const pm = m.density * p.n;
      vol += p.n; mass += pm;
      cap += m.cap * p.n * 10;
      conduct += m.conduct * pm;
      for (let e = 0; e < 5; e++) aff[e] += m.aff[e] * pm;
    }
    conduct /= mass;
    for (let e = 0; e < 5; e++) aff[e] /= mass;
    // 合金中的五行
    const notes = [];
    for (let a = 0; a < 5; a++) {
      const k = KE5[a], s = SHENG5[a];
      const ke = Math.min(aff[a], aff[k]);
      if (ke > 0.05) { cap *= 1 - 0.6 * ke; notes.push(`${WX5[a]}克${WX5[k]}：器质发脆，灵容 −${Math.round(60 * ke)}%`); }
      const sh = Math.min(aff[a], aff[s]);
      if (sh > 0.05) { conduct = Math.min(0.99, conduct + 0.3 * sh); notes.push(`${WX5[a]}生${WX5[s]}：灵力流转顺畅，灵导 +${(0.3 * sh).toFixed(2)}`); }
    }
    return { ok: true, vol, mass, cap, conduct, aff, notes, parts };
  }

  // 对某属性灵力的实际存量上限
  function capFor(alloy, e) {
    let f = 1 + 0.5 * alloy.aff[e];
    for (let a = 0; a < 5; a++) if (KE5[a] === e) f -= 0.6 * alloy.aff[a]; // 器物亲和克此属性
    return alloy.cap * Math.max(0.2, f);
  }

  // ---------- 烙印 ----------
  // ins: { kind: 'force'|'emit', px, py, angle(度，相对器物自身，0 前 90 上), flow(推力纹), amount(释放纹), elem(释放纹), eshape('ball'|'blade'),
  //        trigger: 'always'|'key'|'pulse'|'free', period(秒，定时) }
  function complexity(ins) {
    return ins.reduce((s, i) => s + (i.kind === 'force' ? i.flow : i.amount * 1.5) * (i.trigger === 'always' ? 1.3 : 1), 0);
  }
  function maxComplexity(alloy, geom) {
    const size = geom.shape === 'circle' ? geom.radius * 2 : geom.half * 2;
    return (10 + size) * alloy.conduct * 3;
  }

  // 炼成：材料 + 器形 + 纹路 + 炼器者神识
  function forge({ parts, shape, ins = [], shenshi = 100, name = '' }) {
    const alloy = smelt(parts);
    if (!alloy.ok) return alloy;
    const S = SHAPES[shape];
    if (!S) return { ok: false, reason: '未知器形' };
    const geom = S.make(alloy.vol);
    const cx = complexity(ins), maxC = maxComplexity(alloy, geom);
    if (cx > maxC) return { ok: false, reason: `纹路太繁复（${cx.toFixed(0)}），此器只承受得住 ${maxC.toFixed(0)}：换灵导更好的材料、加大体积，或简化纹路` };
    const need = cx * 1.5;
    if (ins.length && need > shenshi * 2) return { ok: false, reason: `刻纹需要神识 ${need.toFixed(0)}，炼器者神识 ${shenshi} 远远不够` };
    const quality = ins.length ? Math.min(1, shenshi / Math.max(1, need)) * (0.7 + 0.3 * alloy.conduct) : 1;
    const domAff = alloy.aff.indexOf(Math.max(...alloy.aff));
    return {
      ok: true,
      item: {
        name: name || '无名之器', shape, geom, parts: alloy.parts,
        mass: alloy.mass, vol: alloy.vol, cap: alloy.cap, conduct: alloy.conduct, aff: alloy.aff,
        capByElem: WX5.map((_, e) => capFor(alloy, e)),
        ins, complexity: cx, maxComplexity: maxC, quality, shenshiCost: need, notes: alloy.notes,
        domAff: alloy.aff[domAff] > 0.05 ? domAff : -1,
      },
    };
  }

  // 运转效率：灵导越高，纹路运转损耗越小
  function runCost(item, base) { return base / (Math.sqrt(item.conduct) * item.quality); }

  root.Forge = { MATERIALS, matById, SHAPES, WX5, smelt, capFor, forge, complexity, maxComplexity, runCost, MELT_GAP };
})(typeof window !== 'undefined' ? window : globalThis);
