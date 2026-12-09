#!/usr/bin/env python3
"""Builds the site's images from the app's own assets.

Usage: prepare_assets.py <pet folder cut by the app's importer, with walk/, run/, ... and pet.json>
Writes into website/public/: pet sprite strips + pets.json, the README cat strip, the sample sheet,
the icon, the favicon and the social preview image.
"""
import glob, json, os, sys
from PIL import Image, ImageSequence

SITE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
REPO = os.path.dirname(SITE)
PUB = os.path.join(SITE, "public")


def strip(frames, out):
    """Frames side by side in equal cells, each bottom-centred, so a CSS steps() animation can play them."""
    cw = max(f.width for f in frames)
    ch = max(f.height for f in frames)
    im = Image.new("RGBA", (cw * len(frames), ch), (0, 0, 0, 0))
    for i, f in enumerate(frames):
        im.alpha_composite(f, (i * cw + (cw - f.width) // 2, ch - f.height))
    im.save(out, optimize=True)
    return cw, ch


def pets(src):
    meta = json.load(open(os.path.join(src, "pet.json")))
    os.makedirs(os.path.join(PUB, "pet"), exist_ok=True)
    table = {}
    for action, info in meta["actions"].items():
        files = sorted(glob.glob(os.path.join(src, action, "frame-*.png")))
        if not files:
            continue
        frames = [Image.open(f).convert("RGBA") for f in files]
        # one common crop keeps the action from jittering
        boxes = [f.getbbox() for f in frames]
        l, t = min(b[0] for b in boxes), min(b[1] for b in boxes)
        r, b = max(b[2] for b in boxes), max(b[3] for b in boxes)
        frames = [f.crop((l, t, r, b)) for f in frames]
        cw, ch = strip(frames, os.path.join(PUB, "pet", action + ".png"))
        table[action] = {"frames": len(frames), "w": cw, "h": ch, "fps": info.get("fps", 8)}
    json.dump(table, open(os.path.join(PUB, "pet", "pets.json"), "w"), indent=1)
    return table


def cat():
    gif = Image.open(os.path.join(REPO, "assets", "walk.gif"))
    frames = []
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
        frames.append(im)
    boxes = [f.getbbox() for f in frames]
    box = (min(b[0] for b in boxes), min(b[1] for b in boxes), max(b[2] for b in boxes), max(b[3] for b in boxes))
    frames = [f.crop(box) for f in frames]
    os.makedirs(os.path.join(PUB, "cat"), exist_ok=True)
    cw, ch = strip(frames, os.path.join(PUB, "cat", "walk.png"))
    json.dump({"walk": {"frames": len(frames), "w": cw, "h": ch, "fps": 9}},
              open(os.path.join(PUB, "cat", "cat.json"), "w"), indent=1)


def images():
    logo = Image.open(os.path.join(REPO, "assets", "app-logo.png")).convert("RGBA")
    logo.resize((256, 256), Image.LANCZOS).save(os.path.join(PUB, "icon-256.png"), optimize=True)
    logo.resize((180, 180), Image.LANCZOS).save(os.path.join(PUB, "apple-touch-icon.png"), optimize=True)
    logo.resize((48, 48), Image.LANCZOS).save(os.path.join(PUB, "favicon.png"), optimize=True)
    sheet = Image.open(os.path.join(REPO, "Tests", "ScreenPetCoreTests", "Fixtures", "sample-grid8.png")).convert("RGB")
    sheet.resize((768, 512), Image.LANCZOS).save(os.path.join(PUB, "sample-sheet.webp"), quality=88)
    og = Image.open(os.path.join(REPO, "assets", "readme-banner.png")).convert("RGB")
    og.resize((1200, int(og.height * 1200 / og.width)), Image.LANCZOS).save(os.path.join(PUB, "og.png"), optimize=True)


if __name__ == "__main__":
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    table = pets(sys.argv[1])
    cat()
    images()
    # the same frame tables, for the code to import
    cats = json.load(open(os.path.join(PUB, "cat", "cat.json")))
    os.makedirs(os.path.join(SITE, "src", "data"), exist_ok=True)
    json.dump({"pet": table, "cat": cats}, open(os.path.join(SITE, "src", "data", "sprites.json"), "w"), indent=1)
    os.remove(os.path.join(PUB, "pet", "pets.json"))
    os.remove(os.path.join(PUB, "cat", "cat.json"))
