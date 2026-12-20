namespace SpaceOpera.Core.Definitions;

/// <summary>
/// Base 100 des composants navals (n° 1436) : les attributs abstraits (énergie, masse, poussée, bouclier,
/// perturbation, pénétration, armure, senseurs, signature, management) valent dix fois leurs anciennes valeurs.
/// Les grandeurs comptées ne changent pas : hommes, cases, ressources, impulses, portées en cases, pourcentages, et la
/// destruction, qui reste en cases (n° 1438). Là où un attribut abstrait rencontre une grandeur comptée, on divise par
/// <see cref="Factor"/> pour garder les mêmes rapports.
/// </summary>
public static class BaseScale
{
    public const int Factor = 10;
}
