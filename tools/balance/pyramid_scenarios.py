# Pyramide des coques en terrain neutre (n° 776-778) : 3 exemplaires d'une catégorie contre k exemplaires de la
# catégorie inférieure, vaisseaux de combat seulement (escorteur, croiseur, cuirassé).
# Figures tenues par les deux camps (n° 1654) :
#   X  = croisement en trois temps (XPass, n° 1618) ;
#   Xd = X direct, croisement sans freinage (Pass : on fonce, on se croise, on s'éloigne, on revient) ;
#   V  = poursuite sur route parallèle, chaque escadre tire vers sa distance de combat (Parallel, n° 778) ;
#   T  = barre en T : le camp 0 se place devant la proue du camp 1, qui vient sans figure (CrossT).
# La mêlée (M, n° 1655) demande un ordre dispersé : voir le scénario pyramide.m.
# Pas de défenseur ni de zone d'émersion ; une sortie derrière chaque camp. Commandement neutralisé (armada).
# Usage : python3 pyramid_scenarios.py data /tmp/pyr  puis  dotnet run --project src/SpaceOpera.Runner -- duels pyr.C-E.6.X --data /tmp/pyr
# Le camp mesuré par « duels » est le camp 0 : la catégorie supérieure.
import json, shutil, sys, os
src, dst = sys.argv[1], sys.argv[2]
if os.path.exists(dst): shutil.rmtree(dst)
shutil.copytree(src, dst)
E, C, B = "escort.ref1", "cruiser.ref1", "battleship.ref1"
pairs = {"C-E": (C, E, range(3, 13)), "B-C": (B, C, range(3, 11))}
maneuvers = {"X": "XPass", "Xd": "Pass", "V": "Parallel", "T": "CrossT"}
GAP = 400  # au-delà de la portée des lanceurs (200) : chaque engagement commence par l'approche
def cmd(): return {"charisma": 50, "squadron": 50, "perception": 50, "astrogation": 50, "temperament": "Bold"}
def ships(d, n, x, h): return [{"design": d, "position": [x, (i - (n - 1) / 2) * 14], "heading": h} for i in range(n)]
out = []
for name, (up, low, ks) in pairs.items():
    for k in ks:
        for tag, man in maneuvers.items():
            out.append({"id": f"pyr.{name}.{k}.{tag}", "description": f"3 {up} contre {k} {low}, manœuvre {man}",
                "durationCycles": 1, "seeds": 200, "defender": None, "budget": None,
                "map": {"exitPoints": [[-300, 0], [GAP + 300, 0]], "exitRadius": 20},
                "squadrons": [
                    {"id": 0, "side": 0, "echelon": "Armada", "doctrine": "standard", "commander": cmd(), "mission": "Engage",
                     "maneuver": man, "waypoints": [[GAP, 0]], "ships": ships(up, 3, 0, 0)},
                    {"id": 1, "side": 1, "echelon": "Armada", "doctrine": "standard", "commander": cmd(), "mission": "Engage",
                     **({} if tag == "T" else {"maneuver": man}), "waypoints": [[0, 0]], "ships": ships(low, k, GAP, 180)}]})
p = os.path.join(dst, "scenarios.json"); d = json.load(open(p)); d["scenarios"] += out
json.dump(d, open(p, "w"), ensure_ascii=False, indent=1)
print(len(out), "scénarios ajoutés")
