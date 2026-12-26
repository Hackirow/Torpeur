namespace SpaceOpera.Ai;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Plans;

/// <summary>
/// IA à trois couches (n° 11, 371), Retenu (CODE) :
/// <list type="bullet">
/// <item>mission : sans contact, l'escadre suit sa mission (écran, patrouille, éclairage, engagement, défense) ;
/// avec un contact, elle choisit sa manœuvre selon sa posture ;</item>
/// <item>escadre : piste commune (tir concentré) et vitesse voulue de chaque vaisseau selon la manœuvre ;</item>
/// <item>vaisseau : poussée et cap, flanc engagé, piste visée, sorties de parasites par mission (n° 655).</item>
/// </list>
/// Une escadre qui a un plan suit la brique de son étape en cours (n° 728) ; un contact perdu est cherché selon
/// le tempérament du commandant (n° 725).
/// Elle ne lit que la vue de son camp. Toutes les décisions sont déterministes (aucun tirage).
/// </summary>
public sealed class SideAi(SideId side) : IBattleAi
{
    /// <summary>Un contact non revu depuis plus de ce nombre d'impulses n'est plus une menace à poursuivre.</summary>
    public const int ThreatMemoryImpulses = 5;
    /// <summary>Vitesse de croisière : 10 impulses de pleine poussée.</summary>
    public const double CruiseImpulses = 10;
    /// <summary>Distance de tir voulue en fraction de la portée de la meilleure arme directe.</summary>
    public const double PreferredRangeShare = 0.8;
    /// <summary>Distance à laquelle un point de passage est atteint.</summary>
    public const double WaypointReach = 15;
    /// <summary>Recherche d'un contact perdu (n° 725, Retenu IA) : durée en impulses après la mémoire de menace.</summary>
    public const int SearchImpulsesPrudent = 30, SearchImpulsesBold = 60;
    /// <summary>Impulses au plus pendant lesquels la dernière vitesse connue prolonge la dernière position.</summary>
    public const int SearchExtrapolationImpulses = 10;
    /// <summary>Rayon du cercle balayé autour de la position estimée ; doublé quand l'escadre se disperse.</summary>
    public const double SearchRadius = 100;
    /// <summary>Impulses pour un tour complet du cercle de recherche.</summary>
    public const int SearchSweepImpulses = 12;
    /// <summary>
    /// Porteur (n° 1461) : il tient sa distance à cette part du rayon d'action de ses parasites (Retenu IA, réglé par
    /// duels). Le rayon nominal est un aller et retour sans marge : au-delà de 0,65 la cible qui manœuvre sort de
    /// portée des frappes et de vue des senseurs ; en deçà le porteur entre dans la portée des canons.
    /// </summary>
    public const double CarrierStandoffShare = 0.65;
    /// <summary>
    /// Porteur (n° 1461) : il rompt quand l'ennemi a refermé sous cette part de sa distance d'engagement ; le prudent
    /// plus tôt (n° 1650), aux trois quarts, le téméraire, qui accepte le contact plus tôt, au quart (Retenu IA).
    /// </summary>
    public const double CarrierBreakSharePrudent = 0.75, CarrierBreakShareBold = 0.25;

    /// <summary>Missions et briques qui cherchent un contact perdu ; les autres reprennent leur mission.</summary>
    private static bool Hunts(Mission mission) => mission is Mission.Engage or Mission.Pursue or Mission.Scout;

    public SideId Side => side;

    /// <summary>Mémoire propre de l'IA : point de passage courant de chaque escadre en patrouille.</summary>
    private readonly Dictionary<SquadronId, int> _patrolLeg = [];
    /// <summary>Mémoire propre de l'IA : point de passage courant de l'étape « se déplacer », par étape commencée.</summary>
    private readonly Dictionary<SquadronId, (int Step, int StartImpulse, int Leg)> _moveLeg = [];

    /// <summary>Portées connues par la fiche de renseignement (n° 769, 1658) ; sans fiche, le porteur tient sa distance nominale.</summary>
    public IntelSheet? Intel { get; set; }

    /// <summary>Porteur (n° 1658) : il se tient 10 % au-delà de la plus longue portée ennemie connue.</summary>
    public const double EnemyReachMargin = 1.1;

    /// <summary>Escadres de porteurs prudents hors d'atteinte de l'ennemi : elles rompent dès le contact (n° 1658).</summary>
    private readonly HashSet<SquadronId> _breakAtContact = [];

    /// <summary>Plus longue portée ennemie connue parmi les menaces, selon la fiche ; null si aucune n'est connue.</summary>
    private double? KnownEnemyReach(List<Contact> threats) =>
        Intel is null ? null : threats.Select(Intel.ReachOf).Where(r => r is > 0).Max();

    /// <summary>Escadres de porteurs prudents qui attendent le retour de leurs parasites avant de rompre (n° 1650).</summary>
    private readonly HashSet<SquadronId> _recalling = [];
    // Porteurs prudents qui rompent sans pouvoir tenir leur distance : leur groupe couvre la fuite (n° 1804).
    private readonly HashSet<SquadronId> _covering = [];

    /// <summary>Escadres que la couche nation retire de la rencontre (n° 746) : elles gagnent la sortie comme une escadre rompue.</summary>
    private readonly HashSet<SquadronId> _withdrawn = [];
    /// <summary>Celles que la couche nation a retirées, par différence avec les replis que la formation décide seule.</summary>
    private readonly HashSet<SquadronId> _declining = [];

    /// <summary>
    /// Avantage perçu des escadres dont les parasites ne doivent pas attaquer (n° 2065), fixé à chaque impulse par la
    /// couche nation ; absente, l'escadre lance comme d'habitude.
    /// </summary>
    private readonly Dictionary<SquadronId, int> _strikeOdds = [];
    /// <summary>Escadres dont le refus de frapper est déjà au journal : une ligne par refus, pas par impulse.</summary>
    private readonly HashSet<SquadronId> _strikeDeclined = [];

    /// <summary>Interdit (avantage perçu trop faible) ou rend (null) l'attaque aux parasites d'une escadre (n° 2065).</summary>
    public void HoldStrikes(SquadronId squadron, int? advantage)
    {
        if (advantage is { } odds) _strikeOdds[squadron] = odds;
        else _strikeOdds.Remove(squadron);
    }

    /// <summary>La frappe de l'escadre est-elle retenue depuis le dernier jugement ?</summary>
    public bool StrikesHeld(SquadronId squadron) => _strikeOdds.ContainsKey(squadron);

    /// <summary>Porteur prudent surpris, dont le groupe couvre la fuite (n° 1804) : une alliée en repli à protéger.</summary>
    public bool IsCovering(SquadronId squadron) => _covering.Contains(squadron);

    /// <summary>Ordonne ou lève le repli d'une escadre vers le point de sortie (refus de la rencontre, n° 746).</summary>
    public void Withdraw(SquadronId squadron, bool withdraw = true)
    {
        if (withdraw) { _withdrawn.Add(squadron); _declining.Add(squadron); }
        else { _withdrawn.Remove(squadron); _declining.Remove(squadron); }
    }

    public IReadOnlyList<ICommand> Decide(SideView view)
    {
        var commands = new List<ICommand>();
        var threats = Engageable(view)
            .Where(c => c.LastSeenImpulse > 0 && view.Impulse - c.LastSeenImpulse <= ThreatMemoryImpulses)
            .ToList();

        foreach (var sq in view.Squadrons)
        {
            var ships = view.OwnShips.Where(s => s.Squadron == sq.Id).ToList();
            if (ships.Count == 0) continue;
            var centroid = Centroid(ships);

            // Couche mission : manœuvre et piste.
            var target = PickTarget(sq, threats, centroid);
            // Consigne de défense (n° 1546), portée par l'étape en cours du plan d'une escadre qui défend.
            var order = sq.Mission == Mission.Defend && view.Plans.TryGetValue(sq.Id, out var orders) ? orders.Current?.Order : null;
            // Porteur (n° 1461) : sa distance d'engagement est le rayon d'action de ses parasites. Il l'ouvre et la
            // tient, puis rompt devant une approche qu'il ne peut pas tenir ; la rupture ne se reprend pas.
            double? carrierRange = sq.Mission == Mission.Pursue ? null : CarrierRange(ships);
            // Distance tenue hors de la portée ennemie connue, + 10 %, dans la limite du rayon des parasites (n° 1658).
            // Hors d'atteinte, la prudente rompt dès le contact ; la téméraire accepte d'entrer à portée.
            if (carrierRange is { } nominal && KnownEnemyReach(threats) is { } enemyReach)
            {
                double beyond = enemyReach * EnemyReachMargin;
                if (beyond <= StrikeRadius(ships)!.Value) carrierRange = Math.Max(nominal, beyond);
                else if (sq.Commander.Temperament == Temperament.Prudent && sq.Mission != Mission.Pursue && !sq.Broken
                    && !ships.Any(s => IsStrikeSpent(s, view.OwnSwarms))) _breakAtContact.Add(sq.Id);
            }
            // Porteur attaquant aux soutes de frappe vides (n° 1536) : il se retire au lieu de tenir sa distance jusqu'à
            // la limite de temps. Seul dans son escadre (ou avec des vaisseaux sans arme), toute l'escadre se retire ;
            // avec des vaisseaux armés, il est détaché vers la sortie et l'escadre continue (comme au n° 765).
            // La téméraire dont les porteurs à sec ont encore des armes directes se rapproche pour les employer (n° 1544) :
            // l'escadre perd sa distance de porteur et referme.
            var spent = carrierRange is not null && sq.Mission != Mission.Defend && !sq.Broken
                ? ships.Where(s => !s.Detached && IsStrikeSpent(s, view.OwnSwarms)).ToList() : [];
            bool closesIn = spent.Count > 0 && sq.Commander.Temperament == Temperament.Bold && spent.All(HasDirectFire);
            if (closesIn) carrierRange = null;
            else if (spent.Count > 0)
            {
                bool othersFight = ships.Any(s => !s.Detached && !spent.Contains(s) && s.Components.Any(m => m.Functional && m.Weapon is not null));
                if (!othersFight) _withdrawn.Add(sq.Id);
                else if (view.ExitPoints.Count > 0)
                    commands.AddRange(spent.Select(s => (ICommand)new DetachShip(sq.Id, s.Id)));
            }
            // Harceler (n° 1546) : la règle du porteur étendue, à la portée des plus longues armes de l'escadre.
            // Une station ne tient pas de distance : elle tient sa position (Retenu IA).
            double? standoff = carrierRange ?? (order == DefenseOrder.Harass && !ships.Any(x => x.Design.IsStation)
                ? ships.Max(OuterRange) * PreferredRangeShare : null);
            bool approached = standoff is { } hold && target is not null && !sq.Broken
                && ((target.LastPosition - centroid).Length < hold * CarrierBreakShare(sq.Commander.Temperament)
                    || carrierRange is not null && _breakAtContact.Contains(sq.Id));
            // Porteur prudent qui ne peut pas tenir sa distance (n° 1804) : l'ennemi est déjà à sa portée connue, ou
            // la dépasse (rupture au contact, n° 1658). Il rompt en lançant tout son groupe en couverture, sans rappel :
            // les parasites sont du consommable, le porteur vaut plus et sa perte condamne son groupe.
            bool outranged = carrierRange is not null && sq.Commander.Temperament == Temperament.Prudent && target is not null
                && (_breakAtContact.Contains(sq.Id)
                    || KnownEnemyReach(threats) is { } reachNow && (target.LastPosition - centroid).Length <= reachNow);
            // Le porteur que la nation a retiré (n° 746, 2065) et que l'ennemi tient déjà à portée couvre sa fuite de même.
            if (outranged && !sq.Broken && _declining.Contains(sq.Id)) _covering.Add(sq.Id);
            if ((approached || _recalling.Contains(sq.Id)) && !sq.Broken && !_withdrawn.Contains(sq.Id))
            {
                // Porteur prudent (n° 1650) : s'il tient encore sa distance, il rappelle ses parasites en vol et ne rompt
                // qu'une fois tous rentrés.
                var flying = carrierRange is not null && sq.Commander.Temperament == Temperament.Prudent && !outranged
                    ? ships.Where(s => view.OwnSwarms.Any(w => w.Carrier == s.Id && w.Count > 0)).ToList() : [];
                if (outranged) _covering.Add(sq.Id);
                if (flying.Count > 0)
                {
                    _recalling.Add(sq.Id);
                    commands.AddRange(flying.Select(s => (ICommand)new RecallParasites(s.Id)));
                }
                else
                {
                    _recalling.Remove(sq.Id);
                    _withdrawn.Add(sq.Id);
                }
            }
            // Poste avancé (n° 1546) : le contact est signalé au camp par le partage des pistes (n° 305), puis on fuit.
            if (order == DefenseOrder.Outpost && target is not null) _withdrawn.Add(sq.Id);
            // Tenir à tout prix (n° 1546) : une escadre rompue reste au combat tant qu'elle n'est pas en débandade.
            bool standsBroken = sq.Broken && order == DefenseOrder.HoldAtAllCosts && sq.Cohesion >= CohesionThresholds.Rout;
            // Convoi (n° 1656) : la figure Disengage file vers la sortie, contact ou non.
            bool flees = (sq.Broken && !standsBroken) || _withdrawn.Contains(sq.Id) || sq.Figure == Maneuver.Disengage;
            Maneuver maneuver = flees ? Maneuver.Disengage
                : target is null ? sq.Maneuver
                : sq.Mission == Mission.Pursue || closesIn ? Maneuver.Close // poursuite : on referme, quelle que soit la posture (n° 642)
                : standoff is not null || standsBroken ? Maneuver.HoldRange
                : sq.Maneuver is Maneuver.Pass or Maneuver.Parallel or Maneuver.XPass ? sq.Maneuver // manœuvre de formation tenue (n° 777, 1618)
                : sq.Figure is Maneuver.CrossT or Maneuver.Melee or Maneuver.Disengage ? sq.Figure.Value // figure tenue (n° 1654-1656)
                : ManeuverFor(sq.Posture, ships, target, centroid);
            if (maneuver != sq.Maneuver || target?.TrackId != sq.TargetTrack)
                commands.Add(new SetManeuver(sq.Id, maneuver, target?.TrackId));

            // Infiltration (n° 752) : l'escadre reprend une émission normale quand il faut se battre ou fuir.
            if (sq.Emission != Emission.Normal && LeavesInfiltration(sq, ships, target, centroid))
                commands.Add(new SetEmission(sq.Id, Emission.Normal));

            // Les vaisseaux exécutent l'ordre accepté par l'escadre, pas celui qui vient d'être donné : un ordre
            // passe après le jet de commandement (n° 645, 646), et un échec le retarde d'un impulse.
            // Une formation rompue qui ne peut plus manœuvrer (jauge sous 25) ne rompt pas le contact : elle tient (n° 767).
            bool cornered = sq.Broken && (standsBroken || ReadinessRules.Of(ships, view.OwnSwarms).Maneuver < ReadinessRules.Weak);
            var acceptedManeuver = cornered ? Maneuver.HoldRange : sq.Broken ? Maneuver.Disengage : sq.Maneuver;
            var acceptedTarget = sq.TargetTrack is { } t ? threats.FirstOrDefault(c => c.TrackId == t) : null;
            maneuver = acceptedManeuver;
            target = acceptedTarget;
            var step = view.Plans.TryGetValue(sq.Id, out var plan) ? plan : null;
            var lost = target is null && !sq.Broken && Hunts(sq.Mission) ? LostContact(view, sq) : null;
            Vec2? goal = target is null && !sq.Broken && lost is null ? StepGoal(sq, step, centroid) ?? MissionGoal(view, sq, centroid, _patrolLeg) : null;

            // Couches escadre et vaisseau. Distance de combat de l'escadre : celle qu'elle a choisie, sinon la plus
            // courte des distances de prédilection de ses vaisseaux, pour que tous portent leurs armes (n° 777, 778).
            var reach = new SquadronReach(
                standoff ?? (sq.EngagementRange > 0 ? sq.EngagementRange : ships.Min(EngagementRange)),
                ships.Max(OuterRange), standoff, sq.PivotPercent, sq.Figure == Maneuver.CrossT,
                // Barre en T (n° 1694, IA-P14) : poste tenu à la portée de la batterie de flanc, la plus courte des
                // escadres pour que tous ses vaisseaux portent ; sans arme de flanc, la distance d'engagement.
                ships.Select(FlankReach).Where(r => r > 0).DefaultIfEmpty(0).Min() is var f && f > 0 ? f * PreferredRangeShare : null);
            // Sacrifice inutile (n° 2065) : les parasites n'attaquent pas, et ceux qui sont partis attaquer rentrent. Le
            // groupe qui couvre la fuite de son porteur (n° 1804) garde sa frappe : c'est la protection d'une alliée.
            bool strikesHeld = _strikeOdds.TryGetValue(sq.Id, out int odds) && !_covering.Contains(sq.Id);
            if (!strikesHeld) _strikeDeclined.Remove(sq.Id);
            else
            {
                if (_strikeDeclined.Add(sq.Id)) commands.Add(new DeclineAttack(sq.Id, odds, NationAi.SuicidalAdvantage, Parasites: true));
                commands.AddRange(ships.Where(s => view.OwnSwarms.Any(w => w.Carrier == s.Id && !w.IsMissile && !w.Returning && RecallParasites.IsAttack(w.Mission)))
                    .Select(s => (ICommand)new RecallParasites(s.Id, AttacksOnly: true)));
            }
            int first = commands.Count;
            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (!sq.Broken && !ship.Detached && view.ExitPoints.Count > 0 && Withdraws(sq, ship, ships, view.OwnSwarms, order))
                    commands.Add(new DetachShip(sq.Id, ship.Id));
                var shipGoal = lost is { } l ? SearchGoal(view, sq, l, i, ships.Count) : goal;
                // Un vaisseau détaché (ordre accepté) gagne la sortie pendant que l'escadre continue.
                commands.AddRange(ShipOrders(view, ship, ship.Detached ? Maneuver.Disengage : maneuver, target, shipGoal, threats, reach));
                // Pendant un rappel, et après la rupture d'une prudente, aucune nouvelle sortie (n° 1650), sauf le groupe
                // qui couvre la fuite d'un porteur qui n'a pas pu tenir sa distance (n° 1804).
                bool covering = _covering.Contains(sq.Id);
                bool grounded = _recalling.Contains(sq.Id)
                    || _withdrawn.Contains(sq.Id) && sq.Commander.Temperament == Temperament.Prudent && !covering;
                if ((!sq.Broken || covering) && !grounded) commands.AddRange(ParasiteOrders(view, sq, ship, target, covering, strikesHeld));
            }
            MoveAsOnePawn(commands, first, ships);
        }
        return commands;
    }

    /// <summary>
    /// Une escadre est un pion (n° 1362, 1385) : les vaisseaux qui partagent l'hexagone et le vecteur de leur chef de
    /// file suivent son ordre de poussée, à l'accélération du plus lent, pour garder un vecteur commun. Retenu (CODE) :
    /// le chef de file est le premier vaisseau non détaché ; un vaisseau détaché, sans propulsion ou déjà séparé suit ses
    /// propres ordres. L'accélération commune est arrondie au centième d'hexagone, le pas du crédit de poussée.
    /// </summary>
    public static void MoveAsOnePawn(List<ICommand> commands, int first, IReadOnlyList<ShipState> ships)
    {
        var lead = ships.FirstOrDefault(s => !s.Detached && !s.Design.IsStation);
        if (lead is null) return;
        var pawn = ships.Where(s => !s.Detached && !s.Design.IsStation && s.Hex == lead.Hex && s.Speed == lead.Speed
            && s.Mass > 0 && s.Thrust > 0).ToList();
        if (pawn.Count < 2 || !pawn.Contains(lead)) return;
        int index = commands.FindIndex(first, c => c is SetThrust t && t.Target == lead.Id);
        if (index < 0) return;
        var order = (SetThrust)commands[index];
        double common = Math.Floor(order.Throttle * pawn.Min(s => s.Thrust / s.Mass) * BattleRules.ThrustCreditPerHex) / BattleRules.ThrustCreditPerHex;
        foreach (var ship in pawn)
        {
            int at = commands.FindIndex(first, c => c is SetThrust t && t.Target == ship.Id);
            var mine = order with { Target = ship.Id, Throttle = Math.Min(1, common * ship.Mass / ship.Thrust) };
            if (at >= 0) commands[at] = mine; else commands.Add(mine);
        }
    }

    /// <summary>
    /// Sortie d'infiltration (n° 752, Retenu IA) : une escadre discrète voit sans être vue, mais elle perd au combat
    /// (propulsion, énergie et déflecteurs bridés). Elle repasse en émission normale dès qu'elle est rompue, qu'elle
    /// a subi des pertes, ou que sa menace est à portée de sa plus longue arme. Tant que l'ennemi est hors de portée,
    /// elle reste discrète et l'observe.
    /// </summary>
    private static bool LeavesInfiltration(SquadronState sq, List<ShipState> ships, Contact? target, Vec2 centroid)
    {
        if (sq.Broken || sq.PointsLost > 0) return true;
        if (target is null) return false;
        double reach = ships.SelectMany(s => s.Components).Where(m => m.Functional && m.Weapon is not null)
            .Select(m => m.Weapon!.Range).DefaultIfEmpty(0).Max();
        return (target.LastPosition - centroid).Length <= reach;
    }

    /// <summary>
    /// Retrait d'un vaisseau (n° 763, 765) selon sa jauge offensive : sous 25 il n'apporte plus qu'une cible, on le
    /// détache ; à 50 ou plus il reste en ligne, quel que soit son état. Entre les deux, le prudent le retire et le
    /// téméraire le garde, sauf une pièce à préserver (Retenu IA) : un vaisseau qui vaut plus que la moyenne de
    /// l'escadre, ou exposé (jauge défensive sous 25). Un vaisseau sans arme par construction n'est pas jugé ainsi.
    /// </summary>
    private static bool Withdraws(SquadronState sq, ShipState ship, List<ShipState> ships, IReadOnlyList<SwarmState> swarms,
        DefenseOrder? order = null)
    {
        if (ship.Design.IsStation || (!ship.Components.Any(m => m.Weapon is not null) && ship.Hangar.Count == 0)) return false;
        // Un porteur n'est jamais détaché tant qu'un groupe de ses parasites est en vol : il doit le récupérer (n° 1545).
        if (swarms.Any(w => w.Carrier == ship.Id && w.Count > 0)) return false;
        var state = ReadinessRules.Of(ship, swarms);
        // Tenir à tout prix (n° 1546) : seul un vaisseau épuisé (jauge offensive sous 5) quitte la ligne.
        if (order == DefenseOrder.HoldAtAllCosts) return state.Offense < ReadinessRules.Spent;
        if (state.Offense >= ReadinessRules.Steady) return false;
        if (state.Offense < ReadinessRules.Weak || sq.Commander.Temperament == Temperament.Prudent) return true;
        return ship.Points > ships.Average(s => s.Points) || state.Defense < ReadinessRules.Weak;
    }

    private static Contact? PickTarget(SquadronState sq, List<Contact> threats, Vec2 centroid)
    {
        if (sq.TargetTrack is { } t && threats.FirstOrDefault(c => c.TrackId == t) is { } kept) return kept;
        return threats.OrderBy(c => (c.LastPosition - centroid).Length).ThenBy(c => c.TrackId).FirstOrDefault();
    }

    /// <summary>Posture : agressive referme, équilibrée croise le T si ses vaisseaux portent des armes de flanc, prudente ouvre.</summary>
    private static Maneuver ManeuverFor(Posture posture, List<ShipState> ships, Contact target, Vec2 centroid)
    {
        double range = ships.Max(PreferredRange);
        double distance = (target.LastPosition - centroid).Length;
        bool flankGuns = ships.Any(s => s.Components.Any(m => m.Functional && m.Weapon is { IsDirect: true } && m.Mount == Mount.Flank));
        return posture switch
        {
            Posture.Aggressive => Maneuver.Close,
            Posture.Balanced => flankGuns ? Maneuver.CrossT : Maneuver.HoldRange,
            _ => distance < range ? Maneuver.Open : Maneuver.HoldRange,
        };
    }

    /// <summary>
    /// But propre à la brique de l'étape en cours (n° 728), quand la mission ne suffit pas à la rendre :
    /// « se déplacer » suit ses points de passage dans l'ordre et s'arrête au dernier (la patrouille boucle) ;
    /// « chercher » sans indice parcourt ses points en boucle. Les autres briques suivent leur mission.
    /// </summary>
    private Vec2? StepGoal(SquadronState sq, PlanProgress? plan, Vec2 centroid)
    {
        if (plan?.Current is not { } step || sq.Waypoints.Count == 0) return null;
        switch (step.Brick)
        {
            case StepBrick.Move:
                var (s, start, leg) = _moveLeg.GetValueOrDefault(sq.Id);
                if (s != plan.Step || start != plan.StartImpulse) leg = 0;
                while (leg < sq.Waypoints.Count - 1 && (sq.Waypoints[leg] - centroid).Length <= WaypointReach) leg++;
                _moveLeg[sq.Id] = (plan.Step, plan.StartImpulse, leg);
                return sq.Waypoints[leg];
            case StepBrick.Search:
                int loop = _patrolLeg.GetValueOrDefault(sq.Id);
                if ((sq.Waypoints[loop % sq.Waypoints.Count] - centroid).Length <= WaypointReach) _patrolLeg[sq.Id] = ++loop;
                return sq.Waypoints[loop % sq.Waypoints.Count];
            default:
                return null;
        }
    }

    /// <summary>
    /// Contact perdu à chercher (n° 725) : la piste la plus récente sortie de la mémoire de menace depuis moins
    /// de la durée de recherche du commandant. Un téméraire cherche plus longtemps qu'un prudent.
    /// </summary>
    private static Contact? LostContact(SideView view, SquadronState sq)
    {
        int searchImpulses = sq.Commander.Temperament == Temperament.Bold ? SearchImpulsesBold : SearchImpulsesPrudent;
        return Engageable(view)
            .Where(c => c.LastSeenImpulse > 0 && view.Impulse - c.LastSeenImpulse > ThreatMemoryImpulses
                && view.Impulse - c.LastSeenImpulse <= ThreatMemoryImpulses + searchImpulses)
            .OrderByDescending(c => c.LastSeenImpulse).ThenBy(c => c.TrackId).FirstOrDefault();
    }

    /// <summary>
    /// Point de recherche d'un vaisseau (n° 725, Retenu IA) : un cercle balayé autour de la position estimée
    /// (dernière position prolongée par la dernière vitesse). Un prudent concentre l'escadre sur un même point du
    /// cercle ; un téméraire la disperse sur un cercle deux fois plus large, un vaisseau par secteur : il couvre
    /// plus d'espace mais chaque vaisseau peut tomber seul sur l'ennemi.
    /// </summary>
    private static Vec2 SearchGoal(SideView view, SquadronState sq, Contact lost, int index, int count)
    {
        int age = view.Impulse - lost.LastSeenImpulse;
        var center = lost.LastPosition + lost.LastVelocity * Math.Min(age, SearchExtrapolationImpulses);
        double angle = 2 * Math.PI * (age - ThreatMemoryImpulses) / SearchSweepImpulses;
        double radius = SearchRadius;
        if (sq.Commander.Temperament == Temperament.Bold)
        {
            angle += 2 * Math.PI * index / count;
            radius *= 2;
        }
        return center + new Vec2(Math.Cos(angle), Math.Sin(angle)) * radius;
    }

    /// <summary>But sans contact, selon la mission (n° 371).</summary>
    private static Vec2? MissionGoal(SideView view, SquadronState sq, Vec2 centroid, Dictionary<SquadronId, int> legs)
    {
        Vec2? anchor = sq.Waypoints.Count > 0 ? sq.Waypoints[0] : null;
        Vec2? threat = HostileEmergence(view) is { } z ? z.Center
            : Engageable(view).OrderByDescending(c => c.LastSeenImpulse).ThenBy(c => c.TrackId)
                .Select(c => (Vec2?)c.LastPosition).FirstOrDefault();
        switch (sq.Mission)
        {
            case Mission.Patrol when sq.Waypoints.Count > 0:
                int leg = legs.GetValueOrDefault(sq.Id);
                if ((sq.Waypoints[leg % sq.Waypoints.Count] - centroid).Length <= WaypointReach) legs[sq.Id] = ++leg;
                return sq.Waypoints[leg % sq.Waypoints.Count];
            case Mission.Screen when threat is { } th:
                var home = anchor ?? centroid;
                return home + (th - home) * 0.5;
            case Mission.Scout or Mission.Engage or Mission.Pursue:
                return threat ?? anchor;
            default:
                return anchor;
        }
    }

    /// <summary>Distances de l'escadre : de combat (route parallèle) et la plus longue portée de ses armes (passe).</summary>
    /// <summary><see cref="Standoff"/> : distance tenue par une escadre de porteur, quelle que soit sa manœuvre (n° 1461).</summary>
    /// <summary><see cref="PivotPercent"/> : instant du pivot de la passe en X (n° 1618), venu de la doctrine.</summary>
    private readonly record struct SquadronReach(double Engagement, double Outer, double? Standoff = null, int PivotPercent = 50, bool TFigure = false, double? Flank = null);

    private static IEnumerable<ICommand> ShipOrders(SideView view, ShipState ship, Maneuver maneuver,
        Contact? target, Vec2? goal, List<Contact> threats, SquadronReach reach)
    {
        // Une station ne se déplace pas et sert tous ses flancs (n° 1367) : elle désigne sa cible et tourne d'un sixième
        // de tour quand le flanc exposé s'abîme, selon le tempérament de l'officier (n° 758).
        if (ship.Design.IsStation)
        {
            if (target is not null)
            {
                yield return new FireAt(ship.Id, target.TrackId);
                var temperament = view.Squadrons.FirstOrDefault(s => s.Id == ship.Squadron)?.Commander.Temperament ?? Temperament.Prudent;
                int quarters = StationRotation.Advice(ship, target.LastPosition, temperament);
                if (quarters != 0) yield return new RotateStation(ship.Id, quarters);
            }
            yield break;
        }
        double accel = MaxAcceleration(ship);
        double vmax = accel * CruiseImpulses;
        Vec2 desired = Vec2.Zero; // arrêt par défaut
        Vec2? aim = null;
        (double Heading, double Throttle)? held = null; // cap et poussée imposés par la passe en X

        if (maneuver == Maneuver.Disengage)
        {
            Vec2? exit = view.ExitPoints.OrderBy(p => (p - ship.Position).Length).Select(p => (Vec2?)p).FirstOrDefault();
            // On ne rompt pas à travers l'ennemi (Retenu IA, n° 1651) : si la menace la plus proche barre le chemin
            // de la sortie (plus près de la sortie que nous, du même côté), on s'éloigne d'abord de cette menace.
            var barring = exit is { } x ? threats.Where(c => (x - c.LastPosition).Length < (x - ship.Position).Length
                    && Dot(c.LastPosition - ship.Position, x - ship.Position) > 0)
                .OrderBy(c => (c.LastPosition - ship.Position).Length).ThenBy(c => c.TrackId).FirstOrDefault() : null;
            if (barring is not null) desired = Toward(ship.Position - barring.LastPosition, vmax);
            else if (exit is { } e) desired = Toward(e - ship.Position, vmax);
            else if (target is not null) desired = Toward(ship.Position - target.LastPosition, vmax);
        }
        else if (target is not null && maneuver == Maneuver.XPass)
        {
            var predicted = target.LastPosition + target.LastVelocity * Math.Max(1, view.Impulse - target.LastSeenImpulse + 1);
            held = XPass(ship, target, predicted, reach, vmax, accel);
            aim = predicted;
        }
        else if (target is not null && maneuver == Maneuver.CrossT && reach.TFigure)
        {
            var predicted = target.LastPosition + target.LastVelocity * Math.Max(1, view.Impulse - target.LastSeenImpulse + 1);
            desired = CrossTVelocity(ship, target, predicted, reach, vmax);
            aim = predicted;
        }
        else if (target is not null && maneuver is Maneuver.Pass or Maneuver.Parallel)
        {
            var predicted = target.LastPosition + target.LastVelocity * Math.Max(1, view.Impulse - target.LastSeenImpulse + 1);
            desired = maneuver == Maneuver.Pass
                ? PassVelocity(ship, target, predicted, reach, vmax, accel)
                : ParallelVelocity(view, ship, target, predicted, reach, vmax);
            aim = predicted;
        }
        else if (target is not null)
        {
            var predicted = target.LastPosition + target.LastVelocity * Math.Max(1, view.Impulse - target.LastSeenImpulse + 1);
            var r = predicted - ship.Position;
            double d = r.Length;
            double range = PreferredRange(ship);
            double standoff = reach.Standoff ?? maneuver switch
            {
                Maneuver.Close => range * 0.5,
                Maneuver.Melee => 0, // mêlée : jusqu'au contact (portée 0, n° 1368, 1655)
                Maneuver.Open => range * 1.5,
                _ => range,
            };
            var unit = d > 1e-9 ? r * (1 / d) : new Vec2(1, 0);
            double radial = Math.Clamp((d - standoff) / 3, -vmax, vmax);
            desired = target.LastVelocity + unit * radial;
            // Barre en T choisie par la posture, sans figure : dérive latérale (comportement d'origine).
            if (maneuver == Maneuver.CrossT) desired += new Vec2(-unit.Y, unit.X) * (vmax * 0.5);
            // Plafond de vitesse : sans lui, deux escadres qui recopient chacune la vitesse de l'autre
            // s'emballent (rétroaction) et sortent de la carte sans jamais se battre.
            if (desired.Length > vmax) desired = desired * (vmax / desired.Length);
            aim = predicted;
        }
        else if (goal is { } g)
        {
            var r = g - ship.Position;
            desired = Toward(r, Math.Min(vmax, r.Length / 3));
        }

        // Couche vaisseau : corriger la vitesse, sinon présenter les armes.
        var dv = desired - ship.Velocity;
        double heading = ship.Heading, throttle = 0;
        if (held is { } h)
            (heading, throttle) = h;
        // Figure tenue (n° 1694, IA-P13) : à portée de ses armes de flanc, le vaisseau garde le flanc présenté et ne
        // corrige sa vitesse que pour un gros écart de poste (Retenu IA : la moitié de sa vitesse de croisière).
        else if (accel > 0 && dv.Length > (BroadsideHeld(ship, maneuver, target) ? 0.5 * vmax : 0.25 * accel))
        {
            heading = Math.Atan2(dv.Y, dv.X);
            throttle = Math.Clamp(dv.Length / accel, 0, 1);
        }
        else if (aim is { } a)
        {
            heading = FacingFor(ship, a);
        }
        yield return new SetThrust(ship.Id, throttle, heading);

        if (aim is { } p && target is not null)
        {
            var exposed = HexArcs.ExposedSector(ship.Hex, ship.Facing, Hex.FromPlane(p));
            var flank = exposed is Sector.Port or Sector.Starboard ? exposed : BestFlank(ship);
            if (flank != ship.EngagedFlank) yield return new EngageFlank(ship.Id, flank);
            yield return new FireAt(ship.Id, target.TrackId);
        }
    }

    /// <summary>
    /// Passe de croisement en V (n° 777, Retenu CODE) : tant qu'on se rapproche, ou au-delà de la plus longue portée,
    /// on fonce à pleine vitesse vers la position prévue de la cible, décalé d'un quart de la distance de combat
    /// pour se croiser flanc contre flanc ; une fois croisé, on garde la route et on s'éloigne jusqu'à sortir de
    /// portée, puis on fait demi-tour. Chaque passe enchaîne lanceurs, armes directes, puis lanceurs.
    /// </summary>
    /// <summary>Temps de la passe en X (n° 1618), pour les tests et la chronique.</summary>
    public enum XPassPhase { Approach, Brake, Pivot, Away }

    /// <summary>
    /// Temps de la passe en X (n° 1618) selon la distance <paramref name="distance"/>, le rapprochement et l'instant du
    /// pivot : au-delà de la plus longue portée, on approche proue en avant ; à portée, on freine poupe vers l'ennemi ;
    /// sous l'instant du pivot, on présente le flanc ; une fois croisé et au-delà du pivot, on s'éloigne proue vers
    /// l'ennemi, puis on refait l'approche hors de portée.
    /// </summary>
    public static XPassPhase XPassPhaseOf(double distance, bool closing, double outer, int pivotPercent)
    {
        double pivot = outer * pivotPercent / 100.0;
        if (distance <= pivot) return XPassPhase.Pivot;
        if (distance > outer) return XPassPhase.Approach;
        return closing ? XPassPhase.Brake : XPassPhase.Away;
    }

    /// <summary>
    /// Passe en X en trois temps (n° 1618, précise 786, 787 et 1052). Approche poupe vers l'ennemi pour freiner : seuls
    /// les lanceurs et les armes de poupe portent. Pivot de flanc au croisement : bordée sur deux faces, déflecteur de
    /// flanc levé, sans poussée. Éloignement proue vers l'ennemi, sans poussée : armes de chasse. Le freinage ramène la
    /// vitesse de rapprochement à la moitié de la vitesse de croisière (Retenu CODE). Rend le cap et la poussée.
    /// </summary>
    private static (double Heading, double Throttle) XPass(ShipState ship, Contact target, Vec2 predicted, SquadronReach reach, double vmax, double accel)
    {
        var r = predicted - ship.Position;
        double d = r.Length;
        var unit = d > 1e-9 ? r * (1 / d) : new Vec2(1, 0);
        double bearing = Math.Atan2(unit.Y, unit.X);
        var relative = ship.Velocity - target.LastVelocity;
        double closing = relative.X * unit.X + relative.Y * unit.Y;
        switch (XPassPhaseOf(d, closing > 0 || relative.Length <= accel, reach.Outer, reach.PivotPercent))
        {
            case XPassPhase.Brake:
                return (bearing + Math.PI, accel > 0 ? Math.Clamp((closing - vmax * 0.5) / accel, 0, 1) : 0);
            case XPassPhase.Pivot:
                return (BestFlank(ship) == Sector.Port ? bearing + Math.PI / 2 : bearing - Math.PI / 2, 0);
            case XPassPhase.Away:
                return (bearing, 0);
            default:
            {
                // Approche, décalée comme le X direct pour croiser flanc contre flanc.
                var desired = PassVelocity(ship, target, predicted, reach, vmax, accel);
                var dv = desired - ship.Velocity;
                return accel > 0 && dv.Length > 0.25 * accel
                    ? (Math.Atan2(dv.Y, dv.X), Math.Clamp(dv.Length / accel, 0, 1))
                    : (bearing, 0);
            }
        }
    }

    private static Vec2 PassVelocity(ShipState ship, Contact target, Vec2 predicted, SquadronReach reach, double vmax, double accel)
    {
        var r = predicted - ship.Position;
        double d = r.Length;
        var unit = d > 1e-9 ? r * (1 / d) : new Vec2(1, 0);
        var relative = ship.Velocity - target.LastVelocity;
        double closing = relative.X * unit.X + relative.Y * unit.Y;
        bool opening = closing < 0 && relative.Length > accel;
        if (opening && d < reach.Outer && ship.Velocity.Length > 1e-9)
            return Toward(ship.Velocity, vmax);
        var offset = new Vec2(-unit.Y, unit.X) * (reach.Engagement * 0.25);
        return Toward(r + offset, vmax);
    }

    /// <summary>
    /// Route parallèle (n° 777, Retenu CODE) : on file à côté de l'ennemi, à sa vitesse le long de la route (au moins
    /// la moitié de la vitesse de croisière), et on corrige vers la distance de combat de l'escadre.
    /// Le sens de la route suit celui de l'ennemi, sinon le sien ; à l'arrêt des deux côtés, la parité du camp le
    /// fixe pour que les deux formations partent dans le même sens. Chacun tire vers sa distance : le plus rapide
    /// l'impose.
    /// </summary>
    /// <summary>
    /// Barre en T (n° 1654) : la ligne se place devant la proue de l'ennemi, sur son cap, à sa distance de combat, et
    /// garde ce poste en suivant sa vitesse ; le flanc est présenté par la couche vaisseau (<see cref="FacingFor"/>).
    /// L'ennemi n'y oppose que sa proue. Un ennemi immobile est supposé venir vers nous (Retenu CODE).
    /// </summary>
    private static Vec2 CrossTVelocity(ShipState ship, Contact target, Vec2 predicted, SquadronReach reach, double vmax)
    {
        var course = target.LastVelocity;
        if (course.Length < 0.1) course = ship.Position - predicted;
        double c = course.Length;
        var u = c > 1e-9 ? course * (1 / c) : new Vec2(1, 0);
        var station = predicted + u * (reach.Flank ?? reach.Engagement);
        var desired = target.LastVelocity + (station - ship.Position) * (1.0 / 3);
        return desired.Length > vmax ? desired * (vmax / desired.Length) : desired;
    }

    private static Vec2 ParallelVelocity(SideView view, ShipState ship, Contact target, Vec2 predicted, SquadronReach reach, double vmax)
    {
        var r = predicted - ship.Position;
        double d = r.Length;
        var unit = d > 1e-9 ? r * (1 / d) : new Vec2(1, 0);
        var perp = new Vec2(-unit.Y, unit.X);
        double along = Dot(target.LastVelocity, perp), own = Dot(ship.Velocity, perp);
        double sign = Math.Abs(along) >= 0.1 ? Math.Sign(along)
            : Math.Abs(own) >= 0.1 ? Math.Sign(own)
            : view.Side.Value % 2 == 0 ? 1 : -1;
        along = sign * Math.Max(Math.Abs(along), vmax * 0.5);
        double radial = Math.Clamp((d - reach.Engagement) / 3, -vmax, vmax);
        var desired = perp * along + unit * radial;
        return desired.Length > vmax ? desired * (vmax / desired.Length) : desired;
    }

    /// <summary>
    /// Sorties de parasites, par catégorie (n° 655, Retenu CODE). Bombardiers : frappe sur la piste visée à portée.
    /// Chasseurs : supériorité face à un porteur classé (ses parasites sortiront de là), sinon protection du porteur ;
    /// toujours protection en posture prudente. Reconnaissance : une sortie à la fois, vers la piste visée tant
    /// qu'elle n'est pas identifiée, sinon vers la menace supposée (zone d'émersion, dernier contact).
    /// </summary>
    private static IEnumerable<ICommand> ParasiteOrders(SideView view, SquadronState sq, ShipState ship, Contact? target,
        bool cover = false, bool strikesHeld = false)
    {
        foreach (var entry in ship.Hangar.Where(h => h.Ready > 0))
        {
            double reach = entry.Def.StrikeRadius;
            double? distance = target is null ? null : (target.LastPosition - ship.Position).Length;
            switch (entry.Def.Role)
            {
                case ParasiteRole.Bomber when distance <= reach && !strikesHeld:
                    yield return new LaunchParasites(ship.Id, entry.Def.Id, entry.Ready, ParasiteMission.Strike, target!.TrackId);
                    break;
                case ParasiteRole.Fighter when distance <= reach:
                    // En couverture d'une fuite (n° 1804), ou si attaquer est vain (n° 2065), les chasseurs protègent le porteur.
                    bool superiority = !cover && !strikesHeld && sq.Posture != Posture.Cautious && target!.Hull == HullCategory.Carrier;
                    yield return superiority
                        ? new LaunchParasites(ship.Id, entry.Def.Id, entry.Ready, ParasiteMission.Superiority, target!.TrackId)
                        : new LaunchParasites(ship.Id, entry.Def.Id, entry.Ready, ParasiteMission.Protect);
                    break;
                case ParasiteRole.Recon when !view.OwnSwarms.Any(s => s.Carrier == ship.Id && s.Mission == ParasiteMission.Recon):
                    if (target is { Level: < ContactLevel.Identified } && distance <= reach)
                        yield return new LaunchParasites(ship.Id, entry.Def.Id, 1, ParasiteMission.Recon, target.TrackId);
                    else if (target is null && SuspectedThreat(view) is { } spot && (spot - ship.Position).Length <= reach)
                        yield return new LaunchParasites(ship.Id, entry.Def.Id, 1, ParasiteMission.Recon, Area: spot);
                    break;
            }
        }
    }

    /// <summary>
    /// Contacts que le camp peut viser et poursuivre (n° 1826, 1770) : les ennemis, et les neutres en feu libre.
    /// Un allié ou un neutre hors feu libre n'est ni une cible, ni une menace, ni une piste à rechercher.
    /// </summary>
    private static IEnumerable<Contact> Engageable(SideView view) => view.Contacts.Tracks.Where(c => view.MayEngage(c.TrackId));

    /// <summary>Première zone d'émersion connue d'un camp que l'on peut viser (n° 372, 1826, 1828).</summary>
    private static EmergenceZone? HostileEmergence(SideView view) =>
        view.Emergences.FirstOrDefault(z => view.MayEngageSide(z.Side))
        ?? (view.Emergence is { } e && view.MayEngageSide(e.Side) ? e : null);

    /// <summary>Menace supposée sans contact frais : zone d'émersion adverse, sinon dernier contact connu.</summary>
    private static Vec2? SuspectedThreat(SideView view) =>
        HostileEmergence(view) is { } z ? z.Center
        : Engageable(view).Where(c => c.LastSeenImpulse > 0).OrderByDescending(c => c.LastSeenImpulse).ThenBy(c => c.TrackId)
            .Select(c => (Vec2?)c.LastPosition).FirstOrDefault();

    /// <summary>Cap qui présente les armes : le flanc le mieux armé si le vaisseau en porte, sinon la proue.</summary>
    private static double FacingFor(ShipState ship, Vec2 aim)
    {
        var r = aim - ship.Position;
        double bearing = Math.Atan2(r.Y, r.X);
        bool flankGuns = ship.Components.Any(m => m.Functional && m.Weapon is { IsDirect: true } && m.Mount == Mount.Flank);
        if (!flankGuns) return bearing;
        // Tribord prend les faces suivantes dans le sens horaire (n° 1359), soit +90° du cap dans le plan ; bâbord −90°.
        bool portBest = BestFlank(ship) == Sector.Port;
        return portBest ? bearing + Math.PI / 2 : bearing - Math.PI / 2;
    }

    /// <summary>Plus longue portée des armes de flanc en état (n° 1692), torpilles exclues ; 0 sans arme de flanc.</summary>
    public static double FlankReach(ShipState ship) =>
        ship.Components.Where(m => m.Functional && m.Mount == Mount.Flank && m.Weapon is { IsShortRange: false })
            .Select(m => m.Weapon!.Range).DefaultIfEmpty(0).Max();

    /// <summary>En barre en T ou en V, l'ennemi est à portée des armes de flanc du vaisseau (n° 1694).</summary>
    private static bool BroadsideHeld(ShipState ship, Maneuver maneuver, Contact? target) =>
        maneuver is Maneuver.CrossT or Maneuver.Parallel && target is not null
        && FlankReach(ship) is var r && r > 0 && (target.LastPosition - ship.Position).Length <= r;

    private static Sector BestFlank(ShipState ship)
    {
        int Count(Sector s) => ship.Components.Count(m => m.Functional && m.Weapon is { IsDirect: true } && m.Mount == Mount.Flank && m.Sector == s);
        return Count(Sector.Starboard) > Count(Sector.Port) ? Sector.Starboard : Sector.Port;
    }

    /// <summary>
    /// Distance d'engagement d'une escadre de porteur (n° 1461) : le plus court rayon d'action des groupes de frappe
    /// de ses porteurs (bombardiers, à défaut chasseurs ; aller et retour dans l'autonomie), × 0,65. Null sans porteur.
    /// Le groupe compte qu'il soit au hangar, en vol ou au réarmement : la distance ne saute pas à chaque sortie.
    /// </summary>
    public static double? CarrierRange(IReadOnlyList<ShipState> ships) => StrikeRadius(ships) * CarrierStandoffShare;

    /// <summary>Plus court rayon d'action (aller et retour) des groupes de frappe des porteurs de l'escadre ; null sans porteur.</summary>
    public static double? StrikeRadius(IReadOnlyList<ShipState> ships)
    {
        double? shortest = null;
        foreach (var ship in ships.Where(s => s.Design.Hull == HullCategory.Carrier && !s.Detached))
        {
            var strike = ship.Hangar.Where(h => h.Def.Role == ParasiteRole.Bomber).ToList();
            if (strike.Count == 0) strike = [.. ship.Hangar.Where(h => h.Def.Role == ParasiteRole.Fighter)];
            if (strike.Count == 0) continue;
            double radius = strike.Min(h => h.Def.StrikeRadius);
            shortest = shortest is { } known ? Math.Min(known, radius) : radius;
        }
        return shortest;
    }

    /// <summary>
    /// Porteur dont le groupe de frappe ne peut plus sortir (n° 1536) : aucune unité de frappe (bombardiers, à défaut
    /// chasseurs) au hangar ou au réarmement qui trouve en soute le carburant et l'armement d'une sortie, et aucun
    /// groupe encore en vol (on attend son retour, n° 1545). Faux pour un vaisseau qui n'est pas un porteur à groupe de frappe.
    /// </summary>
    public static bool IsStrikeSpent(ShipState ship, IReadOnlyList<SwarmState> ownSwarms)
    {
        if (ship.Design.Hull != HullCategory.Carrier) return false;
        var strike = ship.Hangar.Where(h => h.Def.Role == ParasiteRole.Bomber).ToList();
        if (strike.Count == 0) strike = [.. ship.Hangar.Where(h => h.Def.Role == ParasiteRole.Fighter)];
        if (strike.Count == 0) return false;
        // Un groupe encore en vol, de frappe ou non, est attendu : le porteur doit le récupérer (n° 1545).
        if (ownSwarms.Any(w => w.Carrier == ship.Id && w.Count > 0)) return false;
        int Stock(StockKind kind) => ship.Components.Where(m => m.Functional && m.Def.EffectsOf<Storage>().Any(e => e.Kind == kind)).Sum(m => m.Stock);
        return !strike.Any(h =>
        {
            if (h.Ready + h.Rearming.Count == 0) return false;
            var armament = h.Weapons.Any(w => w.Family is WeaponFamily.Launcher or WeaponFamily.Torpedo) ? StockKind.Ordnance : StockKind.Ammo;
            return Stock(StockKind.Fuel) >= h.Def.FuelPerSortie * h.Def.BaySlots && Stock(armament) >= h.Def.AmmoPerSortie * h.Def.BaySlots;
        });
    }

    /// <summary>
    /// Arme directe encore utilisable (n° 1544) : un canon ou un rayon en état, dont la soute de munitions n'est pas
    /// vide quand il en consomme.
    /// </summary>
    public static bool HasDirectFire(ShipState ship)
    {
        int ammo = ship.Components.Where(m => m.Functional && m.Def.EffectsOf<Storage>().Any(e => e.Kind == StockKind.Ammo)).Sum(m => m.Stock);
        return ship.Components.Any(m => m.Functional && m.Weapon is { IsDirect: true } w && (w.AmmoPerShot == 0 || ammo >= w.AmmoPerShot));
    }

    public static double CarrierBreakShare(Temperament temperament) =>
        temperament == Temperament.Bold ? CarrierBreakShareBold : CarrierBreakSharePrudent;

    public static double PreferredRange(ShipState ship)
    {
        var ranges = ship.Components.Where(m => m.Functional && m.Weapon is { IsDirect: true }).Select(m => m.Weapon!.Range).ToList();
        return ranges.Count == 0 ? 50 : ranges.Max() * PreferredRangeShare;
    }

    /// <summary>Famille d'armes de prédilection : celle de la classe (n° 778), sinon la plus puissante à bord (Retenu CODE).</summary>
    public static WeaponFamily? FavoredFamily(ShipState ship)
    {
        if (ship.Design.Favored is { } favored) return favored;
        return ship.Components.Where(m => m.Functional && m.Weapon is { IsShortRange: false })
            .GroupBy(m => m.Weapon!.Family)
            .Select(g => (Family: g.Key, Power: g.Sum(m => m.Weapon!.HullDestruction * m.Weapon.ShotsPerImpulse)))
            .OrderByDescending(x => x.Power).ThenBy(x => x.Family)
            .Select(x => (WeaponFamily?)x.Family).FirstOrDefault();
    }

    /// <summary>Distance de combat voulue par un vaisseau : portée de ses armes de prédilection encore en état × 0,8.</summary>
    public static double EngagementRange(ShipState ship)
    {
        var family = FavoredFamily(ship);
        var ranges = ship.Components.Where(m => m.Functional && m.Weapon is { } w && w.Family == family).Select(m => m.Weapon!.Range).ToList();
        return ranges.Count == 0 ? PreferredRange(ship) : ranges.Max() * PreferredRangeShare;
    }

    /// <summary>Plus longue portée des armes en état, lanceurs compris, torpilles exclues.</summary>
    public static double OuterRange(ShipState ship)
    {
        var ranges = ship.Components.Where(m => m.Functional && m.Weapon is { IsShortRange: false }).Select(m => m.Weapon!.Range).ToList();
        return ranges.Count == 0 ? 50 : ranges.Max();
    }

    public static double MaxAcceleration(ShipState ship)
    {
        if (ship.Mass <= 0) return 0;
        if (ship.Components.Length == 0) return ship.Thrust / ship.Mass;
        double thrust = ship.Components.Where(m => m.Functional)
            .Sum(m => (double)m.Def.EffectsOf<Thrust>().Sum(t => t.Amount) * m.EfficiencyPercent / 100);
        return thrust / ship.Mass;
    }

    private static Vec2 Centroid(List<ShipState> ships) =>
        ships.Aggregate(Vec2.Zero, (acc, s) => acc + s.Position) * (1.0 / ships.Count);

    private static double Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;

    private static Vec2 Toward(Vec2 r, double speed)
    {
        double d = r.Length;
        return d < 1e-9 ? Vec2.Zero : r * (speed / d);
    }
}
