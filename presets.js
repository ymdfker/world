// 功法数据模型 + 测试用预设功法
// 注意：预设只为原型调试方便；正式世界不提供任何官方功法。
//
// 一个功法 = { name, key, desc, layers: [灵力层...] }
// 灵力层字段：
//   target   作用对象：self 自身 / sword 剑 / stoneA 小石块 / stoneB 大石块 / mouseObj 施展时鼠标所指外物 / construct 体外凝形
//   px, py   作用点：目标的局部坐标（原点在质心，x 向前，y 向下）。自身身高 68：头约 y=-24，脚底约 y=32
//   dirMode  方向：mouse 朝鼠标 / facing 相对人物朝向的角度 / local 相对目标自身姿态的角度 / toSelf 指向自己 / around 绕自己旋转（切向）
//   angle    角度（度）：0 前、90 上、-90 下、180 后
//   flow     输出强度（灵力/秒）
//   trigger  条件：always / ground 仅触地 / air 仅空中
//   delay    按下后延迟（秒）；duration 持续（秒，0 = 按住期间）
//   凝形专用：shape ball 气团 / blade 剑气；amount 凝聚灵力量；ox, oy 生成位置（相对自身质心，x 向前）；ref 操控第几层的凝形
//   elem     灵力属性：-1 主属性，0–4 金木水火土（须有对应灵根）
function newLayer() {
  return {
    target: 'self', px: 0, py: 0, dirMode: 'facing', angle: 0, flow: 20,
    trigger: 'always', delay: 0, duration: 0, shape: 'ball', amount: 10, ox: 24, oy: -10,
    elem: -1, // 灵力属性：-1 = 主属性，0–4 = 金木水火土
    ref: 0,   // 凝形专用：0 = 新凝一个；N = 操控第 N 层凝出的凝形
  };
}
function mkLayer(o) { return Object.assign(newLayer(), o); }

const PRESETS = [
  {
    name: '神行术', key: '1',
    desc: '后腰（与质心同高，不产生翻转力矩）注灵向前推；脚触地时再向前上方蹬一把。按住生效，配合 A/D 转向。',
    layers: [
      mkLayer({ target: 'self', px: -7, py: 0, dirMode: 'facing', angle: 0, flow: 22 }),
      mkLayer({ target: 'self', px: 0, py: 30, dirMode: 'facing', angle: 15, flow: 10, trigger: 'ground' }),
    ],
  },
  {
    name: '纵云梯', key: '2',
    desc: '脚底向上爆发灵力 0.25 秒，一跃数丈。强度 60 正好顶满神识上限——爆发力受神识限制。空中也能用（二段跳）。',
    layers: [
      mkLayer({ target: 'self', px: 0, py: 30, dirMode: 'facing', angle: 90, flow: 60, duration: 0.25 }),
    ],
  },
  {
    name: '御风术', key: '3',
    desc: '灵力托住身体质心，朝鼠标方向飞。按住生效。',
    layers: [
      mkLayer({ target: 'self', px: 0, py: 0, dirMode: 'mouse', flow: 45 }),
    ],
  },
  {
    name: '御剑术', key: '4',
    desc: '剑心托举朝鼠标飞，剑尖另加一股引导力，让剑尖领先指向目标。按住生效。',
    layers: [
      mkLayer({ target: 'sword', px: 0, py: 0, dirMode: 'mouse', flow: 18 }),
      mkLayer({ target: 'sword', px: 17, py: 0, dirMode: 'mouse', flow: 5 }),
    ],
  },
  {
    name: '剑气斩', key: '5',
    desc: '身前凝聚一道剑气，向前推出 0.5 秒后脱手飞行，逐渐逸散。',
    layers: [
      mkLayer({ target: 'construct', shape: 'blade', amount: 15, ox: 28, oy: -10, dirMode: 'facing', angle: 0, flow: 15, duration: 0.5 }),
    ],
  },
  {
    name: '连珠气弹', key: '6',
    desc: '连续凝出三颗气团，依次射向鼠标方向。',
    layers: [
      mkLayer({ target: 'construct', shape: 'ball', amount: 6, ox: 24, oy: -12, dirMode: 'mouse', flow: 8, delay: 0, duration: 0.3 }),
      mkLayer({ target: 'construct', shape: 'ball', amount: 6, ox: 24, oy: -12, dirMode: 'mouse', flow: 8, delay: 0.15, duration: 0.3 }),
      mkLayer({ target: 'construct', shape: 'ball', amount: 6, ox: 24, oy: -12, dirMode: 'mouse', flow: 8, delay: 0.3, duration: 0.3 }),
    ],
  },
  {
    name: '回旋剑', key: '7',
    desc: '剑心被拉向自己（向心）同时受绕身切向力，剑尖再加一点侧向力让剑自转，剑绕身盘旋。按住生效。',
    layers: [
      mkLayer({ target: 'sword', px: 0, py: 0, dirMode: 'toSelf', flow: 14 }),
      mkLayer({ target: 'sword', px: 0, py: 0, dirMode: 'around', flow: 5 }),
      mkLayer({ target: 'sword', px: 17, py: 0, dirMode: 'local', angle: 90, flow: 1.5 }),
    ],
  },
  {
    name: '摄物术', key: '8',
    desc: '把鼠标所指的外物拉向自己。试试拉大石块，看看重物有多吃力。按住生效。',
    layers: [
      mkLayer({ target: 'mouseObj', dirMode: 'toSelf', flow: 25 }),
    ],
  },
  {
    name: '后空翻', key: '9',
    desc: '质心向上托起，同时头向后推、脚向前推，形成力矩翻转身体。',
    layers: [
      mkLayer({ target: 'self', px: 0, py: 0, dirMode: 'facing', angle: 90, flow: 50, duration: 0.25 }),
      mkLayer({ target: 'self', px: 0, py: -24, dirMode: 'facing', angle: 180, flow: 4, duration: 0.25 }),
      mkLayer({ target: 'self', px: 0, py: 30, dirMode: 'facing', angle: 0, flow: 4, duration: 0.25 }),
    ],
  },
  {
    name: '蓄力冲撞', key: '0',
    desc: '蓄力 0.25 秒后，后背爆发灵力向前猛冲 0.35 秒。对准木桩试试。',
    layers: [
      mkLayer({ target: 'self', px: -7, py: -8, dirMode: 'facing', angle: 0, flow: 70, delay: 0.25, duration: 0.35 }),
    ],
  },
  // ---------- 五行组合（需要对应灵根；默认五灵根全都能用） ----------
  {
    name: '木生火·焚天剑气', key: 'Z',
    desc: '先凝一团木气，0.15 秒后在同一处凝出火属性剑气：木生火，木气被剑气吞并转化，剑气威力近倍，再向前推出。',
    layers: [
      mkLayer({ target: 'construct', shape: 'ball', elem: 1, amount: 12, ox: 28, oy: -10, dirMode: 'facing', angle: 0, flow: 0, duration: 0.2 }),
      mkLayer({ target: 'construct', shape: 'blade', elem: 3, amount: 15, ox: 28, oy: -10, dirMode: 'facing', angle: 0, flow: 18, delay: 0.15, duration: 0.5 }),
    ],
  },
  {
    name: '金克木·破甲', key: 'X',
    desc: '金属性气弹射向鼠标。对付木属性护体（按 G 切换木桩护体属性）：金克木，1 点金气抵 2 点木盾。换成火属性护体试试——火克金，反被化去。',
    layers: [
      mkLayer({ target: 'construct', shape: 'ball', elem: 0, amount: 12, ox: 24, oy: -12, dirMode: 'mouse', flow: 12, duration: 0.35 }),
    ],
  },
  {
    name: '五行轮转', key: 'C',
    desc: '五灵根专属：同一处依次凝出土、金、水、木、火五团气。土生金→金生水→水生木→木生火，一路转化汇成一团大火气，再推出。五个小灵力池合成一击，超过任何单池上限。',
    layers: [
      mkLayer({ target: 'construct', shape: 'ball', elem: 4, amount: 8, ox: 26, oy: -12, flow: 0, duration: 0.55 }),
      mkLayer({ target: 'construct', shape: 'ball', elem: 0, amount: 8, ox: 26, oy: -12, flow: 0, delay: 0.1, duration: 0.05 }),
      mkLayer({ target: 'construct', shape: 'ball', elem: 2, amount: 8, ox: 26, oy: -12, flow: 0, delay: 0.2, duration: 0.05 }),
      mkLayer({ target: 'construct', shape: 'ball', elem: 1, amount: 8, ox: 26, oy: -12, flow: 0, delay: 0.3, duration: 0.05 }),
      mkLayer({ target: 'construct', shape: 'ball', elem: 3, amount: 8, ox: 26, oy: -12, flow: 0, delay: 0.4, duration: 0.05 }),
      mkLayer({ target: 'construct', ref: 1, elem: 3, dirMode: 'mouse', flow: 25, delay: 0.5, duration: 0.5 }),
    ],
  },
];

const LIB_STORE = 'lingli.gongfa.v3';
function clonePresets() { return JSON.parse(JSON.stringify(PRESETS)); }
function loadLibrary() {
  try {
    const g = JSON.parse(localStorage.getItem(LIB_STORE));
    if (Array.isArray(g) && g.length) {
      return g.map((f) => ({
        name: String(f.name || '无名功法'), key: f.key || '', desc: f.desc || '',
        layers: (f.layers || []).map((L) => Object.assign(newLayer(), L)),
      }));
    }
  } catch (_) { /* 无存档或损坏，使用预设 */ }
  return clonePresets();
}
const library = loadLibrary();
function saveLibrary() { localStorage.setItem(LIB_STORE, JSON.stringify(library)); }
function restorePresets() {
  library.splice(0, library.length, ...clonePresets());
  castState.clear();
  saveLibrary();
}
