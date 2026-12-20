"""Turns See-through parts into named layers at the size of the picture, ready for a PSD.

parts.py puts the parts in order and on the picture's canvas. This file cleans up what See-through gets wrong.
"""
import cv2
import numpy as np

try:
    from . import figure
    from .parts import Parts, fill_holes
except ImportError:  # run outside ComfyUI
    import figure
    from parts import Parts, fill_holes

# See-through's tag -> the layer name woora's examples use. R is the left side of the screen.
NAMES = {"back hair": "hair back", "hairb": "hair back", "front hair": "hair front", "hairf": "hair front", "hair": "hair front",
         "topwear": "body", "bottomwear": "bottom", "legwear": "legs", "footwear": "feet", "handwear": "arm",
         "ears": "ear", "earwear": "earring", "eyewear": "glasses", "irides": "iris", "eyebrow": "brow", "objects": "object",
         "eyel": "eye L", "eyer": "eye R", "browl": "brow L", "browr": "brow R"}


def _name(part, seen, hair_depth):
    side = {"-r": " R", "-l": " L"}.get(part.tag[-2:], "")
    if part.base == "eyelash":
        name = ("lash upper" if part.role == "lid" else "lash lower") + side
    else:
        name = NAMES.get(part.base, part.base) + side
    if part.base in ("eyelash", "eyewear") and hair_depth is not None and part.depth < hair_depth and name in seen:
        name += " over"  # the copy that is drawn over the fringe
    return name


def build(parts, image, background=True, mask=None):
    """parts: See-through's output. image: HxWx3 float 0..1. mask: where the figure is, if it is known.
    Returns (name, x, y, HxWx4 uint8) back to front, and the picture they add up to."""
    mask = figure.mask(image) if mask is None else mask
    face = parts["tag2pinfo"].get("face")
    fh = (face["xyxy"][3] - face["xyxy"][1]) * max(image.shape[:2]) / parts["frame_size"][0] if face else 0
    rig = Parts(_trim_hair(_drop_haze(_drop_unseen(parts["tag2pinfo"], parts["frame_size"][0]), parts["frame_size"][0], image, mask), parts["frame_size"][0], image, mask), parts["frame_size"], image)
    h, w = rig.h, rig.w
    pad = max(8, round(0.03 * w))  # where the edge of the picture cuts a part, it goes on a little, so no gap opens
    hair = [p.depth for p in rig.parts if p.base in ("front hair", "hairf")]
    out, seen = [], {}
    rest = _rest(rig, image, mask, fh)
    stack = [(None, name, full) for name, full in rest]
    bodies = [p for p in rig.parts if p.base == "topwear"]
    for p in rig.parts:
        full = rig._canvas(p)[rig.py:rig.py + h, rig.px:rig.px + w]
        full = full * (full[..., 3:] > 0.02)
        n, lab, st, _ = cv2.connectedComponentsWithStats((full[..., 3] > 0).astype(np.uint8), connectivity=8)
        least = 0.004 if p.base in ("front hair", "back hair", "topwear") else 0.0005
        crumbs = st[:, 4] < max(8, least * (lab > 0).sum())  # specks would bend on their own, far from any bone
        full = full * ~(crumbs[lab] & (lab > 0))[..., None]
        if p.base in ("objects", "object"):  # a desk that runs through the picture stands still, what is held does not
            table = full * _desk(full[..., 3])[..., None]
            stack.append((None, "table", table))
            full = full - table
        if p.base in ("back hair", "hairb") and face:  # the end of long hair that lies on the floor stays there
            lying = full * _lying(full[..., 3], fh, (face["xyxy"][3] * max(h, w) / parts["frame_size"][0]) - (max(h, w) - h) / 2)[..., None]
            if lying.any():
                stack.append((None, "hair loose 2", lying))
                full = full - lying
        stack.append((p, None, full))
    stack, bits = _adopt(_tuck(stack, image, fh or 0.2 * h), image, mask, max(h, w) / 1216)
    hole = _hole(rig, [a[..., 3] for _, a in rest] + [bits])
    loose = _loose(rig, image, hole, max(h, w) / 1216).astype(np.float32)
    if (loose > 0).sum() > 30:
        soft = cv2.GaussianBlur(cv2.dilate(loose, np.ones((3, 3), np.uint8)), (0, 0), 0.6)
        stack.insert(0, (None, "hair loose", np.dstack([image, soft * (soft > 0.05)]).astype(np.float32)))
        hole = np.maximum(hole, cv2.dilate(loose, np.ones((5, 5), np.uint8)).astype(np.uint8))
    if background:
        out.append(("background", 0, 0, _bytes(np.dstack([_fill(image, hole), np.ones((h, w), np.float32)]))))
    flat = out[0][3][..., :3].astype(np.float32) / 255 if background else np.ones((h, w, 3), np.float32)

    def put(name, full):
        full = np.pad(full, ((pad, pad), (pad, pad), (0, 0)), mode="edge")
        ys, xs = np.where(full[..., 3] > 0.004)
        x0, y0, x1, y1 = xs.min(), ys.min(), xs.max() + 1, ys.max() + 1
        out.append((name, int(x0) - pad, int(y0) - pad, _bytes(_bleed(full[y0:y1, x0:x1]))))

    stack = _unlike(flat, [s for s in stack if (s[2][..., 3] > 0.2).sum() >= 12], image)
    stack = _match_hidden_hair(_repaint(flat, _peel(flat, _clear(flat, stack, image, fh or 0.2 * h), image, fh or 0.2 * h), image, fh or 0.2 * h), fh or 0.2 * h)
    for p, name, full in stack:
        flat = flat * (1 - full[..., 3:]) + full[..., :3] * full[..., 3:]
        if p is not None:
            name = _name(p, seen, min(hair) if hair else None)
            if p.base == "topwear" and len(bodies) > 1 and p is not bodies[-1]:
                name = "body back"  # the collar behind the neck
            seen[name] = seen.get(name, 0) + 1
            if seen[name] > 1:
                name = f"{name} {seen[name]}"
        put(name, full)
    return out, np.clip(flat, 0, 1)


SMALL = {"eyewhite", "irides", "eyelash", "eyebrow", "browl", "browr", "nose", "mouth"}


def _tops(stack):
    """For every pixel the topmost layer, or -1, and whether another one lies below it."""
    top = np.full(stack[0][2].shape[:2], -1)
    below = np.zeros(top.shape, bool)
    for i, (_, _, full) in enumerate(stack):
        on = full[..., 3] > 0.5
        below |= on & (top >= 0)
        top[on] = i
    return top, below


def _tuck(stack, image, fh):
    """See-through cuts a leg along the hem in front of it, so a slit opens as soon as one of them moves. Each layer
    goes on a little behind the layer that cuts it, where there is nothing else."""
    if not stack:
        return stack
    top, below = _tops(stack)
    reach = max(10 * max(top.shape) / 1216, 0.06 * fh)
    near, whose = np.full(top.shape, reach, np.float32), np.full(top.shape, -1)
    for i, (p, _, _) in enumerate(stack):
        own = top == i
        if (p is None or p.base not in SMALL) and own.any():
            far = cv2.distanceTransform((~own).astype(np.uint8), cv2.DIST_L2, 5)
            closer = (far < near) & (top > i) & ~below
            near[closer], whose[closer] = far[closer], i
    out = []
    for i, (p, name, full) in enumerate(stack):
        more = whose == i
        if more.sum() > 20:
            sure = cv2.erode((top == i).astype(np.uint8), np.ones((3, 3), np.uint8))
            if sure.any():
                colour = np.clip(fill_holes(image, sure.astype(np.float32)), 0, 1)
                soft = np.maximum(full[..., 3], cv2.GaussianBlur((more | (top == i)).astype(np.float32), (0, 0), 0.8) * more)
                full = np.dstack([np.where(more[..., None], colour, full[..., :3]), soft]).astype(np.float32)
        out.append((p, name, full))
    return out


def _adopt(stack, image, mask, k):
    """Small pieces of the figure that are in no part, such as a bow or the rim of a veil, join the part they touch.
    Returns the stack and where those pieces are."""
    bits = np.zeros(image.shape[:2], np.float32)
    if mask is None or not stack:
        return stack, bits
    disc = lambda r: cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * max(1, round(r)) + 1,) * 2)
    top, _ = _tops(stack)
    bare = ((mask > 0.5) & (top < 0)).astype(np.uint8)
    deep = bare & cv2.erode((mask > 0.5).astype(np.uint8), disc(5 * k))  # pinholes inside the figure count too
    bare &= cv2.dilate(cv2.morphologyEx(bare, cv2.MORPH_OPEN, disc(2 * k)), disc(3 * k)) | deep
    n, lab, st, _ = cv2.connectedComponentsWithStats(bare, connectivity=8)
    joins = {}
    for i in range(1, n):
        x, y, w, h, area = st[i]
        if area > 30 * k * k or deep[lab == i].any():
            at = np.s_[max(0, y - 4):y + h + 4, max(0, x - 4):x + w + 4]
            piece = (lab[at] == i).astype(np.uint8)
            around = top[at][(cv2.dilate(piece, np.ones((7, 7), np.uint8)) > 0) & (top[at] >= 0)]
            around = around[[stack[j][0] is None or stack[j][0].base not in SMALL for j in around]] if len(around) else around
            if len(around):
                joins.setdefault(int(np.bincount(around).argmax()), np.zeros_like(bare))[at] |= piece
    stack = list(stack)
    for i, own in joins.items():
        p, name, full = stack[i]
        seam = cv2.dilate(own, np.ones((5, 5), np.uint8)) * (full[..., 3] > 0.02)  # up to the part, without a gap
        alpha = np.maximum(full[..., 3], np.maximum(cv2.GaussianBlur(own.astype(np.float32), (0, 0), 0.8) * own, (seam > 0) * 1.0))
        take = ((own > 0) | ((seam > 0) & (top <= i)))[..., None]
        stack[i] = (p, name, np.dstack([np.where(take, image, full[..., :3]), alpha]).astype(np.float32))
        bits = np.maximum(bits, own)
    return stack, bits


def _desk(alpha):
    h, w = alpha.shape
    n, lab, st, _ = cv2.connectedComponentsWithStats((alpha > 0.02).astype(np.uint8), connectivity=8)
    edges = lambda x, y, dx, dy: sum((bool(x < 4), bool(x + dx > w - 4), bool(y + dy > h - 4)))
    wide = [i for i in range(1, n) if st[i][2] > 0.6 * w and edges(*st[i][:4]) > 1]
    return np.isin(lab, wide).astype(np.float32)


def _lying(alpha, fh, chin):
    """A piece of the back hair far below the face, apart from the rest and cut off by the side of the picture."""
    on = cv2.dilate((alpha > 0.1).astype(np.uint8), np.ones((9, 9), np.uint8))
    n, lab, st, _ = cv2.connectedComponentsWithStats(on, connectivity=8)
    if n < 3:
        return np.zeros_like(alpha)
    most = 1 + st[1:, 4].argmax()
    far = cv2.distanceTransform((lab != most).astype(np.uint8), cv2.DIST_L2, 5)
    out = [i for i in range(1, n) if i != most and st[i][1] > chin + 1.5 * fh and far[lab == i].min() > 0.5 * fh
           and (st[i][0] < 4 or st[i][0] + st[i][2] > alpha.shape[1] - 4)]
    return np.isin(lab, out).astype(np.float32)


def _unlike(ground, stack, image):
    """See-through sometimes invents a small part, such as a second eye in a profile. Leaves out each eye, brow,
    nose or mouth without which the layers come closer to the picture."""
    groups = {}
    for i, (p, _, _) in enumerate(stack):
        if p is not None and p.base in ("eyewhite", "irides", "eyelash", "eyebrow", "nose", "mouth", "browl", "browr"):
            groups.setdefault("eye" + p.tag[-2:] if p.base in ("eyewhite", "irides", "eyelash") else p.tag, []).append(i)

    def error(left, at):
        flat = ground[at]
        for i, (_, _, full) in enumerate(stack):
            if i not in left:
                flat = flat * (1 - full[at][..., 3:]) + full[at][..., :3] * full[at][..., 3:]
        return np.abs(flat - image[at]).sum()

    def off(ids, at):
        """How far the group is from the picture where nothing covers it."""
        own = np.max([stack[i][2][at][..., 3] for i in ids], 0)
        over = np.max([stack[i][2][at][..., 3] for i in range(max(ids) + 1, len(stack)) if i not in ids] + [np.zeros_like(own)], 0)
        flat = ground[at]
        for i in ids:
            flat = flat * (1 - stack[i][2][at][..., 3:]) + stack[i][2][at][..., :3] * stack[i][2][at][..., 3:]
        bare = (own > 0.6) & (over < 0.2)
        return np.abs(flat - image[at]).max(-1)[bare].mean() if bare.sum() > 12 else 0

    gone = set()
    for ids in groups.values():
        ys, xs = np.where(np.max([stack[i][2][..., 3] for i in ids], 0) > 0.1)
        if len(xs):
            at = np.s_[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
            white = [i for i in ids if stack[i][0].base == "eyewhite"]  # an eye drawn where the picture has a patch
            if error(gone | set(ids), at) < 0.97 * error(gone, at) or off(white or ids, at) > (0.22 if white else 0.35):
                gone |= set(ids)
    whites = [s[2][..., 3] for i, s in enumerate(stack) if s[0] is not None and s[0].base == "eyewhite" and i not in gone]
    for i, (p, _, full) in enumerate(stack):  # an iris without a white is one that See-through saw through a patch
        if whites and p is not None and p.base == "irides":
            own = full[..., 3] > 0.5
            if (own & (np.max(whites, 0) > 0.5)).sum() < 0.2 * own.sum() and off([i], np.s_[:, :]) > 0.15:
                gone.add(i)
    return [s for i, s in enumerate(stack) if i not in gone]


def _match_hidden_hair(stack, fh):
    """Hidden back hair has a made-up colour. Close to hair that shows, it takes the colour of that hair, since a turn
    of the head brings it out."""
    for i, (p, name, full) in enumerate(stack):
        if p is None or p.base not in ("back hair", "hairb"):
            continue
        over = np.max([s[2][..., 3] for s in stack[i + 1:]] + [np.zeros_like(full[..., 3])], 0)
        shown = ((full[..., 3] > 0.9) & (over < 0.05)).astype(np.uint8)
        shown = cv2.erode(shown, np.ones((3, 3), np.uint8))
        if shown.sum() < 0.02 * fh * fh:
            continue
        like = np.clip(fill_holes(full[..., :3], shown.astype(np.float32)), 0, 1)
        far = cv2.distanceTransform(1 - shown, cv2.DIST_L2, 5) / fh
        off = np.abs(cv2.GaussianBlur(full[..., :3], (0, 0), 1.5) - like).max(-1)
        m = np.clip((0.3 - far) / 0.15, 0, 1) * np.clip((off - 0.05) / 0.1, 0, 1) * (over > 0.5)
        m = cv2.GaussianBlur(m, (0, 0), 1.5)[..., None] * (shown == 0)[..., None]
        stack[i] = (p, name, np.dstack([full[..., :3] * (1 - m) + like * m, full[..., 3:]]).astype(np.float32))
    return stack


def _clear(ground, stack, image, fh):
    """A thin cloud that See-through left in a part, such as a stain of the hood on the face, goes where the layers come
    closer to the picture without it. A veil or the glass of a lens stays."""
    def flat(layers):
        out = ground
        for _, _, full in layers:
            out = out * (1 - full[..., 3:]) + full[..., :3] * full[..., 3:]
        return np.abs(out - image).max(-1)

    disc = lambda r: cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * max(1, round(r)) + 1,) * 2)
    stack = list(stack)
    for i, (p, name, full) in enumerate(stack):
        if p is None or p.base in SMALL:
            continue
        thin = ((full[..., 3] > 0.02) & (cv2.dilate((full[..., 3] > 0.75).astype(np.uint8), disc(3)) == 0)).astype(np.uint8)
        wide = cv2.morphologyEx(thin, cv2.MORPH_OPEN, disc(max(3, 0.02 * fh)))
        if wide.sum() < 0.005 * fh * fh:
            continue
        thin &= cv2.dilate(wide, disc(max(4, 0.04 * fh)))
        less = np.dstack([full[..., :3], full[..., 3] * (1 - thin)]).astype(np.float32)
        before, after = flat(stack), flat(stack[:i] + [(p, name, less)] + stack[i + 1:])
        n, lab = cv2.connectedComponents(thin, connectivity=8)
        size = np.maximum(np.bincount(lab.ravel(), minlength=n), 1)
        better = np.bincount(lab.ravel(), (before - after).ravel(), n) / size > 0.004
        better[0] = False
        if better.any():
            stack[i] = (p, name, np.dstack([full[..., :3], full[..., 3] * ~better[lab]]).astype(np.float32))
    return stack


def _peel(ground, stack, image, fh):
    """Where the topmost layer is wrong and what lies below it is right, such as hair drawn over a gun, it is cut away."""
    stack = list(stack)
    for _ in range(2):
        flat, under, top = ground, ground, np.full(image.shape[:2], -1)
        for i, (_, _, full) in enumerate(stack):
            on = full[..., 3] > 0.3
            under = np.where(on[..., None], flat, under)
            flat = flat * (1 - full[..., 3:]) + full[..., :3] * full[..., 3:]
            top[on] = i
        far = lambda a: cv2.GaussianBlur(np.abs(a - image).max(-1), (0, 0), 1.0)
        wrong = ((far(flat) > 0.1) & (far(under) < 0.06)).astype(np.uint8)
        wrong = cv2.morphologyEx(wrong, cv2.MORPH_OPEN, np.ones((3, 3), np.uint8))
        for i, (p, name, full) in enumerate(stack):
            own = wrong * (top == i)
            if own.sum() > max(20, 0.002 * fh * fh) and not (p is not None and p.base in SMALL):
                # also under the layer next to it, or a rim of the wrong part comes out when that one moves
                low = np.max([s[2][..., 3] for s in stack[:i]] + [np.zeros_like(full[..., 3])], 0) > 0.9
                wide = cv2.dilate(own, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * max(3, round(0.06 * fh)) + 1,) * 2))
                own = own | (wide * (top > i) * low).astype(np.uint8)
                keep = 1 - cv2.GaussianBlur(cv2.dilate(own, np.ones((3, 3), np.uint8)).astype(np.float32), (0, 0), 0.6)
                stack[i] = (p, name, np.dstack([full[..., :3], full[..., 3] * keep]).astype(np.float32))
    return stack


def _repaint(ground, stack, image, fh):
    """Where the layers still do not look like the picture (an eye patch that became a bare face), the topmost
    layer takes the picture's own pixels."""
    flat, top = ground, np.full(image.shape[:2], -1)
    for i, (_, _, full) in enumerate(stack):
        flat = flat * (1 - full[..., 3:]) + full[..., :3] * full[..., 3:]
        top[full[..., 3] > 0.6] = i
    wrong = (cv2.GaussianBlur(np.abs(flat - image).max(-1), (0, 0), 1.0) > 0.12) & (top >= 0)
    wrong = cv2.morphologyEx(wrong.astype(np.uint8), cv2.MORPH_OPEN, np.ones((3, 3), np.uint8))
    n, lab, st, _ = cv2.connectedComponentsWithStats(wrong, connectivity=8)
    wrong = np.isin(lab, np.where(st[:, 4] > max(20, 0.0015 * fh * fh))[0]) & (lab > 0)
    # a bit of a lash painted on the face or the hair would stay there when the eye shuts
    eyes = np.max([s[2][..., 3] for s in stack if s[0] is not None and s[0].base in ("eyewhite", "irides", "eyelash")] + [np.zeros(wrong.shape, np.float32)], 0)
    eyes = cv2.dilate((eyes > 0.1).astype(np.uint8), np.ones((9, 9), np.uint8)) > 0
    by_eye = np.bincount(lab.ravel(), eyes.ravel(), n) > 0.5 * st[:, 4]
    wrong &= ~(by_eye & (st[:, 4] < 0.02 * fh * fh))[lab]
    small = np.array([p is not None and p.base in SMALL for p, _, _ in stack] + [False])
    soft = cv2.GaussianBlur(cv2.dilate(wrong.astype(np.float32), np.ones((5, 5), np.uint8)), (0, 0), 1.0)
    out = []
    for i, (p, name, full) in enumerate(stack):
        m = (soft * (top == i))[..., None]
        if m.any():
            full = np.dstack([full[..., :3] * (1 - m) + image * m, full[..., 3:]]).astype(np.float32)
            # and a little of the same colour under the layer next to it, which will move
            own = (wrong & (top == i)).astype(np.uint8)
            more = cv2.dilate(own, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * max(3, round(0.04 * fh)) + 1,) * 2)) > 0
            more &= (top > i) & ~small[top] & (full[..., 3] > 0.5)
            if more.any() and cv2.erode(own, np.ones((3, 3), np.uint8)).any():
                colour = np.clip(fill_holes(image, cv2.erode(own, np.ones((3, 3), np.uint8)).astype(np.float32)), 0, 1)
                full[..., :3] = np.where(more[..., None], colour, full[..., :3])
        out.append((p, name, full))
    return out


def _rest(rig, image, mask, fh):
    """What belongs to the figure but is in none of See-through's parts: it would stay behind in the background.
    Pieces around the head become "headwear back" (a veil, a hood), the others "rest"."""
    h, w = image.shape[:2]
    if mask is None or not fh:
        return []
    every = {p.base for p in rig.parts}
    cut = np.s_[rig.py:rig.py + h, rig.px:rig.px + w]
    covered = rig._alpha_canvas(every)[cut]
    disc = lambda r: cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * max(1, round(r)) + 1,) * 2)
    bare = ((mask > 0.5) & (covered < 0.5)).astype(np.uint8)
    core = cv2.morphologyEx(bare, cv2.MORPH_OPEN, disc(max(3, 0.03 * fh)))  # not the thin rim around every part
    bare &= cv2.dilate(core, disc(max(3, 0.03 * fh)))
    n, lab, st, _ = cv2.connectedComponentsWithStats(bare, connectivity=8)
    head = rig._alpha_canvas({"front hair", "hairf", "back hair", "hairb", "face", "headwear", "ears", "ears-r", "ears-l"})[cut] > 0.5
    by_head = cv2.dilate(head.astype(np.uint8), disc(0.05 * fh)) > 0
    by_body = cv2.dilate(((covered > 0.5) & ~head).astype(np.uint8), disc(0.05 * fh)) > 0
    groups = {"headwear back": np.zeros((h, w), np.uint8), "rest": np.zeros((h, w), np.uint8)}
    for i in range(1, n):
        if st[i][4] > 0.008 * fh * fh:
            piece = lab == i
            touch = (piece & by_head).sum()
            groups["headwear back" if touch > 0.03 * fh * fh or touch > max(8, (piece & by_body).sum()) else "rest"][piece] = 1
    inside = cv2.erode((mask > 0.5).astype(np.uint8), disc(max(2, 0.02 * fh))) > 0
    out = []
    for name, own in groups.items():
        if own.any():
            under = cv2.dilate(own, disc(0.2 * fh))   # goes on behind the parts, so that no gap opens
            under &= (covered > 0.95) | (cv2.dilate(own, disc(1)) * (covered > 0.3) > 0) | inside
            colour = np.clip(fill_holes(image, cv2.erode(own, disc(1)).astype(np.float32)), 0, 1)
            alpha = np.maximum(cv2.GaussianBlur(own.astype(np.float32), (0, 0), 0.8) * (own | under), under)
            out.append((name, np.dstack([np.where(own[..., None] > 0, image, colour), alpha]).astype(np.float32)))
    return out


def _drop_unseen(parts, size):
    """A tail of which next to nothing can be seen was made up, and would show at the edges when the figure moves."""
    least = {"tail": 0.3, "wings": 0.3, "headwear": 0.05, "eyewear": 0.05, "neckwear": 0.05, "earwear": 0.05, "objects": 0.05}
    gone = set()
    for tag in least.keys() & parts.keys():
        x0, y0, x1, y1 = (int(v) for v in parts[tag]["xyxy"])
        own, over = parts[tag]["img"][..., 3] > 128, np.zeros((size, size), bool)
        for t, i in parts.items():
            if t != tag and i["depth_median"] < parts[tag]["depth_median"]:
                a0, b0, a1, b1 = (int(v) for v in i["xyxy"])
                over[b0:b1, a0:a1] |= i["img"][..., 3] > 128
        if (own & ~over[y0:y1, x0:x1]).sum() < least[tag] * own.sum():
            gone.add(tag)
    return {t: i for t, i in parts.items() if t not in gone}


def _drop_haze(parts, size, image, mask):
    """Light that See-through took along with what is in front of it, such as the sun behind a staff: wide, half
    transparent and not on the figure. It belongs to the background."""
    if mask is None:
        return parts
    h, w = image.shape[:2]
    side, k = max(h, w), size / 1280
    figure_ = np.zeros((side, side), np.float32)
    figure_[(side - h) // 2:(side - h) // 2 + h, (side - w) // 2:(side - w) // 2 + w] = mask
    figure_ = cv2.resize(figure_, (size, size)) > 0.5
    disc = lambda r: cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * max(1, round(r)) + 1,) * 2)
    out = {}
    for tag, i in parts.items():
        x0, y0, x1, y1 = (int(v) for v in i["xyxy"])
        a = i["img"][..., 3]
        near = cv2.dilate((a > 190).astype(np.uint8), disc(4 * k))
        haze = ((a > 5) & (near == 0) & ~figure_[y0:y1, x0:x1]).astype(np.uint8)
        wide = cv2.morphologyEx(haze, cv2.MORPH_OPEN, disc(6 * k))
        if wide.any():
            img = i["img"].copy()
            img[..., 3][(haze & cv2.dilate(wide, disc(8 * k))) > 0] = 0
            i = {**i, "img": img}
        out[tag] = i
    return out


def _trim_hair(parts, size, image, mask=None):
    """See-through likes to invent long hair behind the body, and takes a skirt or a cape for its end.
    Keeps the back hair that looks like the picture where it can be seen, and what is hidden close to that."""
    tag = next((t for t in ("back hair", "hairb") if t in parts), None)
    if tag is None or "face" not in parts:
        return parts
    h, w = image.shape[:2]
    side = max(h, w)
    source, inside = np.zeros((side, side, 3), np.float32), np.zeros((side, side), np.float32)
    at = np.s_[(side - h) // 2:(side - h) // 2 + h, (side - w) // 2:(side - w) // 2 + w]
    source[at], inside[at] = image, 1
    source, inside = (cv2.resize(a, (size, size), interpolation=cv2.INTER_AREA) for a in (source, inside))

    def canvas(info):
        out = np.zeros((size, size, 4), np.float32)
        x0, y0, x1, y1 = (int(v) for v in info["xyxy"])
        out[y0:y1, x0:x1] = info["img"].astype(np.float32) / 255
        return out

    hair = canvas(parts[tag])
    cover = np.max([canvas(i)[..., 3] for t, i in parts.items() if t != tag and i["depth_median"] < parts[tag]["depth_median"]], 0)
    fx0, fy0, fx1, fy1 = (int(v) for v in parts["face"]["xyxy"])
    fh = fy1 - fy0
    seen = ((hair[..., 3] > 0.5) & (cover < 0.3) & (inside > 0.5)).astype(np.uint8)
    seen = cv2.morphologyEx(seen, cv2.MORPH_OPEN, np.ones((5, 5), np.uint8))
    off = np.abs(cv2.GaussianBlur(hair[..., :3], (0, 0), 3) - cv2.GaussianBlur(source, (0, 0), 3)).max(-1)
    blur = lambda a: cv2.GaussianBlur(a.astype(np.float32), (0, 0), max(2.0, 0.04 * fh))
    wrong = ((seen > 0) & (blur(off * seen) / np.maximum(blur(seen), 1e-3) > 0.15)).astype(np.uint8)
    if mask is not None:  # a wide sheet beside the figure that is only somewhat like the picture: a carpet, a curtain
        around = np.zeros((side, side), np.float32)
        around[at] = mask
        clear = cv2.distanceTransform((cv2.resize(around, (size, size)) < 0.5).astype(np.uint8), cv2.DIST_L2, 5) > 0.05 * fh
        n, lab, st, _ = cv2.connectedComponentsWithStats(((seen > 0) & clear).astype(np.uint8), connectivity=8)
        mean = np.bincount(lab.ravel(), off.ravel(), n) / np.maximum(st[:, 4], 1)
        sheet = np.isin(lab, [i for i in range(1, n) if st[i][4] > 0.5 * fh * fh and mean[i] > 0.08]).astype(np.uint8)
        wrong |= cv2.dilate(sheet, np.ones((2 * round(0.06 * fh) + 1,) * 2, np.uint8)) & seen
        if sheet.any():  # then the rest of that sheet, over a boot for instance, is none either
            n, lab, st, _ = cv2.connectedComponentsWithStats(((seen > 0) & (wrong == 0)).astype(np.uint8), connectivity=4)
            mean = np.bincount(lab.ravel(), off.ravel(), n) / np.maximum(st[:, 4], 1)
            far = [np.hypot(max(fx0 - x - w_, x - fx1, 0), max(fy0 - y - h_, y - fy1, 0)) > 0.5 * fh for x, y, w_, h_, _ in st]
            wrong |= (((mean > 0.08) | np.array(far))[lab] & (lab > 0)).astype(np.uint8)
    good = ((seen > 0) & (wrong == 0)).astype(np.uint8)
    n, lab, st, _ = cv2.connectedComponentsWithStats(good, connectivity=8)
    good = np.isin(lab, [i for i in range(1, n) if st[i][4] > 0.01 * fh * fh]).astype(np.uint8)
    shown = cv2.distanceTransform(1 - good, cv2.DIST_L2, 5) < 0.15 * fh
    good[fy0:fy1, fx0:fx1] = 1
    near = cv2.distanceTransform(1 - good, cv2.DIST_L2, 5) < 0.5 * fh
    wrong = cv2.dilate(wrong, np.ones((5, 5), np.uint8)) > 0
    # the same for slivers that show beside a veil or a collar
    edge = ((hair[..., 3] > 0.1) & (cover < 0.3) & (inside > 0.5) & (good == 0)).astype(np.uint8)
    n, lab, st, _ = cv2.connectedComponentsWithStats(edge, connectivity=8)
    raw = (np.abs(hair[..., :3] - source).max(-1) * edge).ravel()
    wrong |= np.isin(lab, np.where(np.bincount(lab.ravel(), raw, n) / np.maximum(st[:, 4], 1) > 0.2)[0]) & (lab > 0)
    # no rags: what is left is one sheet with its strands, not thin bridges and islands
    keep = (near & ~wrong & (hair[..., 3] > 0)).astype(np.uint8)
    # hidden hair has a made-up colour: away from hair that shows, it stays clear of the edge of what covers it
    inner = cv2.erode((cover > 0.5).astype(np.uint8), cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * round(0.06 * fh) + 1,) * 2))
    keep &= (inner > 0) | shown
    round_ = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (max(3, int(0.07 * fh)) | 1,) * 2)
    solid = cv2.morphologyEx(keep, cv2.MORPH_OPEN, round_)
    n, lab, st, _ = cv2.connectedComponentsWithStats(np.maximum(solid, good & keep), connectivity=8)
    solid = np.isin(lab, np.unique(lab[(good > 0) & (lab > 0)])).astype(np.uint8)
    keep &= cv2.dilate(solid, round_)
    x0, y0, x1, y1 = (int(v) for v in parts[tag]["xyxy"])
    img = parts[tag]["img"].copy()
    img[..., 3] = np.where(keep[y0:y1, x0:x1] > 0, img[..., 3], 0)
    return {**parts, tag: {**parts[tag], "img": img}}


def _bytes(a):
    return np.clip(np.rint(a * 255), 0, 255).astype(np.uint8)


def _bleed(rgba):
    """Carries colours a few pixels out into the transparent part, so that a bent mesh shows no dark rim."""
    a = rgba[..., 3:]
    soft = cv2.GaussianBlur(np.dstack([rgba[..., :3] * a, a]), (0, 0), 2.0)
    side = soft[..., :3] / np.maximum(soft[..., 3:], 1e-4)
    return np.dstack([np.where(a > 0.004, rgba[..., :3], side * (soft[..., 3:] > 1e-3)), a])


def _loose(rig, image, hole, k):
    """Single drawn hairs beside the hair that See-through left in the background: they would stand still there."""
    hair = rig._alpha_canvas({"front hair", "hairf", "back hair", "hairb"})[rig.py:rig.py + rig.h, rig.px:rig.px + rig.w]
    if hair.max() < 0.5:
        return np.zeros_like(hole)
    far = cv2.distanceTransform((hair < 0.5).astype(np.uint8), cv2.DIST_L2, 5)
    image = np.asarray(image, np.float32)
    size = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * round(3 * k) + 1,) * 2)
    thin = lambda a: np.maximum(cv2.morphologyEx(a, cv2.MORPH_BLACKHAT, size), cv2.morphologyEx(a, cv2.MORPH_TOPHAT, size))
    grey = cv2.cvtColor(image, cv2.COLOR_RGB2GRAY)
    dark, any_, coloured_ = cv2.morphologyEx(grey, cv2.MORPH_BLACKHAT, size) > 0.06, thin(grey) > 0.06, thin(image).max(-1) > 0.07
    shades = np.percentile(image[hair > 0.9], [10, 30, 50, 70, 90], axis=0) if (hair > 0.9).any() else np.zeros((1, 3))
    out = np.zeros_like(hole)
    for line, near, coloured in ((dark, 30 * k, False), (any_, 30 * k, False), (coloured_, 110 * k, True)):  # farther off only what has the colour of the hair
        n, lab, st, _ = cv2.connectedComponentsWithStats((line & (far < near) & (hole == 0)).astype(np.uint8), connectivity=8)
        for i in range(1, n):
            size_ = np.hypot(st[i][2], st[i][3])
            if size_ > 14 * k and st[i][4] < 4 * k * size_:
                colour = np.median(image[lab == i], axis=0)
                if not coloured or (np.ptp(colour) > 0.12 and np.abs(shades - colour).max(-1).min() < 0.12):
                    out[lab == i] = 1
    return out


def _hole(rig, rest):
    """Where the figure is, and a little around it."""
    occ = rig._alpha_canvas({p.base for p in rig.parts})[rig.py:rig.py + rig.h, rig.px:rig.px + rig.w]
    for full in rest:
        occ = np.maximum(occ, full)
    return cv2.dilate((occ > 0.05).astype(np.uint8), cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * round(3 * max(rig.h, rig.w) / 1216) + 1,) * 2))


def _fill(image, hole):
    """The picture without the figure. Only a narrow rim of it is ever seen, when the figure sways."""
    k = max(hole.shape) / 1216
    rim = (cv2.distanceTransform(hole, cv2.DIST_L2, 5) < 40 * k) & (hole > 0)
    smooth = np.clip(fill_holes(image, (1 - hole).astype(np.float32)), 0, 1) if (hole == 0).any() else image
    start = np.where((hole > 0)[..., None], smooth, image)
    near = cv2.inpaint(_bytes(start), rim.astype(np.uint8), 5, cv2.INPAINT_TELEA).astype(np.float32) / 255
    soft = cv2.GaussianBlur(rim.astype(np.float32), (0, 0), 3 * k)[..., None]
    filled = near * soft + smooth * (1 - soft)
    return np.where((hole > 0)[..., None], filled, image).astype(np.float32)
