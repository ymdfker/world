// 五行：基本规则
//   1. 炼化后的灵力带有属性（来自炼化它的灵根）
//   2. 不同主人的两股灵力相遇：
//      同属性 → 1:1 抵消（互斥）
//      相克（金克木、木克土、土克水、水克火、火克金）→ 克方 1 点抵消被克方 2 点
//      相生（金生水、水生木、木生火、火生土、土生金）→ 生方被对方吸收，转化为对方属性（总量守恒）
//   3. 同一人的两股灵力汇合：同属性相加；相生则转化后相加；相克则按上条抵消
const WX = ['金', '木', '水', '火', '土'];
const WX_RGB = [[230, 211, 138], [111, 207, 127], [90, 169, 255], [255, 107, 90], [196, 154, 108]];
const wxColor = (e, a = 1) => `rgba(${WX_RGB[e][0]}, ${WX_RGB[e][1]}, ${WX_RGB[e][2]}, ${a})`;
const SHENG = [2, 3, 1, 4, 0]; // a 生 SHENG[a]
const KE = [1, 4, 3, 0, 2];    // a 克 KE[a]

function wxRel(a, b) {
  if (a === b) return 'same';
  if (KE[a] === b) return 'ke';
  if (KE[b] === a) return 'beike';
  if (SHENG[a] === b) return 'sheng';
  return 'beisheng';
}

// 不同主人：e1 的 q1 遇上 e2 的 q2，返回双方剩余
function wxClash(e1, q1, e2, q2) {
  const rel = wxRel(e1, e2);
  if (rel === 'same') { const m = Math.min(q1, q2); return { q1: q1 - m, q2: q2 - m, rel, amt: m }; }
  if (rel === 'ke') { const m = Math.min(q1, q2 / 2); return { q1: q1 - m, q2: q2 - 2 * m, rel, amt: 2 * m }; }
  if (rel === 'beike') { const m = Math.min(q2, q1 / 2); return { q1: q1 - 2 * m, q2: q2 - m, rel, amt: 2 * m }; }
  if (rel === 'sheng') return { q1: 0, q2: q2 + q1, rel, amt: q1 };   // e1 生 e2：e1 被吸收
  return { q1: q1 + q2, q2: 0, rel, amt: q2 };                         // e2 生 e1：e1 吸收 e2
}

// 同一人：两股灵力汇合
function wxMix(e1, q1, e2, q2) {
  if (q1 <= 0.01) return { e: e2, q: q2, rel: 'none' };
  if (q2 <= 0.01) return { e: e1, q: q1, rel: 'none' };
  const rel = wxRel(e1, e2);
  if (rel === 'same') return { e: e1, q: q1 + q2, rel };
  if (rel === 'sheng') return { e: e2, q: q1 + q2, rel };
  if (rel === 'beisheng') return { e: e1, q: q1 + q2, rel };
  const r = wxClash(e1, q1, e2, q2);
  return r.q1 >= r.q2 ? { e: e1, q: r.q1, rel } : { e: e2, q: r.q2, rel };
}

// ---------- 灵根（36 窍穴的属性分布） ----------
const LINGEN_PRESETS = [
  ['五灵根', [8, 7, 7, 7, 7]],
  ['单灵根·火', [0, 0, 0, 36, 0]],
  ['单灵根·金', [36, 0, 0, 0, 0]],
  ['双灵根·木火', [0, 18, 0, 18, 0]],
  ['双灵根·金水', [20, 0, 16, 0, 0]],
  ['三灵根·水木火', [0, 12, 12, 12, 0]],
];
const LINGEN_STORE = 'lingli.lingen.v1';
const lingen = { name: '五灵根', counts: [8, 7, 7, 7, 7] };
(function loadLingen() {
  try {
    const name = localStorage.getItem(LINGEN_STORE);
    const p = LINGEN_PRESETS.find(([n]) => n === name);
    if (p) { lingen.name = p[0]; lingen.counts = p[1].slice(); }
  } catch (_) { /* 用默认 */ }
})();
function hasElem(e) { return lingen.counts[e] > 0; }
function domElem() {
  let b = 0;
  for (let e = 1; e < 5; e++) if (lingen.counts[e] > lingen.counts[b]) b = e;
  return b;
}
function resolveElem(e) { return e === -1 || e === undefined || e === null ? domElem() : e; }
function lingenLabel() {
  return lingen.counts.map((c, e) => (c ? `${WX[e]}${c}` : '')).filter(Boolean).join(' ');
}

// 分属性灵力池：某属性窍穴越多，该属性能存的灵力越多
const POOL_TOTAL = 1000;
function poolMax(e) { return (POOL_TOTAL * lingen.counts[e]) / 36; }
