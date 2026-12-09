# Листы приёмки 0.6.1: отдельные изображения с подписями
import os
from PIL import Image, ImageDraw, ImageFont
import sys
SRC=sys.argv[1] if len(sys.argv)>1 else 'src'; OUT=sys.argv[2] if len(sys.argv)>2 else '.'
F='/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf'; FB='/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf'
BG=(24,24,26)
def load(n, crop=None, zoom=None):
    im=Image.open(os.path.join(SRC,n+'.png')).convert('RGB')
    if crop:
        W,H=im.size; im=im.crop((int(crop[0]*W),int(crop[1]*H),int(crop[2]*W),int(crop[3]*H)))
    return im
def cell(im, w, cap, nearest=False):
    im=im.resize((w,int(im.height*w/im.width)), Image.NEAREST if nearest else Image.LANCZOS)
    if cap:
        d=ImageDraw.Draw(im); f=ImageFont.truetype(F, max(18,w//30))
        tw=d.textlength(cap,font=f); fs=f.size
        d.rectangle([8,8,18+tw,14+fs+6],fill=(28,28,30)); d.text((13,10),cap,fill=(240,240,240),font=f)
    return im
def sheet(name, title, rows, W=2400, note=None, rowcaps=None):
    pad=8; f=ImageFont.truetype(FB,34); fn=ImageFont.truetype(F,24)
    built=[]
    for r in rows:
        n=len(r); cw=(W-pad*(n-1))//n
        ims=[cell(load(x[0],x[2] if len(x)>2 else None), cw, x[1], nearest=(len(x)>3 and x[3])) for x in r]
        h=max(i.height for i in ims); row=Image.new('RGB',(W,h),BG); x=0
        for i in ims: row.paste(i,(x,0)); x+=cw+pad
        built.append(row)
    th=64; nh=40 if note else 0
    H=th+sum(b.height for b in built)+pad*(len(built))+nh
    S=Image.new('RGB',(W,H),BG); d=ImageDraw.Draw(S)
    d.text((16,14),title,fill=(245,245,245),font=f)
    y=th
    for b in built: S.paste(b,(0,y)); y+=b.height+pad
    if note: d.text((16,y+4),note,fill=(200,200,200),font=fn)
    S.save(os.path.join(OUT,name+'.jpg'),quality=88); print(name,S.size)

V=[('05','0.5'),('a','A = 0.6 (контроль)'),('b','B — умеренно'),('c','C — выразительно')]
EYE=(0.12,0.0,0.88,1.0)
sheet('01_томат_игровая_камера','Томат: камера игрока (рост глаз 1,68 м) — 2,2 м и 3 м, уютный стенд',
      [[(f't-cozy-{t}-eye',f'{c}, 2,2 м',EYE) for t,c in V],[(f't-cozy-{t}-3m',f'{c}, 3 м',(0.2,0.05,0.8,0.95)) for t,c in V]],
      note='0.5 и A — классический свет 0.6; B и C — новый материал. Одинаковые свет, камера, масштаб, зерно 7. Уровень детализации — автоматический, как в игре.')
sheet('02_томат_1.5м_0.5м','Томат: 1,5 м и 0,5 м',
      [[(f't-cozy-{t}-1.5m',f'{c}, 1,5 м',(0.08,0,0.92,1)) for t,c in V],[(f't-cozy-{t}-0.5m',f'{c}, 0,5 м') for t,c in V]])
sheet('03_томат_крупно','Томат крупно: плоды, листья, стебель',
      [[(f't-cozy-{t}-fruit' if t!='05' else 't-cozy-05-stem',f'{c}: плоды') for t,c in V],
       [(f't-cozy-{t}-leaf',f'{c}: листья') for t,c in V],
       [(f't-cozy-{t}-stem',f'{c}: стебель') for t,c in V]],
      note='У 0.5 автокамера крупного плана плода упёрлась в лист — вместо неё снимок стебля с плодами.')
sheet('04_томат_серый_стенд','Томат на нейтральном сером стенде',
      [[(f't-gray-{t}-eye',f'{c}, игрок 2,2 м',EYE) for t,c in V],[(f't-gray-{t}-1.5m',f'{c}, 1,5 м',(0.08,0,0.92,1)) for t,c in V],
       [(f't-gray-{t}-fruit' if t!='05' else 't-gray-05-stem',f'{c}: крупно') for t,c in V]])
G=(0.1,0.12,0.9,0.8)
sheet('05_экземпляры_уютный','Четыре экземпляра каждого варианта (зёрна 1, 7, 23, 42), игрок с 3,2 м',
      [[(f'g-cozy-{t}',c,G)] for t,c in V],W=2000)
sheet('06_экземпляры_серый','Четыре экземпляра (зёрна 1, 7, 23, 42), серый стенд',
      [[(f'g-gray-{t}',c,G)] for t,c in V],W=2000)
sheet('07_материал_A','Материал на форме A (0.6): классический свет → новый',
      [[('t-cozy-a-1.5m','классический',(0.15,0,0.85,1)),('m-cozy-a-new-1.5m','новый',(0.15,0,0.85,1))],
       [('t-cozy-a-fruit','классический: плоды'),('m-cozy-a-new-fruit','новый: плоды')],
       [('t-cozy-a-leaf','классический: листья'),('m-cozy-a-new-leaf','новый: листья')],
       [('t-cozy-a-stem','классический: стебель'),('m-cozy-a-new-stem','новый: стебель')]],W=2000,
      note='Форма и параметры вида те же — меняется только свет: блик, тень, френель, без придуманного свечения контура у глянца.')
sheet('08_материал_B','Материал на форме B: классический свет → новый (с параметрами «Поверхности» вида)',
      [[('m-cozy-b-classic-1.5m','классический',(0.15,0,0.85,1)),('t-cozy-b-1.5m','новый',(0.15,0,0.85,1))],
       [('m-cozy-b-classic-fruit','классический: плоды'),('t-cozy-b-fruit','новый: плоды')],
       [('m-cozy-b-classic-leaf','классический: листья'),('t-cozy-b-leaf','новый: листья')],
       [('m-cozy-b-classic-stem','классический: стебель'),('t-cozy-b-stem','новый: стебель')]],W=2000)
sheet('09_стадии_роста','Стадии роста: 15 % · 30 % · 50 % · 75 % · 100 %',
      [[(f'grow-{t}',c,(0.02,0.1,0.98,0.95))] for t,c in V[1:]],W=2200)
sheet('10_виды_вместе','Томат, ромашка, эхеверия, кактус вместе — уютный стенд',
      [[('all-cozy-old-player','было: A, эхеверия, ромашка, кактус — свет 0.6',(0.0,0.1,1,0.8)),('all-cozy-new-player','стало: B, эхеверия B, ромашка B, кактус — новый материал',(0.0,0.1,1,0.8))],
       [('all-cozy-old-near','было, ближе'),('all-cozy-new-near','стало, ближе')]],W=2400)
sheet('11_виды_вместе_серый','Четыре вида вместе — серый стенд',
      [[('all-gray-old-player','было',(0.1,0.1,0.9,0.85)),('all-gray-new-player','стало',(0.1,0.1,0.9,0.85))],
       [('all-gray-old-near','было, ближе'),('all-gray-new-near','стало, ближе')]],W=2400)
for sp,nm in (('e','Эхеверия'),('d','Ромашка')):
    sheet(f'1{2 if sp=="e" else 3}_{nm.lower()}',f'{nm}: как было (свет 0.6) и вариант B (новый материал)',
          [[(f'{sp}-old-cozy-close','было'),(f'{sp}-b-cozy-close','B'),(f'{sp}-old-gray-close','было, серый'),(f'{sp}-b-gray-close','B, серый')],
           [(f'{sp}-old-cozy-0.5m','было, 0,5 м'),(f'{sp}-b-cozy-0.5m','B, 0,5 м'),(f'{sp}-old-gray-0.5m','было, 0,5 м'),(f'{sp}-b-gray-0.5m','B, 0,5 м')],
           [(f'{sp}-old-cozy-player','было, игрок'),(f'{sp}-b-cozy-player','B, игрок'),(f'{sp}-old-gray-player','было, игрок'),(f'{sp}-b-gray-player','B, игрок')]])
def lodrow(t,c):
    r=[]
    for d,cr in ((2,(0.2,0.05,0.8,0.95)),(4,(0.32,0.2,0.68,0.8)),(8,(0.41,0.33,0.59,0.67)),(15,(0.455,0.41,0.545,0.59))):
        r.append((f'lod-{t}-d{d}',f'{c}: {d} м, {"LOD0" if d<8 else "LOD1"}',cr,True))
    return r
sheet('14_LOD_расстояния','Уровни детализации на реальных расстояниях (автовыбор), увеличено до пикселей экрана',
      [lodrow(t,c) for t,c in V[1:]],W=2400,
      note='Серый стенд (открытый). Камера игрока 1,68 м, 1600×1200. Кадр обрезан вокруг растения и увеличен без сглаживания. LOD2 включается с ~21 м.')
sheet('15_LOD_принудительно','Уровни детализации LOD0–3 с одной точки (1,6 м)',
      [[(f'lod-{t}-L{l}',f'{c}: LOD{l}',(0.15,0.0,0.85,1.0)) for l in range(4)] for t,c in V[1:]],W=2400)
