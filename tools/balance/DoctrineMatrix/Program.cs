// Matrice des doctrines (fil TEST, n° 720) : pour chaque couple (doctrine de l'attaquant, doctrine du défenseur),
// taux de victoire du défenseur, pertes en valeur de chaque camp et part de la valeur de chaque camp qui s'échappe.
// Usage : DoctrineMatrix <dossier data> <n> <scénario>...
using System.Globalization;
using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Data;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var catalog = CatalogLoader.LoadFromDirectory(args[0]);
int n = int.Parse(args[1], CultureInfo.InvariantCulture);
string[] doctrines = ["prudente", "standard", "offensive"];

// Moyenne d'un sous-ensemble, vide si aucun duel ne s'y trouve.
static string Avg<T>(IEnumerable<T> rows, Func<T, double> f) => rows.Any() ? rows.Average(f).ToString("0.0") : "";

static int Lost(ShipState sh) => sh.Status is ShipStatus.Destroyed or ShipStatus.Wreck ? sh.Points
    : sh.Design.Cells == 0 ? 0 : sh.Points * sh.DestroyedCells.Values.Sum() / sh.Design.Cells;

Console.WriteLine("scenario;att;def;n;defWin;attLost;defLost;attEscaped;defEscaped;attLostWhenAttWins;defLostWhenAttWins;attLostWhenDefWins;defLostWhenDefWins");
foreach (var id in args.Skip(2))
{
    var scenario = catalog.Scenario(id);
    int defender = scenario.Defender ?? 1, attacker = 1 - defender;
    foreach (var a in doctrines)
    foreach (var d in doctrines)
    {
        var map = new Dictionary<int, string> { [attacker] = a, [defender] = d };
        var rows = new (bool Win, double AL, double DL, double AE, double DE)[n];
        Parallel.For(0, n, i =>
        {
            var state = ScenarioBuilder.Build(catalog, scenario, (ulong)(i + 1), map);
            var replay = BattleRunner.Play(state, keepSnapshots: false);
            double Pct(int side, Func<ShipState, int> f)
            {
                var ships = state.Ships.Where(s => s.Side.Value == side).ToList();
                int total = ships.Sum(s => s.Points);
                return total == 0 ? 0 : 100.0 * ships.Sum(f) / total;
            }
            rows[i] = (replay.Outcome.Winner?.Value == defender,
                Pct(attacker, Lost), Pct(defender, Lost),
                Pct(attacker, s => s.Status == ShipStatus.Escaped ? s.Points : 0),
                Pct(defender, s => s.Status == ShipStatus.Escaped ? s.Points : 0));
        });
        Console.WriteLine(string.Join(";", id, a, d, n,
            (100.0 * rows.Count(r => r.Win) / n).ToString("0.0"),
            rows.Average(r => r.AL).ToString("0.0"), rows.Average(r => r.DL).ToString("0.0"),
            rows.Average(r => r.AE).ToString("0.0"), rows.Average(r => r.DE).ToString("0.0"),
            Avg(rows.Where(r => !r.Win), r => r.AL), Avg(rows.Where(r => !r.Win), r => r.DL),
            Avg(rows.Where(r => r.Win), r => r.AL), Avg(rows.Where(r => r.Win), r => r.DL)));
    }
}
