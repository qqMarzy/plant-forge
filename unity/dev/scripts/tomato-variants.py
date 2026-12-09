# Варианты томата B и C из пресета 0.6 (A): только параметры и части общего генератора
import json, copy
import os
HERE=os.path.dirname(os.path.abspath(__file__))
SRC=os.path.join(HERE,'../PFDev/Variants/Томат A (0.6).plant')  # пресет 0.6 (в пакете с 0.6.1-preview.2 — новый томат)
OUT=os.path.join(HERE,'../PFDev/Variants/')
A=json.load(open(SRC))
def walk(p,f):
    f(p)
    for c in p.get('children',[]): walk(c,f)
def parts(sp,name):
    out=[]; walk(sp['root'],lambda p: out.append(p) if p.get('name')==name else None); return out
def setp(sp,name,**kv):
    ps=parts(sp,name); assert ps, name
    for p in ps:
        for k,v in kv.items():
            if v is None: p['params'].pop(k,None)
            else: p['params'][k]=v
def setfirst(sp,name,**kv):
    p=parts(sp,name)[0]
    for k,v in kv.items(): p['params'][k]=v
def drop(sp,name):
    walk(sp['root'],lambda p: p.__setitem__('children',[c for c in p.get('children',[]) if c.get('name')!=name]))
def ren_ids(p,suffix):
    walk(p,lambda q: q.__setitem__('id',q['id']+suffix))

LEAF=dict(color="#4d7a36",colorLight="#93b868",colorYoung="#86b04f",soft=0.35,sheen=0.06,colorVar=0.35,shade=0.55)
STEM=dict(colorBase="#5f763a",color="#708c45",colorYoung="#93b05a",sheen=0.12,soft=0.15,shade=0.45)

def apex(sp,length,angle):
    # верхушка: пара молодых сложных листьев на самом кончике — макушка не торчит голой палкой
    main=parts(sp,'Сложный лист')[0]
    a=copy.deepcopy(main); a['name']='Верхушка'; ren_ids(a,'-apex')
    a['params'].update({"attach":"tip","count":2,"angle":{"v":angle,"var":0.1},"length":{"v":length,"var":0.12},"delay":0.0,"duration":1.6})
    for k in ('from','to','perNode','turn','skip'): a['params'].pop(k,None)
    a['params']['turn']=137.5
    sp['root']['children'].insert(2,a)

def variant_B():
    sp=copy.deepcopy(A); sp['id']='tomato-b'; sp['name']='Томат B'
    sp['about']='Томат, вариант B — умеренная стилизация: цельный силуэт, крупные листочки, толще стебли, плоды крупнее, мягкие материалы'
    sp['root']['params'].update({"length":1.15,"thickness":0.017,"tip":0.5,"spacing":-0.15,"curvature":{"v":10,"var":0.08},"gravity":0.22,"wobble":6,"nod":16,**STEM})
    drop(sp,'Мелкие листочки')
    setp(sp,'Сложный лист',thickness=0.0055,internodes=4,gravity=-0.4,nod=22,shade=0.4,sheen=0.1)
    setp(sp,'Листочки',**{"from":0.18,"to":0.82},length={"v":0.125,"var":0.12,"curve":[[0,0.8],[1,1]]},width=0.46,widest=0.4,pointy=0.55,
         petiole=0.07,petioleWidth=0.0024,fold=0.18,droop={"v":24,"var":0.18},curl=0.06,wave=0.15,teeth=7,teethDepth=0.17,lobes=2,lobeDepth=0.15,
         veins=0.6,irregular=0.5,**LEAF)
    setp(sp,'Верхний листочек',length=0.14,width=0.44,teeth=8,teethDepth=0.17,lobes=2,lobeDepth=0.16,wave=0.15,**LEAF)
    # побочные побеги: листья проще (две пары) — меньше мелочи, дешевле
    sh=parts(sp,'Пасынки')[0]
    for c in sh['children']:
        if c['name']=='Сложный лист': c['params'].update({"internodes":3,"length":{"v":0.26,"var":0.12,"curve":[[0,0.85],[1,0.65]]}})
    setp(sp,'Кисть',**{"from":0.3,"to":0.88},skip=0.4,angle={"v":74,"var":0.06},length=0.15,internodes=4,thickness=0.0052,wobble=10,
         colorBase="#647a3e",color="#77914b",sheen=0.12)
    setp(sp,'Цветки',**{"from":0.1},count=4,angle={"v":55,"var":0.08},turn=150,size=0.014,petals=5,width=0.16,open={"v":120,"var":0.04},
         curl=-14,center=0.0035,centerHeight=2.2,sepalSize=0.72,stalk=0.022,soft=0.4)
    setp(sp,'Томат',size={"v":0.03,"var":0.1,"curve":[[0,1.05],[1,0.88]]},elong=0.9,lobes=5,lobeDepth=0.03,dent=0.32,stalk=0.008,hang=0.9,
         calyx=5,calyxSize=0.6,ripenDelay=3.8,ripen=3.0,unripe="#6c9b3e",ripe="#d33a24",turn=0.7,turnColor="#e99430",stalkColor="#5f8a3c",
         gloss=0.72,sharp=0.82,soft=0.45,colorVar=0.5,shade=0.35)
    setp(sp,'Пасынки',**{"from":0.15,"to":0.65},skip=0.45,angle={"v":45,"var":0.06},thickness=0.012,**STEM)
    apex(sp,0.17,32)
    return sp

def variant_C():
    sp=variant_B(); sp['id']='tomato-c'; sp['name']='Томат C'
    sp['about']='Томат, вариант C — выразительная стилизация: реже и крупнее листья, сильные дуги, крупные плоды в кистях снаружи листвы'
    sp['root']['params'].update({"length":1.1,"thickness":0.02,"internodes":10,"curvature":{"v":16,"var":0.1},"wobble":9,"colorBase":"#5a7436","color":"#6a8a40"})
    for c in parts(sp,'Сложный лист'):
        if c['params'].get('internodes')==4:
            c['params'].update({"internodes":3,"thickness":0.0057,"gravity":-0.6,"nod":26,"curvature":{"v":34,"var":0.1},
                                "length":{"v":0.46,"var":0.1,"curve":[[0,0.6],[0.35,1],[1,0.66]]}})
    LC=dict(LEAF,color="#3f7a2c",colorLight="#8cc062",colorYoung="#8cc055",colorVar=0.45,shade=0.6)
    setp(sp,'Листочки',length={"v":0.15,"var":0.1,"curve":[[0,0.82],[1,1]]},width=0.5,widest=0.42,pointy=0.5,teeth=6,teethDepth=0.2,lobes=2,lobeDepth=0.22,
         wave=0.1,droop={"v":26,"var":0.15},**{"from":0.25,"to":0.75},**LC)
    setp(sp,'Верхний листочек',length=0.17,width=0.48,teeth=6,teethDepth=0.2,lobes=2,lobeDepth=0.24,wave=0.1,**LC)
    setp(sp,'Пасынки',skip=0.55,length={"v":0.4,"var":0.15},curvature=26)
    setp(sp,'Кисть',angle={"v":80,"var":0.06},length=0.15,internodes=3,skip=0.3,thickness=0.0055,curvature=40,sag=1)
    setp(sp,'Цветки',count=3,size=0.016,width=0.17,stalk=0.026,sepalSize=0.8)
    setp(sp,'Томат',size={"v":0.033,"var":0.1,"curve":[[0,1.04],[1,0.9]]},calyxSize=0.68,ripe="#dd3a22",gloss=0.78,sharp=0.85,colorVar=0.55,shade=0.4)
    setp(sp,'Верхушка',length={"v":0.18,"var":0.12})
    return sp

for v in (variant_B(), variant_C()):
    fn=OUT+v['name']+'.plant'
    json.dump(v,open(fn,'w'),ensure_ascii=False,indent=2)
    print('wrote',fn)
