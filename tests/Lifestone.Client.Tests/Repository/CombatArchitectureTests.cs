using System.Text.RegularExpressions;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Threat = Lifestone.Client.Session.Threat;

namespace Lifestone.Client.Tests.Repository;

/// <summary>Check actual compiled calls, including iterator bodies, lambdas and partial classes.
/// The source ratchets limit duplication. These checks also catch a missing call to a shared decision.</summary>
public sealed class CombatArchitectureTests
{
    private static readonly Type Hunt = typeof(FightScenario);
    private static readonly Type Journey = typeof(Skirmish);
    private static readonly Type Guard = typeof(AutopilotVitalsGuard);
    private static readonly Lazy<IReadOnlyList<MemberUse>> Calls = new(() =>
        AssemblyMetadata.Read(Hunt.Assembly.Location, includeLocalCalls: true).MemberUses);

    private static void Requires(Type caller, Type owner, params string[] methods)
    {
        foreach (var method in methods)
        {
            Assert.True(Calls.Value.Any(c => c.Caller == caller.FullName && c.Type == owner.FullName && c.Member == method),
                $"{caller.Name} must use {owner.Name}.{method} for combat");
        }
    }

    // A new live caller must use the shared entry point. Offline rating and simulation are separate consumers.
    private static void Owners(Type type, string method, params Type[] owners)
    {
        var actual = Calls.Value.Where(c => c.Type == type.FullName && c.Member == method &&
            c.Caller.StartsWith("Lifestone.Client.Session.", StringComparison.Ordinal) &&
            !c.Caller.StartsWith("Lifestone.Client.Session.Rating.", StringComparison.Ordinal))
            .Select(c => c.Caller).Distinct().Order(StringComparer.Ordinal).ToArray();
        var expected = owners.Select(o => o.FullName!).Order(StringComparer.Ordinal).ToArray();
        Assert.True(expected.SequenceEqual(actual),
            $"{type.Name}.{method} must be called by [{string.Join(", ", expected)}], found [{string.Join(", ", actual)}]");
    }

    [Fact]
    public void New_policy_methods_cannot_be_used_by_only_one_controller()
    {
        // Compare whole method sets so a new decision is covered before anyone adds a named assertion.
        // Counters, state properties and constructor timing belong to the adapters.
        void SameMethods(Type policy, Type other, string? huntOnly = null)
        {
            string[] Methods(Type caller) => Calls.Value
                .Where(c => c.Caller == caller.FullName && c.Type == policy.FullName && c.Member.Length > 0
                    && c.Member != ".ctor" && !c.Member.StartsWith("get_", StringComparison.Ordinal)
                    && !c.Member.StartsWith("set_", StringComparison.Ordinal) && (caller != Hunt || c.Member != huntOnly))
                .Select(c => policy.Name + "." + c.Member).Distinct().Order(StringComparer.Ordinal).ToArray();

            var hunt = Methods(Hunt);
            Assert.NotEmpty(hunt);
            Assert.Equal(hunt, Methods(other));
        }

        SameMethods(typeof(CombatTargets), Journey);
        SameMethods(typeof(CombatGroup), Journey);
        // The route hands observations to the fight. Only that owner can build and price an attack.
        Assert.DoesNotContain(Calls.Value, c => c.Caller == Journey.FullName && c.Type == typeof(CombatAttack).FullName
            && c.Member != nameof(CombatAttack.DrainTake));
        SameMethods(typeof(EmergencyHealing), Guard);
        SameMethods(typeof(EmergencyDrinks), Guard);
        SameMethods(typeof(HitsInFront), Guard);
        SameMethods(typeof(FightEmergency), Guard, nameof(FightEmergency.LineNote));
    }

    [Fact]
    public void All_journey_fights_use_the_skirmish_and_supply_attackers()
    {
        var hosts = new[] { typeof(TravelLeg), typeof(QuestStepLeg), typeof(HarmHealRun) };
        Owners(Journey, nameof(Skirmish.Run), hosts);
        var registered = Hunt.Assembly.GetTypes().Where(t => t.IsClass && typeof(ISkirmishHost).IsAssignableFrom(t)
            && !typeof(ISkirmishHost).IsAssignableFrom(t.BaseType));
        Assert.Equal(hosts.OrderBy(t => t.Name), registered.OrderBy(t => t.Name));
        foreach (var host in hosts)
        {
            Requires(host, typeof(Threat.ThreatBoard), nameof(Threat.ThreatBoard.Gather));
        }

        Requires(Journey, typeof(ISkirmishHost), nameof(ISkirmishHost.GatherAttackers));
        Owners(typeof(LeftRelease), nameof(LeftRelease.Release), typeof(TravelLeg), typeof(QuestStepLeg));
    }

    [Fact]
    public void Every_attack_uses_the_group_target_order_element_spell_cost_and_finisher_rules()
    {
        foreach (var caller in new[] { Hunt, Journey })
        {
            Requires(caller, typeof(CombatTargets), nameof(CombatTargets.First), nameof(CombatTargets.Side));
            Requires(caller, typeof(CombatGroup), nameof(CombatGroup.Add), nameof(CombatGroup.Anchor));
            Requires(caller, typeof(CombatAttack), nameof(CombatAttack.DrainTake));
            Requires(caller, typeof(FightPicker), nameof(FightPicker.NoteLanded), nameof(FightPicker.BoltMultiplier));
            Requires(caller, Hunt, nameof(FightScenario.NoteProjectileResult), nameof(FightScenario.RefusedForGood));
            Requires(caller, typeof(WarBoltPick), nameof(WarBoltPick.Finisher), nameof(WarBoltPick.TrackBolt));
        }

        Owners(typeof(FightPicker), nameof(FightPicker.Decide), typeof(CombatAttack));
        Owners(typeof(WarSpellPicker), nameof(WarSpellPicker.Choose), typeof(CombatAttack), typeof(WarPicks));
        Owners(typeof(WarPicks), nameof(WarPicks.Pick));
        foreach (var method in new[] { nameof(CombatAttack.ReadCaster), nameof(CombatAttack.OfferDrains),
                     nameof(CombatAttack.PriceBolt), nameof(CombatAttack.PriceOptions), nameof(CombatAttack.Choose) })
        {
            Owners(typeof(CombatAttack), method, Hunt);
        }

        Owners(Hunt, nameof(FightScenario.RetryOpener), Hunt, Journey);
        Owners(Hunt, nameof(FightScenario.PriorityDrain), Hunt, Journey);
        Requires(Journey, Hunt, nameof(FightScenario.ScoreWalk), nameof(FightScenario.PlanCap));
        Requires(Hunt, Hunt, nameof(FightScenario.AddWarAlternatives), nameof(FightScenario.FillDebuffBook), "FillSnapshot", "ScoreAttack");
        Requires(Hunt, typeof(CastCycleMeter), nameof(CastCycleMeter.TryMean));
        Owners(typeof(CombatTargets), nameof(CombatTargets.First), Hunt, Journey);
        Owners(typeof(WarBoltPick), nameof(WarBoltPick.Finisher), Hunt, Journey);
        Owners(typeof(CombatTargets), nameof(CombatTargets.BestBolt), Hunt, Journey, Guard);
        Requires(typeof(CombatTargets), typeof(CastElement), nameof(CastElement.BestOn));
        Requires(typeof(CombatTargets), typeof(TargetSwitch), nameof(TargetSwitch.KillOrder));
        Requires(typeof(FightPicker), typeof(FightDebuffs), nameof(FightDebuffs.Evaluate), nameof(FightDebuffs.FightSeconds),
            nameof(FightDebuffs.Chance), nameof(FightDebuffs.ElementOf));
        Requires(typeof(FightPicker), typeof(FightPicker), nameof(FightPicker.DrainWholeGive), nameof(FightPicker.VulnerabilityOn));
        Requires(typeof(CombatAttack), typeof(FightPicker), nameof(FightPicker.VulnerabilitySpell), nameof(FightPicker.OfferDrain));
        Requires(Hunt, typeof(WarBoltPick), nameof(WarBoltPick.TopLevel));
        Owners(typeof(FightPicker), nameof(FightPicker.Finishing), Hunt, Journey);
        Requires(Journey, typeof(JourneyFacts), "set_" + nameof(JourneyFacts.EmergencyFinish));
        Requires(typeof(AutopilotScenario), typeof(JourneyFacts), "get_" + nameof(JourneyFacts.EmergencyFinish));
        Requires(Guard, Guard, "get_" + nameof(AutopilotVitalsGuard.FinishAvailable));
        Requires(typeof(CombatAttack), typeof(FightHealPick), nameof(FightHealPick.BeatsSelf));
        Requires(Hunt, typeof(CastElement), nameof(CastElement.LinesOn));
        Requires(typeof(WarBoltPick), typeof(CastElement), nameof(CastElement.LinesOn));
        Requires(Journey, typeof(WarBoltPick), nameof(WarBoltPick.ChooseCastableFor));
    }

    /// <summary>An attack sent while the server holds a target is swallowed without an answer, so the one class that knows what it holds sends them all; the hunt's own loop keeps its own count.</summary>
    [Fact]
    public void Only_the_swing_run_and_the_hunts_loop_send_an_attack()
    {
        Owners(typeof(IActionApi), nameof(IActionApi.Attack), typeof(SwingRun), typeof(HuntScenario));
        Requires(typeof(SwingRun), typeof(SwingReach), nameof(SwingReach.Read));
    }

    /// <summary>A leg judged without the kills of his swings fails a fight he won by blows no message tells the damage of. One of the callers is in the game's own assembly, so this reads the sources.</summary>
    [Fact]
    public void Every_fight_leg_is_judged_with_the_kills_of_his_swings()
    {
        var made = CheckoutFiles.CSharpUnder("src").SelectMany(f => Regex.Matches(CheckoutFiles.ReadCSharpCode(f), @"new FightLegMeasures\([^;]*;").Select(m => (File: f, Text: m.Value))).ToList();
        Assert.Equal(2, made.Count);
        Assert.All(made, m => Assert.True(m.Text.Contains("SwingKills", StringComparison.Ordinal), $"{m.File} leaves out the kills of his swings"));
    }

    [Fact]
    public void Travel_needs_no_hunt_profile_and_an_opener_always_needs_a_score()
    {
        Assert.DoesNotContain(Calls.Value, c => c.Caller == Journey.FullName &&
            (c.Type == typeof(GroundCatalog).FullName || c.Type == typeof(HuntingGround).FullName ||
             (c.Type == typeof(FightOptions).FullName && c.Member == "get_" + nameof(FightOptions.GroundProfile))));
        Assert.DoesNotContain(Calls.Value, c => (c.Caller == Hunt.FullName || c.Caller == Journey.FullName)
            && c.Type == typeof(GroundOpeners).FullName && c.Member == nameof(GroundOpeners.OpenerOf));
        Requires(Hunt, typeof(FightPicker), nameof(FightPicker.FillTargetStats));
        Requires(Hunt, typeof(GroundTour), nameof(GroundTour.SetHuntKinds));
    }

    [Fact]
    public void Combat_hosts_have_no_extra_direct_cast_paths()
    {
        // Every combat cast goes through CastAttempt, including quest kills and the heal station.
        foreach (var host in new[] { Hunt, Journey, Guard, typeof(TravelLeg), typeof(QuestStepLeg), typeof(HarmHealRun) })
        {
            var sends = Calls.Value.Count(c => c.Caller == host.FullName && c.Member == nameof(IActionApi.Cast)
                && (c.Type == typeof(IActionApi).FullName || c.Type == typeof(ActionApi).FullName));
            Assert.True(sends == 0, $"{host.Name} has {sends} direct cast sites");
        }

        Requires(Journey, Hunt, nameof(FightScenario.AttackRequest));
        Requires(Hunt, Hunt, nameof(FightScenario.ProjectileRequest));
        Requires(Journey, typeof(CastAttempt), nameof(CastAttempt.Start), nameof(CastAttempt.Step));
        Assert.DoesNotContain(typeof(ISkirmishHost).GetMethods(), m => m.Name == "Cast");
    }

    [Fact]
    public void Sight_retries_impact_estimates_and_the_follow_up_gate_are_mandatory()
    {
        Owners(typeof(WarBoltPick), nameof(WarBoltPick.CanFollow), Hunt, Journey);
        Owners(typeof(ShotLedger), nameof(ShotLedger.Before), Hunt, Journey, typeof(QuestStepLeg));
        foreach (var caller in new[] { Hunt, Journey })
        {
            Requires(caller, typeof(ShotLedger), nameof(ShotLedger.CanAim), nameof(ShotLedger.EndedWithNoBolt),
                nameof(ShotLedger.NoteNoBolt), nameof(ShotLedger.IsDropped), nameof(ShotLedger.NoteDamage));
            Requires(caller, typeof(ProjectilesInFlight.Cast), nameof(ProjectilesInFlight.Cast.NoteHit));
            Requires(caller, Journey, nameof(Skirmish.Blocked), nameof(Skirmish.SpotRound));
            Requires(caller, typeof(ProjectilesInFlight), nameof(ProjectilesInFlight.Enter));
        }

        Requires(typeof(WarBoltPick), typeof(ActionApi), nameof(ActionApi.HandsAwaitReady), nameof(ActionApi.HandsBusySeconds));
        Requires(Hunt, typeof(CastRequest), "set_" + nameof(CastRequest.ProjectileView));
        Requires(typeof(WarBoltPick), typeof(ShotLedger), nameof(ShotLedger.CanFollow));
        Requires(typeof(CastAttempt), typeof(ShotLedger), nameof(ShotLedger.CanAim));
        Requires(Journey, typeof(WarBoltPick), nameof(WarBoltPick.MagicBeforeCast));
        Requires(Hunt, typeof(CastAttempt), nameof(CastAttempt.Start));
    }

    [Fact]
    public void Emergency_line_potions_source_spell_level_and_feedback_have_one_policy()
    {
        foreach (var caller in new[] { Hunt, Guard })
        {
            Requires(caller, typeof(FightEmergency), nameof(FightEmergency.Wanted));
            Requires(caller, typeof(EmergencyDrinks), nameof(EmergencyDrinks.Step));
            Requires(caller, typeof(EmergencyHealing), nameof(EmergencyHealing.Reach), nameof(EmergencyHealing.Choose),
                nameof(EmergencyHealing.Ended));
            Requires(caller, typeof(EmergencyHealing), "get_" + nameof(EmergencyHealing.Selected));
            Requires(caller, typeof(FightDrain), nameof(FightDrain.Start), nameof(FightDrain.StartHeal));
        }

        Owners(typeof(HealPick), nameof(HealPick.ChooseNow), typeof(EmergencyHealing));
        Owners(typeof(HealthDrinks), nameof(HealthDrinks.Emergency), typeof(EmergencyDrinks));
        Owners(typeof(HealthDrinks), nameof(HealthDrinks.Reserve), typeof(HealthDrinks), typeof(FieldHeal)); // one rule keeps the drinks back, behind a cast and behind a kit
        Owners(typeof(FieldHeal), nameof(FieldHeal.Step), Hunt, Guard, typeof(VitalsKeeper), typeof(DeathHandler), typeof(FieldStamina), typeof(FieldHeal)); // the last two for his stamina: in a hunt and in a fight-back, and before a kit that waits for it
        Owners(typeof(FieldHeal), nameof(FieldHeal.KitsUpTo), typeof(SecondWind)); // between fights, for the health he turned into stamina
        Owners(typeof(FieldHeal), nameof(FieldHeal.Choose), typeof(FieldHeal));
        Owners(typeof(EmergencyHealing), nameof(EmergencyHealing.Choose), Hunt, Guard);
        Owners(typeof(FightEmergency), nameof(FightEmergency.SourcePick), typeof(FightEmergency), Hunt, Guard);
        Requires(typeof(EmergencyHealing), typeof(FightHealPick), nameof(FightHealPick.DrainCandidate),
            nameof(FightHealPick.SelfCandidate), nameof(FightHealPick.HealSelfSavesSurer));
        Requires(typeof(EmergencyHealing), typeof(MeasuredHeals), nameof(MeasuredHeals.LandShare), nameof(MeasuredHeals.NoteTry));
        Requires(typeof(EmergencyHealing), typeof(FightDrain), nameof(FightDrain.FitHeal));
        Requires(typeof(AutopilotScenario), Guard, nameof(AutopilotVitalsGuard.Step));
    }

    [Fact]
    public void Skirmish_hosts_cannot_run_a_second_combat_recovery_policy()
    {
        var adapters = new[] { Journey.FullName, typeof(QuestStepLeg).FullName, typeof(TravelLeg).FullName, typeof(HarmHealRun).FullName };
        var policies = new[] { typeof(FireDance), typeof(StaminaDance), typeof(ManaDrinks), typeof(VitalsPolicy), typeof(ManaOrder) };
        var bypasses = Calls.Value.Where(c => adapters.Contains(c.Caller) && policies.Any(p => p.FullName == c.Type)
                // Between fights travel can price a crossing, top off in a lull or pay for an escape.
                && !(c.Caller == typeof(TravelLeg).FullName && c.Member is nameof(StaminaDance.Round)
                    or nameof(StaminaDance.TopOff) or nameof(ManaDrinks.FindForRecall)))
            .Select(c => $"{c.Caller} calls {c.Type}.{c.Member}").Distinct().ToArray();
        Assert.Empty(bypasses);
    }

    [Fact]
    public void Mana_recovery_and_life_magic_use_their_policy_owners()
    {
        foreach (var caller in new[] { Hunt, typeof(WarBoltPick) })
        {
            Requires(caller, typeof(ManaOrder), nameof(ManaOrder.TryManaConversion));
        }

        foreach (var caller in new[] { typeof(FightPicker), typeof(WarBoltPick), typeof(StaminaDance) })
        {
            Requires(caller, typeof(ManaConversionModel), nameof(ManaConversionModel.ExpectedCost));
        }

        Requires(Hunt, typeof(ManaOrder), nameof(ManaOrder.Decide));
        Requires(typeof(ManaOrder), typeof(ManaOrder), nameof(ManaOrder.PressLevelOf), nameof(ManaOrder.BestNetLevel));
        Requires(typeof(StaminaDance), typeof(ManaOrder), nameof(ManaOrder.BestNetLevel));
        Requires(typeof(FireDance), typeof(StaminaDance), nameof(StaminaDance.Next), nameof(StaminaDance.PressHeld));
        Requires(typeof(FireDance), typeof(ManaWayOut), nameof(ManaWayOut.IsLosing));
        Owners(typeof(FireDance), nameof(FireDance.Decide), Hunt);
        Owners(Hunt, nameof(FightScenario.BoltNeedsMana), Hunt, Journey);
        Owners(Hunt, nameof(FightScenario.ManaOrderStep), Hunt, Journey);
        Requires(Journey, Hunt, nameof(FightScenario.RecoveryFor), nameof(FightScenario.ReadRecovery),
            nameof(FightScenario.DrainStep), nameof(FightScenario.RecoveryCastResult));
        Owners(Hunt, nameof(FightScenario.ChooseLife), Hunt, Journey);
        Owners(typeof(LifeThroughRule), nameof(LifeThroughRule.Choose), Hunt);
        Requires(Journey, typeof(LifeStrike), nameof(LifeStrike.Choose));
        Requires(typeof(LifeStrike), typeof(WarBoltPick), nameof(WarBoltPick.TopHarmOther));
        Requires(typeof(FightDrain), typeof(WarBoltPick), nameof(WarBoltPick.TopHarmOther));
        Requires(typeof(CombatAttack), typeof(WarBoltPick), nameof(WarBoltPick.BoltFactor));
    }
}
