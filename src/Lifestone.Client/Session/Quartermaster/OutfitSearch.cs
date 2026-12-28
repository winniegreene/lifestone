using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using Lifestone.Client.Scheduling;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>When a piece's spells light for her.</summary>
public enum OutfitLight
{
    /// <summary>Lit now: her Arcane Lore meets its activation, or it has no spell.</summary>
    Now,

    /// <summary>Dark now; lit once her Arcane Lore reaches its ItemDifficulty (<see cref="OutfitVector.LoreAt"/>).</summary>
    Lore,

    /// <summary>Never lit for her as she is built (a skill, a heritage, or a limit that lore does not lift).</summary>
    Never,

    /// <summary>The piece can be recharged. Its magic contributes nothing until then.</summary>
    Drained,
}

/// <summary>
/// One piece as the outfit search compares it (docs/rating.md, "The outfit search"): its spell lines with the extract's values, its armour against each damage type, its shape, burden and when it lights.
/// </summary>
/// <param name="Guid">The piece (a banked piece's book guid).</param>
/// <param name="Shape">Its coverage (ClothingPriority) for armour and clothing; its jewellery slots (EquipMask) for jewellery.</param>
/// <param name="Jewellery">True for jewellery and the trinket.</param>
/// <param name="Lines">Each spell line by (enchantment type, key) with its strength: the extract's value, or its distance from 1 for a multiplier; a spell outside the extract is a line of its own, keyed (0, id).</param>
/// <param name="Armour">Its protection against each of the seven damage types (slash to lightning, <see cref="RatingElements.Names"/>).</param>
/// <param name="Burden">Its burden.</param>
/// <param name="Light">When it lights.</param>
/// <param name="LoreAt">The Arcane Lore it lights at, for <see cref="OutfitLight.Lore"/>; 0 otherwise.</param>
public sealed record OutfitVector(uint Guid, uint Shape, bool Jewellery, IReadOnlyDictionary<(uint Type, uint Key), double> Lines, double[] Armour, int Burden, OutfitLight Light, int LoreAt)
{
    private const double Eps = 1e-9;

    /// <summary>The places of its shape: two for a pair of wrists or fingers, one for every other.</summary>
    public int Places => Jewellery ? Math.Max(1, BitOperations.PopCount(Shape)) : 1;

    /// <summary>The piece's vector.</summary>
    /// <param name="piece">The piece, appraised.</param>
    /// <param name="skills">Her numbers: the activation is read on them (<see cref="SelfEquipJudge.ActivationUnmet"/>, <see cref="SelfEquipJudge.LoreShort"/>).</param>
    public static OutfitVector Of(GearCandidate piece, IGearSkills skills)
    {
        ArgumentNullException.ThrowIfNull(piece);
        ArgumentNullException.ThrowIfNull(skills);
        var a = piece.Appraisal ?? throw new ArgumentException("the piece is not appraised", nameof(piece));
        var jewellery = GearScore.SlotOf(piece.ItemType, piece.Coverage, piece.ValidLocations) == GearSlot.Jewellery;
        var lines = new Dictionary<(uint, uint), double>();
        foreach (var id in a.Spells)
        {
            var (key, strength) = AceCantripStatMods.Of(id) is { } m ? ((m.Type, m.Key), (m.Type & EnchantmentRules.Multiplicative) != 0 ? Math.Abs(1 - m.Value) : Math.Abs(m.Value)) : ((0u, id), 1.0);
            lines[key] = Math.Max(lines.GetValueOrDefault(key), strength);
        }

        var level = jewellery ? 0 : ArmourBase.Level(a);
        var armour = new double[RatingElements.Count];
        for (var e = 0; e < armour.Length; e++)
        {
            armour[e] = level == 0 ? 0 : GearScore.ModVs(a, RatingElements.BitOf(e), out _);
        }

        var (light, at) = WearScore.SpellsOff(a, skills) is null
            ? (OutfitLight.Now, 0)
            : SelfEquipJudge.LoreShort(a, skills, out var lore, out var difficulty) is not null && WearScore.SpellsOff(a, SelfEquipJudge.WithLore(skills, lore, difficulty)) is null
                ? (OutfitLight.Lore, difficulty)
                : (OutfitLight.Never, 0);
        if (light == OutfitLight.Never && a.ItemMaxMana > 1 && a.ItemMana is 0 or 1 && SelfEquipJudge.ActivationUnmet(a, skills) is null)
        {
            light = OutfitLight.Drained;
        }

        return new OutfitVector(piece.Guid, jewellery ? piece.ValidLocations & ArmourStore.JewelleryLocations : piece.Coverage, jewellery, lines, armour, piece.Burden, light, at)
        {
            Level = level, Workmanship = level > 0 && a.Workmanship is > 0 and var work ? work : int.MaxValue,
            MeleeImbued = WornPiece.HasPeridot(a.Ints),
        };
    }

    internal int Level { get; init; }
    internal bool MeleeImbued { get; init; }
    internal int Workmanship { get; init; } = int.MaxValue;

    private int LightKey => Light switch { OutfitLight.Now => 0, OutfitLight.Lore => LoreAt, OutfitLight.Drained => int.MaxValue - 1, _ => int.MaxValue };

    internal bool CoversLines(OutfitVector other) => LightKey <= other.LightKey
        && (MeleeImbued || !other.MeleeImbued)
        && other.Lines.All(line => Lines.TryGetValue(line.Key, out var value) && value >= line.Value - Eps);

    /// <summary>
    /// True when this piece dominates <paramref name="other"/>: the same shape, at least its strength on every line it has, at least its armour against each damage type, lit no later and no heavier; a piece equal on all of it
    /// dominates only one of a higher guid.
    /// </summary>
    /// <param name="other">The other piece.</param>
    public bool Dominates(OutfitVector other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (Shape != other.Shape || Jewellery != other.Jewellery || Burden > other.Burden || Level < other.Level || Workmanship > other.Workmanship || !CoversLines(other))
        {
            return false;
        }

        var strict = MeleeImbued != other.MeleeImbued || Level > other.Level || Workmanship < other.Workmanship || LightKey < other.LightKey || Burden < other.Burden
            || Lines.Count > other.Lines.Count || other.Lines.Any(line => Lines[line.Key] > line.Value + Eps);

        for (var e = 0; e < Armour.Length; e++)
        {
            if (Armour[e] < other.Armour[e] - Eps)
            {
                return false;
            }

            strict |= Armour[e] > other.Armour[e] + Eps;
        }

        return strict || Guid < other.Guid;
    }
}

/// <summary>One plan the search makes: an outfit for a ground, on her sheet at an Arcane Lore.</summary>
/// <param name="Name">now, next 1, next 2 or reach.</param>
/// <param name="Ground">The ground's key.</param>
/// <param name="GroundName">The ground's name, for the player's sentences.</param>
/// <param name="Terms">The outfit score on that ground (<see cref="OutfitScoreDesk"/>): her sheet in an outfit, the fast score, the exact score.</param>
/// <param name="Lore">The Arcane Lore the pieces light at, or null for hers.</param>
public sealed record OutfitProfile(string Name, string Ground, string GroundName, OutfitTerms Terms, int? Lore);

/// <summary>One outfit the search weighed, with its sheet and its fast score.</summary>
/// <param name="Pieces">Its pieces (armour, clothing, jewellery), worn ones included.</param>
/// <param name="Sheet">Her sheet in it.</param>
/// <param name="Fast">Its fast score.</param>
public sealed record OutfitCandidate(IReadOnlyList<OwnedArmour> Pieces, HerSheet Sheet, OutfitVerdict Fast)
{
    /// <summary>The outfit's key: its guids in order.</summary>
    public string Key { get; } = OutfitSearch.KeyOf(Pieces);

    /// <summary>The exact score, once the thinking thread has run it; the fast score where the profile has none.</summary>
    public OutfitVerdict? Exact { get; internal set; }

    /// <summary>The score the pick reads: the exact one when run, else the fast one.</summary>
    public OutfitVerdict Score => Exact ?? Fast;
}

/// <summary>One profile's search, its counts and its finalists.</summary>
public sealed class OutfitProfileRun
{
    internal OutfitProfileRun(OutfitProfile profile) => Profile = profile;

    internal OutfitFastMemo? Memo { get; init; }

    /// <summary>The profile.</summary>
    public OutfitProfile Profile { get; }

    /// <summary>The pieces searched, after the pool's refusals and the dominance pruning.</summary>
    public int Pool { get; internal set; }

    /// <summary>The pieces dominance left out.</summary>
    public int Dominated { get; internal set; }

    /// <summary>The covers of her body found.</summary>
    public int Covers { get; internal set; }

    /// <summary>True when the covers reached <see cref="ArmourSetRule.MaxSets"/>.</summary>
    public bool Bound { get; internal set; }

    /// <summary>The sheets built and scored.</summary>
    public int Sheets { get; internal set; }

    /// <summary>What she wears now, scored.</summary>
    public OutfitCandidate Worn { get; internal set; } = null!;

    /// <summary>The finalists, the best fast scores first; what she wears among them.</summary>
    public List<OutfitCandidate> Finalists { get; } = [];

    /// <summary>The pick after the exact scores (or the fast ones where none ran), or null before.</summary>
    public OutfitCandidate? Pick { get; internal set; }

    /// <summary>The pick's gain over what she wears, in the active score's units (<see cref="OutfitScore.Gain"/>).</summary>
    public double Gain { get; internal set; }

    /// <summary>True when the pick replaces what she wears (its gain is over the swap margin), or adds to it (<see cref="Fills"/>).</summary>
    public bool Changes { get; internal set; }

    /// <summary>What she wears with its empty places filled (<see cref="OutfitSearch.Fill"/> from her worn pieces, no replacement), or null where nothing fits a free place.</summary>
    public OutfitCandidate? Filled { get; internal set; }

    /// <summary>True when the pick is <see cref="Filled"/>: no outfit beats hers over the margin, and the pieces for her empty places do not lower her score. A free place asks no margin (docs/rating.md, "The outfit search").</summary>
    public bool Fills { get; internal set; }
    /// <summary>True when the health key decided the pick's gain (<see cref="OutfitScore.ByHealth"/>): <see cref="Gain"/> is in percent of the health lost a fight, not of the hour.</summary>
    public bool GainByHealth { get; internal set; }

    /// <summary>The same profile searched with the health key, for the report's line (<c>--outfit-armour=report</c>); null otherwise. Nothing acts on it.</summary>
    public OutfitProfileRun? Would { get; internal set; }

    /// <summary>The unit of <see cref="Gain"/> in words.</summary>
    internal string GainUnit => Worn.Fast.Gear.HasValue ? " equipment points" : GainByHealth ? "% of the health she loses a fight" : "% of the hour";
}

/// <summary>The search's answer: the plan for the ground she sets off for, the other profiles' outfits, and the log lines.</summary>
/// <param name="Plan">The plan for the ground she sets off for, handed on as the set rule's (<see cref="ArmourSetMemory"/>, <see cref="ArmourSetSwap"/>, <see cref="BuffBot.BankBook.AskBacks"/>).</param>
/// <param name="Profiles">Every profile's run.</param>
/// <param name="Lines">The log lines (spec's <c>outfit:</c> line per profile).</param>
public sealed record OutfitSearchResult(ArmourSetPlan Plan, IReadOnlyList<OutfitProfileRun> Profiles, IReadOnlyList<string> Lines)
{
    /// <summary>True when the plan was made from the scores; false for a plan that keeps what she wears because the search did not finish (<see cref="OutfitSearch.LateTodo"/>).</summary>
    public bool Made { get; init; } = true;

    // The keep ranks alternatives on precisely the pool and skill readings that produced the plan.
    internal IReadOnlyList<OwnedArmour>? Pool { get; init; }
    internal IReadOnlyDictionary<uint, OutfitVector>? Vectors { get; init; }

    /// <summary>The health key the picks were ordered by (<c>--outfit-armour=on</c>), or null: the gear keep's worths order by it too.</summary>
    public OutfitHealthTie? Tie { get; init; }

    /// <summary>
    /// True when the plan for this ground names <paramref name="piece"/>: by guid, or, for a piece the bot held, by name, type and coverage (a give-back makes a new guid, as <see cref="ArmourSetSwap.FetchedGuid"/> reads it).
    /// Only a plan to wear (<see cref="ArmourSetPlan.Wanted"/>) names a piece: a plan that keeps what she wears, waits on lore or was not made names nothing, so nothing new goes on.
    /// </summary>
    /// <param name="piece">A piece she holds.</param>
    public bool Names(GearCandidate piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        return Made && Plan.Wanted && Plan.Pieces.Concat(Plan.Jewellery).Any(p => p.Guid == piece.Guid
            || (p.Place == ArmourPlace.Koji && string.Equals(p.Piece.Name, piece.Name, StringComparison.Ordinal) && p.Piece.ItemType == piece.ItemType && p.Piece.Coverage == piece.Coverage));
    }
}

/// <summary>
/// The whole-outfit search (<c>--outfit-search</c>; docs/rating.md, "The outfit search"): outfits over everything she owns, armour, clothing and jewellery, the robe one piece among them, ranked by the outfit score
/// (<see cref="OutfitScore"/>) for her ground now, the next two grounds of her ladder and the lore she reaches within <see cref="ReachLevels"/> levels.
/// <list type="bullet">
/// <item><b>The pool:</b> every piece of <see cref="ArmourStore.ViewAll(GameState, out int)"/> she can wield and that needs no defence skill (the owner's rule); worn pieces always.</item>
/// <item><b>Dominance:</b> within a shape a piece goes when another dominates it (<see cref="OutfitVector.Dominates"/>), two others for a ring or a bracelet; a worn or pinned piece never goes.</item>
/// <item><b>Body:</b> every exact cover of the parts her armour covers now (<see cref="ArmourSetRule.Covers"/>), the robe one piece of four parts, up to <see cref="ArmourSetRule.MaxSets"/>. A cover covers every part she covers now, so
/// no part goes bare.</item>
/// <item><b>The free places</b> of the best <see cref="CoversFilled"/> covers and of hers (underwear, neck, wrists, fingers, trinket) are filled greedily by the fast score each piece adds, then improved by single replacements.</item>
/// <item><b>Finalists:</b> the best <see cref="Finalists"/> by the fast score and what she wears. Their exact scores run as one job on the thinking thread (<see cref="OutfitSearchJob.RunExact"/>); <see cref="OutfitScore.Compare"/>
/// picks, and the pick replaces what she wears only over the swap margin.</item>
/// <item><b>The health key</b> (<c>--outfit-armour</c>): at on every order above, the fills, the covers, the finalists and the pick, is <see cref="OutfitScore.Compare"/> with <see cref="OutfitHealthTie"/>; at report the profile is
/// searched a second time with it, beside the acting search, for its line alone.</item>
/// </list>
/// Deterministic: every order ends on the guids.
/// </summary>
public static class OutfitSearch
{
    /// <summary>The finalists that get the exact score, beside what she wears (the build spec, section 2).</summary>
    public const int Finalists = 8;

    /// <summary>The covers, best by the fast score with her jewellery as it is, whose free places are filled: a bound on the visit's sheets. Her own cover is filled besides.</summary>
    public const int CoversFilled = 8;

    /// <summary>The levels ahead the reach profile reads her Arcane Lore at (design section 4, "growth").</summary>
    public const int ReachLevels = 10;

    /// <summary>
    /// How long the station waits for the exact scores on the thinking thread. One spot ranking is 81 ms on one thread (docs/rating.md section 7: 1,066 maps in 10.8 s on 8 threads), and a visit asks at most four profiles of
    /// nine; the bound is ten times their 2.9 s, so a thinking thread busy with a walk's plan still finishes inside it.
    /// </summary>
    public const double WaitSeconds = 30;

    /// <summary>A search the thinking thread did not finish in time.</summary>
    /// <summary>The cores the visit's search scores on, the thinking thread among them, every one at below-normal priority (the owner, 2026-12-11; docs/thinking-thread.md).</summary>
    public const int Cores = 4;

    public const string LateTodo = "TODO(outfit-search-late): the outfit search and its exact scores did not finish inside its wait; she keeps what she wears this visit (no retry)";

    /// <summary>The covers reached the bound.</summary>
    public const string MaxSetsTodo = "TODO(outfit-max-sets): the body's covers reached the bound; the covers past it are not weighed";

    /// <summary>The reach lore is read as if all her experience went to lore.</summary>
    public const string ReachShareTodo = "TODO(outfit-reach-spend-share): the reach lore counts every point of the experience to its levels as spent on Arcane Lore, an upper bound; the share the spend gives lore is not read";

    /// <summary>The outfit's key: its guids in order.</summary>
    /// <param name="pieces">Its pieces.</param>
    public static string KeyOf(IEnumerable<OwnedArmour> pieces)
    {
        var guids = pieces.Select(p => p.Guid).ToArray();
        Array.Sort(guids);
        // The cache looks up each trial outfit several times. Format its sorted ids in one allocation.
        return string.Create(Math.Max(0, guids.Length * 9 - 1), guids, static (dest, ids) =>
        {
            for (var i = 0; i < ids.Length; i++)
            {
                if (i != 0)
                {
                    dest[i * 9 - 1] = ',';
                }

                ids[i].TryFormat(dest[(i * 9)..], out _, "X8", CultureInfo.InvariantCulture);
            }
        });
    }

    /// <summary>
    /// The Arcane Lore she can buy within <paramref name="ahead"/> levels: her lore on her own plus the ranks that <paramref name="share"/> of the experience between her level and that level buys on her lore's list
    /// (<see cref="XpTableData"/>), and never over <paramref name="ceiling"/> (<see cref="ArmourSetRule.LoreCeiling"/>). With the share 1 it is an upper bound (<see cref="ReachShareTodo"/>). Null when her lore, the table or
    /// the ceiling is not read.
    /// </summary>
    /// <param name="q">Her qualities.</param>
    /// <param name="table">The XpTable.</param>
    /// <param name="standing">Her Arcane Lore on her own now.</param>
    /// <param name="ceiling">The most Arcane Lore she can reach.</param>
    /// <param name="why">The reading in words.</param>
    /// <param name="ahead">How many levels ahead.</param>
    /// <param name="share">The share of that experience counted as spent on Arcane Lore, 0 to 1.</param>
    public static int? ReachLore(PlayerQualities q, XpTableData? table, int? standing, int? ceiling, out string why, int ahead = ReachLevels, double share = 1)
    {
        ArgumentNullException.ThrowIfNull(q);
        var c = CultureInfo.InvariantCulture;
        if (standing is not { } now || ceiling is not { } top || table is null)
        {
            why = "her Arcane Lore, its ceiling or the XpTable is not read";
            return null;
        }

        if (!q.TryGetSkill(MageTemplate.ArcaneLore, out var skill) || skill.AdvancementClass < SkillRules.TrainedClass)
        {
            why = string.Create(c, $"Arcane Lore {now}, untrained: no rank can be bought");
            return now;
        }

        return ReachLore(Math.Max(1, q.Level), skill.Ranks, skill.Experience, now, top, table.CharacterLevelXpList, skill.AdvancementClass >= SkillRules.SpecializedClass ? table.SpecializedSkillXpList : table.TrainedSkillXpList, out why, ahead, share);
    }

    /// <summary>The reach lore on the XpTable's lists (see the public overload).</summary>
    internal static int ReachLore(int level, uint ranks, uint experience, int now, int top, IReadOnlyList<ulong> levels, IReadOnlyList<uint> list, out string why, int ahead = ReachLevels, double share = 1)
    {
        var to = Math.Min(level + ahead, levels.Count - 1);
        var all = level >= levels.Count - 1 ? 0UL : levels[to] - levels[level];
        var budget = share >= 1 ? all : (ulong)(all * Math.Max(0, share));
        var spent = experience + budget;
        var rank = (int)ranks;
        while (rank + 1 < list.Count && list[rank + 1] <= spent)
        {
            rank++;
        }

        var reach = Math.Min(top, now + (rank - (int)ranks));
        var c = CultureInfo.InvariantCulture;
        why = share >= 1
            ? string.Create(c, $"Arcane Lore {now} plus the {rank - (int)ranks} rank(s) the {budget} experience from level {level} to {to} buys, under the ceiling {top}: {reach}; {ReachShareTodo}")
            : string.Create(c, $"Arcane Lore {now} plus the {rank - (int)ranks} rank(s) that {share * 100:0.##}% of the {all} experience from level {level} to {to} buys ({budget}), under the ceiling {top}: {reach}");
        return reach;
    }

    /// <summary>
    /// The search's game-thread part: its inputs frozen, nothing scored. <paramref name="frame"/> (<see cref="HerFrame.Frozen"/>) gives the profiles' sheets and the pool's skills; the pins are read now. The rest
    /// runs on the thinking thread (<see cref="OutfitSearchStart.Run"/>), including the final pick in the live visit.
    /// </summary>
    /// <param name="owned">Everything she owns, worn pieces as <see cref="ArmourPlace.Worn"/>.</param>
    /// <param name="worn">What she wears and wields now.</param>
    /// <param name="context">Her numbers and pins.</param>
    /// <param name="terms">The wear pick's terms: the swap margin.</param>
    /// <param name="profiles">The profiles, "now" first.</param>
    /// <param name="frame">Her state frozen, or null where the profiles' sheets and the context's skills read no live state.</param>
    /// <param name="time">The session's clock, which times the parts for the cost line; null: not timed.</param>
    /// <param name="armour">The health key's mode (<c>--outfit-armour</c>).</param>
    /// <param name="weighing">The pieces weighed as she looted them, or null: each is weighed in the pool.</param>
    public static OutfitSearchStart Begin(IReadOnlyList<OwnedArmour> owned, IReadOnlyList<WornPiece> worn, GearContext context, WearTerms terms, IReadOnlyList<OutfitProfile> profiles, HerFrame? frame, TimeProvider? time = null, GearJudgeMode armour = GearJudgeMode.Off, OutfitWeighing? weighing = null)
    {
        ArgumentNullException.ThrowIfNull(owned);
        ArgumentNullException.ThrowIfNull(worn);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(profiles);
        var started = time?.GetTimestamp() ?? 0;
        var pinned = owned.Where(p => context.Pinned?.Invoke(p.Guid) == true).Select(p => p.Guid).ToHashSet();
        var frozen = new GearContext(frame is null ? context.Skills : new QualitiesSkills(frame.Qualities), context.Element, context.DamageTypes, context.Useful, context.SpellName)
        {
            Pinned = pinned.Contains,
            LitBy = frame is null ? context.LitBy : guid => WearScore.LitOn(frame.Qualities, guid),
        };
        var over = new Dictionary<OutfitTerms, OutfitTerms>(ReferenceEqualityComparer.Instance);
        OutfitTerms Over(OutfitTerms t) => over.TryGetValue(t, out var o) ? o
            : over[t] = frame is null ? t with { Gear = t.Gear?.Over(null) } : t.Over(frame);
        List<OutfitProfile> frozenProfiles = [.. profiles.Select(p => p with { Terms = Over(p.Terms) })];
        return new OutfitSearchStart([.. owned], [.. worn], frozen, terms, frozenProfiles, time, armour, weighing, time is null ? 0 : time.GetElapsedTime(started).TotalMilliseconds);
    }

    /// <summary>
    /// The search proper: the pool, dominance, the covers, the fills and the finalists of each profile, with their sheets and fast scores. The exact scores run after it (<see cref="OutfitSearchJob.RunExact"/>), then
    /// <see cref="OutfitSearchJob.Finish"/> picks. The town visit runs both on the thinking thread (<see cref="Begin"/>).
    /// </summary>
    /// <param name="owned">Everything she owns (<see cref="ArmourStore.ViewAll(GameState, out int)"/>), worn pieces as <see cref="ArmourPlace.Worn"/>.</param>
    /// <param name="worn">What she wears and wields now (<see cref="SelfEquipJudge.Worn"/>): a piece the search does not weigh, the caster among them, stays in every outfit's sheet.</param>
    /// <param name="context">Her numbers; its pins are never dropped.</param>
    /// <param name="terms">The wear pick's terms: the swap margin.</param>
    /// <param name="profiles">The profiles, "now" first.</param>
    /// <param name="time">The session's clock, which times the two parts for the cost line; null: not timed.</param>
    /// <param name="armour">The health key's mode (<c>--outfit-armour</c>): off, the order without it; report, a second search with it for the log; on, every order with it.</param>
    /// <param name="weighing">The pieces weighed as she looted them, or null: each is weighed in the pool.</param>
    /// <param name="gang">The helper threads the scores are shared with, or null: the asking thread alone. Every pick is the same either way.</param>
    public static OutfitSearchJob Prepare(IReadOnlyList<OwnedArmour> owned, IReadOnlyList<WornPiece> worn, GearContext context, WearTerms terms, IReadOnlyList<OutfitProfile> profiles, TimeProvider? time = null, GearJudgeMode armour = GearJudgeMode.Off, OutfitWeighing? weighing = null, BelowNormalGang? gang = null)
    {
        ArgumentNullException.ThrowIfNull(owned);
        ArgumentNullException.ThrowIfNull(worn);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(profiles);
        var started = time?.GetTimestamp() ?? 0;
        var pool = Pool(owned, context, out var refused, out var dominated, out var vectors, weighing);
        var tie = new OutfitHealthTie(terms.Weights.SwapMargin);
        var acting = armour == GearJudgeMode.On ? tie : null;
        double? Lit(OwnedArmour p) => vectors.GetValueOrDefault(p.Guid) is { Light: OutfitLight.Now, Lines.Count: > 0 } v
            && WearScore.SpellsCount(ArmourSetRule.AsWorn(p), context.Skills, 0, context.LitBy) ? v.Lines.Values.Sum() : null;
        var runs = new OutfitProfileRun[profiles.Count];
        var memo = weighing?.Scores ?? new OutfitFastMemo();
        memo.KeepOnly(profiles.Select(p => p.Terms));
        void One(int i)
        {
            var cache = new ConcurrentDictionary<string, Lazy<OutfitCandidate>>(StringComparer.Ordinal);
            Func<OwnedArmour, double?>? lit = profiles[i].Terms.FillsOnGain ? null : Lit;
            var run = Search(profiles[i], pool, worn, dominated, lit, acting, cache, memo, gang, context.Pinned);
            if (armour == GearJudgeMode.Report)
            {
                run.Would = Search(profiles[i], pool, worn, dominated, lit, tie, cache, memo, gang, context.Pinned);
            }

            runs[i] = run;
        }

        if (gang is null)
        {
            for (var i = 0; i < runs.Length; i++)
            {
                One(i);
            }
        }
        else
        {
            gang.For(runs.Length, One);
        }

        return new OutfitSearchJob(runs, vectors, terms.Weights.SwapMargin, refused, time is null ? 0 : time.GetElapsedTime(started).TotalMilliseconds) { Time = time, Acting = acting, Tie = tie, Pool = pool };
    }

    /// <summary>The pool: the pieces she can wield that need no defence skill (worn pieces always), less the dominated ones; ordered by shape, then guid.</summary>
    internal static List<OwnedArmour> Pool(IReadOnlyList<OwnedArmour> owned, GearContext context, out int refused, out int dominated, out Dictionary<uint, OutfitVector> vectors, OutfitWeighing? weighing = null)
    {
        var kept = new List<(OwnedArmour Piece, OutfitVector Vector)>();
        var stamp = weighing is null ? null : OutfitWeighing.StampOf(context.Skills);
        refused = 0;
        foreach (var p in owned.DistinctBy(p => p.Guid))
        {
            var a = p.Piece.Appraisal;
            if (p.Place != ArmourPlace.Worn && (a is not { IsNotFound: false } || SelfEquipJudge.WieldUnmet(a, context.Skills) is not null || KeepAsideRule.DefenceSkillNeeded(a, context.GreatJudge?.Plan) is not null))
            {
                refused++;
                continue;
            }

            if (a is { IsNotFound: false })
            {
                var vector = weighing is null ? OutfitVector.Of(p.Piece, context.Skills) : weighing.Vector(p.Piece, context.Skills, stamp!);
                if (p.Place == ArmourPlace.Worn && vector.Light != OutfitLight.Now && context.LitBy?.Invoke(p.Guid) == true)
                {
                    vector = vector with { Light = OutfitLight.Now, LoreAt = 0 };
                }

                kept.Add((p, vector));
            }
        }

        vectors = kept.ToDictionary(k => k.Piece.Guid, k => k.Vector);
        var pool = new List<OwnedArmour>();
        dominated = 0;
        foreach (var group in kept.GroupBy(k => (k.Vector.Jewellery, k.Vector.Shape)).OrderBy(g => g.Key.Jewellery).ThenBy(g => g.Key.Shape))
        {
            var members = group.ToList();
            foreach (var (piece, vector) in members.OrderBy(m => m.Piece.Guid))
            {
                var never = piece.Place == ArmourPlace.Worn || context.Pinned?.Invoke(piece.Guid) == true;
                if (!never && members.Where(m => m.Piece.Guid != piece.Guid && m.Vector.Dominates(vector)).Skip(vector.Places - 1).Any())
                {
                    dominated++;
                    continue;
                }

                pool.Add(piece);
            }
        }

        return pool;
    }

    private static bool IsJewellery(OwnedArmour p) => GearScore.SlotOf(p.Piece.ItemType, p.Piece.Coverage, p.Piece.ValidLocations) == GearSlot.Jewellery;

    private static bool IsBody(OwnedArmour p) => !IsJewellery(p) && (p.Piece.Coverage & GearCoverage.Body) != 0;

    /// <summary>One profile's search over the pool (see the class), every order by <see cref="OutfitScore.Compare"/> with <paramref name="tie"/>.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="pool">The pool, worn pieces as <see cref="ArmourPlace.Worn"/>.</param>
    /// <param name="worn">What she wears and wields now: a piece the pool does not hold stays in every sheet.</param>
    /// <param name="dominated">The pieces dominance left out, for the log.</param>
    /// <param name="lit">The sum of a piece's line strengths when it is lit now and has a spell, else null: such a piece takes a free place on a tie (<see cref="Fill"/>). Null: none does.</param>
    /// <param name="tie">The health key every order takes, or null.</param>
    /// <param name="cache">The scored outfits, shared between two searches of one profile; null: its own.</param>
    /// <param name="memo">The fast scores by sheet, shared by every profile of one search; null: its own.</param>
    /// <param name="gang">The helper threads, or null. The outfits each step weighs are scored on them first, then read in order, so every order and pick is the one the asking thread alone makes.</param>
    /// <param name="pinned">A pinned worn piece must be present in every candidate.</param>
    internal static OutfitProfileRun Search(OutfitProfile profile, IReadOnlyList<OwnedArmour> pool, IReadOnlyList<WornPiece> worn, int dominated, Func<OwnedArmour, double?>? lit = null, OutfitHealthTie? tie = null, ConcurrentDictionary<string, Lazy<OutfitCandidate>>? cache = null, OutfitFastMemo? memo = null, BelowNormalGang? gang = null, Func<uint, bool>? pinned = null)
    {
        memo ??= new OutfitFastMemo();
        lit ??= static _ => null;
        var run = new OutfitProfileRun(profile) { Pool = pool.Count, Dominated = dominated, Memo = memo };
        var weighed = new HashSet<uint>(pool.Select(p => p.Guid));
        var fixedWorn = worn.Where(w => !weighed.Contains(w.Guid)).ToList();
        var wornByGuid = worn.ToDictionary(w => w.Guid);
        cache ??= new ConcurrentDictionary<string, Lazy<OutfitCandidate>>(StringComparer.Ordinal);
        var sheets = 0;

        OutfitCandidate Score(IReadOnlyList<OwnedArmour> pieces) =>
            cache.GetOrAdd(KeyOf(pieces), _ => new Lazy<OutfitCandidate>(
                () =>
                {
                    var outfit = fixedWorn.Concat(pieces.Select(p => wornByGuid.TryGetValue(p.Guid, out var w) ? w : ArmourSetRule.AsWorn(p))).ToList();
                    var verdict = profile.Terms.Evaluate(outfit, profile.Lore, out var sheet, memo);
                    Interlocked.Increment(ref sheets);
                    return new OutfitCandidate([.. pieces.OrderBy(p => p.Guid)], sheet, verdict);
                },
                LazyThreadSafetyMode.ExecutionAndPublication)).Value;

        void Warm(List<List<OwnedArmour>> outfits)
        {
            if (gang is not null)
            {
                gang.For(outfits.Count, i => Score(outfits[i]));
            }
        }

        int Better(OutfitCandidate a, OutfitCandidate b)
        {
            var by = OutfitScore.Compare(b.Fast, a.Fast, tie);
            return by != 0 ? by : string.CompareOrdinal(a.Key, b.Key);
        }

        var wornPieces = pool.Where(p => p.Place == ArmourPlace.Worn).ToList();
        run.Worn = Score(wornPieces);
        var locked = wornPieces.Where(p => pinned?.Invoke(p.Guid) == true).ToList();
        var lockedBody = locked.Where(IsBody).ToList();
        var lockedRest = locked.Where(p => !IsBody(p)).ToList();
        var wornBody = wornPieces.Where(IsBody).ToList();
        var needed = CoverOf(wornBody) & GearCoverage.Body;
        var occupied = CoverOf(locked.Where(p => !IsJewellery(p)));
        var armoured = CoverOf(wornBody.Where(p => ArmourBase.Level(p.Piece.Appraisal!) > 0));
        var body = pool.Where(p => IsBody(p) && (p.Piece.Coverage & occupied) == 0
            && ((p.Piece.Coverage & armoured) == 0 || ArmourBase.Level(p.Piece.Appraisal!) > 0));
        // Enumerating by id alone can spend the entire cover budget before reaching the best pair of boots.
        // One who swings has no equipment points to order by: the strongest armour first.
        var swings = run.Worn.Sheet.Swing is not null;
        var ordered = profile.Terms.Gear is { } gear
            ? body.OrderByDescending(p => gear.Of([ArmourSetRule.AsWorn(p)], profile.Lore).Total).ThenBy(p => p.Guid)
            : swings ? body.OrderByDescending(p => ArmourBase.Level(p.Piece.Appraisal!) + ArmorReport.OwnImpenetrability(p.Piece.Appraisal!)).ThenBy(p => p.Guid)
            : body.OrderBy(p => p.Piece.Coverage).ThenBy(p => p.Guid);
        // A newly covered part needs no full suit. It can fill a gap alongside any legal cover of the old parts.
        var places = pool.Where(p => !IsBody(p) || (p.Piece.Coverage & needed) == 0).OrderBy(p => p.Guid).ToList();
        var candidates = ordered.ToList();
        var covers = new List<List<OwnedArmour>>();
        ArmourSetRule.Covers(candidates, needed, occupied, [.. lockedBody], covers);
        run.Covers = covers.Count;
        run.Bound = covers.Count >= ArmourSetRule.MaxSets;
        var wornRest = wornPieces.Where(p => !IsBody(p)).ToList();
        List<OwnedArmour> CoverOutfit(List<OwnedArmour> cover) => [.. cover, .. wornRest.Where(p => IsJewellery(p) || (p.Piece.Coverage & CoverOf(cover)) == 0)];
        Warm([.. covers.Select(CoverOutfit)]);
        var ranked = covers
            .Select(cover => (Cover: cover, Scored: Score(CoverOutfit(cover))))
            .OrderBy(x => x.Scored, Comparer<OutfitCandidate>.Create(Better))
            .Select(x => x.Cover)
            .Take(CoversFilled)
            .ToList();
        if (Legal(wornBody) && ranked.All(c => KeyOf(c) != KeyOf(wornBody)))
        {
            ranked.Add(wornBody);
        }

        // A new ring can make a cantrip on the original cover redundant. Reconsider each
        // unpinned body slot in the filled outfit, even if the cover limit excluded its alternative.
        var byCoverage = candidates.ToLookup(p => p.Piece.Coverage);
        var fills = new OutfitCandidate[ranked.Count + 1];
        void FillOne(int i)
        {
            if (i == ranked.Count)
            {
                fills[i] = Fill(wornBody, places, Score, lit, tie, start: wornRest, replace: false, warm: Warm);
                return;
            }

            var best = Fill(ranked[i], places, Score, lit, tie, start: lockedRest, warm: Warm);
            if (profile.Terms.Gear is not null || swings)
            {
                foreach (var piece in ranked[i])
                {
                    var rest = best.Pieces.Where(p => p.Guid != piece.Guid).ToArray();
                    foreach (var alternative in byCoverage[piece.Piece.Coverage])
                    {
                        if (piece.Guid == alternative.Guid)
                        {
                            continue;
                        }

                        var trial = Score([.. rest, alternative]);
                        if (OutfitScore.Compare(trial.Fast, best.Fast, tie) > 0)
                        {
                            best = trial;
                        }
                    }
                }
            }

            fills[i] = best;
        }
        if (gang is null)
        {
            for (var i = 0; i < fills.Length; i++)
            {
                FillOne(i);
            }
        }
        else
        {
            gang.For(fills.Length, FillOne);
        }

        var filled = new List<OutfitCandidate> { run.Worn };
        filled.AddRange(fills[..ranked.Count]);
        var wornFilled = fills[^1];
        run.Filled = wornFilled.Key != run.Worn.Key ? wornFilled : null;

        foreach (var c in filled.DistinctBy(c => c.Key).Order(Comparer<OutfitCandidate>.Create(Better)).Take(Finalists))
        {
            run.Finalists.Add(c);
        }

        if (run.Finalists.All(f => f.Key != run.Worn.Key))
        {
            run.Finalists.Add(run.Worn);
        }

        if (run.Filled is { } f && run.Finalists.All(x => x.Key != f.Key))
        {
            run.Finalists.Add(f);
        }

        run.Sheets += sheets;
        return run;
    }

    private static uint CoverOf(IEnumerable<OwnedArmour> pieces) => pieces.Aggregate(0u, (m, p) => m | p.Piece.Coverage);

    /// <summary>True when no two pieces share a ClothingPriority bit.</summary>
    private static bool Legal(IReadOnlyList<OwnedArmour> pieces)
    {
        var taken = 0u;
        foreach (var p in pieces)
        {
            if ((taken & p.Piece.Coverage) != 0)
            {
                return false;
            }

            taken |= p.Piece.Coverage;
        }

        return pieces.Count > 0;
    }

    /// <summary>True when <paramref name="piece"/> fits beside <paramref name="chosen"/> on <paramref name="cover"/>: underwear on no ClothingPriority bit taken; jewellery in a slot of its own left free.</summary>
    private static bool Fits(OwnedArmour piece, IReadOnlyList<OwnedArmour> cover, IReadOnlyList<OwnedArmour> chosen)
    {
        if (!IsJewellery(piece))
        {
            return (piece.Piece.Coverage & (CoverOf(cover) | CoverOf(chosen.Where(p => !IsJewellery(p))))) == 0;
        }

        var valid = piece.Piece.ValidLocations & ArmourStore.JewelleryLocations;
        var rivals = chosen.Count(p => IsJewellery(p) && (p.Piece.ValidLocations & ArmourStore.JewelleryLocations & valid) != 0);
        return valid != 0 && rivals < BitOperations.PopCount(valid);
    }

    /// <summary>
    /// The free places of <paramref name="cover"/> filled greedily, each step the piece whose fast score adds the most, then one pass of single replacements. Where no piece adds, a piece lit now with a spell (<paramref name="lit"/>)
    /// takes a free place on a tie, the strongest lines first: an empty slot asks only that her score not drop (the owner, 2026-12-07).
    /// </summary>
    /// <param name="cover">The body pieces.</param>
    /// <param name="places">The pieces for the free places.</param>
    /// <param name="score">The scored sheet of a set of pieces.</param>
    /// <param name="lit">A lit piece's line strength, else null.</param>
    /// <param name="tie">The health key, or null.</param>
    /// <param name="start">The free-place pieces already chosen (what she wears there), kept; null: none.</param>
    /// <param name="replace">False to keep <paramref name="start"/> and skip the replacement pass: the places already filled stay as they are.</param>
    /// <param name="warm">Scores a step's outfits ahead of the step, on helper threads, or null.</param>
    internal static OutfitCandidate Fill(List<OwnedArmour> cover, IReadOnlyList<OwnedArmour> places, Func<IReadOnlyList<OwnedArmour>, OutfitCandidate> score, Func<OwnedArmour, double?> lit, OutfitHealthTie? tie, IReadOnlyList<OwnedArmour>? start = null, bool replace = true, Action<List<List<OwnedArmour>>>? warm = null)
    {
        var chosen = start?.ToList() ?? [];
        var current = score([.. cover, .. chosen]);
        while (true)
        {
            warm?.Invoke([.. places.Where(p => !chosen.Contains(p) && Fits(p, cover, chosen)).Select(p => (List<OwnedArmour>)[.. cover, .. chosen, p])]);
            OutfitCandidate? best = null;
            OwnedArmour? bestPiece = null;
            var bestLines = 0.0;
            foreach (var p in places)
            {
                if (chosen.Contains(p) || !Fits(p, cover, chosen))
                {
                    continue;
                }

                var s = score([.. cover, .. chosen, p]);
                var gain = OutfitScore.Compare(s.Fast, current.Fast, tie);
                var lines = s.Fast.Gear is null ? lit(p) : null;
                if (gain < 0 || (gain == 0 && lines is null))
                {
                    continue;
                }

                var by = best is null ? 1 : OutfitScore.Compare(s.Fast, best.Fast, tie);
                if (by > 0 || (by == 0 && lines > bestLines))
                {
                    (best, bestPiece, bestLines) = (s, p, lines ?? 0);
                }
            }

            if (bestPiece is null)
            {
                break;
            }

            chosen.Add(bestPiece);
            current = best!;
        }

        for (var i = replace ? start?.Count ?? 0 : chosen.Count; i < chosen.Count; i++)
        {
            var without = chosen.Where((_, j) => j != i).ToList();
            warm?.Invoke([.. places.Where(p => !chosen.Contains(p) && Fits(p, cover, without)).Select(p => (List<OwnedArmour>)[.. cover, .. without, p])]);
            foreach (var p in places)
            {
                if (chosen.Contains(p) || !Fits(p, cover, without))
                {
                    continue;
                }

                var s = score([.. cover, .. without, p]);
                if (OutfitScore.Compare(s.Fast, current.Fast, tie) > 0)
                {
                    chosen[i] = p;
                    without = chosen.Where((_, j) => j != i).ToList();
                    current = s;
                }
            }
        }

        return current;
    }
}

/// <summary>
/// The fast scores by sheet (docs/rating.md, "The outfit search"): the fast score reads nothing but the sheet and its terms, so outfits that leave her numbers the same, a plain ring for another or a cantrip
/// another piece already gives, share one score on the same terms; the now and reach profiles share their terms, and their outfits with no piece lit only at the reach lore share their sheets. A sheet is keyed
/// by the SHA-256 of its numbers (<see cref="HerSheetJson.Key"/>), so a session's memo holds 32 bytes a sheet, not the sheet. Terms with a <see cref="OutfitTerms.FastKey"/> keep their scores from one visit to the
/// next (the session's, <see cref="OutfitWeighing.Scores"/>) until a search no longer asks for that key. Thread-safe: each score runs once; one that throws is not kept.
/// </summary>
public sealed class OutfitFastMemo
{
    private readonly ConcurrentDictionary<(object Terms, string Sheet), Lazy<OutfitVerdict>> _scores = new();
    private int _played;

    /// <summary>The fast scores held.</summary>
    public int Scored => _scores.Count;

    /// <summary>The fast scores run (not read from the memo) since it was made.</summary>
    public int Played => _played;

    /// <summary>Drops the scores of every terms key but those of <paramref name="terms"/>: a pack her level no longer asks for, or a search's own terms.</summary>
    /// <param name="terms">The terms of the search about to run.</param>
    public void KeepOnly(IEnumerable<OutfitTerms> terms)
    {
        var keep = new HashSet<object>(terms.Select(KeyOf));
        foreach (var key in _scores.Keys)
        {
            if (!keep.Contains(key.Terms))
            {
                _scores.TryRemove(key, out _);
            }
        }
    }

    /// <summary>The fast score of <paramref name="sheet"/> on <paramref name="terms"/>, run once a sheet's numbers and terms.</summary>
    /// <param name="terms">The profile's terms.</param>
    /// <param name="sheet">Her sheet in an outfit.</param>
    public OutfitVerdict Fast(OutfitTerms terms, HerSheet sheet)
    {
        var key = (KeyOf(terms), Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(HerSheetJson.KeyBytes(sheet))));
        var score = _scores.GetOrAdd(key, _ => new Lazy<OutfitVerdict>(() =>
        {
            Interlocked.Increment(ref _played);
            return terms.Fast(sheet);
        }, LazyThreadSafetyMode.ExecutionAndPublication));
        try
        {
            return score.Value;
        }
        catch
        {
            _scores.TryRemove(new KeyValuePair<(object, string), Lazy<OutfitVerdict>>(key, score));
            throw;
        }
    }

    private static object KeyOf(OutfitTerms terms) => terms.FastKey ?? terms.Fast;
}

/// <summary>
/// An outfit search between its game-thread part (<see cref="OutfitSearch.Begin"/>, which freezes the inputs) and its pick: <see cref="Run"/> runs the search and the exact scores on the thinking thread, reading only what
/// <see cref="OutfitSearch.Begin"/> froze, and sets <see cref="Job"/>.
/// </summary>
public sealed class OutfitSearchStart
{
    private readonly IReadOnlyList<OwnedArmour> _owned;
    private readonly IReadOnlyList<WornPiece> _worn;
    private readonly GearContext _context;
    private readonly WearTerms _terms;
    private readonly TimeProvider? _time;
    private readonly GearJudgeMode _armour;
    private readonly OutfitWeighing? _weighing;

    internal OutfitSearchStart(IReadOnlyList<OwnedArmour> owned, IReadOnlyList<WornPiece> worn, GearContext context, WearTerms terms, IReadOnlyList<OutfitProfile> profiles, TimeProvider? time, GearJudgeMode armour, OutfitWeighing? weighing, double beginMs)
    {
        (_owned, _worn, _context, _terms, Profiles, _time, _armour, _weighing, BeginMilliseconds) = (owned, worn, context, terms, profiles, time, armour, weighing, beginMs);
    }

    /// <summary>The profiles, their terms over the frozen frame.</summary>
    public IReadOnlyList<OutfitProfile> Profiles { get; }

    /// <summary>The game-thread part's milliseconds.</summary>
    public double BeginMilliseconds { get; }

    /// <summary>The search after <see cref="Run"/>, or null before it ends.</summary>
    public OutfitSearchJob? Job { get; private set; }

    /// <summary>Finish on the same worker as the scores. Only the caller applies the resulting plan.</summary>
    internal OutfitSearchResult RunAndPick(bool report)
    {
        Run(OutfitSearch.Cores);
        return Job!.Finish(report);
    }

    /// <summary>The search and its exact scores on <paramref name="cores"/> threads, the asking one among them, the helpers at below-normal priority. The thinking thread's.</summary>
    /// <param name="cores">The threads that score; every pick is the same for any count.</param>
    public void Run(int cores)
    {
        using var gang = new BelowNormalGang(Math.Max(0, cores - 1), "outfit-scores");
        var job = OutfitSearch.Prepare(_owned, _worn, _context, _terms, Profiles, _time, _armour, _weighing, gang);
        job.RunExact(gang);
        job.BeginMilliseconds = BeginMilliseconds;
        Job = job;
    }
}

/// <summary>The frozen search. Exact scoring and the final pick can both run on a worker.</summary>
public sealed class OutfitSearchJob
{
    private readonly double _margin;
    private readonly int _refused;
    private readonly IReadOnlyDictionary<uint, OutfitVector> _vectors;
    internal IReadOnlyList<OwnedArmour>? Pool { get; init; }

    internal OutfitSearchJob(IReadOnlyList<OutfitProfileRun> runs, IReadOnlyDictionary<uint, OutfitVector> vectors, double margin, int refused, double prepareMs)
    {
        (Runs, _vectors, _margin, _refused, PrepareMilliseconds) = (runs, vectors, margin, refused, prepareMs);
    }

    /// <summary>The profiles' runs.</summary>
    public IReadOnlyList<OutfitProfileRun> Runs { get; }

    /// <summary>The session's clock, or null: the parts are not timed.</summary>
    internal TimeProvider? Time { get; init; }

    /// <summary>The health key the acting picks order by (<c>--outfit-armour=on</c>), or null.</summary>
    internal OutfitHealthTie? Acting { get; init; }

    /// <summary>The health key at the swap margin, for the report's second search (<see cref="OutfitProfileRun.Would"/>).</summary>
    internal OutfitHealthTie? Tie { get; init; }

    /// <summary>The search's milliseconds (<see cref="OutfitSearch.Prepare"/>): on the thinking thread when the visit runs it (<see cref="OutfitSearchStart.Run"/>).</summary>
    public double PrepareMilliseconds { get; }

    /// <summary>The game-thread part's milliseconds (<see cref="OutfitSearch.Begin"/>), 0 when the search was not begun there.</summary>
    public double BeginMilliseconds { get; internal set; }

    /// <summary>The exact scores' milliseconds on the thinking thread, 0 before they run.</summary>
    public double ExactMilliseconds { get; private set; }

    /// <summary>
    /// The exact score of every finalist whose profile has one, the report's second search's among them (an outfit both share is scored once): one job, run on the thinking thread. Each carries the health lost a fight of its
    /// fast score, which the spot ranking does not read. The sheets are immutable; nothing of the live state is read here.
    /// </summary>
    /// <param name="gang">The helper threads the finalists are shared with, or null.</param>
    public void RunExact(BelowNormalGang? gang = null)
    {
        var started = Time?.GetTimestamp() ?? 0;
        var due = new List<(OutfitCandidate Finalist, Func<HerSheet, OutfitVerdict> Exact)>();
        var seen = new HashSet<OutfitCandidate>(ReferenceEqualityComparer.Instance);
        foreach (var run in Runs)
        {
            if (run.Profile.Terms.Exact is not { } exact)
            {
                continue;
            }

            foreach (var f in run.Finalists.Concat(run.Would?.Finalists ?? []))
            {
                if (f.Exact is null && seen.Add(f))
                {
                    due.Add((f, exact));
                }
            }
        }

        void One(int i) => due[i].Finalist.Exact = due[i].Exact(due[i].Finalist.Sheet) with { HealthLost = due[i].Finalist.Fast.HealthLost, Gear = due[i].Finalist.Fast.Gear };
        if (gang is null)
        {
            for (var i = 0; i < due.Count; i++)
            {
                One(i);
            }
        }
        else
        {
            gang.For(due.Count, One);
        }

        ExactMilliseconds = Time is null ? 0 : Time.GetElapsedTime(started).TotalMilliseconds;
    }

    /// <summary>
    /// The picks and the plan for the ground she sets off for (the first profile). Each profile's pick is its best finalist by <see cref="OutfitScore.Compare"/> on the exact scores (the fast ones where none ran), then the fewer pieces
    /// changed, then the guids; it replaces what she wears only when its gain is over the swap margin. A plan that keeps what she wears becomes a lore plan when the reach profile's outfit, with a piece dark now, beats it over the
    /// margin at that lore.
    /// </summary>
    /// <param name="report">True to write every line with "would" (<c>--outfit-search=report</c>).</param>
    public OutfitSearchResult Finish(bool report)
    {
        var c = CultureInfo.InvariantCulture;
        var lines = new List<string>();
        foreach (var run in Runs)
        {
            var best = Choose(run, Acting);
            var verb = report ? "would choose" : "chose";
            lines.Add(string.Create(c, $"outfit: profile={run.Profile.Name} ground={run.Profile.Ground} pool={run.Pool} dominated={run.Dominated} covers={run.Covers}{(run.Bound ? " (" + OutfitSearch.MaxSetsTodo + ")" : string.Empty)} finalists={run.Finalists.Count} {verb} [{string.Join(", ", run.Pick!.Pieces)}] xp_h={run.Pick.Score.XpPerHour:0} survives={(run.Pick.Score.Survives ? "yes" : "no")}; she wears xp_h={run.Worn.Score.XpPerHour:0}; gain {run.Gain:0.###}{run.GainUnit}{(run.Fills ? " for her empty places, which ask no margin" : string.Create(c, $" over the margin {_margin:0.##}"))}{(best.Key != run.Pick.Key && !run.Fills ? string.Create(c, $" (the best, [{string.Join(", ", best.Pieces)}], is not over it)") : string.Empty)}; {run.Sheets} sheets, {(run.Profile.Terms.Exact is null ? "fast scores (no exact score on this host)" : "exact scores")}"));
            lines.Add(string.Create(c, $"outfit: profile={run.Profile.Name} finalists (xp_h, survives, death, health lost a fight): {string.Join(" | ", run.Finalists.Select(f => string.Create(c, $"{(f.Key == run.Worn.Key ? "worn " : string.Empty)}[{string.Join(", ", f.Pieces)}] {f.Score}")))}"));
            if (run.Would is { } would && Tie is { } tie)
            {
                Choose(would, tie);
                lines.Add(string.Create(c, $"outfit armour (report): profile={run.Profile.Name} ground={run.Profile.Ground} would choose [{string.Join(", ", would.Pick!.Pieces)}] xp_h={would.Pick.Score.XpPerHour:0}, gain {would.Gain:0.###}{would.GainUnit}: health lost a fight {Health(run.Worn.Score)} -> {Health(would.Pick.Score)}; acted on: [{string.Join(", ", run.Pick.Pieces)}]"));
            }
        }

        lines.Add(string.Create(c, $"outfit: cost {BeginMilliseconds:0.#} ms on the game thread, {PrepareMilliseconds:0} ms of search and {ExactMilliseconds:0} ms of exact scores on the thinking thread; {_refused} piece(s) out of the pool (unappraised, a wield unmet, or a defence skill needed)"));
        return new OutfitSearchResult(PlanOf(Runs[0], Runs.FirstOrDefault(r => r.Profile.Name == "reach")), Runs, lines) { Tie = Acting, Pool = Pool, Vectors = _vectors };
    }

    private static string Health(OutfitVerdict v) => double.IsFinite(v.HealthLost) ? v.HealthLost.ToString("0", CultureInfo.InvariantCulture) : "n/a";

    /// <summary>
    /// A profile's pick: its best finalist by <see cref="OutfitScore.Compare"/> with <paramref name="tie"/>, then the fewer pieces changed, then the guids; it replaces what she wears only when its gain (<see cref="OutfitScore.Gain"/>)
    /// is over the swap margin, or what she wears with her empty places filled when that does not lower her score (<see cref="OutfitProfileRun.Fills"/>). Sets the run's pick, gain and change; returns the best finalist.
    /// </summary>
    private OutfitCandidate Choose(OutfitProfileRun run, OutfitHealthTie? tie)
    {
        var wornKeys = run.Worn.Pieces.Select(p => p.Guid).ToHashSet();
        var pick = run.Finalists
            .OrderBy(f => f, Comparer<OutfitCandidate>.Create((a, b) => OutfitScore.Compare(b.Score, a.Score, tie)))
            .ThenBy(f => f.Pieces.Count(p => !wornKeys.Contains(p.Guid)) + run.Worn.Pieces.Count(p => f.Pieces.All(q => q.Guid != p.Guid)))
            .ThenBy(f => f.Key, StringComparer.Ordinal)
            .First();
        run.Gain = OutfitScore.Gain(run.Worn.Score, pick.Score, tie);
        run.GainByHealth = OutfitScore.ByHealth(run.Worn.Score, pick.Score, tie);
        run.Changes = pick.Key != run.Worn.Key && run.Gain > _margin;
        run.Fills = !run.Changes && run.Filled is { } filled && OutfitScore.Compare(filled.Score, run.Worn.Score, tie) >= 0;
        if (run.Fills)
        {
            run.Gain = OutfitScore.Gain(run.Worn.Score, run.Filled!.Score, tie);
            run.GainByHealth = OutfitScore.ByHealth(run.Worn.Score, run.Filled.Score, tie);
            run.Changes = true;
        }

        run.Pick = run.Fills ? run.Filled! : run.Changes ? pick : run.Worn;
        return pick;
    }

    private ArmourSetPlan PlanOf(OutfitProfileRun now, OutfitProfileRun? reach)
    {
        var c = CultureInfo.InvariantCulture;
        var pick = now.Pick!;
        var ground = now.Profile.GroundName;
        static bool Jewel(OwnedArmour p) => GearScore.SlotOf(p.Piece.ItemType, p.Piece.Coverage, p.Piece.ValidLocations) == GearSlot.Jewellery;
        if (!now.Changes)
        {
            if (reach?.Pick is { } r && reach.Changes && r.Pieces.Any(p => p.Place != ArmourPlace.Worn) && LoreOf(r, reach) is { Count: > 0 } dark)
            {
                var wanted = dark.Max(d => d.LoreAt);
                return new ArmourSetPlan(ArmourSetKind.Lore, [.. r.Pieces.Where(p => !Jewel(p))], [], reach.Gain, string.Create(c, $"the outfit for {now.Profile.Ground} at Arcane Lore {wanted} beats what she wears by {reach.Gain:0.###}{reach.GainUnit}; {dark.Count} piece(s) light only there ({string.Join(", ", dark.Select(d => d.Piece))}): the spend buys the lore first"))
                {
                    Jewellery = [.. r.Pieces.Where(Jewel)],
                    Dark = [.. dark.Select(d => d.Piece)],
                    LoreWanted = wanted,
                    LoreGain = reach.Gain,
                    EquipmentPoints = reach.Pick!.Score.Gear.HasValue,
                    Ground = ground,
                };
            }

            return new ArmourSetPlan(ArmourSetKind.Keep, [], [], now.Gain, string.Create(c, $"what she wears stays for {now.Profile.Ground}: no outfit beats it over the margin {_margin:0.##} ({now.Worn.Score})")) { Ground = ground };
        }

        var armour = pick.Pieces.Where(p => !Jewel(p)).ToList();
        var jewellery = pick.Pieces.Where(Jewel).ToList();
        var fresh = armour.Where(p => p.Place != ArmourPlace.Worn).Aggregate(0u, (m, p) => m | p.Piece.Coverage);
        var takeOff = now.Worn.Pieces.Where(p => !Jewel(p) && pick.Pieces.All(q => q.Guid != p.Guid) && (p.Piece.Coverage & fresh) != 0).Select(ArmourSetRule.AsWorn).ToList();
        var away = pick.Pieces.Count(p => p.Place is ArmourPlace.Koji or ArmourPlace.Villa);
        var why = now.Fills
            ? string.Create(c, $"what she wears stays for {now.Profile.Ground}, and her empty places take [{string.Join(", ", pick.Pieces.Where(p => p.Place != ArmourPlace.Worn))}]: {now.Gain:0.###}{now.GainUnit}, a free place asks no margin ({pick.Score} against {now.Worn.Score})")
            : string.Create(c, $"the outfit [{string.Join(", ", pick.Pieces)}] beats what she wears for {now.Profile.Ground} by {now.Gain:0.###}{now.GainUnit} over the margin {_margin:0.##} ({pick.Score} against {now.Worn.Score})");
        return new ArmourSetPlan(away > 0 ? ArmourSetKind.Fetch : ArmourSetKind.Wear, armour, takeOff, now.Gain, away > 0 ? string.Create(c, $"{why}; {away} piece(s) to fetch") : why)
        {
            Jewellery = jewellery,
            Ground = ground,
        };
    }

    /// <summary>The pieces of the reach pick dark now and lit at its lore, with that lore.</summary>
    private List<(OwnedArmour Piece, int LoreAt)> LoreOf(OutfitCandidate pick, OutfitProfileRun reach) =>
        [.. pick.Pieces.Select(p => (Piece: p, Vector: _vectors.GetValueOrDefault(p.Guid))).Where(x => x.Vector is { Light: OutfitLight.Lore } v && (reach.Profile.Lore is not { } at || v.LoreAt <= at)).Select(x => (x.Piece, x.Vector!.LoreAt))];
}
