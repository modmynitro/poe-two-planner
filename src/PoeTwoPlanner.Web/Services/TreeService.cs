using PoeTwoPlanner.Core.Sprites;
using PoeTwoPlanner.Core.Tree;

namespace PoeTwoPlanner.Web.Services;

/// <summary>Loads the passive tree data and node art once per app session.</summary>
public sealed partial class TreeService(HttpClient http, ILogger<TreeService> logger)
{
    public const string AssetBase = "data/assets/";

    private Task<PassiveTree>? _tree;
    private Task<NodeArt?>? _art;

    public Task<PassiveTree> GetAsync() => _tree ??= LoadTreeAsync();

    /// <summary>The icon and frame sprites, or null if they could not be loaded (the tree then falls back to plain shapes).</summary>
    public Task<NodeArt?> GetArtAsync() => _art ??= LoadArtAsync();

    private async Task<PassiveTree> LoadTreeAsync()
    {
        await using var stream = await http.GetStreamAsync("data/tree.json");
        return await TreeLoader.LoadAsync(stream);
    }

    private async Task<NodeArt?> LoadArtAsync()
    {
        try
        {
            var sheets = await Task.WhenAll(LoadSheetAsync("skills.json"), LoadSheetAsync("skills-disabled.json"), LoadSheetAsync("frame.json"));
            return new NodeArt(sheets[0], sheets[1], sheets[2]);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or System.Text.Json.JsonException)
        {
            LogArtFailed(logger, ex);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not load node art; drawing plain shapes instead.")]
    private static partial void LogArtFailed(ILogger logger, Exception ex);

    private async Task<SpriteSheet> LoadSheetAsync(string file)
    {
        await using var stream = await http.GetStreamAsync(AssetBase + file);
        return await SpriteSheet.ParseAsync(stream);
    }
}
