namespace SpaceOpera.Ai;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Plans;
using SpaceOpera.Data;

/// <summary>
/// Profil d'adversaire (n° 733) : sa doctrine, les poids de sa note (goût du risque, valeur des pertes) et ses plans
/// préférés, dans l'ordre. Retenu (IA) en attendant les valeurs culturelles du lore : le goût du risque est le risque
/// accepté de la doctrine, la valeur des pertes son complément à 100, les plans préférés ceux de la doctrine.
/// </summary>
public sealed record OpponentProfile(string DoctrineId, int RiskAppetite, int LossWeight, Posture Posture, IReadOnlyList<string> PreferredPlans)
{
    /// <summary>Écart de la culture au goût du risque (n° 1547) : 0 tant que le lore ne l'a pas chiffré.</summary>
    public int CultureOffset { get; init; }

    public static OpponentProfile From(Doctrine doctrine) =>
        new(doctrine.Id, doctrine.RiskAcceptedPercent, 100 - doctrine.RiskAcceptedPercent, doctrine.Posture, doctrine.PlanTypes);

    /// <summary>Les trois couches du goût du risque pour une personne aux commandes (n° 1547).</summary>
    public RiskLayers LayersFor(Temperament temperament) => new(RiskAppetite, CultureOffset,
        temperament == Temperament.Bold ? RiskLayers.PersonMargin : -RiskLayers.PersonMargin);

    /// <summary>
    /// Profil de la personne aux commandes (n° 1547) : le goût du risque est le total des trois couches, la valeur des
    /// pertes son complément à 100 (n° 1535), la posture se lit sur ce total.
    /// </summary>
    public OpponentProfile For(Temperament temperament)
    {
        var layers = LayersFor(temperament);
        return this with { RiskAppetite = layers.Total, LossWeight = 100 - layers.Total, Posture = RiskLayers.PostureOf(layers.Total) };
    }
}

/// <summary>
/// Goût du risque en trois couches additives sur 100 (n° 1547) : la base de la nation (risque accepté de sa doctrine),
/// l'écart de la culture et celui de la personne aux commandes (tempérament, ±10 comme au n° 729).
/// </summary>
public sealed record RiskLayers(int Nation, int Culture, int Person)
{
    public const int PersonMargin = 10;
    /// <summary>Lecture de la posture sur le total (Retenu IA) : prudente sous 35, équilibrée sous 65, agressive au-delà.</summary>
    public const int CautiousBelow = 35, AggressiveFrom = 65;

    public int Total => Math.Clamp(Nation + Culture + Person, 0, 100);

    public static Posture PostureOf(int risk) =>
        risk < CautiousBelow ? Posture.Cautious : risk < AggressiveFrom ? Posture.Balanced : Posture.Aggressive;
}

/// <summary>Nature d'un plan type, lue sur ses briques : c'est elle que la note juge, pas son nom.</summary>
public enum PlanNature { Assault, SearchThenAssault, Hold, Ambush, Other,
    /// <summary>Consignes de défense (n° 1546) : tenir à tout prix, harceler.</summary>
    HoldAtAllCosts, Harass }

/// <summary>Événement qui déclenche une évaluation (n° 732) : jamais « un impulse de plus ».</summary>
public enum EvaluationCause { Start, PlanEnded, NewContact, ContactRefined, ContactLost, ShipLost,
    /// <summary>Un vaisseau seul n'a plus d'alliée en repli à couvrir (n° 2065) : il juge de nouveau s'il attaque.</summary>
    AllyGone,
    /// <summary>Une alliée passe en repli après qu'un vaisseau seul a refusé (n° 2065) : son refus tombe, il juge de nouveau.</summary>
    AllyRetreats }

/// <summary>Un candidat noté (n° 732) : plan type × posture, avec les quatre termes de sa note, tous sur 100.</summary>
public sealed record Candidate(string PlanId, PlanNature Nature, Posture Posture, int MissionFit, int Odds, int PostureFit, int Preference)
{
    public double Score => (NationAi.MissionWeight * MissionFit + NationAi.OddsWeight * Odds
        + NationAi.PostureWeight * PostureFit + NationAi.PreferenceWeight * Preference) / 100.0;
}

/// <summary>Une évaluation de la couche nation : sa cause, l'avantage perçu et les candidats du meilleur au pire.</summary>
public sealed record Evaluation(int Impulse, SquadronId Squadron, EvaluationCause Cause, int Advantage,
    IReadOnlyList<Candidate> Ranked, bool Assigned, bool Refused = false)
{
    /// <summary>Les trois couches du goût du risque qui ont pesé la note (n° 1547), pour que la chronique dise d'où vient la décision.</summary>
    public RiskLayers? Risk { get; init; }
}

/// <summary>
/// Couche nation (n° 727, 732) : en tranche 1, le camp d'une bataille. Elle génère des candidats (plan type de la
/// doctrine × posture, pour chaque escadre), note chacun et affecte le meilleur par la commande commune AssignPlan,
/// avec sa note et celles de ses deux rivaux (n° 735). Elle réévalue sur événement, pas à chaque impulse, et ne lit
/// que la vue de son camp. Les couches formation et vaisseau restent celles de <see cref="SideAi"/>.
/// <para>
/// Un plan contraire à la mission reçue n'est pas candidat ; une rencontre suicidaire est refusée (n° 746). Note des autres, Retenu (IA), valeurs de départ à régler
/// par duels : 30 % d'adéquation à la mission, 40 % de chances pesées par le profil d'adversaire, 15 % d'adéquation
/// de la posture, 15 % de préférence de doctrine.
/// </para>
/// </summary>
public sealed class NationAi(SideId side, ProfileBook book, IReadOnlyDictionary<string, PlanDef> plans, OpponentProfile profile) : IBattleAi
{
    public const int MissionWeight = 30, OddsWeight = 40, PostureWeight = 15, PreferenceWeight = 15;
    /// <summary>Un contact compte dans le rapport de forces tant qu'il a été vu depuis moins de 30 impulses.</summary>
    public const int ContactMemoryImpulses = 30;
    /// <summary>Marge d'erreur de la fiche (n° 769, 770), en attendant le move « Recouper » : identifié, classé, détecté.</summary>
    public const int IdentifiedMargin = 10, ClassifiedMargin = 25, DetectedMargin = 50;
    /// <summary>Attaquer sans contact coûte 25 points de chances ; chercher un contact déjà tenu, 10 (un jet perdu).</summary>
    public const int BlindAssaultPenalty = 25, LateSearchPenalty = 10;
    /// <summary>
    /// Attaquer est suicidaire (n° 746) sous un avantage perçu de 25, soit moins d'un contre trois (repère du n° 749) :
    /// l'escadre refuse la rencontre et gagne la sortie.
    /// </summary>
    public const int SuicidalAdvantage = 25;
    /// <summary>Avantage perçu qui pousse la posture d'un cran : agressive à trois contre un, prudente à un contre deux.</summary>
    public const int StrongAdvantage = 75, WeakAdvantage = 35;
    /// <summary>Une embuscade vaut 15 points de plus que tenir tant que rien n'est en vue, 30 de moins ensuite.</summary>
    public const int AmbushBonus = 15, AmbushSpottedPenalty = 30;
    /// <summary>On ne change de plan en cours que pour un candidat meilleur de 10 points : chaque changement coûte un jet.</summary>
    public const int ChangeMargin = 10;

    private readonly SideAi _formations = new(side);

    /// <summary>Fiche de renseignement transmise aux formations (n° 1658).</summary>
    public IntelSheet? Intel { get => _formations.Intel; set => _formations.Intel = value; }
    private readonly Dictionary<SquadronId, Mission> _orders = [];
    private readonly Dictionary<SquadronId, (int Tracks, int Levels, int Ships, bool Planned, bool Covers)> _seen = [];
    private readonly Dictionary<SquadronId, HashSet<string>> _ended = [];
    private readonly HashSet<SquadronId> _refused = [];
    private readonly List<Evaluation> _evaluations = [];

    public SideId Side => side;
    /// <summary>Évaluations faites depuis le début de la bataille, pour la chronique (n° 735) et les tests.</summary>
    public IReadOnlyList<Evaluation> Evaluations => _evaluations;

    public static NationAi For(Catalog catalog, SideId side, string doctrineId) =>
        new(side, ProfileBook.From(catalog), catalog.Plans, OpponentProfile.From(catalog.Doctrine(doctrineId)));

    public IReadOnlyList<ICommand> Decide(SideView view)
    {
        var commands = new List<ICommand>();
        // Seuls les camps que l'on peut viser comptent dans le rapport de forces (n° 1826, 1770).
        var known = view.Contacts.Tracks
            .Where(c => view.MayEngage(c.TrackId) && c.LastSeenImpulse > 0 && view.Impulse - c.LastSeenImpulse <= ContactMemoryImpulses).ToList();
        foreach (var sq in view.Squadrons)
        {
            var ships = view.OwnShips.Where(s => s.Squadron == sq.Id && !s.Detached).ToList();
            if (ships.Count == 0) continue;
            // La mission reçue est l'ordre du niveau supérieur : la brique d'un plan en cours la remplace dans l'escadre.
            if (!_orders.TryGetValue(sq.Id, out var order)) _orders[sq.Id] = order = sq.Mission;
            var current = view.Plans.TryGetValue(sq.Id, out var p) ? p : null;
            if (current is { Finished: true }) (_ended.TryGetValue(sq.Id, out var set) ? set : _ended[sq.Id] = []).Add(current.Plan.Id);
            bool planned = current is { Finished: false };

            // Un vaisseau seul (n° 2065) : l'escadre n'a plus que lui en ligne. Il couvre une alliée en repli, s'il y en a une.
            bool lone = ships.Count == 1, covers = CoversAlly(view, sq);
            HoldParasites(view, sq, order, known, covers);
            // Le repli d'un porteur se décide dans la couche formation, donc après le jugement de l'impulse : un vaisseau
            // seul peut avoir refusé juste avant. Son refus tombe, il a maintenant une alliée à couvrir.
            bool rallies = lone && covers && _refused.Remove(sq.Id);
            if (rallies) _formations.Withdraw(sq.Id, false);
            var now = (Tracks: known.Count, Levels: known.Sum(c => (int)c.BestLevel), Ships: ships.Count, Planned: planned, Covers: covers);
            EvaluationCause? cause = !_seen.TryGetValue(sq.Id, out var before) ? EvaluationCause.Start
                : before.Planned && !planned ? EvaluationCause.PlanEnded
                : now.Tracks > before.Tracks ? EvaluationCause.NewContact
                : now.Tracks < before.Tracks ? EvaluationCause.ContactLost
                : now.Levels > before.Levels ? EvaluationCause.ContactRefined
                : now.Ships < before.Ships ? EvaluationCause.ShipLost
                : rallies ? EvaluationCause.AllyRetreats
                : lone && before.Covers && !covers ? EvaluationCause.AllyGone
                : null;
            _seen[sq.Id] = now;
            // Poursuivre est un ordre (n° 642) qu'aucun plan type ne rend encore : la couche nation n'y touche pas.
            if (cause is null || sq.Broken || order == Mission.Pursue) continue;
            // Un plan donné par le scénario (n° 737) n'a pas de notes : la couche nation ne le remplace pas.
            if (planned && current!.Scores.Count == 0) continue;

            int advantage = Advantage(view, sq.Commander.Temperament, known);
            var risk = profile.LayersFor(sq.Commander.Temperament);
            var who = profile.For(sq.Commander.Temperament);
            // Refus de la rencontre (n° 746) : si attaquer est suicidaire sur ce que le camp perçoit, l'escadre gagne
            // la sortie au lieu de s'y briser. Une escadre qui défend tient (seuil du défenseur en attente, P64).
            // Le refus se décide avant le combat : une fois des pertes subies, la rupture et l'abandon du plan
            // (n° 729) prennent le relais, et un repli déjà ordonné se poursuit. Un vaisseau seul refuse aussi après des
            // pertes, sauf pour couvrir une alliée en repli (n° 2065).
            bool refuses = _refused.Contains(sq.Id) || known.Count > 0 && advantage < SuicidalAdvantage && order != Mission.Defend
                && (lone ? !covers : sq.PointsLost == 0) && view.ExitPoints.Count > 0 && !ships.Any(s => s.Design.IsStation);
            if (refuses && _refused.Add(sq.Id))
            {
                _formations.Withdraw(sq.Id);
                commands.Add(new DeclineAttack(sq.Id, advantage, SuicidalAdvantage));
            }
            if (refuses)
            {
                _evaluations.Add(new Evaluation(view.Impulse, sq.Id, cause.Value, advantage, [], Assigned: false, Refused: true) { Risk = risk });
                continue;
            }
            var ranked = Rank(order, advantage, known.Count > 0, _ended.GetValueOrDefault(sq.Id), who);
            // Le plan retenu et ses deux rivaux (n° 735) : le meilleur candidat de chaque plan type.
            var podium = ranked.GroupBy(c => c.PlanId).Select(g => g.First()).Take(3).ToList();
            bool assign = podium.Count > 0 && (!planned || podium[0].PlanId != current!.Plan.Id
                && podium[0].Score >= (ranked.FirstOrDefault(c => c.PlanId == current.Plan.Id)?.Score ?? 0) + ChangeMargin);
            _evaluations.Add(new Evaluation(view.Impulse, sq.Id, cause.Value, advantage, ranked, assign) { Risk = risk });
            if (!assign) continue;
            var best = podium[0];
            var plan = plans[best.PlanId];
            // La posture du candidat s'applique à l'entrée dans le plan, sauf si sa première étape en fixe une.
            var first = plan.Steps[0].Posture is null ? plan.Steps[0] with { Posture = best.Posture } : plan.Steps[0];
            commands.Add(new AssignPlan(sq.Id, plan with { Steps = [first, .. plan.Steps.Skip(1)] }, [.. podium.Select(c => c.Score)]));
            _seen[sq.Id] = now with { Planned = true };
        }
        commands.AddRange(_formations.Decide(view));
        return commands;
    }

    /// <summary>
    /// Une autre escadre du camp se replie-t-elle sous le feu (n° 2065) ? Elle est rompue, ou son porteur surpris fuit
    /// sous la couverture de son groupe (n° 1804), qu'il ait refusé le combat ou non : c'est Samar, où les escorteurs
    /// couvrent des porteurs qui fuient. Un simple refus hors de portée ne compte pas, sinon le refus de l'une obligerait
    /// l'autre à attaquer. Un porteur qui fuit lui-même ne couvre personne.
    /// </summary>
    private bool CoversAlly(SideView view, SquadronState sq) =>
        !_formations.IsCovering(sq.Id) && view.Squadrons.Any(other => other.Id != sq.Id
            && (other.Broken || _formations.IsCovering(other.Id))
            && view.OwnShips.Any(s => s.Squadron == other.Id));

    /// <summary>
    /// Sacrifice inutile (n° 2065) : les parasites d'une escadre n'attaquent pas quand l'avantage perçu du camp entier
    /// est suicidaire, sauf s'il faut tenir à tout prix (n° 1546) ou couvrir une alliée en repli. Lancer des parasites
    /// est un ordre de bord, donné à chaque impulse : ce jugement n'attend pas un événement (n° 732). Sans contact, il
    /// n'y a rien à frapper : le jugement précédent reste.
    /// </summary>
    private void HoldParasites(SideView view, SquadronState sq, Mission order, List<Contact> known, bool covers)
    {
        bool carries = view.OwnShips.Any(s => s.Squadron == sq.Id && s.Hangar.Count > 0);
        bool atAllCosts = order == Mission.Defend && view.Plans.TryGetValue(sq.Id, out var plan)
            && plan.Current?.Order == DefenseOrder.HoldAtAllCosts;
        if (!carries || atAllCosts || covers) _formations.HoldStrikes(sq.Id, null);
        else if (known.Count > 0)
        {
            int odds = Advantage(view, sq.Commander.Temperament, known);
            _formations.HoldStrikes(sq.Id, HoldsStrike(odds, _formations.StrikesHeld(sq.Id)) ? odds : null);
        }
    }

    /// <summary>
    /// La frappe est-elle retenue ? Sous 25 d'avantage perçu, oui ; une fois retenue, elle ne repart qu'à 35, pour que
    /// le groupe ne sorte et ne rentre pas sans cesse autour du seuil (Retenu IA).
    /// </summary>
    public static bool HoldsStrike(int advantage, bool held) => advantage < SuicidalAdvantage + (held ? ChangeMargin : 0);

    /// <summary>
    /// Avantage perçu sur 100 (50 = forces égales), Retenu (IA) : rapport (feu × résistance) des siens, pesés par
    /// leurs jauges d'état (n° 764), à celui des contacts, lus sur la fiche estimée (n° 769). Le prudent juge
    /// l'adversaire sur la borne haute de la marge, le téméraire sur la borne basse (n° 771). Sans contact : 50.
    /// </summary>
    public int Advantage(SideView view, Temperament temperament, IReadOnlyList<Contact> known)
    {
        var own = view.OwnShips.Where(s => !s.Detached);
        return ForceBalance.Advantage([.. own.Select(s => (book.Of(s.Design.Id), ReadinessRules.Of(s, view.OwnSwarms)))],
            [.. known.Select(Estimate)], temperament == Temperament.Prudent ? 1 : -1);
    }

    /// <summary>
    /// Fiche d'un contact (n° 769) : identifié, le profil de sa classe ; classé, le profil moyen de sa catégorie ;
    /// seulement détecté, le profil moyen du catalogue. La marge grandit avec l'ignorance. Elle ne dit jamais l'état du vaisseau.
    /// </summary>
    private (ClassProfile Profile, int Margin) Estimate(Contact contact)
    {
        if (contact.DesignId is { } design) return (book.Of(design), IdentifiedMargin);
        if (contact.Hull is { } hull && book.Average(hull) is { } average) return (average, ClassifiedMargin);
        return (book.Unknown, DetectedMargin);
    }

    /// <summary>Candidats notés, du meilleur au pire ; à note égale, l'ordre de la doctrine puis de la posture.</summary>
    public IReadOnlyList<Candidate> Rank(Mission order, int advantage, bool contact, IReadOnlySet<string>? excluded = null,
        OpponentProfile? who = null)
    {
        var mine = who ?? profile;
        var candidates = new List<(Candidate Candidate, int Rank)>();
        for (int i = 0; i < mine.PreferredPlans.Count; i++)
        {
            string id = mine.PreferredPlans[i];
            if (excluded?.Contains(id) == true || !plans.TryGetValue(id, out var plan)) continue;
            var nature = NatureOf(plan);
            int preference = Math.Max(0, 100 - 40 * i);
            int fit = MissionFit(order, nature);
            if (fit == 0) continue;
            foreach (var posture in new[] { Posture.Cautious, Posture.Balanced, Posture.Aggressive })
                candidates.Add((new Candidate(id, nature, posture, fit, Odds(nature, advantage, contact, mine),
                    PostureFit(posture, advantage, mine), preference), i));
        }
        return [.. candidates.OrderByDescending(c => c.Candidate.Score).ThenBy(c => c.Rank).ThenBy(c => c.Candidate.Posture)
            .Select(c => c.Candidate)];
    }

    public static PlanNature NatureOf(PlanDef plan)
    {
        var first = plan.Steps[0];
        bool thenAttacks = plan.Steps.Skip(1).Any(s => s.Brick == StepBrick.Attack);
        return first.Brick switch
        {
            StepBrick.Attack => PlanNature.Assault,
            StepBrick.Search when thenAttacks => PlanNature.SearchThenAssault,
            StepBrick.Hold or StepBrick.Wait when first.Emission is Emission.Silent or Emission.Reduced && thenAttacks => PlanNature.Ambush,
            StepBrick.Hold when first.Order == DefenseOrder.HoldAtAllCosts => PlanNature.HoldAtAllCosts,
            StepBrick.Hold when first.Order == DefenseOrder.Harass => PlanNature.Harass,
            StepBrick.Hold or StepBrick.Wait => PlanNature.Hold,
            _ => PlanNature.Other,
        };
    }

    /// <summary>
    /// Adéquation à la mission reçue (n° 730, pondération par mission) : la mission est l'ordre, un plan qui la
    /// contredit n'est pas candidat (0). Engager veut attaquer ; défendre veut tenir, sans sortie. Patrouiller,
    /// éclairer ou faire écran veut chercher, sans s'interdire de tenir ni d'attaquer.
    /// </summary>
    public static int MissionFit(Mission order, PlanNature nature)
    {
        bool attacks = nature is PlanNature.Assault or PlanNature.SearchThenAssault;
        bool holds = nature is PlanNature.Hold or PlanNature.Ambush or PlanNature.HoldAtAllCosts or PlanNature.Harass;
        return order switch
        {
            Mission.Engage or Mission.Pursue => attacks ? 100 : 0,
            Mission.Defend => holds ? 100 : 0,
            _ => nature == PlanNature.SearchThenAssault ? 100 : holds ? 60 : attacks ? 40 : 0,
        };
    }

    /// <summary>
    /// Chances d'un candidat, pesées par le profil d'adversaire. Attaquer : l'avantage perçu, moins le risque de
    /// perdre pesé par la valeur des pertes. Tenir : 50, plus ou moins la moitié de l'écart de la valeur des pertes à 50,
    /// quel que soit le rapport de forces. Les deux ne se comparent que si la mission laisse le choix (patrouille,
    /// éclairage, écran) : on préfère alors attaquer à partir d'un avantage d'environ 54 pour une doctrine offensive,
    /// 65 pour la standard, 81 pour la prudente.
    /// </summary>
    public int Odds(PlanNature nature, int advantage, bool contact, OpponentProfile? who = null)
    {
        var mine = who ?? profile;
        int attack = advantage - (100 - advantage) * mine.LossWeight / 100;
        int hold = 50 + (mine.LossWeight - 50) / 2;
        int odds = nature switch
        {
            PlanNature.Assault => contact ? attack : attack - BlindAssaultPenalty,
            PlanNature.SearchThenAssault => contact ? attack - LateSearchPenalty : attack,
            PlanNature.Hold => hold,
            // Consignes de défense (n° 1625, Retenu IA) : tenir à tout prix vaut mieux quand on est le plus fort,
            // harceler quand on est le plus faible ; à forces égales, la défense ferme garde la préférence de la doctrine.
            PlanNature.HoldAtAllCosts => hold + 2 * (advantage - 50),
            PlanNature.Harass => hold + 2 * (50 - advantage),
            PlanNature.Ambush => contact ? hold - AmbushSpottedPenalty : hold + AmbushBonus,
            _ => 0,
        };
        return Math.Clamp(odds, 0, 100);
    }

    /// <summary>
    /// Adéquation de la posture : on garde celle de la doctrine, un cran plus agressive à partir de 75 d'avantage
    /// perçu (trois contre un), un cran plus prudente jusqu'à 35 (un contre deux). La posture visée vaut 100,
    /// sa voisine 50, l'opposée 0.
    /// </summary>
    public int PostureFit(Posture posture, int advantage, OpponentProfile? who = null)
    {
        var mine = who ?? profile;
        int shift = advantage >= StrongAdvantage ? 1 : advantage <= WeakAdvantage ? -1 : 0;
        int aimed = Math.Clamp((int)mine.Posture + shift, (int)Posture.Cautious, (int)Posture.Aggressive);
        return Math.Max(0, 100 - 50 * Math.Abs((int)posture - aimed));
    }
}
