// Makes an animated WebP of a video or GIF, a fraction of the size of a GIF. GitHub plays it in a README.
// node docs/webp.js in.mp4 out.webp [--width 800] [--fps 10] [--speed 1] [--quality 70] [--crop w:h:x:y]
// Needs ffmpeg, for the frames, and Chrome, which encodes them (CHROME names it if it is not found). Nothing is downloaded.
const http = require('http'), fs = require('fs'), os = require('os'), path = require('path'), { spawn, execFileSync } = require('child_process')
const [src, out, ...rest] = process.argv.slice(2), o = { width: 0, fps: 12, speed: 1, quality: 70, crop: '' }
for (let i = 0; i < rest.length; i += 2) { const k = rest[i].slice(2); if (!(k in o) || rest[i + 1] === undefined) throw new Error('unknown option: ' + rest[i]); o[k] = k === 'crop' ? rest[i + 1] : +rest[i + 1] }
const chrome = process.env.CHROME || ['/Applications/Google Chrome.app/Contents/MacOS/Google Chrome', '/usr/bin/google-chrome', '/usr/bin/chromium'].find(fs.existsSync); if (!chrome) throw new Error('set CHROME to the path of Chrome')
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'webp-')), raw = path.join(tmp, 'frames')
const filter = [o.crop && 'crop=' + o.crop, `setpts=PTS/${o.speed}`, 'fps=' + o.fps, o.width && `scale=${o.width}:-2:flags=lanczos`].filter(Boolean).join()
execFileSync('ffmpeg', ['-v', 'error', '-y', '-i', src, '-vf', filter, '-frames:v', '1', path.join(tmp, 'one.png')])
const one = fs.readFileSync(path.join(tmp, 'one.png')), W = one.readUInt32BE(16), H = one.readUInt32BE(20)
execFileSync('ffmpeg', ['-v', 'error', '-y', '-i', src, '-vf', filter, '-f', 'rawvideo', '-pix_fmt', 'rgba', raw])
const all = fs.readFileSync(raw), size = W * H * 4, n = all.length / size, frames = []
for (let p = 0; p < all.length; p += 4) if (all[p] > 249 && all[p + 1] > 249 && all[p + 2] > 249) all[p] = all[p + 1] = all[p + 2] = 255 // a video makes white a little grey, which shows as a box on a white page

// Each picture holds only the box that changed since the one before, with the box of that one, whose faint traces would stay. One that changed nothing makes the one before last longer
let seen = null, last = null
for (let i = 0; i < n; i++) {
  const now = all.subarray(i * size, (i + 1) * size), ms = Math.round(1000 * (i + 1) / o.fps) - Math.round(1000 * i / o.fps); let x0 = W, y0 = H, x1 = -1, y1 = -1
  if (!seen) { seen = Buffer.from(now); x0 = y0 = 0; x1 = W - 1; y1 = H - 1 }
  else for (let y = 0, p = 0; y < H; y++) for (let x = 0; x < W; x++, p += 4)
    if (Math.abs(now[p] - seen[p]) > 5 || Math.abs(now[p + 1] - seen[p + 1]) > 5 || Math.abs(now[p + 2] - seen[p + 2]) > 5) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; y1 = y }
  if (x1 < 0) { frames[frames.length - 1].ms += ms; continue }
  const box = [x0, y0, x1, y1]; if (last) { x0 = Math.min(x0, last[0]); y0 = Math.min(y0, last[1]); x1 = Math.max(x1, last[2]); y1 = Math.max(y1, last[3]) } last = box
  x0 &= ~1; y0 &= ~1; const w = x1 - x0 + 1, h = y1 - y0 + 1, part = Buffer.alloc(w * h * 4) // a box starts at even pixels
  for (let y = 0; y < h; y++) { const a = ((y0 + y) * W + x0) * 4; now.copy(part, y * w * 4, a, a + w * 4); now.copy(seen, a, a, a + w * 4) }
  frames.push({ x: x0, y: y0, w, h, ms, part })
}

const page = `<script>(async () => { for (const [i, w, h] of ${JSON.stringify(frames.map((f, i) => [i, f.w, f.h]))}) {
  const c = Object.assign(document.createElement('canvas'), { width: w, height: h }); c.getContext('2d').putImageData(new ImageData(new Uint8ClampedArray(await (await fetch('/' + i)).arrayBuffer()), w, h), 0, 0)
  await fetch('/' + i, { method: 'POST', body: await new Promise(r => c.toBlob(r, 'image/webp', ${o.quality / 100})) }) } await fetch('/done', { method: 'POST' }) })()</script>`
const u24 = v => Buffer.from([v & 255, v >> 8 & 255, v >> 16 & 255]), chunk = (id, b) => { const head = Buffer.alloc(8); head.write(id, 'latin1'); head.writeUInt32LE(b.length, 4); return Buffer.concat([head, b, Buffer.alloc(b.length & 1)]) }
// the chunks of a still picture that hold its pixels
function pixels(b) { if (b.toString('latin1', 8, 12) !== 'WEBP') throw new Error('Chrome made no WebP'); const got = []; for (let p = 12; p + 8 <= b.length;) { const id = b.toString('latin1', p, p + 4), len = b.readUInt32LE(p + 4); if (['VP8 ', 'VP8L', 'ALPH'].includes(id)) got.push(chunk(id, b.subarray(p + 8, p + 8 + len))); p += 8 + len + (len & 1) } return Buffer.concat(got) }
let browser
const server = http.createServer((q, a) => {
  const i = +q.url.slice(1)
  if (q.method === 'GET') return q.url === '/' ? a.setHeader('content-type', 'text/html').end(page) : frames[i] ? a.end(frames[i].part) : a.writeHead(404).end()
  const got = []; q.on('data', d => got.push(d)).on('end', () => { a.end(); if (q.url !== '/done') { frames[i].webp = Buffer.concat(got); return }
    const body = [chunk('VP8X', Buffer.concat([Buffer.from([2, 0, 0, 0]), u24(W - 1), u24(H - 1)])), chunk('ANIM', Buffer.from([255, 255, 255, 255, 0, 0]))]
    for (const f of frames) body.push(chunk('ANMF', Buffer.concat([u24(f.x / 2), u24(f.y / 2), u24(f.w - 1), u24(f.h - 1), u24(f.ms), Buffer.from([2]), pixels(f.webp)])))
    fs.writeFileSync(out, chunk('RIFF', Buffer.concat([Buffer.from('WEBP'), ...body]))); console.log(`${out}: ${W}x${H}, ${frames.length} pictures, ${(fs.statSync(out).size / 1e6).toFixed(2)} MB`)
    server.close(); browser.on('exit', () => { fs.rmSync(tmp, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 }); process.exit() }); browser.kill() })
}).listen(0, '127.0.0.1', () => { browser = spawn(chrome, ['--headless=new', '--no-first-run', '--disable-gpu', '--user-data-dir=' + path.join(tmp, 'chrome'), `http://127.0.0.1:${server.address().port}/`], { stdio: 'ignore' }) })
setTimeout(() => { console.error('Chrome did not finish'); browser?.kill(); process.exit(1) }, 300000).unref()
