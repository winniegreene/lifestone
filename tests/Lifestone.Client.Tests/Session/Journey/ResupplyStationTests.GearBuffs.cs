using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Client.Tests.Session.Quartermaster;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed partial class ResupplyStationTests
{
    private const uint LoreSix = 683, FocusSix = 1426, WarSix = 634;

    private static (FloorHome Floor, Dictionary<uint, SpellInfo> Spells, int Lore) GearBuffHome()
    {
        var f = new FloorHome(description: new PlayerDescriptionMsg
        {
            Attributes = [new AttributeDesc(MageTemplate.Focus, 0, 100, 0), new AttributeDesc(MageTemplate.Self, 0, 100, 0)],
            Skills =
            [
                new SkillDesc(MageTemplate.CreatureEnchantment, 300, 1, 2u, 0, 0u, 0, 0),
                new SkillDesc(MageTemplate.LifeMagic, 300, 1, 2u, 0, 0u, 0, 0),
                new SkillDesc(MageTemplate.ItemEnchantment, 300, 1, 2u, 0, 0u, 0, 0),
                new SkillDesc(MageTemplate.ArcaneLore, 10, 1, 2u, 0, 0u, 0, 0),
            ],
            Vitals = [new VitalDesc(MageTemplate.MaxMana, 200, 0, 0, 300)],
        });
        var state = f.Home.Vendor.State;
        var r = f.Home.Vendor.R;
        var spells = ScriptedCaster.BuildTable(BuffProfiles.Climber.Lines);
        spells[OutfitSearchTests.MajorWar] = WorldActionRig.Spell(OutfitSearchTests.MajorWar, SpellType.Enchantment) with { Name = "Major War Magic Aptitude" };
        r.Spells([.. spells.Values]);
        r.CombatModeIs(CombatModes.NonCombat);
        foreach (var id in new[] { LoreSix, FocusSix, WarSix })
        {
            state.Self.Spellbook.Learn(id);
        }

        state.Policy = Policies.Climber();
        return (f, spells, new QualitiesSkills(state.Self.Qualities).Current(MageTemplate.ArcaneLore)!.Value);
    }

    private static void GearEnchantment(WorldActionRig r, SpellInfo info, uint caster)
    {
        var mod = BuffStatMods.BySpell[info.Id];
        r.Server((p, s) => AceM3Writers.MagicUpdateEnchantment(p, s, new AceEnchantment((ushort)info.Id, 1, (ushort)info.Category, 0,
            info.Power, 0.0, info.Duration, caster, 0f, 0f, 0.0, mod.Type, mod.Key, (float)mod.Value, 0)));
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(20, true, false)]
    [InlineData(20, false, false)]
    [InlineData(40, false, false)]
    [InlineData(20, false, true)]
    public void Only_the_buffs_still_needed_for_the_selected_necklace_are_cast_before_wearing_it(int gap, bool bot, bool failed)
    {
        var (f, spells, lore) = GearBuffHome();
        var r = f.Home.Vendor.R;
        var state = f.Home.Vendor.State;
        if (bot)
        {
            GearEnchantment(r, spells[LoreSix], BotTestId.Guid);
        }

        var desk = OutfitScoreDesk.For(state);
        desk.Arm(GearJudgeMode.On, NullLogSink.Instance, () => 0, search: GearJudgeMode.On);
        desk.SearchTermsFrom = g => new OutfitTerms(GearJudgeMode.On, g.Key, OutfitSearchTests.SheetOf, OutfitSearchTests.Melee);
        f.Ints[f.Robe] = new() { [28] = 50, [107] = 1_000, [108] = 1_000 };
        r.Raw(AceM3Writers.PublicUpdatePropertyInt(200, f.Robe, 4, 0x17F00));
        var necklace = f.Home.OwnPiece("Gold Necklace", 2367, 0x8000, 0);
        f.Spells[necklace] = [OutfitSearchTests.MajorWar];
        f.Ints[necklace] = new() { [107] = 1_000, [108] = 1_000, [AppraisalIds.ArcaneLore] = lore + gap };
        var run = f.Home.Start(new ResupplyOptions(Wear: true), spells, character: MageTemplate.ClimberName);
        var seen = 0;
        var casts = new List<uint>();
        var status = f.Home.Stations.Run(run, 600, pump: () =>
        {
            f.Pump();
            while (seen < r.H.Net.Sends.Count)
            {
                var send = r.H.Net.Sends[seen++];
                if (send.Kind == FakeSendKind.ChangeCombatMode)
                {
                    r.CombatModeIs((int)send.Amount);
                }
                else if (send.Kind is FakeSendKind.CastTargetedSpell or FakeSendKind.CastUntargetedSpell)
                {
                    Assert.NotEqual(InventoryPlaceKind.Equipped, f.Inventory.Find(necklace).Kind);
                    var id = send.Kind == FakeSendKind.CastTargetedSpell ? (uint)send.Index : send.Guid;
                    casts.Add(id);
                    if (!failed)
                    {
                        GearEnchantment(r, spells[id], WorldActionRig.Player);
                    }

                    r.UseDone(failed ? 1u : 0u);
                }
            }
        });

        var log = string.Join("\n", f.Home.Lines);
        Assert.True(status == ScenarioStatus.Succeeded, log);
        uint[] expected = bot || gap == 0 ? [] : gap > 35 ? [FocusSix, LoreSix] : [LoreSix];
        Assert.True(casts.SequenceEqual(expected), log);
        Assert.True((f.Inventory.Find(necklace).Kind == InventoryPlaceKind.Equipped) == !failed, log);
        Assert.Equal(CombatModes.NonCombat, state.Self.Qualities.CombatMode);
    }

    [Fact]
    public void The_projection_keeps_a_stronger_bot_line_and_never_changes_her_live_stats()
    {
        var (f, spells, lore) = GearBuffHome();
        var state = f.Home.Vendor.State;
        GearEnchantment(f.Home.Vendor.R, spells[4510], BotTestId.Guid);
        var q = state.Self.Qualities;
        var before = q.Enchantments;
        var projection = GearBuffs.Project(state, f.Home.Stations.View.Clock.Now, spells.GetValueOrDefault);
        var skills = new QualitiesSkills(projection.Qualities);
        Assert.Equal(135, skills.CurrentAttribute(MageTemplate.Focus));
        Assert.Equal(lore + 45 + 12, skills.Current(MageTemplate.ArcaneLore));
        Assert.DoesNotContain(projection.Qualities.Enchantments, e => e.SpellId == LoreSix);
        Assert.Contains(projection.Qualities.Enchantments, e => e.SpellId == WarSix);
        Assert.Equal(before, q.Enchantments);
        Assert.Equal(lore + 45, new QualitiesSkills(q).Current(MageTemplate.ArcaneLore));
    }

    [Fact]
    public void The_gear_sheet_includes_hunting_buffs_and_protects_each_piece_without_casting()
    {
        var (f, spells, _) = GearBuffHome();
        var state = f.Home.Vendor.State;
        foreach (var line in BuffProfiles.Climber.BuffOrder)
        {
            state.Self.Spellbook.Learn(line.Spells[5].Id);
        }

        var before = state.Self.Qualities.Enchantments;
        var projection = GearBuffs.Project(state, f.Home.Stations.View.Clock.Now, spells.GetValueOrDefault);
        Assert.Contains(projection.Qualities.Enchantments, e => e.SpellId == 1094); // Fire Protection VI
        Assert.Contains(projection.Qualities.Enchantments, e => e.SpellId == 987); // Sprint VI
        Assert.Contains(projection.Qualities.Enchantments, e => e.SpellId == 3258); // Spirit Drinker VI
        Assert.Equal((200.0, 1.5), projection.Armour(4, (0, 0)));
        Assert.Equal((220.0, 1.7), projection.Armour(4, (220, 1.7)));
        Assert.Equal(before, state.Self.Qualities.Enchantments);
        Assert.DoesNotContain(f.Home.Vendor.H.Net.Sends, s => s.Kind is FakeSendKind.CastTargetedSpell or FakeSendKind.CastUntargetedSpell);
    }

    [Fact]
    public void Gear_activation_counts_only_bonuses_she_keeps_and_never_tries_to_buff_a_raw_requirement()
    {
        var (f, spells, lore) = GearBuffHome();
        var state = f.Home.Vendor.State;
        var now = f.Home.Stations.View.Clock.Now;
        GearEnchantment(f.Home.Vendor.R, spells[LoreSix], f.Robe);
        var answer = KeepAsideRuleTests.Answer(100, null, OutfitSearchTests.MajorWar);
        GearCandidate Piece(int type, int focus, int difficulty, int mana = 100)
        {
            var ints = answer.IntProperties.Add(107, mana).Add(AppraisalIds.WieldType, type)
                .Add(AppraisalIds.WieldSkill, (int)MageTemplate.Focus).Add(AppraisalIds.WieldDifficulty, focus)
                .Add(AppraisalIds.ArcaneLore, difficulty);
            return new GearCandidate(100, "shirt", ClothingType, 0x2, 0x8, 10, new Appraisal(answer with { IntProperties = ints }, 1, now));
        }

        var magical = Piece(3, 100, lore + 20);
        var off = new HashSet<uint> { f.Robe };
        Assert.Empty(new GearActivation([magical], new HashSet<uint>()).Plan(state, now, spells, null));
        Assert.Equal([LoreSix], new GearActivation([magical], off).Plan(state, now, spells, null));
        Assert.Equal([FocusSix], new GearActivation([Piece(3, 120, lore + 5)], off).Plan(state, now, spells, null));
        Assert.Empty(new GearActivation([Piece(3, 100, lore + 20, mana: 1)], off).Plan(state, now, spells, null));
        Assert.Empty(new GearActivation([Piece(3, 100, lore + 100)], off).Plan(state, now, spells, null));
        var raw = new GearActivation([Piece(4, 120, lore)], off);
        Assert.Empty(raw.Plan(state, now, spells, null));
        Assert.NotNull(raw.Problem);
    }
}
