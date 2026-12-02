namespace Targem.Engines;

public static class EngineRegistry
{
    /// <summary>All engines, in fallback order.</summary>
    public static IReadOnlyList<TranslationEngine> All { get; } =
    [
        new GoogleFreeEngine(),
        new AzureEngine(),
        new DeepLEngine(),
        new GoogleCloudEngine(),
        new MyMemoryEngine(),
        new LibreTranslateEngine(),
    ];

    public static TranslationEngine? Find(string? id) => All.FirstOrDefault(e => e.Info.Id == id);
}
