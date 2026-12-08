using System.Globalization;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>One thing an order asked for, as the HUD tells it.</summary>
/// <param name="Do">The item's kind (go, get, buy, equip, use, give).</param>
/// <param name="Thing">The item's name, read from the object table or the item catalogue at the move; null when neither names it.</param>
public readonly record struct PlainErrandItem(string Do, string? Thing);

/// <summary>What an order of the owner's or a model's asked for, as the HUD tells it (docs/session.md section 212).</summary>
/// <param name="Items">The order's items, in its order.</param>
public sealed record PlainErrand(IReadOnlyList<PlainErrandItem> Items);

public static partial class AutopilotPlain
{
    /// <summary>The most names one kind of item lists before the sentence gives the count.</summary>
    private const int ErrandNames = 2;

    /// <summary>What the order asked for, as the words after "Doing what you asked: ": "putting on Olthoi Helm, then buying 3 items".</summary>
    public static string ErrandWords(PlainErrand errand)
    {
        var parts = new List<string>();
        var kinds = new List<string>();
        foreach (var item in errand.Items)
        {
            if (!kinds.Contains(item.Do))
            {
                kinds.Add(item.Do);
            }
        }

        foreach (var kind in kinds)
        {
            var count = 0;
            var names = new List<string>();
            foreach (var item in errand.Items)
            {
                if (item.Do != kind)
                {
                    continue;
                }

                count++;
                if (!string.IsNullOrWhiteSpace(item.Thing) && !names.Contains(item.Thing))
                {
                    names.Add(item.Thing);
                }
            }

            var every = names.Count == count && count <= ErrandNames;
            var things = every ? string.Join(" and ", names) : null;
            var n = count.ToString(CultureInfo.InvariantCulture);
            parts.Add(kind switch
            {
                "equip" => "putting on " + (things ?? (count == 1 ? "a piece" : n + " pieces")),
                "buy" => "buying " + (things ?? (count == 1 ? "an item" : n + " items")),
                "get" => "getting " + (things ?? (count == 1 ? "an item" : n + " items")),
                "give" => "handing over " + (things ?? (count == 1 ? "an item" : n + " items")),
                "use" => "using " + (things ?? (count == 1 ? "an item" : n + " items")),
                "go" => "travelling where you sent her",
                _ => count == 1 ? "one more task" : n + " more tasks",
            });
        }

        return parts.Count == 0 ? "your order" : string.Join(", then ", parts);
    }
}
