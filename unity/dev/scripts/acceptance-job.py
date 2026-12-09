import json
V=[('05','tomato-05','classic'),('a','tomato','classic'),('b','tomato-b',''),('c','tomato-c','')]
SC=[]
def S(look,plants,shots,furniture=""):
    SC.append({"look":look,"furniture":furniture,"plants":plants,"shots":shots})
def P(tag,sp,mat='',x=0,z=0,seed=7,growth=1,on='floor',yaw=0):
    return {"tag":tag,"species":sp,"material":mat,"x":x,"z":z,"seed":seed,"growth":growth,"on":on,"yaw":yaw}
W,H=1600,1200
def single_shots(pre):
    return [
     {"file":f"{pre}-eye","mode":"orbit","plant":"t","dist":2.2,"height":1.68,"yaw":180,"aim":0.5,"fov":60,"w":W,"h":H},
     {"file":f"{pre}-3m","mode":"orbit","plant":"t","dist":3.0,"height":1.68,"yaw":180,"aim":0.5,"fov":60,"w":W,"h":H},
     {"file":f"{pre}-1.5m","mode":"orbit","plant":"t","dist":1.5,"height":-1,"yaw":180,"aim":0.55,"fov":55,"w":W,"h":H},
     {"file":f"{pre}-0.5m","mode":"orbit","plant":"t","dist":0.5,"height":-1,"yaw":180,"aim":0.6,"fov":55,"w":W,"h":H},
     {"file":f"{pre}-fruit","mode":"part","plant":"t","part":"Томат","pick":"front","radius":0.13,"yaw":200,"pitch":8,"fov":35,"w":W,"h":H},
     {"file":f"{pre}-leaf","mode":"part","plant":"t","part":"Листочки","pick":"front","radius":0.16,"yaw":160,"pitch":14,"fov":35,"w":W,"h":H},
     {"file":f"{pre}-stem","mode":"orbit","plant":"t","dist":0.45,"height":-1,"yaw":200,"aim":0.24,"fov":45,"w":W,"h":H}]
# 1. варианты томата: одиночные, оба стенда
for look in ('cozy','gray'):
    for tag,sp,mat in V: S(look,[P('t',sp,mat)],single_shots(f"t-{look}-{tag}"))
# 2. материал: та же форма, классический и новый свет
S('cozy',[P('t','tomato','')],single_shots("m-cozy-a-new")[2:])
S('cozy',[P('t','tomato-b','classic')],single_shots("m-cozy-b-classic")[2:])
# 3. экземпляры: 4 зерна
for look in ('cozy','gray'):
    for tag,sp,mat in V:
        pl=[P(f"s{s}",sp,mat,x=x,seed=s) for s,x in zip([1,7,23,42],[-1.35,-0.45,0.45,1.35])]
        S(look,pl,[{"file":f"g-{look}-{tag}","mode":"look","pos":[0,1.68,3.2],"target":[0,0.62,0],"fov":60,"w":2000,"h":1100}])
# 4. стадии роста
for tag,sp,mat in V[1:]:
    # камера смотрит вдоль −Z: +X слева, поэтому младшие — с плюса, чтобы рост шёл слева направо
    pl=[P(f"g{i}",sp,mat,x=x,growth=g) for i,(g,x) in enumerate(zip([0.15,0.3,0.5,0.75,1.0],[1.7,0.85,0,-0.85,-1.7]))]
    S('cozy',pl,[{"file":f"grow-{tag}","mode":"look","pos":[0,1.25,2.9],"target":[0,0.6,0],"fov":52,"w":2200,"h":1100}])
# 5. виды вместе
def together(look,tom,eche,dai,mat,name):
    if look=='cozy':
        pl=[P('tom',tom,mat,x=-1.85,z=0.15),P('dai',dai,mat,x=-0.8,on='bench'),P('ech',eche,mat,x=-0.15,on='bench'),P('cac','cactus',mat,x=0.5,on='bench')]
        sh=[{"file":f"{name}-player","mode":"look","pos":[-0.65,1.68,2.8],"target":[-0.65,0.6,0],"fov":60,"w":2000,"h":1200},
            {"file":f"{name}-near","mode":"look","pos":[-0.5,1.05,1.45],"target":[-0.5,0.55,0],"fov":55,"w":2000,"h":1200}]
        S(look,pl,sh,"bench")
    else:
        pl=[P('tom',tom,mat,x=-0.95),P('dai',dai,mat,x=-0.15),P('ech',eche,mat,x=0.38),P('cac','cactus',mat,x=0.85)]
        sh=[{"file":f"{name}-player","mode":"look","pos":[0,1.68,2.6],"target":[0,0.45,0],"fov":60,"w":2000,"h":1200},
            {"file":f"{name}-near","mode":"look","pos":[0.05,0.95,1.35],"target":[0.05,0.28,0],"fov":55,"w":2000,"h":1200}]
        S(look,pl,sh)
together('cozy','tomato-b','succulent-b','daisy-b','','all-cozy-new')
together('cozy','tomato','succulent','daisy','classic','all-cozy-old')
together('gray','tomato-b','succulent-b','daisy-b','','all-gray-new')
together('gray','tomato','succulent','daisy','classic','all-gray-old')
# 6. эхеверия и ромашка: как было и вариант B
for look in ('cozy','gray'):
    for tag,sp,mat in (('e-old','succulent','classic'),('e-b','succulent-b',''),('d-old','daisy','classic'),('d-b','daisy-b','')):
        small=tag.startswith('e')
        S(look,[P('t',sp,mat)],[
         {"file":f"{tag}-{look}-close","mode":"fit","plant":"t","yaw":200,"pitch":38 if small else 14,"margin":1.15,"fov":35,"w":W,"h":H},
         {"file":f"{tag}-{look}-0.5m","mode":"orbit","plant":"t","dist":0.5,"height":0.45 if small else -1,"yaw":180,"aim":0.5,"fov":50,"w":W,"h":H},
         {"file":f"{tag}-{look}-player","mode":"orbit","plant":"t","dist":1.1 if small else 1.5,"height":1.68,"yaw":180,"aim":0.5,"fov":60,"w":W,"h":H}])
# 7. уровни детализации на реальных расстояниях и принудительно с 3 м
for tag,sp,mat in V[1:]:
    sh=[{"file":f"lod-{tag}-d{d}","mode":"orbit","plant":"t","dist":d,"height":1.68,"yaw":180,"aim":0.5,"fov":60,"w":W,"h":H} for d in (2,4,8,15)]
    sh+=[{"file":f"lod-{tag}-L{l}","mode":"orbit","plant":"t","dist":1.6,"height":-1,"yaw":180,"aim":0.5,"fov":50,"lod":l,"w":W,"h":H} for l in range(4)]
    S('cozy',[P('t',sp,mat)],sh)
json.dump({"scenes":SC},open(__import__('sys').argv[1] if len(__import__('sys').argv)>1 else 'acc.json','w'),ensure_ascii=False,indent=1)
print(len(SC),'scenes',sum(len(s['shots']) for s in SC),'shots')
