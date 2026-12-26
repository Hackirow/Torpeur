namespace SpaceOpera.Bench;

using SpaceOpera.Core.State;

/// <summary>Parties gagnées, perdues et nulles d'un tempérament. Une nulle compte comme non gagnée.</summary>
public readonly record struct Tally(int Won, int Lost, int Drawn)
{
    public int Games => Won + Lost + Drawn;
    /// <summary>Part des parties gagnées, sur 100 : c'est elle que les critères jugent.</summary>
    public double Share => Games == 0 ? 0 : 100.0 * Won / Games;
    /// <summary>Part gagnée des seules parties décidées, affichée à côté : beaucoup de nulles cachent le vrai rapport.</summary>
    public double DecidedShare => Won + Lost == 0 ? 0 : 100.0 * Won / (Won + Lost);

    public override string ToString() => $"gagne {Share:0} % de {Games} parties ({DecidedShare:0} % des décidées, {Drawn} nulles)";
}

/// <summary>
/// Juge un tournoi selon sa situation d'essai (n° 2007, 2021, 2048, 2049). La prudente, la téméraire et la chaotique
/// ont chacune une situation où elles doivent gagner souvent, mais pas toujours ; l'équilibrée sert de témoin.
/// </summary>
public static class TrialVerdict
{
    /// <summary>Le triangle attendu à moyens égaux : chacune bat la suivante (n° 2048).</summary>
    private static readonly (NationTemper Winner, NationTemper Loser)[] Triangle =
    [
        (NationTemper.Prudent, NationTemper.Aggressive),
        (NationTemper.Aggressive, NationTemper.Chaotic),
        (NationTemper.Chaotic, NationTemper.Prudent),
    ];

    private static NationTemper[] Characters => [.. Triangle.Select(t => t.Winner)];

    /// <summary>
    /// Bilan d'un tempérament contre d'autres, dans les deux camps. Avec <paramref name="favoured"/>, seules comptent
    /// les parties où c'est lui qui a la force de plus.
    /// </summary>
    public static Tally Of(IEnumerable<GameResult> games, NationTemper temper, IReadOnlyCollection<NationTemper> opponents, bool favoured = false)
    {
        int won = 0, lost = 0, drawn = 0;
        foreach (var game in games.Where(g => g.A != g.B))
        {
            int side = game.A == temper ? 0 : game.B == temper ? 1 : -1;
            if (side < 0 || !opponents.Contains(side == 0 ? game.B : game.A) || favoured && game.Favoured != side) continue;
            if (game.Winner is null) drawn++;
            else if (game.Winner == side) won++;
            else lost++;
        }
        return new Tally(won, lost, drawn);
    }

    public static void Print(Trial trial, IReadOnlyList<GameResult> games, TextWriter output)
    {
        switch (trial)
        {
            case Trial.Equal:
                foreach (var temper in Enum.GetValues<NationTemper>())
                    Judge($"{temper} contre toutes", Of(games, temper, Enum.GetValues<NationTemper>()), 0, 60);
                foreach (var (winner, loser) in Triangle) Judge($"triangle, {winner} contre {loser}", Of(games, winner, [loser]), 55, 65);
                foreach (var other in Characters) Judge($"témoin, {NationTemper.Balanced} contre {other}", Of(games, NationTemper.Balanced, [other]), 45, 55);
                break;
            case Trial.Half: JudgeHome(NationTemper.Prudent, favoured: false); break;
            case Trial.Nine: JudgeHome(NationTemper.Chaotic, favoured: false); break;
            case Trial.Extra:
                JudgeHome(NationTemper.Aggressive, favoured: true);
                Better("force de plus, téméraire et prudente", Home(NationTemper.Aggressive, NationTemper.Aggressive, true), Home(NationTemper.Prudent, NationTemper.Prudent, true));
                break;
        }

        // Le tempérament dont c'est la situation joue contre les deux autres ; l'équilibrée joue ensuite à sa place,
        // contre les mêmes adversaires (n° 2021).
        void JudgeHome(NationTemper temper, bool favoured)
        {
            Tally own = Home(temper, temper, favoured), witness = Home(NationTemper.Balanced, temper, favoured);
            Judge($"{temper} dans sa situation", own, 55, 75);
            Better($"{temper} et l'équilibrée à sa place", own, witness);
        }

        Tally Home(NationTemper player, NationTemper home, bool favoured) => Of(games, player, [.. Characters.Where(c => c != home)], favoured);

        void Judge(string what, Tally tally, int low, int high) =>
            output.WriteLine($"{what} : {tally} : {(tally.Share >= low && tally.Share <= high ? "tenu" : $"RATÉ, de {low} à {high} %")}");

        void Better(string what, Tally first, Tally second) =>
            output.WriteLine($"{what} : {first.Share:0} % contre {second.Share:0} % : {(first.Share > second.Share ? "tenu" : "RATÉ, la première doit gagner plus")}");
    }
}
