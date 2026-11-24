using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Rendering;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Magic;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>What the spell window shows (<c>SpellExamineUI::ExamineSpell</c>, 11.6096 0x004B6E30): its texts and the components its icons stand for.</summary>
/// <param name="Name">The spell's name, the window's title.</param>
/// <param name="School">"School: " and the school's name.</param>
/// <param name="Mana">"Mana: " and the base mana, with the cost per further target.</param>
/// <param name="Duration">"Duration: ..." for a spell that lasts, else null (the text is cleared).</param>
/// <param name="Range">"Range: ... yds." for a spell with a range, else null (the text is cleared).</param>
/// <param name="Lines">The display text's rows: the description, then the components under "COMPONENTS:".</param>
/// <param name="Components">The components the icon row shows, in the formula's order.</param>
/// <param name="FormulaCount">The formula's components before any is skipped (<c>SpellFormula::GetNumSpellComponents</c>): the icon row is centred and sized on it.</param>
public sealed record ExamineSpellPage(string Name, string School, string Mana, string? Duration, string? Range, IReadOnlyList<string> Lines, IReadOnlyList<SpellComponentInfo> Components, int FormulaCount);

// The spell window (docs/retail-ui.md section 23, "The spell window"): gmExaminationUI's third sub-window, SpellExamineUI (constructor 11.6096 0x004ABFD0), in the field 0x10000153. The spellbook's and the spell bars' right press
// reaches it through ClientUISystem::ExamineSpell (0x00565810) and gmExaminationUI::RecvNotice_ExamineSpell (0x004B75A0); SpellExamineUI::ExamineSpell (0x004B6E30) fills it from the SpellTable, with no server answer.
public sealed partial class GameExaminePanel
{
    /// <summary>The spell window's school text (<c>m_magicSchoolText</c>).</summary>
    public const uint SpellSchoolTextId = 0x1000015E;

    /// <summary>The spell window's icon (<c>m_spellIcon</c>).</summary>
    public const uint SpellIconId = 0x1000015F;

    /// <summary>The spell window's mana text (<c>m_spellManaText</c>).</summary>
    public const uint SpellManaTextId = 0x10000160;

    /// <summary>The spell window's duration text (<c>m_spellDurationText</c>).</summary>
    public const uint SpellDurationTextId = 0x10000161;

    /// <summary>The spell window's range text (<c>m_spellRangeText</c>).</summary>
    public const uint SpellRangeTextId = 0x10000162;

    /// <summary>The spell window's display text: the description and the components (<c>m_spellDisplayText</c>).</summary>
    public const uint SpellTextId = 0x10000163;

    /// <summary>The spell window's row of component icons (<c>m_formulaListBox</c>, a list box).</summary>
    public const uint SpellFormulaListId = 0x1000032D;

    /// <summary>The list's template of one component icon (<c>AddItemFromTemplateListByID</c>'s 0x1000032E).</summary>
    public const uint SpellComponentTemplateId = 0x1000032E;

    /// <summary>A component icon's mark, shown when the player carries none of it (<c>SpellExamineUI::UpdateComponents</c> 0x004AC1A0).</summary>
    public const uint SpellComponentMissingId = 0x10000330;

    /// <summary>The range above which retail shows the radar's outdoor radius (<c>DetermineSpellRange</c>'s <c>RADAR_OUTDOOR_RADIUS</c>).</summary>
    internal const double MaxSpellRange = Radar.RadarRules.OutdoorRange;

    /// <summary>Metres to a yard (<c>SpellExamineUI::ExamineSpell</c> divides the range by 0.9144).</summary>
    internal const double MetresPerYard = 0.9144;

    // The magic augmentations that make every formula of a school the scarab-only one (ClientMagicSystem::GetAppropriateSpellFormula 0x00568AF0 reads PropertyInt 297 War, 296 Life, 295 Item, 294 Creature, 328 Void;
    // ACE's AugmentationInfusedWarMagic and its four siblings).
    private static readonly uint[] InfusedSchoolInts = [0, 297, 296, 295, 294, 328];

    private readonly List<(UiElement Icon, uint Did)> _pendingSpellIcons = [];
    private readonly List<(UiElement Cell, uint ComponentId)> _componentCells = [];
    private bool _componentsDirty;
    private IDisposable? _inventorySubscription;
    private IDisposable? _createdSubscription;
    private (int X, int Width)? _formulaListBox;
    private bool _spellPending;
    private UiSpellIcon _spellIcon;

    /// <summary>The spell shown now (0 when none).</summary>
    public uint ShownSpell { get; private set; }

    /// <summary>The spell window's content now, or null.</summary>
    public ExamineSpellPage? SpellPage { get; private set; }

    /// <summary>
    /// The account name the server hashes for a spell's customised formula (<c>CSpellBase::InqCustomizedSpellFormula</c> 0x00597F70 over the player system's account); null: the shell's login account
    /// (<see cref="UiServices.LoginAccount"/>). With neither, the spell window names the components only when the scarab-only formula applies and logs <c>TODO(spell-examine-account-formula)</c>.
    /// </summary>
    public Func<string?>? FormulaAccount { get; set; }

    /// <summary>
    /// <c>gmExaminationUI::RecvNotice_ExamineSpell</c> (11.6096 0x004B75A0) and <c>ExamineSpell</c>: the object the window waited on or showed is let go (the busy count released), the spell window is filled
    /// (<see cref="SpellPageOf"/>), made the active sub-window (<c>SetActiveExamineUI</c> 0x004AB7A0) and the window shown. False for spell 0 or a spell the SpellTable lacks (logged).
    /// </summary>
    public bool OpenSpell(uint spellId)
    {
        if (spellId == 0 || _disposed)
        {
            return false;
        }

        var session = _context.Session;
        var log = _context.Manager.Services.Log;
        if (session.Spell(spellId) is not { } info)
        {
            _context.Manager.LogOnce("examine:spell:" + spellId.ToString(CultureInfo.InvariantCulture), LogSeverity.Warning, $"gmExaminationUI::ExamineSpell: spell {spellId} is not in the SpellTable (or the table has not loaded); the spell is not examined");
            return false;
        }

        if (AwaitingGuid != 0 || CurrentGuid != 0)
        {
            _context.Manager.LogOnce("examine:spell-clear-target", LogSeverity.Warning, "TODO(spell-examine-clear-target): retail tells the server the window no longer follows its object (CM_Item::Event_Appraise with 0); the action layer refuses an Identify of 0, so nothing is sent and ACE keeps its last appraisal target");
        }

        AwaitingGuid = 0;
        ReleaseBusy();
        CurrentGuid = 0;
        ShownGuid = 0;
        Pending = false;
        ShownSpell = spellId;
        Kind = ExamineKind.Spell;
        _inventorySubscription ??= session.Events.Subscribe<InventoryChanged>(OnSpellInventoryChanged);
        _createdSubscription ??= session.Events.Subscribe<ObjectCreated>(OnSpellObjectCreated);
        ShowKind(Kind);
        var page = SpellPageOf(info, SpellSkillLevel(info), AppropriateFormula(info, log), session is ISpellComponentIcons table ? table.Component : null, log);
        ShowSpellPage(info, page);
        _window.SetVisible(true);
        _context.Manager.Services.Log.Info("retailui", $"examine spell id={spellId} title=\"{page.Name}\" lines=[{string.Join(" | ", page.Lines)}] components={page.Components.Count}");
        return true;
    }

    /// <summary>
    /// <c>SpellExamineUI::ExamineSpell</c> (11.6096 0x004B6E30) over the spell's SpellTable entry: the name; "School: " and <c>CSpellBase::SchoolEnumToName</c> (0x00598370); the mana (<c>SetManaText</c> 0x004B6A60: "Mana: " and the
    /// base mana, "0" at or below 0, and " + N per target" for a mana mod above 0); the duration (<see cref="InqDuration"/>) when it is above 0 ("Duration: %u min." from a minute, else "Duration: %u sec.", truncated); the range
    /// (<c>DetermineSpellRange</c> 0x004AD7D0: the range mod times <paramref name="skillLevel"/> plus the range constant, the radar's 75 m above 75; none at 0) as "Range: %.1f yds."; and the display text
    /// (<c>SpellExamineUI::AddItemInfo</c> 0x004B6C20 writes one line break before a line once the text holds anything): the description, "\nCOMPONENTS:" and five spaces and each component's name. A component the table
    /// lacks, or one with no icon, has neither line nor icon, as retail skips it.
    /// </summary>
    /// <param name="info">The spell.</param>
    /// <param name="skillLevel">The player's level of the spell's school skill (0 when unknown, as retail's failed <c>InqSkillLevel</c> leaves it).</param>
    /// <param name="formula">The components of the formula the player casts (<see cref="AppropriateFormula"/>), or null when it is not known: no component is named.</param>
    /// <param name="component">The SpellComponentTable (<see cref="ISpellComponentIcons.Component"/>), or null: no component is named.</param>
    /// <param name="log">Where a named TODO goes.</param>
    public static ExamineSpellPage SpellPageOf(SpellInfo info, int skillLevel, IReadOnlyList<uint>? formula, Func<uint, SpellComponentInfo?>? component, ILogSink log)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(log);
        var school = "School: " + SchoolName((uint)info.School);
        var mana = "Mana: " + (info.BaseMana == 0 ? "0" : ((int)info.BaseMana).ToString("N0", CultureInfo.InvariantCulture)) + (info.ManaMod > 0 ? string.Create(CultureInfo.InvariantCulture, $" + {info.ManaMod} per target") : string.Empty);
        var seconds = InqDuration(info);
        string? duration = seconds > 0.0
            ? seconds >= 60.0 ? string.Create(CultureInfo.InvariantCulture, $"Duration: {(ulong)(seconds * 0.01666666666666667)} min.") : string.Create(CultureInfo.InvariantCulture, $"Duration: {(ulong)seconds} sec.")
            : null;
        var metres = (info.BaseRangeMod * (double)skillLevel) + info.BaseRangeConstant;
        if (metres > MaxSpellRange)
        {
            metres = MaxSpellRange;
        }

        string? range = metres == 0.0 ? null : string.Create(CultureInfo.InvariantCulture, $"Range: {(metres / MetresPerYard).ToString("F1", CultureInfo.InvariantCulture)} yds.");
        var text = new System.Text.StringBuilder();
        void Add(string line)
        {
            if (text.Length > 0)
            {
                text.Append('\n');
            }

            text.Append(line);
        }

        Add(info.Description);
        var components = new List<SpellComponentInfo>(8);
        if (formula is not null && component is not null)
        {
            if (formula.Count > 0)
            {
                Add("\nCOMPONENTS:");
            }

            foreach (var id in formula)
            {
                if (component(id) is { IconId: not 0 } entry)
                {
                    components.Add(entry);
                    Add("     " + entry.Name);
                }
            }
        }
        else if (formula is not null)
        {
            Todo(log, "spell-examine-component-table", "the session gives the spell window no SpellComponentTable (no dats); the components are not named");
        }

        return new ExamineSpellPage(info.Name, school, mana, duration, range, text.ToString().Split('\n'), components, formula is not null && component is not null ? formula.Count : 0);
    }

    /// <summary>
    /// <c>CSpellBase::InqDuration</c> through <c>MetaSpell::InqDuration</c>'s call to the spell's own type: an enchantment's duration and a portal summon's lifetime (one body at 11.4186 0x00598C30 serves
    /// <c>EnchantmentSpell::InqDuration</c>, 11.6096 0x00599BA0, and <c>PortalSummonSpell::InqDuration</c>), and -1 for every other type (<c>Spell::InqDuration</c>, 11.6096 0x00599830).
    /// </summary>
    internal static double InqDuration(SpellInfo info) => info.MetaSpellType switch
    {
        DatReaderWriter.Enums.SpellType.Enchantment or DatReaderWriter.Enums.SpellType.FellowEnchantment => info.Duration,
        DatReaderWriter.Enums.SpellType.PortalSummon => info.PortalLifetime,
        _ => -1.0,
    };

    /// <summary><c>CSpellBase::SchoolEnumToName</c> (11.6096 0x00598370): the school's name, "None" for another value.</summary>
    internal static string SchoolName(uint school) => school switch
    {
        1 => "War Magic",
        2 => "Life Magic",
        3 => "Item Enchantment",
        4 => "Creature Enchantment",
        5 => "Void Magic",
        _ => "None",
    };

    /// <summary><c>CSpellBase::InqSkillForSpell</c>: the school's skill (War 34, Life 33, Item 32, Creature 31, Void 43), 0 for none.</summary>
    internal static uint SchoolSkill(uint school) => school switch
    {
        1 => 34,
        2 => 33,
        3 => 32,
        4 => 31,
        5 => 43,
        _ => 0,
    };

    /// <summary>
    /// <c>DetermineSpellRange</c>'s skill (11.6096 0x004AD7D0): the player's current level of the spell's school skill (<c>CACQualities::InqSkillLevel</c>, <see cref="SkillRules.TryCurrent"/>); for a spell of no school, the highest
    /// of the five. 0 when the SkillTable or the skill is not known, as retail's failed ask leaves it.
    /// </summary>
    private int SpellSkillLevel(SpellInfo info)
    {
        var session = _context.Session;
        if (session.SkillTable is not { } table)
        {
            Todo(_context.Manager.Services.Log, "spell-examine-skill", "the session has no SkillTable yet, so the spell window's range uses a skill of 0");
            return 0;
        }

        var q = session.State.Self.Qualities;
        int Level(uint skill) => table.TryGetSkill(skill, out var entry) && SkillRules.TryCurrent(q, skill, entry.Formula, entry.MinLevel, out var current) ? (int)current : 0;
        var own = SchoolSkill((uint)info.School);
        return own != 0 ? Level(own) : Math.Max(Math.Max(Math.Max(Level(31), Level(32)), Math.Max(Level(33), Level(34))), Level(43));
    }

    /// <summary>
    /// <c>ClientMagicSystem::GetAppropriateSpellFormula</c> (11.6096 0x00568AF0): the scarab-only formula (<c>CSpellBase::InqScarabOnlyFormula</c> 0x00597FC0, <see cref="SpellFormulaRules.ScarabOnlyFormula"/>) when the player has
    /// the school's magic augmentation or holds the school's focus among its packs (<c>ACCWeenieObject::MagicPackIsOwned</c> 0x0058D9B0 over <c>SpellComponentTable::SchoolOfMagic2WCID</c>, <see cref="Lifestone.Data.Dat.ItemEnumMaps.SchoolFocus"/>),
    /// else the formula customised for the account (<c>InqCustomizedSpellFormula</c> 0x00597F70, <see cref="SpellFormulaRules.CustomizeForAccount"/>); null (a named TODO) when that needs an account name the window was not given.
    /// The empty slots are dropped (<c>SpellFormula::GetNumSpellComponents</c>).
    /// </summary>
    private IReadOnlyList<uint>? AppropriateFormula(SpellInfo info, ILogSink log)
    {
        var state = _context.Session.State;
        var school = (uint)info.School;
        var infused = school < InfusedSchoolInts.Length && InfusedSchoolInts[school] != 0 && state.Self.Qualities.TryGetInt(InfusedSchoolInts[school], out var augmentation) && augmentation > 0;
        if (infused || HoldsFocus(state, school))
        {
            return [.. SpellFormulaRules.ScarabOnlyFormula(info.Formula).Where(static c => c != 0)];
        }

        // ACE creates the account in lower case (AuthenticationHandler.cs:83), and the server hashes that name. Hashed only, never logged.
        if ((FormulaAccount ?? _context.Manager.Services.LoginAccount)?.Invoke() is { Length: > 0 } account)
        {
            return [.. SpellFormulaRules.CustomizeForAccount(info.Formula, info.FormulaVersion, account.ToLowerInvariant()).Where(static c => c != 0)];
        }

        Todo(log, "spell-examine-account-formula", $"spell {info.Id}'s components are the account's customised formula (the player holds no focus of its school), and this host has no login account (an offline shell); the components are not named");
        return null;
    }

    /// <summary><c>ACCWeenieObject::MagicPackIsOwned</c> (11.6096 0x0058D9B0): one of the packs the player holds directly is the school's focus.</summary>
    private bool HoldsFocus(GameState state, uint school)
    {
        var focus = _context.Manager.Services.ItemMaps?.SchoolFocus(school) ?? 0;
        if (focus == 0)
        {
            return false;
        }

        var self = state.Self.Guid;
        foreach (var obj in state.Objects.All)
        {
            if (obj.ContainerId == self && obj.WeenieClassOf() == focus)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Draws <paramref name="page"/> into the spell field's elements (<c>SpellExamineUI::ExamineSpell</c>): the texts, the spell's composed icon and one icon cell a component, centred on the list's place.</summary>
    private void ShowSpellPage(SpellInfo info, ExamineSpellPage page)
    {
        SpellPage = page;
        SetTitle(page.Name);
        if (_spellField is not { } field)
        {
            return;
        }

        SetSpellText(field, SpellSchoolTextId, page.School);
        SetSpellText(field, SpellManaTextId, page.Mana);
        SetSpellText(field, SpellDurationTextId, page.Duration);
        SetSpellText(field, SpellRangeTextId, page.Range);
        if (field.GetChildRecursive(SpellTextId) is UiTextElement display)
        {
            display.ClearAllText();
            display.SetText(string.Join("\n", page.Lines));
            display.SetScrollableXY(0, 0);
        }

        _pendingSpellIcons.Clear();
        _spellIcon = UiSpellIcon.Of(info);
        _spellPending = field.GetChildRecursive(SpellIconId) is { } icon && !ShowSpellIcon(icon);
        ShowComponents(field, page.Components, page.FormulaCount);
    }

    private static void SetSpellText(UiElement field, uint id, string? text)
    {
        if (field.GetChildRecursive(id) is UiTextElement element)
        {
            element.ClearAllText();
            if (text is not null)
            {
                element.SetText(text);
            }
        }
    }

    /// <summary><c>ClientMagicSystem::GetSpellIcon</c> drawn with three-channel alpha; false while an image of it is still decoding (retried each frame).</summary>
    private bool ShowSpellIcon(UiElement icon)
    {
        icon.ClearImage();
        switch (_context.Manager.SpellIcons.TryGetSpell(_spellIcon, out var picture))
        {
            case UiImageLookup.Ready:
                icon.SetBlitMode(UiBlitMode.ThreeChannelAlpha);
                icon.SetGeneratedImage(picture!);
                return true;
            case UiImageLookup.Pending:
                return false;
            default:
                _context.Manager.LogOnce("examine:spell-no-images", LogSeverity.Warning, "SpellExamineUI::ExamineSpell: no image services; the spell window draws no icons");
                return true;
        }
    }

    /// <summary>
    /// <c>SpellExamineUI::ClearIcons</c> (0x004AC170) and the icon row: one cell of template 0x1000032E a component, its composed icon (<c>GetSpellComponentIcon</c>), the list moved to centre the row on its place (x less half a
    /// cell a further component) and widened to the cells, both over <paramref name="formulaCount"/>, the formula's count before a component is skipped (<c>SpellExamineUI::ExamineSpell</c> sizes the list before its
    /// loop); then <see cref="UpdateComponentMarks"/>.
    /// </summary>
    private void ShowComponents(UiElement field, IReadOnlyList<SpellComponentInfo> components, int formulaCount)
    {
        _componentCells.Clear();
        _componentsDirty = false;
        if (field.GetChildRecursive(SpellFormulaListId) is not UiListBox list)
        {
            return;
        }

        while (list.Items.Count > 0)
        {
            list.DeleteItem(list.Items.Count - 1);
        }

        _formulaListBox ??= (list.Box.X0, Math.Max(1, list.Box.Width));
        var (x, width) = _formulaListBox.Value;
        list.MoveTo(x - ((formulaCount - 1) * (width / 2)), list.Box.Y0);
        list.ResizeTo(Math.Max(1, formulaCount) * width, list.Box.Height); // retail's width is 0 for an empty formula; Lifestone keeps one cell's width
        foreach (var component in components)
        {
            if (list.AddItemFromTemplateListById(SpellComponentTemplateId) is not { } cell)
            {
                _context.Manager.LogOnce("examine:spell-template", LogSeverity.Warning, $"SpellExamineUI: the formula list 0x{SpellFormulaListId:X8} has no template 0x{SpellComponentTemplateId:X8}; the spell window shows no component icons");
                return;
            }

            if (!ShowComponentIcon(cell, component.IconId))
            {
                _pendingSpellIcons.Add((cell, component.IconId));
            }

            _componentCells.Add((cell, component.Id));
        }

        UpdateComponentMarks();
    }

    /// <summary>
    /// <c>SpellExamineUI::UpdateComponents</c> (11.6096 0x004AC1A0): each cell's mark 0x10000330 shows when the player carries none of its component (<c>SpellComponentTable::SCIDtoWCID</c>,
    /// <c>ComponentTracker::ComponentIsOwned</c>). Retail runs it when the window fills and on every component tracker change (<c>gmExaminationUI::RecvNotice_UpdateSpellComponents</c>, 0x004AC3C0); here a change of
    /// the pack marks the cells stale and the next frame runs it.
    /// </summary>
    private void UpdateComponentMarks()
    {
        _componentsDirty = false;
        if (_componentCells.Count == 0)
        {
            return;
        }

        var carried = new HashSet<uint>();
        foreach (var (item, _) in _context.Session.State.CarriedComponents())
        {
            carried.Add(item.WeenieClassOf());
        }

        foreach (var (cell, componentId) in _componentCells)
        {
            var owned = ComponentWeenies.TryGetByComponent(componentId, out var weenie) && carried.Contains(weenie.Wcid);
            cell.GetChildRecursive(SpellComponentMissingId)?.SetVisible(!owned);
        }
    }

    // The component tracker's changes, as the components page follows them: the pack's moves and stacks, and an object that arrives for an id the pack already lists.
    private void OnSpellInventoryChanged(in InventoryChanged change) => _componentsDirty |= Kind == ExamineKind.Spell && _componentCells.Count > 0;

    private void OnSpellObjectCreated(in ObjectCreated created) => _componentsDirty |= Kind == ExamineKind.Spell && _componentCells.Count > 0 && _context.Session.State.Self.Inventory.Contains(created.Guid);

    private bool ShowComponentIcon(UiElement cell, uint did)
    {
        switch (_context.Manager.SpellIcons.TryGetComponent(did, out var picture))
        {
            case UiImageLookup.Ready:
                cell.SetBlitMode(UiBlitMode.ThreeChannelAlpha);
                cell.SetGeneratedImage(picture!);
                return true;
            case UiImageLookup.Pending:
                return false;
            default:
                return true;
        }
    }

    /// <summary>True for the spell window's component row or one of its cells.</summary>
    private static bool InFormulaList(UiElement? element)
    {
        for (; element is not null; element = element.Parent)
        {
            if (element.ElementId == SpellFormulaListId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The frame: the spell window's icons still decoding are drawn when they are ready, and the component marks follow the pack.</summary>
    private void RetrySpellIcons()
    {
        if (Kind != ExamineKind.Spell || _spellField is not { } field)
        {
            _spellPending = false;
            _pendingSpellIcons.Clear();
            _componentCells.Clear();
            _componentsDirty = false;
            return;
        }

        if (_componentsDirty)
        {
            UpdateComponentMarks();
        }

        if (_spellPending && field.GetChildRecursive(SpellIconId) is { } icon)
        {
            _spellPending = !ShowSpellIcon(icon);
        }

        for (var i = _pendingSpellIcons.Count - 1; i >= 0; i--)
        {
            var (cell, did) = _pendingSpellIcons[i];
            if (ShowComponentIcon(cell, did))
            {
                _pendingSpellIcons.RemoveAt(i);
            }
        }
    }
}
