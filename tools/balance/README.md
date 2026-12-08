# Scripts de mesure du fil TEST

Ces scripts ne touchent pas `data/` : ils copient le dossier de données et y ajoutent des scénarios de mesure.

```sh
python3 -I tools/balance/equal_cost_scenarios.py data /tmp/balance-data
dotnet run -c Release --project src/SpaceOpera.Runner -- duels eq.P4-def.E3 --n 1000 --data /tmp/balance-data
```

- `equal_cost_scenarios.py` : duels à coût à peu près égal (n° 105), miroirs (avantage pur du rôle de défenseur), rôles inversés.
- `siege_curve_scenarios.py` : courbe de siège (n° 711), une défense fixe (Bastion, Fort, Fort et deux Bastions) contre 1 à 12 croiseurs. Nécessite les stations (PR 16).

Proposés à CODE pour intégration (commande `balance` ou scénarios de référence dans `scenarios.json`).
