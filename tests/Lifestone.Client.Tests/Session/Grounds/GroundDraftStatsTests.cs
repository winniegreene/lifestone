using System.Text.Json;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>The draft writes a creature's health and Magic Defense by reference to the bestiary's tables when they hold the same number, and as numbers when they do not (<see cref="GroundDraft.WriteStats"/>).</summary>
public sealed class GroundDraftStatsTests
{
    private const uint BloodShreth = 4110;

    private static JsonElement Written(DraftCreature creature)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            GroundDraft.WriteStats(w, creature);
            w.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray()).RootElement.Clone();
    }

    [Fact]
    public void A_fact_the_table_holds_at_the_same_number_is_named_by_reference_and_not_copied()
    {
        // Blood Shreth: health 38 and Magic Defense 33, the world database's rows (ground-creature-numbers.txt, cave-of-alabree)
        var json = Written(new DraftCreature(BloodShreth, "Blood Shreth", 8) { MaxHealth = 38, MagicDefense = 33 });

        Assert.Equal(["max_health", "magic_defence"], json.GetProperty("from_bestiary").EnumerateArray().Select(e => e.GetString()!).ToArray());
        Assert.False(json.TryGetProperty("max_health", out _));
        Assert.False(json.TryGetProperty("magic_defence", out _));
    }

    [Fact]
    public void A_fact_the_table_holds_at_another_number_or_not_at_all_is_written_as_the_draft_read_it()
    {
        var other = Written(new DraftCreature(BloodShreth, "Blood Shreth", 8) { MaxHealth = 39, MagicDefense = 33 });
        Assert.Equal(39, other.GetProperty("max_health").GetInt32());
        Assert.Equal(["magic_defence"], other.GetProperty("from_bestiary").EnumerateArray().Select(e => e.GetString()!).ToArray());

        var unknown = Written(new DraftCreature(0xFFFFFFF0u, "No such kind", null) { MaxHealth = 10, MagicDefense = 5 });
        Assert.Equal((10, 5), (unknown.GetProperty("max_health").GetInt32(), unknown.GetProperty("magic_defence").GetInt32()));
        Assert.False(unknown.TryGetProperty("from_bestiary", out _));
    }
}
