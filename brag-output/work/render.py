#!/usr/bin/env python3
"""Miploo launch video: every frame is a pure function of time. Usage: render.py stills|all [t ...]"""
import glob, math, os, sys
from collections import Counter
from PIL import Image, ImageDraw, ImageFont, ImageSequence

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
W, H, FPS, DUR = 1920, 1080, 30, 20.0
BEAT = 0.5

INDIGO = (34, 22, 114)
INDIGO_HI = (52, 34, 150)
LILAC = (183, 155, 242)
PAPER = (248, 236, 212)
INK = (44, 24, 60)
SHADOW = (200, 184, 224)
WHITE = (255, 255, 255)
YELLOW = (246, 195, 64)
FLOOR = H - 70

FONT_PATH = os.path.join(REPO, "Sources/ScreenPet/Resources/PixelifySans.ttf")
_fonts = {}


def font(size):
    if size not in _fonts:
        _fonts[size] = ImageFont.truetype(FONT_PATH, size)
    return _fonts[size]


def clamp(v, lo=0.0, hi=1.0):
    return max(lo, min(hi, v))


def ease_out(p):
    p = clamp(p)
    return 1 - (1 - p) ** 3


def ease_in(p):
    p = clamp(p)
    return p ** 3


def pop(p):
    """0 -> overshoot -> 1"""
    p = clamp(p)
    return 1 + 0.25 * math.sin(p * math.pi) * (1 - p) if p > 0 else 0


# ---------- assets ----------
PET_DIR = glob.glob(os.path.join(HERE, "lib/pets/pet-*"))[0]
_frames = {}


def pet_frames(action):
    if action not in _frames:
        files = sorted(glob.glob(os.path.join(PET_DIR, action, "frame-*.png")))
        _frames[action] = [Image.open(f).convert("RGBA") for f in files]
    return _frames[action]


PET_FPS = {"walk": 8, "run": 12, "idle": 5, "sit": 5, "petted": 8, "fall": 10, "sleep": 3, "stretch": 6}
_scaled = {}


def pet(action, t, scale=3, flip=False, frame=None):
    fs = pet_frames(action)
    i = frame if frame is not None else int(t * PET_FPS[action]) % len(fs)
    key = (action, i, scale, flip)
    if key not in _scaled:
        im = fs[i]
        im = im.resize((im.width * scale, im.height * scale), Image.NEAREST)
        if flip:
            im = im.transpose(Image.FLIP_LEFT_RIGHT)
        _scaled[key] = im
    return _scaled[key]


def load_cat():
    gif = Image.open(os.path.join(REPO, "assets/walk.gif"))
    out = []
    for fr in ImageSequence.Iterator(gif):
        im = fr.convert("RGBA")
        bg = im.getpixel((0, 0))
        if bg[3] > 0:  # key out a flat background
            px = im.load()
            for y in range(im.height):
                for x in range(im.width):
                    p = px[x, y]
                    if abs(p[0] - bg[0]) + abs(p[1] - bg[1]) + abs(p[2] - bg[2]) < 24:
                        px[x, y] = (0, 0, 0, 0)
        box = im.getbbox()
        out.append((im, box))
    # one common crop so the walk does not jitter
    l = min(b[0] for _, b in out); t = min(b[1] for _, b in out)
    r = max(b[2] for _, b in out); b_ = max(b[3] for _, b in out)
    return [im.crop((l, t, r, b_)) for im, _ in out]


CAT = load_cat()
_cat_scaled = {}


def cat(t, scale=2, frame=None, flip=False):
    i = frame if frame is not None else int(t * 9) % len(CAT)
    key = (i, scale, flip)
    if key not in _cat_scaled:
        im = CAT[i]
        im = im.resize((int(im.width * scale), int(im.height * scale)), Image.LANCZOS)
        if flip:
            im = im.transpose(Image.FLIP_LEFT_RIGHT)
        _cat_scaled[key] = im
    return _cat_scaled[key]


LOGO = Image.open(os.path.join(REPO, "assets/app-logo.png")).convert("RGBA")
_logo = {}


def logo(size):
    size = max(8, int(size))
    if size not in _logo:
        _logo[size] = LOGO.resize((size, size), Image.LANCZOS)
    return _logo[size]


SHEET = Image.open(os.path.join(REPO, "Tests/ScreenPetCoreTests/Fixtures/sample-grid8.png")).convert("RGBA")

# bubble: sliced the way the app does (left cap, repeating plain column, tail, right cap)
_b = Image.open(os.path.join(REPO, "Sources/ScreenPet/Resources/bubble.png")).convert("RGBA")
_cols = [tuple(_b.getpixel((x, y)) for y in range(_b.height)) for x in range(_b.width)]
_plain = Counter(_cols).most_common(1)[0][0]
_pi = [i for i, c in enumerate(_cols) if c == _plain]
_tail_idx = [i for i in range(_pi[0], _pi[-1]) if _cols[i] != _plain]
B_LEFT, B_RIGHT = _cols[:_pi[0]], _cols[_pi[-1] + 1:]
B_TAIL = _cols[_tail_idx[0]:_tail_idx[-1] + 1]
B_H = _b.height
_bubbles = {}


def bubble(text, k=5, tail_at=0.5):
    """Returns (image, tail_tip_x) for a bubble holding `text`; k = screen pixels per bubble pixel."""
    key = (text, k, tail_at)
    if key in _bubbles:
        return _bubbles[key]
    f = font(11 * k)
    l, t, r, b = f.getbbox(text)
    mid = max(len(B_TAIL) + 4, math.ceil((r - l) / k) + 4)
    tail_pos = int(clamp(tail_at) * (mid - len(B_TAIL)))
    cols = list(B_LEFT)
    for i in range(mid):
        j = i - tail_pos
        cols.append(B_TAIL[j] if 0 <= j < len(B_TAIL) else _plain)
    cols += B_RIGHT
    small = Image.new("RGBA", (len(cols), B_H))
    for x, col in enumerate(cols):
        for y, p in enumerate(col):
            small.putpixel((x, y), p)
    im = small.resize((small.width * k, small.height * k), Image.NEAREST)
    d = ImageDraw.Draw(im)
    d.fontmode = "1"
    body_h = 19 * k
    tx = (im.width - (r - l)) // 2 - l
    ty = (body_h - (b - t)) // 2 - t + k // 2
    d.text((tx, ty), text, font=f, fill=INK)
    tip = (len(B_LEFT) + tail_pos + len(B_TAIL) / 2) * k
    _bubbles[key] = (im, tip)
    return _bubbles[key]


# ---------- drawing helpers ----------
def paste(dst, im, x, y, alpha=1.0):
    if alpha <= 0:
        return
    if alpha < 1:
        im = im.copy()
        im.putalpha(im.getchannel("A").point(lambda v: int(v * alpha)))
    dst.alpha_composite(im, (int(round(x)), int(round(y))))


def paste_bottom(dst, im, cx, bottom, alpha=1.0):
    paste(dst, im, cx - im.width / 2, bottom - im.height, alpha)


def say(dst, text, head_x, head_y, t_since, k=5, tail_at=0.5):
    """The app's two-step pop-in: small, then full."""
    if t_since < 0:
        return
    im, tip = bubble(text, k, tail_at)
    if t_since < 0.08:
        im2 = im.resize((int(im.width * 0.6), int(im.height * 0.6)), Image.NEAREST)
        paste(dst, im2, head_x - tip * 0.6, head_y - im2.height)
        return
    x = clamp(head_x - tip, 20, W - im.width - 20)
    paste(dst, im, x, head_y - im.height)


def text(dst, s, x, y, size, fill=WHITE, anchor="la", alpha=1.0):
    if alpha <= 0:
        return
    layer = Image.new("RGBA", dst.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    d.fontmode = "1"
    d.text((x, y), s, font=font(size), fill=fill + (int(255 * clamp(alpha)),), anchor=anchor)
    dst.alpha_composite(layer)


def text_w(s, size):
    l, t, r, b = font(size).getbbox(s)
    return r - l


def rounded(dst, box, radius, fill):
    d = ImageDraw.Draw(dst)
    d.rounded_rectangle(box, radius=radius, fill=fill)


_bg = None


def background():
    global _bg
    if _bg is None:
        im = Image.new("RGBA", (W, H))
        px = im.load()
        for y in range(H):
            for x in range(0, W, 1):
                g = clamp(1 - math.hypot((x - W * 0.5) / W, (y - H * 0.45) / H) * 1.5)
                px[x, y] = tuple(int(INDIGO[i] * 0.86 + (INDIGO_HI[i] - INDIGO[i]) * g + INDIGO[i] * 0.14) for i in range(3)) + (255,)
        _bg = im
    return _bg.copy()


def paw(dst, x, y, u, fill):
    d = ImageDraw.Draw(dst)
    for dx, dy in ((0, 1), (2, 0), (4, 0), (6, 1)):
        d.rectangle((x + dx * u, y + dy * u, x + dx * u + u * 1.4, y + dy * u + u * 1.6), fill=fill)
    d.rectangle((x + 1.4 * u, y + 2.6 * u, x + 6 * u, y + 5.4 * u), fill=fill)


def desktop(dst, t):
    """A quiet stand-in desktop: menu bar with the paw, two empty windows, the floor the pets walk on."""
    d = ImageDraw.Draw(dst)
    d.rectangle((0, 0, W, 46), fill=(24, 14, 84, 255))
    paw(dst, W - 250, 11, 4, WHITE + (255,))
    for i, wd in enumerate((60, 44, 52)):
        d.rectangle((W - 190 + i * 62, 18, W - 190 + i * 62 + wd - 14, 28), fill=(120, 104, 190, 255))
    for i, wd in enumerate((70, 46, 46, 58)):
        d.rectangle((30 + i * 84, 18, 30 + i * 84 + wd, 28), fill=(120, 104, 190, 255))
    for (x0, y0, x1, y1) in ((1060, 150, 1780, 640), (1180, 300, 1860, 820)):
        rounded(dst, (x0, y0, x1, y1), 18, (58, 40, 160, 255))
        rounded(dst, (x0, y0, x1, y0 + 46), 18, (74, 54, 184, 255))
        d.rectangle((x0, y0 + 28, x1, y0 + 46), fill=(74, 54, 184, 255))
        for i in range(3):
            d.rectangle((x0 + 22 + i * 26, y0 + 16, x0 + 36 + i * 26, y0 + 30), fill=(44, 28, 130, 255))
        for i in range(5):
            wline = (x1 - x0 - 120) * (0.9 - 0.13 * ((i * 7) % 5))
            d.rectangle((x0 + 40, y0 + 90 + i * 44, x0 + 40 + wline, y0 + 104 + i * 44), fill=(70, 52, 176, 255))
    d.rectangle((0, FLOOR, W, H), fill=(24, 14, 84, 255))
    d.rectangle((0, FLOOR, W, FLOOR + 4), fill=(74, 54, 184, 255))


def cursor(dst, x, y, grab=False):
    d = ImageDraw.Draw(dst)
    u = 5
    pts = [(0, 0), (0, 16), (4, 12), (7, 19), (10, 18), (7, 11), (12, 11)]
    poly = [(x + px * u, y + py * u) for px, py in pts]
    d.polygon(poly, fill=WHITE + (255,), outline=(20, 10, 40, 255))
    d.line(poly + [poly[0]], fill=(20, 10, 40, 255), width=5)
    if grab:
        d.ellipse((x - 16, y - 16, x + 16, y + 16), outline=YELLOW + (255,), width=6)


def headline(dst, lines, t, x=110, y=120, size=92, gap=1.12):
    """Lines rise in one after another; each is fully in 0.2 s after its start."""
    for i, s in enumerate(lines):
        p = ease_out((t - i * 0.12) / 0.2)
        text(dst, s, x, y + i * size * gap + (1 - p) * 30, size, alpha=p)


# ---------- scenes (local time lt, scene length ln) ----------
def scene_hook(dst, lt, ln):
    desktop(dst, lt)
    land = 1.0
    px = 620
    if lt < land:
        p = clamp((lt - 0.15) / (land - 0.15))
        y = -420 + (FLOOR + 420) * p * p
        paste_bottom(dst, pet("fall", lt), px, y)
    else:
        squash = max(0, 1 - (lt - land) / 0.12)
        im = pet("idle", lt - land)
        if squash > 0:
            im = im.resize((int(im.width * (1 + 0.12 * squash)), int(im.height * (1 - 0.16 * squash))), Image.NEAREST)
        paste_bottom(dst, im, px, FLOOR)
        say(dst, "Oof. Landed.", px - 150, FLOOR - im.height + 40, lt - land, k=6, tail_at=0.35)
        headline(dst, ["Your desktop", "just got a pet."], lt - land, x=110, y=130, size=104)


def scene_reveal(dst, lt, ln):
    text(dst, "Pixel desktop pets", 150, 300 + (1 - ease_out(lt / 0.2)) * 30, 72, alpha=ease_out(lt / 0.2))
    p2 = ease_out((lt - 0.12) / 0.22)
    text(dst, "Miploo", 140, 370 + (1 - p2) * 40, 250, alpha=p2)
    p3 = ease_out((lt - 0.26) / 0.22)
    text(dst, "for macOS", 150, 640 + (1 - p3) * 30, 110, alpha=p3)
    s = pop((lt - 0.05) / 0.35)
    size = 560 * s
    if size > 8:
        paste(dst, logo(size), 1440 - size / 2, 540 - size / 2)


def scene_sheet(dst, lt, ln):
    headline(dst, ["From one", "ChatGPT image"], lt, x=110, y=90, size=92)
    sw = 900
    sh = int(SHEET.height * sw / SHEET.width)
    x0, y0 = 110, 330
    p = ease_out(lt / 0.3)
    sheet = SHEET.resize((sw, sh), Image.LANCZOS)
    rounded(dst, (x0 - 14, y0 - 14 + (1 - p) * 40, x0 + sw + 14, y0 + sh + 14 + (1 - p) * 40), 14, PAPER + (int(255 * p),))
    paste(dst, sheet, x0, y0 + (1 - p) * 40, alpha=p)
    d = ImageDraw.Draw(dst)
    # the grid snaps over the sheet: 8 rows, then 6 columns
    g = clamp((lt - 0.5) / 0.9)
    rows = int(g * 2 * 9)
    for r in range(min(rows, 9)):
        yy = y0 + r * sh / 8
        d.rectangle((x0, yy - 2, x0 + sw, yy + 2), fill=INK + (255,))
    for c in range(max(0, min(rows - 9, 7))):
        xx = x0 + c * sw / 6
        d.rectangle((xx - 2, y0, xx + 2, y0 + sh), fill=INK + (255,))
    # the pet plays its actions on the beat
    if lt >= 1.5:
        names = ["walk", "run", "sit", "sleep", "walk"]
        k = min(int((lt - 1.5) / BEAT), len(names) - 1)
        since = (lt - 1.5) - k * BEAT if k < len(names) - 1 else (lt - 1.5) - k * BEAT
        act = names[k]
        im = pet(act, lt, scale=4)
        bounce = (1 - ease_out(since / 0.12)) * 18
        paste_bottom(dst, im, 1470, 640 + bounce)
        label = act.capitalize()
        lw = text_w(label, 64) + 60
        rounded(dst, (1470 - lw / 2, 680, 1470 + lw / 2, 772), 10, PAPER + (255,))
        text(dst, label, 1470, 726, 64, fill=INK, anchor="mm")
    if lt >= 2.0:
        pp = ease_out((lt - 2.0) / 0.2)
        text(dst, "Free. No account. No API key.", 1470, 880 + (1 - pp) * 24, 56, fill=YELLOW, anchor="mm", alpha=pp)


def scene_touch(dst, lt, ln):
    desktop(dst, lt)
    headline(dst, ["Pet it. Lift it.", "Drop it."], lt, x=110, y=130, size=104)
    walk_end, pet_at, lift_at = 1.5, 1.5, 3.0
    x_end = 1250
    if lt < walk_end:
        x = 1850 + (x_end - 1850) * (lt / walk_end)
        im = pet("walk", lt, flip=True)
        paste_bottom(dst, im, x, FLOOR)
        cp = ease_out(lt / walk_end)
        cursor(dst, 1780 + (x_end + 40 - 1780) * cp, 230 + (FLOOR - 330 - 230) * cp)
    elif lt < lift_at:
        im = pet("petted", lt - pet_at, flip=True)
        paste_bottom(dst, im, x_end, FLOOR)
        wig = math.sin((lt - pet_at) * 14) * 26
        cursor(dst, x_end + 40 + wig, FLOOR - 330)
        say(dst, "Purr… don't stop", x_end - 60, FLOOR - im.height + 20, lt - pet_at, k=6, tail_at=0.3)
    else:
        up = ease_out((lt - lift_at) / 0.35) * 250
        im = pet("fall", lt - lift_at, flip=True)
        paste_bottom(dst, im, x_end, FLOOR - up)
        cursor(dst, x_end + 20, FLOOR - up - im.height * 0.55, grab=True)
        say(dst, "Wheee!", x_end - 110, FLOOR - up - im.height + 30, lt - lift_at, k=6, tail_at=0.7)


def scene_meet(dst, lt, ln):
    desktop(dst, lt)
    headline(dst, ["They even", "say hi."], lt, x=110, y=130, size=104)
    stop = 1.0
    p = clamp(lt / stop)
    cat_x = 180 + (560 - 180) * p
    dog_x = 1640 + (1260 - 1640) * p
    if lt < stop:
        paste_bottom(dst, cat(lt, scale=1.4), cat_x, FLOOR)
        paste_bottom(dst, pet("walk", lt, flip=True), dog_x, FLOOR)
    else:
        c = cat(0, scale=1.4, frame=0)
        dgi = pet("idle", lt - stop, flip=True)
        paste_bottom(dst, c, cat_x, FLOOR)
        paste_bottom(dst, dgi, dog_x, FLOOR)
        if lt < 2.0:
            say(dst, "Oh, hi there!", cat_x + 190, FLOOR - c.height + 30, lt - 1.0, k=6, tail_at=0.6)
        else:
            say(dst, "Hey! Fancy meeting you!", dog_x - 170, FLOOR - dgi.height + 40, lt - 2.0, k=6, tail_at=0.72)


def scene_outro(dst, lt, ln):
    s = pop(lt / 0.35)
    size = 300 * s
    if size > 8:
        paste(dst, logo(size), W / 2 - size / 2, 110 + (300 - size) / 2)
    p1 = ease_out((lt - 0.1) / 0.22)
    text(dst, "Miploo", W / 2, 520 + (1 - p1) * 30, 190, anchor="mm", alpha=p1)
    p2 = ease_out((lt - 0.22) / 0.22)
    text(dst, "Little pixels. Real company.", W / 2, 680 + (1 - p2) * 24, 76, anchor="mm", alpha=p2)
    p3 = ease_out((lt - 0.34) / 0.22)
    text(dst, "Free for macOS", W / 2, 800 + (1 - p3) * 20, 60, fill=YELLOW, anchor="mm", alpha=p3)
    text(dst, "github.com/Emreerm/screen-pet-skill", W / 2, 880 + (1 - p3) * 20, 46, fill=(200, 188, 255), anchor="mm", alpha=p3)
    im = pet("sleep", lt, scale=2)
    paste_bottom(dst, im, 1670, H - 50)
    say(dst, "Zzz…", 1730, H - 50 - im.height + 14, lt - 0.5, k=5, tail_at=0.3)


SCENES = [
    (0.0, 3.0, scene_hook),
    (3.0, 6.0, scene_reveal),
    (6.0, 10.0, scene_sheet),
    (10.0, 14.0, scene_touch),
    (14.0, 17.0, scene_meet),
    (17.0, 20.0, scene_outro),
]
FADE_OUT = 0.10   # old content out first...
FADE_IN = 0.10    # ...then new content in (dip through the background)


def frame_at(t):
    base = background()
    for start, end, fn in SCENES:
        if start <= t < end or (end == DUR and t >= end):
            layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
            fn(layer, t - start, end - start)
            a = 1.0
            if start > 0:
                a = min(a, clamp((t - start) / FADE_IN))
            if end < DUR:
                a = min(a, clamp((end - t) / FADE_OUT))
            if a < 1:
                layer.putalpha(layer.getchannel("A").point(lambda v: int(v * a)))
            base.alpha_composite(layer)
            break
    return base.convert("RGB")


def main():
    mode = sys.argv[1] if len(sys.argv) > 1 else "stills"
    if mode == "stills":
        os.makedirs(os.path.join(HERE, "stills"), exist_ok=True)
        for s in sys.argv[2:]:
            t = float(s)
            frame_at(t).save(os.path.join(HERE, "stills", "t%06.3f.png" % t))
    else:
        out = os.path.join(HERE, "frames")
        os.makedirs(out, exist_ok=True)
        n = int(DUR * FPS)
        a = int(sys.argv[2]) if len(sys.argv) > 2 else 0
        b = int(sys.argv[3]) if len(sys.argv) > 3 else n
        for i in range(a, b):
            frame_at(i / FPS).save(os.path.join(out, "f%04d.png" % i), compress_level=1)
            if i % 60 == 0:
                print("frame", i, "/", n, flush=True)


if __name__ == "__main__":
    main()
