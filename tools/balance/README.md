# Scripts de mesure du fil TEST

Ces scripts ne touchent pas `data/` : ils copient le dossier de données et y ajoutent des scénarios de mesure.

```sh
python3 -I tools/balance/equal_cost_scenarios.py data /tmp/balance-data
dotnet run -c Release --project src/SpaceOpera.Runner -- duels eq.P4-def.E3 --n 1000 --data /tmp/balance-data
```

- `equal_cost_scenarios.py` : duels à coût à peu près égal (n° 105), miroirs (avantage pur du rôle de défenseur), rôles inversés.
- `siege_curve_scenarios.py` : courbe de siège (n° 711, règle des 3 contre 1), une défense fixe (Bastion, Fort, Citadelle, Citadelle et deux Bastions) contre 1 à 12 croiseurs.

Scripts du fil TEST, intégrés par CODE (PR 19). La commande `duels` affiche les pertes en valeur de chaque camp et compte à part les combats au point mort (limite de rounds atteinte sans un coup porté depuis plus d’une heure de jeu, contact perdu des deux côtés), avec le taux du camp suivi hors point mort.
