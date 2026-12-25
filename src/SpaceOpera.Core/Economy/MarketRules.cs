namespace SpaceOpera.Core.Economy;

/// <summary>
/// Réserves que le marché vise, en shifts (data/market.json, n° 1967 et 1985). Le prix monte quand le stock d'une
/// planète passe sous sa réserve, et baisse quand il la dépasse.
/// </summary>
/// <param name="DemandShifts">Durées propres à certaines ressources : celles dont le manque arrête tout, comme les repas.</param>
/// <param name="DefaultDemandShifts">Durée des autres ressources que la planète consomme.</param>
/// <param name="ProductionShifts">Pour une ressource que la planète ne consomme pas : shifts de sa propre production.</param>
public sealed record MarketRules(IReadOnlyDictionary<string, int> DemandShifts, int DefaultDemandShifts, int ProductionShifts)
{
    /// <summary>Réserve visée, d'après l'offre et la demande du shift.</summary>
    public long Reserve(string resource, long offer, long demand) =>
        demand > 0 ? demand * DemandShifts.GetValueOrDefault(resource, DefaultDemandShifts) : offer * ProductionShifts;
}
