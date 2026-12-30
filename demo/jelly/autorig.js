// Turns an SVG picture into a jelly: finds its eyes and the parts that stick out, and writes rig.json and atlas.json for it. No part is named by hand.
const SIZE = 384, SMALL = 96, CELL = 32           // px: the picture of the rig, the one that shapes are measured on, and its mesh
const NS = 'http://www.w3.org/2000/svg'

/** The shapes of an SVG from back to front. One path that draws several separate things, such as both eyes, is taken apart. */
function shapes(svg) {
  const out = []
  for (const e of svg.children) {
    if (['defs', 'title', 'desc', 'style', 'metadata'].includes(e.localName)) continue
    const parts = e.localName === 'path' ? e.getAttribute('d').split(/(?<=[zZ])\s*(?=M)/) : [e]; if (parts.length < 2) { out.push(e); continue }
    const each = parts.map(d => { const c = e.cloneNode(); c.setAttribute('d', d); return c }); svg.append(...each); const boxes = each.map(c => c.getBBox()); each.forEach(c => c.remove())
    const meet = boxes.some((a, i) => boxes.some((b, k) => k > i && a.x < b.x + b.width && b.x < a.x + a.width && a.y < b.y + b.height && b.y < a.y + a.height))
    out.push(...(meet ? [e] : each)) // a hole lies inside of what it is cut from
  }
  return out
}

/** Draws some of the shapes. */
async function paint(svg, some, size) {
  const s = svg.cloneNode(false); s.setAttribute('width', size); s.setAttribute('height', size); for (const d of svg.querySelectorAll(':scope > defs')) s.append(d.cloneNode(true)); s.append(...some.map(e => e.cloneNode(true)))
  const image = new Image(), url = URL.createObjectURL(new Blob([new XMLSerializer().serializeToString(s)], { type: 'image/svg+xml' })); image.src = url
  await image.decode(); const c = new OffscreenCanvas(size, size), x = c.getContext('2d', { willReadFrequently: true }); x.drawImage(image, 0, 0, size, size); URL.revokeObjectURL(url); return x
}
function measure(x, size) {
  const px = x.getImageData(0, 0, size, size).data, on = new Uint8Array(size * size); let n = 0, sx = 0, sy = 0, x0 = size, y0 = size, x1 = -1, y1 = -1
  for (let i = 0; i < on.length; i++) if (px[4 * i + 3] > 100) { const u = i % size, v = (i - u) / size; on[i] = 1; n++; sx += u + 0.5; sy += v + 0.5; x0 = Math.min(x0, u); x1 = Math.max(x1, u + 1); y0 = Math.min(y0, v); y1 = Math.max(y1, v + 1) }
  return { on, n, x: sx / n, y: sy / n, x0, y0, x1, y1, w: x1 - x0, h: y1 - y0 }
}
const brightness = e => { const m = /^#(..)(..)(..)$/.exec(e.getAttribute('fill') ?? '') ?? (e.getAttribute('fill') === 'black' ? [0, '0', '0', '0'] : null); return m ? (0.3 * parseInt(m[1], 16) + 0.59 * parseInt(m[2], 16) + 0.11 * parseInt(m[3], 16)) / 255 : 1 }

/** Two small dark shapes of one size at one height: the eyes. */
function findEyes(parts, all) {
  let best = null
  for (const a of parts) for (const b of parts) {
    if (a.out || b.out || a.m.x >= b.m.x || a.dark > 0.3 || b.dark > 0.3 || a.m.n > 0.03 * all.n || Math.abs(a.m.n - b.m.n) > 0.25 * Math.max(a.m.n, b.m.n) + 4) continue
    const far = (b.m.x - a.m.x) / all.w; if (Math.abs(a.m.y - b.m.y) > 0.04 * all.h || far < 0.06 || far > 0.6) continue
    if (!best || a.dark < best[0].dark) best = [a, b]
  }
  // the white, the iris and the glint lie over or under the same place
  return best?.map(eye => { const s = eye.m, g = parts.filter(p => !p.out && p.m.n < 0.06 * all.n && p.m.x0 <= s.x && p.m.x1 >= s.x && p.m.y0 <= s.y && p.m.y1 >= s.y || p.m.n > 0 && p.m.x0 >= s.x0 - 1 && p.m.x1 <= s.x1 + 1 && p.m.y0 >= s.y0 - 1 && p.m.y1 <= s.y1 + 1); return { parts: g, dark: eye.e.getAttribute('fill') } }) ?? []
}

/** Parts that stick out of the rest and are small: ears, a pompom, arms, the clapper of a bell. */
function findLoose(parts, all) {
  const loose = []
  for (const p of parts) {
    if (p.m.n === 0 || p.m.n > 0.12 * all.n) continue; let free = 0
    for (let i = 0; i < p.m.on.length; i++) if (p.m.on[i] && !parts.some(q => q !== p && q.m.on[i] && q.m.n > p.m.n)) free++
    if (free > 0.35 * p.m.n) { p.out = true; loose.push([p]) }
  }
  for (const p of parts) for (const g of loose) if (!p.out && p.m.n > 0 && p.m.n < g[0].m.n && p.at > g[0].at) { let on = 0; for (let i = 0; i < p.m.on.length; i++) on += p.m.on[i] & g[0].m.on[i]; if (on > 0.8 * p.m.n) { g.push(p); p.out = true; break } } // the band of a hat
  return loose
}

/** text: an SVG file. Gives { rig, atlas, pictures, centre, radius, reach }: the texts for the core, what goes on the page and where, the circle for the physics, and how far the picture reaches across and down, in radii.
 *  room is where the page, page px wide and high, is still free: hand the same one to every call. */
export async function autorig(text, { page = 2048, room = { x: 4, y: 4, row: 0 } } = {}) {
  const svg = new DOMParser().parseFromString(text, 'image/svg+xml').documentElement; if (svg.localName !== 'svg') throw new Error('this is not an SVG')
  const holder = document.createElementNS(NS, 'svg'); holder.style.cssText = 'position:absolute;width:0;height:0'; holder.append(document.importNode(svg, true)); document.body.append(holder); const live = holder.firstChild
  const parts = []; for (const e of shapes(live)) parts.push({ e, at: parts.length, dark: brightness(e), m: measure(await paint(live, [e], SMALL), SMALL) }); holder.remove()
  const all = measure(await paint(live, parts.map(p => p.e), SMALL), SMALL), loose = findLoose(parts, all), eyes = findEyes(parts, all), taken = new Set([...loose.flat(), ...eyes.flatMap(e => e.parts)])
  const body = parts.filter(p => !taken.has(p)), k = SIZE / SMALL; if (!body.length) throw new Error('nothing is left for the body')
  const core = measure(await paint(live, body.map(p => p.e), SMALL), SMALL), centre = [k * (core.x0 + core.x1) / 2, k * (core.y0 + core.y1) / 2], radius = k * (core.w + core.h) / 4

  const layers = [], images = {}, pictures = [], helpers = {}, half = 1.15 * SIZE / 2
  const add = (name, canvas, more) => { // cuts the empty edge off, and finds a place on the page
    const a = canvas.getImageData(0, 0, SIZE, SIZE).data; let x0 = SIZE, y0 = SIZE, x1 = 0, y1 = 0; for (let i = 3, n = 0; i < a.length; i += 4, n++) if (a[i] > 2) { const u = n % SIZE, v = (n - u) / SIZE; x0 = Math.min(x0, u); x1 = Math.max(x1, u + 1); y0 = Math.min(y0, v); y1 = Math.max(y1, v + 1) }
    const w = x1 - x0, h = y1 - y0, nx = Math.ceil((w + 2) / CELL), ny = Math.ceil((h + 2) / CELL), on = []
    for (let j = 0; j < ny; j++) for (let i = 0; i < nx; i++) { let any = false; for (let v = Math.max(0, Math.floor(j * (h + 2) / ny) - 2); v < Math.min(h, (j + 1) * (h + 2) / ny + 1) && !any; v++) for (let u = Math.max(0, Math.floor(i * (w + 2) / nx) - 2); u < Math.min(w, (i + 1) * (w + 2) / nx + 1); u++) if (a[4 * ((v + y0) * SIZE + u + x0) + 3] > 2) { any = true; break } on.push(any ? 1 : 0) }
    let cells = ''; for (let i = 0; i < on.length; i += 4) cells += ((on[i] << 3) | (on[i + 1] << 2) | (on[i + 2] << 1) | (on[i + 3] | 0)).toString(16)
    if (room.x + w + 4 > page) { room.x = 4; room.y += room.row + 4; room.row = 0 } const { x, y } = room; if (y + h + 4 > page) throw new Error('the page is full')
    images[name + '.png'] = { page: 0, at: [x, y], size: [w, h], grid: [nx, ny], cells }; pictures.push({ from: canvas.canvas, box: [x0, y0, w, h], at: [x, y] }); room.x += w + 4; room.row = Math.max(room.row, h)
    layers.push({ name, at: [x0, y0], mesh: CELL, ...more })
  }

  const hang = []
  for (const [i, g] of loose.entries()) {
    // it hangs from where it meets the rest
    const p = g[0].m; let n = 0, sx = 0, sy = 0; for (let j = 0; j < p.on.length; j++) if (p.on[j] && core.on[j]) { n++; sx += j % SMALL + 0.5; sy += Math.floor(j / SMALL) + 0.5 }
    const size = k * Math.max(p.w, p.h), name = `loose${i}`; helpers[name] = { parent: 'root', at: [Math.round(k * (n ? sx / n : p.x)), Math.round(k * (n ? sy / n : p.y))], spring: { freq: 3.6, damping: 0.16, max: Math.round(Math.max(4, 0.2 * size)), swing: 0.8 } }
    hang.push({ name, behind: body.some(b => b.at > g[0].at && b.m.on.some((v, j) => v && p.on[j])), canvas: await paint(live, g.map(q => q.e), SIZE) })
  }
  for (const h of hang) if (h.behind) add(h.name, h.canvas, { bind: h.name })
  add('body', await paint(live, body.map(p => p.e), SIZE), { bind: 'root' })
  for (const h of hang) if (!h.behind) add(h.name, h.canvas, { bind: h.name })
  const shut = {}, squint = {}
  for (const [i, eye] of eyes.entries()) {
    add(`eye${i}`, await paint(live, eye.parts.map(p => p.e), SIZE), { bind: 'root' }); shut[`eye${i}.scaleY`] = -0.9; squint[`eye${i}.alpha`] = -1; squint[`squint${i}.alpha`] = 1
    const m = eye.parts.map(p => p.m), cx = k * (Math.min(...m.map(b => b.x0)) + Math.max(...m.map(b => b.x1))) / 2, cy = k * (Math.min(...m.map(b => b.y0)) + Math.max(...m.map(b => b.y1))) / 2, s = Math.max(15, 0.4 * k * Math.max(...m.map(b => b.w))), way = i ? -1 : 1
    const c = new OffscreenCanvas(SIZE, SIZE).getContext('2d', { willReadFrequently: true }); c.strokeStyle = eye.dark; c.lineWidth = 0.42 * s; c.lineCap = c.lineJoin = 'round'; c.beginPath(); c.moveTo(cx - way * 0.8 * s, cy - 0.75 * s); c.lineTo(cx + way * 0.6 * s, cy); c.lineTo(cx - way * 0.8 * s, cy + 0.75 * s); c.stroke()
    add(`squint${i}`, c, { bind: 'root', hidden: true })
  }

  // The jelly: "press" dents the side that something pushes on, at once, so that it never sinks in. "squash" flattens the whole on a spring, and wobbles on. Handles are told as u, v from -1 to 1 around the middle.
  const box = [centre[0] - half, centre[1] - half, 2 * half, 2 * half].map(Math.round), names = layers.map(l => l.name)
  const grid = (n, f) => { const m = {}; for (let j = 0; j <= n; j++) for (let i = 0; i <= n; i++) { const [a, b] = f(2 * i / n - 1, 2 * j / n - 1); m[`${i},${j}`] = [+(half * a).toFixed(2), +(half * b).toFixed(2)] } return m }
  const dent = v => [0.24 * ((v + 1) / 2) ** 1.5, -0.36 * ((v + 1) / 2) ** 2] // at height v, pushed from v = 1: how much wider, and how far in
  const lattices = {
    squash: { by: ['wide', 'slant'], box, size: [2, 2], spring: { freq: 4.4, damping: 0.16 },
      keys: [-1, 1].flatMap(s => [{ at: [s, 0], move: grid(2, (u, v) => [0.42 * s * u, -0.42 * s * v]) }, { at: [0, s], move: grid(2, (u, v) => [0.42 * s * v, 0.42 * s * u]) }]) },
    press: { in: 'squash', by: ['pressX', 'pressY'], box, size: [4, 4], layers: names,
      keys: [-1, 1].flatMap(s => [{ at: [s, 0], move: grid(4, (u, v) => { const [w, d] = dent(-s * u); return [-s * d, w * v] }) }, { at: [0, s], move: grid(4, (u, v) => { const [w, d] = dent(-s * v); return [w * u, -s * d] }) }]) }
  }
  const one = { range: [-1, 1], drive: {} }, controls = { wide: one, slant: one, pressX: one, pressY: one }; if (eyes.length) { controls.blink = { range: [0, 1], drive: shut }; controls.squint = { range: [0, 1], drive: squint } }
  const rig = { woora: 1, canvas: [SIZE, SIZE], images: 'layers', bones: { root: { at: centre.map(Math.round) } }, ...(hang.length ? { helpers } : {}), layers, controls, lattices, clips: { still: { length: 1, tracks: {} } } }
  return { rig: JSON.stringify(rig), atlas: JSON.stringify({ wooraAtlas: 1, pages: [{ image: 'page', size: [page, page] }], images }), pictures, centre, radius, reach: [k * core.w / 2 / radius, k * core.h / 2 / radius], found: { eyes: eyes.length, loose: loose.length } }
}
