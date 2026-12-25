using System.Text.RegularExpressions;

namespace PoeTwoPlanner.Web.Services;

public static partial class StatText
{
    /// <summary>Turns tree markup like "[Hit|Hits] against [Armour]" into "Hits against Armour".</summary>
    public static string Plain(string stat) => Tag().Replace(stat, m => m.Groups[2].Success ? m.Groups[2].Value : m.Groups[1].Value);

    /// <summary>Strips in-game additional_text markup such as "&lt;gold&gt;{text}" down to "text".</summary>
    public static string PlainBuildText(string text)
    {
        // Tags nest, e.g. "<b>{<gold>{text}}", so strip the innermost ones until nothing changes.
        for (var previous = ""; previous != text;)
        {
            previous = text;
            text = BuildTag().Replace(text, "$1");
        }
        return text;
    }

    [GeneratedRegex(@"\[([^|\]]+)(?:\|([^\]]+))?\]")]
    private static partial Regex Tag();

    [GeneratedRegex(@"<[^>]+>\{([^{}]*)\}")]
    private static partial Regex BuildTag();
}
