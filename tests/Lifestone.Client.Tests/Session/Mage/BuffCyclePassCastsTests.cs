using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-empty-pass</c>; live run 11, 2026-11-21 UTC: a pass owed for a learned scroll read "0 line(s) to cast" at 14:50:53, 14:55:12, 15:49:04 and 18:07:13, and each pass that ran logged <c>casts=0</c>):
/// <see cref="BuffCycle.PassCastsNow(double, List{string})"/> is the ordered pass's own choice, read with no cast, and <see cref="LearnedPassRule.Settles"/> lets only a changed book's pass with nothing to cast settle. On the scripted ACE of
/// <see cref="ScriptedCaster"/>, as <c>BuffCycleStandsByAnotherTests</c>.
/// </summary>
public sealed class BuffCyclePassCastsTests
{
    private const string Armor = "Armor Self";

    private sealed class Rig
    {
        public Rig(BuffOptions? options = null)
        {
            R = new WorldActionRig();
            Caster = new ScriptedCaster(R, 426, 275);
            Cycle = new BuffCycle(R.Api, R.H.State, Caster.Table, options ?? new BuffOptions(), R.H.Log);
        }

        public WorldActionRig R { get; }

        public ScriptedCaster Caster { get; }

        public BuffCycle Cycle { get; }

        public double Now => R.H.R.Clock.Now;

        public BuffStatus Run(double maxSeconds = 4000, double dt = 0.25)
        {
            var end = Now + maxSeconds;
            var status = BuffStatus.Running;
            while (status == BuffStatus.Running && Now < end)
            {
                R.Tick(dt);
                Caster.Pump();
                R.Tick();
                status = Cycle.Step(Now);
            }

            return status;
        }

        /// <summary>The buff lines whose casts landed after the first <paramref name="skip"/> answers, once each, in the order cast.</summary>
        public List<string> Cast(int skip = 0) =>
            [.. Caster.Answered.Skip(skip).Where(a => !a.Fizzled).Select(a => ArenaProfile.Lines.First(l => l.Spells.Any(s => s.Id == a.Spell))).Where(l => l.IsBuff).Select(l => l.Name).Distinct()];

        public List<string> Reads(double now, out int count)
        {
            var into = new List<string> { "stale" }; // cleared by the read
            count = Cycle.PassCastsNow(now, into);
            return into;
        }

        /// <summary>Another's spell in <paramref name="line"/>'s category with <paramref name="power"/>, as ACE's GameEvent 0x02C2 carries it.</summary>
        public void Another(string line, ushort spell, uint power, double duration)
        {
            var own = ArenaProfile.LineNamed(line)!;
            var mod = BuffStatMods.BySpell.TryGetValue(own.Spells[6].Id, out var known) ? known : new BuffStatMod(spell, 0x9001, 1, 0.0);
            var of = (ushort)Caster.Table[own.Spells[0].Id].Category;
            R.Server((p, s) => AceM3Writers.MagicUpdateEnchantment(p, s, new AceEnchantment(spell, 1, of, 0, power, 0.0, duration, 0x50000099, 0f, 0f, 0.0, mod.Type, mod.Key, (float)mod.Value, 0)));
            R.Tick();
        }
    }

    [Fact]
    public void The_read_names_the_lines_the_pass_then_casts_and_after_it_none()
    {
        // Armor Self stands at level IV by another's spell of power 150 (BuffCycleStandsByAnotherTests' row): under the level the rule gives on skill 426, so the pass raises it, as a learned scroll's higher level is raised.
        var t = new Rig(new BuffOptions { RebuffMarginSeconds = 300 });
        t.Another(Armor, 60001, 150, 3600);
        Assert.Equal(4, t.Cycle.ActiveLevel(Armor, t.Now));
        Assert.True(t.Cycle.ReachLevel(Armor) > 4);

        var before = t.Reads(t.Now, out var count);
        Assert.Equal(before.Count, count);
        Assert.Contains(Armor, before);
        Assert.True(t.Cycle.Start(t.Now));
        Assert.Equal(BuffStatus.Done, t.Run());
        Assert.Equal(before, t.Cast()); // the read is the pass's own choice, line for line and in its order

        // Right after it nothing is to cast, and a pass begun now casts nothing.
        Assert.Empty(t.Reads(t.Now, out count));
        Assert.Equal(0, count);
        var answered = t.Caster.Answered.Count;
        Assert.True(t.Cycle.Start(t.Now));
        Assert.Equal(BuffStatus.Done, t.Run());
        Assert.Equal(answered, t.Caster.Answered.Count);
        Assert.Equal(0, t.Cycle.Result!.Cast);
    }

    [Fact]
    public void A_line_inside_the_passs_margin_is_one_to_cast_and_one_over_it_is_not()
    {
        var t = new Rig(new BuffOptions { RebuffMarginSeconds = 300 });
        Assert.True(t.Cycle.Start(t.Now));
        Assert.Equal(BuffStatus.Done, t.Run());
        var least = t.Cycle.MinRemainingSeconds(t.Now);
        Assert.True(least > 300, least.ToString(System.Globalization.CultureInfo.InvariantCulture));

        Assert.Empty(t.Reads(t.Now + least - 300.1, out _)); // every line over the margin
        var inside = t.Reads(t.Now + least - 299.9, out var count); // off the 0.25 s steps the lines were cast on, so no line sits on the margin itself (the pass casts one at the margin; the driver's read does not)
        Assert.NotEmpty(inside);
        Assert.Equal(t.Cycle.RebuffDue(t.Now + least - 299.9, 300), inside); // the lines under the margin, as the re-buff driver reads them
        Assert.Equal(inside.Count, count);
    }

    /// <summary>
    /// A role that casts nothing in the field (<see cref="CharacterRole.CastsInTheField"/>) wants no line while its hands hold no caster, whatever its book holds: no reader finds one to cast, one down or one due. With a caster in the hand
    /// it wants them as any role does.
    /// </summary>
    [Fact]
    public void A_role_that_casts_nothing_in_the_field_wants_no_line_without_a_caster_in_hand_and_says_so_once()
    {
        var t = new Rig(new BuffOptions { RebuffMarginSeconds = 300 });
        t.R.H.State.Policy = Policies.Swordsman();
        Assert.NotEmpty(t.Reads(t.Now, out _));
        t.Caster.WandToPack();

        Assert.Empty(t.Reads(t.Now, out var count));
        Assert.Equal(0, count); // known to be none: not the -1 of a read in doubt
        Assert.Empty(t.Cycle.RebuffDue(t.Now, 300));
        var lines = new List<BuffCycle.LineState>();
        t.Cycle.ReadLines(t.Now, lines);
        Assert.Empty(lines);
        Assert.Single(t.R.H.Log.Entries, e => e.Message.Contains("TODO(fighter-own-buffs)", StringComparison.Ordinal));
    }

    [Fact]
    public void Only_a_changed_books_pass_with_nothing_to_cast_settles()
    {
        var changed = LearnedPassRule.Why(836, 837)!;
        Assert.True(LearnedPassRule.IsBookChange(changed));
        Assert.True(LearnedPassRule.Settles(changed, 0));
        Assert.False(LearnedPassRule.Settles(changed, 1)); // a line to cast: the pass is owed
        Assert.False(LearnedPassRule.Settles(changed, -1)); // in doubt: the pass is owed

        var first = LearnedPassRule.Why(null, 837)!; // the bootstrap and the armour memory's seed come with it
        Assert.False(LearnedPassRule.IsBookChange(first));
        Assert.False(LearnedPassRule.Settles(first, 0));

        var swap = LearnedPassRule.Why(837, 837, "Hermetic Link down")!; // its owed aura lines are cleared by a pass's end
        Assert.False(LearnedPassRule.Settles(swap, 0));
        Assert.False(LearnedPassRule.IsStartPass(changed));
        Assert.False(LearnedPassRule.IsStartPass(swap));
        Assert.True(LearnedPassRule.IsStartPass(first));
    }
}
