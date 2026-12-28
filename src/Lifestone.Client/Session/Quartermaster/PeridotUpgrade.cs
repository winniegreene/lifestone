using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>A legal upgrade for the current ground at Qwinnie's present skills.</summary>
internal sealed record PeridotUpgrade(string Profile, double Gain, int Work)
{
    internal const int MaxWork = 5;

    internal bool WorthDoing => Profile == "now" && Work is >= 1 and <= MaxWork && double.IsFinite(Gain) && Gain > 0;

    internal static bool Eligible(Appraisal face) =>
        face is { Success: true, ArmorLevel: > 0, Workmanship: >= 1 and <= MaxWork } &&
        (face.Int(114) ?? 0) == 0 && (face.Int(171) ?? 0) == 0 && (face.Int(179) ?? 0) == 0;

    internal static void Project(List<GearKeepPiece> pieces, OutfitSearchResult search,
        IReadOnlyList<WornPiece> worn, IReadOnlySet<uint> pool, IReadOnlyDictionary<uint, OutfitVector> vectors,
        Func<uint, bool>? pinned, double margin)
    {
        // The first profile is the current ground. A later ground or projected Lore cannot authorize an imbue.
        var run = search.Profiles.FirstOrDefault();
        if (!search.Made || run?.Profile is not { Name: "now", Lore: null, Terms.Gear: not null } ||
            run.Pick is not { } pick) return;

        var fixedWorn = worn.Where(w => !pool.Contains(w.Guid)).ToList();
        var byId = worn.ToDictionary(w => w.Guid);
        var outfit = pick.Pieces.Select(p => byId.TryGetValue(p.Guid, out var w) ? w : ArmourSetRule.AsWorn(p)).ToList();
        for (var i = 0; i < pieces.Count; i++)
        {
            var spare = pieces[i];
            if (!spare.Held || !spare.IsSpare || spare.Piece.Place is not (ArmourPlace.Pack or ArmourPlace.Koji) ||
                !vectors.TryGetValue(spare.Guid, out var vector) || vector.Jewellery || vector.Light != OutfitLight.Now ||
                (vector.Shape & GearCoverage.Body) == 0 || pinned?.Invoke(spare.Guid) == true ||
                spare.Piece.Piece.Appraisal is not { } face || !Eligible(face) ||
                fixedWorn.Any(w => (w.Coverage & vector.Shape) != 0)) continue;

            // A coat can replace several plates, but must not open a hole or remove a pin.
            var trial = new List<WornPiece>(fixedWorn);
            var legal = true;
            foreach (var w in outfit)
            {
                if ((w.Coverage & vector.Shape) == 0) trial.Add(w);
                else if (pinned?.Invoke(w.Guid) == true || (w.Coverage & GearCoverage.Body & ~vector.Shape) != 0)
                {
                    legal = false;
                    break;
                }
            }
            if (!legal) continue;
            trial.Add(ArmourSetRule.AsWorn(spare.Piece) with { PreviewPeridot = true });
            var after = run.Profile.Terms.Evaluate(trial, null, out _, run.Memo);
            if (!after.Survives) continue;
            // Compare like scores against both the selected outfit and what she is wearing.
            var gain = OutfitScore.Gain(pick.Fast, after, search.Tie);
            if (double.IsFinite(gain) && gain > margin && OutfitScore.Gain(run.Worn.Fast, after, search.Tie) > margin)
                pieces[i] = spare with { Peridot = new(run.Profile.Name, gain, face.Workmanship!.Value) };
        }
    }
}
