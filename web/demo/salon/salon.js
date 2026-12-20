// The rules: who comes in, what they ask for, and how well it was done. Nothing here draws.
export const DYES = { rose: '#f08aa5', sky: '#7db4ea', mint: '#86d1b0', violet: '#a98be0', cherry: '#c9404f', ink: '#57506a' }

// outer and inner: the layers that a dye colours together. over: what hides the inner hair. levels: heights in picture pixels
export const GUESTS = {
  danmu: { folder: '../cut/', crop: [170, 0, 940, 1060], outer: ['hair front', 'hair side R', 'hair side L'], inner: ['hair back'], over: ['face', 'neck', 'body', 'collar back', 'ribbon'], levels: { chin: 610, shoulder: 740, chest: 900 }, work: null, glad: 'sway', sad: 'shrug' },
  claude: { folder: '../claude/', crop: [530, 265, 640, 722], outer: ['hair front', 'ahoge'], inner: ['hair back'], over: ['face', 'neck', 'body', 'arm R', 'arm L', 'scarf', 'scarf loop'], levels: { chin: 605, shoulder: 680, chest: 800 }, work: 'idle', glad: 'hop', sad: 'look' }
}

/** The same seed always brings the same five guests. */
export function day(seed) {
  let d = seed >>> 0 || 1; const roll = n => { d ^= d << 13; d ^= d >>> 17; d ^= d << 5; return (d >>> 0) % n }, pick = list => list[roll(list.length)], dyes = Object.keys(DYES); for (let i = 0; i < 8; i++) roll(2)
  const two = () => { const a = pick(dyes); return [a, pick(dyes.filter(x => x !== a))] }, first = roll(2), who = i => ['danmu', 'claude'][(first + i) % 2], slant = () => pick([['chin', 'chest'], ['chest', 'chin'], ['chin', 'shoulder'], ['shoulder', 'chin']])
  const same = () => { const l = pick(['chin', 'shoulder', 'chest']); return [l, l] }, [o3, i3] = two(), [o5, i5] = two()
  return [{ cut: same() }, { cut: same(), outer: pick(dyes) }, { cut: null, outer: o3, inner: i3 }, { cut: slant(), outer: pick(dyes) }, { cut: pick([same, slant])(), outer: o5, inner: i5, curl: true }].map((o, i) => ({ who: who(i), outer: null, inner: null, curl: false, ...o }))
}

/** The height that a cut should have at x: a straight line from one edge of the picture to the other. */
export const wanted = (guest, cut, x) => { const [a, b] = cut.map(l => guest.levels[l]), [left, , w] = guest.crop; return a + (b - a) * (x - left) / w }

/** Where to look: the places across the picture where there was hair on the line, and well below it, before anything was cut. there(x, y): whether any hair is there. */
export const columns = (guest, cut, before, there) => before.filter(([x, y]) => { const w = wanted(guest, cut, x); return y > w + 45 && there(x, w) && there(x, w - 20) }).map(([x]) => x)

/** What each wish is worth, 0 to 1. reach: [x, y] of the hair now (NaN where there is none), at the columns. */
export function judge(guest, order, { reach = [], outer, inner, curls, cuts }) {
  const r = {}
  if (order.cut) { const off = reach.map(([x, y]) => Number.isNaN(y) ? 220 : Math.abs(y - wanted(guest, order.cut, x))).sort((a, b) => a - b), most = off.slice(0, Math.ceil(0.85 * off.length)) /* a few strands swing out of the way */, mean = most.reduce((a, b) => a + Math.max(0, Math.min(220, b) - 14), 0) / Math.max(1, most.length); r.cut = Math.max(0, 1 - mean / 110) }
  else r.keep = cuts === 0 ? 1 : 0
  if (order.outer) r.outer = outer === order.outer ? 1 : 0
  if (order.inner) r.inner = inner === order.inner ? 1 : 0
  if (order.curl) r.curl = curls > 0 ? 1 : 0
  const v = Object.values(r); return { parts: r, stars: Math.max(1, Math.floor(5 * v.reduce((a, b) => a + b, 0) / v.length + 0.25)) }
}
