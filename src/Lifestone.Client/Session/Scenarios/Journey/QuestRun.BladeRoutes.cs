using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using static Lifestone.Client.Session.Quests.WhisperingBlade;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class QuestRun
{
    private IEnumerable<ActionHandle?> Heart()
    {
        if (!Have(28760))
        {
            foreach (var h in Sequence(Town(42835), Through(28713))) yield return h;
            if (!Have(28772))
                foreach (var h in Fetch(28772)) yield return h;
            foreach (var h in Sequence(ApplyKey(28766, 28772), Fetch(28760))) yield return h;
        }
        foreach (var h in Sequence(Town(42998), Meet(28699, 28760))) yield return h;
    }

    private IEnumerable<ActionHandle?> Karlun()
    {
        foreach (var h in ReadFlags("SirCoretto", "heartofmadness", "Eaterpit")) yield return h;
        if (!Have(29493))
        {
            if (!Flag("SirCoretto"))
            {
                if (!Have(29495))
                {
                    if (!Flag("heartofmadness"))
                    {
                        if (!Have(29492))
                        {
                            if (!Flag("Eaterpit"))
                                foreach (var h in Sequence(Town(42998), Meet(28699), Through(29500), Meet(29488, stamp: "Eaterpit"))) yield return h;
                            foreach (var h in Sequence(Town(42998), Through(29496), Boss(30937, 29492))) yield return h;
                        }
                        foreach (var h in Sequence(Fort(), Meet(29488, 29492, "heartofmadness"))) yield return h;
                    }
                    foreach (var h in Sequence(Town(42998), Through(29498), Boss(29490, 29495))) yield return h;
                }
                foreach (var h in Sequence(Fort(), Meet(29488, 29495, "SirCoretto"))) yield return h;
            }
            else
                foreach (var h in Fort()) yield return h;

            foreach (var h in Sequence(Through(29502), Boss(29489, 29493))) yield return h;
        }
        foreach (var h in Sequence(Town(42998), Meet(28699, 29493))) yield return h;
    }

    private IEnumerable<ActionHandle?> Marauder()
    {
        if (!Have(28827))
            foreach (var h in Sequence(Town(42998), Meet(28699), Through(29361), Boss(28829, 28827))) yield return h;
        foreach (var h in Sequence(Town(42998), Meet(28699, 28827))) yield return h;
    }

    private IEnumerable<ActionHandle?> Shade()
    {
        if (!Have(73083))
        {
            foreach (var h in Sequence(ReadFlags("ShadeIronStarted"), Ayan())) yield return h;
            if (!Flag("ShadeIronStarted"))
                foreach (var h in Meet(32684, stamp: "ShadeIronStarted")) yield return h;
            foreach (var h in Sequence(Through(32685), Boss(70975, 73081), ApplyKey(73082, 73081, 73083))) yield return h;
        }
        foreach (var h in Sequence(Ayan(), Meet(32684, 73083))) yield return h;
    }

    private IEnumerable<ActionHandle?> Chapterhouse()
    {
        if (!Have(87529))
        {
            foreach (var h in ReadFlags("DardantesWorkshop_Flag")) yield return h;
            if (!Flag("DardantesWorkshop_Flag"))
                foreach (var h in Sequence(Ayan(), Meet(32991, stamp: "DardantesWorkshop_Flag"))) yield return h;
            foreach (var h in Sequence(Town(42835), Through(32996), Boss(87530, 32989),
                Ring(32989, "SummoningAdepts_Flag"), Through(87533), Through(87534), Boss(87531, 87529))) yield return h;
        }
        foreach (var h in Sequence(Ayan(), Meet(32991, 87529))) yield return h;
    }

    private IEnumerable<ActionHandle?> Sanctum()
    {
        if (!Have(33192))
        {
            foreach (var h in ReadFlags("PheraionsSanctum_Flag")) yield return h;
            if (!Flag("PheraionsSanctum_Flag"))
                foreach (var h in Sequence(House(), Meet(33187, stamp: "PheraionsSanctum_Flag"))) yield return h;

            foreach (var h in Sequence(Ayan(), Through(33255), Boss(33188, 33189), ApplyKey(33191, 33189),
                PickUpFromContainer(BladeStep(QuestStepKind.PickUp, 33191, 33192)))) yield return h;
        }
        foreach (var h in Sequence(House(), Meet(33187, 33192))) yield return h;
    }

    private IEnumerable<ActionHandle?> Grael()
    {
        foreach (var h in ReadFlags("AltarNest_Flag", "TrackingGraelWhiteSpear_Start")) yield return h;
        if (!Have(33501))
        {
            if (!Flag("AltarNest_Flag"))
            {
                if (!Have(33500))
                {
                    if (!Flag("TrackingGraelWhiteSpear_Start"))
                        foreach (var h in Sequence(House(), Meet(33499, stamp: "TrackingGraelWhiteSpear_Start"))) yield return h;
                    foreach (var h in Sequence(Town(42839), Boss(33513, 33500))) yield return h;
                }
                foreach (var h in Sequence(House(), Meet(33499, 33500, "AltarNest_Flag"))) yield return h;
            }
            foreach (var h in Sequence(Town(42815), Through(15183), Through(32058), Through(33516), Boss(33514, 33501))) yield return h;
        }
        foreach (var h in Sequence(House(), Meet(33499, 33501, "CanPickupSilveranToken"))) yield return h;
        Remember(Progress(BladeStage.Grael));
        Log("whispering-blade: Vargol hand-in confirmed, Altar Nest closed. ACE base award 98000000 XP");
        foreach (var h in Until(() => Have(33484), AfterSeconds)) yield return h;
        if (!Have(33484)) Stop("blade:orb", "Final hand-in accepted but the Chapterhouse Recall Orb is missing");
    }

    private IEnumerable<ActionHandle?> SilveranReward(bool exchange)
    {
        var skills = new SilveranSkills(S);
        var pick = Choose(skills);
        var owned = Weapons.Where(w => Have(w.Weapon)).ToArray();
        if (owned.Length > 1) Stop("blade:ambiguous", "Multiple Silveran weapons held");
        var old = owned.FirstOrDefault();
        var pending = Weapons.FirstOrDefault(w => Have(w.Ingot));
        if (pending is null && old is not null && (!exchange || pick?.Skill == old.Skill))
        {
            Remember(Build(skills), how: QuestTimers.HowItem);
            yield break;
        }

        if (PackView.MainPackFree(S.State) < 2) Stop("blade:room", "Need space for a token and the replacement");
        if (pending is null)
        {
            foreach (var h in House()) yield return h;
            if (!Have(Currency))
            {
                var token = Weapons.FirstOrDefault(w => Have(w.Token))?.Token;
                if (token is null && old is not null)
                {
                    if (!exchange || pick is null) Stop("blade:respec", "No compatible replacement");
                    // Check the replacement before surrendering the only weapon.
                    foreach (var h in Visit(41731)) yield return h;
                    var vendor = NearestOfWcid(41731);
                    if (vendor == 0) Stop("blade:quartermaster", "Quartermaster missing");
                    var open = new VendorOpenResult();
                    foreach (var h in VendorCounter.Open(S, vendor, open, Until, AfterSeconds)) yield return h;
                    if (!VendorCounter.OffersForToken(S.State.Vendor, vendor, pick!.Ingot, Currency, out _))
                        Stop("blade:stock", "Replacement not offered for one token");
                    var copies = HeldOf(old!.Weapon).ToArray();
                    if (copies.Length != 1 || Wardrobe.For(S.State).IsPinned(copies[0]))
                        Stop("blade:protected", "No unique unpinned Silveran weapon");
                    if (WornGuid(copies[0]))
                    {
                        foreach (var h in PeaceMode()) yield return h;
                        yield return S.Actions.Unwield(copies[0], ActSource);
                        if (WornGuid(copies[0])) Stop("blade:unwield", old.Name);
                    }
                    token = old.Weapon;
                }
                if (token is null)
                {
                    if (!Flag("CanPickupSilveranToken") || Flag("PlayerReceivedWhisperingBladeToken"))
                        Stop("blade:no-token", "No claim remaining. Preserve completion.");
                    token = pick?.Token ?? 33509;
                    foreach (var h in Sequence(Visit(33509), PickUpFloor(BladeStep(QuestStepKind.PickUp, 0, token.Value)))) yield return h;
                }
                foreach (var h in Meet(32992, token.Value)) yield return h;
                foreach (var h in Until(() => Have(Currency), AfterSeconds)) yield return h;
                if (!Have(Currency)) Stop("blade:exchange", "No Whispering Blade Token from Eddred");
            }
            if (pick is null)
            {
                Log("whispering-blade: no trained Silveran skill, retaining token");
                Remember(Build(skills), how: QuestTimers.HowItem);
                yield break;
            }

            Log($"whispering-blade: {pick.Name} for skill {pick.Skill}, base {skills.Base(pick.Skill)}");
            foreach (var h in Visit(41731)) yield return h;
            foreach (var h in BuyStep(BladeStep(QuestStepKind.Buy, 41731, pick.Ingot) with { Count = 1 }, Currency)) yield return h;
            pending = pick;
        }

        var ingot = InPack(pending.Ingot).FirstOrDefault();
        if (ingot == 0) Stop("blade:ingot", pending.Name);
        yield return S.Actions.Use(ingot, ActSource);
        foreach (var h in Until(() => Have(pending.Weapon) && !InPack(pending.Ingot).Contains(ingot), AfterSeconds)) yield return h;
        if (!Have(pending.Weapon) || InPack(pending.Ingot).Contains(ingot)) Stop("blade:weapon", pending.Name);
        Remember(Build(skills), how: QuestTimers.HowItem);
    }
}
