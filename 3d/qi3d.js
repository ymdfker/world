// 3D 灵力：沿用原型规则
//   施力：每 1 灵力/秒产生 mg/30 的力（30 灵力/秒刚好托住 60 公斤的人身）；打在哪一点就在哪一点产生力与力矩
//   消耗：每秒 流量 × 0.02 × (1 + 作用点顺着力方向的速度 / 7.5 米每秒)
//   神识：同时施力的总流量有上限，超载则出力打折、方向抖动
//   灵力按属性分池（wuxing.js：五灵根各池约 200，单灵根 1000）；不施力时恢复，静立打坐恢复更快
import * as THREE from 'three';
import { BODY, BODY_POINTS, worldPoint } from './player.js?v=2';

export const QI = {
  FORCE_PER_FLOW: (BODY.mass * 9.81) / 30,
  HOLD_COST: 0.02,
  REF_SPEED: 7.5,
  SHENSHI_CAP: 100,
  REGEN: 4, REGEN_MEDITATE: 15,
};

export function createQi(scene) {
  const pool = [0, 1, 2, 3, 4].map((e) => poolMax(e));
  // 灵力粒子（纯视觉）
  const N = 600;
  const geo = new THREE.BufferGeometry();
  const posArr = new Float32Array(N * 3), colArr = new Float32Array(N * 3);
  geo.setAttribute('position', new THREE.BufferAttribute(posArr, 3));
  geo.setAttribute('color', new THREE.BufferAttribute(colArr, 3));
  const pts = new THREE.Points(geo, new THREE.PointsMaterial({ size: 0.09, vertexColors: true, transparent: true, opacity: 0.9, depthWrite: false, blending: THREE.AdditiveBlending }));
  pts.frustumCulled = false;
  scene.add(pts);
  const parts = Array.from({ length: N }, () => ({ life: 0, p: new THREE.Vector3(), v: new THREE.Vector3(), e: 0 }));
  return {
    pool, curE: -1, flow: 30, point: 3, spent: 0, load: 0, precision: 1, costRate: 0, casting: false,
    marks: [], parts, partIdx: 0, pts, posArr, colArr,
  };
}

const elemRGB = (e) => ELEM_RGB[e].map((c) => c / 255);
export const curElem = (q) => (hasElem(resolveElem(q.curE)) ? resolveElem(q.curE) : domElem());
export function cycleElem(q) {
  let n = curElem(q);
  for (let i = 0; i < 5; i++) { n = (n + 1) % 5; if (hasElem(n)) break; }
  q.curE = n;
}

function emit(q, at, dir, e, n) {
  for (let i = 0; i < n; i++) {
    const pa = q.parts[q.partIdx = (q.partIdx + 1) % q.parts.length];
    pa.life = 0.35 + Math.random() * 0.25;
    pa.p.copy(at).add(new THREE.Vector3((Math.random() - 0.5) * 0.15, (Math.random() - 0.5) * 0.15, (Math.random() - 0.5) * 0.15));
    const s = 1.5 + Math.random() * 3;
    pa.v.copy(dir).multiplyScalar(-s).add(new THREE.Vector3((Math.random() - 0.5), (Math.random() - 0.5), (Math.random() - 0.5)));
    pa.e = e;
  }
}

// intents: [{ local:[x,y,z], dir: Vector3(世界方向), flow }]
export function updateQi(q, player, intents, dt, opts = {}) {
  const e = curElem(q);
  let load = 0;
  for (const it of intents) load += it.flow;
  const precision = load > QI.SHENSHI_CAP && !opts.infiniteShenshi ? QI.SHENSHI_CAP / load : 1;
  const jitter = (1 - precision) * 0.9;
  q.load = load; q.precision = precision; q.costRate = 0; q.marks.length = 0;
  q.casting = intents.length > 0;
  const lv = player.body.linvel(), av = player.body.angvel(), t = player.body.translation();
  for (const it of intents) {
    const wp = worldPoint(player, it.local);
    const d = it.dir.clone().normalize();
    if (jitter > 0) d.add(new THREE.Vector3((Math.random() - 0.5), (Math.random() - 0.5), (Math.random() - 0.5)).multiplyScalar(jitter)).normalize();
    // 作用点速度 = v + ω × r
    const r = new THREE.Vector3(wp.x - t.x, wp.y - t.y, wp.z - t.z);
    const pv = new THREE.Vector3(lv.x, lv.y, lv.z).add(new THREE.Vector3(av.x, av.y, av.z).cross(r));
    const along = Math.max(0, pv.dot(d));
    const costRate = it.flow * QI.HOLD_COST * (1 + along / QI.REF_SPEED);
    let ratio = 1;
    if (!opts.infiniteQi) {
      const need = costRate * dt;
      const take = Math.min(q.pool[e], need);
      q.pool[e] -= take;
      ratio = need > 0 ? take / need : 1;
    }
    q.spent += costRate * dt * ratio;
    q.costRate += costRate;
    if (ratio <= 0) continue;
    const F = it.flow * QI.FORCE_PER_FLOW * precision * ratio;
    player.body.applyImpulseAtPoint({ x: d.x * F * dt, y: d.y * F * dt, z: d.z * F * dt }, { x: wp.x, y: wp.y, z: wp.z }, true);
    q.marks.push({ at: wp, dir: d, flow: it.flow });
    emit(q, wp, d, e, Math.ceil(it.flow / 12));
  }
  // 恢复
  if (!q.casting && !opts.infiniteQi) {
    const still = player.grounded && player.speed < 0.2;
    const rate = (still ? QI.REGEN_MEDITATE : QI.REGEN) * dt;
    for (let k = 0; k < 5; k++) if (hasElem(k)) q.pool[k] = Math.min(poolMax(k), q.pool[k] + (rate * lingen.counts[k]) / 36);
  }
  // 粒子
  for (let i = 0; i < q.parts.length; i++) {
    const pa = q.parts[i];
    if (pa.life > 0) { pa.life -= dt; pa.p.addScaledVector(pa.v, dt); }
    const vis = pa.life > 0;
    q.posArr[i * 3] = vis ? pa.p.x : 0; q.posArr[i * 3 + 1] = vis ? pa.p.y : -9999; q.posArr[i * 3 + 2] = vis ? pa.p.z : 0;
    const c = elemRGB(pa.e), a = vis ? Math.min(1, pa.life * 2.5) : 0;
    q.colArr[i * 3] = c[0] * a; q.colArr[i * 3 + 1] = c[1] * a; q.colArr[i * 3 + 2] = c[2] * a;
  }
  q.pts.geometry.attributes.position.needsUpdate = true;
  q.pts.geometry.attributes.color.needsUpdate = true;
}

export { BODY_POINTS };
