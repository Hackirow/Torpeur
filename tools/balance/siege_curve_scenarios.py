# Courbe de siège (n° 711, règle des 3 contre 1) : défense fixe contre k croiseurs, ratio de points attaquant / défenseur.
import json, shutil, sys, os
src, dst = sys.argv[1], sys.argv[2]
if os.path.exists(dst): shutil.rmtree(dst)
shutil.copytree(src, dst)
path=os.path.join(dst,"scenarios.json"); d=json.load(open(path))
base={s["id"]:s for s in d["scenarios"]}["siege.fort"]
def cmd(t): return {"charisma":50,"squadron":50,"perception":50,"astrogation":50,"temperament":t}
defs={"B":[("bastion.ref1",[300,0])],"F":[("fort.ref1",[300,0])],"C":[("citadelle.ref1",[300,0])],
      "C2B":[("citadelle.ref1",[300,0]),("bastion.ref1",[300,35]),("bastion.ref1",[300,-35])]}
out=[]
for name,stations in defs.items():
  for k in range(1,13):
    s=json.loads(json.dumps(base)); s["id"]=f"siege.{name}.C{k}"; s["description"]=f"{name} contre {k} croiseurs"
    att=s["squadrons"][0]; att["ships"]=[{"design":"cruiser.ref1","position":[0,(i-(k-1)/2)*15],"heading":0} for i in range(k)]
    att["echelon"]="Escadre"
    s["squadrons"][1]["ships"]=[{"design":dz,"position":p,"heading":90} for dz,p in stations]
    out.append(s)
d["scenarios"]+=out; json.dump(d,open(path,"w"),ensure_ascii=False,indent=1)
print(len(out),"scénarios ajoutés")
