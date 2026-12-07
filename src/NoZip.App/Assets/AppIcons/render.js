// Regenerate the ICO files from the SVGs in this directory: node <this directory>/render.js, with Node
// and Playwright installed. PLAYWRIGHT_MODULE and CHROMIUM_PATH can select an existing installation.
//
// For every brand SVG <name>.svg except <name>-small.svg, writes <name>.ico from windows/<name>.svg, the
// plate-less Windows source: 16, 20, 22, 24, 28, 30, 32, 33, 36, 40, 44, 48 and 64 as 32-bit BMPs with an
// AND mask, 256 as PNG; 22, 28, 33 and 44 are the 22-point brand row at 100, 125, 150 and 200 %, and 30
// and 36 the taskbar at 125 and 150 %. Each size is drawn from the vector at that size: up to 48 px from
// windows/<name>-small.svg where there is one, fitted to that size's pixel grid first (fitToGrid); larger
// sizes as drawn.
const fs = require('fs');
const path = require('path');

const FOLDERS = [__dirname];
const ICO_SIZES = [16, 20, 22, 24, 28, 30, 32, 33, 36, 40, 44, 48, 64, 256];
// The largest size drawn from the small SVG and fitted to the grid.
const SMALL = 48;

// Runs in the page. An element with data-sizes="16 20" is drawn only in the frames of those sizes,
// such as a detail redrawn on the pixel grid of each small size; other elements in every frame.
function chooseSize(svg, size) {
  for (const shape of [...svg.querySelectorAll('[data-sizes]')]) {
    if (shape.getAttribute('data-sizes').split(/\s+/).map(Number).includes(size)) shape.removeAttribute('display');
    else shape.remove();
  }
}

// Runs in the page. Fits a 24-unit icon to the pixel grid of one size before it is drawn, so its edges
// fall on whole pixels instead of blurring across two. Path coordinates move to pixel edges, x
// symmetrically about the centre so mirrored shapes stay mirrored, and an arc's radii follow its
// chord. data-inset-px="k" draws a path k pixels inside its fitted outline, such as a tile's fill
// within a one-pixel edge; data-grid="none" leaves a path, or the paths inside an element, as they
// are, as does any command other than absolute M, L, H, V, A, C and Z. Dots take a whole-pixel
// diameter on the grid; where their pitch is under two pixels a dot and a gap no longer fit, so
// neighbouring dots of one colour join into a one-dot-wide line.
//
// The Windows sources set data-fit on the svg. "edges": the glyph's outer edges fit symmetrically
// about the centre, and a coordinate within a quarter of the icon of an outer edge keeps its distance
// from it in whole pixels, so a ring or margin that follows the outline is as wide on every side; the
// rest fit as above, y also about the centre. Where one arc runs on into another, as at the middle of a
// pill's round end, the point between them keeps its place between their other ends, so a path should
// not start there; a corner whose fitted radius is a pixel or less becomes square. "pixels": the same,
// drawn without anti-aliasing and arcs as short chords (see drawFrame), and a rounded tip, an arc whose
// middle is an outer edge, still reaches that edge; dots always join into one-pixel lines, a diagonal
// step only where no dot already links the two, and the cell between any four joined dots is filled, so
// a solid area of dots stays solid. Dots in a data-join="none" group, such as face buttons or an accent,
// stay apart as whole pixels, a pixel clear of the dots nearest them; a group of dots 2 px or more
// across keeps them at 2 px, spreading about its centre where its own dots are too close for that.
// data-outline="#RRGGBB" with "pixels": every pixel of the glyph's edge takes that colour (drawFrame),
// so its outline stays whole where two shapes meet the edge on the same pixel.
function fitToGrid(svg, size) {
  const view = (svg.getAttribute('viewBox') || '0 0 24 24').split(/[\s,]+/).map(Number);
  const scale = size / view[2];
  const centre = size / 2, offset = centre - Math.floor(centre);
  const mode = svg.getAttribute('data-fit'), pixels = mode === 'pixels';
  const fixed = shape => shape.closest('[data-grid="none"]');
  let round = Math.round;
  const sym = v => {
    const d = v * scale - centre, sign = d < 0 ? -1 : 1;
    return centre + sign * (round(Math.abs(d) - offset) + offset);
  };
  let fitX = x => sym(x) / scale;
  let fitY = y => Math.round(y * scale) / scale;
  let near = null, edge = null;
  if (mode) {
    // Float noise is ignored, so mirrored coordinates take mirrored pixels, also halfway between two.
    round = v => Math.round(Math.round(v * 1e6) / 1e6);
    const source = v => Math.round(v * 1e4) / 1e4;
    document.body.appendChild(svg);
    let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
    for (const shape of svg.querySelectorAll('path, circle, rect')) {
      if (shape.closest('defs') || fixed(shape)) continue;
      const b = shape.getBBox();
      x0 = Math.min(x0, source(b.x)); y0 = Math.min(y0, source(b.y));
      x1 = Math.max(x1, source(b.x + b.width)); y1 = Math.max(y1, source(b.y + b.height));
    }
    svg.remove();
    const X0 = sym(x0), X1 = sym(x1), Y0 = sym(y0), Y1 = sym(y1), reach = view[2] / 4;
    edge = { x0, x1, y0, y1, X0, X1, Y0, Y1 };
    // A coordinate's place in whole pixels, kept from an outer edge within reach, or null; k is a
    // span it starts, so a k-pixel dot stays as far from that edge.
    near = (v, lo, hi, LO, HI, k = 0) => v - lo <= reach ? LO + round((v - lo) * scale - k / 2)
      : hi - v <= reach ? HI - round((hi - v) * scale - k / 2) - k : null;
    const fitCX = fitX, fitCY = y => sym(y) / scale;
    fitX = x => { const p = near(x, x0, x1, X0, X1); return p === null ? fitCX(x) : p / scale; };
    fitY = y => { const p = near(y, y0, y1, Y0, Y1); return p === null ? fitCY(y) : p / scale; };
    near.x = (v, k) => near(v, x0, x1, X0, X1, k);
    near.y = (v, k) => near(v, y0, y1, Y0, Y1, k);
  }
  // With "pixels", a circular arc is drawn as chords half a pixel long, so its pixels follow the circle
  // rather than the renderer's coarser curve, the same on both sides of a mirrored shape.
  // The centre of an arc from (x1, y1) to (x2, y2), and its radius, at least half the chord.
  const arcCentre = (x1, y1, r, large, sweep, x2, y2) => {
    const hx = (x1 - x2) / 2, hy = (y1 - y2) / 2, d = Math.hypot(hx, hy);
    r = Math.max(r, d);
    const f = (large === sweep ? -1 : 1) * Math.sqrt(r * r - d * d) / d;
    return [(x1 + x2) / 2 + f * hy, (y1 + y2) / 2 - f * hx, r];
  };
  const chords = (x1, y1, r, large, sweep, x2, y2) => {
    if (!Math.hypot(x1 - x2, y1 - y2) || !r) return [x2, y2];
    let cx, cy;
    [cx, cy, r] = arcCentre(x1, y1, r, large, sweep, x2, y2);
    const a = Math.atan2(y1 - cy, x1 - cx);
    let span = Math.atan2(y2 - cy, x2 - cx) - a;
    if (sweep && span < 0) span += 2 * Math.PI;
    if (!sweep && span > 0) span -= 2 * Math.PI;
    const n = Math.max(2, Math.ceil(Math.abs(span) * r * scale * 2)), points = [];
    for (let i = 1; i < n; i++) points.push(cx + r * Math.cos(a + span * i / n), cy + r * Math.sin(a + span * i / n));
    return [...points, x2, y2];
  };
  for (const shape of svg.querySelectorAll('path')) {
    if (shape.getAttribute('data-grid') === 'none' || fixed(shape)) continue;
    const d = shape.getAttribute('d');
    if (!d || /[mlhvacsqtz]/.test(d.replace(/e-?\d/g, ''))) continue;
    const tokens = d.match(/[MLHVACZ]|-?\d*\.?\d+(?:e-?\d+)?/gi);
    const out = [];
    let i = 0, command = null, start = null;
    // The current point as drawn and as fitted, so an arc keeps its shape; with data-fit, whether the
    // last segment ran across (h) or down (v), so a square corner knows where it is.
    let ox = 0, oy = 0, fx = 0, fy = 0, axis = null;
    const num = () => parseFloat(tokens[i++]);
    // A point the path is already at keeps its fitted place, which may lie between pixels (see 'A').
    const to = (x, y, ex = x === ox ? fx : fitX(x), ey = y === oy ? fy : fitY(y)) => {
      const px = fx, py = fy;
      ox = x; oy = y; fx = ex; fy = ey; out.push(fx, fy);
      if (fx !== px || fy !== py) axis = fx === px ? 'v' : fy === py ? 'h' : null;
    };
    // The end of an arc that continues the one ending at (x, y), past segments of no length, or null.
    const nextArc = (j, x, y) => {
      let letter = 'A';
      while (j < tokens.length) {
        const t = tokens[j];
        if (t === 'A') { letter = t; j++; continue; }
        if (/[A-Z]/i.test(t)) {
          const n = t === 'L' ? 2 : t === 'H' || t === 'V' ? 1 : 0, v = tokens.slice(j + 1, j + 1 + n).map(Number);
          const still = t === 'H' ? v[0] === x : t === 'V' ? v[0] === y : t === 'L' && v[0] === x && v[1] === y;
          if (!still) return null;
          letter = t; j += 1 + n; continue;
        }
        return letter === 'A' ? [+tokens[j + 5], +tokens[j + 6]] : null;
      }
      return null;
    };
    while (i < tokens.length) {
      if (/[A-Z]/i.test(tokens[i])) {
        command = tokens[i++]; out.push(command);
        if (command === 'Z') { if (start) [ox, oy, fx, fy] = start; axis = null; continue; }
      } else if (mode) out.push(command);
      switch (command) {
        case 'M': to(num(), num()); start = [ox, oy, fx, fy]; axis = null; command = 'L'; break;
        case 'L': to(num(), num()); break;
        case 'H': {
          const px = fx, x = num();
          fx = x === ox ? fx : fitX(x); ox = x; out.push(fx); if (fx !== px) axis = 'h'; break;
        }
        case 'V': {
          const py = fy, y = num();
          fy = y === oy ? fy : fitY(y); oy = y; out.push(fy); if (fy !== py) axis = 'v'; break;
        }
        case 'C': out.push(fitX(num()), fitY(num()), fitX(num()), fitY(num())); to(num(), num()); axis = null; break;
        case 'A': {
          const rx = num(), ry = num(), rotation = num(), large = num(), sweep = num(), x = num(), y = num();
          // With data-fit, where this arc runs on into another, as at the middle of a pill's round end, the
          // point between them keeps its place between their other ends, so both halves stay alike.
          let ex = fitX(x), ey = fitY(y);
          const after = mode && nextArc(i, x, y);
          if (after && (x - ox) * (after[0] - x) > 0) ex = fx + (fitX(after[0]) - fx) * (x - ox) / (after[0] - ox);
          if (after && (y - oy) * (after[1] - y) > 0) ey = fy + (fitY(after[1]) - fy) * (y - oy) / (after[1] - oy);
          const chord = Math.hypot(x - ox, y - oy), fitted = Math.hypot(ex - fx, ey - fy);
          const k = chord > 0 ? fitted / chord : 1;
          if (mode && axis && !large && Math.max(rx, ry) * k * scale < 1 + 1e-6) {
            out[out.length - 1] = 'L';
            out.push(...(axis === 'h' ? [ex, fy] : [fx, ey]), 'L');
            const turned = axis === 'h' ? 'v' : 'h';
            to(x, y, ex, ey); axis = turned; break;
          }
          const turned = axis === 'h' ? 'v' : axis === 'v' ? 'h' : null;
          if (pixels && rx === ry && !rotation) {
            // An arc whose middle is an outer edge, such as a rounded tip, runs through its fitted ends and
            // that edge where a radius following its chord would leave the middle half a pixel or more short.
            let r = rx * k, wide = large;
            const [cx, cy] = arcCentre(ox, oy, rx, large, sweep, x, y), close = (a, b) => Math.abs(a - b) < 1e-3;
            const rise = !edge || large ? 0
              : ox === x ? (cx <= x && close(cx + rx, edge.x1) ? edge.X1 / scale - ex : cx >= x && close(cx - rx, edge.x0) ? ex - edge.X0 / scale : 0)
              : oy === y ? (cy <= y && close(cy + rx, edge.y1) ? edge.Y1 / scale - ey : cy >= y && close(cy - rx, edge.y0) ? ey - edge.Y0 / scale : 0) : 0;
            const half = Math.hypot(ex - fx, ey - fy) / 2, R = Math.max(r, half), sag = R - Math.sqrt(R * R - half * half);
            if (half > 0 && (rise - sag) * scale >= 0.5) { r = (half * half + rise * rise) / (2 * rise); wide = rise > half ? 1 : 0; }
            out[out.length - 1] = 'L';
            out.push(...chords(fx, fy, r, wide, sweep, ex, ey));
          } else out.push(rx * k, ry * k, rotation, large, sweep);
          to(x, y, ex, ey); axis = large ? null : turned; break;
        }
        default: i++;
      }
    }
    const inset = parseFloat(shape.getAttribute('data-inset-px') || '0') / scale;
    if (inset) {
      const cx = view[0] + view[2] / 2, cy = view[1] + view[3] / 2;
      const inX = x => x - Math.sign(x - cx) * inset, inY = y => y - Math.sign(y - cy) * inset;
      for (let k = 0, c = null, n = 0; k < out.length; k++) {
        const v = out[k];
        if (typeof v !== 'number') { c = v; n = 0; continue; }
        const slot = n++;
        if (c === 'H') out[k] = inX(v);
        else if (c === 'V') out[k] = inY(v);
        else if (c === 'A') out[k] = slot < 2 ? Math.max(0, v - inset) : slot === 5 ? inX(v) : slot === 6 ? inY(v) : v;
        else out[k] = slot % 2 ? inY(v) : inX(v);
        if ((c === 'A' && slot === 6) || ((c === 'M' || c === 'L') && slot === 1) || (c === 'C' && slot === 5)) n = 0;
      }
    }
    shape.setAttribute('d', out.map(v => typeof v === 'number' ? +v.toFixed(4) : v).join(' '));
  }
  if (pixels) svg.setAttribute('shape-rendering', 'crispEdges');
  const dots = [...svg.querySelectorAll('circle')].filter(dot => !fixed(dot)).map(dot =>
    ({ dot, r: +dot.getAttribute('r'), x: +dot.getAttribute('cx'), y: +dot.getAttribute('cy'),
       apart: pixels && dot.closest('[data-join="none"]') }));
  let pitch = Infinity;
  for (const a of dots) for (const b of dots)
    if (a !== b && !a.apart && !b.apart) pitch = Math.min(pitch, Math.hypot(a.x - b.x, a.y - b.y));
  // Dots kept apart are squares, so a pixel between two needs it across or down, not on the diagonal;
  // one size per group, from the distance between its own dots (inside) and to every other dot (room).
  // A group of dots at least 2 px across keeps 2 px where its own dots are too close for that and a
  // pixel between them, and spreads about its centre to a pitch of 3 px instead.
  const room = new Map(), inside = new Map();
  for (const d of dots) if (d.apart) for (const o of dots) if (o !== d) {
    const map = o.apart === d.apart ? inside : room;
    map.set(d.apart, Math.min(map.get(d.apart) ?? Infinity, Math.max(Math.abs(o.x - d.x), Math.abs(o.y - d.y))));
  }
  const fits = gap => gap === undefined ? Infinity : Math.floor(gap * scale) - 1;
  const place = (v, k, axis) => {
    const p = near && near[axis](v, k);
    return p === null || p === false ? (k % 2 ? Math.floor(v * scale) : Math.round(v * scale - k / 2)) : p;
  };
  const spread = new Map();
  const joined = pixels || pitch * scale < 2;
  for (const d of dots) {
    d.size = Math.max(1, Math.round(2 * d.r * scale));
    if (d.apart) {
      const least = 2 * d.r * scale >= 2 ? 2 : 1, own = fits(inside.get(d.apart));
      d.size = Math.max(1, Math.min(d.size, fits(room.get(d.apart)), Math.max(own, least)));
      if (d.size > Math.max(own, 1) && !spread.has(d.apart)) {
        const group = dots.filter(o => o.apart === d.apart), gap = inside.get(d.apart), step = d.size + 1;
        const xs = group.map(o => o.x), ys = group.map(o => o.y), lx = Math.min(...xs), ly = Math.min(...ys);
        const across = Math.round((Math.max(...xs) - lx) / gap), down = Math.round((Math.max(...ys) - ly) / gap);
        spread.set(d.apart, { lx, ly, gap, step, x: place((lx + Math.max(...xs)) / 2, across * step + d.size, 'x'),
          y: place((ly + Math.max(...ys)) / 2, down * step + d.size, 'y') });
      }
    } else if (pixels) d.size = 1;
    const at = spread.get(d.apart);
    d.px = at ? at.x + Math.round((d.x - at.lx) / at.gap) * at.step : place(d.x, d.size, 'x');
    d.py = at ? at.y + Math.round((d.y - at.ly) / at.gap) * at.step : place(d.y, d.size, 'y');
    if (pixels && d.size <= 2) {
      const square = document.createElementNS('http://www.w3.org/2000/svg', 'rect');
      square.setAttribute('x', d.px / scale); square.setAttribute('y', d.py / scale);
      square.setAttribute('width', d.size / scale); square.setAttribute('height', d.size / scale);
      d.dot.replaceWith(square); d.dot = square;
      continue;
    }
    d.dot.setAttribute('cx', (d.px + d.size / 2) / scale); d.dot.setAttribute('cy', (d.py + d.size / 2) / scale);
    d.dot.setAttribute('r', d.size / 2 / scale);
  }
  if (!joined) return;
  const linked = dots.filter(d => !d.apart);
  const at = (x, y, parent) => linked.find(d => Math.abs(d.x - x) < pitch / 100 && Math.abs(d.y - y) < pitch / 100 &&
    (!parent || d.dot.parentNode === parent));
  if (pixels) {
    for (const a of linked) {
      const e = at(a.x + pitch, a.y + pitch);
      if (!e || !at(a.x + pitch, a.y) || !at(a.x, a.y + pitch) || e.dot.parentNode !== a.dot.parentNode) continue;
      const cell = document.createElementNS('http://www.w3.org/2000/svg', 'rect');
      cell.setAttribute('x', a.px / scale); cell.setAttribute('y', a.py / scale);
      cell.setAttribute('width', (e.px + e.size - a.px) / scale); cell.setAttribute('height', (e.py + e.size - a.py) / scale);
      a.dot.parentNode.appendChild(cell);
    }
  }
  for (const a of linked) for (const b of linked) {
    if (a.dot.parentNode !== b.dot.parentNode || a.size !== b.size || b.y < a.y || (b.y === a.y && b.x <= a.x)) continue;
    if (Math.hypot(a.x - b.x, a.y - b.y) > pitch * Math.SQRT2 * 1.05) continue;
    if (pixels && Math.abs(a.x - b.x) > pitch / 2 && Math.abs(a.y - b.y) > pitch / 2 &&
        (at(a.x, b.y, a.dot.parentNode) || at(b.x, a.y, a.dot.parentNode))) continue;
    const dx = b.px - a.px, dy = b.py - a.py, steps = Math.max(Math.abs(dx), Math.abs(dy));
    // With data-fit, a step halfway between two pixels takes the one farther from the centre, as its
    // mirror image does.
    const along = (p, v) => {
      const lo = Math.floor(p + v);
      if (!mode || p + v - lo !== 0.5) return Math.round(p + v);
      return Math.abs(lo + a.size / 2 - centre) > Math.abs(lo + 1 + a.size / 2 - centre) ? lo : lo + 1;
    };
    for (let k = 1; k < steps; k++) {
      const step = document.createElementNS('http://www.w3.org/2000/svg', 'rect');
      step.setAttribute('x', along(a.px, k * dx / steps) / scale);
      step.setAttribute('y', along(a.py, k * dy / steps) / scale);
      step.setAttribute('width', a.size / scale); step.setAttribute('height', a.size / scale);
      a.dot.parentNode.appendChild(step);
    }
  }
}

// Runs in the page. Draws the fitted svg into a canvas of the frame's size. With data-fit="pixels" the
// frame has no partial pixels; an edge through a pixel's centre, which the renderer gives to one side
// only, is drawn again mirrored across, down and both, and the pixel keeps the colour beneath that
// edge, so mirrored shapes stay mirrored. With data-outline as well, every pixel next to a clear one,
// or on the canvas edge, takes the outline colour.
async function drawFrame(svg, size, fitted) {
  const draw = async flip => {
    const copy = svg.cloneNode(true);
    copy.setAttribute('width', size); copy.setAttribute('height', size);
    if (flip) {
      const [x0, y0, w, h] = (copy.getAttribute('viewBox') || '0 0 24 24').split(/[\s,]+/).map(Number);
      const g = document.createElementNS('http://www.w3.org/2000/svg', 'g');
      const across = flip.includes('x'), down = flip.includes('y');
      g.setAttribute('transform',
        `matrix(${across ? -1 : 1} 0 0 ${down ? -1 : 1} ${across ? 2 * x0 + w : 0} ${down ? 2 * y0 + h : 0})`);
      g.append(...[...copy.childNodes].filter(n => n.nodeName !== 'title'));
      copy.append(g);
    }
    const img = new Image();
    img.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(new XMLSerializer().serializeToString(copy));
    await img.decode();
    const c = document.createElement('canvas');
    c.width = c.height = size;
    const x = c.getContext('2d', { willReadFrequently: true });
    x.drawImage(img, 0, 0, size, size);
    return { c, x, p: x.getImageData(0, 0, size, size).data };
  };
  const { c, x } = await draw(null);
  if (fitted && svg.getAttribute('data-fit') === 'pixels') {
    const im = x.getImageData(0, 0, size, size), q = im.data;
    // Colours by paint order, so where the drawings differ the lowest one wins; clear is below all.
    const order = [...new Set([...svg.querySelectorAll('[fill]')].map(e => e.getAttribute('fill').toUpperCase()))];
    const rank = (a, k) => {
      if (a[k + 3] === 0) return -1;
      const r = order.indexOf('#' + [0, 1, 2].map(n => a[k + n].toString(16).padStart(2, '0')).join('').toUpperCase());
      return r < 0 ? order.length : r;
    };
    for (const flip of ['x', 'y', 'xy']) {
      const m = (await draw(flip)).p;
      for (let j = 0; j < size; j++) for (let i = 0; i < size; i++) {
        const fi = flip.includes('x') ? size - 1 - i : i, fj = flip.includes('y') ? size - 1 - j : j;
        const k = (j * size + i) * 4, f = (fj * size + fi) * 4;
        if (rank(m, f) < rank(q, k)) for (let n = 0; n < 4; n++) q[k + n] = m[f + n];
      }
    }
    const outline = svg.getAttribute('data-outline');
    if (outline) {
      const rgb = [1, 3, 5].map(k => parseInt(outline.slice(k, k + 2), 16));
      const clear = (i, j) => i < 0 || j < 0 || i >= size || j >= size || q[(j * size + i) * 4 + 3] === 0;
      const edge = [];
      for (let j = 0; j < size; j++) for (let i = 0; i < size; i++)
        if (q[(j * size + i) * 4 + 3] && (clear(i - 1, j) || clear(i + 1, j) || clear(i, j - 1) || clear(i, j + 1)))
          edge.push((j * size + i) * 4);
      for (const k of edge) { q[k] = rgb[0]; q[k + 1] = rgb[1]; q[k + 2] = rgb[2]; }
    }
    x.putImageData(im, 0, 0);
  }
  return { png: c.toDataURL('image/png').split(',')[1], rgba: Array.from(x.getImageData(0, 0, size, size).data) };
}

function dib(size, rgba) {
  // BITMAPINFOHEADER, bottom-up BGRA rows, then the 1-bit AND mask (set where fully clear).
  const stride = size * 4, maskStride = Math.ceil(size / 32) * 4;
  const buf = Buffer.alloc(40 + stride * size + maskStride * size);
  buf.writeUInt32LE(40, 0); buf.writeInt32LE(size, 4); buf.writeInt32LE(size * 2, 8);
  buf.writeUInt16LE(1, 12); buf.writeUInt16LE(32, 14); buf.writeUInt32LE(stride * size + maskStride * size, 20);
  let o = 40;
  for (let y = size - 1; y >= 0; y--) {
    for (let x = 0; x < size; x++) {
      const i = (y * size + x) * 4;
      buf[o++] = rgba[i + 2]; buf[o++] = rgba[i + 1]; buf[o++] = rgba[i]; buf[o++] = rgba[i + 3];
    }
  }
  for (let y = size - 1; y >= 0; y--) {
    for (let x = 0; x < size; x++) if (rgba[(y * size + x) * 4 + 3] === 0) buf[o + (x >> 3)] |= 0x80 >> (x & 7);
    o += maskStride;
  }
  return buf;
}

function ico(frames) {
  const entries = ICO_SIZES.map(size => ({ size, data: size >= 256 ? frames[size].png : dib(size, frames[size].rgba) }));
  const head = Buffer.alloc(6 + 16 * entries.length);
  head.writeUInt16LE(0, 0); head.writeUInt16LE(1, 2); head.writeUInt16LE(entries.length, 4);
  let offset = head.length;
  entries.forEach(({ size, data }, k) => {
    const e = 6 + 16 * k, d = size >= 256 ? 0 : size;
    head[e] = d; head[e + 1] = d; head.writeUInt16LE(1, e + 4); head.writeUInt16LE(32, e + 6);
    head.writeUInt32LE(data.length, e + 8); head.writeUInt32LE(offset, e + 12);
    offset += data.length;
  });
  return Buffer.concat([head, ...entries.map(e => e.data)]);
}

// One icon's frames: each size drawn from its SVG, up to SMALL px from the -small.svg beside it where
// there is one; the PNG and the straight RGBA pixels of each.
async function draw(page, dir, name, sizes) {
  const read = file => fs.readFileSync(path.join(dir, file), 'utf8');
  const full = read(name + '.svg');
  const small = fs.existsSync(path.join(dir, name + '-small.svg')) ? read(name + '-small.svg') : full;
  const shots = await page.evaluate(async ({ full, small, sizes, limit }) => {
    const shots = [];
    for (const size of sizes) {
      const svg = new DOMParser().parseFromString(size <= limit ? small : full, 'image/svg+xml').documentElement;
      chooseSize(svg, size);
      if (size <= limit) fitToGrid(svg, size);
      shots.push({ size, ...await drawFrame(svg, size, size <= limit) });
    }
    return shots;
  }, { full, small, sizes, limit: SMALL });
  const frames = {};
  for (const s of shots) frames[s.size] = { png: Buffer.from(s.png, 'base64'), rgba: s.rgba };
  return frames;
}

async function main() {
  const { chromium } = require(process.env.PLAYWRIGHT_MODULE || 'playwright');
  const browser = await chromium.launch(process.env.CHROMIUM_PATH ? { executablePath: process.env.CHROMIUM_PATH } : {});
  let count = 0;
  try {
    const page = await browser.newPage();
    await page.addScriptTag({ content: [chooseSize, fitToGrid, drawFrame].join('\n') });
    for (const dir of FOLDERS) {
      for (const file of fs.readdirSync(dir).filter(f => f.endsWith('.svg') && !f.endsWith('-small.svg')).sort()) {
        const name = file.slice(0, -4);
        fs.writeFileSync(path.join(dir, name + '.ico'), ico(await draw(page, path.join(dir, 'windows'), name, ICO_SIZES)));
        count++;
      }
    }
  } finally {
    await browser.close();
  }
  console.log(`Rendered ${count} icons.`);
}

module.exports = { ico, chooseSize, fitToGrid, drawFrame };
if (require.main === module) main();
