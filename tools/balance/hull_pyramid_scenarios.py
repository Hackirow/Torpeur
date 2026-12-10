# Pyramide des coques (méthode JB, 10/12) : 3 exemplaires d'une catégorie contre k exemplaires de la catégorie
# inférieure, dans les deux rôles (la catégorie supérieure défend, puis attaque). Commandement neutralisé (armada).
import json, shutil, sys, os
src, dst = sys.argv[1], sys.argv[2]
if os.path.exists(dst): shutil.rmtree(dst)
shutil.copytree(src, dst)
P,E,C,K,B="patrol.ref2","escort.ref1","cruiser.ref1","carrier.ref2","battleship.ref1"
pairs={"E-P":(E,P,range(2,11)),"C-E":(C,E,range(3,13)),"K-C":(K,C,range(1,7)),"B-C":(B,C,range(3,11)),"B-K":(B,K,range(3,11))}
def cmd(t): return {"charisma":50,"squadron":50,"perception":50,"astrogation":50,"temperament":t}
def ships(d,n,x,h): return [{"design":d,"position":[x,(i-(n-1)/2)*14],"heading":h} for i in range(n)]
out=[]
for name,(up,low,ks) in pairs.items():
  for k in ks:
    for role in ("ud","ua"):  # ud : la catégorie supérieure défend ; ua : elle attaque
      att,dfn=((low,k),(up,3)) if role=="ud" else ((up,3),(low,k))
      out.append({"id":f"pyr.{name}.{k}.{role}","description":f"3 {up} contre {k} {low} ({role})",
        "durationHours":24,"roundSeconds":60,"seeds":300,"defender":1,"budget":None,
        "map":{"exitPoints":[[-80,0]],"exitRadius":20},"emergence":{"side":0,"center":[0,0],"radius":30},
        "squadrons":[
          {"id":0,"side":0,"echelon":"Armada","doctrine":"standard","commander":cmd("Bold"),"mission":"Engage","waypoints":[],"ships":ships(att[0],att[1],0,0)},
          {"id":1,"side":1,"echelon":"Armada","doctrine":"standard","commander":cmd("Prudent"),"mission":"Defend","waypoints":[[300,0]],"ships":ships(dfn[0],dfn[1],300,180)}]})
p=os.path.join(dst,"scenarios.json"); d=json.load(open(p)); d["scenarios"]+=out; json.dump(d,open(p,"w"),ensure_ascii=False,indent=1)
print(len(out))
