"""Writes a woora rig for a figure whose layers have the names of See-through's parts, or those of woora's examples.

Everything is measured on the layers' alpha, so a PSD that was painted over or had layers removed can be
rigged again. Lengths are in units of the face's height (fh), since illustrations show faces of 60 to 450 pixels.
The structure and the numbers follow danmu/rig.json, whose face is 430 px high.
"""
import heapq
import json
import math
import os
import re

import cv2
import numpy as np
from PIL import Image

# See-through's own names, for a PSD from its download button
ALIAS = {"back hair": "hair back", "hairb": "hair back", "front hair": "hair front", "hairf": "hair front", "hair": "hair front",
         "topwear": "body", "bottomwear": "bottom", "legwear": "legs", "footwear": "feet", "handwear": "arm", "ears": "ear",
         "earwear": "earring", "eyewear": "glasses", "irides": "iris", "eyebrow": "brow", "eyelash": "lash upper", "objects": "object"}
ON_HEAD = {"face", "nose", "mouth", "ear", "glasses", "eyewhite", "iris", "brow", "lash upper", "lash lower", "eye", "head"}
HAIR = {"hair front", "hair back"}


class Layer:
    def __init__(self, row, folder):
        self.row, self.name = row, row["name"]
        self.x, self.y = row["at"]
        m = re.fullmatch(r"(.*?)(?:[ _-]([rlRL]))?( over)?(?: \d+)?", self.name.strip().replace("_", " "))
        base = m.group(1).strip().lower()
        self.base, self.side, self.over = ALIAS.get(base, base), (m.group(2) or "").upper(), bool(m.group(3))
        image = Image.open(os.path.join(folder, row["image"])).convert("RGBA")
        self.alpha = np.asarray(image, np.float32)[..., 3] / 255
        self.h, self.w = self.alpha.shape
        self.cx, self.cy = self.x + self.w / 2, self.y + self.h / 2


class Figure:
    """Where the face, neck, waist and feet are, read off the layers."""

    def __init__(self, layers, width, height):
        self.layers, self.w, self.h = layers, width, height
        figure = self.mask({l.base for l in layers} - {"background", "table"})
        if not figure.any():
            raise ValueError("no layer shows a figure")
        self.box = box(figure)
        face = self.mask({"face"})
        self.has_face = face.sum() > 60
        if self.has_face:
            self.face = box(face)
        else:  # seen from behind, or no face layer: take the top of the figure
            hair = self.mask(HAIR)
            b = box(hair) if hair.any() else self.box
            side = min(b[2] - b[0], b[3] - b[1], 0.35 * (self.box[3] - self.box[1]))
            cx = (b[0] + b[2]) / 2
            self.face = (cx - side * 0.4, b[1] + side * 0.1, cx + side * 0.4, b[1] + side * 1.05)
        x0, y0, x1, y1 = self.face
        self.fw, self.fh = x1 - x0, max(y1 - y0, 12.0)
        self.k = self.fh / 430
        self.center = np.array([(x0 + x1) / 2, (y0 + y1) / 2])
        self.eyes = self._eyes()
        # the way up of the head: across the line between the eyes
        self.up = np.array([0.0, -1.0])
        if len(self.eyes) == 2:
            d = np.array([self.eyes[1]["cx"] - self.eyes[0]["cx"], self.eyes[1]["cy"] - self.eyes[0]["cy"]])
            if np.hypot(*d) > 0.2 * self.fh:
                a = float(np.clip(math.atan2(d[1], d[0]), -0.8, 0.8))
                self.up = np.array([math.sin(a), -math.cos(a)])
        chin = self.center - self.up * 0.46 * self.fh
        neck = self.mask({"neck"})
        down = float(np.clip((box(neck)[3] - chin[1]) if neck.any() else 0.3 * self.fh, 0.2 * self.fh, 0.5 * self.fh))
        self.head = self.center - self.up * 0.38 * self.fh
        if neck.any() and self.has_face:
            nb = box(neck)
            self.neck = np.array([np.clip((nb[0] + nb[2]) / 2, chin[0] - 0.4 * self.fh, chin[0] + 0.4 * self.fh), chin[1] + down])
        else:
            self.neck = chin - self.up * down
        self.bottom = min(self.box[3], float(height))
        self.waist = np.array([0.0, min(self.neck[1] + 1.5 * self.fh, self.neck[1] + 0.8 * max(self.bottom - self.neck[1], 1))])
        torso = self.mask({"body", "body back"})
        band = torso[int(max(self.neck[1], 0)):int(self.waist[1]) + 1] if torso.any() else torso
        self.waist[0] = np.where(band)[1].mean() if band.any() else self.neck[0]
        self.profile = self.has_face and len(self.eyes) < 2

    def seen(self, base):
        """Where the layers of this name are not covered by others."""
        last = max(i for i, l in enumerate(self.layers) if l.base == base)
        return ~self.mask({l.base for l in self.layers[last + 1:]} - {base}, 0.5, last + 1)

    def mask(self, bases, level=0.4, start=0):
        out = np.zeros((self.h, self.w), bool)
        for l in self.layers[start:]:
            if l.base in bases:
                x0, y0, x1, y1 = max(l.x, 0), max(l.y, 0), min(l.x + l.w, self.w), min(l.y + l.h, self.h)
                if x1 > x0 and y1 > y0:
                    out[y0:y1, x0:x1] |= l.alpha[y0 - l.y:y1 - l.y, x0 - l.x:x1 - l.x] > level
        return out

    def _eyes(self):
        """Upper and lower lid of each eye, as parabolas through the edge of the white. Left of the screen first."""
        opening = (self.mask({"eyewhite"}) | self.mask({"iris"})).astype(np.uint8)
        if not opening.any():
            return []
        near = max(3, int(0.05 * self.fh)) | 1
        n, lab, st, cen = cv2.connectedComponentsWithStats(cv2.dilate(opening, np.ones((near, near), np.uint8)), connectivity=8)
        ids = sorted(range(1, n), key=lambda i: -int((opening[lab == i]).sum()))
        biggest = int(opening[lab == ids[0]].sum())
        ids = sorted([i for i in ids[:2] if opening[lab == i].sum() > 0.15 * biggest], key=lambda i: cen[i][0])
        eyes = []
        for i in ids:
            m = (lab == i) & (opening > 0)
            cols = np.where(m.any(0))[0]
            top = np.argmax(m[:, cols], 0).astype(float)
            low = (m.shape[0] - 1 - np.argmax(m[::-1][:, cols], 0)).astype(float)
            xa, xb = float(cols.min()), float(cols.max())
            if xb - xa < 5 or np.median(low - top) < max(2.5, 0.025 * self.fh):
                continue  # shut, or too small to blink
            cx, hw = (xa + xb) / 2, (xb - xa) / 2
            u = (cols - cx) / hw
            keep = np.abs(u) < 0.92
            eyes.append({"cx": cx, "cy": float((top + low).mean() / 2), "hw": hw, "x0": xa, "x1": xb,
                         "top": np.polyfit(u[keep], top[keep], 2), "low": np.polyfit(u[keep], low[keep], 2),
                         "open": float(np.median(low - top))})
        return eyes


def inside(a, b):
    """How much of layer a lies within layer b."""
    x0, y0, x1, y1 = max(a.x, b.x), max(a.y, b.y), min(a.x + a.w, b.x + b.w), min(a.y + a.h, b.y + b.h)
    if x1 <= x0 or y1 <= y0:
        return 0.0
    both = (a.alpha[y0 - a.y:y1 - a.y, x0 - a.x:x1 - a.x] > 0.4) & (b.alpha[y0 - b.y:y1 - b.y, x0 - b.x:x1 - b.x] > 0.4)
    return both.sum() / max((a.alpha > 0.4).sum(), 1)


def box(mask):
    ys, xs = np.where(mask)
    return (float(np.percentile(xs, 0.5)), float(np.percentile(ys, 0.5)), float(np.percentile(xs, 99.5)), float(np.percentile(ys, 99.5)))


# ---- strands ---------------------------------------------------------------------------------------------

def strands(mask, is_root, shortest, width, most, seen=None):
    """Lines from where the hair is fixed to its tips, down the middle of each strand.

    mask: where there is hair. is_root(x, y): the part that does not swing. Distances are measured inside the
    hair, so braids, side tails and hair that blows sideways are followed whichever way they go.
    seen: where the hair is not covered. Lines end there first; hidden hair gets one only far from the others,
    since a piece that hangs on a distant line would fold."""
    ys, xs = np.where(mask)
    if len(xs) < 40:
        return []
    x0, y0 = xs.min(), ys.min()
    cell = max(3, int(math.ceil(max(xs.max() - x0, ys.max() - y0) / 110)))
    gw, gh = (xs.max() - x0) // cell + 1, (ys.max() - y0) // cell + 1
    count = np.zeros((gh, gw), np.int32)
    np.add.at(count, ((ys - y0) // cell, (xs - x0) // cell), 1)
    on = count > 0.45 * cell * cell
    gy, gx = np.mgrid[0:gh, 0:gw]
    px, py = x0 + (gx + 0.5) * cell, y0 + (gy + 0.5) * cell
    root = on & is_root(px, py)
    if not root.any():
        return []
    dist = np.full((gh, gw), np.inf)
    heap = [(0.0, int(j), int(i)) for j, i in zip(*np.where(root))]
    dist[root] = 0
    heapq.heapify(heap)
    steps = [(dj, di, math.hypot(dj, di) * cell) for dj in (-1, 0, 1) for di in (-1, 0, 1) if dj or di]
    back = {}
    while heap:
        d, j, i = heapq.heappop(heap)
        if d > dist[j, i]:
            continue
        for dj, di, s in steps:
            a, b = j + dj, i + di
            if 0 <= a < gh and 0 <= b < gw and on[a, b] and d + s < dist[a, b] - 1e-9:
                dist[a, b], back[a, b] = d + s, (j, i)
                heapq.heappush(heap, (d + s, a, b))
    free = on & np.isfinite(dist)
    tips = free
    if seen is not None:
        shown = np.zeros((gh, gw), np.int32)
        np.add.at(shown, ((ys - y0) // cell, (xs - x0) // cell), seen[ys, xs].astype(np.int32))
        tips = free & (shown > 0.5 * cell * cell)
    bare = np.full((gh, gw), np.inf)  # how far the nearest line is
    found = []
    while len(found) < most:
        left = np.where(tips & (bare > width), dist, -1)
        if left.max() < shortest:
            left = np.where(free & (bare > 1.8 * width), dist, -1)
        j, i = np.unravel_index(int(left.argmax()), left.shape)
        if left[j, i] < shortest:
            break
        line = [(j, i)]
        while line[-1] in back:
            line.append(back[line[-1]])
        line = np.array([(px[p], py[p]) for p in line[::-1]], float)
        middle = []
        for x, y in line:  # pull the shortest way into the middle of the strand
            d = np.hypot(px - x, py - y)
            here = free & (bare > width) & (d < width * 0.6) & (np.abs(dist - dist[int((y - y0) // cell), int((x - x0) // cell)]) < 1.5 * cell)
            middle.append((px[here].mean(), py[here].mean()) if here.any() else (x, y))
        line = smooth(np.array(middle))
        for x, y in line:
            bare = np.minimum(bare, np.hypot(px - x, py - y))
        if length(line) >= 0.8 * shortest:
            found.append(line)
    return found


def length(line):
    return float(np.hypot(*np.diff(line, axis=0).T).sum())


def smooth(line):
    if len(line) < 5:
        return line
    r = max(1, len(line) // 10)
    wide = np.pad(line, ((r, r), (0, 0)), mode="edge")
    return np.stack([np.convolve(wide[:, c], np.ones(2 * r + 1) / (2 * r + 1), "valid") for c in (0, 1)], 1)


def points(line, n):
    at = np.concatenate(([0], np.cumsum(np.hypot(*np.diff(line, axis=0).T))))
    t = np.linspace(0, at[-1], n)
    return [[int(round(np.interp(v, at, line[:, 0]))), int(round(np.interp(v, at, line[:, 1])))] for v in t]


# ---- the rig ---------------------------------------------------------------------------------------------

def xy(p):
    return [int(round(float(p[0]))), int(round(float(p[1])))]


def num(v, digits=2):
    v = round(float(v), digits)
    return int(v) if v == int(v) else v


def build(starter, folder, motion=1.0, wind=1.0, feel="auto"):
    """starter: the rig.json that `woora import` wrote. Returns the whole rig and what there is to say about it."""
    width, height = starter["canvas"]
    layers = [Layer(row, folder) for row in starter["layers"]]
    f = Figure(layers, width, height)
    fh, k, up = f.fh, f.k, f.up
    notes = []
    have = {l.base for l in layers}

    ground = [f.waist[0], f.bottom]
    if f.bottom < height - 2:  # the feet are in the picture: lean over them
        foot = f.mask({"feet"}) if "feet" in have else f.mask({"legs", "bottom", "body"})
        low = foot[int(max(f.bottom - 0.3 * fh, 0)):]
        if low.any():
            ground[0] = float(np.where(low)[1].mean())
    skull = f.center + up * 0.15 * fh
    bones = {
        "root": {"at": xy(ground), "tip": xy([ground[0], ground[1] - 0.5 * fh])},
        "hips": {"parent": "root", "at": xy([f.waist[0], max(f.waist[1], min(f.waist[1] + 0.4 * fh, f.bottom))]), "tip": xy(f.waist)},
        "chest": {"parent": "hips", "at": xy(f.waist), "tip": xy(f.neck)},
        "neck": {"parent": "chest", "at": xy(f.neck), "tip": xy(f.head)},
        "head": {"parent": "neck", "at": xy(f.head), "tip": xy(f.center + up * 0.75 * fh),
                 "volume": {"center": xy(f.center + up * 0.08 * fh), "radius": [num(0.72 * max(f.fw, 0.8 * fh), 0), num(0.84 * fh, 0), num(0.46 * fh, 0)]}},
    }
    if bones["hips"]["at"] == bones["hips"]["tip"]:
        bones["hips"]["at"][1] += max(4, int(0.1 * fh))
    if have & {"background", "table"}:
        bones["stage"] = {"at": [width // 2, height // 2]}

    # a hand at the cheek or a chin on a fist goes with the head, and the head then moves less
    touch = None
    if f.has_face:
        r = max(3, int(0.03 * fh)) | 1
        near = cv2.dilate((f.mask({"face"}) | f.mask({"glasses"})).astype(np.uint8), np.ones((r, r), np.uint8)) > 0
        both = near & f.mask({"arm"})
        if both.sum() > 0.012 * fh * fh:
            ys, xs = np.where(both)
            touch = [int(xs.mean()), int(ys.mean()), int(0.5 * fh), int(0.45 * fh)]
            notes.append("a hand touches the face, so the head moves only a little")
    calm = 0.35 if touch else 0.6 if f.profile else 1.0

    helpers, chains, groups, warps, controls = {}, {}, {}, {}, {}
    body = {"base": "hips", "limb": ["chest"], "fade": int(1.1 * fh)}
    bind, depth, mesh = {}, {}, {}

    # ---- hair: every layer of one sheet gets the same chains, so that cuts do not open
    side = np.array([-up[1], up[0]])

    def along(x, y):
        return ((x - f.center[0]) * up[0] + (y - f.center[1]) * up[1]) / fh

    def across(x, y):
        return ((x - f.center[0]) * side[0] + (y - f.center[1]) * side[1]) / fh

    def add(prefix, lines, parent, width_):
        names = []
        for line in sorted(lines, key=lambda q: q[0][0]):
            n = int(np.clip(round(length(line) / (0.3 * fh)), 2, 7))
            name = f"{prefix}{len(names) + 1}"
            chains[name] = {"parent": parent, "path": points(line, int(np.clip(n + 1, 3, 6))), "bones": n}
            names.append(name)
        return names

    front_lines, long_lines = [], []
    if "hair front" in have:
        root = lambda x, y: along(x, y) > 0.27
        for line in strands(f.mask({"hair front"}), root, 0.17 * fh, 0.2 * fh, 7, f.seen("hair front")):
            (long_lines if length(line) > 0.75 * fh else front_lines).append(line)
    bangs = add("bang", front_lines, "head", fh)
    locks = add("lock", long_lines, "head", fh)
    backs = []
    if "hair back" in have:
        root = lambda x, y: (across(x, y) / 0.62) ** 2 + ((along(x, y) - 0.1) / 0.66) ** 2 < 1
        lines = strands(f.mask({"hair back"}), root, 0.3 * fh, 0.34 * fh, 6, f.seen("hair back"))
        # short and upward it sits on the head; folded back on itself the line runs around a hole, not along a strand
        bun = lambda q: (length(q) < 0.9 * fh and (q[-1] - q[0]) @ up > 0.3 * length(q)) or np.hypot(*(q[-1] - q[0])) < 0.5 * length(q)
        backs = add("back", [q for q in lines if not bun(q)], "head", fh)
    words = "" if feel == "auto" else feel
    d_front, d_back = num(0.033 * fh, 1), {"offset": num(-0.024 * fh, 1), "dome": -0.3}
    if bangs:
        groups["bangs"] = {"chains": bangs, "feel": words or "short stiff"}
    if locks:
        groups["locks"] = {"chains": locks, "feel": words or "silky", "avoid": [xy(f.center) + [int(0.4 * f.fw), int(0.45 * fh)]]}
    # hair that the side of the picture cuts off stays almost where it is, or the cut would come into view
    wide = f.mask({"hair back"}).shape[1]
    cut = [n for n in backs if not 0.06 * wide < chains[n]["path"][-1][0] < 0.94 * wide]
    free = [n for n in backs if n not in cut]
    if cut:
        groups["cut"] = {"chains": cut, "feel": "calm", "swing": 0.2, "hang": 0.95, "wind": 1, "open": 0.1}
    if free:
        longest = max(length(np.array(chains[n]["path"], float)) for n in free)
        groups["back"] = {"chains": free, "feel": words or ("long silky" if longest > 1.6 * fh else "silky")}
    for n in bangs + locks:
        chains[n].update(depth=d_front, spring={"gravity": 6 if n in bangs else 16, "stretch": 0 if n in bangs else 0.15})
    for n in backs:
        chains[n].update(depth=d_back, spring={"gravity": 14, "stretch": 0.15})
    for l in layers:
        names, d = (bangs + locks, d_front) if l.base == "hair front" else (backs, d_back)
        if l.base in HAIR:
            bind[l.name] = {"base": "head", "chains": names, "fade": int((0.3 if l.base == "hair front" else 0.45) * fh)} if names else "head"
            depth[l.name], mesh[l.name] = d, num(max(5, 0.047 * fh), 0)

    # ---- cloth that hangs
    def hang(l, parent, start, n, prefix, feel_, **more):
        """Chains straight down a layer, n side by side, from `start` of its height."""
        ys, xs = np.where(l.alpha > 0.4)
        if len(xs) < 40:
            return False
        lines = []
        top, low = ys.min() + start * (ys.max() - ys.min()), ys.max()
        near = lambda y: xs[np.abs(ys - y) <= max(2, 0.03 * l.h)]
        rows = [y for y in np.linspace(top, low, 12) if len(near(y))]
        wide = max(rows[1:] or rows, key=lambda y: np.ptp(near(y)))  # below this the hem runs out on one side first
        for i in range(n):
            a, b = (np.percentile(near(y), 100 * (i + 0.5) / n) for y in (rows[0], wide))
            at = lambda y: a + (b - a) * (y - rows[0]) / max(wide - rows[0], 1)
            end = max([y for y in rows if np.abs(near(y) - at(y)).min() <= 0.03 * l.w] + [rows[0]])
            line = [(l.x + at(y), l.y + y) for y in np.linspace(rows[0], end, 4)]
            if length(np.array(line)) > 0.12 * fh:
                lines.append(np.array(line, float))
        names = add(prefix, lines, parent, fh)
        if not names:
            return False
        for c in names:
            chains[c]["spring"] = {"gravity": 14, "stretch": 0.15}
        groups[prefix] = {"chains": names, "feel": feel_, **more}
        bind[l.name] = {"base": parent, "chains": names, "fade": int(0.35 * fh)}
        mesh[l.name] = num(max(5, 0.05 * fh), 0)
        return True

    head_w = max(f.fw, 0.8 * fh)
    for l in layers:
        if l.base in ("background", "table"):
            bind[l.name] = "stage"
        elif l.base == "headwear":
            bind[l.name], depth[l.name] = "head", num(0.04 * fh, 1)
            if l.y + l.h > f.center[1] + 0.7 * fh:  # a veil or a hood that comes down past the chin
                if hang(l, "head", 0.45, 3, "veil", "cloth calm"):
                    bind[l.name]["fade"] = int(0.5 * fh)
        elif l.base == "bottom":
            bind[l.name] = body
            if l.h > 0.7 * fh and l.w > 0.7 * fh:
                hang(l, "hips", 0.35, 3, "hem", "cloth stiff", freq=1.6)
        elif l.base in ("headwear back", "hair loose"):  # single hairs, a veil or a hood behind the head, down to the shoulders
            at = f.center + up * 0.1 * fh
            bind[l.name] = {"base": "chest", "zones": {"head": xy(at) + [int(1.15 * head_w), int(1.05 * fh)]}}
            mesh[l.name] = num(max(5, 0.05 * fh), 0)
        elif l.base == "neckwear":
            bind[l.name] = body
            if l.h > 0.3 * fh and l.h > 0.8 * l.w and l.y > f.center[1]:
                if hang(l, "chest", 0.2, 1, "tie", "cloth stiff", freq=1.7):
                    bind[l.name]["fade"] = int(0.2 * fh)
        elif l.base == "tail":
            hip = lambda x, y, l=l: np.hypot(x - f.waist[0], y - f.waist[1]) < np.hypot(x - f.waist[0], y - f.waist[1]).min() + 0.15 * fh
            names = add("tail", strands(f.mask({"tail"}), hip, 0.3 * fh, 0.3 * fh, 1), "hips", fh)
            bind[l.name] = {"base": "hips", "chains": names, "fade": int(0.2 * fh)} if names else body
            for n in names:
                groups["tail"] = {"chains": names, "feel": "loose"}
        elif l.base == "earring":
            bind[l.name] = "head"
            n, lab, st, cen = cv2.connectedComponentsWithStats((l.alpha > 0.4).astype(np.uint8), connectivity=8)
            names = []
            for i in sorted(range(1, n), key=lambda i: cen[i][0]):
                w, h, area = st[i][2], st[i][3], st[i][4]
                if h > 0.1 * fh and h > 1.1 * w and area > 0.0012 * fh * fh and len(names) < 2:
                    c = f"earring{l.side}{len(names) + 1}"
                    x, y = l.x + cen[i][0], l.y + st[i][1]
                    chains[c] = {"parent": "head", "path": [xy([x, y]), xy([x, y + h / 2]), xy([x, y + h])], "bones": 1,
                                 "spring": {"freq": 2.2, "damping": 0.16, "hang": 0.9, "swing": 1, "wind": 5, "gravity": 8, "limit": num(600 * k + 60, 0)}}
                    names.append(c)
            if names:
                bind[l.name] = {"base": "head", "chains": names, "fade": max(3, int(0.04 * fh))}
        elif l.base == "neck":
            bind[l.name] = {"base": "chest", "zones": {"neck": xy([f.neck[0], f.head[1]]) + [int(0.95 * head_w), int(max(1.1 * (f.neck[1] - f.head[1]), 0.3 * fh))]}}
        elif l.base in ON_HEAD:
            bind[l.name] = "head"
        elif l.base not in HAIR:
            bind[l.name] = body
            mesh.setdefault(l.name, num(max(5, 0.05 * fh), 0))
        if l.base == "arm" and touch:
            bind[l.name] = {**body, "zones": {"head": touch}}
        if l.base == "nose":
            depth[l.name] = num(0.05 * fh, 1)
        elif l.base == "mouth":
            depth[l.name] = num(0.014 * fh, 1)
        elif l.base == "glasses":
            depth[l.name] = num(0.045 * fh, 1)

    # ---- eyes
    looks = []
    for i, e in enumerate(f.eyes):
        s = "R" if (len(f.eyes) == 2 and i == 0) or (len(f.eyes) == 1 and e["cx"] < f.center[0]) else "L"
        mine = lambda base: [l for l in layers if l.base == base and l.x < e["x1"] and l.x + l.w > e["x0"] and l.y < e["cy"] + fh * 0.2 and l.y + l.h > e["cy"] - fh * 0.2]
        whites, irises, lashes = mine("eyewhite"), mine("iris"), mine("lash upper")
        for l in irises:
            alone = l.w < 1.6 * (e["x1"] - e["x0"])
            if alone and f"iris{s}" not in bones:
                at = [l.cx, l.cy]
                bones[f"iris{s}"] = {"parent": "head", "at": xy(at)}
                looks.append(f"iris{s}")
            if alone:
                bind[l.name] = f"iris{s}"
            if whites and inside(l, whites[0]) > 0.6:
                l.row["clip"] = whites[0].name
        x = [l.x + c for l in lashes for c in np.where((l.alpha > 0.4).any(0))[0][[0, -1]]] if lashes else []
        xa, xb = min([e["x0"] - 2] + x), max([e["x1"] + 2] + x)
        u = np.linspace((xa - e["cx"]) / e["hw"], (xb - e["cx"]) / e["hw"], 9)
        flat = np.clip(u, -1, 1)
        top = np.polyval(e["top"], flat)
        low = np.maximum(np.polyval(e["low"], flat), top + 1)
        ends = np.clip((np.abs(u) - 0.8) / 0.5, 0, 1) * 0.6  # the corners come down less
        ends = ends * np.clip(1.5 - (low - top) / max(0.5 * e["open"], 1), 0, 1)  # but not the open side of an eye in profile
        shut = low + 0.1 * e["open"]
        to = shut * (1 - ends) + (top + 0.35 * (shut - top)) * ends
        hold = np.maximum(shut + 0.06 * e["open"], to + 1)
        cols = e["cx"] + u * e["hw"]
        line = lambda v: [[num(a, 1), num(b, 1)] for a, b in zip(cols, v)]
        squash = [l.name for l in whites + [l for l in irises if "clip" not in l.row]]
        if (lashes or squash) and (whites or irises):
            warps[f"lid{s}"] = {"from": line(top), "to": line(to), "hold": line(hold), "follow": [l.name for l in lashes], "squash": squash, "thin": 0.6}
        for l in whites + lashes + mine("lash lower"):
            mesh[l.name] = num(max(1.5, 0.014 * fh), 1)
        brow = [l for l in layers if l.base == "brow" and (l.side == s or (not l.side and len(f.eyes) == 1))]
        if brow and f"iris{s}" in bones:
            helpers[f"brow{s}"] = {"parent": "head", "at": xy([brow[0].cx, brow[0].cy]), "depth": num(0.023 * fh, 1),
                                   "react": [{"from": f"iris{s}.y", "to": "y", "keys": [[num(-7 * k), num(-8 * k)], [0, 0], [num(7 * k), num(3 * k)]]}]}
            for l in brow:
                bind[l.name] = f"brow{s}"
    if not f.eyes:
        notes.append("no open eye was found, so there is no blink")
    ys, xs = np.where(f.mask({"face"}))
    if not len(xs) or len(xs) < 0.5 * (np.ptp(ys) + 1) * (np.ptp(xs) + 1):
        notes.append("the face's parts are missing or in pieces: split the picture again with another seed in See-through")

    # ---- controls and the idle loop
    lids = {n: 1 for n in warps}
    if lids:
        controls["blink"] = {"range": [0, 1], "drive": {**lids, **{f"{h}.y": num(4 * k) for h in helpers if h.startswith("brow")}}}
    if looks:
        reach = [l for l in layers if l.base == "iris"]
        room = min([e["hw"] for e in f.eyes] + [1e9])
        controls["lookX"] = {"range": [-1, 1], "drive": {f"{n}.x": num(min(6 * k, 0.22 * room)) for n in looks}}
        controls["lookY"] = {"range": [-1, 1], "drive": {f"{n}.y": num(min(3.5 * k, 0.12 * room)) for n in looks}}
    chest_len = max(f.waist[1] - f.neck[1], 1.0)
    controls["breath"] = {"range": [0, 1], "drive": {"chest.sy": num(min(0.016 * fh / chest_len, 0.02), 4), "chest.sx": 0.004, "head.y": num(1.5 * k), "neck.rot": 0.25}}
    most = lambda v: num(max(v * calm, 2), 1)
    controls["headTurn"] = {"range": [-most(12), most(12)], "drive": {"head.turn": 1, "neck.rot": 0.06}}
    controls["headNod"] = {"range": [-most(8), most(8)], "drive": {"head.nod": 1}}
    controls["headTilt"] = {"range": [-most(7), most(7)], "drive": {"head.rot": 0.65, "neck.rot": 0.35}}

    m = motion * calm
    key = lambda pairs, by: [[t, num(v * by)] for t, v in pairs]
    lean = math.degrees(math.atan2(0.012 * fh, max(ground[1] - f.head[1], fh)))
    tracks = {
        "breath": {"keys": key([(0, 0), (1.5, 1), (1.85, 0.96), (3.5, 0.04), (4, 0), (5.6, 1), (5.95, 0.96), (7.5, 0.04)], min(motion, 1))},
        "headNod": {"wave": [[num(0.8 * m), 2, 0.55]], "keys": key([(1.2, 0.5), (2.7, -1.1), (4.7, -0.7), (6.2, 1.2)], m)},
        "headTurn": {"keys": key([(0.9, -2.6), (2.5, 4), (4.4, 4.5), (6.1, -2), (7.4, -3)], m), "noise": {"amp": num(0.5 * m), "cycles": [2, 5], "seed": 4}},
        "headTilt": {"keys": key([(1.1, 1.1), (2.9, -2.2), (4.6, -1.9), (6.5, 1.5)], m), "noise": {"amp": num(0.3 * m), "cycles": [2, 4], "seed": 9}},
        "root.rot": {"wave": [[num(lean * motion, 3), 1, 0.12]]},
        "chest.rot": {"wave": [[num(0.35 * m), 1, 0.1]]},
        "wind": {"base": num(0.15 * wind), "noise": {"amp": num(0.7 * wind), "cycles": [1, 4], "seed": 12}},
    }
    if looks:
        tracks["lookX"] = {"keys": [[0.8, -0.2], [1.1, 0.7], [2.4, 0.15], [4.3, 0.1], [4.6, -0.7], [6, -0.1]]}
        tracks["lookY"] = {"keys": [[0.8, 0], [1.1, -0.3], [2.4, 0.1], [4.6, 0.3], [6.2, 0]]}
    if lids:
        tracks["blink"] = {"pulse": {"at": [0.95, 4.45, 6.9], "shape": [[0, 0], [0.09, 1], [0.13, 1], [0.32, 0]]}}
    if motion == 0:
        tracks = {n: t for n, t in tracks.items() if n in ("blink", "lookX", "lookY", "wind")}
    if wind == 0 or not chains:
        tracks.pop("wind", None)

    rows = []
    for l in layers:
        row = {key_: v for key_, v in l.row.items() if key_ != "bind"}
        row["bind"] = bind[l.name]
        if l.name in depth:
            row["depth"] = depth[l.name]
        if l.name in mesh:
            row["mesh"] = mesh[l.name]
        rows.append(row)
    rig = {"woora": 1, "canvas": [width, height], "images": starter.get("images", "layers"),
           "notes": "Made by Woora Auto Rig in ComfyUI. R is the left side of the screen." + "".join(f" {n}." for n in notes),
           "bones": bones, "helpers": helpers, "chains": chains, "hair": groups, "layers": rows, "warps": warps, "controls": controls,
           "clips": {"idle": {"length": 8, "loop": True, "wind": {"travel": 0.8}, "tracks": tracks}}}
    return {n: v for n, v in rig.items() if v not in ({}, [])}, notes


def dump(rig):
    """JSON with one line for each bone, layer and track, as the examples of woora are written."""
    flat = lambda v: json.dumps(v, ensure_ascii=False)
    out = []
    for name, v in rig.items():
        if name == "clips":
            clips = []
            for c, clip in v.items():
                head = ", ".join(f"{flat(a)}: {flat(b)}" for a, b in clip.items() if a != "tracks")
                rows = ",\n".join(f"        {flat(a)}: {flat(b)}" for a, b in clip["tracks"].items())
                clips.append(f"    {flat(c)}: {{\n      {head},\n      \"tracks\": {{\n{rows}\n      }}\n    }}")
            out.append('  "clips": {\n' + ",\n".join(clips) + "\n  }")
        elif isinstance(v, dict):
            out.append(f"  {flat(name)}: {{\n" + ",\n".join(f"    {flat(a)}: {flat(b)}" for a, b in v.items()) + "\n  }")
        elif isinstance(v, list) and v and isinstance(v[0], dict):
            out.append(f"  {flat(name)}: [\n" + ",\n".join(f"    {flat(a)}" for a in v) + "\n  ]")
        else:
            out.append(f"  {flat(name)}: {flat(v)}")
    return "{\n" + ",\n".join(out) + "\n}\n"
