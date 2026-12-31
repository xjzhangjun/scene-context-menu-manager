from PIL import Image, ImageDraw, ImageFilter
import math

S = 1024
OUT_SCALE = 0.5  # 1024 -> 512 master


def vgrad(size, top, bottom):
    w, h = size
    mask = Image.linear_gradient("L").resize((w, h), Image.Resampling.BICUBIC)
    return Image.composite(Image.new("RGB", size, top), Image.new("RGB", size, bottom), mask)


def rounded_mask(size, box, radius):
    m = Image.new("L", size, 0)
    ImageDraw.Draw(m).rounded_rectangle(box, radius=radius, fill=255)
    return m


def main():
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))

    # 1) outer soft shadow
    sh = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle((64, 78, 960, 978), radius=214, fill=(4, 52, 38, 88))
    sh = sh.filter(ImageFilter.GaussianBlur(26))
    img.alpha_composite(sh)

    # 2) rounded green tile with vertical gradient
    tile_box = (54, 54, 970, 970)
    grad = vgrad((S, S), (28, 186, 132), (9, 118, 84)).convert("RGBA")
    img.paste(grad, (0, 0), rounded_mask((S, S), tile_box, 216))

    # subtle top-left light and bottom-right depth
    glow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(glow).ellipse((60, 20, 760, 720), fill=(255, 255, 255, 38))
    glow = glow.filter(ImageFilter.GaussianBlur(95))
    img.alpha_composite(Image.composite(glow, Image.new("RGBA", (S, S), (0, 0, 0, 0)), rounded_mask((S, S), tile_box, 216)))

    depth = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(depth).ellipse((480, 520, 1100, 1120), fill=(0, 64, 45, 70))
    depth = depth.filter(ImageFilter.GaussianBlur(110))
    img.alpha_composite(Image.composite(depth, Image.new("RGBA", (S, S), (0, 0, 0, 0)), rounded_mask((S, S), tile_box, 216)))

    # crisp 1px inner highlight line
    hl = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(hl).rounded_rectangle((64, 64, 960, 960), radius=208, outline=(255, 255, 255, 46), width=5)
    img.alpha_composite(hl)

    # 3) menu card shadow + card
    card_box = (206, 176, 798, 752)
    card_sh = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(card_sh).rounded_rectangle((206, 204, 798, 780), radius=84, fill=(3, 58, 42, 92))
    img.alpha_composite(card_sh.filter(ImageFilter.GaussianBlur(30)))

    card = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    cd = ImageDraw.Draw(card)
    cd.rounded_rectangle(card_box, radius=84, fill=(255, 255, 255, 255))
    # subtle mint header band inside card
    cd.rounded_rectangle((206, 176, 798, 322), radius=84, fill=(236, 250, 243, 255))
    cd.rectangle((206, 250, 798, 322), fill=(236, 250, 243, 255))
    cd.line((206, 322, 798, 322), fill=(213, 238, 226, 255), width=5)
    # header dots
    for i, col in enumerate([(241, 112, 108), (246, 190, 82), (39, 180, 126)]):
        cx = 268 + i * 48
        cd.ellipse((cx - 16, 234 - 16, cx + 16, 234 + 16), fill=col)

    rows = [(414, 352), (538, 300), (662, 232)]
    for idx, (cy, bar_w) in enumerate(rows):
        # green check bullet
        cx = 292
        cd.ellipse((cx - 36, cy - 36, cx + 36, cy + 36), fill=(228, 246, 237, 255))
        cd.ellipse((cx - 16, cy - 16, cx + 16, cy + 16), fill=(15, 148, 103, 255))
        # text bar
        cd.rounded_rectangle((350, cy - 18, 350 + bar_w, cy + 18), radius=18, fill=(45, 92, 77, 255))
        # lighter subline
        cd.rounded_rectangle((350, cy + 34, 350 + int(bar_w * 0.62), cy + 48), radius=7, fill=(185, 216, 203, 255))
    img.alpha_composite(card)

    # 4) edit badge (white circle + green pencil)
    bx, by, br = 790, 786, 164
    bsh = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(bsh).ellipse((bx - br, by - br + 18, bx + br, by + br + 18), fill=(0, 58, 42, 96))
    img.alpha_composite(bsh.filter(ImageFilter.GaussianBlur(24)))

    badge = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    bd = ImageDraw.Draw(badge)
    bd.ellipse((bx - br, by - br, bx + br, by + br), fill=(255, 255, 255, 255), outline=(206, 240, 223, 255), width=9)

    # pencil: from tip bottom-left to eraser top-right
    x1, y1 = bx - 86, by + 92
    x2, y2 = bx + 82, by - 74
    dx, dy = x2 - x1, y2 - y1
    ln = math.hypot(dx, dy)
    ux, uy = dx / ln, dy / ln
    px, py = -uy, ux  # perpendicular
    half = 34

    def pt(t, off=0.0):
        return (x1 + ux * ln * t + px * off, y1 + uy * ln * t + py * off)

    # pencil body (from 22% to 78%)
    body = [pt(0.20, half), pt(0.80, half), pt(0.80, -half), pt(0.20, -half)]
    bd.polygon(body, fill=(16, 150, 106, 255))
    # highlight stripe
    stripe = [pt(0.22, half * 0.28), pt(0.78, half * 0.28), pt(0.78, half * 0.52), pt(0.22, half * 0.52)]
    bd.polygon(stripe, fill=(72, 194, 151, 255))
    # eraser band
    eraser = [pt(0.78, half), pt(0.93, half), pt(0.93, -half), pt(0.78, -half)]
    bd.polygon(eraser, fill=(244, 184, 66, 255))
    # top cap
    cap = [pt(0.90, half), pt(0.97, half * 0.75), pt(0.97, -half * 0.75), pt(0.90, -half)]
    bd.polygon(cap, fill=(255, 211, 112, 255))
    # wood cone + graphite tip
    cone = [pt(0.20, half), pt(0.02, 0), pt(0.20, -half)]
    bd.polygon(cone, fill=(238, 248, 243, 255))
    tip = [pt(0.085, half * 0.42), pt(0.015, 0), pt(0.085, -half * 0.42)]
    bd.polygon(tip, fill=(25, 66, 54, 255))
    # subtle outline around pencil body for crispness
    bd.line([pt(0.20, half), pt(0.80, half), pt(0.80, -half), pt(0.20, -half), pt(0.20, half)], fill=(9, 112, 79, 255), width=5)
    img.alpha_composite(badge)

    # 5) downsample to 512 master and save
    master = img.resize((512, 512), Image.Resampling.LANCZOS)
    master.save("app_icon_512.png")
    master.resize((128, 128), Image.Resampling.LANCZOS).save("app_icon_128.png")

    # multi-size ICO with transparent background
    sizes = [(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (128, 128), (256, 256)]
    master.save("app.ico", format="ICO", sizes=sizes)

    # preview sheet
    sheet = Image.new("RGBA", (780, 260), (242, 249, 245, 255))
    sd = ImageDraw.Draw(sheet)
    x = 28
    for sz in [256, 128, 64, 48, 32, 24, 16]:
        im = master.resize((sz, sz), Image.Resampling.LANCZOS)
        sheet.alpha_composite(im, (x, 130 - sz // 2))
        x += sz + 28
    sheet.save("icon_preview.png")
    print("icon generated:", master.size)


if __name__ == "__main__":
    main()
