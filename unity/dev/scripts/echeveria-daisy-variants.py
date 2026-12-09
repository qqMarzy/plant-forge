# Эхеверия B и Ромашка B: небольшие правки поверх текущих пресетов (сами пресеты не трогаем)
import json, copy
import os
HERE=os.path.dirname(os.path.abspath(__file__))
P=os.path.join(HERE,'../../com.qqmarzy.plantforge/Presets/')
OUT=os.path.join(HERE,'../PFDev/Variants/')
def walk(p,f):
    f(p)
    for c in p.get('children',[]): walk(c,f)
def setp(sp,name,**kv):
    n=[0]
    def f(p):
        if p['name']==name: p['params'].update(kv); n[0]+=1
    walk(sp['root'],f); assert n[0], name

e=json.load(open(P+'Эхеверия.plant')); e['id']='succulent-b'; e['name']='Эхеверия B'
e['about']='Эхеверия, вариант B — сочнее цвет, мягкие переходы, восковой налёт (бархат), мясистость (мягкость)'
for leaf in ('Листья розетки','Листья детки'):
    setp(e,leaf,color="#86a99d",colorLight="#d6e3da",colorYoung="#b5d0bb",tipColor="#cf6f80",tipAmount=0.14,edgeTint=0.75,
         soft=0.55,sheen=0.4,colorVar=0.2,shade=0.0)
json.dump(e,open(OUT+'Эхеверия B.plant','w'),ensure_ascii=False,indent=2)

d=json.load(open(P+'Ромашка.plant')); d['id']='daisy-b'; d['name']='Ромашка B'
d['about']='Ромашка, вариант B — чуть толще цветоносы, крупнее и выразительнее корзинки, заметнее жёлтый центр, мягкие лепестки'
setp(d,'Цветоносы',thickness=0.0046,sheen=0.1,colorVar=0.2)
setp(d,'Боковые цветоносы',thickness=0.004,sheen=0.1)
setp(d,'Корзинка',size={"v":0.027,"var":0.1},center=0.011,centerHeight=0.75,centerColor="#efb21f",soft=0.6,colorVar=0.15)
setp(d,'Корзинка побега',size={"v":0.021,"var":0.12},center=0.009,centerHeight=0.75,centerColor="#efb21f",soft=0.6,colorVar=0.15)
for leaf in ('Розетка','Листья стебля'): setp(d,leaf,soft=0.3,colorVar=0.25)
json.dump(d,open(OUT+'Ромашка B.plant','w'),ensure_ascii=False,indent=2)
print('ok')
