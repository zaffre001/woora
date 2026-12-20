"""See-through's parts on the canvas of the picture, back to front, for layers.py.

See-through splits a picture into parts, each a cut-out of a square frame: the picture padded to a square around its
centre and scaled to the model's resolution. Here they are scaled back to the picture's own pixels, put in drawing order
(the parts of an eye together, white, iris, lashes, in front of the face), the lashes are split into the upper lid and
the lower lashes, and where a part can be seen it takes the picture's own pixels, since See-through paints its parts anew.
"""
import cv2
import numpy as np

EYE = {"eyewhite": 0, "irides": 1, "eyelash": 2}  # back to front
LINES = {"eyelash", "eyebrow", "browl", "browr"}  # drawn lines: their own colour is cleaner than the picture's
ON_FACE = {"eyewhite", "irides", "eyelash", "eyebrow", "eyes", "eyel", "eyer", "browl", "browr", "nose", "mouth"}


def fill_holes(image, known):
    """image: HxWxC float. known: HxW, 1 where the image is right, 0 where it is to be made up, or between.
    Returns the image with what is unknown filled smoothly from what is known around it (a push-pull pyramid)."""
    image = np.asarray(image, np.float32)
    flat = image.ndim == 2
    colour = image[..., None] if flat else image
    weight = np.clip(np.asarray(known, np.float32), 0, 1)
    if not (weight > 0).any():
        return image.copy()
    levels = [(colour * weight[..., None], weight)]
    while max(levels[-1][1].shape) > 1:
        c, a = levels[-1]
        size = (max(1, (a.shape[1] + 1) // 2), max(1, (a.shape[0] + 1) // 2))
        c = cv2.resize(c, size, interpolation=cv2.INTER_AREA).reshape(size[1], size[0], -1)
        levels.append((c, cv2.resize(a, size, interpolation=cv2.INTER_AREA)))
    c, a = levels[-1]
    out = c / np.maximum(a, 1e-6)[..., None]
    for c, a in reversed(levels[:-1]):
        up = cv2.resize(out, (a.shape[1], a.shape[0]), interpolation=cv2.INTER_LINEAR).reshape(a.shape[0], a.shape[1], -1)
        out = c + up * (1 - a[..., None])  # c is colour times how much is known: the rest comes from the coarser level
    return out[..., 0] if flat else out


class Part:
    def __init__(self, tag, img, box, depth, role=None):
        self.tag, self.img, self.box, self.depth, self.role = tag, img, box, depth, role
        self.base = tag[:-2] if tag.endswith(("-r", "-l")) else tag


class Parts:
    """parts: back to front. w, h: the picture's size. The canvas is a square around it, and the picture lies at px, py."""

    def __init__(self, tag2pinfo, frame_size, image):
        image = np.asarray(image, np.float32)
        self.h, self.w = image.shape[:2]
        side = max(self.h, self.w)
        self.side, self.px, self.py = side, (side - self.w) // 2, (side - self.h) // 2
        k = side / float(frame_size[0])
        placed = {tag: self._place(info, k) for tag, info in tag2pinfo.items()}
        parts = []
        for tag, info in tag2pinfo.items():
            if placed[tag] is not None:
                white = placed.get("eyewhite" + tag[len("eyelash"):]) if tag.startswith("eyelash") else None
                parts += self._split(tag, *placed[tag], info.get("depth_median", 1.0), white)
        self.parts = self._over(self._order(parts), image)
        self._take_picture(image)

    def _place(self, info, k):
        """The part scaled to the canvas: an RGBA float crop and where it lies, or None if nothing of it is seen."""
        img = np.asarray(info["img"], np.float32) / 255
        if img.shape[-1] != 4 or not (img[..., 3] > 0.01).any():
            return None
        x0, y0, x1, y1 = info["xyxy"]
        box = [int(round(x0 * k)), int(round(y0 * k)), int(round(x1 * k)), int(round(y1 * k))]
        box[2], box[3] = max(box[2], box[0] + 1), max(box[3], box[1] + 1)
        a = img[..., 3:]
        # scaled with the colour times alpha, so that no dark rim comes in from the transparent pixels
        both = cv2.resize(np.dstack([img[..., :3] * a, a]), (box[2] - box[0], box[3] - box[1]),
                          interpolation=cv2.INTER_AREA if k < 1 else cv2.INTER_LINEAR).reshape(box[3] - box[1], box[2] - box[0], 4)
        alpha = np.clip(both[..., 3:], 0, 1)
        rgba = np.dstack([both[..., :3] / np.maximum(alpha, 1e-4), alpha]).astype(np.float32)
        # what lies outside the canvas is cut off
        cx0, cy0, cx1, cy1 = max(box[0], 0), max(box[1], 0), min(box[2], self.side), min(box[3], self.side)
        if cx0 >= cx1 or cy0 >= cy1:
            return None
        rgba = rgba[cy0 - box[1]:cy1 - box[1], cx0 - box[0]:cx1 - box[0]]
        return np.clip(rgba, 0, 1), (cx0, cy0, cx1, cy1)

    def _split(self, tag, img, box, depth, white):
        """An eye's lashes become the upper lid, which closes, and the lower lashes, which stay. They often touch, so
        they are told apart by where they lie on the eye's white: the lower lashes along its bottom edge."""
        if not tag.startswith("eyelash"):
            return [Part(tag, img, box, depth)]
        a = img[..., 3]
        rows = np.arange(a.shape[0], dtype=np.float32)[:, None]
        low = None
        if white is not None:
            wimg, wbox = white
            on = np.zeros(a.shape, bool)  # the white on the lashes' grid
            x0, y0, x1, y1 = max(box[0], wbox[0]), max(box[1], wbox[1]), min(box[2], wbox[2]), min(box[3], wbox[3])
            if x0 < x1 and y0 < y1:
                on[y0 - box[1]:y1 - box[1], x0 - box[0]:x1 - box[0]] = wimg[y0 - wbox[1]:y1 - wbox[1], x0 - wbox[0]:x1 - wbox[0], 3] > 0.3
            cols = np.nonzero(on.any(0))[0]
            if len(cols) >= 3:
                top = np.array([np.argmax(on[:, c]) for c in cols], np.float32)
                bottom = np.array([on.shape[0] - 1 - np.argmax(on[::-1, c]) for c in cols], np.float32)
                x = np.arange(a.shape[1])
                top, bottom = np.interp(x, cols, top), np.interp(x, cols, bottom)
                low = rows > (top + 0.6 * (bottom - top))[None, :]
        if low is None:  # no white to go by: the pieces below the largest one
            on = (a > 0.1).astype(np.uint8)
            n, lab, st, centres = cv2.connectedComponentsWithStats(on, connectivity=8)
            if n > 2:
                largest = 1 + st[1:, 4].argmax()
                low = np.isin(lab, [i for i in range(1, n) if centres[i][1] > st[largest][1] + st[largest][3]])
        if low is None or not (0.03 < (a * low).sum() / max(a.sum(), 1e-6) < 0.97):
            return [Part(tag, img, box, depth, "lid")]
        lid = np.dstack([img[..., :3], a * ~low]).astype(np.float32)
        lower = np.dstack([img[..., :3], a * low]).astype(np.float32)
        return [Part(tag, lower, box, depth), Part(tag, lid, box, depth, "lid")]

    @staticmethod
    def _order(parts):
        """Back to front by depth. The face's features stay in front of the face, and an eye's parts keep together."""
        face = min((p.depth for p in parts if p.base == "face"), default=None)
        depth = {}
        for p in parts:
            d = p.depth
            if face is not None and p.base in ON_FACE:
                d = min(d, face - 1e-3)
            depth[id(p)] = d
        eyes = {}
        for p in parts:
            if p.base in EYE:
                eyes.setdefault(p.tag[len(p.base):], []).append(p)
        for group in eyes.values():  # the whole eye at the depth of its nearest part
            nearest = min(depth[id(p)] for p in group)
            for p in group:
                depth[id(p)] = nearest
        rank = lambda p: (EYE.get(p.base, 0), p.role == "lid")
        return sorted(parts, key=lambda p: (-depth[id(p)], rank(p)))

    def _over(self, parts, image):
        """Lashes and glasses are often drawn over the fringe. Where the picture shows them on the hair in front of them,
        a copy of them goes in front of the hair, so the lid that closes takes them along."""
        hair = [p for p in parts if p.base in ("front hair", "hairf", "hair")]
        if not hair:
            return parts
        out = list(parts)
        for i, p in enumerate(parts):
            if not ((p.base == "eyelash" and p.role == "lid") or p.base == "eyewear"):
                continue
            ahead = [h for h in hair if parts.index(h) > i]
            if not ahead:
                continue
            x0, y0, x1, y1 = p.box
            h_alpha, h_rgb = np.zeros((y1 - y0, x1 - x0), np.float32), np.zeros((y1 - y0, x1 - x0, 3), np.float32)
            for h in ahead:  # See-through's own colour of the hair, which it paints without what lies on it
                hx0, hy0, hx1, hy1 = max(x0, h.box[0]), max(y0, h.box[1]), min(x1, h.box[2]), min(y1, h.box[3])
                if hx0 < hx1 and hy0 < hy1:
                    piece = h.img[hy0 - h.box[1]:hy1 - h.box[1], hx0 - h.box[0]:hx1 - h.box[0]]
                    at = np.s_[hy0 - y0:hy1 - y0, hx0 - x0:hx1 - x0]
                    h_rgb[at] = np.where(piece[..., 3:] > h_alpha[at][..., None], piece[..., :3], h_rgb[at])
                    h_alpha[at] = np.maximum(h_alpha[at], piece[..., 3])
            covered = (h_alpha > 0.5) & (p.img[..., 3] > 0.3)
            if covered.sum() < 4:
                continue
            picture = np.zeros((y1 - y0, x1 - x0, 3), np.float32)
            px0, py0 = max(x0, self.px), max(y0, self.py)
            px1, py1 = min(x1, self.px + self.w), min(y1, self.py + self.h)
            if px0 >= px1 or py0 >= py1:
                continue
            picture[py0 - y0:py1 - y0, px0 - x0:px1 - x0] = image[py0 - self.py:py1 - self.py, px0 - self.px:px1 - self.px, :3]
            like_it = np.abs(picture - p.img[..., :3]).max(-1)
            like_hair = np.abs(picture - h_rgb).max(-1)
            drawn = (covered & (like_it + 0.05 < like_hair)).astype(np.uint8)
            drawn = cv2.dilate(drawn, np.ones((3, 3), np.uint8)) & (p.img[..., 3] > 0.05)  # with its soft edge
            if drawn.sum() < max(6, 0.03 * (p.img[..., 3] > 0.3).sum()):
                continue
            copy = Part(p.tag, np.dstack([p.img[..., :3], p.img[..., 3] * drawn]).astype(np.float32), p.box,
                        min(h.depth for h in ahead) - 1e-3, p.role)
            out.insert(out.index(max(ahead, key=out.index)) + 1, copy)
        return out

    def _take_picture(self, image):
        """Where a part is seen, its colour becomes what the picture says it is. A pixel of the picture is the parts in
        front of it, then this part, then what lies behind it, each over the next: that is solved for this part's colour,
        with See-through's colours for what lies behind. Where little of the part shows, the answer is not trusted far.
        Lashes and brows keep See-through's colours: the picture's would put the light gaps between their strokes on them,
        which would then move with the lid."""
        picture = np.zeros((self.side, self.side, 3), np.float32)
        inside = np.zeros((self.side, self.side), np.float32)
        picture[self.py:self.py + self.h, self.px:self.px + self.w] = image[..., :3]
        inside[self.py:self.py + self.h, self.px:self.px + self.w] = 1
        flat, below = picture.copy(), []
        for p in self.parts:  # back to front: what lies behind each part
            x0, y0, x1, y1 = p.box
            below.append(flat[y0:y1, x0:x1].copy())
            a = p.img[..., 3:]
            flat[y0:y1, x0:x1] = flat[y0:y1, x0:x1] * (1 - a) + p.img[..., :3] * a
        cover = np.ones((self.side, self.side), np.float32)  # how much of a pixel the parts in front leave to be seen
        front = np.zeros((self.side, self.side, 3), np.float32)  # the colour they give it, times their alpha
        for p, under in zip(reversed(self.parts), reversed(below)):
            x0, y0, x1, y1 = p.box
            at = np.s_[y0:y1, x0:x1]
            a, c = p.img[..., 3], cover[at]
            shows = c * a * inside[at]
            rest = picture[at] - front[at] - (c * (1 - a))[..., None] * under - shows[..., None] * p.img[..., :3]
            trust = np.clip((shows - 0.3) / 0.3, 0, 1)[..., None] * (p.base not in LINES)
            rgb = np.clip(p.img[..., :3] + trust * rest / np.maximum(shows, 0.5)[..., None], 0, 1)
            p.img = np.dstack([rgb, a]).astype(np.float32)
            front[at] += (c * a)[..., None] * rgb
            cover[at] *= 1 - a

    def _canvas(self, p):
        """The part on the whole canvas: side x side x 4, float 0..1."""
        out = np.zeros((self.side, self.side, 4), np.float32)
        x0, y0, x1, y1 = p.box
        out[y0:y1, x0:x1] = p.img
        return out

    def _alpha_canvas(self, names):
        """The most alpha of the parts whose base or tag is one of these names, on the whole canvas."""
        out = np.zeros((self.side, self.side), np.float32)
        for p in self.parts:
            if p.base in names or p.tag in names:
                x0, y0, x1, y1 = p.box
                out[y0:y1, x0:x1] = np.maximum(out[y0:y1, x0:x1], p.img[..., 3])
        return out
