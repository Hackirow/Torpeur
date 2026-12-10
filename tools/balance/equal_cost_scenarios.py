# Génère des scénarios de mesure (fil TEST) dans un dossier de données à part.
import json, shutil, sys, os
src, dst = sys.argv[1], sys.argv[2]
if os.path.exists(dst): shutil.rmtree(dst)
shutil.copytree(src, dst)
def cmd(t): return {"charisma":50,"squadron":50,"perception":50,"astrogation":50,"temperament":t}
def ships(designs, x, heading, gap=12):
    return [{"design":d,"position":[x, i*gap],"heading":heading} for i,d in enumerate(designs)]
def sc(id, att, dfn, desc, seeds=1000, adoc="standard", ddoc="standard"):
    return {"id":id,"description":desc,"durationHours":24,"roundSeconds":60,"seeds":seeds,"defender":1,"budget":None,
      "map":{"exitPoints":[[-60,0],[360,5]],"exitRadius":20},"emergence":{"side":0,"center":[0,5],"radius":30},
      "squadrons":[
        {"id":0,"side":0,"doctrine":adoc,"commander":cmd("Bold"),"mission":"Engage","waypoints":[],"ships":ships(att,0,0)},
        {"id":1,"side":1,"doctrine":ddoc,"commander":cmd("Prudent"),"mission":"Defend","waypoints":[[300,5]],"ships":ships(dfn,300,180)}]}
P,E,C,K,B="patrol.ref2","escort.ref1","cruiser.ref1","carrier.ref2","battleship.ref1"
L=[
 sc("eq.miroir.E2",[E]*2,[E]*2,"Miroir : 2 escorteurs contre 2 escorteurs, avantage pur du rôle de défenseur"),
 sc("eq.miroir.P2",[P]*2,[P]*2,"Miroir : 2 patrouilleurs (indicatif, un patrouilleur ne plonge pas)"),
 sc("eq.miroir.C1",[C],[C],"Miroir : croiseur contre croiseur"),
 sc("eq.P4-def.E3",[E]*3,[P]*4,"Défense locale : 4 patrouilleurs (344) défendent contre 3 escorteurs (336)"),
 sc("eq.E3-def.P4",[P]*4,[E]*3,"Inverse (indicatif) : 3 escorteurs défendent contre 4 patrouilleurs"),
 sc("eq.C1-def.E2",[E]*2,[C],"Croiseur (219) défend contre 2 escorteurs (224)"),
 sc("eq.E2-def.C1",[C],[E]*2,"2 escorteurs (224) défendent contre un croiseur (219)"),
 sc("eq.C1-def.K1",[K],[C],"Croiseur (219) défend contre un porteur seul (213)"),
 sc("eq.K1-def.C1",[C],[K],"Porteur (213) défend contre un croiseur (219)"),
 sc("eq.B1-def.C2",[C]*2,[B],"Batailleur (443) défend contre 2 croiseurs (438)"),
 sc("eq.C2-def.B1",[B],[C]*2,"2 croiseurs (438) défendent contre un batailleur (443)"),
 sc("eq.P5-def.C2",[C]*2,[P]*5,"5 patrouilleurs (430) défendent contre 2 croiseurs (438)"),
 sc("eq.B1-def.E4",[E]*4,[B],"Batailleur (443) défend contre 4 escorteurs (448) : il doit y être moins efficace qu'en ligne (P54)"),
 sc("eq.E4-def.B1",[B],[E]*4,"4 escorteurs (448) défendent contre un batailleur (443)"),
 sc("eq.KE2-def.C2",[C]*2,[K,E,E],"Porteur escorté (213 + 224) défend contre 2 croiseurs (438), cible 50 à 60 % pour le porteur (P54)"),
 sc("eq.C2-def.KE2",[K,E,E],[C]*2,"2 croiseurs (438) défendent contre un porteur et 2 escorteurs (437)"),
]
path=os.path.join(dst,"scenarios.json")
d=json.load(open(path)); d["scenarios"]+=L; json.dump(d,open(path,"w"),ensure_ascii=False,indent=1)
print(len(L),"scénarios ajoutés")
