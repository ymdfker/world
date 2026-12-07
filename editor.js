// 功法编辑器：功法库 + 灵力层编排 + 在图上点选作用点（不写代码）
(function () {
  const root = document.getElementById('editor');
  let cur = 0;          // 当前功法
  let activeLayer = 0;  // 当前选点的灵力层

  const TARGETS = [['self', '自身'], ['sword', '剑'], ['stoneA', '小石块'], ['stoneB', '大石块'], ['mouseObj', '鼠标所指外物'], ['construct', '体外凝形']];
  const DIRS = [['facing', '相对朝向'], ['local', '相对目标自身'], ['mouse', '朝鼠标'], ['toSelf', '指向自己'], ['around', '绕自己旋转']];
  const TRIGGERS = [['always', '任何时候'], ['ground', '仅触地'], ['air', '仅空中']];
  const SHAPES = [['ball', '气团'], ['blade', '剑气']];
  const KEYS = ['', '1', '2', '3', '4', '5', '6', '7', '8', '9', '0', 'Z', 'X', 'C', 'V', 'B'];
  const ELEMS = [['-1', '主属性'], ...WX.map((n, e) => [String(e), n])];

  // ---------- 小工具 ----------
  function el(tag, props, ...children) {
    const e = document.createElement(tag);
    if (props) Object.assign(e, props);
    for (const c of children) e.append(c);
    return e;
  }
  function btn(text, onClick, cls) {
    const b = el('button', { textContent: text, className: cls || '' });
    b.onmousedown = (ev) => ev.preventDefault(); // 不抢焦点，避免空格误触按钮
    b.onclick = onClick;
    return b;
  }
  function sel(options, value, onChange) {
    const s = el('select');
    for (const [v, label] of options) s.append(el('option', { value: v, textContent: label, selected: v === value }));
    s.onchange = () => { onChange(s.value); s.blur(); };
    return s;
  }
  function num(value, min, max, step, onChange, disabled) {
    const i = el('input', { type: 'number', value, min, max, step, disabled: !!disabled });
    i.onchange = () => {
      const v = Math.max(min, Math.min(max, parseFloat(i.value) || 0));
      onChange(v);
      i.blur();
    };
    return i;
  }
  function changed() { saveLibrary(); render(); }

  // ---------- 负荷估算 ----------
  function estimate(g) {
    let load = 0, cost = 0, approx = false;
    for (const L of g.layers) {
      let df = 1;
      if (L.target === 'mouseObj') { df = 1.5; approx = true; }
      else if (L.target === 'construct') { df = 1 + Math.hypot(L.ox, L.oy) / SHENSHI_R; if (!(L.ref > 0)) load += L.amount * CONSTRUCT_HOLD_LOAD; approx = true; }
      else if (L.target !== 'self') { const b = NAMED_TARGETS[L.target]; df = 1 + Math.hypot(b.x - player.x, b.y - player.y) / SHENSHI_R; }
      load += L.flow * df;
      cost += L.flow * HOLD_COST * df;
    }
    return { load, cost, approx };
  }
  function estimateText(g) {
    const e = estimate(g);
    return {
      over: e.load > SHENSHI_CAP,
      text: `全部同时生效时：神识负荷${e.approx ? '约' : ''} ${Math.round(e.load)} / ${SHENSHI_CAP}　维持消耗${e.approx ? '约' : ''} ${e.cost.toFixed(1)} 灵力/秒（不含速度加成；外物按当前距离估算）`,
    };
  }

  // ---------- 作用点选取图 ----------
  const PW = 300, PH = 250;
  function pickerFrame(L) {
    switch (L.target) {
      case 'self': case 'construct': return { S: 2.8, cx: PW / 2 - 10, cy: PH / 2 + 5 };
      case 'sword': return { S: 6.5, cx: PW / 2, cy: PH / 2 };
      case 'stoneA': case 'stoneB': return { S: 85 / NAMED_TARGETS[L.target].radius, cx: PW / 2, cy: PH / 2 };
      default: return null;
    }
  }
  function layerPoint(L) {
    return L.target === 'construct' ? { x: L.ox, y: L.oy } : { x: L.px, y: L.py };
  }
  function arrowDir(L) {
    if (L.dirMode === 'facing' || L.dirMode === 'local') {
      const r = (L.angle * Math.PI) / 180;
      return { x: Math.cos(r), y: -Math.sin(r) };
    }
    return null;
  }

  function drawPicker(cv, g) {
    const c = cv.getContext('2d');
    c.clearRect(0, 0, PW, PH);
    c.fillStyle = '#0d0f14';
    c.fillRect(0, 0, PW, PH);
    c.font = '12px -apple-system, "PingFang SC", sans-serif';
    const L = g.layers[activeLayer];
    if (!L) { c.fillStyle = '#6f7890'; c.fillText('先添加灵力层', 12, 20); return; }
    const f = pickerFrame(L);
    if (!f) {
      c.fillStyle = '#8a93a8';
      c.fillText('作用点：施展时鼠标所指外物的质心', 12, 24);
      c.fillText('（施展瞬间锁定目标）', 12, 44);
      return;
    }
    const { S, cx, cy } = f;
    c.save();
    c.translate(cx, cy);
    c.scale(S, S);
    if (L.target === 'self' || L.target === 'construct') {
      c.fillStyle = L.target === 'construct' ? '#3a3f4f' : '#e8d9b5';
      c.beginPath(); c.arc(0, -24, 9, 0, Math.PI * 2); c.fill();
      c.fillRect(-7, -15, 14, 23);
      c.fillStyle = L.target === 'construct' ? '#33384a' : '#b9a986';
      c.fillRect(-6, 8, 12, 26);
      c.fillStyle = '#0d0f14';
      c.fillRect(3, -26, 3, 3);
    } else if (L.target === 'sword') {
      c.fillStyle = '#d7e3f4';
      c.fillRect(-4, -1.5, 21, 3);
      c.beginPath(); c.moveTo(17, -1.5); c.lineTo(19, 0); c.lineTo(17, 1.5); c.fill();
      c.fillStyle = '#a07c4a';
      c.fillRect(-6, -4, 3, 8);
      c.fillRect(-17, -1.5, 11, 3);
    } else {
      c.fillStyle = '#7d7f88';
      c.beginPath(); c.arc(0, 0, NAMED_TARGETS[L.target].radius, 0, Math.PI * 2); c.fill();
    }
    c.restore();

    // 标注
    c.fillStyle = '#6f7890';
    const tips = {
      self: '点击身体任意位置设为作用点（右侧为"前"）',
      construct: '点击任意位置设为凝形生成点（相对自身，右侧为"前"）',
      sword: '点击剑上任意位置（右端为剑尖）',
      stoneA: '点击石块上任意位置', stoneB: '点击石块上任意位置',
    };
    c.fillText(tips[L.target], 8, 16);
    c.fillText('前 →', PW - 40, PH - 10);

    // 同一目标的所有灵力层标记
    g.layers.forEach((M, i) => {
      if (M.target !== L.target) return;
      const pt = layerPoint(M);
      const x = cx + pt.x * S, y = cy + pt.y * S;
      const active = i === activeLayer;
      const col = active ? '#ffd27a' : '#82d2ff';
      const d = arrowDir(M);
      c.strokeStyle = col; c.fillStyle = col; c.lineWidth = 2;
      if (d) {
        const len = 14 + M.flow * 0.5;
        const ex = x + d.x * len, ey = y + d.y * len;
        c.beginPath(); c.moveTo(x, y); c.lineTo(ex, ey); c.stroke();
        const a = Math.atan2(d.y, d.x);
        c.beginPath();
        c.moveTo(ex, ey);
        c.lineTo(ex - 7 * Math.cos(a - 0.4), ey - 7 * Math.sin(a - 0.4));
        c.lineTo(ex - 7 * Math.cos(a + 0.4), ey - 7 * Math.sin(a + 0.4));
        c.fill();
      } else {
        c.setLineDash([3, 3]);
        c.beginPath(); c.arc(x, y, 9, 0, Math.PI * 2); c.stroke();
        c.setLineDash([]);
        c.fillText({ mouse: '朝鼠标', toSelf: '指向自己', around: '绕自己转' }[M.dirMode] || '', x + 12, y + 4);
      }
      c.beginPath(); c.arc(x, y, active ? 5 : 4, 0, Math.PI * 2); c.fill();
      c.fillStyle = '#0d0f14';
      c.font = 'bold 9px sans-serif';
      c.fillText(String(i + 1), x - 2.5, y + 3);
      c.font = '12px -apple-system, "PingFang SC", sans-serif';
      c.lineWidth = 1;
    });
  }

  function onPickerClick(ev, cv, g) {
    const L = g.layers[activeLayer];
    if (!L) return;
    const f = pickerFrame(L);
    if (!f) return;
    const r = cv.getBoundingClientRect();
    const mx = (ev.clientX - r.left) * (PW / r.width);
    const my = (ev.clientY - r.top) * (PH / r.height);
    // 点到其他层的标记上 → 切换到那一层
    for (let i = 0; i < g.layers.length; i++) {
      const M = g.layers[i];
      if (i === activeLayer || M.target !== L.target) continue;
      const pt = layerPoint(M);
      if (Math.hypot(f.cx + pt.x * f.S - mx, f.cy + pt.y * f.S - my) < 7) { activeLayer = i; render(); return; }
    }
    const lx = (mx - f.cx) / f.S, ly = (my - f.cy) / f.S;
    if (L.target === 'construct') {
      L.ox = Math.round(lx); L.oy = Math.round(ly);
    } else {
      const b = NAMED_TARGETS[L.target];
      // 局部坐标按"朝右"的姿态计算，不受物体当前镜像影响
      const m = b.mirror; b.mirror = 1;
      const cl = b.clampLocal(lx, ly);
      b.mirror = m;
      L.px = Math.round(cl.x); L.py = Math.round(cl.y);
    }
    changed();
  }

  // ---------- 渲染 ----------
  function render() {
    root.innerHTML = '';
    if (!library.length) library.push({ name: '新功法', key: '', desc: '', layers: [newLayer()] });
    cur = Math.min(cur, library.length - 1);
    const g = library[cur];
    activeLayer = Math.min(activeLayer, Math.max(0, g.layers.length - 1));

    // 调试开关
    const qiBox = el('input', { type: 'checkbox', checked: debug.infiniteQi });
    qiBox.onchange = () => { debug.infiniteQi = qiBox.checked; qiBox.blur(); };
    const ssBox = el('input', { type: 'checkbox', checked: debug.infiniteShenshi });
    ssBox.onchange = () => { debug.infiniteShenshi = ssBox.checked; ssBox.blur(); };
    root.append(el('div', { className: 'ed-top' },
      el('label', null, qiBox, ' 调试：灵力无限'),
      el('label', null, ssBox, ' 调试：神识无限'),
      el('span', null, '灵根 ', sel(LINGEN_PRESETS.map(([n, c]) => [n, `${n}（${c.map((x, e) => (x ? WX[e] + x : '')).filter(Boolean).join(' ')}）`]), lingen.name, (v) => {
        const p = LINGEN_PRESETS.find(([n]) => n === v);
        lingen.name = p[0]; lingen.counts = p[1].slice();
        localStorage.setItem(LINGEN_STORE, lingen.name);
        player.curE = -1;
        resetPools();
        render();
      })),
      btn('恢复全部预设功法', () => {
        if (confirm('会覆盖你对预设功法的修改，并删除自建功法。确定？')) { restorePresets(); cur = 0; activeLayer = 0; render(); }
      }),
    ));

    // 左：功法库
    const lib = el('div', { className: 'ed-lib' });
    library.forEach((f, i) => {
      const b = btn(`${f.key ? `[${f.key}] ` : '[ ] '}${f.name}`, () => { cur = i; activeLayer = 0; render(); }, i === cur ? 'lib-item active' : 'lib-item');
      lib.append(b);
    });
    lib.append(el('div', { className: 'lib-ops' },
      btn('+ 新建', () => { library.push({ name: '新功法', key: '', desc: '', layers: [newLayer()] }); cur = library.length - 1; activeLayer = 0; changed(); }),
      btn('复制', () => { const c = JSON.parse(JSON.stringify(g)); c.name += '（副本）'; c.key = ''; library.splice(cur + 1, 0, c); cur++; changed(); }),
      btn('删除', () => { if (confirm(`删除「${g.name}」？`)) { castState.delete(g); library.splice(cur, 1); cur = Math.max(0, cur - 1); activeLayer = 0; changed(); } }),
    ));

    // 右：详情
    const detail = el('div', { className: 'ed-detail' });
    const nameIn = el('input', { value: g.name, className: 'name' });
    nameIn.onchange = () => { g.name = nameIn.value.trim() || '无名功法'; nameIn.blur(); changed(); };
    const descIn = el('input', { value: g.desc || '', className: 'desc', placeholder: '功法说明（可选）' });
    descIn.onchange = () => { g.desc = descIn.value; descIn.blur(); changed(); };
    detail.append(el('div', { className: 'row' },
      '功法名 ', nameIn,
      '　快捷键 ', sel(KEYS.map((k) => [k, k || '无']), g.key || '', (v) => { g.key = v; changed(); }),
    ));
    detail.append(el('div', { className: 'row' }, '说明 ', descIn));

    // 灵力层表格 + 选点图
    const work = el('div', { className: 'ed-work' });
    const table = el('table');
    table.append(el('tr', null, ...['#', '作用对象', '属性', '作用点', '方向', '角度°', '强度', '触发', '延迟s', '持续s', '凝形', ''].map((h) => el('th', { textContent: h }))));
    g.layers.forEach((L, idx) => {
      const isC = L.target === 'construct';
      const pt = layerPoint(L);
      const ptBtn = btn(L.target === 'mouseObj' ? '质心' : `(${pt.x}, ${pt.y})`, () => { activeLayer = idx; render(); }, 'pt');
      const tr = el('tr', { className: idx === activeLayer ? 'active' : '' },
        el('td', { textContent: String(idx + 1) }),
        el('td', null, sel(TARGETS, L.target, (v) => { L.target = v; activeLayer = idx; changed(); })),
        el('td', { className: hasElem(resolveElem(L.elem)) ? '' : 'bad', title: hasElem(resolveElem(L.elem)) ? '' : '没有该属性灵根，此层不会生效' },
          sel(ELEMS, String(L.elem ?? -1), (v) => { L.elem = Number(v); changed(); })),
        el('td', null, ptBtn),
        el('td', null, sel(DIRS, L.dirMode, (v) => { L.dirMode = v; changed(); })),
        el('td', null, num(L.angle, -180, 180, 5, (v) => { L.angle = v; changed(); }, L.dirMode === 'mouse' || L.dirMode === 'toSelf' || L.dirMode === 'around')),
        el('td', null, num(L.flow, 0, 150, 1, (v) => { L.flow = v; changed(); })),
        el('td', null, sel(TRIGGERS, L.trigger, (v) => { L.trigger = v; changed(); })),
        el('td', null, num(L.delay, 0, 5, 0.05, (v) => { L.delay = v; changed(); })),
        el('td', null, num(L.duration, 0, 5, 0.05, (v) => { L.duration = v; changed(); })),
        el('td', null, isC
          ? el('span', null,
              sel([['0', '新凝'], ...g.layers.map((M, k) => [String(k + 1), `操控第${k + 1}层`]).filter(([k]) => Number(k) !== idx + 1 && g.layers[Number(k) - 1].target === 'construct')],
                String(L.ref || 0), (v) => { L.ref = Number(v); changed(); }),
              ...(L.ref > 0 ? [] : [' ', sel(SHAPES, L.shape, (v) => { L.shape = v; changed(); }), ' ', num(L.amount, 1, 60, 1, (v) => { L.amount = v; changed(); })]))
          : '—'),
        el('td', null, btn('删', () => { g.layers.splice(idx, 1); changed(); })),
      );
      table.append(tr);
    });
    const tableBox = el('div', { className: 'table-box' }, table);
    const est = estimateText(g);
    tableBox.append(el('div', { className: 'row' },
      btn('+ 添加灵力层', () => { g.layers.push(newLayer()); activeLayer = g.layers.length - 1; changed(); }),
      el('span', { className: 'est' + (est.over ? ' over' : ''), textContent: est.text }),
    ));
    if (g.desc) tableBox.append(el('div', { className: 'hint', textContent: g.desc }));

    const cv = el('canvas', { width: PW, height: PH, className: 'picker' });
    cv.onclick = (ev) => onPickerClick(ev, cv, g);
    const pickerBox = el('div', { className: 'picker-box' },
      el('div', { className: 'hint', textContent: `第 ${activeLayer + 1} 层的作用点（金色）` }), cv);
    work.append(tableBox, pickerBox);
    detail.append(work);
    drawPicker(cv, g);

    // 传功
    const ta = el('textarea', { rows: 2, placeholder: '传功：导出当前功法文本发给别人；或粘贴别人的功法文本，导入为新功法' });
    detail.append(el('div', { className: 'row' }, ta,
      btn('导出当前', () => { ta.value = JSON.stringify(g); ta.select(); }),
      btn('导入为新功法', () => {
        try {
          const data = JSON.parse(ta.value);
          if (!data || !Array.isArray(data.layers)) throw new Error('格式不对');
          library.push({
            name: String(data.name || '无名功法'), key: '', desc: String(data.desc || ''),
            layers: data.layers.map((L) => Object.assign(newLayer(), L)),
          });
          cur = library.length - 1; activeLayer = 0;
          changed();
        } catch (err) { alert('导入失败：' + err.message); }
      }),
    ));

    root.append(el('div', { className: 'ed-main' }, lib, detail));
  }

  render();
  // 外物距离会变，定期刷新负荷估算
  setInterval(() => {
    const span = root.querySelector('.est');
    if (!span || !library[cur]) return;
    const e = estimateText(library[cur]);
    span.className = 'est' + (e.over ? ' over' : '');
    span.textContent = e.text;
  }, 500);
})();
