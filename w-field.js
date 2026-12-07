// 世界模拟 · 天地：网格地图 + 五行灵气场 + 灵脉 + 凡人聚落
// 规则：
//   灵脉持续向所在格子涌出某一属性的灵气；灵气向四周扩散，并缓慢逸散回虚空
//   被修士吸收的灵气从场中移除；修士死亡时体内灵气按其灵根属性散回场中（守恒）
const GW = 100, GH = 60, CELL = 10;
const ELEMENTS = ['金', '木', '水', '火', '土'];
const ELEM_RGB = [[230, 211, 138], [111, 207, 127], [90, 169, 255], [255, 107, 90], [196, 154, 108]];

// 可调参数（基本规则的旋钮）
const params = {
  seed: 7,
  veins: 9,           // 灵脉数量
  veinOutput: 10,     // 灵脉每月涌出灵气
  diffusion: 0.2,     // 每月扩散比例
  decay: 0.012,       // 每月逸散比例
  background: 0.02,   // 天地本底灵气
  targetPop: 220,     // 有灵根者的人口规模（凡人中不断有人觉醒灵根）
  aggression: 1,      // 全体性情的好斗倍率
  wuxing: true,       // 斗法时是否按五行生克
};

// 可复现的随机数
let rng = mulberry32(params.seed);
function mulberry32(a) {
  return function () {
    a |= 0; a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
const rand = (a = 0, b = 1) => a + (b - a) * rng();
const randInt = (a, b) => Math.floor(rand(a, b + 1));

const world = {
  tick: 0,                       // 1 tick = 1 个月
  field: [],                     // 5 个属性的灵气场，每个 GW*GH
  veins: [],                     // { x, y, e, out }
  towns: [],                     // 凡人聚落 { x, y, name }
};
const idx = (x, y) => y * GW + x;
const inMap = (x, y) => x >= 0 && y >= 0 && x < GW && y < GH;

function initField() {
  world.tick = 0;
  world.field = ELEMENTS.map(() => new Float32Array(GW * GH).fill(params.background));
  world.veins = [];
  for (let i = 0; i < params.veins; i++) {
    // 前 5 条保证五行各有一条
    const e = i < 5 ? i : randInt(0, 4);
    let x, y, ok, tries = 0;
    do {
      x = randInt(6, GW - 7); y = randInt(5, GH - 6);
      ok = world.veins.every((v) => Math.hypot(v.x - x, v.y - y) > 14);
    } while (!ok && ++tries < 200);
    world.veins.push({ x, y, e, out: params.veinOutput * rand(0.5, 1.6) });
  }
  // 凡人聚落：选灵气最稀薄、离灵脉最远的地方
  const townNames = ['青石镇', '柳河村', '落霞集', '北山堡', '南溪寨'];
  world.towns = [];
  for (let i = 0; i < 4; i++) {
    let best = null, bestD = -1;
    for (let k = 0; k < 80; k++) {
      const x = randInt(3, GW - 4), y = randInt(3, GH - 4);
      const d = Math.min(...world.veins.map((v) => Math.hypot(v.x - x, v.y - y)), ...world.towns.map((t) => Math.hypot(t.x - x, t.y - y) * 1.5));
      if (d > bestD) { bestD = d; best = { x, y }; }
    }
    world.towns.push({ ...best, name: townNames[i] });
  }
  // 预热：让灵气场接近稳态
  for (let i = 0; i < 400; i++) fieldStep();
}

const _tmp = new Float32Array(GW * GH);
function fieldStep() {
  const d = params.diffusion, decay = params.decay, bg = params.background;
  for (let e = 0; e < 5; e++) {
    const f = world.field[e];
    for (const v of world.veins) if (v.e === e) f[idx(v.x, v.y)] += v.out;
    for (let y = 0; y < GH; y++) {
      for (let x = 0; x < GW; x++) {
        const i = idx(x, y);
        const c = f[i];
        const l = x > 0 ? f[i - 1] : c, r = x < GW - 1 ? f[i + 1] : c;
        const u = y > 0 ? f[i - GW] : c, dn = y < GH - 1 ? f[i + GW] : c;
        let n = c * (1 - d) + d * 0.25 * (l + r + u + dn);
        n = n * (1 - decay) + bg * decay; // 逸散，同时本底灵气缓慢补充
        _tmp[i] = n;
      }
    }
    f.set(_tmp);
  }
}

function fieldAt(x, y, e) { return world.field[e][idx(x, y)]; }
function fieldTotal(x, y) {
  const i = idx(x, y);
  let s = 0;
  for (let e = 0; e < 5; e++) s += world.field[e][i];
  return s;
}
function absorbFrom(x, y, e, want) {
  const f = world.field[e], i = idx(x, y);
  const got = Math.min(f[i], want);
  f[i] -= got;
  return got;
}
function deposit(x, y, e, amount) {
  if (!inMap(x, y)) return;
  world.field[e][idx(x, y)] += amount;
}
