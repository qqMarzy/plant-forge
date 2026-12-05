# До/после для вида: python3 compare.py <before_dir> <after_dir> <id> <out.jpg> [width]
import sys, os
from PIL import Image, ImageDraw, ImageFont
bdir, adir, sid, out = sys.argv[1:5]
W = int(sys.argv[5]) if len(sys.argv) > 5 else 2400
F = ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf', max(16, W // 85))
FB = ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf', max(22, W // 55))
names = {'succulent': 'Эхеверия', 'daisy': 'Ромашка', 'tomato': 'Томат'}
pad = max(6, W // 300); fs = F.size
def img(d, tag, w):
    p = os.path.join(d, f'{sid}-{tag}-{w}.png')
    return Image.open(p).convert('RGB')
def label(im, t, col=(30, 30, 32)):
    d = ImageDraw.Draw(im); tw = d.textlength(t, font=F)
    d.rectangle([pad - 4, pad - 2, pad + tw + 6, pad + fs + 8], fill=col); d.text((pad, pad), t, fill=(240, 240, 240), font=F)
    return im
def row(ims, caps, crop=None):
    n = len(ims); cw = (W - pad * (n - 1)) // n; res = []
    for im, c in zip(ims, caps):
        if crop: im = im.crop((0, int(im.height * crop[0]), im.width, int(im.height * crop[1])))
        im = im.resize((cw, int(im.height * cw / im.width)), Image.LANCZOS); res.append(label(im, c) if c else im)
    h = max(i.height for i in res); s = Image.new('RGB', (W, h), (24, 24, 26)); x = 0
    for i in res: s.paste(i, (x, 0)); x += cw + pad
    return s
def wide(im, t, crop, marks=None):
    im = im.crop((0, int(im.height * crop[0]), im.width, int(im.height * crop[1]))).resize((W, int(W * im.height * (crop[1] - crop[0]) / im.width)), Image.LANCZOS)
    label(im, t)
    if marks:
        d = ImageDraw.Draw(im)
        for k, m in enumerate(marks):
            x = int((k + 0.5) * W / len(marks)) - 25
            d.rectangle([x - 4, im.height - fs - 12, x + d.textlength(m, font=F) + 6, im.height - 4], fill=(30, 30, 32)); d.text((x, im.height - fs - 9), m, fill=(235, 235, 235), font=F)
    return im
crop = (0.22, 0.86) if sid == 'succulent' else (0.18, 0.82)
st = ['0 %', '10 %', '25 %', '50 %', '75 %', '100 %']; se = ['#1', '#7', '#12', '#23', '#42', '#77']
rows = [
    ('Взрослое растение, зерно 7: спереди, сбоку, сверху — ДО (слева) и ПОСЛЕ (справа)',
     row([img(bdir, 'before', 'a0'), img(bdir, 'before', 'top'), img(adir, 'after', 'a0'), img(adir, 'after', 'top')], ['до · спереди', 'до · сверху', 'после · спереди', 'после · сверху'])),
    ('Крупный план характерных органов — ДО (слева) и ПОСЛЕ (справа)',
     row([img(bdir, 'before', 'close'), img(bdir, 'before', 'close2'), img(adir, 'after', 'close'), img(adir, 'after', 'close2')], ['до', 'до', 'после', 'после'])),
    ('Рост 0 → 100 %, зерно 7 — ДО', wide(img(bdir, 'before', 'stages'), 'до', crop, st)),
    ('Рост 0 → 100 %, зерно 7 — ПОСЛЕ', wide(img(adir, 'after', 'stages'), 'после', crop, st)),
    ('Шесть экземпляров (разные зёрна), взрослые — ДО', wide(img(bdir, 'before', 'seeds'), 'до', crop, se)),
    ('Шесть экземпляров (разные зёрна), взрослые — ПОСЛЕ', wide(img(adir, 'after', 'seeds'), 'после', crop, se)),
    ('Четыре уровня детализации с одной точки — ПОСЛЕ', row([img(adir, 'after', f'lod{i}') for i in range(4)], [f'LOD{i}' for i in range(4)])),
    ('Ракурсы ПОСЛЕ: 0°, 90°, 180°, 270°', row([img(adir, 'after', a) for a in ['a0', 'a90', 'a180', 'a270']], ['0°', '90°', '180°', '270°'])),
]
th = fs * 2 + pad * 2
H = sum(r.height + th for _, r in rows) + th + pad * 2
sheet = Image.new('RGB', (W, H), (24, 24, 26)); d = ImageDraw.Draw(sheet)
d.text((pad, pad), f'{names.get(sid, sid)}: до и после (Plant Forge 0.5 → 0.6, генератор 5 → 6)', fill=(255, 255, 255), font=FB)
y = th + pad * 2
for cap, r in rows:
    d.text((pad, y + pad // 2), cap, fill=(205, 205, 205), font=F); y += th
    sheet.paste(r, (0, y)); y += r.height
sheet.save(out, quality=86)
print(out, sheet.size)
