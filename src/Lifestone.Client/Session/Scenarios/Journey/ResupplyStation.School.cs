using System.Globalization;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The school order's step of the trip (<see cref="SchoolLearnPlan"/>; docs/commands.md, <c>/learn school</c>): while <see cref="JourneyFacts.LearnSchool"/> is set, the trip buys and reads every unknown spell of that school, paid from the
/// whole purse (the order asked for it; the stock lines' stop lines still come first, as for every scroll). Check before: the book and the qualities read, the plan's numbers, the all-or-nothing price against the purse; a school not trained
/// or a purse short of the whole price buys nothing. Act: a home scroll is <see cref="PlanLearn"/> in the plan's order; a scroll sold only off home goes by the Town Network (<see cref="PlanSchoolTown"/>, one town a trip, its learn trip after the
/// home walk); as many as the pack's room and the burden line take, the rest wait for the order's next trip. Check after: each read's proof is the spellbook's update (<see cref="ReadOne"/>), logged by <see cref="SchoolRead"/>; the order's own
/// check after is the scenario's.
/// </summary>
public sealed partial class ResupplyRun
{
    /// <summary>The spells the school step planned on this trip (bought or held), read and judged by its after-check.</summary>
    private readonly HashSet<uint> _schoolIds = [];

    /// <summary>The spells the school step planned on this trip.</summary>
    public int SchoolPlanned => _schoolIds.Count;

    /// <summary>The school step (see the class). Allocates: once a trip.</summary>
    private void PlanSchool(HuntingGround ground, List<ResupplyBuy> buys)
    {
        _schoolIds.Clear();
        if (Context.Facts.LearnSchool is not { } ask)
        {
            return;
        }

        var q = S.State.Self.Qualities;
        if (!S.State.Self.Spellbook.IsKnown || !q.IsKnown)
        {
            Log("school_learn: check before: the spellbook or the qualities are not read yet (no PlayerDescription): nothing is planned on an assumption");
            return;
        }

        var input = EverySpellInputFor(ground, buys, withPurse: true);
        var far = TownScrollChoice.SchoolFar(ScrivenerCatalog.Default, TownNetworkTrip.InputOf(S.State, Context.Routes, ground.Home.LifestoneCell, RecallRead().Castable, fromBody: false), Context.Routes, LeverDoors.Default);
        var result = SchoolLearnPlan.Plan(input, ask.School, power => CanRead(q, ask.School, power, out var why) == LearnReason.None ? null : why, far);
        var name = SchoolLearnPlan.NameOf(ask.School);
        if (!result.Trained)
        {
            Log(Text($"school_learn: check before: refused untrained: {name} is not trained: no scroll of an untrained school is bought (the owner, 2026-12-12); nothing is bought for the order"));
            return;
        }

        Log(Text($"school_learn: check before: {result.Summary}"));
        Log(Text($"school_learn: room: {(input.Room == int.MaxValue ? "open" : input.Room.ToString(CultureInfo.InvariantCulture))} scroll(s) a place (the main pack's free slots above the loot's floor and a note's split), burden room {(input.BurdenRoom == long.MaxValue ? "open" : input.BurdenRoom.ToString(CultureInfo.InvariantCulture))}"));
        foreach (var pick in result.Picks)
        {
            if (pick.Verdict is SchoolVerdict.Known or SchoolVerdict.OnTrip)
            {
                continue; // counted in the check before's line: the book holds it, or the trip's own plan reads it
            }

            Log(Text($"school_learn: {pick.Token} {pick.Why}"));
        }

        if (!result.Affordable)
        {
            Log(Text($"school_learn: check before: refused purse-short: the purse {result.Purse} (coin and note faces) does not pay the order's {result.Cost} for {result.Buys.Count + result.Count(SchoolVerdict.Room)} scroll(s); nothing is bought for the order (all or nothing)"));
            return;
        }

        foreach (var pick in result.Picks)
        {
            if (pick.Verdict == SchoolVerdict.Far)
            {
                PlanSchoolTown(pick);
                continue;
            }

            if (pick.Verdict is not (SchoolVerdict.Buy or SchoolVerdict.ReadHeld))
            {
                continue;
            }

            var spell = pick.Spell;
            _schoolIds.Add(spell.SpellId);
            if (pick.Verdict == SchoolVerdict.Buy)
            {
                EverySpellMemo.Bought.Add(spell.ScrollWcid); // the sale keeps it until the read
            }

            PlanLearn(ground, new LearnLine(spell.SpellId, spell.Name, spell.ScrollWcid, pick.VendorWcid), buys, kit: false);
        }

        Log(Text($"school_learn: batch {_schoolIds.Count} spell(s) of {name} on this trip ({result.Buys.Count + result.Held.Count} at home, {_townLearns.Count(t => _schoolIds.Contains(t.Learn.SpellId))} in {(result.Fars.Count == 0 ? "no town" : result.Fars[0].Far!.Town)}), {result.Buys.Concat(result.Fars).Sum(p => (long)p.Price)} pyreals; {result.Count(SchoolVerdict.Room)} wait for the order's next trip"));
    }

    /// <summary>
    /// One scroll of the order sold only off home: the town the plan chose (<see cref="TownScrollChoice.SchoolFar"/>, the Town Network's own rule) goes on the trip's town learns, read there (<see cref="TownLearnTrip"/>: its purse and pack check
    /// before, the hops, the buy, the read, the way home). The read is checked once more here, as every learn is (<see cref="LearnBefore"/>).
    /// </summary>
    /// <param name="pick">The plan's far pick.</param>
    private void PlanSchoolTown(SchoolPick pick)
    {
        var spell = pick.Spell;
        var far = pick.Far!;
        var learn = new LearnLine(spell.SpellId, spell.Name, spell.ScrollWcid, far.VendorWcid);
        var reason = LearnBefore(learn, out var why);
        if (reason != LearnReason.None)
        {
            Log(Text($"school_learn: {spell.Name} ({spell.SpellId}): off-home: {Token(reason)}: {why}"));
            return;
        }

        _toRead.Add(learn);
        _townLearns.Add((learn, far.Plan, far.Price));
        _schoolIds.Add(spell.SpellId);
        EverySpellMemo.Bought.Add(spell.ScrollWcid); // the sale keeps it until the read
        Log(Text($"school_learn: {spell.Name} ({spell.SpellId}): off-home: by the Town Network to {far.Town} (travel={TownNetworkTrip.TravelWord}), {far.Price} pyreals at {far.Plan.Candidate.Name} (0x{far.Plan.Candidate.Vendor.Guid:X8})"));
    }

    /// <summary>The school step's after-check of one read: a learn counted, a refusal named. Only the spells the step planned.</summary>
    private void SchoolRead(LearnLine learn, LearnReason refused, string why)
    {
        if (!_schoolIds.Contains(learn.SpellId))
        {
            return;
        }

        Log(refused == LearnReason.None
            ? Text($"school_learn: check after: {learn.Name} ({learn.SpellId}) is in the spellbook (the server's update): learned")
            : Text($"school_learn: check after: {learn.Name} ({learn.SpellId}) is not learned ({Token(refused)}: {why}); it is not bought again this session"));
    }
}
