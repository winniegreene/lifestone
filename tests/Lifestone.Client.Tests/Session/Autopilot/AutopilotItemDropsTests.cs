using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Xunit;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// Her settings file's <c>DROP</c> words (docs/session.md section 220, "Items in play"): the rule's guards over each kind of item (<see cref="AutopilotItemDropRule"/>), and the drops' check, act, check with one recovery
/// (<see cref="ItemDropRun"/>). Scripted, no creature and no server.
/// </summary>
public sealed class AutopilotItemDropsTests
{
    private const uint Hawthorn = 772; // a herb: the account formula's alone
    private const uint PinkTaper = 1649;
    private const uint CopperScarab = 686;
    private const uint ManaPotion = 379;
    private const uint Junk = 99_001;

    private static readonly uint FocusWcid = GearKit.MageFociWcids[0];

    private static AutopilotSettings Settings()
    {
        var s = new AutopilotSettings();
        foreach (var name in new[] { "Hawthorn", "Pink Taper", "Copper Scarab", "Prismatic Taper", "Mana Potion", "Foci of Enchantment", "Leather Cap", "Old Boot" })
        {
            s.Items[name] = AutopilotItemKeep.Drop;
        }

        s.Items["Rusty Key"] = AutopilotItemKeep.Keep;
        return s;
    }

    private static ItemDropFacts Facts(IReadOnlyDictionary<uint, string>? keptFor = null, string? all = null) =>
        new(GearKit.MageFociWcids.ToHashSet(), new HashSet<uint> { ManaPotion, FociComponents.PrismaticTaperWcid, CopperScarab }, "the Tusker Holding", keptFor ?? new Dictionary<uint, string>(), all, OwnerHold);

    /// <summary>The owner's word on two guids: 13 pinned, 14 kept (the steer desk's pin and keep).</summary>
    private static string? OwnerHold(uint guid) => guid switch { 13 => AutopilotItemDropRule.Pinned, 14 => AutopilotItemDropRule.Kept, _ => null };

    [Fact]
    public void Temple_retry_keeps_only_the_herbs_across_login_until_refund_or_new_character()
    {
        var timers = new QuestTimers("Qwinnie");
        timers.BindTo(123);
        timers.SetTempleHerbsPending(true);
        var resume = QuestTimers.Parse(timers.ToJson(), timers.Character);
        Assert.Empty(resume.Entries);
        var facts = Facts() with { TempleHerbsPending = resume.TempleHerbsPending };
        var settings = Settings();
        foreach (var h in DowngradeSkills.Way.Herbs)
        {
            settings.Items[h.Herb.Name] = AutopilotItemKeep.Drop;
            var item = new PackThing(1, h.Herb.Wcid!.Value, h.Herb.Name, 1, false);
            Assert.Equal("temple-herb", AutopilotItemDropRule.Judge(item, settings, facts)?.Token);
            Assert.True(AutopilotItemDropRule.Judge(item, settings, Facts())?.Drop);
        }
        Assert.True(AutopilotItemDropRule.Judge(new PackThing(1, Junk, "Old Boot", 1, false), settings, facts)?.Drop);
        resume.BindTo(124);
        Assert.False(resume.TempleHerbsPending);
        timers.SetTempleHerbsPending(false);
        Assert.False(QuestTimers.Parse(timers.ToJson(), timers.Character).TempleHerbsPending);
    }

    public static TheoryData<string, PackThing, bool, string?, string?> JudgeTable() => new()
    {
        { "DROP: a junk item is dropped", new PackThing(1, Junk, "Old Boot", 1, false), true, null, null },
        { "DROP: a herb with every focus held is dropped", new PackThing(2, Hawthorn, "Hawthorn", 3, false), true, null, null },
        { "KEEP: never dropped", new PackThing(3, Junk, "Rusty Key", 1, false), false, null, null },
        { "no entry: kept", new PackThing(4, Junk, "Gromnie Hide", 1, false), false, null, null },
        { "worn: refused", new PackThing(5, Junk, "Leather Cap", 1, true), false, AutopilotItemDropRule.Worn, null },
        { "a focus: refused", new PackThing(6, FocusWcid, "Foci of Enchantment", 1, false), false, AutopilotItemDropRule.Focus, null },
        { "a scarab: refused", new PackThing(7, CopperScarab, "Copper Scarab", 20, false), false, AutopilotItemDropRule.Scarab, null },
        { "a Prismatic Taper: refused", new PackThing(8, FociComponents.PrismaticTaperWcid, "Prismatic Taper", 850, false), false, AutopilotItemDropRule.PrismaticTaper, null },
        { "a stock line of her ground: refused", new PackThing(9, ManaPotion, "Mana Potion", 100, false), false, AutopilotItemDropRule.StockLine, null },
        { "a missing focus keeps that school's component", new PackThing(10, Hawthorn, "Hawthorn", 3, false), false, AutopilotItemDropRule.FocusMissing, "Creature Enchantment" },
        { "a missing focus drops a component its school does not burn", new PackThing(11, PinkTaper, "Pink Taper", 2, false), true, null, "Creature Enchantment" },
        { "a missing focus never keeps what is no component", new PackThing(12, Junk, "Old Boot", 1, false), true, null, "Creature Enchantment" },
        { "a pinned piece: refused", new PackThing(13, Junk, "Old Boot", 1, false), false, AutopilotItemDropRule.Pinned, null },
        { "a kept item: refused", new PackThing(14, Hawthorn, "Hawthorn", 3, false), false, AutopilotItemDropRule.Kept, null },
    };

    [Theory]
    [MemberData(nameof(JudgeTable))]
    public void A_DROP_word_drops_an_item_unless_a_guard_keeps_it(string name, PackThing thing, bool drop, string? token, string? missingSchool)
    {
        var facts = Facts(missingSchool is null ? null : new Dictionary<uint, string> { [Hawthorn] = missingSchool });
        var verdict = AutopilotItemDropRule.Judge(thing, Settings(), facts);

        if (!drop && token is null)
        {
            Assert.True(verdict is null, name); // KEEP or no entry: the rule says nothing
            return;
        }

        Assert.True(verdict is { } v && v.Drop == drop && v.Token == token, $"{name}: {verdict}");
        if (token == AutopilotItemDropRule.FocusMissing)
        {
            Assert.Contains(missingSchool!, verdict!.Value.Why, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void While_the_schools_cannot_be_read_every_component_is_kept_and_anything_else_dropped()
    {
        var facts = Facts(all: "her spellbook is not read yet");

        var herb = AutopilotItemDropRule.Judge(new PackThing(1, Hawthorn, "Hawthorn", 3, false), Settings(), facts);
        var boot = AutopilotItemDropRule.Judge(new PackThing(2, Junk, "Old Boot", 1, false), Settings(), facts);

        Assert.Equal((false, AutopilotItemDropRule.ComponentsUnread), (herb!.Value.Drop, herb.Value.Token));
        Assert.True(boot!.Value.Drop);
    }

    [Fact]
    public void Every_guard_that_refuses_a_DROP_word_is_named_and_the_component_keeps_are_not_refusals()
    {
        Assert.Equal(
            new[] { AutopilotItemDropRule.Pinned, AutopilotItemDropRule.Kept, AutopilotItemDropRule.Focus, AutopilotItemDropRule.PrismaticTaper, AutopilotItemDropRule.Scarab, AutopilotItemDropRule.StockLine, AutopilotItemDropRule.Worn }.Order(),
            AutopilotItemDropRule.Refusals.Order());
        Assert.DoesNotContain(AutopilotItemDropRule.FocusMissing, AutopilotItemDropRule.Refusals);
        Assert.DoesNotContain(AutopilotItemDropRule.ComponentsUnread, AutopilotItemDropRule.Refusals);
    }

    // ---- check, act, check ----

    /// <summary>
    /// The drops of two items. Each row gives, for the first item, the outcome of each drop sent (null: no answer) and after how many sends it leaves her packs (0: never); the second item always drops on its first send.
    /// </summary>
    public static TheoryData<string, ActionOutcomeKind?[], int, int, string?> RunTable() => new()
    {
        { "one drop, read gone", [ActionOutcomeKind.Confirmed], 1, 1, null },
        { "a refused drop: the recovery drops it", [ActionOutcomeKind.ServerError, ActionOutcomeKind.Confirmed], 2, 2, null },
        { "confirmed but still held: the recovery drops it", [ActionOutcomeKind.Confirmed, ActionOutcomeKind.Confirmed], 2, 2, null },
        { "no answer: the recovery drops it", [null, ActionOutcomeKind.Confirmed], 2, 2, null },
        { "two refusals: left by name, the next item goes on", [ActionOutcomeKind.ServerError, ActionOutcomeKind.ServerError], 0, 2, ItemDropRun.Refused },
    };

    [Theory]
    [MemberData(nameof(RunTable))]
    public void A_drop_is_check_act_check_with_one_recovery_then_the_item_is_left_by_name(string name, ActionOutcomeKind?[] outcomes, int goneAfterSend, int sends, string? leftToken)
    {
        var boot = new PackThing(0x80000001, Junk, "Old Boot", 1, false);
        var herb = new PackThing(0x80000002, Hawthorn, "Hawthorn", 3, false);
        var held = new HashSet<uint> { boot.Guid, herb.Guid };
        var sent = new List<uint>();
        var run = new ItemDropRun([boot, herb]);
        var now = 0.0;
        ActionHandle Drop(uint guid)
        {
            sent.Add(guid);
            var h = new ActionHandle(sent.Count, ActionKind.Drop, ActionSource.Test, "DropItem", now);
            var bootSends = sent.Count(g => g == boot.Guid);
            if (guid == boot.Guid)
            {
                if (outcomes[bootSends - 1] is { } kind)
                {
                    h.TryComplete(new ActionOutcome(kind), now, static (_, _) => { });
                }

                if (bootSends == goneAfterSend)
                {
                    held.Remove(guid);
                }
            }
            else
            {
                h.TryComplete(new ActionOutcome(ActionOutcomeKind.Confirmed), now, static (_, _) => { });
                held.Remove(guid);
            }

            return h;
        }

        var lines = new List<string>();
        for (var i = 0; i < 20 && run.State != ItemDropState.Done; i++)
        {
            lines.AddRange(run.Step(now, held.Contains, Drop));
            now += 3; // each step passes the wait after an answer (ItemDropRun.HeldSeconds); four pass the bound on no answer (AnswerSeconds)
        }

        Assert.True(run.State == ItemDropState.Done, name + ": " + string.Join(" | ", lines));
        Assert.Equal(sends, sent.Count(g => g == boot.Guid));
        Assert.Equal(1, sent.Count(g => g == herb.Guid)); // the next item goes on either way
        Assert.Contains(herb, run.Gone);
        if (leftToken is null)
        {
            Assert.Equal([boot, herb], run.Gone);
            Assert.Empty(run.Left);
        }
        else
        {
            Assert.Equal([(boot, leftToken)], run.Left);
            Assert.Contains(lines, l => l.Contains("not dropped: " + leftToken, StringComparison.Ordinal) && l.Contains("'Old Boot'", StringComparison.Ordinal));
        }

        Assert.All(lines, l => Assert.StartsWith("items: '", l, StringComparison.Ordinal)); // each line names the item, its count and its guid
    }

    [Fact]
    public void An_item_gone_before_its_drop_is_left_as_not_held_and_nothing_is_sent()
    {
        var run = new ItemDropRun([new PackThing(1, Junk, "Old Boot", 1, false)]);
        var sent = 0;

        var lines = run.Step(0, _ => false, _ => { sent++; throw new InvalidOperationException("no drop is sent for an item she no longer holds"); });

        Assert.Equal(0, sent);
        Assert.Equal(ItemDropState.Done, run.State);
        Assert.Equal(ItemDropRun.NotHeld, Assert.Single(run.Left).Token);
        Assert.Contains("check before", Assert.Single(lines), StringComparison.Ordinal);
    }

    [Fact]
    public void A_pin_or_a_keep_that_comes_after_the_plan_leaves_the_item_at_the_check_before_and_nothing_is_sent()
    {
        var run = new ItemDropRun([new PackThing(13, Junk, "Old Boot", 1, false), new PackThing(14, Hawthorn, "Hawthorn", 3, false)]);
        var sent = 0;

        var lines = run.Step(0, _ => true, _ => { sent++; throw new InvalidOperationException("no drop is sent for an item the owner holds"); }, OwnerHold);

        Assert.Equal(0, sent);
        Assert.Equal(ItemDropState.Done, run.State);
        Assert.Equal([AutopilotItemDropRule.Pinned, AutopilotItemDropRule.Kept], run.Left.Select(l => l.Token));
        Assert.All(lines, l => Assert.Contains("check before", l, StringComparison.Ordinal));
    }
}
