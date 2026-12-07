// 3D 地形：与世界模拟同一张图（100×60 格，每格 10 米）
// 灵脉、聚落位置来自 w-field.js（同一个种子）；地面颜色按当地灵气的五行属性着色
import * as THREE from 'three';

export const CELL_M = 10;
export const W_M = GW * CELL_M;   // 1000 米
export const D_M = GH * CELL_M;   // 600 米
export const toWorld = (cx, cy) => ({ x: cx * CELL_M - W_M / 2, z: cy * CELL_M - D_M / 2 });
export const toCell = (x, z) => ({ cx: (x + W_M / 2) / CELL_M, cy: (z + D_M / 2) / CELL_M });

// ---------- 噪声 ----------
let SEED = 7;
function hash(i, j) {
  let h = (i * 374761393 + j * 668265263 + SEED * 1442695041) | 0;
  h = Math.imul(h ^ (h >>> 13), 1274126177);
  h ^= h >>> 16;
  return (h >>> 0) / 4294967295;
}
function noise(x, z) {
  const i = Math.floor(x), j = Math.floor(z), fx = x - i, fz = z - j;
  const u = fx * fx * (3 - 2 * fx), v = fz * fz * (3 - 2 * fz);
  const a = hash(i, j), b = hash(i + 1, j), c = hash(i, j + 1), d = hash(i + 1, j + 1);
  return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
}
function fbm(x, z) {
  let s = 0, amp = 1, f = 1, norm = 0;
  for (let k = 0; k < 5; k++) { s += noise(x * f, z * f) * amp; norm += amp; amp *= 0.5; f *= 2; }
  return s / norm;
}
const smooth = (t) => { t = Math.max(0, Math.min(1, t)); return t * t * (3 - 2 * t); };

function rawHeight(x, z) {
  let h = Math.pow(fbm(x / 140 + 50, z / 140 + 50), 1.8) * 90;
  const ex = Math.abs(x) / (W_M / 2), ez = Math.abs(z) / (D_M / 2);
  const edge = Math.max(0, Math.max(ex, ez) - 0.82) / 0.18;
  h += edge * edge * 80; // 四周群山
  return h;
}
let townBase = [];
export function heightAt(x, z) {
  let h = rawHeight(x, z);
  for (const t of townBase) {
    const d = Math.hypot(x - t.x, z - t.z);
    if (d < 45) { const k = smooth((d - 20) / 25); h = h * k + t.h * (1 - k); }
  }
  return h;
}

// 当地灵气（直接读世界模拟的灵气场）
export function qiAt(x, z) {
  const { cx, cy } = toCell(x, z);
  const i = Math.max(0, Math.min(GW - 1, Math.floor(cx))), j = Math.max(0, Math.min(GH - 1, Math.floor(cy)));
  return [0, 1, 2, 3, 4].map((e) => fieldAt(i, j, e));
}

export function buildTerrain(scene, RAPIER, physWorld, seed) {
  SEED = seed;
  townBase = world.towns.map((t) => { const p = toWorld(t.x + 0.5, t.y + 0.5); return { ...p, h: rawHeight(p.x, p.z) }; });

  const SEG_X = 250, SEG_Z = 150;
  const geo = new THREE.PlaneGeometry(W_M, D_M, SEG_X, SEG_Z);
  geo.rotateX(-Math.PI / 2);
  const pos = geo.attributes.position;
  const colors = new Float32Array(pos.count * 3);
  const grass = new THREE.Color('#4f6b3a'), rock = new THREE.Color('#6b6458'), snow = new THREE.Color('#d9dde3');
  const tmp = new THREE.Color();
  for (let i = 0; i < pos.count; i++) {
    const x = pos.getX(i), z = pos.getZ(i);
    const h = heightAt(x, z);
    pos.setY(i, h);
    // 基色：低处草、高处岩、更高积雪
    tmp.copy(grass).lerp(rock, smooth((h - 25) / 35)).lerp(snow, smooth((h - 95) / 30));
    // 灵气着色：按五行属性混色，浓处更亮
    const q = qiAt(x, z);
    const tot = q.reduce((s, v) => s + v, 0);
    if (tot > 0.3) {
      let r = 0, g = 0, b = 0;
      q.forEach((v, e) => { r += ELEM_RGB[e][0] * v; g += ELEM_RGB[e][1] * v; b += ELEM_RGB[e][2] * v; });
      const k = Math.min(0.75, Math.log1p(tot) / 5);
      tmp.lerp(new THREE.Color(r / tot / 255, g / tot / 255, b / tot / 255), k);
    }
    colors[i * 3] = tmp.r; colors[i * 3 + 1] = tmp.g; colors[i * 3 + 2] = tmp.b;
  }
  geo.setAttribute('color', new THREE.BufferAttribute(colors, 3));
  geo.computeVertexNormals();
  const mesh = new THREE.Mesh(geo, new THREE.MeshLambertMaterial({ vertexColors: true }));
  mesh.receiveShadow = true;
  scene.add(mesh);

  // 物理：三角网碰撞体（与显示用同一份顶点）
  const verts = new Float32Array(pos.array);
  const idx = new Uint32Array(geo.index.array);
  physWorld.createCollider(RAPIER.ColliderDesc.trimesh(verts, idx).setFriction(0.9));

  // 灵脉：发光灵柱
  const veinGroup = new THREE.Group();
  for (const v of world.veins) {
    const p = toWorld(v.x + 0.5, v.y + 0.5);
    const y = heightAt(p.x, p.z);
    const col = new THREE.Color(`rgb(${ELEM_RGB[v.e].join(',')})`);
    const pillar = new THREE.Mesh(new THREE.CylinderGeometry(1.2, 2.4, 40, 16, 1, true),
      new THREE.MeshBasicMaterial({ color: col, transparent: true, opacity: 0.35, side: THREE.DoubleSide, depthWrite: false }));
    pillar.position.set(p.x, y + 20, p.z);
    const core = new THREE.Mesh(new THREE.SphereGeometry(2.2, 16, 12), new THREE.MeshBasicMaterial({ color: col }));
    core.position.set(p.x, y + 1.5, p.z);
    const light = new THREE.PointLight(col, 60, 60, 1.6);
    light.position.set(p.x, y + 6, p.z);
    veinGroup.add(pillar, core, light);
    v.pos3 = { x: p.x, y, z: p.z };
  }
  scene.add(veinGroup);

  // 凡人聚落：几间屋子
  const wallMat = new THREE.MeshLambertMaterial({ color: '#b9a37e' }), roofMat = new THREE.MeshLambertMaterial({ color: '#6b3a2a' });
  for (const t of townBase) {
    for (let k = 0; k < 8; k++) {
      const ang = (k / 8) * Math.PI * 2, r = 10 + (k % 3) * 5;
      const x = t.x + Math.cos(ang) * r, z = t.z + Math.sin(ang) * r;
      const y = heightAt(x, z);
      const wall = new THREE.Mesh(new THREE.BoxGeometry(5, 3.5, 4), wallMat);
      wall.position.set(x, y + 1.75, z); wall.rotation.y = -ang; wall.castShadow = true;
      const roof = new THREE.Mesh(new THREE.ConeGeometry(4.2, 2.5, 4), roofMat);
      roof.position.set(x, y + 4.7, z); roof.rotation.y = -ang + Math.PI / 4; roof.castShadow = true;
      scene.add(wall, roof);
      physWorld.createCollider(RAPIER.ColliderDesc.cuboid(2.5, 1.75, 2).setTranslation(x, y + 1.75, z).setRotation(new THREE.Quaternion().setFromEuler(new THREE.Euler(0, -ang, 0))));
    }
  }
  return { mesh, towns: townBase };
}
