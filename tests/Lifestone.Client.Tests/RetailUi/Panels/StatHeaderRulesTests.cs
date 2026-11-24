using Lifestone.Client.RetailUi.Panels;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// Retail-gap S15: the stat header's and the titles tab's pure rules against retail's functions (<c>AllegianceData::GetFullName</c> 11.6096 0x005B7A40, <c>AppraisalSystem::InqGenderHeritageDisplay</c>
/// 0x005B6B90, <c>PublicWeenieDesc::SetPlayerKillerStatus</c> 0x005AD870, <c>gmStatManagementUI::UpdatePKStatus</c> 0x004F0D30, <c>SkillSystem::InqSkillFormula</c> 0x005C9990,
/// <c>SkillInfoRegion::GetTooltip</c> 0x004F2C40, <c>gmCharacterTitleUI::FindSortedInsertPosition</c> 0x0049AA40 and <c>UpdateButtons</c> 0x0049A7E0), with made-up name tables.
/// </summary>
public sealed class StatHeaderRulesTests
{
    private sealed class Names : IExamineNames
    {
        public string? EnumName(uint mapId, int value) => (mapId, value) switch
        {
            (0x10000001, 1) => "Male",
            (0x10000001, 2) => "Female",
            (0x10000002, 1) => "Aluvian",
            (0x10000002, 2) => "Gharundim", // the map's spelling; retail's client literal wins for 2
            (0x10000006, 1) => "ID_CharacterTitle_Adventurer",
            (0x10000006, 9) => "ID_CharacterTitle_Missing",
            _ => null,
        };

        public string? StringText(uint tableEnum, string token) => tableEnum == 0x10000007 && token == "ID_CharacterTitle_Adventurer" ? "Adventurer" : null;
    }

    [Fact]
    public void The_full_name_carries_the_allegiance_title_only_with_a_rank()
    {
        Assert.Equal("Qwinnie", StatHeaderRules.FullName("Qwinnie", 2, 1, 0));
        var title = ExamineCreatureLines.AllegianceTitle(3, 1, 1);
        Assert.False(string.IsNullOrEmpty(title));
        Assert.Equal(title + " Qwinnie", StatHeaderRules.FullName("Qwinnie", 1, 1, 3));
        Assert.Equal("Qwinnie", StatHeaderRules.FullName("Qwinnie", 3, 1, 3)); // a gender GetTitle does not know: no title
    }

    [Fact]
    public void The_gender_and_heritage_join_what_the_maps_name_and_the_title_follows_with_a_space()
    {
        var names = new Names();
        Assert.Equal("Male Aluvian", StatHeaderRules.GenderHeritage(1, 1, names));
        Assert.Equal("Female Gharu'ndim", StatHeaderRules.GenderHeritage(2, 2, names)); // InqHeritageGroupDisplayName's own spelling
        Assert.Equal("Aluvian", StatHeaderRules.GenderHeritage(0, 1, names));
        Assert.Equal("Male", StatHeaderRules.GenderHeritage(1, 99, names)); // a heritage the map lacks leaves the gender alone
        Assert.Equal(string.Empty, StatHeaderRules.GenderHeritage(0, 0, names));

        Assert.Equal("Male Aluvian Adventurer", StatHeaderRules.HeritageLine("Male Aluvian", "Adventurer"));
        Assert.Equal("Male Aluvian", StatHeaderRules.HeritageLine("Male Aluvian", null));
        Assert.Equal(" Adventurer", StatHeaderRules.HeritageLine(string.Empty, "Adventurer")); // AppendText(" ") after an empty SetText, as retail
    }

    [Theory]
    [InlineData(0u, null, 0u)]
    [InlineData(0x20u, null, 0x20u)]
    [InlineData(0x08u, 4, 0x28u)]
    [InlineData(0x02000008u, 4, 0x28u)]
    [InlineData(0x28u, 0x40, 0x02000008u)]
    [InlineData(0x28u, 0x20, 0x00200008u)]
    [InlineData(0x02200028u, 2, 0x08u)]
    [InlineData(0x02200028u, 1, 0x08u)]
    public void The_kill_status_bits_follow_SetPlayerKillerStatus(uint flags, int? status, uint expected) =>
        Assert.Equal(expected, StatHeaderRules.PkBits(flags, status));

    [Fact]
    public void The_kill_status_token_tests_PK_then_PK_lite_then_none()
    {
        Assert.Equal("ID_StatManagement_Header_PKStatus_PK", StatHeaderRules.PkToken(0x02000020));
        Assert.Equal("ID_StatManagement_Header_PKStatus_PKL", StatHeaderRules.PkToken(0x02000000));
        Assert.Equal("ID_StatManagement_Header_PKStatus_NPK", StatHeaderRules.PkToken(0x00200000)); // Free reads non-player killer
        Assert.Equal("ID_StatManagement_Header_PKStatus_NPK", StatHeaderRules.PkToken(0));
    }

    [Theory]
    [InlineData(null, 4, "ID_StatManagement_Header_PKStatus_NPK")] // no player object: NPK whatever 134 holds (UpdatePKStatus, 11.6096 0x004F0D30)
    [InlineData(null, 0x40, "ID_StatManagement_Header_PKStatus_NPK")]
    [InlineData(0u, 4, "ID_StatManagement_Header_PKStatus_PK")]
    [InlineData(0u, 0x40, "ID_StatManagement_Header_PKStatus_PKL")]
    [InlineData(0x20u, null, "ID_StatManagement_Header_PKStatus_PK")]
    public void The_kill_status_without_a_player_object_is_NPK(uint? flags, int? status, string token) =>
        Assert.Equal(token, StatHeaderRules.PkTokenOf(flags, status));

    [Fact]
    public void The_skill_formula_text_is_InqSkillFormula_s()
    {
        Assert.Equal("( (Coordination + Quickness) / 3 )", StatHeaderRules.SkillFormulaText(new SkillTableFormula(0, 1, 1, 3, 4, 3)));
        Assert.Equal("( Quickness )", StatHeaderRules.SkillFormulaText(new SkillTableFormula(0, 1, 0, 1, 3, 0)));
        Assert.Equal("( ((2 x Focus) + Self) / 4 )", StatHeaderRules.SkillFormulaText(new SkillTableFormula(0, 2, 1, 4, 5, 6)));
        Assert.Equal("( Self / 2+5 )", StatHeaderRules.SkillFormulaText(new SkillTableFormula(5, 0, 1, 2, 0, 6))); // "+w" after " / z", no space, as retail
        Assert.Null(StatHeaderRules.SkillFormulaText(new SkillTableFormula(0, 0, 0, 0, 0, 0)));
        Assert.Null(StatHeaderRules.SkillFormulaText(new SkillTableFormula(0, 1, 1, 3, 0, 0))); // multipliers without attributes count for nothing
    }

    [Fact]
    public void A_skill_tooltip_is_the_formula_a_newline_and_the_description()
    {
        var formula = new SkillTableEntry(6, "Melee Defense", "Helps you evade.", 0, 6, 10, 1, true, 1, new SkillTableFormula(0, 1, 1, 3, 4, 3), 0, 0, 0);
        Assert.Equal("( (Coordination + Quickness) / 3 )\nHelps you evade.", StatHeaderRules.SkillTooltip(formula));
        var none = formula with { Formula = default };
        Assert.Equal("Helps you evade.", StatHeaderRules.SkillTooltip(none));
    }

    [Fact]
    public void A_title_s_text_comes_from_its_token_and_none_for_0_unmapped_or_no_tables()
    {
        var names = new Names();
        Assert.Equal("Adventurer", CharacterTitleRules.TitleText(1, names));
        Assert.Null(CharacterTitleRules.TitleText(0, names));
        Assert.Null(CharacterTitleRules.TitleText(2, names)); // the map lacks it
        Assert.Null(CharacterTitleRules.TitleText(1, null));
    }

    [Fact]
    public void Titles_sort_by_ordinal_text_with_equal_texts_after()
    {
        string[] rows = ["Adventurer", "Wayfarer", "Zeal"];
        Assert.Equal(1, CharacterTitleRules.SortedInsertIndex(rows, "Mage"));
        Assert.Equal(3, CharacterTitleRules.SortedInsertIndex(rows, "apple")); // wcscmp: lower case sorts after "Zeal"
        Assert.Equal(0, CharacterTitleRules.SortedInsertIndex(rows, "Abbot"));
        Assert.Equal(2, CharacterTitleRules.SortedInsertIndex(rows, "Wayfarer")); // an equal text goes after
        Assert.Equal(0, CharacterTitleRules.SortedInsertIndex([], "Mage"));
    }

    [Fact]
    public void The_button_is_enabled_only_for_a_selected_title_that_is_not_the_display_title()
    {
        Assert.False(CharacterTitleRules.ButtonEnabled(null, 1));
        Assert.False(CharacterTitleRules.ButtonEnabled(1, 1));
        Assert.True(CharacterTitleRules.ButtonEnabled(14, 1));
    }
}
