using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PoeTwoPlanner.Core.Build;

public static class BuildSerializer
{
    // Each short-form converter serializes its object form with options that lack its own converter (to avoid
    // recursion) but still carry the others, so e.g. a skill's support_skills keep their short form.
    private static readonly Lazy<JsonSerializerOptions> PassiveInner = new(() => Create(typeof(BuildPassive)));
    private static readonly Lazy<JsonSerializerOptions> SkillInner = new(() => Create(typeof(BuildSkill)));
    private static readonly Lazy<JsonSerializerOptions> SupportInner = new(() => Create(typeof(BuildSupport)));
    private static readonly Lazy<JsonSerializerOptions> Options = new(() => Create(null));

    public static BuildFile Deserialize(string json)
    {
        BuildFile? build;
        try
        {
            build = JsonSerializer.Deserialize<BuildFile>(json, Options.Value);
        }
        catch (JsonException ex)
        {
            throw new BuildFormatException($"Not a valid .build file: {ex.Message}", ex);
        }
        if (build is null) throw new BuildFormatException("Not a valid .build file: it is empty.");
        if (build.Passives is { } passives)
        {
            for (var i = 0; i < passives.Count; i++)
                if (string.IsNullOrEmpty(passives[i]?.Id))
                    throw new BuildFormatException($"Not a valid .build file: passive {i + 1} has no id.");
        }
        return build;
    }

    public static string Serialize(BuildFile build) => JsonSerializer.Serialize(build, Options.Value);

    /// <summary>Deep copy through JSON, so the copy shares no mutable state with the original.</summary>
    public static BuildFile Clone(BuildFile build) => Deserialize(Serialize(build));

    private static JsonSerializerOptions Create(Type? withoutConverterFor)
    {
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = BuildJsonContext.Default,
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            PropertyNameCaseInsensitive = true,
            AllowTrailingCommas = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            // Keep apostrophes etc. readable ("Kalandra's Touch") instead of '.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        if (withoutConverterFor != typeof(BuildPassive))
            options.Converters.Add(new ShortFormConverter<BuildPassive>(() => PassiveInner.Value));
        if (withoutConverterFor != typeof(BuildSkill))
            options.Converters.Add(new ShortFormConverter<BuildSkill>(() => SkillInner.Value));
        if (withoutConverterFor != typeof(BuildSupport))
            options.Converters.Add(new ShortFormConverter<BuildSupport>(() => SupportInner.Value));
        return options;
    }
}

public sealed class BuildFormatException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Reads an entry given either as "id" or as { "id": ..., ... }; writes "id" when nothing else is set.</summary>
internal sealed class ShortFormConverter<T>(Func<JsonSerializerOptions> inner) : JsonConverter<T>
    where T : class, IShortFormEntry, new()
{
    public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.String => new T { Id = reader.GetString()! },
            JsonTokenType.StartObject => JsonSerializer.Deserialize<T>(ref reader, inner()),
            JsonTokenType.Null => null,
            _ => throw new JsonException($"Expected a string or an object for {typeof(T).Name}."),
        };

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        if (value.HasOnlyId) writer.WriteStringValue(value.Id);
        else JsonSerializer.Serialize(writer, value, inner());
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(BuildFile))]
internal sealed partial class BuildJsonContext : JsonSerializerContext;
