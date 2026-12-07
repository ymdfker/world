// 世界模拟 · 交易
// 规则：
//   不设货币。可以以物易物（灵药换灵药），也可以用自己的灵力换灵药
//   灵力传渡：已炼化的灵力带着原主神识印记，渡给他人须重新炼化，损耗一半（散回天地）
//   彼此不是仇人才交易
//   各自按"对自己有多大用"估值：双方都觉得换到的更有用，才成交
//   成交后双方信任增加
//   手里有用不上的灵药时，愿意往人多的地方去（找人换）
// 观察（不影响模拟）：成交地点热力、各属性灵药的比价
const tradeHeat = new Float32Array(GW * GH);
const logPrice = [0, 0, 0, 0, 0];      // 各属性灵药每点药力的相对价格（对数）
const tradeStats = { count: 0, value: 0, sales: 0 };
const TRANSFER_LOSS = 0.5;
const salePrice = [null, null, null, null, null]; // 各属性灵药的市价（每点药力值多少灵力，滑动平均）

function hasSurplus(a) {
  return a.bag && a.bag.some((h) => herbValueFor(a, h.e) < 0.3);
}

function tryTrade(a, b) {
  if (a.isPlayer || b.isPlayer) return; // 玩家交易由玩家决定
  if (getTrust(a, b) < -0.1 || getTrust(b, a) < -0.1) return;
  if (!tryBarter(a, b)) { if (!trySale(a, b)) trySale(b, a); }
}

// 用灵力买灵药：买家付出 price，卖家只得到一半
function trySale(seller, buyer) {
  if (!seller.bag.length) return false;
  let best = -1, bestSurplus = 0, price = 0;
  seller.bag.forEach((h, i) => {
    const ws = herbWorth(seller, h), wb = herbWorth(buyer, h) / (1 + (buyer.tolerance || 0) * 0.5);
    const minPrice = ws / (1 - TRANSFER_LOSS) + 1;   // 卖家到手的要不少于自用价值
    const surplus = wb - minPrice;
    if (surplus > bestSurplus) { bestSurplus = surplus; best = i; price = (minPrice + wb) / 2; }
  });
  if (best < 0 || buyer.qi < price) return false;
  const h = seller.bag.splice(best, 1)[0];
  buyer.bag.push(h);
  buyer.qi -= price;
  seller.qi += price * (1 - TRANSFER_LOSS);
  deposit(Math.floor(buyer.x), Math.floor(buyer.y), h.e, price * TRANSFER_LOSS); // 损耗散回天地
  addTrust(seller, buyer, 0.04); addTrust(buyer, seller, 0.04);
  seller.trades = (seller.trades || 0) + 1; buyer.trades = (buyer.trades || 0) + 1;
  tradeStats.count++; tradeStats.sales++;
  tradeStats.value += bestSurplus;
  for (const p of [seller, buyer]) tradeHeat[idx(Math.floor(p.x), Math.floor(p.y))] += 1;
  const unit = price / Math.max(1, h.p);
  salePrice[h.e] = salePrice[h.e] === null ? unit : salePrice[h.e] * 0.9 + unit * 0.1;
  if (price > 120) logEvent(`${buyer.name} 以 ${Math.round(price)} 灵力向 ${seller.name} 购得 ${Math.floor(h.age)} 年${ELEMENTS[h.e]}属性灵药`, buyer);
  return true;
}

function tryBarter(a, b) {
  if (!a.bag.length || !b.bag.length) return false;
  let best = null, bestGain = 0;
  for (let i = 0; i < a.bag.length; i++) {
    for (let j = 0; j < b.bag.length; j++) {
      const ha = a.bag[i], hb = b.bag[j];
      const gA = herbWorth(a, hb) - herbWorth(a, ha);
      const gB = herbWorth(b, ha) - herbWorth(b, hb);
      if (gA <= 0 || gB <= 0) continue;
      const g = Math.min(gA, gB);
      if (g > bestGain) { bestGain = g; best = [i, j, gA, gB]; }
    }
  }
  if (!best) return false;
  const [i, j, gA, gB] = best;
  const ha = a.bag[i], hb = b.bag[j];
  a.bag[i] = hb; b.bag[j] = ha;
  addTrust(a, b, 0.06); addTrust(b, a, 0.06);
  a.trades = (a.trades || 0) + 1; b.trades = (b.trades || 0) + 1;
  tradeStats.count++;
  tradeStats.value += gA + gB;
  // 观察：地点与比价
  for (const p of [a, b]) tradeHeat[idx(Math.floor(p.x), Math.floor(p.y))] += 1;
  if (ha.e !== hb.e) {
    // ha.p 点 ha.e 换 hb.p 点 hb.e → price[ha.e] / price[hb.e] = hb.p / ha.p
    const err = (logPrice[ha.e] - logPrice[hb.e]) - Math.log(hb.p / ha.p);
    logPrice[ha.e] -= 0.03 * err;
    logPrice[hb.e] += 0.03 * err;
    const mean = logPrice.reduce((s, x) => s + x, 0) / 5;
    for (let e = 0; e < 5; e++) logPrice[e] -= mean;
  }
  if (gA + gB > 150) {
    logEvent(`${a.name} 以 ${ELEMENTS[ha.e]}属性灵药（药力 ${Math.round(ha.p)}）换得 ${b.name} 的 ${ELEMENTS[hb.e]}属性灵药（药力 ${Math.round(hb.p)}）`, a);
  }
  return true;
}

// 手里有用不上的灵药 → 人多的地方更有吸引力
marketFactor = (a, x, y, crowd) => (hasSurplus(a) ? 1 + 0.15 * Math.min(6, crowd) : 1);
pairHooks.push(tryTrade);

// ---------- 观察 ----------
const tradeView = { heat: true };
function drawTradeHeat(c) {
  if (!tradeView.heat) return;
  let max = 0;
  for (let i = 0; i < tradeHeat.length; i++) if (tradeHeat[i] > max) max = tradeHeat[i];
  if (max < 0.5) return;
  for (let y = 0; y < GH; y++) for (let x = 0; x < GW; x++) {
    const v = tradeHeat[idx(x, y)];
    if (v < 0.3) continue;
    c.fillStyle = `rgba(255, 200, 80, ${Math.min(0.75, 0.15 + (0.6 * v) / max)})`;
    c.fillRect(x * CELL + 2, y * CELL + 2, CELL - 4, CELL - 4);
  }
}

// 交易最集中的地方，用最近的地标命名
function tradeHubs(n = 3) {
  const cells = [];
  // 以 5×5 区块汇总
  for (let by = 0; by < GH; by += 5) for (let bx = 0; bx < GW; bx += 5) {
    let s = 0;
    for (let y = by; y < Math.min(GH, by + 5); y++) for (let x = bx; x < Math.min(GW, bx + 5); x++) s += tradeHeat[idx(x, y)];
    if (s > 1) cells.push({ x: bx + 2.5, y: by + 2.5, s });
  }
  cells.sort((p, q) => q.s - p.s);
  const total = cells.reduce((s, c) => s + c.s, 0) || 1;
  return cells.slice(0, n).map((c) => {
    let name = '', bd = 1e9;
    for (const v of world.veins) { const d = Math.hypot(v.x - c.x, v.y - c.y); if (d < bd) { bd = d; name = `${ELEMENTS[v.e]}脉`; } }
    for (const t of world.towns) { const d = Math.hypot(t.x - c.x, t.y - c.y); if (d < bd) { bd = d; name = t.name; } }
    return `${name}附近 ${Math.round((100 * c.s) / total)}%`;
  });
}

function tradeStatsLines() {
  const price = salePrice.map((p, e) => `${ELEMENTS[e]} ${p === null ? '—' : p.toFixed(2)}`).join('　');
  const hubs = tradeHubs();
  const top = agents.filter((a) => a.trades).sort((x, y) => y.trades - x.trades).slice(0, 3).map((a) => `${a.name}(${a.trades}次)`);
  return [
    `交易累计 ${tradeStats.count} 次（其中灵力购买 ${tradeStats.sales} 次），双方共获益 ${Math.round(tradeStats.value)}`,
    `灵药市价（每点药力值多少灵力）：${price}`,
    `交易集中处（近期）：${hubs.length ? hubs.join('、') : '暂无'}`,
    `交易最多：${top.length ? top.join('、') : '暂无'}`,
  ];
}

// 比价曲线
const priceHist = [];
const priceChart = document.createElement('canvas');
priceChart.width = GW * CELL; priceChart.height = 110;
priceChart.style.maxWidth = '100%';
priceChart.style.marginTop = '8px';
document.getElementById('charts').append(priceChart);
const priceLegend = document.createElement('div');
priceLegend.className = 'legend';
priceLegend.append('灵药市价（灵力/药力）：');
ELEMENTS.forEach((n, e) => {
  const s = document.createElement('span');
  const dot = document.createElement('span');
  dot.className = 'dot'; dot.style.background = `rgb(${ELEM_RGB[e].join(',')})`;
  s.append(dot, n);
  priceLegend.append(s);
});
const tradeLegend = document.createElement('span');
tradeLegend.textContent = '｜ 白线：每年成交次数';
priceLegend.append(tradeLegend);
document.getElementById('charts').append(priceLegend);

let lastTradeCount = 0;
function recordPrice() {
  priceHist.push({ year: Math.floor(world.tick / 12), p: salePrice.map((p) => (p === null ? 0 : p)), trades: tradeStats.count - lastTradeCount });
  lastTradeCount = tradeStats.count;
  if (priceHist.length > 1000) priceHist.shift();
}
function drawPriceChart() {
  const c = priceChart.getContext('2d');
  const Wc = priceChart.width, Hc = priceChart.height, pad = 28;
  c.fillStyle = '#0d0f14';
  c.fillRect(0, 0, Wc, Hc);
  if (priceHist.length < 2) return;
  let max = 0.5, maxT = 5;
  for (const h of priceHist) { for (const v of h.p) max = Math.max(max, v); maxT = Math.max(maxT, h.trades); }
  const x0 = priceHist[0].year, x1 = priceHist[priceHist.length - 1].year;
  const X = (yr) => pad + ((Wc - pad - 4) * (yr - x0)) / Math.max(1, x1 - x0);
  c.strokeStyle = '#2a3042';
  c.fillStyle = '#6f7890';
  c.font = '11px sans-serif';
  c.fillText(max.toFixed(1), 4, 14);
  // 成交次数
  c.strokeStyle = 'rgba(255,255,255,0.35)';
  c.beginPath();
  priceHist.forEach((h, i) => { const y = Hc - 14 - ((Hc - 24) * h.trades) / maxT; if (i) c.lineTo(X(h.year), y); else c.moveTo(X(h.year), y); });
  c.stroke();
  for (let e = 0; e < 5; e++) {
    c.strokeStyle = `rgb(${ELEM_RGB[e].join(',')})`;
    c.lineWidth = 1.5;
    c.beginPath();
    priceHist.forEach((h, i) => { const y = Hc - 14 - ((Hc - 24) * h.p[e]) / max; if (i) c.lineTo(X(h.year), y); else c.moveTo(X(h.year), y); });
    c.stroke();
  }
  c.lineWidth = 1;
}

hooks.init.push(() => {
  tradeHeat.fill(0);
  for (let e = 0; e < 5; e++) logPrice[e] = 0;
  tradeStats.count = 0; tradeStats.value = 0; tradeStats.sales = 0;
  for (let e = 0; e < 5; e++) salePrice[e] = null;
  priceHist.length = 0; lastTradeCount = 0;
});
hooks.step.push(() => {
  for (let i = 0; i < tradeHeat.length; i++) tradeHeat[i] *= 0.995; // 热度随时间消退
  if (world.tick % 12 === 0) recordPrice();
});
hooks.draw.push(drawTradeHeat);
hooks.stats.push(tradeStatsLines);
hooks.stats.push(() => { drawPriceChart(); return []; });
hooks.ui.push((ctrl) => {
  const b = document.createElement('button');
  b.textContent = '交易热力';
  b.className = tradeView.heat ? 'on' : '';
  b.onclick = () => { tradeView.heat = !tradeView.heat; b.className = tradeView.heat ? 'on' : ''; };
  ctrl.append(b);
});
