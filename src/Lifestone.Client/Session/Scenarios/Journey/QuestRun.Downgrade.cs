using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// A downgrade quest's own checks (<see cref="Quest.Downgrades"/>, <see cref="DowngradeSkills"/>; docs/session.md section 80, "Downgrading a skill"): before any walk, the refusals by name that change nothing; the gem's use and the
/// server's answer to it; and the done check, the class one step lower with the credits and the experience back.
/// </summary>
public sealed partial class QuestRun
{
    /// <summary>WeenieErrorWithString Your_SkillIsAlreadyUntrained (<c>WeenieErrorWithString.cs</c>).</summary>
    public const uint GemUntrainedCode = 0x04D4;

    /// <summary>WeenieErrorWithString CannotLowerSkillWhileWieldingItem.</summary>
    public const uint GemWieldingCode = 0x04D5;

    /// <summary>WeenieError YouFailToAlterSkill.</summary>
    public const uint GemFailedCode = 0x04D0;

    /// <summary>WeenieErrorWithString Your_SkillMustBeTrained.</summary>
    public const uint GemNotTrainedCode = 0x04D1;

    /// <summary>WeenieErrorWithString NotEnoughSkillCreditsToSpecialize.</summary>
    public const uint GemCreditsCode = 0x04D2;

    /// <summary>WeenieErrorWithString TooManyCreditsInSpecializedSkills.</summary>
    public const uint GemTooManyCode = 0x04DA;

    private static readonly uint[] GemRefusalCodes = [GemUntrainedCode, GemWieldingCode, GemFailedCode, GemNotTrainedCode, GemCreditsCode, GemTooManyCode];

    /// <summary>ACE's WieldRequirement Skill, RawSkill and Training: the kinds <c>SkillAlterationDevice.CheckWieldRequirement</c> blocks a lowering for.</summary>
    private static readonly int[] SkillWieldKinds = [1, 2, 8];

    private (uint Class, int Credits, long Xp, uint Spent, int Cost, uint Base)? _downgradeBefore;

    /// <summary>The metres from a portal's drop point within which a portal inside one landblock is read as taken (the Inner Sanctum's drop 0x5D480183: ACE places her at the point).</summary>
    public const float DropArrivalMetres = 3f;

    private DowngradeHerb? _herb;

    /// <summary>
    /// The checks before any walk. Refused by name, nothing sent: the skill untrained (<c>downgrade:untrained</c>); trained and in ACE's AlwaysTrained (<c>downgrade:always-trained</c>: the gem only refunds its experience);
    /// specialised by an augmentation (<c>downgrade:augmentation</c>: likewise); a quest she may still run needs it (<c>downgrade:still-needed</c>: a roll's skill or a <c>needs_skill</c>); a worn item asks it to be wielded
    /// (<c>downgrade:wielding</c>, ACE's <c>CheckWieldedItems</c>); her level under the Guardian's (<c>downgrade:too-young</c>, his category 7 level test); no travel place holds the Guardian (<c>downgrade:no-route</c>); a herb to buy
    /// and no travel place holds its vendor (<c>downgrade:no-herb-seller</c>), or her coin and notes short of the herbs (<c>downgrade:purse-short</c>). Begun inside the temple, the run starts at the walk to the Inner Sanctum.
    /// </summary>
    private IEnumerable<ActionHandle?> DowngradeReady()
    {
        if (_quest.Downgrades is not { } down || Failure is not null)
        {
            yield break;
        }

        Stage = "start:downgrade";
        var name = down.Name;
        if (S.SkillTable is not { } skills || !skills.TryGetSkill(down.Skill, out var entry))
        {
            Stop("skill:no-tables", $"TODO(quest-skill-tables): the session has no SkillTable to price {name}'s refund: nothing changed");
            yield break;
        }

        var q = S.State.Self.Qualities;
        Require(Verify(q.IsKnown, "downgrade: the character's description has not arrived: her skills are unknown"), "downgrade: unread");
        q.TryGetSkill(down.Skill, out var held);
        var specialised = held.AdvancementClass >= SkillRules.SpecializedClass;
        if (held.AdvancementClass < SkillRules.TrainedClass)
        {
            Refuse("downgrade:untrained", AutopilotPlain.SkillNotTrained(name), "nothing to lower");
            yield break;
        }

        if (!specialised && DowngradeSkills.AlwaysTrained.Contains(down.Skill))
        {
            Refuse("downgrade:always-trained", AutopilotPlain.CannotUntrain(name), "ACE Player.AlwaysTrained: the gem keeps it trained and only refunds its experience");
            yield break;
        }

        if (specialised && DowngradeSkills.AugmentationOf.TryGetValue(down.Skill, out var augmentation) && q.TryGetInt(augmentation, out var aug) && aug > 0)
        {
            Refuse("downgrade:augmentation", AutopilotPlain.SpecialisedByAugmentation(name), string.Create(CultureInfo.InvariantCulture, $"PropertyInt {augmentation} is {aug} (ACE IsSkillSpecializedViaAugmentation): the gem keeps it specialised"));
            yield break;
        }

        var timers = Context.QuestTimersInUse;
        if (QuestCatalog.For(S.State.Policy.Role).FirstOrDefault(other => other.Downgrades is null && QuestMaterials.StillToRun(other, timers)
            && (other.Steps.Any(st => st.RecipeSkill == down.Skill) || other.NeedsSkill?.Skill == down.Skill)) is { } job)
        {
            Refuse("downgrade:still-needed", AutopilotPlain.SkillStillNeeded(name, job.Name), $"the quest {job.Key} may still run (its timers) and rolls on {name} or needs it");
            yield break;
        }

        foreach (var worn in S.State.Self.Inventory.Equipped)
        {
            if (!S.State.Appraisals.TryGet(worn.Guid, out _))
            {
                var look = S.Actions.Identify(worn.Guid, ActionSource.Host);
                yield return look;
            }

            if (S.State.Appraisals.TryGet(worn.Guid, out var a) && WieldNeeds(a, down.Skill))
            {
                var itemName = S.State.Objects.TryGet(worn.Guid, out var o) ? o.Weenie.Name : a.Name ?? "item";
                Refuse("downgrade:wielding", AutopilotPlain.WieldsItemNeeding(itemName, name), string.Create(CultureInfo.InvariantCulture, $"0x{worn.Guid:X8} asks {name} to be wielded (ACE CannotLowerSkillWhileWieldingItem)"));
                yield break;
            }
        }

        var way = down.Way;
        if (q.Level < way.MinLevel)
        {
            Refuse("downgrade:too-young", AutopilotPlain.GuardianRefuses(way.Guardian.Name, way.TooYoung), string.Create(CultureInfo.InvariantCulture, $"level {q.Level}: the Guardian's category 7 level test turns away 1 to {way.MinLevel - 1} ({way.Source})"));
            yield break;
        }

        var here = S.State.Self.Position?.CellId >> 16 ?? 0;
        var inside = here == way.Drop.Cell >> 16;
        var guardian = way.GuardianAt.Cell >> 16;
        if (!inside && !SamePlace(here, guardian) && PlaceKey(guardian) is null)
        {
            Refuse("downgrade:no-route", AutopilotPlain.NoWayTo(DowngradeSkills.Temple), string.Create(CultureInfo.InvariantCulture, $"TODO(temple-route): no travel place holds the {way.Guardian.Name}'s landblock 0x{guardian:X4}, and no route is guessed: the hand file has none, and the quest place temple-guardian was not supplied (tools\\auto-ground.ps1 -Place, read through {Grounds.GeneratedGrounds.Option}; docs/session.md section 217.8)"));
            yield break;
        }

        var lacking = inside ? [] : way.Herbs.Where(h => CountHeld(h.Herb.Wcid!.Value) == 0).ToArray();
        var vendor = way.VendorStop.Cell >> 16;
        if (lacking.Length > 0 && !SamePlace(here, vendor) && PlaceKey(vendor) is null)
        {
            Refuse("downgrade:no-herb-seller", AutopilotPlain.NoWayToHerbs(way.Vendor.Name), string.Create(CultureInfo.InvariantCulture, $"{lacking.Length} herbs to buy, and no travel place holds {way.Vendor.Name}'s landblock 0x{vendor:X4}"));
            yield break;
        }

        var herbsCost = (long)lacking.Length * way.HerbPrice;
        var purse = PurseNotes.Read(S.State);
        if (lacking.Length > 0 && purse.Coin >= 0 && purse.Coin + purse.NotesWorth < herbsCost)
        {
            Refuse("downgrade:purse-short", AutopilotPlain.HerbsCostMore(lacking.Length, herbsCost, purse.Coin + purse.NotesWorth), string.Create(CultureInfo.InvariantCulture, $"{lacking.Length} herbs at {way.HerbPrice} each ({way.Source}); coin {purse.Coin}, notes {purse.NotesWorth}"));
            yield break;
        }

        Log(string.Create(CultureInfo.InvariantCulture, $"downgrade: the way in: {(inside ? "she stands inside the temple already" : $"{way.Herbs.Count - lacking.Length} of {way.Herbs.Count} herbs held, {lacking.Length} to buy from {way.Vendor.Name} at {way.HerbPrice} each ({herbsCost}; coin {purse.Coin}, notes {purse.NotesWorth})")}; the {way.Guardian.Name} at 0x{way.GuardianAt.Cell:X8} ({PlaceKey(guardian) ?? "no place"}); his teleport to 0x{way.Drop.Cell:X8}; the {way.Sanctum.Name} at 0x{way.SanctumAt.Cell:X8} to 0x{way.SanctumDrop.Cell:X8}"));
        if (lacking.Length > 0)
        {
            Say(AutopilotPlain.BuysHerbs(lacking.Length, way.Vendor.Name, herbsCost, way.Guardian.Name));
        }

        if (inside && _quest.Steps.Select((st, i) => (st, i)).FirstOrDefault(t => t.st.Kind == QuestStepKind.Go && t.st.Target?.Wcid == way.Sanctum.Wcid) is { st: not null } sanctum && _first < sanctum.i)
        {
            // At the far end of the portal, resume with its arrival check.
            _first = AtPortalDrop(way.SanctumDrop) ? sanctum.i + 1 : sanctum.i;
            Log(string.Create(CultureInfo.InvariantCulture, $"quest: resume: she stands in the temple's landblock 0x{here:X4}: the run starts at step {_first} ({_quest.Steps[_first].What})"));
        }

        var cost = specialised ? entry!.SpecializedCost - entry.TrainedCost : entry!.TrainedCost; // ACE passes UpgradeCostFromTrainedToSpecialized (SpecializedCost - TrainedCost, SkillBase.cs) or TrainedCost
        _ = SkillRules.TryBase(q, down.Skill, entry.Formula, entry.MinLevel, out var baseNow);
        KeepTempleHerbs(true);
        _downgradeBefore = (held.AdvancementClass, q.AvailableSkillCredits, q.AvailableExperience, held.Experience, cost, baseNow);
        Log(string.Create(CultureInfo.InvariantCulture, $"downgrade: check before: {name} {ClassWord(held.AdvancementClass)} base {baseNow} ranks {held.Ranks} experience spent {held.Experience:N0}; credits {q.AvailableSkillCredits}, unassigned {q.AvailableExperience:N0}; the gem lowers it to {ClassWord(held.AdvancementClass - 1)} for {cost} credits and {held.Experience:N0} experience back ({down.Source})"));
        Say(AutopilotPlain.DowngradesSkill(name, ClassWord(held.AdvancementClass), ClassWord(held.AdvancementClass - 1), DowngradeSkills.Temple, cost, held.Experience));
    }

    /// <summary>The go to the herb vendor when she holds every herb already: no walk.</summary>
    private bool HerbGoNotNeeded(QuestStep step) =>
        _quest.Downgrades?.Way is { } way && step.Target?.Wcid == way.Vendor.Wcid && step.Place == way.VendorStop && way.Herbs.All(h => CountHeld(h.Herb.Wcid!.Value) > 0);

    private IEnumerable<ActionHandle?> HerbGoSkipped(QuestStep step)
    {
        Log($"go: {step.What}: every herb the Guardian may ask for is held: no walk");
        _read = "via=none herbs=held";
        yield break;
    }

    /// <summary>A herb buy whose herb she holds: not bought, since the Guardian takes one.</summary>
    private bool HerbHeld(QuestStep step) =>
        _quest.Downgrades is { } down && step.Item?.Wcid is { } herb && down.Way.Herbs.Any(h => h.Herb.Wcid == herb) && CountHeld(herb) > 0;

    private IEnumerable<ActionHandle?> HerbNotBought(QuestStep step)
    {
        Log(string.Create(CultureInfo.InvariantCulture, $"buy: {step.Item!.Name} ({step.Item.Wcid}) is held ({CountHeld(step.Item.Wcid!.Value)}): not bought"));
        _read = "bought=0 held=yes";
        yield break;
    }

    /// <summary>
    /// The Guardian's talk: check (he is in reach), act (his Use), check (his line). His category 23 line names one herb by its essence and stamps it, the one his give takes; under his level he says his category 22 line
    /// (<c>downgrade:too-young</c>). He is used once more when he says nothing; a line naming no herb of the table is <c>downgrade:herb-unknown</c>, and a herb not held <c>downgrade:herb-not-held</c>.
    /// </summary>
    private IEnumerable<ActionHandle?> GuardianTalk(QuestStep step, long stepMark)
    {
        var way = _quest.Downgrades!.Way;
        uint npc = 0;
        string? said = null;
        for (var attempt = 0; attempt < 2 && said is null; attempt++)
        {
            if (attempt == 1)
            {
                Recoveries++;
                Log($"recovery=talk-again: no line from the {way.Guardian.Name} {AfterSeconds:0} s after the Use; using him once more");
            }

            foreach (var h in Approach(way.Guardian.Wcid!.Value, way.Guardian.Name, g => npc = g)) { yield return h; }

            var mark = S.State.Chat.Total;
            var use = S.Actions.Use(npc, ActSource);
            yield return use;
            string? Line() => LinesSince(mark).Select(l => l.Text).LastOrDefault(t => t.Contains(way.Ask, StringComparison.Ordinal) || t.StartsWith(way.TooYoung, StringComparison.Ordinal));
            foreach (var h in Until(() => Line() is not null, AfterSeconds)) { yield return h; }

            said = Line();
            Log($"talk: Use {way.Guardian.Name} (0x{npc:X8}): {Describe(use)}; his line: {(said is null ? "none" : "'" + said + "'")}");
        }

        if (said is null)
        {
            Stop("talk:no-reply", $"the {way.Guardian.Name} said neither '{way.Ask}' nor '{way.TooYoung}' after two uses{Said(stepMark)}");
            yield break;
        }

        if (said.StartsWith(way.TooYoung, StringComparison.Ordinal))
        {
            Refuse("downgrade:too-young", AutopilotPlain.GuardianRefuses(way.Guardian.Name, said), $"his category 22 line at level {S.State.Self.Qualities.Level}");
            yield break;
        }

        if (way.Named(said) is not { } herb)
        {
            Stop("downgrade:herb-unknown", $"TODO(temple-herb-line): the {way.Guardian.Name}'s line '{said}' names no herb of the table ({way.Source})");
            yield break;
        }

        if (CountHeld(herb.Herb.Wcid!.Value) == 0)
        {
            Stop("downgrade:herb-not-held", $"the {way.Guardian.Name} asks for the essence of {herb.Essence}, {herb.Herb.Name} ({herb.Herb.Wcid}), and the pack holds none");
            yield break;
        }

        _herb = herb;
        Say(AutopilotPlain.GuardianAsks(way.Guardian.Name, herb.Herb.Name));
        _read = string.Create(CultureInfo.InvariantCulture, $"replied=yes herb={herb.Herb.Wcid} essence={herb.Essence}");
    }

    /// <summary>
    /// The give of the herb he named: check (the herb held, he in reach), act (one Give), check (the herb gone, his accepted line, then his teleport: her body present in the temple's landblock). His wrong-herb line is
    /// <c>downgrade:wrong-herb</c>; no arrival is <c>downgrade:no-teleport</c>.
    /// </summary>
    private IEnumerable<ActionHandle?> HerbGive(QuestStep step)
    {
        var way = _quest.Downgrades!.Way;
        if (_herb is not { } herb)
        {
            Stop("downgrade:no-herb-named", "the give runs before the Guardian named a herb (his talk is the step before)");
            yield break;
        }

        var wcid = herb.Herb.Wcid!.Value;
        var itemGuid = InPack(wcid).FirstOrDefault();
        Require(Verify(itemGuid != 0, $"give: the pack holds no {herb.Herb.Name} ({wcid})"), "give: no item");
        uint npc = 0;
        foreach (var h in Approach(way.Guardian.Wcid!.Value, way.Guardian.Name, g => npc = g)) { yield return h; }

        var heldBefore = CountHeld(wcid);
        var mark = S.State.Chat.Total;
        var give = S.Actions.Give(npc, itemGuid, 1, ActSource);
        yield return give;
        var goal = step.Place!.Cell >> 16;
        bool Accepted() => QuestReads.Replied(S.State.Chat, mark, way.Accepted);
        bool Wrong() => QuestReads.Replied(S.State.Chat, mark, way.Wrong);
        bool Inside() => S.State.Self.Position is { } at && at.CellId >> 16 == goal && S.State.Self.Travel == SelfTravel.Present;
        foreach (var h in Until(() => Wrong() || Inside(), PortalSeconds)) { yield return h; }

        var taken = CountHeld(wcid) < heldBefore;
        Log(string.Create(CultureInfo.InvariantCulture, $"give: {herb.Herb.Name} (0x{itemGuid:X8}) to the {way.Guardian.Name} (0x{npc:X8}): {Describe(give)}; check after: taken={Yes(taken)} accepted={Yes(Accepted())} wrong={Yes(Wrong())} inside={Yes(Inside())} at 0x{S.State.Self.Position?.CellId ?? 0:X8}{Said(mark)}"));
        if (Wrong())
        {
            var line = LinesSince(mark).Select(l => l.Text).Last(t => t.Contains(way.Wrong, StringComparison.Ordinal));
            Refuse("downgrade:wrong-herb", AutopilotPlain.GuardianRefuses(way.Guardian.Name, line), $"he did not ask for {herb.Herb.Name}, the essence of {herb.Essence} (his category 13 line)");
            yield break;
        }

        if (!Inside())
        {
            Stop("downgrade:no-teleport", string.Create(CultureInfo.InvariantCulture, $"no arrival in landblock 0x{goal:X4} {PortalSeconds:0} s after the give (taken={Yes(taken)}, accepted={Yes(Accepted())}){Said(mark)}"));
            yield break;
        }

        Say(AutopilotPlain.InsideTemple(DowngradeSkills.Temple, way.Sanctum.Name));
        _read = string.Create(CultureInfo.InvariantCulture, $"taken={Yes(taken)} replied={Yes(Accepted())} at=0x{S.State.Self.Position?.CellId ?? 0:X8}");
    }

    /// <summary>A portal inside one landblock is taken: her body left the cell it stood in for the drop's cell, or for a point within <see cref="DropArrivalMetres"/> of the drop.</summary>
    private bool ArrivedWithin(QuestPlace drop, uint cellBefore) =>
        S.State.Self.Position is { } now && now.CellId != cellBefore && AtPortalDrop(drop);

    private bool AtPortalDrop(QuestPlace drop) =>
        S.State.Self.Position is { } now
        && (now.CellId == drop.Cell || (drop.Point is { } p && now.CellId >> 16 == drop.Cell >> 16 && Vector3.Distance(now.Frame.Origin, p) <= DropArrivalMetres));

    /// <summary>
    /// The gem's use, of a downgrade or of a specialize quest: check (the gem held), act (its Use), check (the gem's question, or ACE's answer to a gem it will not use; <c>SkillAlterationDevice.VerifyRequirements</c>). The confirm step
    /// after it answers the question. A refusal ends the quest by its name, and the gem stays in the pack.
    /// </summary>
    private IEnumerable<ActionHandle?> GemUse(QuestSkillGem change, long stepMark)
    {
        var word = change.Word;
        var gem = InPack(change.Gem.Wcid!.Value).FirstOrDefault();
        Require(Verify(gem != 0, $"{word}: the pack holds no {change.Gem.Name}"), $"{word}: no gem");
        if (_specializeBefore is { } start)
        {
            _specializeBefore = start with { Credits = S.State.Self.Qualities.AvailableSkillCredits }; // read again: a level gained on the way there gives credits of its own
        }

        var mark = S.State.Chat.Total;
        bool Asked() => S.State.PendingConfirmations.Any(c => c.Text.Contains(change.Question, StringComparison.Ordinal));
        uint Refused() => LinesSince(mark).Where(l => l.Kind == ChatKind.WeenieError).Select(l => l.ChatType).FirstOrDefault(c => GemRefusalCodes.Contains(c));
        var use = S.Actions.Use(gem, ActSource);
        yield return use;
        foreach (var h in Until(() => Asked() || Refused() != 0 || use.Outcome is { Kind: ActionOutcomeKind.ServerError }, AfterSeconds)) { yield return h; }

        var code = Refused() is var said and not 0 ? said : use.Outcome is { Kind: ActionOutcomeKind.ServerError } e ? e.Code : 0;
        Log(string.Create(CultureInfo.InvariantCulture, $"{word}: act: use {change.Gem.Name} (0x{gem:X8}): {Describe(use)}; check after: question={Yes(Asked())} error=0x{code:X4}{Said(mark)}"));
        switch (code)
        {
            case GemUntrainedCode:
                Refuse($"{word}:untrained", AutopilotPlain.SkillNotTrained(change.Name), "the server says it is untrained already");
                yield break;
            case GemNotTrainedCode:
                Refuse($"{word}:untrained", AutopilotPlain.SkillNotTrained(change.Name), "the server says it must be trained (Your_SkillMustBeTrained)");
                yield break;
            case GemWieldingCode:
                Refuse($"{word}:wielding", AutopilotPlain.WieldsSomethingNeeding(change.Name), "the server says a wielded item needs it (CannotLowerSkillWhileWieldingItem)");
                yield break;
            case GemCreditsCode:
                Refuse($"{word}:credits", AutopilotPlain.SpecializingRefusedCredits(change.Name), "the server says the credits are too few (NotEnoughSkillCreditsToSpecialize)");
                yield break;
            case GemTooManyCode:
                Refuse($"{word}:too-many", AutopilotPlain.TooManySpecialized(change.Name), "the server says the specialized skills hold too many credits (TooManyCreditsInSpecializedSkills)");
                yield break;
            case GemFailedCode:
                Stop($"{word}:failed", $"the server failed to alter {change.Name} (YouFailToAlterSkill)");
                yield break;
        }

        if (!Asked())
        {
            Stop($"{word}:no-question", $"no question came {AfterSeconds:0} s after the use of {change.Gem.Name}{Said(stepMark)}");
        }

        _read = "gem=used question=yes";
    }

    /// <summary>The done check: the class one step lower, the ranks 0, the credits up by the SkillTable's cost and the experience spent back in her unassigned experience (ACE <c>RefundXP</c>).</summary>
    private IEnumerable<ActionHandle?> DowngradeDone()
    {
        var down = _quest.Downgrades!;
        if (_downgradeBefore is not { } before)
        {
            Stop("downgrade:unread", "the check before was not made");
            yield break;
        }

        bool Lowered(out SkillDesc now)
        {
            var q = S.State.Self.Qualities;
            var read = q.TryGetSkill(down.Skill, out now);
            var cls = read ? now.AdvancementClass : SkillRules.UntrainedClass;
            return cls == before.Class - 1 && now.Ranks == 0 && q.AvailableSkillCredits >= before.Credits + before.Cost && q.AvailableExperience >= before.Xp + before.Spent;
        }

        foreach (var h in Until(() => Lowered(out _), AfterSeconds)) { yield return h; }

        QuestDone = Lowered(out var after);
        var qa = S.State.Self.Qualities;
        var baseAfter = S.SkillTable is { } t && t.TryGetSkill(down.Skill, out var entry) && SkillRules.TryBase(qa, down.Skill, entry!.Formula, entry.MinLevel, out var b) ? b : 0u;
        _timer = "none";
        Log(string.Create(CultureInfo.InvariantCulture, $"downgrade: check after: {down.Name} {ClassWord(before.Class)} -> {ClassWord(after.AdvancementClass)}, base {before.Base} -> {baseAfter}, ranks {after.Ranks}; credits {before.Credits} -> {qa.AvailableSkillCredits} (want +{before.Cost}); unassigned {before.Xp:N0} -> {qa.AvailableExperience:N0} (want +{before.Spent:N0}): done={Yes(QuestDone)}; nothing recorded (no timer)"));
        if (!QuestDone)
        {
            Stop("downgrade:not-seen", $"{down.Name} did not read one step lower with its credits and experience back {AfterSeconds:0} s after the answer");
            yield break;
        }

        KeepTempleHerbs(false);
        Say(AutopilotPlain.SkillDowngraded(down.Name, ClassWord(after.AdvancementClass), before.Cost, before.Spent));
        if (MageTemplate.ClimberCreationOrder.Contains(down.Skill) || down.Skill is MageTemplate.WarMagic or MageTemplate.LifeMagic or MageTemplate.Alchemy)
        {
            // docs/autopilot-rules.md, "Downgrading a skill": her climb may train it or buy its ranks again.
            Log($"downgrade: {down.Name} is a skill her own climb trains or raises: her next level-ups may train it or buy its ranks again");
        }
    }

    private void KeepTempleHerbs(bool pending)
    {
        var timers = Context.QuestTimersInUse;
        if (!timers.SetTempleHerbsPending(pending)) return;
        Log(pending ? "Temple herbs reserved until the skill refund is confirmed." : "Temple herb reservation released after the skill refund.");
        if (Context.QuestStore is { } store)
        {
            try { timers.Save(store); }
            catch (IOException e) { Warn("temple herbs", $"The reservation changed in memory only: {e.Message}"); }
        }
    }

    /// <summary>The warden's weekly limit refused her: his line on the HUD.</summary>
    private void SayWardenWaits()
    {
        if (_quest.Downgrades is not null && _failName == "talk:on-timer" && _quest.Giver is { } warden)
        {
            var line = LinesSince(_lastStepMark).LastOrDefault(l => l.Text.StartsWith(DowngradeSkills.Wait, StringComparison.Ordinal)).Text;
            Say(AutopilotPlain.WardenWaits(warden.Name, line ?? DowngradeSkills.Wait));
        }
    }

    private void Refuse(string name, string sentence, string why)
    {
        Say(sentence);
        Stop(name, $"{sentence} ({why}); nothing changed");
    }

    private static bool WieldNeeds(Appraisal a, uint skill) =>
        (a.Int(AppraisalIds.WieldType) is { } t1 && SkillWieldKinds.Contains(t1) && a.Int(AppraisalIds.WieldSkill) == (int)skill)
        || (a.Int(AppraisalIds.WieldType2) is { } t2 && SkillWieldKinds.Contains(t2) && a.Int(AppraisalIds.WieldSkill2) == (int)skill);

    private static string ClassWord(uint advancementClass) => advancementClass switch
    {
        >= SkillRules.SpecializedClass => "specialized",
        SkillRules.TrainedClass => "trained",
        _ => "untrained",
    };
}
