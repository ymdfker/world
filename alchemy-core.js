// 炼丹 · 规则核心（纯逻辑，不含界面）
// 只定：草药属性 + 炉中的基本物理/五行规则 + 收丹与服丹规则。不定任何丹方。
//
// 规则：
//   1. 化药：炉温超过草药的化开温度，草药按温差释放灵气与杂质；寒性药化开时吸热，热性药放热
//   2. 焦糊：炉温超过草药的焦糊温度，药中尚未释放的灵气焦化为杂质
//   3. 炉中五行（与功法、斗法同一套）：
//        相生：A 生 B，需要火候，A 逐渐转化为 B（转化中略有损耗）
//        相克：A 克 B，按 1:2 湮灭，并剧烈放热（可能连锁升温）
//   4. 淬炼：炉温高于 450 时杂质被缓慢烧去；但温度越高，灵气逸散越快
//   5. 神识：散在炉中的灵气需神识约束；灵气越多、属性越杂负荷越大；超载则灵气外逸
//   6. 炸炉：炉温超过上限即炸炉，炉中一切化为乌有
//   7. 收丹：炉温须在 200–600 之间；炉中灵气凝聚成丹，丹的一切属性由此刻炉中所剩决定
//   8. 服丹：只吸收与自身灵根相符的部分（同世界模拟）；杂质成为丹毒；寒热过度伤及经脉，耐受度取决于灵根
(function (root) {
  const WX5 = ['金', '木', '水', '火', '土'];
  const SHENG5 = [2, 3, 1, 4, 0];
  const KE5 = [1, 4, 3, 0, 2];

  // ---------- 基础草药（只有属性，没有"用途"） ----------
  // q: 每份所含 [金,木,水,火,土] 灵气；imp: 杂质；temp: 药性（-1 极寒 … +1 极热）
  // melt: 化开温度；burn: 焦糊温度
  const HERBS = [
    { id: 'qingling', name: '青灵草', q: [0, 10, 0, 0, 0], imp: 3, temp: 0, melt: 150, burn: 600 },
    { id: 'chiyan', name: '赤焰花', q: [0, 0, 0, 10, 0], imp: 2, temp: 0.6, melt: 250, burn: 750 },
    { id: 'hantan', name: '寒潭莲', q: [0, 0, 10, 0, 0], imp: 2, temp: -0.6, melt: 120, burn: 500 },
    { id: 'jinxian', name: '金线藤', q: [10, 0, 0, 0, 0], imp: 4, temp: 0, melt: 400, burn: 850 },
    { id: 'huangjing', name: '黄精根', q: [0, 0, 0, 0, 10], imp: 5, temp: 0.1, melt: 300, burn: 800 },
    { id: 'xueshen', name: '雪参', q: [0, 3, 14, 0, 0], imp: 3, temp: -1, melt: 100, burn: 450 },
    { id: 'huolong', name: '火龙果', q: [0, 2, 0, 16, 0], imp: 4, temp: 1, melt: 200, burn: 650 },
    { id: 'zizhi', name: '紫芝', q: [0, 8, 6, 0, 0], imp: 2, temp: -0.1, melt: 180, burn: 550 },
    { id: 'tiegu', name: '铁骨草', q: [8, 0, 0, 0, 6], imp: 6, temp: 0.1, melt: 380, burn: 820 },
    { id: 'yuehua', name: '月华露', q: [0, 0, 8, 0, 0], imp: 0.5, temp: -0.3, melt: 60, burn: 400 },
    { id: 'xueteng', name: '血藤', q: [0, 7, 0, 7, 0], imp: 8, temp: 0.4, melt: 220, burn: 700 },
    { id: 'dilong', name: '地龙根', q: [2, 0, 0, 0, 12], imp: 3, temp: 0, melt: 320, burn: 900 },
  ];
  const herbById = Object.fromEntries(HERBS.map((h) => [h.id, h]));

  // ---------- 炉 ----------
  const C = {
    AMBIENT: 20,
    HEAT_GAIN: 1.25,       // 每 1 点火力每秒升温
    HEAT_LOSS: 0.05,       // 每秒向环境散热比例（火力 20 ≈ 稳定在 520°，约 20 秒升到位）
    T_MAX: 900,            // 炸炉温度
    DISSOLVE_K: 0.0003,    // 化药速度：每超出化开温度 1°，每秒化开的比例
    DISSOLVE_MAX: 0.2,
    TEMP_HEAT: 60,         // 药性：每化开 1 份，炉温变化 temp × 60
    CHAR_K: 0.0005,        // 焦糊：每超出焦糊温度 1°，每秒焦化比例
    SHENG_K: 0.05,         // 相生速率
    SHENG_LOSS: 0.05,      // 相生转化损耗
    KE_K: 0.08,            // 相克速率
    KE_HEAT: 15,           // 相克每湮灭 1 点克方灵气放热
    KE_IMP: 0.5,           // 相克生成浊气（杂质）
    REFINE_T: 450,         // 淬炼起始温度
    REFINE_K: 0.0004,      // 每高出 1°，每秒烧去杂质比例
    LEAK_BASE: 0.004,      // 灵气每秒自然逸散比例
    LEAK_HOT_T: 600,       // 高于此温度逸散加剧
    CONDENSE_TMIN: 200, CONDENSE_TMAX: 600,
    CONDENSE_KEEP: 0.9,    // 收丹时灵气凝入丹中的比例
    PILL_SIZE: 25,         // 约每 25 点灵气成一颗丹
  };

  function newFurnace(opts = {}) {
    return {
      t: 0, T: C.AMBIENT, fire: 0,
      shenshi: opts.shenshi ?? 100,        // 炼丹者神识
      herbs: [],                           // 炉中未化尽的药：{ id, left(剩余比例), charred }
      pool: [0, 0, 0, 0, 0],               // 已化开的灵气
      imp: 0,                              // 杂质（含焦糊、浊气）
      heatSig: 0,                          // 药性累计（Σ 化开灵气 × 药性），决定成丹寒热
      qiReleased: 0,
      exploded: false, done: false,
      events: [],                          // 本次炼制中发生的事（用于界面提示）
      stats: { sheng: [0, 0, 0, 0, 0], ke: [0, 0, 0, 0, 0], charred: 0, refined: 0, leaked: 0 },
      load: 0, overload: false,
    };
  }

  function addHerb(f, id, n = 1) {
    if (f.exploded || f.done) return;
    for (let i = 0; i < n; i++) f.herbs.push({ id, left: 1 });
  }

  const poolTotal = (f) => f.pool.reduce((s, x) => s + x, 0);

  // 推进 dt 秒
  function step(f, dt) {
    if (f.exploded || f.done) return;
    f.t += dt;
    // 火力与散热
    f.T += (f.fire * C.HEAT_GAIN - C.HEAT_LOSS * (f.T - C.AMBIENT)) * dt;

    // 1-2. 化药与焦糊
    for (const h of f.herbs) {
      if (h.left <= 0) continue;
      const H = herbById[h.id];
      if (f.T > H.melt) {
        const r = Math.min(h.left, Math.min(C.DISSOLVE_MAX, C.DISSOLVE_K * (f.T - H.melt)) * dt);
        h.left -= r;
        let qsum = 0;
        for (let e = 0; e < 5; e++) { f.pool[e] += H.q[e] * r; qsum += H.q[e] * r; }
        f.imp += H.imp * r;
        f.T += H.temp * C.TEMP_HEAT * r;
        f.heatSig += H.temp * qsum;
        f.qiReleased += qsum;
      }
      if (f.T > H.burn && h.left > 0) {
        // 未化开的部分焦化：灵气变杂质
        const c = Math.min(h.left, C.CHAR_K * (f.T - H.burn) * dt);
        h.left -= c;
        const lost = H.q.reduce((s, x) => s + x, 0) * c;
        f.imp += lost + H.imp * c;
        f.stats.charred += lost;
      }
    }
    f.herbs = f.herbs.filter((h) => h.left > 1e-4);

    // 3. 炉中五行
    const tot = poolTotal(f);
    if (tot > 0.01) {
      const fT = Math.max(0, Math.min(1.5, (f.T - 200) / 300)); // 相生需要火候
      for (let a = 0; a < 5; a++) {
        const b = SHENG5[a];
        if (f.pool[a] <= 0 || f.pool[b] <= 0) continue;
        const d = Math.min(f.pool[a], C.SHENG_K * f.pool[a] * (f.pool[b] / (f.pool[b] + 5)) * fT * dt);
        f.pool[a] -= d;
        f.pool[b] += d * (1 - C.SHENG_LOSS);
        f.stats.sheng[a] += d;
      }
      for (let a = 0; a < 5; a++) {
        const b = KE5[a];
        if (f.pool[a] <= 0 || f.pool[b] <= 0) continue;
        let d = C.KE_K * (f.pool[a] * f.pool[b]) / Math.max(1, poolTotal(f)) * (0.5 + f.T / 600) * dt;
        d = Math.min(d, f.pool[a], f.pool[b] / 2);
        f.pool[a] -= d;
        f.pool[b] -= 2 * d;
        f.T += d * C.KE_HEAT;
        f.imp += d * C.KE_IMP;
        f.stats.ke[a] += d;
      }
    }

    // 4. 淬炼
    if (f.T > C.REFINE_T && f.imp > 0) {
      const r = Math.min(f.imp, f.imp * C.REFINE_K * (f.T - C.REFINE_T) * dt);
      f.imp -= r;
      f.stats.refined += r;
    }

    // 5. 神识约束与逸散
    const total = poolTotal(f);
    const kinds = f.pool.filter((x) => x > 0.5).length;
    f.load = total * 0.5 * (1 + 0.3 * Math.max(0, kinds - 1));
    f.overload = f.load > f.shenshi;
    let leak = C.LEAK_BASE * (1 + Math.max(0, f.T - C.LEAK_HOT_T) / 200);
    if (f.overload) leak += (0.1 * (f.load - f.shenshi)) / f.load;
    for (let e = 0; e < 5; e++) {
      const l = f.pool[e] * Math.min(1, leak * dt);
      f.pool[e] -= l;
      f.stats.leaked += l;
    }

    // 6. 炸炉
    if (f.T > C.T_MAX) {
      f.exploded = true;
      f.events.push({ t: f.t, type: 'explode' });
    }
  }

  // 7. 收丹
  function condense(f) {
    if (f.exploded || f.done) return { ok: false, reason: '炉已毁或已收丹' };
    if (f.T < C.CONDENSE_TMIN) return { ok: false, reason: `炉温 ${Math.round(f.T)}° 太低，灵气凝不住（需 ${C.CONDENSE_TMIN}–${C.CONDENSE_TMAX}°）` };
    if (f.T > C.CONDENSE_TMAX) return { ok: false, reason: `炉温 ${Math.round(f.T)}° 太高，灵气躁动收不拢（需 ${C.CONDENSE_TMIN}–${C.CONDENSE_TMAX}°）` };
    const total = poolTotal(f);
    if (total < 5) return { ok: false, reason: '炉中灵气太少，不足以成丹' };
    f.done = true;
    // 神识超载时，收丹时也会散失一部分
    const keep = C.CONDENSE_KEEP * (f.overload ? f.shenshi / f.load : 1);
    const q = f.pool.map((x) => x * keep);
    const qt = q.reduce((s, x) => s + x, 0);
    const n = Math.max(1, Math.floor(qt / C.PILL_SIZE));
    // 未化尽的药渣也混进丹里成为杂质
    let residue = 0;
    for (const h of f.herbs) {
      const H = herbById[h.id];
      residue += (H.q.reduce((s, x) => s + x, 0) * 0.5 + H.imp) * h.left;
    }
    const pill = {
      count: n,
      q: q.map((x) => x / n),                       // 每颗丹的各属性灵气
      imp: (f.imp + residue) / n,                   // 每颗丹的杂质
      temp: f.qiReleased > 0 ? Math.max(-1, Math.min(1, f.heatSig / f.qiReleased)) : 0, // 寒热
    };
    return { ok: true, pill: describePill(pill) };
  }

  // 只描述属性，不起名字
  function describePill(p) {
    const qt = p.q.reduce((s, x) => s + x, 0);
    const order = p.q.map((x, e) => [x, e]).sort((a, b) => b[0] - a[0]);
    const main = order[0][1];
    const second = order[1][0] >= qt * 0.25 ? order[1][1] : -1;
    const purity = qt / (qt + p.imp);
    const grade = purity >= 0.9 ? '极纯' : purity >= 0.75 ? '纯' : purity >= 0.5 ? '杂' : '浊';
    const heat = p.temp > 0.45 ? '燥热' : p.temp > 0.15 ? '温' : p.temp < -0.45 ? '阴寒' : p.temp < -0.15 ? '凉' : '平';
    const tier = qt >= 40 ? '强' : qt >= 20 ? '中' : '弱';
    return {
      ...p, total: qt, main, second, purity, grade, heat, tier,
      kind: `${WX5[main]}${second >= 0 ? WX5[second] : ''}·${grade}·${heat}`, // 图鉴分类键
      label: `${WX5[main]}${second >= 0 ? '兼' + WX5[second] : ''}属性　灵气 ${qt.toFixed(1)}（${tier}）　纯度 ${(purity * 100).toFixed(0)}%（${grade}）　药性 ${heat}　丹毒 ${p.imp.toFixed(1)}`,
    };
  }

  // 8. 服丹：counts 为 36 窍穴的五行分布
  function takePill(pill, counts) {
    const eff = counts.map((c) => (c > 0 ? Math.pow(c / 36, 1.3) : 0));
    let gained = 0;
    const byE = [0, 0, 0, 0, 0];
    for (let e = 0; e < 5; e++) {
      const v = Math.min(1, 1.5 * eff[e] + 0.1);
      byE[e] = pill.q[e] * v;
      gained += byE[e];
    }
    // 寒热耐受：火灵根耐热，水灵根耐寒
    const tolHot = 0.3 + (counts[3] / 36) * 0.9;
    const tolCold = 0.3 + (counts[2] / 36) * 0.9;
    const over = pill.temp > 0 ? Math.max(0, pill.temp - tolHot) : Math.max(0, -pill.temp - tolCold);
    const harm = over * pill.total * 0.8;
    const toxin = pill.imp;
    return { gained, byE, toxin, harm, net: gained - toxin - harm };
  }

  root.Alchemy = { HERBS, herbById, C, WX5, newFurnace, addHerb, step, condense, takePill, describePill, poolTotal };
})(typeof window !== 'undefined' ? window : globalThis);
