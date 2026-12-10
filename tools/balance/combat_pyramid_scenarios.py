# Pyramide des vaisseaux de combat (n° 776 à 778) : terrain neutre, sans défenseur, départ à 260 (au-delà des lanceurs),
# 3 exemplaires d'une catégorie (camp 0) contre k de la catégorie inférieure (camp 1). Commandement neutralisé (armada).
import json, shutil, sys, os
src, dst = sys.argv[1], sys.argv[2]
if os.path.exists(dst): shutil.rmtree(dst)
shutil.copytree(src, dst)
E,C,B="escort.ref1","cruiser.ref1","battleship.ref1"
pairs={"C-E":(C,E,range(4,10)),"B-C":(B,C,range(3,8)),"B-E":(B,E,range(7,15))}
def cmd(): return {"charisma":50,"squadron":50,"perception":50,"astrogation":50,"temperament":"Bold"}
def ships(d,n,x,h): return [{"design":d,"position":[x,(i-(n-1)/2)*14],"heading":h} for i in range(n)]
out=[]
for name,(up,low,ks) in pairs.items():
  for k in ks:
    out.append({"id":f"pyr2.{name}.{k}","description":f"3 {up} contre {k} {low}, terrain neutre",
      "durationHours":24,"roundSeconds":60,"seeds":300,"defender":None,"budget":None,
      "map":{"exitPoints":[[-150,0],[410,0]],"exitRadius":20},
      "squadrons":[
        {"id":0,"side":0,"echelon":"Armada","doctrine":"standard","commander":cmd(),"mission":"Engage","waypoints":[],"ships":ships(up,3,0,0)},
        {"id":1,"side":1,"echelon":"Armada","doctrine":"standard","commander":cmd(),"mission":"Engage","waypoints":[],"ships":ships(low,k,260,180)}]})
p=os.path.join(dst,"scenarios.json"); d=json.load(open(p)); d["scenarios"]+=out; json.dump(d,open(p,"w"),ensure_ascii=False,indent=1)
print(len(out))
