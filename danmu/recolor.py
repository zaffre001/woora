# Makes the second outfit out of the first by changing its colours. Needs numpy, Pillow and scipy; run it again after editing a ramp.
# Every ramp goes from line art (brightness 0) to lit cloth (1). Because all of them start near black, the dark lines between
# two materials look the same whichever ramp they get, so the masks need not be exact and no coloured fringe is left.
import os
import numpy as np
from PIL import Image
from scipy import ndimage as nd

here = os.path.join(os.path.dirname(os.path.abspath(__file__)), "layers")
NAVY = [(0, 8, 8, 14), (.35, 15, 18, 36), (.70, 27, 36, 71), (.80, 34, 45, 85), (.96, 47, 61, 109), (1, 55, 71, 123)]
WINE = [(0, 10, 7, 10), (.12, 42, 9, 20), (.23, 84, 13, 32), (.35, 104, 18, 40), (.63, 150, 34, 56), (.80, 178, 66, 82), (1, 225, 150, 158)]
PEARL = [(0, 10, 10, 18), (.40, 96, 86, 96), (.70, 200, 190, 202), (1, 252, 246, 238)]
CHARCOAL = [(0, 12, 12, 16), (.28, 62, 60, 70), (.60, 118, 114, 126), (1, 200, 196, 206)]
# buttons of the blouse: centre and radii
BUTTONS = [(376, 66, 5, 5), (372, 205, 7, 6), (370, 261, 10, 6), (362, 314, 9, 8), (355, 442, 11, 11), (361, 574, 10, 8), (362, 639, 10, 6)]

def load(name):
    p = np.asarray(Image.open(os.path.join(here, name)).convert("RGBA")).astype(float)
    rgb = p[..., :3]; top = rgb.max(-1)
    return rgb, p[..., 3], rgb @ [.299, .587, .114] / 255, (top - rgb.min(-1)) / np.maximum(top, 1), top

def ramp(light, stops):
    s = np.array(stops, float); return np.stack([np.interp(light, s[:, 0], s[:, c]) for c in (1, 2, 3)], -1)

def soft(mask, grow):
    """Grow a mask over the line art around it, then soften its edge."""
    return nd.gaussian_filter(nd.binary_dilation(mask, iterations=grow).astype(float), .7)[..., None]

def big(mask, least):
    n, count = nd.label(mask); size = nd.sum(mask, n, range(1, count + 1)); return np.isin(n, 1 + np.flatnonzero(size >= least))

def save(name, rgb, alpha):
    Image.fromarray(np.clip(np.dstack([rgb, alpha]) + .5, 0, 255).astype(np.uint8)).save(os.path.join(here, name), optimize=True)

rgb, alpha, light, sat, top = load("body.png"); h, w = light.shape; y, x = np.mgrid[:h, :w]
blue = (top > 70) & (rgb[..., 2] > rgb[..., 0]); loose = blue & (sat > .28)  # the bow's pale edges are hardly bluer than the blouse's shadows, so grow into them
blue &= (sat > .42) & ~((x > 386) & (x < 397) & (y > 157) & (y < 189))         # a stray blue gap beside the knot reads better as blouse
bow = nd.binary_propagation(big(blue & (y < 600), 25), mask=loose); skirt = nd.binary_fill_holes(nd.binary_propagation(big(blue & (y > 630), 60), mask=loose))
out = ramp(light, NAVY)
for mask, stops in ((bow, WINE), (skirt, CHARCOAL)): m = soft(mask, 2); out = out * (1 - m) + ramp(light, stops) * m
for cx, cy, rx, ry in BUTTONS:
    inside = ((x - cx) / (rx + 1)) ** 2 + ((y - cy) / (ry + 1)) ** 2 < 1; n, _ = nd.label((light > .45) & inside)
    near = np.where(n > 0, (x - cx) ** 2 + (y - cy) ** 2, 1e9); m = soft(n == n.flat[near.argmin()], 1); out = out * (1 - m) + ramp(light, PEARL) * m
metal = big((sat > .25) & (rgb[..., 0] > rgb[..., 2] + 15) & (y > 630), 60); m = soft(metal, 1); out = out * (1 - m) + rgb * m  # the skirt's buttons stay as they are
save("body_navy.png", out, alpha)

rgb, alpha, light, sat, top = load("ribbon.png"); save("ribbon_wine.png", ramp(light, WINE), alpha)
rgb, alpha, light, sat, top = load("collar_back.png"); save("collar_back_navy.png", ramp(light, NAVY), alpha)
