namespace e_commerce.Tests.Infrastructure;

/// <summary>
/// The API registers Mapster through DI at startup; tests build services by hand,
/// so the same mapping configuration is applied once here.
/// </summary>
internal static class MapsterBootstrap
{
    private static readonly Lazy<bool> Initialized = new(() =>
    {
        TypeAdapterConfig.GlobalSettings.Scan(typeof(MappingConfigurations).Assembly);
        return true;
    });

    public static void EnsureInitialized() => _ = Initialized.Value;
}
