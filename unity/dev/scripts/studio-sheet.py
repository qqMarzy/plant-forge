# Контактный лист вида: стадии, зёрна, ракурсы и крупные планы, LOD. python3 sheet.py <src_dir> <id> <tag> <out.jpg> [width]
import sys, os
from PIL import Image, ImageDraw, ImageFont
src, sid, tag, out = sys.argv[1:5]
W = int(sys.argv[5]) if len(sys.argv) > 5 else 2400
F = '/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf'
FB = '/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf'
names = {'succulent': 'Эхеверия', 'daisy': 'Ромашка', 'tomato': 'Томат'}
def load(what):
    p = os.path.join(src, f'{sid}-{tag}-{what}.png')
    return Image.open(p).convert('RGB') if os.path.exists(p) else None
pad = max(6, W // 300); fs = max(14, W // 90)
font = ImageFont.truetype(F, fs); fontb = ImageFont.truetype(FB, int(fs * 1.4))
rows = []
def label(img, text):
    d = ImageDraw.Draw(img)
    x, y = pad, pad
    tw = d.textlength(text, font=font)
    d.rectangle([x - 4, y - 2, x + tw + 6, y + fs + 6], fill=(30, 30, 32))
    d.text((x, y), text, fill=(235, 235, 235), font=font)
    return img
def strip(imgs, caps, h=None):
    imgs = [i for i in imgs if i is not None]
    if not imgs: return None
    n = len(imgs)
    cw = (W - pad * (n - 1)) // n
    ims = []
    for im, c in zip(imgs, caps):
        r = cw / im.width
        im = im.resize((cw, int(im.height * r)), Image.LANCZOS)
        ims.append(label(im, c) if c else im)
    hh = max(i.height for i in ims)
    s = Image.new('RGB', (W, hh), (24, 24, 26))
    x = 0
    for i in ims: s.paste(i, (x, 0)); x += cw + pad
    return s
st = load('stages')
if st:
    st = st.resize((W, int(st.height * W / st.width)), Image.LANCZOS)
    d = ImageDraw.Draw(st)
    for k, t in enumerate(['0 %', '10 %', '25 %', '50 %', '75 %', '100 %']):
        x = int((k + 0.5) * W / 6) - 30
        d.rectangle([x - 4, st.height - fs - 12, x + 70, st.height - 4], fill=(30, 30, 32)); d.text((x, st.height - fs - 9), t, fill=(235, 235, 235), font=font)
    rows.append(('Рост, зерно 7', st))
se = load('seeds')
if se:
    se = se.resize((W, int(se.height * W / se.width)), Image.LANCZOS)
    d = ImageDraw.Draw(se)
    for k, t in enumerate(['#1', '#7', '#12', '#23', '#42', '#77']):
        x = int((k + 0.5) * W / 6) - 20
        d.rectangle([x - 4, se.height - fs - 12, x + 50, se.height - 4], fill=(30, 30, 32)); d.text((x, se.height - fs - 9), t, fill=(235, 235, 235), font=font)
    rows.append(('Шесть экземпляров (зёрна), взрослые', se))
r3 = strip([load('a0'), load('a90'), load('top'), load('close'), load('close2')], ['спереди', 'сбоку', 'сверху', 'крупно', 'крупно 2'])
if r3: rows.append(('Взрослое растение: ракурсы и крупный план', r3))
r4 = strip([load(f'lod{i}') for i in range(4)], ['LOD0', 'LOD1', 'LOD2', 'LOD3'])
if r4: rows.append(('Уровни детализации с одной точки', r4))
th = fs * 2 + pad * 2
H = sum(r.height + th for _, r in rows) + th + pad
sheet = Image.new('RGB', (W, H), (24, 24, 26))
d = ImageDraw.Draw(sheet)
d.text((pad, pad), f'{names.get(sid, sid)} — {tag}', fill=(255, 255, 255), font=fontb)
y = th + pad
for cap, r in rows:
    d.text((pad, y + pad // 2), cap, fill=(200, 200, 200), font=font)
    y += th
    sheet.paste(r, (0, y)); y += r.height
sheet.save(out, quality=88)
print(out, sheet.size)
