# Образцы листьев для проверки генератора 0.7: короткий черенок и один лист на верхушке.
# Пишет unity/dev/PFDev/Variants/Листья/<имя>.plant (id leaf-<ключ>) и задание стенда stand-jobs/leaf-gallery.json
# (на ПК задание кладётся в PFDev/jobs/, запуск — invoke PFDev.Stand Run leaf-gallery).
import json, os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '..', 'PFDev', 'Variants', 'Листья') + os.sep
JOBS = os.path.join(HERE, '..', 'stand-jobs') + os.sep
os.makedirs(OUT, exist_ok=True)

GREEN = dict(color='#3f6a32', colorLight='#7fa060', colorYoung='#8db560')

def specimen(key, name, leaf, angle=72, stem=0.10):
    p = dict(attach='tip', count=1, angle=angle, length=0.34, petiole=0.32, petioleWidth=0.0032,
             width=0.4, widest=0.4, pointy=0.5, thickness=0.02, fold=0.0, droop=6, curl=0.0, wave=0.0,
             veins=0.6, delay=0, duration=1.0, sway=0.0, **GREEN)
    p.update(leaf)
    return {
        'format': 'plant-forge/species@1', 'id': 'leaf-' + key, 'name': 'Лист · ' + name,
        'about': 'Образец листа для проверки генератора 0.7',
        'root': {'id': key + '-st', 'type': 'axis', 'name': 'Черенок',
                 'params': dict(length=stem, internodes=1, thickness=0.008, tip=0.7, cap=0.3, curvature=0, gravity=0,
                                delay=0, duration=1, colorBase='#55703c', color='#5f7a42', colorYoung='#7a9550', sway=0),
                 'children': [{'id': key + '-lf', 'type': 'leaf', 'name': 'Лист', 'params': p, 'children': []}]},
    }

G = [
 ('tomato', 'простой (томат)', dict(width=0.44, widest=0.4, pointy=0.55, teeth=7, teethDepth=0.17, lobes=2, lobeDepth=0.14, petiole=0.1)),
 ('cordate', 'сердцевидный', dict(width=0.42, widest=0.32, pointy=0.5, heart=0.6, sinus=0.25, acumen=0.4)),
 ('sagittate', 'стреловидный', dict(width=0.36, widest=0.25, pointy=0.6, heart=0.8, heartShape=0.8, heartAngle=10, sinus=0.35)),
 ('hastate', 'копьевидный', dict(width=0.25, widest=0.25, pointy=0.6, heart=0.6, heartShape=0.7, heartAngle=70, sinus=0.5)),
 ('peltate', 'щитовидный', dict(width=0.5, widest=0.45, pointy=0.1, heart=0.9, sinus=0.0, bladeAngle=80, petiole=0.45), 8),
 ('maple', 'клён', dict(width=0.32, widest=0.45, pointy=0.75, palm=2, palmSpread=95, palmDepth=0.55, palmLen=0.75, heart=0.3, sinus=0.6, teeth=9, teethDepth=0.25)),
 ('ivy', 'плющ', dict(width=0.35, widest=0.4, pointy=0.5, palm=1, palmSpread=70, palmDepth=0.35, palmLen=0.6, heart=0.5, sinus=0.3)),
 ('fig', 'инжир', dict(width=0.3, widest=0.55, pointy=0.3, palm=1, palmSpread=55, palmDepth=0.8, palmLen=0.85, heart=0.25, sinus=0.5)),
 ('monstera', 'монстера', dict(width=0.46, widest=0.42, pointy=0.35, acumen=0.25, heart=0.6, sinus=0.2, splits=8, splitDepth=0.7,
                               splitWidth=0.22, holes=6, holeSize=0.45, holePos=0.22, holeLen=0.65, veinAngle=64, veinCurve=0.35, cutJitter=0.4,
                               relief=0.4, color='#2f5a2a', colorLight='#5f8a4a')),
 ('philo', 'филодендрон', dict(width=0.42, widest=0.4, pointy=0.4, heart=0.7, sinus=0.3, splits=11, splitDepth=0.85, splitWidth=0.5,
                               veinAngle=55, veinCurve=0.5, cutJitter=0.3)),
 ('adansonii', 'монстера Адансона', dict(width=0.3, widest=0.4, pointy=0.55, acumen=0.4, heart=0.3, sinus=0.4, holes=6, holeSize=0.7,
                                          holePos=0.45, holeLen=0.9, veinAngle=55, cutJitter=0.3)),
 ('religiosa', 'фикус священный', dict(width=0.4, widest=0.3, pointy=0.5, heart=0.4, sinus=0.5, acumen=1.0, veinCount=10, veinAngle=60, relief=0.3)),
]

files = []
for e in G:
    key, name, leaf = e[0], e[1], e[2]
    ang = e[3] if len(e) > 3 else 72
    sp = specimen(key, name, leaf, angle=ang)
    fn = OUT + name + '.plant'
    json.dump(sp, open(fn, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    files.append(fn)

# задание: по сцене на лист, вид сверху целиком + крупно основание
scenes = []
for e in G:
    key = e[0]
    scenes.append({'look': 'gray', 'furniture': '', 'plants': [{'tag': 'l', 'species': 'leaf-' + key, 'x': 0, 'z': 0, 'seed': 7, 'growth': 1, 'on': 'floor', 'yaw': 0}],
                   'shots': [{'file': key + '-top', 'mode': 'fit', 'plant': 'l', 'yaw': 180, 'pitch': 80, 'fov': 35, 'margin': 1.05, 'w': 900, 'h': 900}]})
json.dump({'scenes': scenes}, open(JOBS + 'leaf-gallery.json', 'w', encoding='utf-8'), ensure_ascii=False)
print('\n'.join(files))
