"""Original Codex Presence animations. Run with Python 3 and Pillow, numpy, skia-python.

    python render.py                     # render all three loops beside this file
    python render.py thinking typing     # render selected loops

The character, keycaps, letters, lighting and backdrop are drawn from geometry.
No fonts, input images, network requests or external executables are used.
"""

from math import cos, sin, tau, pi, exp
from pathlib import Path
import sys

import numpy as np
from PIL import Image
import skia as sk


SIZE, SCALE = 256, 2
FRAMES = {"thinking": 64, "typing": 48, "sleeping": 72}
INK = 0x09193D
ICE = 0xCFFFFF


def clamp(x):
    return min(1.0, max(0.0, x))


def smooth(x):
    x = clamp(x)
    return x * x * (3 - 2 * x)


def pulse(x, center, width):
    return exp(-(((x - center + 0.5) % 1 - 0.5) / width) ** 2)


def rgba(color, alpha=1):
    return (round(255 * clamp(alpha)) << 24) | color


def linear(start, end, *colors):
    return sk.GradientShader.MakeLinear([start, end], [rgba(c) for c in colors])


def radial(x, y, radius, *colors):
    return sk.GradientShader.MakeRadial((x, y), radius, [rgba(c) for c in colors])


def paint(fill, alpha=1, outline=0, blur=0):
    p = sk.Paint(AntiAlias=True)
    if isinstance(fill, int):
        p.setColor(rgba(fill, alpha))
    else:
        p.setShader(fill)
        p.setAlphaf(clamp(alpha))
    if outline:
        p.setStyle(sk.Paint.kStroke_Style)
        p.setStrokeWidth(outline)
        p.setStrokeJoin(sk.Paint.kRound_Join)
        p.setStrokeCap(sk.Paint.kRound_Cap)
    if blur:
        p.setMaskFilter(sk.MaskFilter.MakeBlur(sk.BlurStyle.kNormal_BlurStyle, blur))
    return p


def oval(c, x, y, rx, ry, *args, **kw):
    c.drawOval(sk.Rect.MakeLTRB(x - rx, y - ry, x + rx, y + ry), paint(*args, **kw))


def box(c, x, y, w, h, r, *args, **kw):
    c.drawRoundRect(sk.Rect.MakeXYWH(x, y, w, h), r, r, paint(*args, **kw))


def line(c, a, b, color, width, opacity=1):
    c.drawLine(*a, *b, paint(color, opacity, width))


def path(x, y, *parts):
    p = sk.Path().moveTo(x, y)
    for part in parts:
        {2: p.lineTo, 4: p.quadTo, 6: p.cubicTo}[len(part)](*part)
    return p


def star(c, x, y, r, color, opacity):
    p = path(0, -r, (0.12*r, -0.15*r, .78*r, 0), (0.12*r, .15*r, 0, r),
             (-.12*r, .15*r, -.78*r, 0), (-.12*r, -.15*r, 0, -r)).close()
    p.offset(x, y)
    c.drawPath(p, paint(color, opacity))


def backdrop(c, scene):
    tile = sk.RRect.MakeRectXY(sk.Rect.MakeXYWH(0, 0, SIZE, SIZE), 54, 54)
    c.clipRRect(tile, doAntiAlias=True)
    c.drawRRect(tile, paint(radial(112, 132, 166, 0x234E98, 0x172E66, 0x0F1B40, 0x0B122E)))
    oval(c, 136, 228, 96, 25, 0x5740CC, .29, blur=30)
    box(c, 1, 1, 254, 254, 53, linear((10, 0), (228, 230), 0x4768A5, 0x1C2855, 0x364572), .85, 2)
    # A few distant points of light leave the central silhouette uncluttered.
    for x, y, r in [(52, 33, 1.4), (95, 52, 1.2), (141, 23, 1.5),
                    (215, 83, 1.5), (237, 129, 1.2), (201, 218, 1.8),
                    (52, 198, 1.4), (26, 151, 1.6), (19, 110, 1.1),
                    (75, 79, .9), (178, 59, .9), (87, 228, 1)]:
        oval(c, x, y, r, r, 0xA8DCFF, .58)
    if scene == "sleeping":
        moon = path(57, 34, (38, 32, 29, 52, 41, 65), (51, 76, 70, 71, 74, 57),
                    (57, 65, 45, 47, 57, 34)).close()
        c.drawPath(moon, paint(0x99BCFF, .4, blur=8))
        c.drawPath(moon, paint(linear((45, 36), (63, 72), 0xFFFBCE, 0xFFE996)))


def glints(c, scene, u):
    locations = [(32, 78, 8), (221, 175, 6), (97, 32, 5)] if scene != "sleeping" else [
        (36, 100, 6), (221, 156, 7), (112, 35, 7)]
    for i, (x, y, radius) in enumerate(locations):
        k = .74 + .26 * sin(tau * (u * 2 + i * .38))
        star(c, x, y, radius*k, 0xBDDCFF if i != 1 else 0x9EAEFF, k)


def cloud(c, u):
    # A soft crest leaning into the airflow, and overlapping lobes at the base.
    tip = 5 * sin(u*tau - .9)
    silhouette = path(-83, 16,
        (-86, -2, -76, -19, -58, -25),
        (-56, -46, -37, -58, -18, -62),
        (-6, -64, 4+tip, -67, 11+tip, -74),
        (16+tip, -78, 21+tip, -75, 21+tip, -68),
        (21+tip, -63, 20+tip, -60, 17+tip, -56),
        (39, -57, 57, -42, 60, -23),
        (79, -16, 86, 2, 82, 20),
        (78, 41, 58, 53, 38, 48),
        (21, 64, -18, 65, -38, 49),
        (-61, 55, -81, 41, -83, 16)).close()
    c.drawPath(silhouette, paint(0x337EFF, .62, blur=10))
    c.drawPath(silhouette, paint(0x102D72, .9, 6))
    c.drawPath(silhouette, paint(linear((-24,-65), (10,57),
                                      0xA3F4FF, 0x5DCCFF, 0x4898FF, 0x5674FD, 0x6341DE)))
    c.save()
    c.clipPath(silhouette, doAntiAlias=True)
    # Inner blue bounce light and the lavender lower rim.
    oval(c, -14, -5, 59, 49, 0x64CDFF, .42, blur=16)
    c.drawPath(path(-86,5, (-84,39,-53,47,-37,38), (-13,54,18,55,36,39),
                    (58,47,82,28,86,6), (86,69), (-88,69)).close(),
               paint(0x482BC6, .35))
    c.drawPath(path(-56,-22, (-49,-46,-26,-55,-10,-56)),
               paint(0xE2FFFF, .53, 5.5))
    c.drawPath(path(-75,5, (-74,-6,-64,-16,-55,-17)), paint(0xBBFAFF, .6, 4))
    oval(c, -34, -35, 7, 4, 0xE0FFFF, .83)
    oval(c, -21, -41, 2.7, 2.7, 0xE0FFFF, .84)
    c.restore()
    c.drawPath(silhouette, paint(linear((0,-53), (5,60), 0xE1FFFF, 0x99DCFF, 0x9994FF), .96, 2.8))


def eye(c, x, y, openness):
    if openness < .19:
        line(c, (x-8, y+1), (x+8, y+1), INK, 5.5)
        return
    c.save()
    c.translate(x, y)
    c.scale(1, openness)
    # Pixel-stepped corners remain visible at Discord's small presentation size.
    p = path(-5,-13, (5,-13), (5,-10), (9,-10), (9,10), (5,10), (5,13),
             (-5,13), (-5,10), (-9,10), (-9,-10), (-5,-10)).close()
    c.drawPath(p, paint(0x9BDEFF, .66, 2))
    c.drawPath(p, paint(INK))
    box(c, -5, -9, 6, 6, .7, ICE)
    box(c, 2, 4, 4, 4, .4, 0x5669D6)
    c.restore()


def expression(c, scene, u, breath):
    if scene == 'thinking':
        gaze = smooth((u-.04)/.16) * smooth((.94-u)/.2)
        c.translate(2+8*gaze, 1-7*gaze)
    elif scene == 'typing':
        c.translate(4*sin(tau*u), 4)
    else:
        c.translate(-3, 5)
    for side in (-1, 1):
        x = side*27
        oval(c, side*46, 12, 12, 5.7, 0x7474F4, .65)
        oval(c, side*46, 11, 11, 4.7, 0xF9A6DA, .86)
        if scene == "sleeping":
            c.drawPath(path(x-10,-3, (x-6,5,x+6,5,x+10,-3)), paint(INK, 1, 5.5))
        else:
            blink = pulse(u, .895 if scene == 'thinking' else .65, .025)
            eye(c, x, -4, 1 - blink)
    if scene == 'thinking':
        oval(c, 2, 9, 5, 5.5, INK)
        oval(c, 2, 11, 2.7, 1.8, 0xDA9DD7)
    elif scene == 'typing':
        c.drawPath(path(-8,7, (-3,14,3,14,8,7)), paint(INK, 1, 4.2))
    else:
        oval(c, 0, 11, 3.8+1.6*breath, 3.1+2*breath, INK)


def paw(c, x, y, tilt, size=1, squeeze=1):
    c.save()
    c.translate(x, y)
    c.rotate(tilt)
    c.scale(size, size*squeeze)
    oval(c, 0, 2, 19, 16, 0x172263, .68, 3.3)
    oval(c, 0, 1, 19, 16, linear((-3,-16),(1,17),0xBBF6FF,0x68C4FF,0x5A68EE))
    oval(c, 0, 1, 19, 16, 0xB6EDFF, .85, 1.8)
    c.drawPath(path(-12,-3, (-9,-9,-3,-10)), paint(0xECFFFF, .77, 3.5))
    c.restore()


def thinking(c, u):
    # Put all three dots on the cover frame for clients with motion disabled.
    u = (u + .43) % 1
    wave = sin(tau*u)
    oval(c, 125, 221, 60 + 6*wave, 7, 0x0C1640, .83, blur=4)
    c.save()
    c.translate(123 + wave*5, 144 + cos(tau*u)*5)
    c.rotate(-3+4*sin(tau*u-.4))
    cloud(c, u)
    c.save()
    expression(c, "thinking", u, wave)
    c.restore()
    paw(c, -69, 34+3*wave, -28 + wave*11, .94)
    c.drawPath(path(57,31, (44,45,31,38,25,34)), paint(0x344ED0, .88, 23))
    paw(c, 23+2*cos(tau*u), 32+3*wave, -36+wave*8, .97)
    c.restore()
    for i, (x, y, radius) in enumerate(((163,57,6.6), (187,42,8.2), (216,32,10))):
        t = (u - i*.14) % 1
        a = smooth(t/.1)*smooth((.68-t)/.16)
        if a < .01:
            continue
        r = radius * (.52 + .48*a + .13*pulse(t,.11,.05))
        y += 6*(1-a) - 2.8*sin(tau*t)
        oval(c, x, y, r+1.5, r+1.5, 0x60C7FF, .64*a, blur=5)
        oval(c, x, y, r, r, 0xE7FCFF, a)


def keyboard(c, beats):
    oval(c, 128, 222, 95, 10, 0x060B23, .95, blur=6)
    deck = path(53,166, (203,166), (210,166,213,173), (229,209),
                (232,218,221,218), (35,218), (24,218,27,209), (43,173), (46,166,53,166)).close()
    c.save()
    c.translate(0, 9)
    c.drawPath(deck, paint(0x293889))
    c.drawPath(deck, paint(0x6472D7, 1, 2))
    c.restore()
    c.drawPath(deck, paint(linear((0,166),(0,218),0x23356A,0x162143)))
    c.drawPath(deck, paint(linear((0,165),(0,216),0x95DEFF,0x7384FA), 1, 3))
    for row in range(3):
        y = 172 + row * 14
        span = 150 + row * 12
        count = 9
        for col in range(count):
            if row == 2 and col in (3,4,5,6):
                continue
            x = 128 - span/2 + span/count * col
            w = (span/count) * (5 if row == 2 and col == 2 else 1) - 3.5
            active = max((value for px, value in beats if abs(px-x-w/2) < 12), default=0) if row < 2 else 0
            key = 0x80A0F4 if row == 0 else (0x617CDE if row == 1 else 0x8498FF)
            box(c, x, y+2.6, w, 9, 2.7, 0x374898)
            box(c, x, y+active*2, w, 8, 2.5, key)
            if active > .01:
                box(c, x-2, y, w+4, 12, 3, 0x2FE3FF, active, blur=5)
                box(c, x, y+active*2, w, 8, 2.5, 0xBCFFFF, active)
    box(c, 198, 220, 14, 3, 1.5, 0x70F4FF)


def typing(c, u):
    angle = tau*u
    # Each hand strikes three times. The head follows the impacts with a delay.
    x = 128+3*sin(angle)
    y = 115+2.7*cos(6*angle-.5)+2*sin(angle)
    c.save()
    c.translate(x,y)
    c.rotate(2.2*sin(3*angle-.2))
    cloud(c, u)
    expression(c, 'typing', u, 0)
    c.restore()
    hands = []
    for i, side in enumerate((-1,1)):
        beat = (3*u + .5*i) % 1
        strike = (.5+.5*cos(tau*beat))**2
        light = (.5+.5*cos(tau*(beat-.07)))**4
        px = x + side*(42 + 12*cos(2*angle+1.3*i))
        py = 142 + 28*strike
        arm = path(x+side*68,y+17, (x+side*81,y+48,px+side*17,py+5,px,py))
        c.drawPath(arm, paint(0x122768,.92,25))
        c.drawPath(arm, paint(linear((0,125),(0,166),0x64C9FF,0x5360F3),1,20))
        hands.append((px,py,side,strike,light,beat))
    keyboard(c, [(h[0],h[4]) for h in hands])
    for px,py,side,strike,light,beat in hands:
        oval(c, px, 178, 18, 7, 0x0C1E55, .54, blur=3)
        if light > .05:
            oval(c, px, 181, 24, 9, 0x4FF8FF, .69*light, blur=8)
        paw(c, px, py, -side*(14+10*(1-strike)), 1.04, 1-.17*strike)
        pop = sin(pi*clamp(beat/.36))
        if pop > .01:
            for dx, dy in ((24, -23), (34, -12)):
                a = (px+side*(dx + beat*15), 168+dy-12*beat)
                b = (a[0]+side*6, a[1]+dy*.32)
                line(c, a, b, 0xB9FCFF, 3, pop)


def sleeping(c, u):
    breath = .5-.5*cos(tau*u)
    oval(c, 128, 213, 82, 12, 0x10133C, .86, blur=4)
    c.save()
    # Anchor the base of the body while the upper lobes rise and fall.
    c.translate(122, 207)
    c.scale(1.055-.044*breath, .86+.096*breath)
    c.translate(0, -59)
    c.rotate(-5 + 2*breath)
    cloud(c, u)
    expression(c, 'sleeping', u, breath)
    c.restore()
    for i in (-1, 1):
        paw(c, 123+i*(44+1.5*breath), 199+i*2, -i*8, 1.12, .81+.05*breath)
    for i in range(3):
        a = (u + i/3 + .14) % 1
        alpha = smooth(a/.15)*smooth((1-a)/.19)
        size = 5.2+8.8*a
        c.save()
        c.translate(166+55*a+5*sin(a*tau), 102-83*a)
        c.rotate(8-13*a)
        z = path(-size*.84, -size, (size*.84,-size), (-size*.84,size), (size*.84,size))
        c.drawPath(z, paint(0x72A5FF, .5*alpha, size*.64, blur=4))
        c.drawPath(z, paint(0xCDF0FF, alpha, size*.4))
        c.restore()


def render(scene, u):
    surface = sk.Surface(SIZE*SCALE, SIZE*SCALE)
    c = surface.getCanvas()
    c.clear(0)
    c.scale(SCALE, SCALE)
    backdrop(c, scene)
    glints(c, scene, u)
    actions = {"thinking": thinking, "typing": typing, "sleeping": sleeping}
    actions[scene](c, u)
    array = surface.makeImageSnapshot().toarray(colorType=sk.ColorType.kRGBA_8888_ColorType)
    return Image.fromarray(array).resize((SIZE, SIZE), Image.Resampling.LANCZOS)


def save(scene):
    count = FRAMES[scene]
    frames = [render(scene, i/count) for i in range(count)]
    # A shared adaptive palette stops the background from flickering.
    samples = np.vstack([np.asarray(f.convert("RGB")) for f in frames[::6]])
    ref = Image.fromarray(samples).quantize(colors=255, method=Image.Quantize.MEDIANCUT)
    palette = ref.getpalette()[:765]+[0,0,0]
    results = []
    for frame in frames:
        img = frame.convert("RGB").quantize(palette=ref, dither=Image.Dither.NONE)
        indices = np.array(img)
        indices[np.asarray(frame.getchannel("A")) < 128] = 255
        out = Image.fromarray(indices)
        out.putpalette(palette)
        results.append(out)
    destination = Path(__file__).with_name(scene+".gif")
    results[0].save(destination, save_all=True, append_images=results[1:], loop=0,
                    duration=50, disposal=1, transparency=255, optimize=True)
    with Image.open(destination) as check:
        assert check.n_frames == count and check.info["loop"] == 0 and check.size == (SIZE, SIZE)
        print(scene, count, "frames,", destination.stat().st_size, "bytes", flush=True)


if __name__ == "__main__":
    for name in sys.argv[1:] or FRAMES:
        save(name)
