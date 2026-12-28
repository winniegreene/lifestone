using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>The skill the quest's own station buys at the forge, before a roll that can lose what the hunt brought (docs/session.md section 131).</summary>
public sealed class QuestRollWorthTests
{
    /// <summary>
    /// Where a lost roll has a price the forge raises the skill to the roll's worth, on the skill as it stands there, and never rolls under the floor for a cheap loss. With no price it raises to the chance casts are planned at.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(null)]
    [InlineData(20_000_000.0)]
    [InlineData(1_000.0)]
    public void The_forge_raises_the_rolls_skill_to_its_worth(double? lost)
    {
        const uint Alchemy = MageTemplate.Alchemy;
        const string Key = "atlan-sword";
        using var dats = DatSet.Open();
        var (table, skills) = (XpTableData.Load(dats), SkillTableData.Load(dats));
        var roll = QuestCatalog.Get(Key).Steps.Single(s => s.RecipeSkill is not null) with { Index = 0 };
        var rig = new QuestRig(level: 60) { XpTable = table, SkillTable = skills };
        rig.PackItem(0x80000601, roll.Item!.Wcid!.Value, roll.Item.Name);
        rig.PackItem(0x80000602, roll.Target!.Wcid!.Value, roll.Target.Name);
        var state = rig.R.H.State;
        state.Policy = Policies.Swordsman();
        byte sequence = 90;
        const int Held = 20;
        var ranks = Held;
        void Stands() => rig.R.Raw(AceWireWriters.PrivateUpdateSkill(++sequence, new AceSkill(Alchemy, (ushort)ranks, SkillRules.TrainedClass, table.TrainedSkillXpList[ranks], 0)));
        Stands();
        rig.R.Raw(AceWireWriters.PrivateUpdatePropertyInt64(++sequence, PlayerQualities.AvailableExperienceProperty, 2_000_000_000));
        Assert.True(skills.TryGetSkill(Alchemy, out var entry));
        Assert.True(SkillRules.TryCurrent(state.Self.Qualities, Alchemy, entry!.Formula, entry.MinLevel, out var current));
        var worth = lost is { } costs ? RollWorth.Best(table.TrainedSkillXpList, ranks, current, roll.RecipeDifficulty!.Value, costs)! : null;
        var wanted = worth is null ? state.OwnerFigures.PlanCastChance : Math.Max(worth.Chance, RecipeChance.RollFloor);
        var skill = Enumerable.Range((int)current, 400).First(s => RecipeChance.Of((uint)s, roll.RecipeDifficulty!.Value) >= wanted);
        var context = rig.Context();
        context.Facts.LostRoll = (_, key) => key == Key ? lost : null;
        var run = new QuestRun(context, QuestRig.Quest(Key, new QuestDone(null, null, roll.Expect.Item), null, roll), JourneyPlans.FromHome, null);
        var seen = 0;

        rig.Run(run, pump: () =>
        {
            for (; seen < rig.R.H.Net.Sends.Count; seen++)
            {
                if (rig.R.H.Net.Sends[seen].Kind == FakeSendKind.RaiseSkill)
                {
                    ranks++;
                    Stands();
                }
            }
        });

        Assert.InRange(ranks, Held + 1, 200);
        Assert.Equal(Held + skill - (int)current, ranks);
        Assert.Contains(rig.Lines("check before the roll"), l => l.Contains(string.Create(CultureInfo.InvariantCulture, $"skill {skill} against "), StringComparison.Ordinal));
        Assert.True(lost is not 20_000_000.0 || worth!.Chance > state.OwnerFigures.PlanCastChance, "a dear roll is worth more than the planned chance");
    }
}
