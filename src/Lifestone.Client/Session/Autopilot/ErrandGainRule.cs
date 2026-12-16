using System.Globalization;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// What an errand's own steps put in her pack at their peak (<see cref="ErrandGainRule.GainOf"/>), from the quest file and what she holds now.
/// </summary>
/// <param name="Items">The most items the errand's steps hold at once: a hunt-until's count less what she holds of it, a pick-up's and a buy's count; a combine takes two and gives one (its count off), a give takes its count.</param>
/// <param name="Burden">Their burden at the peak, from a copy she holds; an item of which she holds no copy adds nothing and is named in <see cref="Unknown"/>.</param>
/// <param name="Unknown">The items whose burden is unknown (no copy held: the quest file names no burden), joined, or null.</param>
public sealed record ErrandGain(int Items, int Burden, string? Unknown);

/// <summary>
/// The burden an errand's steps add to her pack at their peak, read by the hunt's stock to leave room under the load line for it (<see cref="HuntStockNeed.GainBurden"/>). Pure: the caller reads what she holds.
/// </summary>
public static class ErrandGainRule
{
    /// <summary>
    /// The errand's gain over every step of <paramref name="quest"/>.
    /// </summary>
    /// <param name="quest">The quest.</param>
    /// <param name="held">How many of a weenie class she holds now.</param>
    /// <param name="burdenEach">The burden each of a weenie class she holds a copy of, or null when she holds none.</param>
    public static ErrandGain GainOf(Quest quest, Func<uint, int> held, Func<uint, int?> burdenEach)
    {
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(burdenEach);
        var running = new Dictionary<uint, int>(); // wcid (0: unnamed) -> items gained (or, negative, taken) by the errand's steps so far
        var peakItems = 0;
        var peakBurden = 0;
        var unknown = new List<string>();
        var combined = new HashSet<uint>(); // the sources of the no-roll links a hunt combines as it goes
        foreach (var step in quest.Steps)
        {
            var wcid = step.Item?.Wcid ?? 0u;
            var transient = 0; // the objects held on the way over the step's end state (a looted item before its combine)
            switch (step.Kind)
            {
                case QuestStepKind.HuntUntil when step.Item?.Wcid is { } hunted:
                    var want = step.Count ?? 1;
                    var chain = QuestCombineChain.Of(quest, hunted);
                    if (chain.Count > 1)
                    {
                        // the hunt combines as it goes, so its room is the chain's end state, not the loose count: each item of the chain changes by its end count less what she holds now, and the most objects held on the
                        // way (a looted item before its pair is combined) is the step's peak
                        var (end, peakObjects) = QuestCombineChain.Simulate(chain, held, want);
                        for (var j = 0; j < chain.Count; j++)
                        {
                            Add(running, chain[j], end[j] - held(chain[j]));
                            if (j < chain.Count - 1)
                            {
                                combined.Add(chain[j]);
                            }
                        }

                        transient = Math.Max(0, peakObjects - end.Sum());
                    }
                    else
                    {
                        Add(running, hunted, Math.Max(0, want - QuestCombineChain.HuntHeld(quest, step, held))); // the equivalents along the quest's no-roll chain
                    }

                    break;
                case QuestStepKind.PickUp:
                case QuestStepKind.Buy:
                    Add(running, wcid, step.Count ?? 1);
                    break;
                case QuestStepKind.Combine when QuestCombineChain.IsNoRollLink(step) && combined.Contains(wcid):
                    break; // the hunt made its end state already: the step finds its result held (done already, QuestStation)
                case QuestStepKind.Combine:
                    Add(running, wcid, -2 * (step.Count ?? 1)); // two in, one out: each combine is one item fewer
                    Add(running, step.Expect.Item?.Wcid ?? wcid, step.Count ?? 1);
                    break;
                case QuestStepKind.Give:
                    Add(running, wcid, -(step.Count ?? 1));
                    break;
                default:
                    break;
            }

            // the pack relative to now: a combine or a give may take items she held before the errand (signed per weenie), so the totals are net
            var items = 0;
            var burden = 0;
            var unread = new List<string>();
            foreach (var (w, n) in running)
            {
                items += n;
                var each = w == 0 ? null : burdenEach(w);
                burden += each is { } known ? n * known : 0;
                if (n > 0 && each is null)
                {
                    unread.Add(w == 0 ? "an item the file names no weenie of" : Named(quest, w) ?? string.Create(CultureInfo.InvariantCulture, $"weenie {w}"));
                }
            }

            if (items + transient > peakItems)
            {
                peakItems = items + transient;
                unknown = unread; // the items at the peak whose burden no held copy gives
            }

            peakBurden = Math.Max(peakBurden, burden);
        }

        return new ErrandGain(peakItems, peakBurden, unknown.Count == 0 ? null : string.Join(", ", unknown));
    }

    private static string? Named(Quest quest, uint wcid) =>
        quest.Steps.Select(s => s.Item?.Wcid == wcid ? s.Item : s.Expect.Item?.Wcid == wcid ? s.Expect.Item : null).FirstOrDefault(t => t is not null)?.ToString();

    private static void Add(Dictionary<uint, int> running, uint wcid, int n) => running[wcid] = running.GetValueOrDefault(wcid) + n;
}
