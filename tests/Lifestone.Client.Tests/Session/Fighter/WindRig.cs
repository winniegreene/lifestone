using DatReaderWriter.Enums;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Recording;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.State;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>
/// The swordsman of <see cref="SwordsmanPassRig"/> with a healing kit, in a hunt with nothing in sight or in a vitals keeper's pass, as every walk, trip and quest has one. Nothing comes back by itself unless a test says so.
/// </summary>
internal sealed class WindRig
{
    public const uint First = 1272, Second = 1273, HealSelf = 6;

    /// <summary>His vitals at level 30 with his own buffs (the simulator's <c>her</c>).</summary>
    public const uint Health = 132, Stamina = 155, Mana = 78;

    private readonly bool _hunt;
    private readonly List<(double At, Action Do)> _due = [];
    private int _seen;
    private int _uses;

    /// <param name="hunt">True: the rest before a pull asks; false: the vitals keeper.</param>
    /// <param name="known">The spells his book holds.</param>
    /// <param name="kits">The uses of his kit; 0: he holds none.</param>
    /// <param name="met">True: he has fought a creature here before.</param>
    /// <param name="file">More lines of his settings file.</param>
    public WindRig(bool hunt, uint[] known, int kits = 20, bool met = true, params string[] file)
    {
        (_hunt, _uses) = (hunt, kits);
        P = new SwordsmanPassRig(Sheet(), known: known, worn: []);
        P.R.H.State.Policy = Policies.Of(["plays_as = fighter", .. file]);
        (P.Caster.ManaRegenPerSecond, P.Caster.StaminaRegenPerSecond) = (0, 0);
        P.Caster.SetVitals(Mana, 0);
        P.Caster.SetHealth(Health);
        var h = P.R.H.R;
        h.Reducer.OnPlayerTeleport(h.Context, new PlayerTeleportMsg(2));
        h.Reducer.OnUpdatePosition(h.Context, ReducerHarness.Move(ActionHarness.Amy, 1, 2, 2, 1, cell: 0x7F7F0101, x: 60));
        h.Reducer.ApplyLocal(new RecordingNotice(SessionNotices.LoginCompleteSent, 0, null));
        P.R.H.Unhide(5000);
        P.R.Tick();
        if (kits > 0)
        {
            Kit = P.Hands.Give(SwordsmanSheet.HealingKit with { Flags = Remedies.HealerFlag, Ints = new Dictionary<uint, int> { [89] = 2, [90] = 50, [91] = 20, [92] = kits } });
        }

        P.R.CombatModeIs(hunt ? CombatModes.Melee : CombatModes.NonCombat);
        if (hunt)
        {
            Fight = new FightScenario(GearKit.Of([]), P.Caster.Table, new BuffOptions(), new FightOptions { Kills = 1, Seconds = 3600 }, new FightManaTests.Walk(), P.R.H.Log, endSession: false, stages: FightStages.Mode);
        }
        else
        {
            Keeper = new VitalsKeeper(P.View, P.Caster.Table, new VitalsOptions(), P.R.H.Log);
        }

        _ = ThreatBoard.For(P.View); // it hears an attack from its first use on
        if (met)
        {
            // it is dead, and he knows what the blows of its kind take
            Comes(0x80007001, 70);
            Assert.InRange(Wind.LargestBlow(P.View, P.Now), 1, 30);
            h.Reducer.OnDeleteObject(h.Context, new DeleteObjectMsg(0x80007001, 1));
        }

        P.Hands.Ops.Clear();
    }

    public SwordsmanPassRig P { get; }

    public uint Kit { get; private set; }

    public int KitsUsed { get; private set; }

    public FightScenario? Fight { get; }

    public VitalsKeeper? Keeper { get; }

    public SecondWind Wind => SecondWind.Of(P.State);

    /// <summary>The casts of the spell the server answered.</summary>
    public List<uint> Casts => [.. P.Caster.Answered.Where(a => BuffStatMods.TransferOf(a.Spell) is not null).Select(a => a.Spell)];

    public bool HandsFull => Wields(P.Dirk) && Wields(P.Shield) && !Wields(P.Wand);

    public uint Vital(uint which, out uint most)
    {
        Assert.True(P.State.Self.Qualities.TryGetVitalLevels(which, out var now, out most));
        return now;
    }

    public int Lines(string text) => P.R.H.Log.Lines.Count(l => l.Contains(text, StringComparison.Ordinal));

    public static int FloorPercent { get; } = new AutopilotOptions().EmergencyFloorPercent;

    /// <summary>What the guard does where the race says that he falls without the spell and lives with it.</summary>
    public void RaceCalls()
    {
        Assert.True(Wind.InFight(P.View, P.Caster.Table, P.R.H.Log, P.Now, FloorPercent).Count > 0);
        Wind.Call(P.Now);
    }

    /// <summary>A Drudge Skulker comes into sight at <paramref name="x"/>. He stands at 60.</summary>
    public void Comes(uint guid, float x)
    {
        var h = P.R.H.R;
        var skulker = ReducerHarness.Create(guid, ReducerHarness.Stamps(), ReducerHarness.Position(0x7F7F0101, x), name: "Drudge Skulker", itemType: 0x10);
        h.Reducer.OnCreateObject(h.Context, skulker with { Weenie = skulker.Weenie with { WeenieClassId = 7, ObjectDescriptionFlags = WorldObjectTable.AttackableFlag } }, isUpdate: false);
    }

    /// <summary>A spell of his own stands on him for <paramref name="seconds"/> more.</summary>
    public void Stands(uint spell, double seconds)
    {
        var (mod, info) = (BuffStatMods.BySpell[spell], P.Caster.Table[spell]);
        P.R.Server((p, s) => AceM3Writers.MagicUpdateEnchantment(p, s, new AceEnchantment((ushort)spell, 1, (ushort)info.Category, 0, info.Power, 0.0, seconds, ActionHarness.Amy, 0f, 0f, 0.0, mod.Type, mod.Key, (float)mod.Value, 0)));
        P.R.Tick();
    }

    /// <summary>The guard of every walk, trip and quest.</summary>
    public AutopilotVitalsGuard Guard()
    {
        var ground = GroundCatalog.Get("holtburg-redoubt");
        return new AutopilotVitalsGuard(P.Caster.Table, ground, new AutopilotOptions(), 0.9, new HostileWatch(P.View, ground, 20), P.R.H.Log);
    }

    /// <summary>His stamina is spent and his health and mana are full once more.</summary>
    public void Spent()
    {
        P.Caster.SetVitals(Mana, 0);
        P.Caster.SetHealth(Health);
    }

    public void Hit() => P.R.Server((p, s) => AceM3Writers.DefenderNotification(p, s, "Drudge Skulker", 4, 0.03, 5, 4, false, 0));

    /// <summary>What steps him in place of the hunt or the keeper: a fight-back of a walk.</summary>
    public Action<double>? Instead { get; set; }

    /// <summary>Runs until <paramref name="until"/> holds; false when it did not within <paramref name="seconds"/>.</summary>
    public bool Run(Func<bool> until, double seconds = 120, Action? each = null)
    {
        for (var end = P.Now + seconds; P.Now < end;)
        {
            P.Tick();
            Serve();
            if (Instead is { } step)
            {
                step(P.Now);
            }
            else if (Fight is { } fight)
            {
                _ = fight.Step(P.View, P.Now);
            }
            else
            {
                if (Keeper!.State is not (VitalsKeeperState.Working or VitalsKeeperState.Resting) && !Keeper.Busy)
                {
                    _ = Keeper.NeedsFor(new VitalsNeeds(MinStaminaPercent: 60));
                }

                _ = Keeper.Step(P.Now);
            }

            each?.Invoke();
            if (until())
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True while he rests: in peace before a pull, or in the keeper's rest.</summary>
    public bool Rests => _hunt ? Fight!.PullRestWaiting && !Wind.Holds(P.Now) : Keeper!.State == VitalsKeeperState.Resting;

    // Life Magic 133 and Healing 185, by the same report; the attributes only carry the vitals
    private static PlayerQualities Sheet()
    {
        var rig = new WorldActionRig();
        rig.H.Describe(SwordsmanSheet.Description(level: 30) with
        {
            Attributes = [new(1, 0, 100, 0), new(2, 0, 100, 0), new(3, 0, 60, 0), new(4, 0, 100, 0), new(5, 0, 60, 0), new(6, 0, 60, 0)],
            Vitals = [new(MageTemplate.MaxHealth, 0, Health - 50, 0, Health), new(MageTemplate.MaxStamina, 0, Stamina - 100, 0, 0), new(MageTemplate.MaxMana, 0, Mana - 60, 0, Mana)],
            Skills =
            [
                new(GearCasts.SkillOf(MagicSchool.LifeMagic), 103, 1, SkillRules.TrainedClass, 0, 0, 0, 0),
                new(FighterTemplate.Healing, 132, 1, SkillRules.TrainedClass, 0, 0, 0, 0),
                new(FighterTemplate.Shield, 100, 1, SkillRules.TrainedClass, 0, 0, 0, 0),
            ],
        });
        return rig.H.State.Self.Qualities;
    }

    private bool Wields(uint guid) => P.State.Self.Inventory.Find(guid).Kind == InventoryPlaceKind.Equipped;

    // The kit as Healer.cs 46-171 does it: a motion, then the roll's middle of what is missing, a fifth of it off his stamina
    private void Serve()
    {
        var sends = P.R.H.Net.Sends;
        for (; _seen < sends.Count; _seen++)
        {
            if (sends[_seen] is { Kind: FakeSendKind.UseWithTarget } send && send.Guid == Kit && Kit != 0)
            {
                _due.Add((P.Now + RemedyTimes.Kit(P.State.Self.Qualities.CombatMode), Heal));
            }
        }

        foreach (var (_, act) in _due.Where(d => d.At <= P.Now).ToList())
        {
            act();
        }

        _due.RemoveAll(d => d.At <= P.Now);
    }

    private void Heal()
    {
        KitsUsed++;
        _uses--;
        _ = Vital(MageTemplate.MaxHealth, out var most);
        var heal = Math.Min(Math.Min(most - P.Caster.Health, P.Caster.Stamina * 5), 40);
        P.Caster.SetVitals(P.Caster.Mana, P.Caster.Stamina - (heal / 5));
        P.Caster.SetHealth(P.Caster.Health + heal);
        P.R.H.ServerMessage($"You heal yourself for {heal} Health points. Your Handy Healing Kit has {_uses} uses left.", 0);
        P.R.Raw(AceM3Writers.PublicUpdatePropertyInt((byte)KitsUsed, Kit, 92, _uses));
        P.R.UseDone();
    }
}
