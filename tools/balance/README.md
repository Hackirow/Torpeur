# Scripts de mesure du fil TEST

Ces scripts ne touchent pas `data/` : ils copient le dossier de données et y ajoutent des scénarios de mesure.

```sh
python3 -I tools/balance/equal_cost_scenarios.py data /tmp/balance-data
dotnet run -c Release --project src/SpaceOpera.Runner -- duels eq.P4-def.E3 --n 1000 --data /tmp/balance-data
```

- `equal_cost_scenarios.py` : duels à coût à peu près égal (n° 105), miroirs (avantage pur du rôle de défenseur), rôles inversés.
- `pyramid_scenarios.py` : pyramide des vaisseaux de combat en terrain neutre (n° 776-778), 3 croiseurs contre k escorteurs et 3 cuirassés contre k croiseurs, en figures X (`.X`, manœuvre `XPass`), X direct (`.Xd`, manœuvre `Pass`) et V (`.V`, manœuvre `Parallel`, chaque escadre tire vers la distance de ses armes de prédilection) ; ancienne nomenclature avant le n° 1654 : `.V` = `Pass`, `.P` = `Parallel`. Pas de défenseur : `duels` suit le camp 0, la catégorie supérieure. Champs de scénario : `"maneuver"` (manœuvre tenue par l'escadre) et `"range"` (distance de combat choisie, 0 = armes de prédilection).
- `siege_curve_scenarios.py` : courbe de siège (n° 711, règle des 3 contre 1), une défense fixe (Bastion, Fort, Citadelle, Citadelle et deux Bastions) contre 1 à 12 croiseurs.

Scripts du fil TEST, intégrés par CODE (PR 19). La commande `duels` affiche les pertes en valeur de chaque camp et compte à part les points morts (n° 1687, sans vainqueur ; limite d'impulses atteinte sans un coup porté depuis plus d’une heure de jeu, contact perdu des deux côtés), avec le taux du camp suivi hors point mort.

## Matrice des doctrines (n° 720)

La commande `doctrines` du Runner (outil proposé par le fil TEST, intégré par CODE) joue chaque couple (doctrine de l'attaquant, doctrine du défenseur) sur N graines et sort un CSV : victoires du défenseur, pertes en valeur de chaque camp (épave en entier, dégâts au prorata des cases), en moyenne puis selon l'issue, et part de la valeur de chaque camp qui s'échappe. Sans scénario, elle prend tous les scénarios qui ont un défenseur.

```sh
python3 -I tools/balance/equal_cost_scenarios.py data /tmp/balance-data
dotnet run -c Release --project src/SpaceOpera.Runner -- doctrines duel.porteur-croiseur eq.miroir.C1 --n 400 --data /tmp/balance-data > matrice.csv
```

Option `--doctrines a,b,c` pour restreindre la liste (défaut : toutes celles de doctrines.json).
- Commande Runner `figures` (n° 1654-1656) : matrice figure × échelle × tempéraments en CSV. Options `--scales escadre,groupe,force`, `--figures X,Xd,V,T,M`, `--n`, `--layouts` (3 par défaut), `--spread`, `--no-roles`, `--no-measures`. Mesures à cible jouées telles quelles (n° 1704) : `groupe,T6v11` = `pyramide.t.groupe`, 6 cuirassés contre 11 croiseurs, cible du n° 1686 (≥ 65 %) ; la figure T du banc reste un repère. Groupe = 3 copies de chaque escadre, force = 6 (2 groupes), espacées de 60 cases. Colonnes : victoires et taux du camp 0, pertes et fuites en valeur de chaque camp, `lead_kept_pct` = part gardée de l'escadre 0 (critère de `role.escorte` : le convoi). Critère de `role.raid` : `side1_lost_pct`.
