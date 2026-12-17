/* Простые SVG-графики без зависимостей. */
(function () {
  'use strict';
  const App = (window.App = window.App || {});
  const NS = 'http://www.w3.org/2000/svg';
  const svg = (tag, attrs, text) => {
    const el = document.createElementNS(NS, tag);
    Object.entries(attrs || {}).forEach(([k, v]) => el.setAttribute(k, v));
    if (text != null) el.textContent = text;
    return el;
  };
  const niceMax = (v) => {
    if (v <= 0) return 1;
    const p = Math.pow(10, Math.floor(Math.log10(v)));
    const f = v / p;
    return (f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10) * p;
  };

  /* labels: подписи столбцов; series: [{name,color,values}]; значения в часах. */
  function stacked(labels, series, opts) {
    opts = opts || {};
    const W = 640, H = 250, L = 38, R = 8, T = 22, B = 28;
    const iw = W - L - R, ih = H - T - B;
    const totals = labels.map((_, i) => series.reduce((s, x) => s + x.values[i], 0));
    const max = niceMax(Math.max(...totals, 0.5));
    const root = document.createElement('figure');
    root.className = 'chart';
    const s = svg('svg', { viewBox: '0 0 ' + W + ' ' + H, role: 'img', 'aria-label': opts.title || 'График' });
    for (let i = 0; i <= 4; i++) {
      const v = (max / 4) * i;
      const y = T + ih - (v / max) * ih;
      s.appendChild(svg('line', { x1: L, x2: W - R, y1: y, y2: y, class: 'grid' }));
      s.appendChild(svg('text', { x: L - 6, y: y + 3, class: 'ax', 'text-anchor': 'end' }, +v.toFixed(1)));
    }
    const slot = iw / labels.length;
    const bw = Math.min(46, slot * 0.62);
    labels.forEach((lab, i) => {
      const x = L + slot * i + (slot - bw) / 2;
      let y = T + ih;
      series.forEach((sr) => {
        const v = sr.values[i];
        if (v <= 0) return;
        const h = (v / max) * ih;
        y -= h;
        const r = svg('rect', { x, y, width: bw, height: Math.max(h - 1, 0.5), rx: 2, style: 'fill:' + sr.color });
        r.appendChild(svg('title', {}, lab + ' · ' + sr.name + ': ' + v.toFixed(1).replace('.', ',') + ' ч'));
        s.appendChild(r);
      });
      if (totals[i] > 0) s.appendChild(svg('text', { x: x + bw / 2, y: y - 5, class: 'val', 'text-anchor': 'middle' }, totals[i].toFixed(1).replace('.', ',')));
      s.appendChild(svg('text', { x: x + bw / 2, y: H - 9, class: 'ax', 'text-anchor': 'middle' }, lab));
    });
    root.appendChild(s);
    const legend = document.createElement('figcaption');
    legend.className = 'legend';
    series.forEach((sr) => {
      const item = document.createElement('span');
      item.innerHTML = '<i style="background:' + sr.color + '"></i>' + sr.name;
      legend.appendChild(item);
    });
    root.appendChild(legend);
    return root;
  }

  App.charts = { stacked };
})();
