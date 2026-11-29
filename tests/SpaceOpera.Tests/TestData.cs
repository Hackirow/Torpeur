namespace SpaceOpera.Tests;

using SpaceOpera.Data;

internal static class TestData
{
    private static readonly Lazy<Catalog> _catalog = new(() =>
        CatalogLoader.LoadFromDirectory(Path.Combine(AppContext.BaseDirectory, "data")));

    public static Catalog Catalog => _catalog.Value;
}
