using PoeTwoPlanner.Web.Services;

namespace PoeTwoPlanner.Web.Tests;

public sealed class StatTextTests
{
    [Theory]
    [InlineData("10% increased [Armour]", "10% increased Armour")]
    [InlineData("[Hit|Hits] against you", "Hits against you")]
    [InlineData("[A|B] and [C]", "B and C")]
    [InlineData("no markup", "no markup")]
    public void Plain_strips_tree_markup(string input, string expected) => Assert.Equal(expected, StatText.Plain(input));

    [Theory]
    [InlineData("<gold>{Take this}", "Take this")]
    [InlineData("<b>{<gold>{nested}} text", "nested text")]
    [InlineData("plain {braces}", "plain {braces}")]
    public void PlainBuildText_strips_nested_tags(string input, string expected) =>
        Assert.Equal(expected, StatText.PlainBuildText(input));
}
