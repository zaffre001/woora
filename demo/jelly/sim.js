// Soft circles in a box. Only + - * / and square roots, which every browser rounds in the same way, in a fixed order with a fixed step: the same drops always end the same.
export const WIDTH = 900, HEIGHT = 900, TICK = 1 / 60
const PARTS = 4, H = TICK / PARTS, GRAVITY = 2600, STIFF = 33, DAMPING = 0.34, FRICTION = 0.5, UPRIGHT = 26, TIRED = 3.2, FASTEST = 2400, GROWTH = 0.035

export class Sim {
  bodies = []; tick = 0; made = 0
  /** Bodies of one kind that touch, as pairs in a fixed order. Filled anew by every step. */
  alike = []
  /** touch: what pushes on it now, as [direction x, y, depth as a share of r]. It grows to the radius r from the share `from` of it. */
  add(kind, x, y, r, { from = 1, vx = 0, vy = 0 } = {}) {
    const b = { id: this.made++, born: this.tick, kind, x, y, r: r * from, full: r, vx, vy, turn: 0, spin: 0, m: r * Math.sqrt(r), fx: 0, fy: 0, torque: 0, touch: [], wasX: x, wasY: y, wasTurn: 0 } // between flat and solid, so that a large one does not crush a small one
    this.bodies.push(b); return b
  }
  remove(b) { this.bodies.splice(this.bodies.indexOf(b), 1) }

  /** One sixtieth of a second. */
  step() { for (const b of this.bodies) { b.wasX = b.x; b.wasY = b.y; b.wasTurn = b.turn; if (b.r < b.full) b.r = Math.min(b.full, b.r + b.full * GROWTH) } for (let i = 0; i < PARTS; i++) { this.alike.length = 0; this.part() } this.tick++ }

  part() {
    const all = this.bodies
    for (const b of all) { b.fx = 0; b.fy = b.m * GRAVITY; b.torque = 0; b.touch.length = 0 }
    for (let i = 0; i < all.length; i++) {
      const a = all[i]
      if (a.y + a.r > HEIGHT) this.push(a, null, 0, -1, a.y + a.r - HEIGHT)
      if (a.x - a.r < 0) this.push(a, null, 1, 0, a.r - a.x)
      if (a.x + a.r > WIDTH) this.push(a, null, -1, 0, a.x + a.r - WIDTH)
      for (let k = i + 1; k < all.length; k++) {
        const b = all[k], dx = a.x - b.x, dy = a.y - b.y, far = a.r + b.r, d2 = dx * dx + dy * dy; if (d2 >= far * far) continue
        if (a.kind === b.kind) this.alike.push([a, b]); const d = Math.sqrt(d2); if (d > 1e-6) this.push(a, b, dx / d, dy / d, far - d); else this.push(a, b, 0, -1, far)
      }
    }
    for (const b of all) {
      b.vx += b.fx / b.m * H; b.vy += b.fy / b.m * H; const v2 = b.vx * b.vx + b.vy * b.vy; if (v2 > FASTEST * FASTEST) { const s = FASTEST / Math.sqrt(v2); b.vx *= s; b.vy *= s }
      b.spin += (b.torque / (0.5 * b.m * b.r * b.r) - UPRIGHT * b.turn - TIRED * b.spin) * H // like a roly-poly: the face comes back up
      b.x += b.vx * H; b.y += b.vy * H; b.turn += b.spin * H; if (b.turn > Math.PI) b.turn -= 2 * Math.PI; else if (b.turn < -Math.PI) b.turn += 2 * Math.PI
    }
  }

  /** a is pushed along (nx, ny), away from b or from a wall. The deeper, the stiffer, so that a pile does not crush what is under it. */
  push(a, b, nx, ny, deep) {
    const m = b ? a.m * b.m / (a.m + b.m) : a.m, r = b ? Math.min(a.r, b.r) : a.r, q = deep / (0.35 * r), vx = a.vx - (b ? b.vx : 0), vy = a.vy - (b ? b.vy : 0), vn = vx * nx + vy * ny
    const f = Math.max(0, m * STIFF * (STIFF * deep * (1 + 4 * q * q) - 2 * DAMPING * vn))
    const slide = -vx * ny + vy * nx - a.spin * a.r - (b ? b.spin * b.r : 0), most = FRICTION * f, t = Math.max(-most, Math.min(most, -0.07 * m * slide / H)) // along (-ny, nx)
    a.fx += f * nx - t * ny; a.fy += f * ny + t * nx; a.torque -= t * a.r; a.touch.push([nx, ny, deep / a.r])
    if (b) { b.fx -= f * nx - t * ny; b.fy -= f * ny + t * nx; b.torque -= t * b.r; b.touch.push([-nx, -ny, deep / b.r]) }
  }

  /** A number for everything that has happened: equal only if every bit is. */
  hash() { let h = 0x811c9dc5; const v = new DataView(new ArrayBuffer(8)); for (const b of this.bodies) for (const n of [b.x, b.y, b.vx, b.vy, b.turn, b.spin]) { v.setFloat64(0, n); for (let i = 0; i < 8; i++) h = Math.imul(h ^ v.getUint8(i), 0x01000193) >>> 0 } return h.toString(16).padStart(8, '0') }
}
