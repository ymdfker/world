// 修仙世界 3D：入口
import * as THREE from 'three';
import RAPIER from 'rapier';
import { buildTerrain, heightAt, qiAt, toCell, toWorld } from './terrain.js?v=2';
import { createPlayer, updatePlayer, syncPlayerMesh, BODY_POINTS } from './player.js?v=2';
import { createQi, updateQi, curElem, cycleElem, QI } from './qi3d.js?v=2';

const SEED = 7;
const WX = ['金', '木', '水', '火', '土'];

async function boot() {
  await RAPIER.init();
  // 天地：与世界模拟同一个种子
  params.seed = SEED;
  rng = mulberry32(params.seed);
  initField();

  const renderer = new THREE.WebGLRenderer({ antialias: true });
  renderer.setPixelRatio(Math.min(2, window.devicePixelRatio));
  renderer.setSize(innerWidth, innerHeight);
  renderer.shadowMap.enabled = true;
  renderer.shadowMap.type = THREE.PCFSoftShadowMap;
  document.getElementById('view').append(renderer.domElement);

  const scene = new THREE.Scene();
  scene.background = new THREE.Color('#9db7d1');
  scene.fog = new THREE.Fog('#9db7d1', 150, 650);
  const camera = new THREE.PerspectiveCamera(60, innerWidth / innerHeight, 0.1, 2000);

  scene.add(new THREE.HemisphereLight('#dfe9f5', '#3a4030', 0.9));
  const sun = new THREE.DirectionalLight('#fff4dd', 1.6);
  sun.castShadow = true;
  sun.shadow.mapSize.set(2048, 2048);
  Object.assign(sun.shadow.camera, { left: -40, right: 40, top: 40, bottom: -40, near: 1, far: 300 });
  scene.add(sun, sun.target);

  const physWorld = new RAPIER.World({ x: 0, y: -9.81, z: 0 });
  buildTerrain(scene, RAPIER, physWorld, SEED);

  // 出生：第一个凡人聚落
  const t0 = world.towns[0];
  const sp = toWorld(t0.x + 0.5, t0.y + 0.5);
  sp.z += 30;
  sp.y = heightAt(sp.x, sp.z);
  const player = createPlayer(scene, RAPIER, physWorld, sp);
  const qi = createQi(scene);
  const dbg = { infiniteQi: false, infiniteShenshi: false };

  // ---------- 输入 ----------
  const input = {};
  addEventListener('keydown', (e) => {
    input[e.code] = true;
    if (e.code === 'Space') e.preventDefault();
    if (e.code.startsWith('Digit')) { const n = +e.code.slice(5); if (n >= 1 && n <= BODY_POINTS.length) qi.point = n - 1; }
    if (e.code === 'KeyZ') qi.flow = Math.max(5, qi.flow - 5);
    if (e.code === 'KeyX') qi.flow = Math.min(150, qi.flow + 5);
    if (e.code === 'KeyT') cycleElem(qi);
    if (e.code === 'KeyI') dbg.infiniteQi = !dbg.infiniteQi;
  });
  addEventListener('keyup', (e) => { input[e.code] = false; });
  const cam = { yaw: Math.PI, pitch: 0.35, dist: 7 };
  let dragging = false, lx = 0, ly = 0;
  let qiHold = false;
  renderer.domElement.addEventListener('contextmenu', (e) => e.preventDefault());
  renderer.domElement.addEventListener('pointerdown', (e) => { if (e.button === 2) { qiHold = true; return; } dragging = true; lx = e.clientX; ly = e.clientY; });
  addEventListener('pointerup', (e) => { if (e.button === 2) qiHold = false; else dragging = false; });
  addEventListener('pointermove', (e) => {
    if (!dragging) return;
    cam.yaw -= (e.clientX - lx) * 0.005;
    cam.pitch = Math.max(-1.2, Math.min(1.35, cam.pitch + (e.clientY - ly) * 0.005));
    lx = e.clientX; ly = e.clientY;
  });
  renderer.domElement.addEventListener('wheel', (e) => { e.preventDefault(); cam.dist = Math.max(2.5, Math.min(60, cam.dist * (1 + Math.sign(e.deltaY) * 0.1))); }, { passive: false });
  addEventListener('resize', () => { camera.aspect = innerWidth / innerHeight; camera.updateProjectionMatrix(); renderer.setSize(innerWidth, innerHeight); });

  // ---------- HUD ----------
  const hud = document.getElementById('hud');
  function nearestPlace(x, z) {
    let best = '荒野', bd = 1e9;
    for (const v of world.veins) { const d = Math.hypot(v.pos3.x - x, v.pos3.z - z); if (d < bd) { bd = d; best = `${ELEMENTS[v.e]}脉`; } }
    for (const t of world.towns) { const p = toWorld(t.x + 0.5, t.y + 0.5); const d = Math.hypot(p.x - x, p.z - z); if (d < bd) { bd = d; best = t.name; } }
    return `${best}（${Math.round(bd)} 米）`;
  }

  document.getElementById('loading').remove();
  let last = performance.now(), fps = 60, frame = 0;
  function loop(now) {
    const dt = Math.min(0.05, (now - last) / 1000);
    last = now;
    fps = fps * 0.95 + (1 / Math.max(dt, 1e-3)) * 0.05;
    updatePlayer(player, input, cam.yaw, dt, RAPIER, physWorld);
    // 视线方向（相机朝前）
    const look = new THREE.Vector3(Math.sin(cam.yaw) * Math.cos(cam.pitch), -Math.sin(cam.pitch), Math.cos(cam.yaw) * Math.cos(cam.pitch));
    const flat = new THREE.Vector3(Math.sin(cam.yaw), 0, Math.cos(cam.yaw));
    const intents = [];
    if (qiHold) intents.push({ local: BODY_POINTS[qi.point].p, dir: look.clone(), flow: qi.flow });
    if (input.KeyQ) intents.push({ local: [0, 0, -0.16], dir: flat.clone(), flow: 22 });     // 神行：后腰向前推
    if (input.KeyE) intents.push({ local: [0, 0, 0], dir: look.clone(), flow: 45 });          // 御风：质心朝视线方向
    updateQi(qi, player, intents, dt, dbg);
    physWorld.timestep = dt;
    physWorld.step();
    syncPlayerMesh(player);

    // 相机：跟随角色
    const t = player.body.translation();
    const head = new THREE.Vector3(t.x, t.y + 0.6, t.z);
    const lookDir = new THREE.Vector3(Math.sin(cam.yaw) * Math.cos(cam.pitch), -Math.sin(cam.pitch), Math.cos(cam.yaw) * Math.cos(cam.pitch));
    const cp = head.clone().addScaledVector(lookDir, -cam.dist);
    cp.y = Math.max(cp.y, heightAt(cp.x, cp.z) + 0.8);
    camera.position.copy(cp);
    camera.lookAt(head.clone().addScaledVector(lookDir, 10));
    sun.position.set(t.x + 60, t.y + 120, t.z + 40);
    sun.target.position.set(t.x, t.y, t.z);

    if (++frame % 10 === 0) {
      const q = qiAt(t.x, t.z);
      const c = toCell(t.x, t.z);
      hud.textContent = '';
      for (const line of [
        `位置：${nearestPlace(t.x, t.z)}　海拔 ${t.y.toFixed(0)} 米　格 (${Math.floor(c.cx)}, ${Math.floor(c.cy)})`,
        `当地灵气：${q.map((v, e) => `${WX[e]} ${v.toFixed(2)}`).join('　')}`,
        `速度 ${Math.hypot(player.body.linvel().x, player.body.linvel().y, player.body.linvel().z).toFixed(1)} 米/秒　离地 ${(t.y - 0.85 - heightAt(t.x, t.z)).toFixed(1)} 米　${player.grounded ? '着地' : '空中'}${player.upright ? '' : '（身体倾倒）'}　帧率 ${fps.toFixed(0)}`,
        `灵根 ${lingen.name}　灵力：${qi.pool.map((v, e) => (hasElem(e) ? `${WX[e]}${v.toFixed(0)}/${poolMax(e).toFixed(0)}` : '')).filter(Boolean).join(' ')}${dbg.infiniteQi ? '（调试：无限）' : ''}`,
        `当前属性 ${WX[curElem(qi)]}（T 切换）　注灵部位 ${BODY_POINTS[qi.point].name}（1–8）　强度 ${qi.flow} 灵力/秒（Z/X）`,
        `神识负荷 ${Math.round(qi.load)} / ${QI.SHENSHI_CAP}${qi.precision < 1 ? `（超载，出力 ${Math.round(qi.precision * 100)}%）` : ''}　消耗 ${qi.costRate.toFixed(2)} 灵力/秒　累计 ${qi.spent.toFixed(1)}`,
      ]) { const d = document.createElement('div'); d.textContent = line; hud.append(d); }
    }
    renderer.render(scene, camera);
    requestAnimationFrame(loop);
  }
  requestAnimationFrame(loop);
  window.__game = { THREE, RAPIER, scene, camera, physWorld, player, input, cam, qi, dbg, setHold: (v) => { qiHold = v; } };
}

boot().catch((err) => {
  const l = document.getElementById('loading');
  if (l) l.textContent = '加载失败：' + err.message;
  console.error(err);
});
