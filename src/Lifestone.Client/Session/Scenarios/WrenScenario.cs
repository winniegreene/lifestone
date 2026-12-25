using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Navigation;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Stat = Lifestone.Client.Session.Mage.MageStatKind;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>Wren spends her own XP, skill credits and coins. She keeps the Stipends she earns from Monroe.</summary>
public sealed class WrenScenario(ILogSink log, XpTableData xp, HeadlessJourneyRunnerHost runner, bool fresh, double? quitAfter, bool trainMelee = true,
    IAutopilotCheckpointStore? questStore = null) : IScenario
{
    // ACE.Entity.Enum.Skill and PropertyAttribute. Lower weights buy fewer ranks per XP.
    public const uint Leadership = 35, Armor = 29, Weapon = 28, MagicItem = 30, Item = 18;
    private static readonly (uint Id, MageStatKind Kind, int Weight, int Cap)[] Priorities =
    [
        (Leadership, Stat.Skill, 4, 0), (Armor, Stat.Skill, 4, 0), (FighterTemplate.Focus, Stat.Attribute, 4, 0),
        (FighterTemplate.Endurance, Stat.Attribute, 2, 0), (FighterTemplate.Strength, Stat.Attribute, 2, 0),
        (MagicItem, Stat.Skill, 2, 0), (Weapon, Stat.Skill, 2, 0), (Item, Stat.Skill, 1, 0),
        (FighterTemplate.Coordination, Stat.Attribute, 1, 0),
        // Finite preparation for the stone and temple walks. These are spending targets, not entry requirements.
        (FighterTemplate.MaxHealth, Stat.Vital, 1, 100), (FighterTemplate.Quickness, Stat.Attribute, 1, 100),
        (FighterTemplate.HeavyWeapons, Stat.Skill, 1, 120), (FighterTemplate.MeleeDefense, Stat.Skill, 1, 120),
        (FighterTemplate.Healing, Stat.Skill, 1, 100), (FighterTemplate.Shield, Stat.Skill, 1, 100),
        (FighterTemplate.MagicDefense, Stat.Skill, 1, 100), (FighterTemplate.Run, Stat.Skill, 1, 100),
    ];

    // PlayerOptionTable, options word one.
    private const uint IgnoreAllegianceRequests = 0x4;
    internal static readonly Lifestone.Data.World.CellFrame Post = BotPost.Wren.Frame;

    private readonly FreshPurge _purge = new(TestAccounts.WrenCharacter, log, "wren");
    private bool _ready;
    private ITravelLeg? _walk;
    private BotShopTrip? _shopping;
    private WrenStipend? _stipend;
    private double _shopAfter = double.NaN;
    private double _walkAfter;
    private double _profileAfter;
    private double _snapshotAfter;
    private ActionHandle? _pending;
    private double _next;
    private readonly HashSet<uint> _answered = [];
    private readonly WrenWorkshop _workshop = new(log);
    private readonly WrenTraining _training = new(log);

    public string Name => "wren-run";
    public string Stage => _stipend?.Stage ?? ShopStage;
    private string ShopStage => _shopping is not null ? (_shopping.Order?.Vendor == WrenStorage.Shop ? "buying packs" : "buying melee supplies")
        : _training.Pending ? "training" : _ready ? "workshop" : "initialize";
    public string? Failure { get; private set; }
    public double? WhereMaxMetres => null;
    public long Unmatched => 0;

    public static CharacterCreateIntent Build(IReadOnlyList<uint> retail)
    {
        var skills = retail.ToArray();
        skills[Leadership] = HeadlessCharacter.SpecializedSkill;
        foreach (var id in new[] { Armor, Weapon, MagicItem, Item })
            skills[id] = HeadlessCharacter.TrainedSkill;
        return HeadlessCharacter.Intent(TestAccounts.WrenCharacter, skills) with
        {
            Gender = 2, Strength = 100, Endurance = 100, Coordination = 10,
            Quickness = 10, Focus = 100, Self = 10,
        };
    }

    private static bool StartingAttributesMatch(PlayerQualities q)
    {
        for (uint id = 1; id <= 6; id++)
        {
            var expected = id is 1 or 2 or 5 ? 100u : 10u;
            if (!q.TryGetAttributeLevels(id, out var start, out _) || start != expected) return false;
        }
        return true;
    }

    public ScenarioStatus Step(IGameSessionView session, double now)
    {
        if (quitAfter is { } stop && now >= stop || WrenOffice.StopRequested)
            return ScenarioStatus.Succeeded;

        var state = session.State;
        var q = state.Self.Qualities;
        if (!state.IsInWorld || !q.IsKnown || !state.Self.Inventory.IsKnown) return ScenarioStatus.Running;
        if (!_ready)
        {
            if (state.Self.Name != TestAccounts.WrenCharacter ||
                !q.TryGetSkill(Leadership, out var leadership) || leadership.AdvancementClass != HeadlessCharacter.SpecializedSkill ||
                new[] { Armor, Weapon, MagicItem, Item }.Any(id => !q.TryGetSkill(id, out var s) || s.AdvancementClass < HeadlessCharacter.TrainedSkill) ||
                fresh && (q.Level != 1 || q.TotalExperience != 0 || !StartingAttributesMatch(q)))
            {
                Failure = "Wren's identity, build or starting XP does not match the expected character";
                return ScenarioStatus.Failed;
            }

            if (fresh)
            {
                var result = _purge.Poll(session, out var error);
                if (result == FreshPurgeProgress.Asking) return ScenarioStatus.Running;
                if (result == FreshPurgeProgress.Failed)
                {
                    Failure = error;
                    return ScenarioStatus.Failed;
                }
            }

            session.Actions.RequestAllegianceUpdate(true);
            WrenOffice.Publish("ready", state.Self.Guid.ToString(System.Globalization.CultureInfo.InvariantCulture));
            _stipend = WrenStipend.Create(log, runner, questStore, state.Self.Guid);
            _ready = true;
            log.Info("wren", $"ready level={q.Level} xp={q.TotalExperience}");
        }

        if (now >= _snapshotAfter)
        {
            _snapshotAfter = now + WrenOffice.SnapshotIntervalSeconds;
            WrenOffice.PublishWorkshop(session, Stage, _workshop.ActiveJob);
        }

        runner.Tick(session, now);
        if (_stipend!.Step(session, now)) return ScenarioStatus.Running;
        if (_training.Pending && _training.Advance(session, session.SkillTable)) return ScenarioStatus.Running;
        if (_shopping is { } trip)
        {
            if (trip.Step(session, now) == ScenarioStatus.Running) return ScenarioStatus.Running;
            trip.Cancel();
            _shopping = null;
            _shopAfter = now + (trip.Failure is null && trip.Bought > 0 ? 30 : BuffBotRule.HourSeconds);
            log.Info("wren", $"trip to {trip.Order?.Vendor.Name}: {trip.Summary}, {PackLayout.SidePacks(state).Count} side packs held");
            return ScenarioStatus.Running;
        }

        if (_walk != null)
        {
            if (_walk.Step(session, now) == TravelStatus.Running) return ScenarioStatus.Running;
            _walk.Dispose();
            _walk = null;
            _walkAfter = now + 10;
        }

        if (_pending is { IsCompleted: false } || now < _next) return ScenarioStatus.Running;
        _next = now + 0.25;
        var actions = session.Actions;
        var sworn = state.Allegiance?.VassalsOf(state.Self.Guid).Any(v => v.Name == "Qwinnie") == true;
        if (!sworn && now >= _profileAfter)
        {
            actions.RequestAllegianceUpdate(true);
            _profileAfter = now + 5;
        }
        if (state.PendingConfirmation is { Type: 1 } oath && _answered.Add(oath.Context))
            _pending = actions.RespondToConfirmation(oath.Type, oath.Context, oath.Text == "Qwinnie");
        else if ((q.CharacterOptions1 & (BotKitSteps.AllowGiveOption | IgnoreAllegianceRequests)) != BotKitSteps.AllowGiveOption)
            _pending = actions.SetCharacterOptions((q.CharacterOptions1 | BotKitSteps.AllowGiveOption) & ~IgnoreAllegianceRequests, q.CharacterOptions2);
        else if (sworn && now >= _walkAfter && runner.Body.Placed && state.Self.Position is { } position &&
            !BotPost.Wren.Contains(runner.Body.Walker!.Position) &&
            (!BuffBotRule.AtPost(position) || string.IsNullOrEmpty(WrenOffice.Read("job"))))
        {
            var destination = BotPost.Wren.Destination;
            if (position.CellId >> 16 == AcademyExitScenario.AcademyStartCell >> 16)
            {
                // Jonathan's RecallsDisabled exit awards direct XP (world emote 29324, type 62).
                // Only Wren uses the bot placement action, after the server confirms the oath.
                log.Info("wren", "oath verified, leaving the Academy for Wren's post without the exit reward");
                _pending = session.Tools.Place(destination, ActionSource.Host);
                _walkAfter = now + BotBrainScenario.PlaceSettleSeconds;
            }
            else
            {
                _walk = runner.Run(session, new TravelRequest(destination, TravelPurpose.Spot,
                    Range: BotPost.WalkRange), now);
            }
        }
        else
        {
            _pending = _workshop.Step(session, now);
            if (_pending is null && sworn && runner.Body.Placed && runner.Body.Walker is { } walker &&
                BotPost.Wren.Contains(walker.Position) && _workshop.ActiveJob is null)
            {
                // Let the initial Leadership round finish. Never leave while a transfer is outstanding.
                if (double.IsNaN(_shopAfter)) _shopAfter = now + BuffBotRule.AnswerSeconds(BuffBotWire.Leadership);
                var idle = string.IsNullOrEmpty(WrenOffice.Read("job"));
                if (idle && trainMelee && _training.Advance(session, session.SkillTable)) return ScenarioStatus.Running;
                if (idle && now >= _shopAfter)
                {
                    _shopAfter = now + 30;
                    if (_stipend.TryStart(session, now)) return ScenarioStatus.Running;
                    BotShopOrder? order = WrenStorage.Order(state) is not null ? new(WrenStorage.Shop, WrenStorage.Order)
                        : _training.Confirmed && q.Level >= VillaSchedule.FromLevel &&
                          PackLayout.SidePacks(state).Count >= WrenStorage.PackCount ? WrenSupplies.Next(state) : null;
                    if (order is not null)
                    {
                        _shopping = new BotShopTrip(runner.Run, BotPost.Wren.Destination,
                            BotPost.WalkRange, line => log.Info("wren", line), runner.Dats) { Order = order };
                        return ScenarioStatus.Running;
                    }
                }

                BotPost.Wren.FaceWhenIdle(walker.Controller);
            }
            _pending ??= Spend(q, actions);
        }
        return ScenarioStatus.Running;
    }

    private ActionHandle? Spend(PlayerQualities q, IActionApi actions)
    {
        if (NextSpend(q, xp, trainMelee) is not { } pick) return null;
        return pick.Kind switch
        {
            Stat.Attribute => actions.RaiseAttribute(pick.Id, pick.Cost, ActionSource.Host),
            Stat.Vital => actions.RaiseVital(pick.Id, pick.Cost, ActionSource.Host),
            _ => actions.RaiseSkill(pick.Id, pick.Cost, ActionSource.Host),
        };
    }

    internal const uint LeadershipLimit = 100_000_000;

    internal static (uint Id, MageStatKind Kind, uint Cost)? NextSpend(PlayerQualities q, XpTableData xp, bool trainMelee = true)
    {
        if (q.AvailableExperience <= 0) return null;
        // Wren starts at zero XP. Count each incoming point once across small awards and reconnects.
        // ACE confirms partial skill purchases by XP spent, so the final payment can land exactly at 100M.
        var buildingLeadership = q.TryGetSkill(Leadership, out var leadership) && leadership.Experience < LeadershipLimit;
        if (buildingLeadership && leadership.AdvancementClass == HeadlessCharacter.SpecializedSkill &&
            leadership.Ranks + 1 < xp.SpecializedSkillXpList.Count)
        {
            var budget = Math.Min(q.TotalExperience / 4, LeadershipLimit);
            var target = Math.Min(budget, xp.SpecializedSkillXpList[leadership.Ranks + 1]);
            if (target > leadership.Experience)
                return (Leadership, Stat.Skill, (uint)Math.Min(q.AvailableExperience, target - leadership.Experience));
        }

        (uint Id, MageStatKind Kind, uint Cost, double Score)? best = null;
        foreach (var (id, kind, weight, cap) in Priorities)
        {
            if (id == Leadership && buildingLeadership) continue;
            if (cap > 0 && (!trainMelee || q.Level < VillaSchedule.FromLevel)) continue;
            uint spent;
            IReadOnlyList<uint> costs;
            int rank;
            if (kind == Stat.Attribute && q.TryGetAttribute(id, out var a))
            {
                spent = a.Experience;
                costs = xp.AttributeXpList;
                rank = (int)a.Ranks;
            }
            else if (kind == Stat.Vital && q.TryGetVital(id, out var v))
            {
                spent = v.Experience;
                costs = xp.VitalXpList;
                rank = (int)v.Ranks;
            }
            else if (kind == Stat.Skill && q.TryGetSkill(id, out var s) && s.AdvancementClass >= HeadlessCharacter.TrainedSkill)
            {
                spent = s.Experience;
                costs = s.AdvancementClass == HeadlessCharacter.SpecializedSkill ? xp.SpecializedSkillXpList : xp.TrainedSkillXpList;
                rank = s.Ranks;
            }
            else continue;
            if (cap > 0 && rank >= cap) continue;
            if (rank + 1 >= costs.Count || costs[rank + 1] <= spent) continue;
            var cost = costs[rank + 1] - spent;
            var score = (double)costs[rank + 1] / weight;
            if (cost <= q.AvailableExperience && (best is null || score < best.Value.Score))
                best = (id, kind, cost, score);
        }

        return best is { } pick ? (pick.Id, pick.Kind, pick.Cost) : null;
    }
}
