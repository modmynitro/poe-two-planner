using System.Text.Json;
using System.Text.Json.Serialization;

namespace PoeTwoPlanner.Core.Sprites;

/// <summary>A region of a sprite sheet image, in sheet pixels.</summary>
public readonly record struct SpriteRect(int X, int Y, int W, int H);

/// <summary>
/// A sprite atlas from GGG's poe2-skilltree-export assets (TexturePacker-style JSON next to a .webp image).
/// Frame keys look like "notableActive:Art/2DArt/SkillIcons/passives/Foo.png" or "frame:NotableFrameAllocated".
/// </summary>
public sealed class SpriteSheet
{
    private readonly Dictionary<string, SpriteRect> _frames;

    private SpriteSheet(string image, int width, int height, double scale, Dictionary<string, SpriteRect> frames)
    {
        Image = image;
        Width = width;
        Height = height;
        Scale = scale;
        _frames = frames;
    }

    /// <summary>Image file name, relative to the JSON file.</summary>
    public string Image { get; }

    public int Width { get; }
    public int Height { get; }

    /// <summary>Sheet pixels per original pixel (0.5 means the sheet is stored at half size).</summary>
    public double Scale { get; }

    public IReadOnlyDictionary<string, SpriteRect> Frames => _frames;

    public bool TryGet(string key, out SpriteRect rect) => _frames.TryGetValue(key, out rect);

    public static SpriteSheet Parse(string json) =>
        From(JsonSerializer.Deserialize(json, SpriteJsonContext.Default.RawSheet));

    public static async Task<SpriteSheet> ParseAsync(Stream json, CancellationToken ct = default) =>
        From(await JsonSerializer.DeserializeAsync(json, SpriteJsonContext.Default.RawSheet, ct));

    private static SpriteSheet From(RawSheet? raw)
    {
        if (raw?.Meta is null) throw new InvalidDataException("Sprite sheet JSON has no meta section.");
        var frames = raw.Frames.ToDictionary(
            kv => kv.Key,
            kv => new SpriteRect(kv.Value.Frame.X, kv.Value.Frame.Y, kv.Value.Frame.W, kv.Value.Frame.H),
            StringComparer.Ordinal);
        var scale = double.TryParse(raw.Meta.Scale, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var s) && s > 0 ? s : 1;
        return new SpriteSheet(raw.Meta.Image, raw.Meta.Size.W, raw.Meta.Size.H, scale, frames);
    }
}

internal sealed class RawSheet
{
    public Dictionary<string, RawFrame> Frames { get; set; } = [];
    public RawMeta? Meta { get; set; }
}

internal sealed class RawFrame
{
    public RawRect Frame { get; set; } = new();
}

internal sealed class RawRect
{
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; }
    public int H { get; set; }
}

internal sealed class RawMeta
{
    public string Image { get; set; } = "";
    public string? Scale { get; set; }
    public RawRect Size { get; set; } = new();
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, NumberHandling = JsonNumberHandling.AllowReadingFromString)]
[JsonSerializable(typeof(RawSheet))]
internal sealed partial class SpriteJsonContext : JsonSerializerContext;
