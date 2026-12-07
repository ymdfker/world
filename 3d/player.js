// 角色：刚体胶囊（身高 1.7 米、60 公斤），可转动（灵力打在不同部位会产生力矩），靠肌肉保持平衡
import * as THREE from 'three';

export const BODY = { mass: 60, radius: 0.28, half: 0.57 }; // 胶囊：半高 0.57 + 半径 0.28 ≈ 总高 1.7
const WALK = 4.5, RUN = 8, ACCEL = 30, JUMP_V = 5.2, GROUND_FRICTION = 18;

// 身体部位（局部坐标：原点在质心，y 上，z 前，x 左）
export const BODY_POINTS = [
  { key: 'head', name: '头', p: [0, 0.72, 0] },
  { key: 'chest', name: '胸', p: [0, 0.3, 0.16] },
  { key: 'back', name: '后背', p: [0, 0.3, -0.16] },
  { key: 'waist', name: '腰（质心）', p: [0, 0, 0] },
  { key: 'lhand', name: '左手', p: [0.36, 0.1, 0.05] },
  { key: 'rhand', name: '右手', p: [-0.36, 0.1, 0.05] },
  { key: 'lfoot', name: '左脚', p: [0.1, -0.82, 0.05] },
  { key: 'rfoot', name: '右脚', p: [-0.1, -0.82, 0.05] },
];

export function createPlayer(scene, RAPIER, physWorld, spawn) {
  const body = physWorld.createRigidBody(
    RAPIER.RigidBodyDesc.dynamic().setTranslation(spawn.x, spawn.y + 1.5, spawn.z).setCanSleep(false).setAngularDamping(0.5),
  );
  const col = physWorld.createCollider(
    RAPIER.ColliderDesc.capsule(BODY.half, BODY.radius).setMass(BODY.mass).setFriction(0.0).setRestitution(0),
    body,
  );

  // 外形：躯干、头、腿、手臂，脸朝 +z
  const g = new THREE.Group();
  const skin = new THREE.MeshLambertMaterial({ color: '#e8d9b5' }), robe = new THREE.MeshLambertMaterial({ color: '#3d5a80' });
  const torso = new THREE.Mesh(new THREE.CapsuleGeometry(0.22, 0.55, 4, 10), robe); torso.position.y = 0.15;
  const head = new THREE.Mesh(new THREE.SphereGeometry(0.14, 16, 12), skin); head.position.y = 0.72;
  const legs = new THREE.Mesh(new THREE.CylinderGeometry(0.16, 0.2, 0.7, 10), robe); legs.position.y = -0.5;
  const armGeo = new THREE.CapsuleGeometry(0.06, 0.5, 4, 8);
  const larm = new THREE.Mesh(armGeo, robe); larm.position.set(0.3, 0.22, 0);
  const rarm = new THREE.Mesh(armGeo, robe); rarm.position.set(-0.3, 0.22, 0);
  const eye = new THREE.Mesh(new THREE.BoxGeometry(0.12, 0.03, 0.03), new THREE.MeshBasicMaterial({ color: '#111' })); eye.position.set(0, 0.74, 0.13);
  for (const m of [torso, head, legs, larm, rarm]) m.castShadow = true;
  g.add(torso, head, legs, larm, rarm, eye);
  scene.add(g);

  return { body, col, mesh: g, yaw: 0, grounded: false, speed: 0, upright: true };
}

const _q = new THREE.Quaternion(), _v = new THREE.Vector3(), _up = new THREE.Vector3();
export function bodyQuat(p) { const r = p.body.rotation(); return _q.set(r.x, r.y, r.z, r.w); }
// 局部点 → 世界坐标
export function worldPoint(p, local, out = new THREE.Vector3()) {
  const t = p.body.translation();
  return out.set(local[0], local[1], local[2]).applyQuaternion(bodyQuat(p)).add(new THREE.Vector3(t.x, t.y, t.z));
}

function checkGround(p, RAPIER, physWorld) {
  const t = p.body.translation();
  const ray = new RAPIER.Ray({ x: t.x, y: t.y, z: t.z }, { x: 0, y: -1, z: 0 });
  const hit = physWorld.castRay(ray, BODY.half + BODY.radius + 0.15, true, undefined, undefined, p.col);
  return !!hit;
}

export function updatePlayer(p, input, camYaw, dt, RAPIER, physWorld) {
  p.grounded = checkGround(p, RAPIER, physWorld);
  const v = p.body.linvel();
  const up = _up.set(0, 1, 0).applyQuaternion(bodyQuat(p));
  p.upright = up.y > 0.8;

  // ---- 肌肉：走、跑、跳（只在站稳时），超过凡人速度后肌肉不再出力 ----
  const fx = Math.sin(camYaw), fz = Math.cos(camYaw);
  let mx = 0, mz = 0;
  if (input.KeyW) { mx += fx; mz += fz; }
  if (input.KeyS) { mx -= fx; mz -= fz; }
  if (input.KeyA) { mx += fz; mz -= fx; }
  if (input.KeyD) { mx -= fz; mz += fx; }
  const len = Math.hypot(mx, mz);
  const target = input.ShiftLeft || input.ShiftRight ? RUN : WALK;
  let nvx = v.x, nvz = v.z, nvy = v.y;
  if (p.grounded && p.upright) {
    if (len) {
      const dx = mx / len, dz = mz / len;
      const along = v.x * dx + v.z * dz;
      if (along < target) { const add = Math.min(ACCEL * dt, target - along); nvx += dx * add; nvz += dz * add; }
      // 侧滑修正
      const side = v.x * dz - v.z * dx;
      const fix = Math.sign(side) * Math.min(Math.abs(side), ACCEL * dt);
      nvx -= dz * fix; nvz += dx * fix;
    } else {
      const sp = Math.hypot(v.x, v.z), dec = GROUND_FRICTION * dt;
      if (sp <= dec) { nvx = 0; nvz = 0; } else { nvx -= (v.x / sp) * dec; nvz -= (v.z / sp) * dec; }
    }
    if (input.Space) nvy = JUMP_V;
  } else if (len) {
    nvx += (mx / len) * ACCEL * 0.15 * dt; nvz += (mz / len) * ACCEL * 0.15 * dt;
  }
  p.body.setLinvel({ x: nvx, y: nvy, z: nvz }, true);
  if (len) p.yaw = Math.atan2(mx, mz);

  // ---- 平衡：把身体扶正、转向面朝方向；地上肌肉强，空中很弱（所以空中可被灵力翻转） ----
  const w = p.body.angvel();
  const K = p.grounded ? 400 : 6, C = p.grounded ? 60 : 1.5, MAX = p.grounded ? 600 : 12;
  // 竖直方向误差：up × 世界上方
  const err = new THREE.Vector3().crossVectors(up, new THREE.Vector3(0, 1, 0));
  const ang = Math.asin(Math.min(1, err.length()));
  if (err.lengthSq() > 1e-8) err.normalize().multiplyScalar(ang * K);
  // 朝向：绕竖直轴转向 yaw
  const fwd = _v.set(0, 0, 1).applyQuaternion(bodyQuat(p));
  const curYaw = Math.atan2(fwd.x, fwd.z);
  let dy = p.yaw - curYaw;
  while (dy > Math.PI) dy -= Math.PI * 2;
  while (dy < -Math.PI) dy += Math.PI * 2;
  const yawT = p.grounded ? dy * 40 : 0;
  const tau = new THREE.Vector3(err.x - C * w.x, err.y + yawT - C * w.y, err.z - C * w.z);
  if (tau.length() > MAX) tau.setLength(MAX);
  // 角加速度 × 惯量近似（胶囊绕横轴约 mL²/12）
  const I = (BODY.mass * 1.7 * 1.7) / 12;
  p.body.applyTorqueImpulse({ x: tau.x * I * dt, y: tau.y * I * 0.2 * dt, z: tau.z * I * dt }, true);
  p.speed = Math.hypot(nvx, nvz);
}

export function syncPlayerMesh(p) {
  const t = p.body.translation();
  p.mesh.position.set(t.x, t.y, t.z);
  p.mesh.quaternion.copy(bodyQuat(p));
}
