#!/usr/bin/env python3
"""Draws poses in a browser with .build/woora-web (made by web/pack.sh) and compares the pixels with those of `woora view`: python3 web/test.py

Needs Chrome or Chromium. CHROME names the program if it is not found. It runs without a window, with a profile of its own that is thrown away."""
import concurrent.futures, functools, http.server, json, os, pathlib, shutil, subprocess, sys, tempfile, threading

repo = pathlib.Path(__file__).resolve().parent.parent; site = repo / '.build/woora-web'; made = repo / '.build/web-test'
POSES = [
    dict(name='rest', rig='examples/claude', t=0), dict(name='walk', rig='examples/claude', clip='walk', t=0.4), dict(name='speak', rig='examples/claude', clip='speak', t=0.6),
    dict(name='shy', rig='examples/claude', clip='shy', t=1), dict(name='danmu', rig='danmu', clip='idle', t=1.3), dict(name='turned', rig='danmu', t=0, set={'head.turn': 12, 'blink': 0.5}),
    dict(name='bear', rig='examples/bear', clip='flex', t=0.7), dict(name='party', rig='examples/bear', clip='flex', t=0.7, outfit='examples/bear/party'),
    dict(name='robot', rig='examples/robot', clip='pick', t=0.8), dict(name='snake', rig='examples/snake', clip='crawl', t=1.6),
    dict(name='closet', rig='examples/closet', clip='sway', t=0.7, wear={'bottom': 'jeans', 'top': 'shirt'}), dict(name='walker', rig='examples/walker', clip='step', t=0.5)]


def woora(*words): subprocess.run(['bash', repo / 'woora', *map(str, words)], check=True, stdout=subprocess.DEVNULL)


def chrome():
    names = [os.environ.get('CHROME'), 'google-chrome', 'google-chrome-stable', 'chromium', 'chromium-browser', '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome', '/Applications/Chromium.app/Contents/MacOS/Chromium']
    return next((found for n in names if n and (found := shutil.which(n))), None) or sys.exit('no Chrome found: install it, or set CHROME to the program')


class Handler(http.server.SimpleHTTPRequestHandler):
    extensions_map = {**http.server.SimpleHTTPRequestHandler.extensions_map, '.wasm': 'application/wasm', '.js': 'text/javascript'}
    def log_message(self, *_): pass
    def translate_path(self, path):  # the runtime as it is packed, and beside it what this test made
        if path == '/': return str(repo / 'web/test.html')
        return super().translate_path(path) if not path.startswith('/test/') else str(made / pathlib.PurePosixPath(super().translate_path(path)).relative_to(site / 'test'))
    def do_POST(self):
        said = json.loads(self.rfile.read(int(self.headers['Content-Length']))); self.send_response(204); self.end_headers(); print(said['line'], flush=True)
        if said['line'].startswith('FAIL'): self.server.failed = True
        if said['end']: self.server.done.set()


if not (site / 'woora.js').exists(): sys.exit('nothing to test yet: run web/pack.sh first')
program = chrome(); shutil.rmtree(made, ignore_errors=True); made.mkdir(parents=True)


def pack(source, file): (made / source).mkdir(parents=True, exist_ok=True); shutil.copy(repo / source / file, made / source); woora('atlas', repo / source / file, '-o', made / source)


def view(p):
    words = ['view', repo / p['rig'] / 'rig.json', '--t', p['t'], '-o', made / f"{p['name']}.png"]
    if 'clip' in p: words += ['--clip', p['clip']]
    if 'outfit' in p: words += ['--with', repo / p['outfit'] / 'outfit.json']
    for key in ('set', 'wear'):
        if key in p: words += ['--' + key, ','.join(f'{k}={v}' for k, v in p[key].items())]
    woora(*words)


woora('--help')  # builds it if a source has changed, before several run at once
with concurrent.futures.ThreadPoolExecutor(4) as pool:
    jobs = [pool.submit(pack, *w) for w in sorted({(p['rig'], 'rig.json') for p in POSES} | {(p['outfit'], 'outfit.json') for p in POSES if 'outfit' in p})] + [pool.submit(view, p) for p in POSES]
    for j in jobs: j.result()
(made / 'poses.json').write_text(json.dumps(POSES))

with http.server.ThreadingHTTPServer(('127.0.0.1', 0), functools.partial(Handler, directory=str(site))) as server, tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as profile:
    server.failed = False; server.done = threading.Event(); threading.Thread(target=server.serve_forever, daemon=True).start()
    browser = subprocess.Popen([program, '--headless=new', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--force-device-scale-factor=1', '--force-color-profile=srgb', '--no-first-run',
                                f'--user-data-dir={profile}', f'http://127.0.0.1:{server.server_address[1]}/'], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    ended = server.done.wait(180); browser.terminate(); browser.wait(20); server.shutdown()
if not ended: sys.exit('the page did not finish in 180 s')
sys.exit(1 if server.failed else 0)
