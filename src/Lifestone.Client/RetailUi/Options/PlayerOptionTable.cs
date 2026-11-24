using System.Collections.Frozen;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Options;

// 11.4186 addresses. Cited at 11.6096 in the comments below because this file was re-expressed against the 11.6096 symbol-table pin; the same
// functions in 11.4186 (the decompile symbols) are at: gmCharacterSettingsUI::InitOptions 0x004A02F0; PlayerModule::SideBySideVitals 0x005D3070.
/// <summary>One character option (a retail <c>PlayerOption</c>): its bit, its id, how it is sent and who builds its client effect (docs/retail-ui.md section 21.8).</summary>
/// <param name="Name">Retail's name; its label is the string <c>ID_PlayerOption_&lt;Name&gt;</c> and its tooltip <c>..._Help</c> (table enum 0x10000003).</param>
/// <param name="Word">1 for the first option word of the PlayerDescription, 2 for the second.</param>
/// <param name="Mask">The option's bit in that word (the wire values, ACE's <c>CharacterOptions1</c> and <c>CharacterOptions2</c> enums).</param>
/// <param name="Honoured">
/// True when the option does in Lifestone what it does in retail: its client effect is built, or retail's client has none beyond storing and sending it. False while the effect's owner
/// (<see cref="Owner"/>) has not built it; changing such an option logs <c>TODO(g6-option-effects)</c> once, naming the owner.
/// </param>
/// <param name="Effect">What the option does in Lifestone, with the retail reader's function and 11.6096 address.</param>
public sealed record PlayerOptionDef(string Name, int Word, uint Mask, bool Honoured, string Effect)
{
    /// <summary>Retail's <c>PlayerOption</c> id (<c>PlayerModule::GetOption</c> 0x005D4AF0), which is ACE's <c>CharacterOption</c>.</summary>
    public uint Id { get; init; }

    /// <summary>True when retail sends a change at once as GameAction 0x0005 (<c>CPlayerModule::IsAutoSaveOption</c> 0x0059B600); otherwise it travels in the 0x01A1 block.</summary>
    public bool AutoSave => PlayerOptionTable.IsAutoSave(Id);

    /// <summary>The action of input map 0x10000008 that toggles the option (<c>CPlayerSystem::OnAction</c> 0x00562600); 0 for none.</summary>
    public uint ToggleAction { get; init; }

    /// <summary>Who builds the client effect: "built", "S23", "server" (retail's client has none) or "none" (not built anywhere).</summary>
    public string Owner { get; init; } = "server";

    /// <summary>False for the three options the Character tab does not list (they are set from other windows).</summary>
    public bool OnPage { get; init; } = true;

    /// <summary>The retail default (<c>PlayerModule::GetDefaultOptionValue</c> 0x005D3A30: true for 16 ids). It differs from ACE's new-character words for ShowHelm, ShowCloak and ConfirmVolatileRareUse.</summary>
    public bool Default => PlayerOptionTable.IsRetailDefaultOn(Id);

    /// <summary>The label string token.</summary>
    public string LabelToken => "ID_PlayerOption_" + Name;

    /// <summary>The tooltip string token.</summary>
    public string HelpToken => LabelToken + "_Help";

    /// <summary>True when <paramref name="qualities"/>' option words (the server's, with the player's unsent changes on top) hold the option on (<c>PlayerModule::GetOption</c> 0x005D4AF0).</summary>
    public bool IsOn(PlayerQualities qualities)
    {
        ArgumentNullException.ThrowIfNull(qualities);
        return ((Word == 1 ? qualities.CharacterOptions1 : qualities.CharacterOptions2) & Mask) != 0;
    }
}

/// <summary>A section of the character options page (<c>gmCharacterSettingsUI::InitOptions</c>, 11.6096 0x004A05B0): its header string and the options under it, in retail's order.</summary>
/// <param name="HeaderToken">The header string token (table enum 0x10000003).</param>
/// <param name="Options">The section's options.</param>
public sealed record PlayerOptionSection(string HeaderToken, IReadOnlyList<PlayerOptionDef> Options);

/// <summary>
/// The character options (docs/retail-ui.md section 21.8): the Character tab's 49 in the order <c>gmCharacterSettingsUI::InitOptions</c> adds them (11.6096 0x004A05B0), plus the three set from
/// other windows. Each option's word and bit are the wire values of the PlayerDescription's two option words (ACE's <c>CharacterOptions1</c> and <c>CharacterOptions2</c>, which agree with
/// <c>PlayerModule::GetOption</c> 0x005D4AF0); the ids are <c>GetOption</c>'s, the toggle actions <c>CPlayerSystem::OnAction</c>'s (0x00562600), the owners the table of section 21.8.
/// </summary>
public static class PlayerOptionTable
{
    /// <summary>The first default option word (retail's, as ACE gives a new character: 0x50C4A54A).</summary>
    public const uint DefaultWord1 = 0x50C4A54A;

    /// <summary>
    /// The second option word ACE gives a new character (0x948700), which the stand-in and the offline player use. Retail's own defaults (<see cref="PlayerOptionDef.Default"/>) give 0x8700: ACE also turns
    /// ShowHelm, ShowCloak and ConfirmVolatileRareUse on.
    /// </summary>
    public const uint DefaultWord2 = 0x00948700;

    /// <summary>The input map of the option toggle keys (<c>CPlayerSystem::RegisterInputMaps</c> 0x0055EAA0). The world keys register it and hand its actions to <see cref="OptionToggleKeys"/>.</summary>
    public const uint ToggleInputMap = 0x10000008;

    /// <summary>The priority that map is registered at (<c>CPlayerSystem::RegisterInputMaps</c> 0x0055EAA0).</summary>
    public const int ToggleMapPriority = 1000;

    /// <summary>
    /// The map-0x10000008 action named "Your cloak is visible.": in the dat's action map, but <c>CPlayerSystem::OnAction</c> (11.6096 0x00562600) has no case for it. Its switch covers
    /// 0x1000002A to 0x1000013F through a byte index at 0x005634F0 and a jump table at 0x005633BC, and the index sends 0x1000012F to the default case, which answers false.
    /// </summary>
    public const uint UnhandledCloakToggleAction = 0x1000012F;

    // The ids CPlayerModule::IsAutoSaveOption (0x0059B600) answers true for: sent at once as GameAction 0x0005.
    private static readonly FrozenSet<uint> AutoSaveIds =
        new uint[] { 0x00, 0x01, 0x02, 0x0F, 0x10, 0x11, 0x12, 0x19, 0x1B, 0x23, 0x24, 0x25, 0x26, 0x27, 0x2A, 0x2B, 0x2E, 0x2F, 0x31, 0x32, 0x33 }.ToFrozenSet();

    // The ids PlayerModule::GetDefaultOptionValue (0x005D3A30) answers true for.
    private static readonly FrozenSet<uint> RetailDefaultIds =
        new uint[] { 0x00, 0x02, 0x06, 0x08, 0x0A, 0x0D, 0x0E, 0x0F, 0x14, 0x15, 0x19, 0x1B, 0x23, 0x24, 0x25, 0x2A }.ToFrozenSet();

    private const string Stored = "retail's client only stores and sends it; ACE reads it";

    private static PlayerOptionDef Row(string name, int word, uint mask, uint id, uint action, string owner, string effect) =>
        new(name, word, mask, owner is "built" or "S23" or "server", effect) { Id = id, ToggleAction = action, Owner = owner };

    /// <summary>Keep combat targets in view: the camera tracks the attack target in melee and missile.</summary>
    public static PlayerOptionDef ViewCombatTarget { get; } = Row("ViewCombatTarget", 1, 0x80, 0x07, 0x10000078, "S23",
        "the camera tracks the attack target in melee and missile (ClientCombatSystem::UpdateTargetTracking 0x0056B690, CameraSet::TrackTarget 0x004583A0)");

    /// <summary>Main pack preferred: a pick-up goes to the main pack rather than the open side pack.</summary>
    public static PlayerOptionDef MainPackPreferred { get; } = Row("MainPackPreferred", 2, 0x4000, 0x29, 0x1000011D, "S23",
        "a pick-up goes to the main pack, else the open side pack (CPlayerSystem::PlaceInBackpack 0x0055E5E0)");

    /// <summary>The vivid targeting indicator: the bit the vivid target indicator reads from the session's option word.</summary>
    public static PlayerOptionDef VividTargetingIndicator { get; } = Row("VividTargetingIndicator", 1, 0x8000, 0x0E, 0x1000007F, "built",
        "flips the bit in the session's option word, which the vivid target indicator reads (VividTargetIndicator::UpdateDisplayState 0x004F6BF0)");

    /// <summary>Show tooltips: the world view's hover name tooltip.</summary>
    public static PlayerOptionDef ShowTooltips { get; } = Row("ShowTooltips", 1, 0x100, 0x08, 0x10000079, "S23",
        "the world view's tooltip is the name of the object under the pointer (UIElement_SmartBoxWrapper::RecvNotice_SmartBoxObjectFound 0x004E6760)");

    /// <summary>Side by side vitals: swaps the vitals window.</summary>
    public static PlayerOptionDef SideBySideVitals { get; } = Row("SideBySideVitals", 1, 0x200000, 0x13, 0x1000013E, "built",
        "chooses the side-by-side vitals window (0x100006D5) over the stacked one (0x100005FA) at once");

    /// <summary>Spell durations: the effects pages' countdowns.</summary>
    public static PlayerOptionDef SpellDuration { get; } = Row("SpellDuration", 1, 0x800000, 0x15, 0x10000086, "built",
        "the effects pages write each spell's remaining time (EffectInfoRegion::Update 0x004F2860 and 0x004F3160)");

    /// <summary>Disable most weather effects: no weather sky objects.</summary>
    public static PlayerOptionDef DisableMostWeatherEffects { get; } = Row("DisableMostWeatherEffects", 1, 0x10000, 0x04, 0x10000075, "S23",
        "no weather sky objects (SmartBox::EnableWeather 0x00451E10, GameSky::MakeObject 0x00507940)");

    /// <summary>Disable distance fog: no world fog.</summary>
    public static PlayerOptionDef DisableDistanceFog { get; } = Row("DisableDistanceFog", 2, 0x200000, 0x30, 0x1000012C, "S23",
        "no world fog (LScape::UseTime 0x005062E0, RenderDeviceD3D::SetFFFogUserDisabled 0x005A4010)");

    /// <summary>Always daylight outdoors: the landscape lit as at noon.</summary>
    public static PlayerOptionDef PersistentAtDay { get; } = Row("PersistentAtDay", 2, 0x1, 0x05, 0x10000076, "S23",
        "the landscape is lit as at day fraction 0.5 (LScape::SetDay 0x00505D40, LScape::set_landscape_lighting 0x00505F30)");

    /// <summary>The language filter.</summary>
    public static PlayerOptionDef FilterLanguage { get; } = Row("FilterLanguage", 2, 0x20000, 0x2C, 0x10000120, "S23",
        "a chat line's banned words become **** (ClientSystem::AddTextToScroll 0x005649F0, TabooTable::CheckCensors 0x00683050)");

    /// <summary>Show the helm: sent as 0x0005, so ACE re-sends the look.</summary>
    public static PlayerOptionDef ShowHelm { get; } = Row("ShowHelm", 2, 0x100000, 0x2F, 0x1000012A, "server",
        "sent as GameAction 0x0005; ACE re-sends the player's look (GameActionSetSingleCharacterOption, Creature_Networking.cs)");

    /// <summary>Show the cloak: as <see cref="ShowHelm"/>; its toggle action is not handled by retail (<see cref="UnhandledCloakToggleAction"/>).</summary>
    public static PlayerOptionDef ShowCloak { get; } = Row("ShowCloak", 2, 0x800000, 0x32, 0, "server",
        "sent as GameAction 0x0005; ACE re-sends the player's look (GameActionSetSingleCharacterOption, Creature_Networking.cs)");

    /// <summary>Ignore fellowship requests (excludes <see cref="FellowshipAutoAcceptRequests"/>).</summary>
    public static PlayerOptionDef IgnoreFellowshipRequests { get; } = Row("IgnoreFellowshipRequests", 1, 0x8, 0x02, 0x10000073, "server",
        "turning it on turns FellowshipAutoAcceptRequests off (CPlayerModule::OnChanged 0x0059B8F0); ACE refuses invites (Player_Fellowship.cs)");

    /// <summary>Accept fellowship requests automatically (excludes <see cref="IgnoreFellowshipRequests"/>).</summary>
    public static PlayerOptionDef FellowshipAutoAcceptRequests { get; } = Row("FellowshipAutoAcceptRequests", 1, 0x20000000, 0x12, 0x10000083, "server",
        "turning it on turns IgnoreFellowshipRequests off (CPlayerModule::OnChanged 0x0059B8F0); ACE accepts invites (Fellowship.cs)");

    /// <summary>Run by default (the run key inverts it), live.</summary>
    public static PlayerOptionDef ToggleRun { get; } = Row("ToggleRun", 1, 0x400, 0x0A, 0x1000007B, "S23",
        "run by default, applied at once (ACCmdInterp::UITogglesRun 0x0058BFB0, ACCmdInterp::RecvNotice_PlayerOptionChanged 0x0058C100)");

    /// <summary>Auto target: a melee or missile character selects its attacker, or the closest creature.</summary>
    public static PlayerOptionDef AutoTarget { get; } = Row("AutoTarget", 1, 0x2000, 0x0D, 0x1000007E, "S23",
        "melee and missile select the attacker, else the closest creature (ClientCombatSystem::AutoTarget 0x0056C9D0)");

    /// <summary>
    /// Coordinates on the radar: the radar's text strip shows the player's map coordinates while outdoors.
    /// </summary>
    public static PlayerOptionDef CoordinatesOnRadar { get; } = Row("CoordinatesOnRadar", 1, 0x400000, 0x14, 0x10000085, "built",
        "shows the player's map coordinates under the radar while outdoors (gmRadarUI::UpdateCoordinates 0x004D98E0)");

    /// <summary>
    /// The advanced combat UI (<c>PlayerModule::AdvancedCombatUI</c>, 11.6096 0x005D3E40: word 1 bit 0x1000): the combat window hides in every mode and an attack charges the floaty power bar 0x10000613 (docs/retail-ui.md section 23.8.1).
    /// </summary>
    public static PlayerOptionDef AdvancedCombatUI { get; } = Row("AdvancedCombatUI", 1, 0x1000, 0x0C, 0x1000007D, "built",
        "the combat window hides in every mode and an attack charges the floaty power bar 0x10000613 (gmCombatUI::RecvNotice_SetCombatMode 0x004CD210 reads it at the next combat mode change; here at once, --retail-power-bar restores retail's)");

    /// <summary>
    /// Auto-repeat attacks (<c>PlayerModule::AutoRepeatAttack</c>, 11.6096 0x005D3A90: word 1 bit 0x2): the power bar's run repeats only with it, and the jump bar reads it for <c>CommenceJump</c>'s CancelAttack
    /// (<see cref="Panels.AttackPowerDriver.OnJumpStarted"/>).
    /// </summary>
    public static PlayerOptionDef AutoRepeatAttack { get; } = Row("AutoRepeatAttack", 1, 0x2, 0x00, 0x10000071, "S23",
        "an attack repeats only with it, and a selection change or a failure cancels the run (ClientCombatSystem::ExecuteAttack 0x0056C8C0, RecvNotice_SelectionChanged 0x0056CAD0)");

    /// <summary>Appear offline (the friends tab's; not on the Character tab).</summary>
    public static PlayerOptionDef AppearOffline { get; } = Row("AppearOffline", 2, 0x1000, 0x27, 0, "built", "the friends tab's appear-offline box; ACE hides the player (Player.SetAppearOffline)") with { OnPage = false };

    /// <summary>
    /// Mouse turning (not on the Character tab; its action is in <c>OnAction</c>'s switch but not in the dat's action map). No window sets it: the Gameplay tab's Use Mouse Turning Settings sets the
    /// client preference <c>Input.UseMouseTurning</c> (<c>gmConfigUI::SetMouseTurningDefaults</c> 0x0049EB70), which the camera reads.
    /// </summary>
    public static PlayerOptionDef UseMouseTurning { get; } = Row("UseMouseTurning", 2, 0x400000, 0x31, 0x1000012D, "server",
        Stored + ": the 11.4186 client reads it only to toggle it (CPlayerSystem::OnAction 0x00562600; PlayerModule::SetOption); sent as GameAction 0x0005") with { OnPage = false };

    /// <summary>Lock the UI (the window locks; not on the Character tab).</summary>
    public static PlayerOptionDef LockUI { get; } = Row("LockUI", 2, 0x1000000, 0x33, 0, "built", "the window lock buttons and the UI lock (PlayerModule::LockUI 0x005D4330, GameWindowLocks)") with { OnPage = false };

    /// <summary>Accept corpse looting permissions (<c>/consent on|off</c> sets it too).</summary>
    public static PlayerOptionDef AcceptLootPermits { get; } = Row("AcceptLootPermits", 1, 0x80000, 0x10, 0x10000081, "server", Stored + " (Player_Death.cs); sent as GameAction 0x0005");

    /// <summary>
    /// Listen to allegiance chat (<c>/allegiance chat on|off</c> and <c>/join</c> set it too). Unlike the other five, no talk focus reads it: <c>EnableChatTalkFocuses</c> (0x0056F400) sets the
    /// allegiance focus by nothing, and the focus follows the allegiance room.
    /// </summary>
    public static PlayerOptionDef HearAllegianceChat { get; } = Row("HearAllegianceChat", 1, 0x40000000, 0x1B, 0x1000008C, "built",
        "an allegiance line is refused with 0x0551 while it is off (ClientCommunicationSystem::SendTurbineChat 0x0057E820, passed it by DoTurbineChat_Allegiance 0x0057F8B0 and OnChatCommand 0x005821A0); ACE joins the room");

    /// <summary>Listen to General chat.</summary>
    public static PlayerOptionDef HearGeneralChat { get; } = Row("HearGeneralChat", 2, 0x100, 0x23, 0x1000010E, "built", "the General chat focus (EnableChatTalkFocuses 0x0056F400); ACE joins the room");

    /// <summary>Listen to Trade chat.</summary>
    public static PlayerOptionDef HearTradeChat { get; } = Row("HearTradeChat", 2, 0x200, 0x24, 0x1000010F, "built", "the Trade chat focus (EnableChatTalkFocuses 0x0056F400); ACE joins the room");

    /// <summary>Listen to LFG chat.</summary>
    public static PlayerOptionDef HearLFGChat { get; } = Row("HearLFGChat", 2, 0x400, 0x25, 0x10000110, "built", "the LFG chat focus (EnableChatTalkFocuses 0x0056F400); ACE joins the room");

    /// <summary>Listen to Roleplay chat.</summary>
    public static PlayerOptionDef HearRoleplayChat { get; } = Row("HearRoleplayChat", 2, 0x800, 0x26, 0x10000112, "built", "the Roleplay chat focus (EnableChatTalkFocuses 0x0056F400); ACE joins the room");

    /// <summary>Listen to Society chat.</summary>
    public static PlayerOptionDef HearSocietyChat { get; } = Row("HearSocietyChat", 2, 0x80000, 0x2E, 0x10000125, "built", "the Society chat focus (EnableChatTalkFocuses 0x0056F400); ACE joins the room");

    /// <summary>The Character tab's sections, in retail's order.</summary>
    public static IReadOnlyList<PlayerOptionSection> Sections { get; } =
    [
        new("ID_CharacterOption_UIBehavior_Section",
        [
            ViewCombatTarget,
            Row("SalvageMultiple", 2, 0x80, 0x22, 0x10000093, "built", "the salvage window takes several materials at once (gmSalvageUI::IsItemSuitable 0x004CBC30)"),
            MainPackPreferred,
        ]),
        new("ID_CharacterOption_UIDisplay_Section",
        [
            VividTargetingIndicator, ShowTooltips,
            CoordinatesOnRadar,
            SideBySideVitals, SpellDuration, DisableMostWeatherEffects, DisableDistanceFog, PersistentAtDay,
            Row("DisableHouseRestrictionEffects", 1, 0x2000000, 0x16, 0x10000087, "none",
                "not built: Lifestone's physics has no house barrier (ACCWeenieObject::CanMoveInto 0x0058E870 plays the house's script on a refused mover)"),
            Row("UseCraftSuccessDialog", 1, 0x80000000, 0x1A, 0x1000008B, "built", "the craft chance dialog (ItemHolder::TargetAcquired 0x00589D20; ACE RecipeManager.cs)"),
            Row("ConfirmVolatileRareUse", 2, 0x40000, 0x2D, 0x10000123, "built", "the rare gem confirmation (ItemHolder::UseObject 0x005898B0; ACE Gem.cs)"),
            Row("DisplayTimeStamps", 2, 0x40, 0x21, 0x10000092, "built", "chat time stamps (ClientSystem::AddTextToScroll 0x005649F0)"),
            FilterLanguage, ShowHelm, ShowCloak,
        ]),
        new("ID_CharacterOption_Grouping_Section",
        [
            Row("IgnoreAllegianceRequests", 1, 0x4, 0x01, 0x10000072, "server", Stored + " (Player_Allegiance.cs); sent as GameAction 0x0005"),
            IgnoreFellowshipRequests,
            Row("DisplayAllegianceLogonNotifications", 1, 0x8000000, 0x18, 0x10000089, "server", Stored + " (Player_Allegiance.cs)"),
            Row("FellowshipShareXP", 1, 0x40000, 0x0F, 0x10000080, "built", "the fellowship window's create (gmFellowshipUI::CreateFellowship 0x0048FA10); sent as GameAction 0x0005"),
            Row("FellowshipShareLoot", 1, 0x100000, 0x11, 0x10000082, "server", Stored + " (Fellowship.cs); sent as GameAction 0x0005"),
            FellowshipAutoAcceptRequests,
        ]),
        new("ID_CharacterOption_OtherPlayers_Section",
        [
            AcceptLootPermits,
            Row("UseDeception", 1, 0x200, 0x09, 0x1000007A, "server", Stored + " (Player.cs)"),
            Row("AllowGive", 1, 0x40, 0x06, 0x10000077, "server", Stored + " (Player_Inventory.cs)"),
            Row("IgnoreTradeRequests", 1, 0x20000, 0x03, 0x10000074, "server", Stored + ": retail's client reads it only to toggle it (CPlayerSystem::OnAction 0x00562600); ACE Player_Trade.cs refuses the request"),
            Row("DragItemOnPlayerOpensSecureTrade", 1, 0x4000000, 0x17, 0x10000088, "built", "a drag onto a player opens the trade (ItemHolder::AttemptPlaceIn3D 0x00589430)"),
            Row("DisplayDateOfBirth", 2, 0x2, 0x1C, 0x1000008D, "server", Stored + " (AppraiseInfo.cs)"),
            Row("DisplayAge", 2, 0x20, 0x1D, 0x1000008E, "server", Stored + " (AppraiseInfo.cs)"),
            Row("DisplayChessRank", 2, 0x4, 0x1E, 0x1000008F, "server", Stored + " (AppraiseInfo.cs)"),
            Row("DisplayFishingSkill", 2, 0x8, 0x1F, 0x10000090, "server", Stored + " (AppraiseInfo.cs)"),
            Row("DisplayNumberDeaths", 2, 0x10, 0x20, 0x10000091, "server", Stored + " (AppraiseInfo.cs)"),
            Row("DisplayNumberCharacterTitles", 2, 0x2000, 0x28, 0x1000011B, "server", Stored + " (AppraiseInfo.cs)"),
        ]),
        new("ID_CharacterOption_CharacterBehavior_Section",
        [
            ToggleRun,
            AdvancedCombatUI,
            AutoTarget, AutoRepeatAttack,
            Row("UseChargeAttack", 1, 0x10000000, 0x19, 0x1000008A, "server", Stored + " (Player_Melee.cs); sent as GameAction 0x0005"),
            Row("LeadMissileTargets", 2, 0x8000, 0x2A, 0x1000011E, "server", Stored + " (Creature_Missile.cs); sent as GameAction 0x0005"),
            Row("UseFastMissiles", 2, 0x10000, 0x2B, 0x1000011F, "server", Stored + " (Creature_Missile.cs); sent as GameAction 0x0005"),
        ]),
        new("ID_CharacterOption_Chat_Section",
        [
            Row("StayInChatMode", 1, 0x800, 0x0B, 0x1000007C, "built", "the Enter key stays in chat mode (ChatInterface::HandleEnterKey 0x004F5F30)"),
            HearAllegianceChat, HearGeneralChat, HearTradeChat, HearLFGChat, HearRoleplayChat, HearSocietyChat,
        ]),
    ];

    /// <summary>The options set from other windows (the friends tab, the Gameplay tab, the window locks).</summary>
    public static IReadOnlyList<PlayerOptionDef> OffPage { get; } = [AppearOffline, UseMouseTurning, LockUI];

    /// <summary>The Character tab's 49 options, in page order.</summary>
    public static IEnumerable<PlayerOptionDef> All => Sections.SelectMany(static s => s.Options);

    /// <summary>Every option: the page's and the three off-page ones.</summary>
    public static IEnumerable<PlayerOptionDef> Every => All.Concat(OffPage);

    /// <summary>The options that do in Lifestone what they do in retail.</summary>
    public static IEnumerable<PlayerOptionDef> Honoured => All.Where(static o => o.Honoured);

    private static readonly FrozenDictionary<uint, PlayerOptionDef> ByIds = Every.ToFrozenDictionary(static o => o.Id);
    private static readonly FrozenDictionary<string, PlayerOptionDef> ByNames = Every.ToFrozenDictionary(static o => o.Name, StringComparer.Ordinal);
    private static readonly FrozenDictionary<uint, PlayerOptionDef> ByActions = Every.Where(static o => o.ToggleAction != 0).ToFrozenDictionary(static o => o.ToggleAction);

    /// <summary>The option with retail's id, or null.</summary>
    public static PlayerOptionDef? ById(uint id) => ByIds.GetValueOrDefault(id);

    /// <summary>The option with retail's name, or null.</summary>
    public static PlayerOptionDef? ByName(string name) => ByNames.GetValueOrDefault(name);

    /// <summary>The option a map-0x10000008 action toggles, or null (also for <see cref="UnhandledCloakToggleAction"/>).</summary>
    public static PlayerOptionDef? ByToggleAction(uint action) => ByActions.GetValueOrDefault(action);

    /// <summary>True for the ids whose retail default is on (<c>PlayerModule::GetDefaultOptionValue</c> 0x005D3A30).</summary>
    public static bool IsRetailDefaultOn(uint id) => RetailDefaultIds.Contains(id);

    /// <summary>True for the ids retail sends at once as GameAction 0x0005 (<c>CPlayerModule::IsAutoSaveOption</c> 0x0059B600).</summary>
    public static bool IsAutoSave(uint id) => AutoSaveIds.Contains(id);

    /// <summary>The listen option of a TurbineChat chat type (<see cref="ChatRooms.ChatTypes"/>), or null (Olthoi has none: <c>CPlayerSystem::IsOlthoi</c> decides).</summary>
    public static PlayerOptionDef? HearOptionOf(uint chatType) => chatType switch
    {
        ChatRooms.ChatTypes.Allegiance => HearAllegianceChat,
        ChatRooms.ChatTypes.General => HearGeneralChat,
        ChatRooms.ChatTypes.Trade => HearTradeChat,
        ChatRooms.ChatTypes.Lfg => HearLFGChat,
        ChatRooms.ChatTypes.Roleplay => HearRoleplayChat,
        ChatRooms.ChatTypes.Society => HearSocietyChat,
        _ => null,
    };
}
