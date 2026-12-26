using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>Best legal replacement in one of the outfits chosen at the last gear review.</summary>
internal sealed record PeridotUpgrade(string Profile, double Gain, int Work)
{
    internal static void Project(List<GearKeepPiece> pieces, OutfitSearchResult search,
        IReadOnlyList<WornPiece> worn, IReadOnlySet<uint> pool, IReadOnlyDictionary<uint, OutfitVector> vectors,
        Func<uint, bool>? pinned, double margin)
    {
        var fixedWorn = worn.Where(w => !pool.Contains(w.Guid)).ToList();
        var byId = worn.ToDictionary(w => w.Guid);
        foreach (var run in search.Profiles)
        {
            // Compare fast with fast, using this profile's actual lore and reference pack.
            if (run.Pick is not { } pick || run.Profile.Terms.Gear is null) continue;
            var outfit = pick.Pieces.Select(p => byId.TryGetValue(p.Guid, out var w) ? w : ArmourSetRule.AsWorn(p)).ToList();
            for (var i = 0; i < pieces.Count; i++)
            {
                var spare = pieces[i];
                if (!spare.Held || !spare.IsSpare || spare.Piece.Place is not (ArmourPlace.Pack or ArmourPlace.Koji) ||
                    !vectors.TryGetValue(spare.Guid, out var vector) || vector.Jewellery ||
                    (vector.Shape & GearCoverage.Body) == 0 || pinned?.Invoke(spare.Guid) == true ||
                    spare.Piece.Piece.Appraisal is not { ArmorLevel: > 0, Workmanship: >= 1 and <= 10 } face ||
                    (face.Int(171) ?? 0) != 0 || (face.Int(179) ?? 0) != 0 ||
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
                var after = run.Profile.Terms.Evaluate(trial, run.Profile.Lore, out _, run.Memo);
                if (!after.Survives) continue;
                var gain = OutfitScore.Gain(pick.Fast, after, search.Tie);
                if (double.IsFinite(gain) && gain > margin && gain > (spare.Peridot?.Gain ?? 0))
                    pieces[i] = spare with { Peridot = new(run.Profile.Name, gain, face.Workmanship.Value) };
            }
        }
    }
}
