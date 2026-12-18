using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The session's read model (A0's GameState, automation-vision.md §2): what the server has confirmed, organised for the
/// screens, the world layers and automation (R3: conditions read server-confirmed state only). Only the session's
/// reducer changes it, inside <c>GameSession.Tick</c>, and every change is followed by an event on
/// <see cref="IGameSessionView.Events"/>. Built by steps ST7 (login phase) and ST8 (world phase).
/// </summary>
/// <remarks>Game thread only. The objects it hands out are the reducer's own: read them, never keep a reference across
/// a reconnect (<c>GameSession.Reconnect</c> resets the state).</remarks>
public sealed class GameState
{
    /// <summary>An empty state, before login. Only the session creates one.</summary>
    internal GameState()
    {
        Containers = new ContainerViews(Self.Inventory, Objects);
        Appraisals.Keep = guid => Self.Inventory.Find(guid).Held; // a held piece's appraisal is never the one the bound drops: the field's make-room keeps an unappraised wearable, so an evicted one blocks a pack slot for good
    }

    /// <summary>The session's phase (the network session's phases; an offline session reports the phase of its stand-in data).</summary>
    public SessionPhase Phase { get; internal set; } = SessionPhase.Idle;

    /// <summary>True while a character is in the world (<see cref="Phase"/> is InWorld): what the retail UI reads, since it names no Lifestone.Net type.</summary>
    public bool IsInWorld => Phase == SessionPhase.InWorld;

    /// <summary>Why the session failed, once <see cref="Phase"/> is <see cref="SessionPhase.Failed"/>; else null.</summary>
    public SessionFailure? Failure { get; internal set; }

    /// <summary>
    /// True when the session ended in failure (<see cref="SessionPhase.Failed"/>: a timeout, a boot, a data mismatch, a lost server). The retail
    /// screens name that in their own terms, a lost connection (<c>gmUIFlow::RecvNotice_ServerDied</c>), so they need not name the network
    /// layer's phases; a clean close is not one.
    /// </summary>
    public bool ConnectionLost => Phase == SessionPhase.Failed;

    /// <summary>Why the session failed, as the network layer words it (for the log; never a secret), or null.</summary>
    public string? FailureMessage => Failure?.Message;

    /// <summary>True for an offline session fed by stand-in data (<c>GameSession.Offline</c>): every server action is refused.</summary>
    public bool IsOffline { get; internal set; }

    /// <summary>The DDD data check's progress, for the retail data-patch screen.</summary>
    public DataCheckState DataCheck { get; internal set; }

    /// <summary>The world's name from F7E1 ServerName, or null before it.</summary>
    public string? WorldName { get; internal set; }

    /// <summary>The account's characters, in server order.</summary>
    public CharacterListState Characters { get; } = new();

    /// <summary>True for a character whose kit holds Mana Potions at any level (a fighter's: <see cref="Vitals.ManaPotionRule.Carries(GameState)"/>); set by the vitals keeper built in the fighters' order.</summary>
    public bool KitHoldsManaPotions { get; set; }

    /// <summary>The owner's figures from her settings file that the engine reads from the state (<see cref="Contracts.OwnerFigures"/>); written from the file, and the file's defaults for a run with no file.</summary>
    public OwnerFigures OwnerFigures { get; set; } = OwnerFigures.Defaults;

    /// <summary>
    /// How the character in the world plays (<see cref="Mage.CharacterPolicy"/>), made from its own settings file by the host that read it and laid before anything acts: <see cref="Mage.CharacterPolicy.Other"/> until then, and for a character with no file.
    /// The one place a site reads who she is; no site asks her name.
    /// </summary>
    public Mage.CharacterPolicy Policy { get; set; } = Mage.CharacterPolicy.Other;

    /// <summary>The player's own state.</summary>
    public SelfState Self { get; } = new();

    /// <summary>Every object the server created and has not deleted, the player's own included.</summary>
    public WorldObjectTable Objects { get; } = new();

    /// <summary>The containers the player sees: the viewed ground container (a corpse or chest, at most one) and the side packs' contents (M4 2.1 s1).</summary>
    public ContainerViews Containers { get; }

    /// <summary>The chat lines received and the client's own notices.</summary>
    public ChatLog Chat { get; } = new();

    /// <summary>The server's clock.</summary>
    public ServerTimeState Time { get; } = new();

    /// <summary>Rises by one with every change the reducer applies: a cheap "did anything change" check.</summary>
    public long Version { get; internal set; }

    /// <summary>The latest appraisal of each object the player appraised (GameEvent 0x00C9; M4 3.2 s2), bounded by <see cref="AppraisalCache.Capacity"/>.</summary>
    public AppraisalCache Appraisals { get; } = new();

    /// <summary>The vendor the player has open (the last GameEvent 0x0062 ApproachVendor), or null (M4 3.2 s1). Closed by the rule in <see cref="VendorClosed"/>.</summary>
    public VendorStock? Vendor { get; internal set; }

    /// <summary>The vendor the model closed last and why, or null; cleared when any vendor opens.</summary>
    public VendorClose? LastVendorClose { get; internal set; }

    /// <summary>The house guardian the player has open (the last GameEvent 0x021D HouseProfile), or null (M6 villa). Closed by the vendor's rule (<see cref="GuardianClosed"/>).</summary>
    public HouseGuardian? Guardian { get; internal set; }

    /// <summary>What is known of the player's own house (M6 villa): unknown until a HouseData or a HouseStatus arrives this session.</summary>
    public HouseOwnership HouseStatus { get; internal set; }

    /// <summary>The last StartBarber (GameEvent 0x0075) of this world entry, or null: the barber window opens on it (docs/retail-ui.md section 23.22).</summary>
    public BarberStart? BarberStart { get; internal set; }

    /// <summary>The house the player or the account owns (the last GameEvent 0x0225 HouseData), or null (M6 villa).</summary>
    public OwnedHouse? House { get; internal set; }

    /// <summary>Rises with every HouseData (0x0225) or HouseStatus (0x0226) applied: a house query's answer is a rise after its send (M6 villa).</summary>
    public long HouseInfoRevision { get; internal set; }

    // Retail-gap S07 (allegiance).

    /// <summary>The player's allegiance profile (the last GameEvent 0x0020 AllegianceUpdate), or null before the first this session (retail-gap S07; docs/retail-ui.md section 23.18.1).</summary>
    public AllegianceProfile? Allegiance { get; internal set; }

    /// <summary>Rises with every 0x0020 applied: an update request's answer is a rise after its send (retail-gap S07).</summary>
    public long AllegianceRevision { get; internal set; }

    /// <summary>The access list of each house object the server described (GameEvent 0x0248; M6 villa).</summary>
    public IReadOnlyDictionary<uint, Lifestone.Net.Messages.HouseRestrictionsMsg> HouseRestrictions => _houseRestrictions;

    internal Dictionary<uint, Lifestone.Net.Messages.HouseRestrictionsMsg> MutableHouseRestrictions => _houseRestrictions;

    private readonly Dictionary<uint, Lifestone.Net.Messages.HouseRestrictionsMsg> _houseRestrictions = [];

    /// <summary>The last AvailableHouses list (GameEvent 0x0271; <c>/house available</c>), or null (M6 villa).</summary>
    public Lifestone.Net.Messages.AvailableHousesMsg? AvailableHouses { get; internal set; }

    /// <summary>S05: the TurbineChat room ids of the last GameEvent 0x0295 this world entry (<see cref="ChatRooms.Unknown"/> before one).</summary>
    public ChatRooms ChatRooms { get; internal set; } = ChatRooms.Unknown;

    /// <summary>S05: the squelch database of the last GameEvent 0x01F4 this world entry (empty before one).</summary>
    public SquelchState Squelches { get; internal set; } = SquelchState.Empty;

    /// <summary>The server's last word on books (the five book answers with their revisions); never null, forgotten when the world is left.</summary>
    public BookExchange Books { get; internal set; } = new();

    /// <summary>The secure trade the player is in, retail's <c>ClientTradeSystem</c>: open from a RegisterTrade to a CloseTrade.</summary>
    public TradeState Trade { get; } = new();

    /// <summary>What the server last said about the player's chess game (the six chess game events; the mini-game page). Emptied when the world is left.</summary>
    public MiniGameState MiniGame { get; } = new();

    private readonly Dictionary<uint, uint> _vendorMasks = [];

    /// <summary>
    /// The item-type mask of the last 0062 read from a vendor of weenie class <paramref name="weenieClassId"/> this session, or null when none was (3.2-R16). Kept after the vendor closes, so the loot rule can read Renald the Elder's mask while another vendor is open or none is.
    /// </summary>
    /// <param name="weenieClassId">The vendor's weenie class id (Renald the Elder 718).</param>
    public uint? VendorMaskOf(uint weenieClassId) => _vendorMasks.TryGetValue(weenieClassId, out var mask) ? mask : null;

    /// <summary>Remembers the mask a vendor of <paramref name="weenieClassId"/> sent.</summary>
    internal void RememberVendorMask(uint weenieClassId, uint mask) => _vendorMasks[weenieClassId] = mask;

    /// <summary>The player's character titles (retail-gap S15; GameEvent 0x0029 and 0x002B, emptied with the world). <see cref="CharacterTitlesChanged"/> follows each change.</summary>
    public CharacterTitleTable Titles { get; } = new();

    private readonly Dictionary<uint, ContractTracker> _contracts = [];

    /// <summary>
    /// The contracts the player holds, by contract id (quest page e1): replaced by GameEvent 0x0314 SendClientContractTrackerTable at world entry, one added, changed or removed by
    /// GameEvent 0x0315 SendClientContractTracker, as retail's <c>CPlayerSystem</c> keeps its table (<c>UpdateContractTrackerTable</c> 11.6096 0x0055FE30, <c>UpdateContractTracker</c> 0x0055FF00);
    /// emptied with the world. <see cref="ContractsChanged"/> follows each change.
    /// </summary>
    public IReadOnlyDictionary<uint, ContractTracker> Contracts => _contracts;

    /// <summary>Rises by one with every change of <see cref="Contracts"/> (a cheap "did the table change" check; the abandon action's answer is a rise after its send).</summary>
    public long ContractsRevision { get; internal set; }

    /// <summary>The reducer's table (game thread only).</summary>
    internal Dictionary<uint, ContractTracker> MutableContracts => _contracts;

    /// <summary>
    /// The player's fellowship (retail-gap S08), or null when the player is in none: replaced by GameEvent 0x02BE FellowshipFullUpdate, changed by 0x02C0, 0x00A3 and 0x00A4, dropped by 0x02BF and the
    /// world exit. <see cref="FellowshipChanged"/> follows each change.
    /// </summary>
    public FellowshipState? Fellowship { get; internal set; }

    /// <summary>Rises by one with every change of <see cref="Fellowship"/>.</summary>
    public long FellowshipRevision { get; internal set; }

    /// <summary>The player's friends list (retail-gap S08): GameEvent 0x0021 FriendsListUpdate; <see cref="FriendsState.Unknown"/> before the world entry's full list. <see cref="FriendsChanged"/> follows each change.</summary>
    public FriendsState Friends { get; internal set; } = FriendsState.Unknown;

    /// <summary>Rises by one with every change of <see cref="Friends"/>.</summary>
    public long FriendsRevision { get; internal set; }

    /// <summary>The last GameEvent 0x02B4 SalvageOperationsResult this session, or null.</summary>
    public SalvageResults? LastSalvage { get; internal set; }

    /// <summary>Rises with every 0x02B4 applied: a salvage's answer is a rise after its send.</summary>
    public long SalvageRevision { get; internal set; }

    /// <summary>The client-side trade state of objects (retail's <c>ACCWeenieObject</c> trade state; the salvage window's and the secure trade's lock).</summary>
    public ItemTradeStates TradeStates { get; } = new();

    private readonly List<PendingConfirmation> _confirmations = [];

    /// <summary>
    /// The server's open yes-or-no question (GameEvent 0x0274; M5 6 w2), the newest when more than one is open, or null. Closed by the server's
    /// GameEvent 0x0276, by the player's answer (<see cref="IActionApi.RespondToConfirmation"/>) or by the world exit; <see cref="ConfirmationRequested"/>
    /// and <see cref="ConfirmationClosed"/> follow each change.
    /// </summary>
    public PendingConfirmation? PendingConfirmation => _confirmations.Count == 0 ? null : _confirmations[^1];

    /// <summary>
    /// Every open question, oldest first. ACE keeps at most one per <see cref="Lifestone.Net.Messages.ConfirmationType"/> (its <c>ConfirmationManager</c> is
    /// a dictionary keyed by the type and refuses a second of the same type before sending it: @95ef426d
    /// <c>WorldObjects/Managers/ConfirmationManager.cs:16, 33-51</c>), so this holds at most one of each type.
    /// </summary>
    public IReadOnlyList<PendingConfirmation> PendingConfirmations => _confirmations;

    /// <summary>The reducer's list (game thread only).</summary>
    internal List<PendingConfirmation> MutableConfirmations => _confirmations;

    private readonly List<(uint Type, uint Context)> _closedAwaitingReply = [];

    /// <summary>
    /// The questions the server closed with its GameEvent 0x0276 that ACE still holds until the client answers (M5 6 fix, 6-R1): for the types in <see cref="ServerKeepsSlotAfterDone"/> ACE sends the 0x0276
    /// at its 30 s timeout and does not remove the question ("automatically trigger a response from client", <c>ConfirmationManager.cs:57-84</c> @95ef426d), so every later question of that type is refused
    /// ("confirmation in progress") until a 0x0275 for it arrives. Each is dropped when the answer is sent or at the world exit.
    /// </summary>
    public IReadOnlyList<(uint Type, uint Context)> ClosedAwaitingReply => _closedAwaitingReply;

    /// <summary>The reducer's list (game thread only).</summary>
    internal List<(uint Type, uint Context)> MutableClosedAwaitingReply => _closedAwaitingReply;

    /// <summary>
    /// True for the confirmation types whose server-side slot survives a 0x0276 until the client's 0x0275: AlterSkill (2), AlterAttribute (3), CraftInteraction (5), Augmentation (6) and Yes_No (7)
    /// (ACE <c>ConfirmationManager.EnqueueAbort</c>, @95ef426d <c>WorldObjects/Managers/ConfirmationManager.cs:57-84</c>); types 1 and 4 are removed by the timeout itself.
    /// </summary>
    public static bool ServerKeepsSlotAfterDone(uint type) => type is 2 or 3 or 5 or 6 or 7;
}

/// <summary>
/// One open server question (<see cref="GameState.PendingConfirmation"/>; GameEvent 0x0274 CharacterConfirmationRequest, retail
/// <c>CM_Character::DispatchUI_ConfirmationRequest</c>, 11.6096 0x006A3BB0).
/// </summary>
/// <param name="Type">The raw type word (ACE's <c>ConfirmationType</c>: 1 swear allegiance ... 7 yes or no).</param>
/// <param name="Context">The server's context word, sent back unchanged in the answer.</param>
/// <param name="Text">The question as the server sent it.</param>
/// <param name="Time">When it arrived (session-clock seconds).</param>
public sealed record PendingConfirmation(uint Type, uint Context, string Text, double Time)
{
    /// <summary>The type as ACE's enum (a value it does not name is cast as is).</summary>
    public Lifestone.Net.Messages.ConfirmationType Kind => (Lifestone.Net.Messages.ConfirmationType)Type;
}

/// <summary>Where the DDD data check is (<see cref="GameState.DataCheck"/>; docs/protocol.md §4.2).</summary>
public enum DataCheckState
{
    /// <summary>Not started: the handshake has not reached the data check.</summary>
    NotStarted,

    /// <summary>F7E5 DDD_Interrogation arrived and was answered with the client's iterations; waiting for the server.</summary>
    Checking,

    /// <summary>F7EA DDD_EndDDD: the dats match the server's.</summary>
    Complete,

    /// <summary>F7E7 DDD_BeginDDD: the dats do not match the server's, and the session fails (patching is off).</summary>
    Mismatch,
}
