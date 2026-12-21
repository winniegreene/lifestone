using System.Globalization;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>Price the extra armour casts before committing a complete, scored outfit. The keep still sees the winner.</summary>
internal static class OutfitPayback
{
    // Two Armory stints on Dec 20 lasted 50 and 51 min. Their second passes took 73 and 80 s for 17 casts each.
    internal const double HuntSeconds = 3000;
    internal const double SecondsPerCast = 4.5;
    internal const double RefreshWindow = 120;

    internal static bool Wait(OutfitVerdict worn, OutfitVerdict pick, int recasts, double horizon, out double saved)
    {
        saved = 0;
        if (recasts <= 0 || !worn.Survives || !pick.Survives || !(worn.XpPerHour > 0) || !(pick.XpPerHour > 0)
            || !double.IsFinite(worn.XpPerHour) || !double.IsFinite(pick.XpPerHour)
            || (worn.HealthLost > 0 && pick.HealthLost <= worn.HealthLost * (1 - OutfitHealthTie.Cut / 100.0))
            || (worn.Death > 0 && pick.Death < worn.Death && worn.Death - pick.Death >= 0.001))
        {
            return false;
        }

        saved = Math.Max(0, horizon * (1 - worn.XpPerHour / pick.XpPerHour));
        return saved < recasts * SecondsPerCast;
    }

    internal static OutfitSearchResult Check(OutfitSearchResult result, ArmourBuffLedger ledger, double now, uint? fieldMask,
        Action<string> log, out double? retryAt)
    {
        retryAt = null;
        if (!result.Made || result.Plan.Kind is not (ArmourSetKind.Wear or ArmourSetKind.Fetch)
            || result.Profiles.FirstOrDefault() is not { Fills: false, Pick: { } pick } run)
        {
            return result;
        }

        var incoming = result.Plan.Pieces.Where(p => p.Place != ArmourPlace.Worn && !ledger.NotEnchanted.Contains(p.Guid)).ToArray();
        if (incoming.Length == 0)
        {
            return result;
        }

        var worn = run.Worn.Pieces.Select(p => p.Guid).ToArray();
        var recasts = 0;
        var next = double.PositiveInfinity;
        foreach (var line in ArmourBanes.AllArmourLines)
        {
            if (fieldMask is { } mask && !ArmourBanes.KeptInField(line, mask))
            {
                continue;
            }

            // One cast covers the entire set. Charge only a line already active and missing on a new piece.
            var remaining = double.PositiveInfinity;
            var active = false;
            foreach (var guid in worn)
            {
                if (ledger.TryGet(guid, line, out var entry))
                {
                    active = true;
                    if (entry.TimeKnown)
                    {
                        remaining = Math.Min(remaining, entry.ExpiresAt - now);
                    }
                }
            }

            if (active && remaining > RefreshWindow && incoming.Any(p => !ledger.TryGet(p.Guid, line, out var e) || (e.TimeKnown && e.ExpiresAt <= now)))
            {
                recasts++;
                next = Math.Min(next, remaining);
            }
        }

        var horizon = Math.Min(HuntSeconds, next);
        if (!Wait(run.Worn.Score, pick.Score, recasts, horizon, out var saved))
        {
            return result;
        }

        // Do not split a mixed set. Its predicted survival and rate belong to the combination.
        var why = string.Create(CultureInfo.InvariantCulture, $"defer outfit until refresh: {saved:0.##} s of hunting gained over {horizon:0} s, {recasts} extra armour casts cost about {recasts * SecondsPerCast:0.#} s");
        log("outfit: " + why);
        if (double.IsFinite(next))
        {
            retryAt = now + next - RefreshWindow;
        }

        return result with { Plan = new ArmourSetPlan(ArmourSetKind.Keep, [], [], 0, why) { Ground = result.Plan.Ground } };
    }
}
