using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class ResupplyRun
{
    // A planned upgrade can use operating coin before the villa is funded. Do
    // not change any notes for it or dip into a funded purchase or rent.
    internal static long VisitBudget(long coins, long notes, EverySpellReserve reserve)
    {
        var purse = coins + notes;
        var operating = reserve.Supplies + reserve.BuffBot + reserve.Planned;
        var protectedAmount = purse >= reserve.Villa ? operating + reserve.Villa : operating;
        return Math.Max(0, Math.Min(coins - reserve.Planned, purse - protectedAmount));
    }

    internal static IEnumerable<ScrivenerSpell> VisitUpgrades(ScrivenerCatalog catalog, IEnumerable<LearnNeed> plan,
        uint vendor, IReadOnlySet<int> tiers, Func<uint, bool> knows)
    {
        foreach (var need in plan)
        {
            if ((need.VisitTier ?? need.Line.OnVisitTier) is not { } tier || !tiers.Contains(tier)
                || !(need.Kind == LearnNeedKind.Later || (need.Kind == LearnNeedKind.Known && need.Target == tier - 1)))
            {
                continue;
            }

            var line = catalog.LineSpells(need.Line.Name);
            // A daily already checked whether a higher rank can be cast reliably.
            if (!line.Any(s => (s.Level == tier || (need.VisitTier is null && s.Level > tier)) && knows(s.SpellId))
                && line.FirstOrDefault(s => s.Level == tier && s.Sellers.Any(v => v.VendorWcid == vendor)) is { } spell)
            {
                yield return spell;
            }
        }
    }

    // Only extend a fully funded, already selected trip, at the same counter
    // and tier. A failed check leaves the ordinary plan and refusal memory intact.
    private void AddVisitScrolls(HuntingGround ground, List<(LearnLine Learn, TownTripPlan Plan, int Price)> trip,
        long coins, List<TownTripPurse.Note> notes, int freeMain, int freeAll)
    {
        var catalog = ScrivenerCatalog.Default;
        var budget = VisitBudget(coins, notes.Sum(n => (long)n.Face * n.Stack), EverySpellReserveFor(ground, []));
        foreach (var stop in trip.GroupBy(t => t.Plan.Candidate.Wcid).ToList())
        {
            var tiers = stop.Select(t => catalog.Spell(t.Learn.SpellId)?.Level ?? 0).ToHashSet();
            foreach (var spell in VisitUpgrades(catalog, _planNeeds, stop.Key, tiers, id => S.State.Self.Spellbook.Knows(id)))
            {
                var learn = new LearnLine(spell.SpellId, spell.Name, spell.ScrollWcid, stop.Key);
                var price = catalog.ScrivenerOf(stop.Key)!.PriceOf(spell.ScrollValue);
                if (price > budget || trip.Any(t => t.Learn.SpellId == spell.SpellId) || ScrollsHeld(spell.ScrollWcid).Count > 0
                    || LearnBefore(learn, out _) != LearnReason.None)
                {
                    continue;
                }

                var check = TownTripPurse.Judge(coins, notes, TownTripPurse.ScrivenersTakeNotes, freeMain, freeAll,
                    [.. trip.Select(t => new TownTripPurse.Line(t.Learn.Name, t.Price)), new TownTripPurse.Line(learn.Name, price)]);
                if (check.Goes && check.Waits.Count == 0 && check.NotesChanged == 0)
                {
                    trip.Add((learn, stop.First().Plan, price));
                    budget -= price;
                    Log(Text($"learn: same counter: adding {spell.Name} ({spell.SpellId}) for {price} at {stop.Key}, {budget} visit coin left"));
                }
            }
        }
    }
}
