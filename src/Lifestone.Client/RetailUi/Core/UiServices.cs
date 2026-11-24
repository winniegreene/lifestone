using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Rendering;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;

namespace Lifestone.Client.RetailUi.Core;

/// <summary>
/// The dice the UI rolls: retail's <c>Random::RollDice</c>, which the media machine uses for pause lengths and for the
/// probability of jumps, messages and state changes (<see cref="UiMediaMachine"/>). Injected so tests are deterministic.
/// </summary>
public interface IUiRandom
{
    /// <summary>A value in [<paramref name="min"/>, <paramref name="max"/>].</summary>
    double RollDice(double min, double max);
}

/// <summary>An <see cref="IUiRandom"/> over a seeded <see cref="Random"/> (the default; same seed, same rolls).</summary>
/// <param name="seed">The seed.</param>
public sealed class UiSeededRandom(int seed) : IUiRandom
{
    private readonly Random _random = new(seed);

    /// <inheritdoc/>
    public double RollDice(double min, double max) => min + (_random.NextDouble() * (max - min));
}

/// <summary>
/// Where UI sounds go: the media machine's sound entries (<c>MediaMachine::Update_Sound</c>, 11.4186 0x004658B0,
/// 11.6096 0x004659E0) and, later, the widgets' clicks. A narrow seam the host adapts to the portal track's
/// <c>ISoundSink</c> (m2-plan.md §4.8) once that lands; the runtime never plays audio itself.
/// </summary>
public interface IUiSoundSink
{
    /// <summary>Plays sound type <paramref name="soundType"/> of SoundTable <paramref name="soundTableId"/> from the listener's position (<c>SoundManager::PlaySoundFromCenter</c>).</summary>
    void PlayFromCenter(uint soundTableId, uint soundType);

    /// <summary>Plays Wave <paramref name="waveId"/> from the listener's position at <paramref name="volume"/> (a sound entry with no sound type).</summary>
    void PlayWaveFromCenter(uint waveId, float volume);
}

/// <summary>An <see cref="IUiSoundSink"/> that plays nothing (the default where no host sink is wired).</summary>
public sealed class NullUiSoundSink : IUiSoundSink
{
    /// <summary>The one instance.</summary>
    public static readonly NullUiSoundSink Instance = new();

    private NullUiSoundSink()
    {
    }

    /// <inheritdoc/>
    public void PlayFromCenter(uint soundTableId, uint soundType)
    {
    }

    /// <inheritdoc/>
    public void PlayWaveFromCenter(uint waveId, float volume)
    {
    }
}

/// <summary>
/// The retail UI glitches Lifestone fixes by default, each of which the host can restore (the fidelity rule of
/// docs/milestones/m1-explore-dereth.md: a glitch fix is the documented default and a flag restores retail;
/// docs/retail-ui.md §14).
/// </summary>
[Flags]
public enum UiRetailGlitches : long
{
    /// <summary>Every fix on (the default).</summary>
    None = 0,

    /// <summary>
    /// Retail's dialog queueing (<see cref="Dialogs.DialogFactory.RetailQueueing"/>): a dialog a topmost one displaced is
    /// dropped, a closed waiting dialog opens later anyway, and the dialogs waiting behind one that is not created keep
    /// waiting.
    /// </summary>
    DialogQueueing = 1,

    /// <summary>
    /// Retail's hit test through an A8 mask (<see cref="UiImage.PointTestOverlay(int, int, bool)"/>): the pixel's dword
    /// with its alpha byte masked off, so the next three alpha bytes decide.
    /// </summary>
    A8PointTest = 2,

    /// <summary>
    /// Retail's release of the pressed keys when the window loses the focus (<see cref="Input.UiInputRouter.RetailFocusLoss"/>):
    /// the end it fires for each held action names input map 0, which the action map does not have, so the action counts
    /// as an impulse and does not end. A held auto-repeating or continuous action keeps repeating, and every held action
    /// stays in progress, until its key is pressed and released again.
    /// </summary>
    FocusLossActions = 4,

    /// <summary>
    /// Retail's heritage tabs (<c>gmCharGenMainUI::ListenToElementMessage</c>, 11.4186 0x004E9450, 11.6096 0x004EA0E0): the profession, skills and
    /// town tabs come back when a heritage is chosen after an Olthoi heritage hid them, except for the Lugian button, whose id the handler
    /// does not list. Retail leaves the tabs hidden after Olthoi then Lugian until the page changes; Lifestone shows them at once.
    /// </summary>
    CharGenHeritageTabs = 8,

    /// <summary>
    /// Retail's summary page names only heritages 1 to 4 (<c>gmCGSummaryPage::SetSummaryText</c>, 11.4186 0x0047B1D0, 11.6096 0x0047B590): the "Heritage:" line is
    /// empty for the Shadowbound, Gear Knight, Tumerok, Lugian, Empyrean, Penumbraen, Undead and Olthoi characters, whose heritages the page predates.
    /// Lifestone names every heritage.
    /// </summary>
    CharGenSummaryHeritage = 16,

    /// <summary>
    /// Retail's camera on the appearance page (<c>gmCGAppearancePage::Update</c>, 11.4186 0x0047E8F0, 11.6096 0x0047ECA0): every update, which runs when the page is
    /// shown again, on Random and on a gender button, puts the camera at the face whatever the half showing and leaves the zoom flag untouched, so the clothes half
    /// shows over a close-up of the head and the zoom-out button does nothing until zoom-in has been pressed. Lifestone keeps the camera where the zoom state says.
    /// </summary>
    CharGenAppearanceCamera = 32,

    /// <summary>
    /// Retail's empty name (<c>gmCGSummaryPage::ListenToElementMessage</c>, 11.4186 0x0047BF40, 11.6096 0x0047C300; <c>gmCharGenMainUI::DoFinish</c>, 0x004E9170, 0x004E9E00): an edit that leaves the name field
    /// empty does not reach the state, so the state keeps the last non-empty text ("Bob", or "B" after backspacing) and Finish creates a character under a name the
    /// field does not show. Lifestone clears the state's name, so Finish says there is no name.
    /// </summary>
    CharGenEmptyName = 64,

    /// <summary>
    /// Retail's held headgear (<c>gmCGAppearancePage::SetChoice</c>, 11.4186 0x0047D4B0, 11.6096 0x0047D860): the face half holds the headgear style and takes the hat
    /// off, and only the clothes half gives it back, so a headgear chosen and then left in the face half (Next, a tab, Finish), or rolled by Random on the summary page
    /// while the appearance page is in the face half, is dropped from the created character. Lifestone gives it back when the page is left and holds the state's
    /// headgear again when the face half shows.
    /// </summary>
    CharGenHeldHeadgear = 128,

    /// <summary>
    /// Retail's stale effects info box (<c>gmEffectsUI::RebuildList</c>, 11.6096 0x004B8F70): when the registry has nothing in effect at all, the function returns before
    /// <c>UpdateSelection</c> (0x004B8BB0), so the last spell to end leaves its name and description in the info box and its selection standing. Lifestone clears the selection and the info box when the list empties.
    /// </summary>
    EffectsStaleInfo = 256,

    /// <summary>
    /// Retail's single confirmation slot (<c>gmGamePlayUI::MakeGameplayConfirmationDialog</c>, called by the request handlers at 11.6096 0x004EC700 to 0x004ECA50): a second server question
    /// is dropped while one is open. Lifestone queues the dialogs (M5 6 u1; <c>ServerConfirmation</c>).
    /// </summary>
    ConfirmationSingleSlot = 512,

    /// <summary>
    /// Retail's clipped stack count (M5 7 D132; <c>UIElement_UIItem::UpdateQuantityDisplay</c>, 11.6096 0x004E2A30, writes plain "%d"): five or more digits are wider than the
    /// cell's quantity text, which then starts at the cell's left edge and loses its last digit ("2500(" for 25,000). Lifestone fits the count (<see cref="Widgets.UiItem"/>).
    /// </summary>
    StackCountClip = 1024,

    /// <summary>
    /// Retail's journal page list double click (<c>gmPageListUI::ListenToElementMessage</c>, 11.6096 0x00494AA0, and <c>CheckForDoubleClick</c> 0x00493420): a press on the list reselects the selected row twice
    /// (the list's own press message, then its <c>MouseDown</c>), so the two halves of the "double click" come from one press, and a second click on the selected row opens its page however long after the
    /// first it comes. Lifestone counts one click per press, so only a second press within the second opens it (<see cref="Panels.GamePageListTab"/>).
    /// </summary>
    JournalDoubleClick = 2048,

    /// <summary>
    /// Retail's journal timer fields (<c>gmJournalUI::ResetTimer</c>, 11.6096 0x00495430, and <c>SaveThisPage</c> 0x00495640 read them with <c>wcstoul</c> in base 0): "08" and "09" read as 0 (a leading zero
    /// is octal) and "-1" as 4,294,967,295, whose seconds wrap in 32-bit integers so the timer ends at once. Lifestone reads the leading decimal digits (<see cref="Panels.JournalRules.ReadTimerField"/>).
    /// </summary>
    JournalTimerFields = 4096,

    /// <summary>
    /// Retail's stale contract details (quest page e1; <c>gmContractsUI::UpdateButtons</c>, 11.6096 0x004994E0): with no row selected, or a selected contract the ContractTable lacks, it returns
    /// without touching the details, and a contract that names cell 0 for a place leaves that place's text as it was, so the tab goes on showing an earlier contract's status, contact, places,
    /// notes and timer. Lifestone clears them (<see cref="Panels.GameContractsTab"/>). Value 8192 (the journal, slice e2, holds 2048 and 4096).
    /// </summary>
    ContractsStaleDetails = 8192,

    /// <summary>
    /// Retail's selection by row (quest page e1; <c>gmContractsUI::RebuildContractListbox</c>, 11.6096 0x00499F80): the selected row's index is kept across a rebuild, so a header click or a tracker
    /// change that reorders the list selects another contract, and Abandon then names it. Lifestone keeps the selected contract (<see cref="Panels.GameContractsTab"/>). Value 16384.
    /// </summary>
    ContractsRowSelection = 16384,

    /// <summary>
    /// Retail's house tab text (the map page; <c>gmHouseUI::DisplayLocation</c>, 11.6096 0x004A3210, and <c>HousePayment::GetName</c>, 0x005BBC90): the location's S and W by the cell's column or row below 1024, so the cells
    /// within half a unit north or east of the centre read 0.1S to 0.4S, and a plural with no plural name always "s". Lifestone follows the coordinate's sign, as the map does, and adds "es" after an s or an x
    /// (<see cref="Panels.HouseRules"/>). Value 32768.
    /// </summary>
    HouseTabText = 32768,

    /// <summary>
    /// Retail's item use (docs/retail-ui.md "Using one item on another"): the pointer's hover search runs at the mouse behind every window (<c>Global_Loop</c> 11.6096 0x004E62B0 calls
    /// <c>UIElement_SmartBoxWrapper::FindObject</c> 0x004E60C0, which searches the world unless the element is an item cell), so over a window the pointer can claim an object a click there cannot reach; and an
    /// empty mana stone used on the player asks to destroy "your" player (<c>ItemHolder::TargetAcquired</c> 0x00589D20 tests the stone, not the target). Lifestone searches the world only over the 3D view and
    /// sends the stone on the player without the prompt (ACE cancels it).
    /// </summary>
    TargetUse = 65536,

    /// <summary>
    /// Retail's stale spell selection (<c>gmSpellbookUI::AddSpell</c>, 11.6096 0x0048BA80, <c>DeleteSpell</c> 0x0048C030; <c>SpellCastSubMenu::UpdateFromPlayerModule</c> 0x004C7160): a rebuilt spellbook list highlights
    /// no cell while the selected id stays, so Delete asks about a spell no cell shows (one a filter hides, or one already removed, which ACE refuses silently) and each click queues another question; and a spell
    /// bar keeps a removed spell as its unhighlighted selection, which the cast button then sends. Lifestone re-highlights the selection, asks only about a spell the list shows, one question at a time, and clears
    /// a removed spell's selection (<see cref="Panels.GameSpellbookPage"/>, <see cref="Panels.GameSpellcastingPanel"/>). Value 131072 (target use holds 65536).
    /// </summary>
    SpellbookDelete = 131072,

    /// <summary>
    /// Retail's buy-rate reading (<c>PStringBase&lt;unsigned short&gt;::to_int32</c>, 11.6096 0x00489EC0, base 0 as <c>wcstol</c>): the box takes digits only, so of base 0 only the leading-zero octal is reachable ("050" is 40, "08" and "09" read 0),
    /// and the typed text stays in the box. Lifestone reads decimal and writes the amount back (<see cref="Panels.SpellPageRules.ParseBuyRate"/>). Value 262144.
    /// </summary>
    BuyRateParse = 262144,

    /// <summary>
    /// Retail's Magic-mode ghost on the toolbar's numbers (<c>gmToolbarUI::RecvNotice_SetCombatMode</c>, 11.6096 0x004BE2A0, <c>AddShortcut</c> 0x004BE630): the ghost is set once at the mode change, so a shortcut
    /// added, moved or rebuilt in Magic mode (and an object that arrives after its shortcut) shows its number unghosted until the mode changes again. Lifestone ghosts every item slot's number while the mode is
    /// Magic (<see cref="Toolbar.GameHotbar"/>). Value 524288.
    /// </summary>
    HotbarMagicGhost = 524288,

    /// <summary>
    /// Retail's stack entry box parse (the toolbar's split amount; <c>gmToolbarUI::ListenToElementMessage</c>, 11.6096 0x004BFB20, over <c>wcstoul(text, 0, 0)</c>): base 0, so a leading zero reads the rest as octal ("010" is 8, "08" is 0
    /// and so 1). Lifestone reads the digits as decimal (<see cref="Selection.GameStackSplit.ParseAmount"/>). Value 1048576.
    /// </summary>
    StackEntryOctal = 1048576,

    /// <summary>
    /// Retail's stale coin total on the toolbar (<c>gmToolbarUI::RecvNotice_ItemAttributesChanged</c>, 11.6096 0x004C0580, runs the selection again only when the selected stack's size changes): a selected pyreal stack's "(of N)" keeps the
    /// total it showed when coins arrive in another stack. Lifestone rewrites the name with the fresh total and keeps the split (<see cref="Selection.GameStackSplit.CoinTotalStale"/>). Value 2097152.
    /// </summary>
    StaleCoinTotal = 2097152,

    /// <summary>
    /// Retail's cross-list no-move test (<c>UIElement_ItemList::AcceptDragObject</c>, 11.6096 0x004E4EE0): the cell's index in the list is compared with the item's place in the cell's own container, another list, so an item at slot k of
    /// a side pack dropped on that pack's cell at index k or k+1 sends nothing. Lifestone compares only within the list's own container (<see cref="Panels.GamePlaceRules.ListDrop"/>). Value 4194304.
    /// </summary>
    DropCrossListNoMove = 4194304,

    /// <summary>
    /// Retail's vendor window (<c>gmVendorUI</c>, docs/retail-ui.md section 23.11.1): every 0062 and menu choice selects the category's first row, listed or not (G1); the menu keeps its index, not its category (G2); a row no
    /// category covers is never listed (G3); the quantity overlay stays on every cell selected before (G4); "buy this" buys a stackable line's split and drops the whole line (G5); a split stack waits in the sell list as the original
    /// (G6); the alternate currency's count is the 0062's less the last spend (G7); a shop row shows its buy line's amount after a 0062 (G8). Its plural (G9) is every window's, <see cref="ObjectPlural"/>. Value 8388608.
    /// </summary>
    VendorWindow = 8388608,

    /// <summary>
    /// Retail's examine view rebuild (<c>gmExaminationUI::SetAppraiseInfo</c>, 11.6096 0x004ADE60, calls <c>BasicCreatureExamineUI::Init</c> 0x004ABD40 for every answer): the 3D copy is made again at each re-ask's answer, so a creature
    /// examined out of peace restarts its idle every 0.75 s. Lifestone makes it again only when the object, its Setup or its appearance changed (<see cref="Panels.GameExaminePanel"/>). Value 16777216.
    /// </summary>
    ExamineViewRebuild = 16777216,

    /// <summary>
    /// Retail's examine window lifecycle (<c>gmExaminationUI::RecvNotice_ExamineObject</c>, 11.6096 0x004ABB30, and <c>SetAppraiseInfo</c> 0x004ADE60): the window keeps the last object's page until the answer and is shown only at
    /// the first answer; the close button only hides it, so the wait and the busy count stay and a late answer shows it again; and an empty answer to a re-ask about a held creature flips to an empty item page. Lifestone shows
    /// the window at once with "???" values, ends the wait at a close, and keeps the page on an empty re-ask answer (<see cref="Panels.GameExaminePanel"/>). Value 33554432.
    /// </summary>
    ExamineWindowLifecycle = 33554432,

    /// <summary>
    /// Retail's first coordinates on the radar (<c>gmRadarUI::UpdateCoordinates</c>, 11.6096 0x004D98E0): the text is rewritten only when the coordinates differ from the last written, which start
    /// at 0.0, 0.0 (the constructor, 0x004D9400), so a first outdoor cell reading exactly 0.0, 0.0 shows an empty strip until the player crosses a cell. Lifestone always writes the first
    /// (<see cref="Radar.GameRadar"/>). Value 67108864.
    /// </summary>
    RadarCoordinatesCache = 67108864,

    /// <summary>
    /// Retail's radar tooltip (<c>gmRadarUI::DrawObjects</c>, 11.6096 0x004D9FE0): the name is set for each nearer blip in turn as the list is walked, so two blips of different names under the
    /// mouse remake the tooltip every update and it never times out. Lifestone sets the nearest blip's name once (<see cref="Radar.GameRadar"/>). Value 134217728.
    /// </summary>
    RadarTooltipChurn = 134217728,

    /// <summary>
    /// Retail's blank radar (<c>gmRadarUI::DrawObjects</c> 0x004D9FE0 picks before <c>DrawBlip</c> 0x004D9690 reads <c>ClientUISystem::m_bRadarBlank</c>): while the server blanks the radar, the
    /// mouse still names the hidden blips and a click selects them. Lifestone names and selects nothing on a blank radar (<see cref="Radar.GameRadar"/>). Value 268435456.
    /// </summary>
    RadarBlankPick = 268435456,

    /// <summary>
    /// Retail's radar lock button after a press released off it (<c>UIElement_Button::UpdateState_</c>, 11.6096 0x004720B0; <c>gmRadarUI::ListenToElementMessage</c> 0x004D8210 hears only the
    /// click): the button stays in its pressed state, which has no image, until the lock next changes. Lifestone puts the lock's look back (<see cref="Radar.GameRadar"/>). Value 536870912.
    /// </summary>
    RadarLockPress = 536870912,

    /// <summary>
    /// Retail's power bar (<see cref="Panels.AttackPowerDriver"/>, <see cref="Panels.GameCombatPanel"/>; docs/retail-ui.md section 23.8.1). The AdvancedCombatUI option takes effect only at the next combat mode change
    /// (<c>ClientCombatSystem::SetCombatMode</c>, 11.6096 0x0056CB80, latches it; no option-changed handler reads it). The attack and the jump share one build (<c>buildInProgress</c>): an attack released while the jump
    /// bar charges takes the jump's level as its power and clears the build, so the jump goes at the minimum extent; a 0x01B8 shows the attack's power on the jump bar; a swing's 0x01A7 restarts the jump's charge; and a basic
    /// click released during the charge below the slider is lost. Lifestone applies the option at once and keeps the attack and the jump apart. Value 1073741824.
    /// </summary>
    PowerBar = 1073741824,

    /// <summary>
    /// Retail's credits pictures (<c>gmCreditsUI::ScrollPictures</c>, 11.6096 0x004E82A0): a picture that left the top is removed by moving the last picture into its slot, so the list's last is no
    /// longer the lowest picture; every fourth picture is then placed exactly on the one before it and hides it, and the pictures that leave the top after the first are never deleted. Lifestone
    /// removes the first and keeps the order (<see cref="Screens.CreditsRules.RemoveFirst"/>). Value 1 &lt;&lt; 31.
    /// </summary>
    CreditsPictures = 1L << 31,

    /// <summary>Retail's interface volume (glitch G1 of the Config tab, docs/retail-ui.md section 21.8.1): the interface slider does nothing and the interface sounds follow the effects slider (<c>SoundManager::GetAttenuation</c>, 11.6096 0x00550C30). Value 1 &lt;&lt; 32.</summary>
    InterfaceVolume = 1L << 32,

    /// <summary>Retail's ambient volume (glitch G2): the ambient slider applies twice, so its level is squared (<c>SoundManager::PlayAmbientSound</c> 0x00551430, then <c>GetAttenuation</c>). Value 1 &lt;&lt; 33.</summary>
    AmbientVolume = 1L << 33,

    /// <summary>Retail's mouse turning lines (glitch G3): all three slider lines name 0.950000 as the new value (<c>gmConfigUI::SetMouseTurningDefaults</c>, 0x0049EB70). Value 1 &lt;&lt; 34.</summary>
    MouseTurningText = 1L << 34,

    /// <summary>Retail's volume slider state (glitch G4): a sound's slider is ghosted or live only when its toggle is clicked, not when the page refreshes (<c>UIOption_CheckboxSlider::Refresh</c>, 0x004849D0). Value 1 &lt;&lt; 35.</summary>
    OptionSliderState = 1L << 35,

    /// <summary>Retail's stale option rows: an outside write of a preference (an <c>@render</c> command, a host) leaves the open Config tab's row on its old value until Apply, Reset, Defaults or the next reload (<c>PlayerOptionPage</c> listens to no preference notice, 11.6096 0x004F3340 to 0x004F37E0). Value 1 &lt;&lt; 36.</summary>
    OptionStaleRows = 1L << 36,

    /// <summary>
    /// Retail's row defaults in the keyboard configuration window (<c>gmKeyboardUI::InitOptions</c>, 11.6096 0x004DE540): the dat's game map unfiltered with the engine map merged in
    /// unforced and checked against the live map, so after Defaults some rows show a default the live map does not hold (Alt+1 to Alt+4 on quickslots 10 to 13) and count as changed. Lifestone reads
    /// every row's defaults from the map the Defaults button builds (<see cref="Input.RetailKeyMapSession"/>). Value 1 &lt;&lt; 37.
    /// </summary>
    KeymapDefaults = 1L << 37,

    /// <summary>
    /// Retail's release behind the keyboard window's can't-overwrite dialog (<c>UIOption_ActionKeyMap::KeyHitHandler</c>, 11.6096 0x004898A0, answers false there, so
    /// <c>CInputManager_WIN32::FireInputEvent</c> 0x00689890 searches the input maps with the same release and a binding of it fires behind the dialog). Lifestone eats it. Value 1 &lt;&lt; 38.
    /// </summary>
    KeymapRefusalRelease = 1L << 38,

    /// <summary>
    /// Retail's overwrite of a rejected key map file at exit (<c>gmClient::InitKeymap</c> 0x00402FE0 sets "loaded" even when the file was rejected, and <c>gmClient::Cleanup</c> 0x00401EC0
    /// then writes the defaults over it, so one bad line loses the whole hand-edited file). Lifestone keeps a rejected file at exit (OK and Save As still write it on purpose). Value 1 &lt;&lt; 39.
    /// </summary>
    KeymapOverwriteRejected = 1L << 39,

    /// <summary>
    /// Retail's chat command quirks (docs/retail-ui.md section 21.2): the focus channels 7 to 12 test the allegiance listen option and send the allegiance chat type (<c>ClientCommunicationSystem::OnChatCommand</c>,
    /// 11.6096 0x005821A0); the spam line says 0 seconds (<c>SendTurbineChat</c>, 0x0057E820); a failing command that printed its own line also prints "That is not a valid command." (<c>DoCommand</c>, 0x0057EFF0); the squelch tab's two
    /// squelch buttons read enabled with an empty name after a refresh (<c>gmSquelchUI::UpdateButtons</c>, 0x0048C520); the squelch list stops at the first empty entry (<c>NextSquelchIteration</c>, 0x0058A790); and
    /// <c>/notell</c> with any one word but off squelches tells (<c>DoNoTell</c>, 11.4186 0x0056FBD0). Value 1 &lt;&lt; 40.
    /// </summary>
    ChatCommands = 1L << 40,

    /// <summary>
    /// Retail parses text tags anywhere in a chat line (<c>UIElement_Text::InqGlyphs</c>, 11.6096 0x00469130, over the whole line <c>Handle_Communication__HearSpeech</c>, 0x00572070, composes), so a
    /// player's message can carry a working tell link or hide text shaped like a tag. Lifestone parses only the client-composed head of the line (the sender's name) and draws the message as written
    /// (<see cref="Chat.ChatDisplayLine"/>). Value 1 &lt;&lt; 41.
    /// </summary>
    ChatMessageTags = 1L << 41,

    /// <summary>
    /// Retail's floating chats keep their old opacities after a Chat tab change until the next world entry: only the main chat hears the opacity options
    /// (<c>gmFloatyMainChatUI::RecvNotice_GameplayOptionChanged</c>, 11.6096 0x004D31D0; <c>ChatInterface::RecvNotice_GameplayOptionChanged</c>, 0x004F3D40, takes the mask alone). Lifestone gives every chat
    /// window each new opacity at once. Value 1 &lt;&lt; 42.
    /// </summary>
    ChatFloatyOpacityAtLogin = 1L << 42,

    /// <summary>
    /// Retail's allegiance tab (the social page; <c>gmAllegianceUI</c>, 11.6096 0x00490B90 to 0x004933F0): a missing AllegianceRank property reads as rank 0, so the rank line shows a negative
    /// "buffed" rank (<c>UpdatePlayerData</c> 0x00491610); a member's login notice writes its chat line and leaves the online marks stale (<c>RecvNotice_AllegianceLogin</c> 0x00492500); and an allegiance request
    /// the server closes is answered No (<c>RecvNotice_AbortConfirmationRequest</c> 0x00491060). Lifestone treats a missing rank as not buffed, redraws the marks from the notice and sends nothing for a closed
    /// request (<see cref="Panels.GameAllegianceTab"/>). Value 1 &lt;&lt; 43.
    /// </summary>
    AllegianceTab = 1L << 43,

    /// <summary>
    /// Retail's fellowship tab (the social page; <c>gmFellowshipUI</c>): a fellow selected in the world selects its row without refreshing the buttons (<c>UpdateFellowSelection</c> 11.6096
    /// 0x0048F3D0); a non-leader of an open fellowship with no player selected keeps Recruit's state (<c>UpdateButtons</c> 0x0048E9A0); Open/Close flips the shown word before the server answers; the share
    /// sums 32 bits; the even share truncates a float (six fellows 44, eight 34). Value 1 &lt;&lt; 44.
    /// </summary>
    FellowshipTab = 1L << 44,

    /// <summary>
    /// Retail's friends tab (the social page; <c>gmFriendsUI</c>): a status change of the selected friend clears the selection (<c>ServerSays_UpdateFriend</c> 11.6096 0x0048DFB0), and Add is
    /// enabled with an empty name entry after a list change or a selection (<c>UpdateButtons</c> 0x0048D580). Value 1 &lt;&lt; 45.
    /// </summary>
    FriendsTab = 1L << 45,

    /// <summary>
    /// Retail's stale books page (<c>gmBookUI::CloseBook</c>, 11.6096 0x004BC190): closing a book forgets it but leaves the title, the page text, the menu rows, the "Page N" label and the text's
    /// editable state as they were, so the page opened again by its toggle shows the last book frozen (still editable when its last page was the player's; nothing typed is sent), and before any book the
    /// layout's editable page shows. Lifestone clears them and makes the text read-only (<see cref="Panels.GameBookPage"/>). Value 1 &lt;&lt; 46.
    /// </summary>
    BookStalePage = 1L << 46,

    /// <summary>
    /// Retail's blank-row jump (<c>gmBookUI::SetCurPage</c>, 11.6096 0x004BC200): choosing a "(blank)" row two or more past the last page says "The &lt;book&gt; is already open to a blank page" whatever
    /// page is open. Lifestone goes to the first new page under SetCurPage's own rules (<see cref="Panels.BookModel.SetCurPage"/>). Value 1 &lt;&lt; 47.
    /// </summary>
    BookBlankJump = 1L << 47,

    /// <summary>
    /// Retail's endless wait (<c>gmBookUI</c>'s request flag): a request the server never answers (ACE answers nothing for a book outside the pack and the last-used hook, or an add to a full book) leaves
    /// the book pending for good, so Prev, Next and the menu do nothing until it closes. Lifestone drops the request when its action times out, and the log says so (<see cref="Panels.GameBookPage"/>). Value 1 &lt;&lt; 48.
    /// </summary>
    BookUnansweredWait = 1L << 48,

    /// <summary>
    /// Retail's salvage window list (<c>gmSalvageUI::RemoveItem</c>, 11.6096 0x004CBBC0): the window keeps the first item's material until the list is empty (it shows when SalvageMultiple is turned off while two materials
    /// are listed), and worn items and items that left the packs are listed and sent. Lifestone's material follows the first item still listed, and the list holds only items in the packs, which ACE salvages
    /// (<see cref="Panels.GameSalvagePanel"/>). Value 1 &lt;&lt; 49.
    /// </summary>
    SalvageList = 1L << 49,

    /// <summary>
    /// Retail's secure trade window after the server closes the trade (<c>gmSecureTradeUI::RecvNotice_CloseTrade</c>, 11.6096 0x004CB140, resets the window and empties the partner's
    /// name without hiding it): the window stays on screen, emptied and nameless, until its close button. Lifestone hides it (<see cref="Panels.GameSecureTradePanel"/>). Value 1 &lt;&lt; 50.
    /// </summary>
    TradeCloseStaysOpen = 1L << 50,

    /// <summary>
    /// Retail's secure trade window hidden over a trade the server kept open: a hide sends CloseTradeNegotiations (<c>gmSecureTradeUI::OnVisibilityChanged</c>, 11.6096 0x004CB060), which ACE ignores during the 0.5 s finalize and with
    /// the partner offline, and retail never shows the window again for that trade (<c>RecvNotice_ResetTrade</c> 0x004CB260 only resets it). Lifestone shows it again (<see cref="Panels.GameSecureTradePanel"/>). Value 1 &lt;&lt; 51.
    /// </summary>
    TradeHiddenWhileOpen = 1L << 51,

    /// <summary>
    /// Retail's stale barber preview (<c>gmBarberUI</c>, 11.6096 0x004DFEF0): the view's alternate Setup is pinned at the open (heritages 11, 5 and 10) and on each click of
    /// the option, never on a hair change, so stepping an Undead from a skeleton style to a zombie one keeps the old body in the view while Apply sends the new one. Lifestone
    /// recomputes it after each hair change with the option's own mapping (<see cref="Panels.BarberRules.PreviewSetup"/>). Value 1 &lt;&lt; 52.
    /// </summary>
    BarberPreviewSetup = 1L << 52,

    /// <summary>
    /// Retail's packet-loss number on the link status page (<c>CLinkStatusAverages::GetAveragePacketLoss</c>, 11.6096 0x005471D0, read from the exe; <c>gmLinkStatusUI::Update</c> 0x004AB220): twice the
    /// loss ratio, never multiplied by 100, printed before the string's "%", so a 1% loss reads 0.02. Lifestone shows the percentage (<see cref="Panels.LinkStatusPageRules.ShownLoss"/>). Value 1 &lt;&lt; 53.
    /// </summary>
    LinkLossUnits = 1L << 53,

    /// <summary>
    /// Retail's dropped carry in a number with decimals or a rounded fraction (<c>StringInfoDataHelper::NumToString</c>, 11.6096 0x0042F4A0): each digit is rounded on its own, so a value that rounds up
    /// into a new top digit loses it, and a 9.6 ms ping reads 0 on the link status page. Lifestone rounds the value to its precision first (<see cref="Lifestone.Data.Ui.UiLanguageInfo.FormatNumber"/>). Value 1 &lt;&lt; 54.
    /// </summary>
    NumberCarry = 1L << 54,

    /// <summary>
    /// Retail's chess rules (the mini-game page; <c>GameBoardGrid</c> and <c>CChessLogic</c>, 11.6096 0x004A8410, 0x004AAB90 and 0x004A9BA0): a move the server refuses is undone on the board only, so the turn
    /// stays the opponent's and every next move is "not yours"; an opponent move the client's rules refuse is dropped, with the same result; and the mate test never tries capturing a checking pawn en passant.
    /// Lifestone restores the whole game, applies the server's move and calls mate "in check with no legal move" (<see cref="Lifestone.Client.Chess.ChessLogic"/>). Value 1 &lt;&lt; 55.
    /// </summary>
    ChessRules = 1L << 55,

    /// <summary>
    /// Retail's mini-game page (<c>gmMiniGameUI</c>, 11.6096 0x004AA3E0 and 0x004A9EF0): a refused join leaves the mini-game indicator lit, and a resign question closed without an answer keeps its id, so
    /// Resign never asks again. Lifestone ghosts the indicator and forgets the question (<see cref="Panels.GameMiniGamePage"/>). Value 1 &lt;&lt; 56.
    /// </summary>
    ChessPage = 1L << 56,

    /// <summary>
    /// Retail's language filter (<c>ClientSystem::AddTextToScroll</c>, 11.6096 0x005649F0, through <c>PStringBase&lt;unsigned short&gt;::replace</c> 0x0040D870): a banned word's text is starred everywhere in the
    /// line, inside longer words too. Lifestone stars the whole word only (<see cref="Chat.ChatLanguageFilter"/>). Value 1 &lt;&lt; 57.
    /// </summary>
    LanguageFilterSubstrings = 1L << 57,

    /// <summary>
    /// Retail's stale text when an option turns off: the effects pages' countdowns freeze (<c>EffectInfoRegion::Update</c> 0x004F2860 and 0x004F3160 write nothing without SpellDuration) and the world name
    /// tooltip stays until the pointer moves to another object (<c>UIElement_SmartBoxWrapper::RecvNotice_SmartBoxObjectFound</c> 0x004E6760 tests ShowTooltips only on an object change). Lifestone clears
    /// both when the option turns off. Value 1 &lt;&lt; 58.
    /// </summary>
    OptionStaleText = 1L << 58,

    /// <summary>
    /// Retail's ready line over the paperdoll figure: <c>CPlayerSystem::AutoWearIsLegal</c> (11.6096 0x0055FCB0) asks <c>IsPlayerReadyToMakeInventoryRequest</c> (0x0058DE80) without its quiet flag even from the quiet
    /// <c>gmPaperDollUI::HandlePaperDollDragOver</c> (0x004A3DE0), so while a request waits or an attack is in progress its line prints on every pointer move over the figure. Lifestone shows the refuse mark quietly
    /// (<see cref="Panels.GamePaperDollFigureDrop"/>). Value 1 &lt;&lt; 59.
    /// </summary>
    PaperDollReadyLine = 1L << 59,

    /// <summary>
    /// Retail's stale check on a chat filter: a click on a filter of the Chat tab sets or clears its text types without redrawing its check's image (<c>UIOption_CheckboxBitfield64::ListenToElementMessage</c>,
    /// 11.6096 0x00485EA0, applies but never calls <c>Refresh</c>, 0x00485D80), so a partly set filter cleared and checked again keeps the partial image until the next Reset, Defaults or reload. Lifestone
    /// redraws the image at each click (<see cref="Options.UiOptionCheckboxBitfield64"/>). Value 1 &lt;&lt; 60.
    /// </summary>
    OptionBitfieldStaleCheck = 1L << 60,

    /// <summary>
    /// Retail's plural of a name with no plural name (<c>ACCWeenieObject::GetObjectName</c>, 11.6096 0x0058F510, NAME_PLURAL): "es" only after a final lower-case "s", so "Box" makes "Boxs". Lifestone adds "es"
    /// after an "s" or an "x" in every window that names an object (<see cref="RetailObjectName.Plural"/>). Value 1 &lt;&lt; 61.
    /// </summary>
    ObjectPlural = 1L << 61,

    /// <summary>
    /// Retail's price limit of <c>/fillcomps</c> (<c>gmVendorUI::FillComponentList</c>, 11.6096 0x004C5130): a component is begun while the cost so far is below the limit, so the last one may pass it, and
    /// an abort takes the buy list's last line out (<c>PackableList::RemoveTail</c> 0x004C1B60) even when the player added that line. Lifestone begins no component that would pass the limit and takes
    /// nothing out. Value 1 &lt;&lt; 62.
    /// </summary>
    FillComponents = 1L << 62,

    /// <summary>Every glitch restored.</summary>
    All = DialogQueueing | A8PointTest | FocusLossActions | CharGenHeritageTabs | CharGenSummaryHeritage | CharGenAppearanceCamera | CharGenEmptyName | CharGenHeldHeadgear | EffectsStaleInfo | ConfirmationSingleSlot | StackCountClip
        | JournalDoubleClick | JournalTimerFields | ContractsStaleDetails | ContractsRowSelection | HouseTabText | TargetUse
        | SpellbookDelete | BuyRateParse | HotbarMagicGhost | StackEntryOctal | StaleCoinTotal | DropCrossListNoMove | VendorWindow | ExamineViewRebuild | ExamineWindowLifecycle
        | FillComponents
        | RadarCoordinatesCache | RadarTooltipChurn | RadarBlankPick | RadarLockPress | PowerBar | CreditsPictures
        | InterfaceVolume | AmbientVolume | MouseTurningText | OptionSliderState | OptionStaleRows
        | KeymapDefaults | KeymapRefusalRelease | KeymapOverwriteRejected | ChatCommands | ChatMessageTags | ChatFloatyOpacityAtLogin | AllegianceTab | FellowshipTab | FriendsTab
        | BookStalePage | BookBlankJump | BookUnansweredWait | SalvageList | TradeCloseStaysOpen | TradeHiddenWhileOpen | BarberPreviewSetup | LinkLossUnits | NumberCarry
        | ChessRules | ChessPage | LanguageFilterSubstrings | OptionStaleText | PaperDollReadyLine | OptionBitfieldStaleCheck | ObjectPlural,
}

/// <summary>
/// Everything the element runtime needs from its host, in one place: layouts, logging, dice, sound, fonts, strings and
/// the clipboard. Only <see cref="Descs"/> is required; the rest default to inert stand-ins, and an element that needs a
/// missing service says so loudly.
/// </summary>
public sealed class UiServices
{
    /// <summary>The layouts (retail's language dat, or synthetic ones).</summary>
    public required IUiDescSource Descs { get; init; }

    /// <summary>Where the runtime logs (category <c>retailui</c>).</summary>
    public ILogSink Log { get; init; } = NullLogSink.Instance;

    /// <summary>The dice (<c>Random::RollDice</c>).</summary>
    public IUiRandom Random { get; init; } = new UiSeededRandom(0);

    /// <summary>UI sounds.</summary>
    public IUiSoundSink Sound { get; init; } = NullUiSoundSink.Instance;

    /// <summary>Retail fonts (<see cref="UiFontsSource"/> over R5's <c>UiFonts</c>); null draws no text, loudly.</summary>
    public IUiFontSource? Fonts { get; init; }

    /// <summary>Retail strings (<see cref="UiStringsSource"/> over R6's <c>UiStrings</c>); null shows table references as nothing, loudly.</summary>
    public IUiStringSource? Strings { get; init; }

    /// <summary>The retail glitches to restore (none by default: Lifestone's fixes; docs/retail-ui.md §14).</summary>
    public UiRetailGlitches RetailGlitches { get; init; }

    /// <summary>
    /// True to show the examine window's item icon (<c>--examine-icon on</c>, M4 4.1 fix, review R8): an addition to retail, whose merged floaty layout has no icon element (<c>ItemExamineUI::SetAppraiseInfo</c> 0x004B7ED0 skips it), so
    /// the default is false and the panel is drawn as retail draws it.
    /// </summary>
    public bool ExamineIcon { get; init; }

    /// <summary>The examine window's set details under "Set: name" (<c>--examine-set-details on</c>; default off, retail shows the name alone; M5 7 D137).</summary>
    public bool ExamineSetDetails { get; init; }

    /// <summary>
    /// Retail's books page after a page write the server refused (<c>--retail-book-unconfirmed</c>, part of <c>--retail-ui-glitches</c>; a flag with no <see cref="UiRetailGlitches"/> bit): the window keeps its
    /// copy. False, the fix: the open book is asked for again (<see cref="Panels.GameBookPage"/>).
    /// </summary>
    public bool RetailBookUnconfirmed { get; init; }

    /// <summary>
    /// The mouse wheel over the world zooms the camera 10 percent a notch (<c>--wheel-zoom on</c>; default off, retail): retail binds the wheel only in the scroll map 0xA a focused scrollable
    /// registers (<c>CInputManager_WIN32::GenerateMouseWheelEvent</c>, 11.6096 0x0068A5A0) and its world view answers buttons 7, 8 and 10 only (<c>UIElement_SmartBoxWrapper::MouseDown</c>
    /// 0x004E6390), so a notch over the world does nothing (docs/retail-ui.md section 10.1).
    /// </summary>
    public bool WheelZoom { get; init; }

    /// <summary>
    /// Retail's stuck ghost (<c>--retail-drag-ghost</c>; default off, the glitch fixed): a drag released over an element that catches nothing, or ended by Escape or a lost focus, leaves its cell ghosted until the server next
    /// answers for the object, as retail's <c>UIElement::CatchDroppedItem</c> (11.6096 0x00461860) and <c>UIElementManager::ClearDragandDrop</c> 0x00459400 clear no waiting state (docs/retail-ui.md section 23.10).
    /// </summary>
    public bool RetailDragGhost { get; init; }

    /// <summary>The clipboard for copy, cut and paste in text fields (D39); null disables them.</summary>
    public IUiClipboard? Clipboard { get; init; }

    /// <summary>
    /// The caret's blink half-period in seconds. Retail asks Windows (<c>GetCaretBlinkTime</c>, 530 ms by default); a host
    /// may pass the user's setting.
    /// </summary>
    public double CaretBlinkSeconds { get; init; } = 0.53;

    /// <summary>The images the elements draw (decoded RenderSurfaces); used by the element runtime only for image sizes.</summary>
    public IUiImageSource? Images { get; init; }

    /// <summary>The dats' enum-to-DID maps (<c>DBObj::GetByEnum</c>), for the shell pieces that name an image by enum (the vivid target indicator's group 0x10000009). Null in a rig without dats.</summary>
    public Lifestone.Data.Dat.EnumIdMaps? EnumMaps { get; init; }

    /// <summary>The material names and component packs of the master map's group 0x10000001 (<c>MaterialTypeToString</c> and <c>IsComponentPack</c>), the one reader of both. Null in a rig without dats.</summary>
    public Lifestone.Data.Dat.ItemEnumMaps? ItemMaps { get; init; }

    /// <summary>
    /// The UI's material names (<c>MaterialTypeEnumMapper::MaterialTypeToString</c>, 11.6096 0x005CE450, over <see cref="ItemMaps"/>), for retail's object names (<see cref="RetailObjectName"/>) and the salvage lines. A miss, in a
    /// rig without dats or for a type the dat does not name or names with an empty word, answers null and logs <c>TODO(material-name)</c> once per type: the name then shows without its material. Safe from any thread.
    /// </summary>
    public Func<uint, string?> MaterialName => _materialName ??= new UiNameLookup(ItemMaps, Log, (RetailGlitches & UiRetailGlitches.ObjectPlural) != 0).MaterialName;

    /// <summary>
    /// The name of the account the session logged in with, read when asked (the play shell reads it from the server runtime's secrets file); null in an offline shell. The spell window hashes it for the account's
    /// formula (<c>CSpellBase::InqCustomizedSpellFormula</c>, 11.6096 0x00597F70). Never logged or stored.
    /// </summary>
    public Func<string?>? LoginAccount { get; init; }

    /// <summary>The dat's EnumMapper names (<c>EnumMapper::GetString</c>: heritages, genders, creature types, titles), for the examination window (M5 7 D137). Null in a rig without dats.</summary>
    public Lifestone.Data.Dat.EnumMapperNames? EnumNames { get; init; }

    /// <summary>The gameplay options' names, tooltips and defaults (enum group 2, values 21 and 22; the Chat tab's sliders, docs/retail-ui.md section 21.8). Null in a rig without dats.</summary>
    public Lifestone.Data.Ui.GameplayOptionInfo? GameplayOptions { get; init; }

    /// <summary>Where the viewports' holes go (the host's 3D views); null leaves them empty, loudly.</summary>
    public IUiViewportHost? ViewportHost { get; init; }

    /// <summary>
    /// The map page's town notes (docs/retail-ui.md section 23.15): read from the user's own <c>acclient.exe</c> by <see cref="Lifestone.Data.Ui.RetailMapNotes.Read"/>, which the page calls on a worker the
    /// first time it is built. The host makes the read once and hands the same result to every shell. Null in a rig without the exe: the map shows no notes and says so once.
    /// </summary>
    public Func<Lifestone.Data.Ui.RetailMapNotes>? MapNotes { get; init; }

    /// <summary>
    /// English lines the retail client builds into its exe (the mouse-turning lines, docs/retail-ui.md sections 21.8.1 and 21.8.2): read once from the user's own <c>acclient.exe</c> by
    /// <see cref="Lifestone.Data.Ui.RetailExeText.Read"/>. Null in a rig without the exe: a placeholder line is printed and said once.
    /// </summary>
    public Func<Lifestone.Data.Ui.RetailExeText>? ExeText { get; init; }

    /// <summary>
    /// The TabooTable the FilterLanguage option's chat filter reads (docs/retail-ui.md section 21.8; <see cref="Lifestone.Data.Ui.TabooTableData"/>): loaded once on the first filtered line, the same
    /// table for every shell. Null in a rig without dats; the answer is null when the dats lack the table.
    /// </summary>
    public Func<Lifestone.Data.Ui.TabooTableData?>? TabooTable { get; init; }

    /// <summary>
    /// The ChatPoseTable local speech's <c>*pose*</c> words are looked up in (docs/retail-ui.md section 21.2; <see cref="Lifestone.Data.Ui.ChatPoseTableData"/>): loaded once on the first pose word, the same
    /// table for every shell. Null in a rig without dats; the answer is null when the dats lack the table.
    /// </summary>
    public Func<Lifestone.Data.Ui.ChatPoseTableData?>? ChatPoses { get; init; }

    /// <summary>
    /// Where the in-game shell keeps its window layout between logins (M5 6 u1, D33; retail's <c>UI-&lt;world&gt;-&lt;character&gt;-&lt;w&gt;-&lt;h&gt;.txt</c>); null keeps nothing, and the shell says so once.
    /// A host sets it after it makes the services (before the first in-game shell).
    /// </summary>
    public IScreenLayoutStore? ScreenLayouts { get; set; }

    /// <summary>
    /// The chat's files for the process: the <c>/log</c> copy and the <c>/loadfile</c> reads (docs/retail-ui.md section 21.2; the Godot host's <c>user://chatlogs/</c>); null in a rig without them, and the
    /// chat says so once. A host sets it with the layouts.
    /// </summary>
    public Chat.ChatFiles? ChatFiles { get; set; }

    /// <summary>The client preferences (<c>UserPreferences.ini</c>; the options page's Config tab, docs/retail-ui.md section 21.8.1); null in a rig without them: the Config tab says so once and stays empty. A host sets it with the layouts.</summary>
    public Lifestone.Client.Preferences.UserPreferences? Preferences { get; set; }

    /// <summary>The executable's text of the Config tab's mouse turning lines (the host's <see cref="Lifestone.Client.RetailUi.Options.ExeMouseTurningText"/> over <see cref="ExeText"/>); null writes none.</summary>
    public Lifestone.Client.RetailUi.Options.IMouseTurningText? MouseTurningText { get; set; }

    /// <summary>
    /// The client's key map (docs/retail-ui.md section 21.8.2: the live map, its file and the defaults), which the keyboard configuration window edits and the router's bindings are
    /// published from; null in a rig that set none (the window then says so once and lists nothing). A host sets it after it makes the services.
    /// </summary>
    public Input.RetailKeyMapSession? KeyMaps { get; set; }

    /// <summary>The operating system's key names (retail's DirectInput object names), or null for Lifestone's placeholder names.</summary>
    public Input.IUiKeyNameSource? KeyNames { get; set; }

    private Func<uint, string?>? _materialName;
}
