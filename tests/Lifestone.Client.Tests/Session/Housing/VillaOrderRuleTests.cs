using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Tests.Session.Housing;

/// <summary>
/// The villa order's rule, pure (<see cref="VillaOrderRule.Judge"/> over <see cref="VillaSchedule.Decide"/>): each answer, the purchase refused for a model's order and run for a person's, and the order of the checks. The price, the
/// writs, the lockpick and the level are <see cref="VillaFacts"/>'s; the coin is a test argument.
/// </summary>
public sealed class VillaOrderRuleTests
{
    private static readonly DateTimeOffset Monday = new(2026, 11, 16, 18, 0, 0, TimeSpan.Zero);

    private static readonly VillaAsk ModelStep = new(VillaUntil.Step, ByPerson: false, Since: Monday);

    /// <summary>The schedule's input at <see cref="Monday"/>, the purchase open (<see cref="VillaFacts.ClimberAccountOpensVillas"/>), a lockpick held, a rent's coin, and a level under the block's unless given.</summary>
    private static VillaInput Input(HouseOwnership status = HouseOwnership.None, PriceHeld? held = null, int? level = null, long rentDue = 0) =>
        new(Monday, VillaFacts.ClimberAccountOpensVillas, VillaFacts.Block1401, status, true, rentDue, status == HouseOwnership.Owned ? OwnedHouse.RentPeriodSeconds : 0, [], VillaFacts.RentWrits, level ?? VillaFacts.Block1401.MinLevel - 1,
            held ?? new PriceHeld(VillaFacts.RentPyreals, 0, 0, VillaFacts.PriceLockpicks), VillaFacts.RentPyreals, 0, false, new QuestTimers("villa-order-rule"), WritFacts.Caves, 0, 5, true, new Dictionary<VillaStep, string>(), new HashSet<VillaStep>()) { FromLevel = 0 }; // the order rules on the block's own level, under the villa's start

    /// <summary>Every part of the price in the packs, at the block's own level: the purchase is the schedule's next step.</summary>
    private static VillaInput PriceHeldInput() => Input(held: new PriceHeld(VillaFacts.PricePyreals, 0, VillaFacts.PriceWrits, VillaFacts.PriceLockpicks), level: VillaFacts.Block1401.MinLevel);

    /// <summary>A house owned, its rent paid and a period's writs held: nothing is due.</summary>
    private static VillaInput OwnedNothingDue() => Input(HouseOwnership.Owned, new PriceHeld(VillaFacts.RentPyreals, 0, VillaFacts.RentWrits, 0), rentDue: Monday.AddDays(20).ToUnixTimeSeconds());

    private static VillaOrderVerdict Judge(VillaInput input, VillaAsk ask, (string, DateTimeOffset)? last = null, bool running = false) =>
        VillaOrderRule.Judge(VillaSchedule.Decide(input), ask, input.Status == HouseOwnership.Owned, last, running);

    [Fact]
    public void Each_answer_by_its_token()
    {
        var fetch = Judge(Input(), ModelStep);
        Assert.Equal((VillaOrderAnswer.Run, VillaStep.WritFetch, "writ-fetch"), (fetch.Answer, fetch.Step, fetch.Token)); // a lockpick held and no writ: a stone is the next step
        Assert.StartsWith("the villa schedule's next step is writ-fetch (open): ", fetch.Detail, StringComparison.Ordinal);

        var unread = Judge(Input(HouseOwnership.Unknown), ModelStep);
        Assert.Equal((VillaOrderAnswer.Hold, VillaOrderRule.StatusUnread, VillaStep.None), (unread.Answer, unread.Token, unread.Step));
        Assert.Contains("the house status is unread", unread.Detail, StringComparison.Ordinal);

        var idle = Judge(OwnedNothingDue(), ModelStep);
        Assert.Equal((VillaOrderAnswer.Hold, VillaOrderRule.NothingDue), (idle.Answer, idle.Token)); // a house owned is not done for until:step; the rent and the storage are its steps when due
        Assert.StartsWith("no villa step is due now: the writ pace enough: ", idle.Detail, StringComparison.Ordinal);
        foreach (var step in VillaSchedule.Order)
        {
            Assert.Contains(VillaSchedule.Name(step) + ": ", idle.Detail, StringComparison.Ordinal); // every weighed step by name, with its token and why
        }

        Assert.Contains("villa-purchase: owns-house (", idle.Detail, StringComparison.Ordinal);
        Assert.EndsWith("; read again at every change and at the trip's end", idle.Detail, StringComparison.Ordinal);

        var owned = Judge(OwnedNothingDue(), ModelStep with { Until = VillaUntil.Owned });
        Assert.Equal((VillaOrderAnswer.Done, CommandRunner.AlreadyName, "the account owns a house"), (owned.Answer, owned.Token, owned.Detail));

        var running = Judge(Input(), ModelStep, running: true);
        Assert.Equal((VillaOrderAnswer.Hold, VillaOrderRule.StepRunning), (running.Answer, running.Token));
        Assert.Equal("villa-pace:step-running", VillaOrderRule.HoldName(running.Token));
        Assert.Same(VillaOrderRule.HoldName(VillaOrderRule.NothingDue), VillaOrderRule.HoldName(VillaOrderRule.NothingDue)); // no new string a frame for a known hold
    }

    [Fact]
    public void The_purchase_is_refused_for_a_models_order_and_runs_for_a_persons()
    {
        Assert.Equal(VillaStep.Purchase, VillaSchedule.Decide(PriceHeldInput()).Step);
        foreach (var until in new[] { VillaUntil.Step, VillaUntil.Owned })
        {
            var model = Judge(PriceHeldInput(), new VillaAsk(until, ByPerson: false, Monday));
            Assert.Equal((VillaOrderAnswer.Refuse, "not-built", VillaStep.Purchase), (model.Answer, model.Token, model.Step));
            Assert.StartsWith("TODO(m7-villa-purchase-decision): ", model.Detail, StringComparison.Ordinal);
            Assert.Equal(VillaOrderRule.PurchaseDetail, model.Detail);
        }

        var person = Judge(PriceHeldInput(), new VillaAsk(VillaUntil.Step, ByPerson: true, Monday));
        Assert.Equal((VillaOrderAnswer.Run, VillaStep.Purchase, "villa-purchase"), (person.Answer, person.Step, person.Token));
    }

    [Fact]
    public void Her_own_step_since_the_order_was_accepted_completes_an_until_step_order_and_one_before_it_does_not()
    {
        var after = Judge(Input(), ModelStep, last: ("writ-hand-in", Monday.AddMinutes(5)));
        Assert.Equal((VillaOrderAnswer.Done, "villa:writ-hand-in", VillaStep.WritHandIn), (after.Answer, after.Token, after.Step));
        Assert.StartsWith("a villa step ended well since this order was accepted: writ-hand-in, at 2026-11-16 18:05:00Z", after.Detail, StringComparison.Ordinal); // her own schedule or another order may have run it

        Assert.Equal(VillaOrderAnswer.Run, Judge(Input(), ModelStep, last: ("writ-hand-in", Monday.AddMinutes(-5))).Answer); // before the acceptance: not the order's
        Assert.Equal(VillaOrderAnswer.Run, Judge(Input(), ModelStep, last: ("writ-hand-in", Monday)).Answer); // ended in the frame the order was accepted in, before it: not since it
        Assert.Equal(VillaOrderAnswer.Run, Judge(Input(), ModelStep with { Since = null }, last: ("writ-hand-in", Monday.AddMinutes(5))).Answer); // no acceptance stamp: nothing reads as since
        Assert.Equal(VillaOrderAnswer.Run, Judge(Input(), ModelStep with { Until = VillaUntil.Owned }, last: ("writ-hand-in", Monday.AddMinutes(5))).Answer); // owned runs on until the house is hers
    }

    [Fact]
    public void The_checks_run_in_their_order()
    {
        var ownedAsk = ModelStep with { Until = VillaUntil.Owned };
        Assert.Equal(VillaOrderAnswer.Done, Judge(OwnedNothingDue(), ownedAsk, running: true).Answer); // owned beats a step in flight
        Assert.Equal(VillaOrderAnswer.Done, Judge(OwnedNothingDue(), ModelStep, last: ("villa-rent", Monday.AddMinutes(1)), running: true).Answer); // her own step done beats a step in flight
        Assert.Equal(VillaOrderRule.StepRunning, Judge(Input(HouseOwnership.Unknown), ModelStep, running: true).Token); // a step in flight beats the status unread
        Assert.Equal(VillaOrderRule.StepRunning, Judge(PriceHeldInput(), ModelStep, running: true).Token); // and the purchase's refusal: her own chain may be buying it
        Assert.Equal(VillaOrderRule.StatusUnread, Judge(Input(HouseOwnership.Unknown), ownedAsk).Token); // unread: owned is not known yet either
    }

    [Theory]
    [InlineData(new string[0], VillaUntil.Step)]
    [InlineData(new[] { "step" }, VillaUntil.Step)]
    [InlineData(new[] { "OWNED" }, VillaUntil.Owned)]
    [InlineData(new[] { "now" }, null)]
    [InlineData(new[] { "step", "owned" }, null)]
    public void The_chat_lines_end_reads_none_and_step_as_step(string[] words, VillaUntil? until) => Assert.Equal(until, VillaOrderRule.UntilOf(words));
}
