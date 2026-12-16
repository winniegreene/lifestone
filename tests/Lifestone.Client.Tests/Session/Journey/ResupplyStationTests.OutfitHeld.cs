using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The town trip's sale asks the outfit score's keep (docs/rating.md section 14, "The sale asks the score"): with the outfit search on and the keep in report, a piece the last visit's keep holds is not offered, its line names the
/// keep's reason, and no sale memory outlives the keep; before any keep the trip says so once a session.
/// </summary>
public sealed partial class ResupplyStationTests
{
    [Fact]
    public void The_sale_keeps_a_piece_the_outfit_keep_holds_while_the_keep_reports_and_says_once_when_no_keep_is_made()
    {
        var floor = new FloorHome(coins: 3_000);
        var home = floor.Home;
        var state = home.Vendor.State;
        OutfitScoreDesk.For(state).Arm(GearJudgeMode.On, NullLogSink.Instance, () => 0, search: GearJudgeMode.On, keep: GearJudgeMode.Report);
        var held = home.Own("Shirt", 130, ClothingType, 100); // gear-loot by the rows of before
        var loose = home.Own("Shirt", 130, ClothingType, 100);

        // no keep this session yet: both are sold, and the trip says why once
        var first = home.Start(new ResupplyOptions(true, () => [], Memory: home.Memory), MixedSpells, character: MageTemplate.ClimberName);
        Assert.Equal(ScenarioStatus.Succeeded, floor.Run(first));
        Assert.Single(home.Lines, l => l.Contains("sale: the outfit search has made no keep of her outfits this session yet", StringComparison.Ordinal));
        Assert.Equal(new[] { held, loose }.Order(), home.Vendor.H.Net.Of(FakeSendKind.Sell).SelectMany(s => s.Items ?? []).Select(i => i.item).Order());

        // a keep made at a visit holds one of two new shirts as a next ground's piece; the keep reports, the sale keeps it
        var kept = home.Own("Shirt", 130, ClothingType, 100);
        var sold = home.Own("Shirt", 130, ClothingType, 100);
        var piece = new GearKeepPiece(new OwnedArmour(new GearCandidate(kept, "Shirt", ClothingType, 0x2, 0x8, 10, null), ArmourPlace.Pack), true, GearKeepReason.NextGround, 0.25, "Tusker Armory", GearLetGo.Worth, 0.25, "next 1");
        GearKeepMemory.For(state).Plan = new GearKeepPlan([piece], "Tusker Abode", [], report: true);
        var sells = home.Vendor.H.Net.Of(FakeSendKind.Sell).Count;
        var second = home.Start(new ResupplyOptions(true, () => [], Memory: home.Memory), MixedSpells, character: MageTemplate.ClimberName);
        Assert.Equal(ScenarioStatus.Succeeded, floor.Run(second));

        Assert.Equal(new[] { sold }, home.Vendor.H.Net.Of(FakeSendKind.Sell).Skip(sells).SelectMany(s => s.Items ?? []).Select(i => i.item));
        Assert.True(state.Self.Inventory.Contains(kept));
        Assert.Contains(home.Lines, l => l.Contains($"sale: 'Shirt' 0x{kept:X8} kept: the outfit score wears it for Tusker Armory, a ground she goes to next (worth 0.25% of the hour; the gear keep of the last visit, in report): not offered", StringComparison.Ordinal));
        Assert.DoesNotContain(kept, home.Memory.KeptAside); // the hold lasts while a keep holds it: no note that would keep it after
        Assert.Single(home.Lines, l => l.Contains("sale: the outfit search has made no keep", StringComparison.Ordinal));
    }

    /// <summary>
    /// Her buffs are up before her outfit is judged (docs/rating.md section 13, "Her buffs up"): with a line of her own pass down the visit makes her pass once, then reads the lines again; with one still down no outfit is
    /// judged and no keep made. Reload m6r16i (2026-12-14 22:35 to 22:44 UTC): the outfit picked before her pass and the one picked after it differed, and the pieces between them were sold.
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void With_a_buff_line_down_or_unread_her_own_pass_runs_once_before_the_outfit_is_judged_and_a_line_still_down_judges_nothing(bool casts, bool unread)
    {
        var floor = new FloorHome(coins: 3_000);
        var home = floor.Home;
        OutfitScoreDesk.For(home.Vendor.State).Arm(GearJudgeMode.On, NullLogSink.Instance, () => 0, search: GearJudgeMode.On, keep: GearJudgeMode.Report);
        home.Own("Shirt", 130, ClothingType, 100);
        var owner = new LinesOwner(casts, unread);
        var run = home.Start(new ResupplyOptions(true, () => [], Memory: home.Memory, Gear: true), MixedSpells, f => f.BotStopOwner = owner, character: MageTemplate.ClimberName);

        Assert.Equal(ScenarioStatus.Succeeded, floor.Run(run));

        Assert.Equal(1, owner.Passes); // the one recovery, however many times the visit asks for an outfit
        Assert.True(home.Logged(unread
            ? "outfit: her buffs before the outfit is judged (the sale): check before: her lines cannot be read yet (no pass of this session has read them): her own pass first" // as after a login (reload m6r16j, 2026-12-14 23:50:02 UTC: the search ran with 8 lines down and none readable)
            : "outfit: her buffs before the outfit is judged (the sale): check before: 1 of her 2 line(s) are up; down: Armor Self"));
        Assert.True(home.Logged("outfit: her own pass before the outfit is judged ended Succeeded ok=yes: rebuffed=yes"));
        Assert.True(home.Logged(casts ? "check after: 2 of her 2 line(s) are up; down: none" : "check after: 1 of her 2 line(s) are up; down: Armor Self"));
        Assert.Equal(!casts, home.Logged("outfit: not judged now: her own buffs are not all up (down: Armor Self) after her pass"));
    }

    /// <summary>An owner of her pass with two lines, one down until its pass ends (when it <paramref name="casts"/>).</summary>
    private sealed class LinesOwner(bool casts, bool unread = false) : IBotStopOwner
    {
        private bool _up;

        public double LimitSeconds => 200;

        public int Passes { get; private set; }

        public IStationRun? OwnPass(IGameSessionView session, Lifestone.ServerTools.BuffBotProfile profile) => null;

        public BotLinesRead ReadBotLines(IGameSessionView session, Lifestone.ServerTools.BuffBotProfile profile) => BotLinesRead.None;

        public BotLinesRead ReadOwnLines(IGameSessionView session) => _up ? new(["Focus Self", "Armor Self"], [], [], 0) : unread && Passes == 0 ? BotLinesRead.None : new(["Focus Self"], ["Armor Self"], [], 0);

        public IStationRun? OwnPassBeforeOutfit(IGameSessionView session)
        {
            Passes++;
            return new Pass(() => _up = casts);
        }

        public IStationRun? FeeStop(IGameSessionView session, FeeStopAsk ask) => null;

        public void FeeStopEnded(IGameSessionView session, bool ok, string fields)
        {
        }

        private sealed class Pass(Action ended) : IStationRun
        {
            private int _steps;

            public string Name => "buff";

            public string Stage => "cycle";

            public string? Failure => null;

            public double? WhereMaxMetres => null;

            public long Unmatched => 0;

            public bool Ok => _steps >= 3;

            public ScenarioStatus Step(IGameSessionView session, double now)
            {
                if (++_steps < 3)
                {
                    return ScenarioStatus.Running;
                }

                ended();
                return ScenarioStatus.Succeeded;
            }

            public string VerdictFields() => "rebuffed=yes";
        }
    }
}
