"""Generate Assets/app.ico for SnapLite (rounded tile + crop marks)."""
from PIL import Image, ImageDraw

S = 1024  # supersampled master
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)

# tile
pad = int(S * 0.06)
r = int(S * 0.24)
d.rounded_rectangle((pad, pad, S - pad, S - pad), radius=r, fill=(15, 23, 36, 255))

# subtle top sheen
for i in range(60):
    a = int(10 * (1 - i / 60))
    d.rounded_rectangle((pad, pad + i, S - pad, pad + i + 1), radius=r, fill=(56, 189, 248, a))

# crop marks
accent = (56, 189, 248, 255)
white = (255, 255, 255, 255)
w = int(S * 0.055)
m = int(S * 0.27)
L = int(S * 0.16)
off = int(S * 0.155)


def corner(cx, cy, sx, sy, color):
    # (cx, cy) is the outer corner; arms extend inward along sx / sy
    hx0, hx1 = sorted((cx, cx + sx * L))
    hy0, hy1 = sorted((cy, cy + sy * w))
    d.rounded_rectangle((hx0, hy0, hx1, hy1), radius=w // 2, fill=color)

    vx0, vx1 = sorted((cx, cx + sx * w))
    vy0, vy1 = sorted((cy, cy + sy * L))
    d.rounded_rectangle((vx0, vy0, vx1, vy1), radius=w // 2, fill=color)


corner(off, off, 1, 1, accent)
corner(S - off, off, -1, 1, accent)
corner(off, S - off, 1, -1, accent)
corner(S - off, S - off, -1, -1, accent)

# inner frame + dot (camera/frame feel)
inset = int(S * 0.36)
d.rounded_rectangle((inset, inset, S - inset, S - inset), radius=int(S * 0.05), outline=white, width=int(S * 0.022))
d.ellipse((S * 0.455, S * 0.455, S * 0.545, S * 0.545), fill=accent)

master = img
sizes = [16, 24, 32, 48, 64, 128, 256]
frames = [master.resize((s, s), Image.LANCZOS) for s in sizes]
master.save("Assets/app.ico", format="ICO", sizes=[(s, s) for s in sizes], append_images=frames[1:])

# a png preview for docs
master.resize((256, 256), Image.LANCZOS).save("Assets/app.png")
print("ok")
