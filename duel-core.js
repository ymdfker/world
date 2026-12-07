// 斗法核心（纯逻辑）：两方在一条线上斗法，规则与常数全部取自功法原型
//   灵力施力：每 1 灵力/秒的流量产生 3600 的力；人身质量 60；凝形质量 = 1 + 0.4 × 灵力量
//   神识带宽：同时操控的总负荷有上限；维持凝形每点灵力占 0.3 负荷；施力负荷 = 流量
//   消耗：施力每秒消耗 流量 × 0.02；护体与受控凝形里的灵力不算消耗——只有被对撞抵消、逸散、施力的部分才真正耗掉
//   收回：受控凝形被闪开即收回；斗法结束时护体与仍受控的凝形收回体内
//   五行：凝形打在护体上按相克 1:2、相生吞噬/资敌、同属性 1:1 结算（同一套 wxClash）
//   伤害：剩余附着灵力 × 0.8 + 冲击动能（½mv² × 1/200000，速度过低不计），护体先吸收动能
//   逸散：脱离操控的凝形每秒逸散 35%
//   追踪：亲手发出的凝形飞行中仍受神识操控，施法者持续施力修正方向（追踪加速度 = 推力 / 凝形质量 / 距离衰减）
//   闪避：被瞄准时用推力横移；横移加速度扣除对方追踪加速度后，飞行期间横移距离超过（身体半径+凝形半径）即闪开
//         法宝、阵法放出的凝形无神识操控，不追踪
//   法宝：用自存灵力出手，不占神识；释放速度 380；阵法在原地定时释放
// 仍是假设（会标明）：未练功法者运用灵力效率按 0.5；血量低于 35% 想逃；肉身底子 100；察觉反应延迟 0–0.15 秒
(function (root) {
  const C = {
    FORCE: 3600, BODY_MASS: 60, HOLD_COST: 0.02, HOLD_LOAD: 0.3,
    KINETIC_K: 1 / 200000, MIN_IMPACT: 180, EMIT_SPEED: 380,
    DRAG: 0.0006, C_DRAG: 0.002, RANGE: 650, BODY_R: 8,
    START_D: 300, DT: 0.1, MAX_T: 60, PUSH_T: 0.3, FREE_DECAY: 0.35, HELD_DECAY: 0.01,
    BASE_EFF: 0.5, YIELD_HP: 0.35, KEY_INTERVAL: 1.0,
  };
  const SHENG = [2, 3, 1, 4, 0], KE = [1, 4, 3, 0, 2];
  function rel(a, b) {
    if (a === b) return 'same';
    if (KE[a] === b) return 'ke';
    if (KE[b] === a) return 'beike';
    if (SHENG[a] === b) return 'sheng';
    return 'beisheng';
  }
  function clash(e1, q1, e2, q2) {
    const r = rel(e1, e2);
    if (r === 'same') { const m = Math.min(q1, q2); return [q1 - m, q2 - m]; }
    if (r === 'ke') { const m = Math.min(q1, q2 / 2); return [q1 - m, q2 - 2 * m]; }
    if (r === 'beike') { const m = Math.min(q2, q1 / 2); return [q1 - 2 * m, q2 - m]; }
    if (r === 'sheng') return [0, q2 + q1];
    return [q1 + q2, 0];
  }

  // fighter 描述：
  // { id, side, pools[5], counts[5], S(神识), hpMax, aggr, caution, killIntent,
  //   atk: { eff, e(-1=任意), combo } | null, body: { eff } | null,
  //   arts: [{ kind:'emit', amount, e, stored, cost }, { kind:'force', accel, stored, cost }],
  //   formation: { amount, e, stored, cost, period } | null, home(是否在自家阵旁), wuxing(是否按五行) }
  function makeState(f, x) {
    return {
      f, x, v: 0, hp: f.hpMax, pools: f.pools.slice(), pools0: f.pools.reduce((s, q) => s + q, 0),
      shield: 0, shieldE: f.counts.indexOf(Math.max(...f.counts)), atkCd: 0, keyCd: 0, formCd: 0,
      fleeing: false, escaped: false, dead: false, spent: 0, dealt: 0, taken: 0, use: {},
      arts: (f.arts || []).map((a) => ({ ...a })), formation: f.formation ? { ...f.formation } : null,
    };
  }
  const total = (p) => p.reduce((s, q) => s + q, 0);
  function draw(st, e, amt, cat) {
    const take = Math.min(st.pools[e], amt);
    st.pools[e] -= take; st.spent += take;
    st.use[cat || 'other'] = (st.use[cat || 'other'] || 0) + take;
    return take;
  }
  function drawAny(st, amt, elems, cat) {
    let got = 0;
    for (const e of elems) { if (got >= amt) break; got += draw(st, e, amt - got, cat); }
    return got;
  }
  function recall(st, e, amt) {
    st.pools[e] += amt; st.spent -= amt;
    st.use['收回'] = (st.use['收回'] || 0) - amt;
  }
  const effAtk = (st, e) => {
    const a = st.f.atk;
    if (!a) return C.BASE_EFF;
    if (a.combo || a.e === -1 || a.e === e) return Math.max(C.BASE_EFF, a.eff);
    return C.BASE_EFF;
  };
  const effBody = (st) => Math.max(C.BASE_EFF, st.f.body ? st.f.body.eff : 0);
  const forceAccel = (st) => st.arts.filter((a) => a.kind === 'force' && a.stored > 0.5).reduce((s, a) => s + a.accel, 0);
  function spendForceArts(st, dt) { for (const a of st.arts) if (a.kind === 'force' && a.stored > 0) a.stored = Math.max(0, a.stored - a.cost * dt); }

  function shares(f, fleeing) {
    if (fleeing) return { shield: 0.2, atk: 0, dodge: 0.8 };
    let atk = 0.3 + 0.4 * f.aggr, shield = 0.2 + 0.4 * f.caution, dodge = 0.15;
    const s = atk + shield + dodge;
    return { shield: shield / s, atk: atk / s, dodge: dodge / s };
  }

  // 预估一次出手：挑剩余伤害最大的属性
  function pickAttack(st, foe, band) {
    const f = st.f;
    const m0 = band * 0.5;
    const valid = [0, 1, 2, 3, 4].filter((e) => f.counts[e] >= (f.atk && f.atk.combo ? 5 : 1));
    let best = null;
    for (let e = 0; e < 5; e++) {
      if (!f.counts[e]) continue;
      const avail = f.atk && f.atk.combo && valid.length >= 3 && valid.includes(e) ? valid.reduce((s, x) => s + st.pools[x], 0) : st.pools[e];
      const m = Math.min(m0, avail);
      if (m < 0.5) continue;
      const left = f.wuxing === false ? Math.max(0, m - foe.shield) : clash(e, m, foe.shieldE, foe.shield)[0];
      const score = left + m * 0.01;
      if (!best || score > best.score) best = { e, m, score, pooled: avail > st.pools[e] };
    }
    return best;
  }

  function duel(sideA, sideB, rng = Math.random, opts = {}) {
    const states = [];
    sideA.forEach((f, i) => states.push(makeState(f, -i * 20)));
    sideB.forEach((f, i) => states.push(makeState(f, C.START_D + i * 20)));
    states.forEach((s, i) => { s.side = i < sideA.length ? 0 : 1; });
    const principal = [states[0], states[sideA.length]];
    const constructs = [];
    let pursue = [null, null];
    let t = 0;
    const alive = (s) => !s.dead && !s.escaped;
    const order = states.slice();
    for (; t < C.MAX_T; t += C.DT) {
      // 每帧随机行动先后，避免先手偏差
      for (let i = order.length - 1; i > 0; i--) { const j = Math.floor(rng() * (i + 1)); [order[i], order[j]] = [order[j], order[i]]; }
      for (const st of order) {
        if (!alive(st)) continue;
        const f = st.f;
        const foeP = principal[1 - st.side];
        const target = alive(foeP) ? foeP : states.find((x) => x.side !== st.side && alive(x));
        if (!target) break;
        const d = Math.abs(target.x - st.x);
        const sh = shares(f, st.fleeing);
        // 护体：用主属性灵力维持（占神识）
        st.shield *= 1 - C.HELD_DECAY * C.DT;
        const shieldCap = (f.S * sh.shield) / C.HOLD_LOAD;
        if (st.shield < shieldCap) st.shield += draw(st, st.shieldE, Math.min(shieldCap - st.shield, f.S * sh.shield * C.DT), '护体');
        // 出手
        st.atkCd -= C.DT; st.keyCd -= C.DT; st.formCd -= C.DT;
        const engage = !st.fleeing && d <= C.RANGE && !(target.fleeing && pursue[st.side] === false);
        if (engage && st.atkCd <= 0) {
          const band = f.S * sh.atk;
          const pick = pickAttack(st, target, band);
          if (pick) {
            const valid = [0, 1, 2, 3, 4].filter((e) => f.counts[e] >= 5);
            const got = pick.pooled ? drawAny(st, pick.m, [pick.e, ...valid.filter((x) => x !== pick.e)], '凝形') : draw(st, pick.e, pick.m, '凝形');
            const push = band * 0.5;
            const mass = 1 + 0.4 * got;
            const v = (effAtk(st, pick.e) * push * C.FORCE * C.PUSH_T) / mass;
            // 飞行中持续以同样流量追踪修正（距离衰减取平均距离）
            const steer = (effAtk(st, pick.e) * push * C.FORCE) / mass / (1 + d / 2 / 200);
            draw(st, st.shieldE, push * C.HOLD_COST * (C.PUSH_T + d / Math.max(v, 1)), '推送追踪');
            constructs.push({ from: st, to: target, x: st.x, v: Math.sign(target.x - st.x) * v, m: got, e: pick.e, mass, t: 0, steer });
            st.atkCd = C.PUSH_T + 0.2;
          }
        }
        // 法宝：按键释放（不占神识，须在神识范围内）
        if (engage && st.keyCd <= 0) {
          for (const a of st.arts) {
            if (a.kind !== 'emit' || a.stored < a.cost) continue;
            a.stored -= a.cost;
            constructs.push({ from: st, to: target, x: st.x, v: Math.sign(target.x - st.x) * C.EMIT_SPEED, m: a.amount, e: a.e, mass: 1 + 0.4 * a.amount, t: 0 });
          }
          st.keyCd = C.KEY_INTERVAL;
        }
        // 阵法：在自家阵旁，阵自己定时开火
        if (st.formation && f.home && st.formCd <= 0 && st.formation.stored >= st.formation.cost && d <= C.RANGE) {
          st.formation.stored -= st.formation.cost;
          constructs.push({ from: st, to: target, x: st.x, v: Math.sign(target.x - st.x) * C.EMIT_SPEED, m: st.formation.amount, e: st.formation.e, mass: 1 + 0.4 * st.formation.amount, t: 0 });
          st.formCd = st.formation.period;
        }
        // 移动：逃者全力远遁；追者全力追
        let accel = 0;
        if (st.fleeing) {
          accel = (effBody(st) * f.S * sh.dodge * C.FORCE) / C.BODY_MASS + forceAccel(st);
          draw(st, st.shieldE, f.S * sh.dodge * C.HOLD_COST * C.DT, '遁走追击');
          spendForceArts(st, C.DT);
          st.v += Math.sign(st.x - target.x || 1) * accel * C.DT;
        } else if (target.fleeing && pursue[st.side]) {
          accel = (effBody(st) * f.S * (sh.dodge + sh.shield * 0.5) * C.FORCE) / C.BODY_MASS + forceAccel(st);
          draw(st, st.shieldE, f.S * sh.dodge * C.HOLD_COST * C.DT, '遁走追击');
          spendForceArts(st, C.DT);
          st.v += Math.sign(target.x - st.x) * accel * C.DT;
        }
        st.v -= Math.sign(st.v) * Math.min(Math.abs(st.v), C.DRAG * st.v * st.v * C.DT);
        st.x += st.v * C.DT;
        if (st.fleeing && d > C.RANGE) st.escaped = true;
        // 想逃
        if (!st.fleeing && st.hp < C.YIELD_HP * f.hpMax) {
          st.fleeing = true;
          const other = 1 - st.side;
          if (st === principal[st.side] && pursue[other] === null) pursue[other] = rng() < (principal[other].f.killIntent || 0);
        }
      }
      // 凝形飞行与命中
      for (let i = constructs.length - 1; i >= 0; i--) {
        const c = constructs[i];
        c.t += C.DT;
        c.m *= 1 - (c.steer ? C.HELD_DECAY : C.FREE_DECAY) * C.DT;
        c.v -= Math.sign(c.v) * Math.min(Math.abs(c.v), C.C_DRAG * c.v * c.v * C.DT);
        c.x += c.v * C.DT;
        const tgt = c.to;
        if (!alive(tgt) || c.m < 0.3 || Math.abs(c.v) < 5) { constructs.splice(i, 1); continue; }
        const r = C.BODY_R + 3 + 0.25 * c.m;
        if (Math.abs(c.x - tgt.x) > r && Math.sign(tgt.x - c.x) === Math.sign(c.v)) continue;
        constructs.splice(i, 1);
        // 闪避：飞行期间用推力横移
        const tf = Math.max(0, c.t - rng() * 0.15); // 察觉与反应需要时间
        const sh = shares(tgt.f, tgt.fleeing);
        const aDodge = (effBody(tgt) * tgt.f.S * sh.dodge * C.FORCE) / C.BODY_MASS + forceAccel(tgt);
        draw(tgt, tgt.shieldE, tgt.f.S * sh.dodge * C.HOLD_COST * Math.min(tf, 1), '闪避');
        if (0.5 * Math.max(0, aDodge - (c.steer || 0)) * tf * tf > r) {
          // 闪开：受控凝形收回施法者体内
          if (c.steer && alive(c.from)) recall(c.from, c.e, c.m);
          continue;
        }
        // 命中：五行结算 → 护体吸收动能 → 伤肉身
        let left = c.m, kin = Math.abs(c.v) >= C.MIN_IMPACT ? 0.5 * c.mass * c.v * c.v * C.KINETIC_K : 0;
        if (tgt.shield > 0.05 && left > 0) {
          const [q1, q2] = tgt.f.wuxing === false ? [Math.max(0, left - tgt.shield), Math.max(0, tgt.shield - left)] : clash(c.e, left, tgt.shieldE, tgt.shield);
          left = q1; tgt.shield = q2;
        }
        const ab = Math.min(tgt.shield, kin); tgt.shield -= ab; kin -= ab;
        const dmg = left * 0.8 + kin;
        tgt.hp -= dmg; tgt.taken += dmg; c.from.dealt += dmg;
        if (tgt.hp <= 0) tgt.dead = true;
      }
      // 结束判定
      const pA = principal[0], pB = principal[1];
      if (!alive(pA) || !alive(pB)) break;
      if (pA.fleeing && pursue[1] === false) { pA.escaped = true; break; }
      if (pB.fleeing && pursue[0] === false) { pB.escaped = true; break; }
      if (total(pA.pools) < 0.5 && total(pB.pools) < 0.5 && !constructs.length) break;
    }
    // 斗法结束：护体与仍受控的凝形收回体内
    for (const st of states) {
      if (st.dead) continue;
      if (st.shield > 0) { recall(st, st.shieldE, st.shield); st.shield = 0; }
    }
    for (const c of constructs) if (c.steer && !c.from.dead) recall(c.from, c.e, c.m);
    const [pA, pB] = principal;
    let winner;
    if (pA.dead || pA.escaped) winner = 1;
    else if (pB.dead || pB.escaped) winner = 0;
    else {
      // 未分生死：比伤势，伤势相同比余力
      const ha = pA.hp / pA.f.hpMax, hb = pB.hp / pB.f.hpMax;
      if (Math.abs(ha - hb) > 0.01) winner = ha > hb ? 0 : 1;
      else { const qa = total(pA.pools) + pA.shield, qb = total(pB.pools) + pB.shield; winner = Math.abs(qa - qb) > 0.5 ? (qa > qb ? 0 : 1) : (rng() < 0.5 ? 0 : 1); }
    }
    const loser = principal[1 - winner];
    return {
      winner, time: t, loserDied: loser.dead, loserEscaped: loser.escaped || (!loser.dead && !loser.escaped),
      states: states.map((s) => ({ id: s.f.id, side: s.side, use: s.use, shield: s.shield, pools: s.pools.slice(), hp: s.hp, hpMax: s.f.hpMax, dead: s.dead, spent: s.spent, dealt: s.dealt, taken: s.taken, arts: s.arts, formation: s.formation })),
    };
  }

  root.Duel = { C, duel, clash, rel };
})(typeof window !== 'undefined' ? window : globalThis);
