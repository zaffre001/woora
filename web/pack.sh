#!/bin/sh
# Builds the browser runtime alone, without the demo, into .build/woora-web.zip: what a release carries, for a web page that plays rigs. Needs what web/build.sh needs, and zip.
set -e
cd "$(dirname "$0")/.."; sh web/build.sh
out=.build/woora-web; rm -rf "$out" "$out.zip"; mkdir "$out"
cp -R .build/web-site/_framework .build/web-site/woora.js LICENSE "$out"; find "$out" \( -name '*.br' -o -name '*.gz' \) -delete   # web servers compress by themselves
cat > "$out/README.txt" <<'END'
woora in the browser: plays rigs of woora (https://github.com/zaffre001/woora) with WebAssembly and WebGL 2.

Put woora.js and the folder _framework next to each other on your web server, with rig.json and the output of `woora atlas rig.json`.
The page has to come from a web server: a browser opens neither modules nor WebAssembly from a file on the disk.

  <canvas id="hero" style="width: 400px; height: 500px"></canvas>
  <script type="module">
    import { load } from './woora.js'
    const figure = await load(document.getElementById('hero'), { rig: 'hero/rig.json', atlas: 'hero/atlas.json' })
    figure.play('idle')
  </script>

A server that leaves out folders whose names begin with _ (GitHub Pages does) needs an empty file named .nojekyll at its root.
Following a face and a voice is not in this build. The licence of the .NET runtime is in _framework.
END
(cd "$out" && zip -qr ../woora-web.zip .); echo "$out.zip"
