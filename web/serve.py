#!/usr/bin/env python3
"""Shows the built demo to every device in your network: python3 web/serve.py [--port 8443] [--only-here]

With --only-here it is http://localhost:8080, for this computer alone and with no certificate: OBS takes no page whose certificate nobody has signed.

Phones give the camera only to https pages, so this makes a certificate of its own in .build/cert. Browsers warn about it once, as nobody
has signed it. Only the files in .build/web-site are served, and only for reading. Stop it with Ctrl-C."""
import argparse, functools, http.server, os, pathlib, socket, ssl, subprocess, sys

root = pathlib.Path(__file__).resolve().parent.parent / '.build'; site = root / 'web-site'
args = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
args.add_argument('--port', type=int); args.add_argument('--only-here', action='store_true', help='not for other devices'); args = args.parse_args(); args.port = args.port or (8080 if args.only_here else 8443)
if not (site / 'woora.js').exists(): sys.exit('nothing to show yet: run web/build.sh first')


def address():
    """This computer in the network. No packet is sent: it only asks which way one would go."""
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as s:
        try: s.connect(('192.0.2.1', 9)); return s.getsockname()[0]
        except OSError: return '127.0.0.1'


def certificate(ip, name):
    folder = root / 'cert'; folder.mkdir(parents=True, exist_ok=True); cert, key, told = folder / 'cert.pem', folder / 'key.pem', folder / 'for.txt'
    names = f'DNS:localhost,DNS:{name},IP:127.0.0.1,IP:{ip}'
    if cert.exists() and key.exists() and told.exists() and told.read_text() == names \
            and subprocess.run(['openssl', 'x509', '-checkend', '86400', '-noout', '-in', cert], capture_output=True).returncode == 0: return cert, key
    old = os.umask(0o077)  # nobody else may read the key
    try:
        subprocess.run(['openssl', 'req', '-x509', '-newkey', 'rsa:2048', '-nodes', '-days', '365', '-subj', '/CN=woora demo', '-addext', f'subjectAltName={names}',
                        '-addext', 'extendedKeyUsage=serverAuth', '-keyout', key, '-out', cert], check=True, capture_output=True)
    finally: os.umask(old)
    told.write_text(names); return cert, key


class Handler(http.server.SimpleHTTPRequestHandler):
    timeout = 30; extensions_map = {**http.server.SimpleHTTPRequestHandler.extensions_map, '.wasm': 'application/wasm', '.js': 'text/javascript', '.mjs': 'text/javascript'}

    def do_GET(self):
        if self.path == '/': self.send_response(302); self.send_header('Location', '/demo/'); self.send_header('Content-Length', '0'); self.end_headers()
        else: super().do_GET()

    def end_headers(self): self.send_header('Cache-Control', 'no-cache'); super().end_headers()


class Server(http.server.ThreadingHTTPServer):
    def handle_error(self, request, client):  # a browser that turns the certificate down hangs up. That is no fault
        if not isinstance(sys.exc_info()[1], OSError): super().handle_error(request, client)


ip = '127.0.0.1' if args.only_here else address(); name = socket.gethostname().split('.')[0].lower() + '.local'
with Server(('127.0.0.1' if args.only_here else '0.0.0.0', args.port), functools.partial(Handler, directory=str(site))) as server:
    if not args.only_here:
        context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER); context.load_cert_chain(*certificate(ip, name))
        server.socket = context.wrap_socket(server.socket, server_side=True, do_handshake_on_connect=False)  # each connection shakes hands in its own thread
    page = 'demo/face.html' if (site / 'demo/face.html').exists() else 'demo/' # the face demo is there only after web/build.sh --vtuber
    print(f'this computer:  http{"" if args.only_here else "s"}://localhost:{args.port}/{page}', *([] if args.only_here else [f'other devices:  https://{ip}:{args.port}/{page}', f'           or:  https://{name}:{args.port}/{page}']), sep='\n', flush=True)
    try: server.serve_forever()
    except KeyboardInterrupt: pass
