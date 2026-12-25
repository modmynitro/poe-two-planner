using System.Text.Json.Nodes;
using PoeTwoPlanner.Core.Build;

namespace PoeTwoPlanner.Core.Tests;

public sealed class BuildSerializerTests
{
    [Fact]
    public void Reads_string_and_object_entries()
    {
        var build = BuildSerializer.Deserialize(Fixtures.Read("sample.build"));

        Assert.Equal("Sample Titan", build.Name);
        Assert.Equal("Warrior1", build.Ascendancy);
        Assert.Equal(6, build.Passives!.Count);
        Assert.True(build.Passives[0].HasOnlyId);
        Assert.Equal("<gold>{Take strength}", build.Passives[1].AdditionalText);
        Assert.Equal(1, build.Passives[2].WeaponSet);
        Assert.Equal(12, build.Passives[2].LevelInterval!.Value.GetInt32());
        Assert.True(build.Passives[5].ExtensionData!.ContainsKey("future_field"));

        Assert.Equal("Metadata/Items/Gems/SkillGemBoneshatter", build.Skills![0].Id);
        var supports = build.Skills[1].SupportSkills!;
        Assert.Equal("Metadata/Items/Gems/SupportGemFastForward", supports[0].Id);
        Assert.Equal(30, supports[1].LevelInterval!.Value.GetInt32());

        Assert.Equal("Kalandra's Touch", build.InventorySlots![1].UniqueName);
        Assert.True(build.ExtensionData!.ContainsKey("unknown_top_level"));
    }

    [Fact]
    public void Round_trips_without_losing_data()
    {
        var original = Fixtures.Read("sample.build");
        var written = BuildSerializer.Serialize(BuildSerializer.Deserialize(original));

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(original), JsonNode.Parse(written)), written);
        Assert.Contains("Kalandra's Touch", written);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("null")]
    public void Rejects_invalid_input(string json) =>
        Assert.Throws<BuildFormatException>(() => BuildSerializer.Deserialize(json));
}
