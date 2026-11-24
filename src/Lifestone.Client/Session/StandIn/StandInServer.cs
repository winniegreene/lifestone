using System.Numerics;
using Lifestone.Client.Session.State;
using Lifestone.Client.World;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.StandIn;

/// <summary>
/// What the play-mode checks can make the offline stand-in server do from outside its script: boot the player, or go quiet (both end the session in failure,
/// as the network session does, and the retail disconnected screen reports it: its button reconnects, D43), or place an object in the world (a chest, a lifestone; M4 4.1 t2: never a creature, D23). Made by <see cref="StandInSessions.Server"/>.
/// </summary>
public sealed class StandInServer
{
    private readonly IInboundMessageHandler _handler;

    internal StandInServer(IInboundMessageHandler handler) => _handler = handler;

    /// <summary>The server boots the player <paramref name="after"/> seconds from now (session clock): F7DC with <paramref name="reason"/>, then the failure.</summary>
    public void Boot(double after, string? reason) => StandInSessions.BootLater(_handler, after, reason);

    /// <summary>
    /// Lets a held visit (<see cref="StandInVisit.HoldEntry"/>) begin: the player enters <paramref name="after"/> seconds from now (session clock), as a live server answers Enter about
    /// 0.1 s after it is pressed. False when no visit is held.
    /// </summary>
    public bool Release(double after) => StandInSessions.ReleaseEntry(_handler, after);

    /// <summary>The server stops answering: after <paramref name="after"/> seconds the session fails as a silent server's does (<see cref="SessionFailureKind.Silence"/>).</summary>
    public void GoQuiet(double after, string message) =>
        StandInSessions.FailLater(_handler, after, new SessionFailure(SessionFailureKind.Silence, SessionPhase.InWorld, message));

    /// <summary>
    /// Places <paramref name="obj"/> at <paramref name="at"/> the next time the stand-in's session ticks (a CreateObject, as the server sends one for an object it spawns). Game thread only; needs the world part of the stand-in
    /// (<see cref="StandInSessions.AnswerWorld"/>). The guid is the caller's: placing a guid the world already holds replaces nothing and is refused by the reducer as any duplicate create is. The stand-in holds no creature (M4 4.1 t2, D23, D26):
    /// no check places a monster, and <c>NoStandInCreatureInDrawnRunsTests</c> pins it.
    /// </summary>
    /// <param name="obj">The object (its <see cref="StandInObject.Offset"/> is ignored).</param>
    /// <param name="at">Where it stands.</param>
    public void Place(StandInObject obj, AcPosition at) => World().PlaceObject(obj, at);

    /// <summary>
    /// Places <paramref name="obj"/> <paramref name="offset"/> metres (AC axes: +X east, +Y north, +Z up) from the player's position now. In an outdoor cell the cell id follows the new position
    /// (<see cref="AcCoordinates.AdjustToOutside"/>); in an EnvCell the cell is the player's own, so the offset must stay inside it (a dungeon caller places by <see cref="Place"/> with a position of the cell graph). Returns where it was placed, or null
    /// when the player has no position yet.
    /// </summary>
    /// <param name="obj">The object (its <see cref="StandInObject.Offset"/> is ignored).</param>
    /// <param name="offset">Metres from the player.</param>
    public AcPosition? PlaceNear(StandInObject obj, Vector3 offset)
    {
        if (_handler is not GameStateReducer { State.Self.Position: { } here })
        {
            return null;
        }

        var cell = here.CellId;
        var local = here.Origin + offset;
        if (AcCoordinates.IsOutdoorCell(cell))
        {
            AcCoordinates.AdjustToOutside(ref cell, ref local);
        }

        var at = new AcPosition(cell, local, here.Orientation);
        Place(obj, at);
        return at;
    }

    /// <summary>
    /// Places a chest (<see cref="StandInChest"/>) <paramref name="offset"/> metres from the player, holding <paramref name="items"/> (name, weenie class id, stack) in the order given; the chest opens with a Use (M4 2.1 s3,
    /// <c>TODO(m4-standin-chest)</c>: a labelled placeholder, the stand-in's world has no chest of its own). Returns where it was placed, or null when the player has no position yet.
    /// </summary>
    /// <param name="guid">The chest's object id.</param>
    /// <param name="offset">Metres from the player.</param>
    /// <param name="items">What the chest holds.</param>
    public AcPosition? PlaceChest(uint guid, Vector3 offset, params (string Name, uint Wcid, int Stack)[] items)
    {
        var at = PlaceNear(StandInChest.Make(guid), offset);
        if (at is not null)
        {
            var world = World();
            world.NotePlaceholder("m4-standin-chest", "the chest is a stand-in object (weenie 143's own Setup and icon, but a name that says placeholder, no ACE appearance flags beyond Openable and contents the host stocks), not ACE's chest weenie with its drops");
            world.StockChest(guid, items);
        }

        return at;
    }

    /// <summary>
    /// Stocks the placed chest <paramref name="chest"/> with one magic item (M5 7 S6, the offline review frame of the examination; a placeholder, <c>TODO(m5-standin-magic-item)</c>): weenie <paramref name="wcid"/>'s art under
    /// <paramref name="name"/>, glowing magical, its appraisal carrying <paramref name="magic"/>. Returns the item's guid. Before the chest is opened.
    /// </summary>
    public uint StockMagicItem(uint chest, string name, uint wcid, StandInMagicItem magic)
    {
        var world = World();
        var guid = world.NewContentGuid();
        world.MarkMagic(guid, magic);
        world.Stock(chest, new StandInPackEntry(guid, wcid, name, 1));
        return guid;
    }

    /// <summary>The next appraisal of a creature (a stand-in vendor) fails as ACE's failed roll does: success 0, the profile's health alone (M5 7 D137, the offline frame of a failed roll; a placeholder, the stand-in rolls no skill).</summary>
    public void FailNextCreatureAppraisal() => World().FailNextCreatureAppraisal = true;

    /// <summary>The spellbook and component page's sends the stand-in received (retail gap S09): GameAction 0x01A8 (the spell), 0x0286 (the word) and 0x0224 (the wcid and the amount), in order.</summary>
    public IReadOnlyList<(uint Type, uint First, int Second)> SpellbookSends => World().SpellbookSends;

    /// <summary>The type of a RemoveSpell in <see cref="SpellbookSends"/> (GameAction 0x01A8).</summary>
    public const uint RemoveSpellSend = Lifestone.Net.Messages.GameActionTypes.RemoveSpell;

    /// <summary>The type of a SpellbookFilter in <see cref="SpellbookSends"/> (0x0286).</summary>
    public const uint SpellbookFilterSend = Lifestone.Net.Messages.GameActionTypes.SpellbookFilter;

    /// <summary>The type of a SetDesiredComponentLevel in <see cref="SpellbookSends"/> (0x0224).</summary>
    public const uint SetDesiredComponentLevelSend = Lifestone.Net.Messages.GameActionTypes.SetDesiredComponentLevel;

    /// <summary>Test lever (the examine re-ask's play check): the next creature appraisal answers <paramref name="health"/> as the current health.</summary>
    public void SetNextCreatureHealth(uint health) => World().NextCreatureHealth = health;

    // The stand-in trader, a person the stand-in itself creates for the secure trade checks (StandInWorld.Trade.cs; the vendors' D23 pattern, no Place).

    /// <summary>The stand-in trader's guid.</summary>
    public const uint TraderGuid = StandInTrader.Guid;

    /// <summary>The guid of the Handy Healing Kit the trader offers.</summary>
    public const uint TraderKitGuid = StandInTrader.KitGuid;

    /// <summary>The trader arrives 2 m in front of the player with its kit. False when the player has no position yet.</summary>
    public bool TraderArrives() => World().TraderArrives();

    /// <summary>The trader asks the player for a trade (nothing reaches a player whose IgnoreTradeRequests option is set, as ACE).</summary>
    public void TraderRequestsTrade() => World().TraderRequestsTrade();

    /// <summary>The trader offers its kit.</summary>
    public void TraderOffers() => World().TraderOffers();

    /// <summary>The trader accepts the offer (the finalize follows when the player has accepted).</summary>
    public void TraderAccepts() => World().TraderAccepts();

    /// <summary>The trader withdraws its acceptance.</summary>
    public void TraderDeclines() => World().TraderDeclines();

    /// <summary>The trader presses Clear All.</summary>
    public void TraderResets() => World().TraderResets();

    /// <summary>The trader closes the trade.</summary>
    public void TraderCloses() => World().TraderCloses();

    /// <summary>The trader walks <paramref name="metres"/> farther away.</summary>
    public void TraderWalksAway(float metres) => World().TraderWalksAway(metres);

    /// <summary>The trader leaves the world (an open trade closes first).</summary>
    public void TraderLeaves() => World().TraderLeaves();

    /// <summary>True while the stand-in's trade is open (logs only: the checks judge the session's state).</summary>
    public bool TradeOpen => World().TradeOpen;

    /// <summary>Seats the player at the barber as ACE's <c>Player.StartBarber</c> does (a barber's emote, <c>Player_Character.cs</c> 398-402): GameEvent 0x0075 with the visit's barber's appearance. False when the visit has no barber.</summary>
    public bool StartBarber() => World().StartBarber();

    /// <summary>How many StartBarbers the stand-in sent.</summary>
    public int BarberStarts => World().BarberStarts;

    /// <summary>Every FinishBarber the stand-in received, with ACE's refusal (null when accepted, or when it came without a StartBarber and was ignored: see <see cref="StandInBarberFinish.Ignored"/>).</summary>
    public IReadOnlyList<StandInBarberFinish> BarberFinishes => World().BarberFinishes;

    /// <summary>ACE's <c>BarberActive</c>: set by a StartBarber, cleared by a FinishBarber ACE reads (accepted or refused, unless its check throws).</summary>
    public bool BarberActive => World().BarberActive;

    /// <summary>Spell projectiles the stand-in has launched with ACE's model (M3 3.1 fb).</summary>
    public int BoltsLaunched => World().BoltsLaunched;

    /// <summary>Projectiles that reached their target.</summary>
    public int BoltsHit => World().BoltsHit;

    /// <summary>Projectiles that flew on past a missing or dead target, or had none.</summary>
    public int BoltsMissed => World().BoltsMissed;

    /// <summary>
    /// Places a chess board (<see cref="StandInChessBoard"/>) <paramref name="offset"/> metres from the player; its ChessJoin is answered as ACE's <c>ChessMatch</c> answers, with a labelled placeholder second
    /// player as Black (<c>TODO(chess-standin-opponent)</c>). Returns where it was placed, or null when the player has no position yet.
    /// </summary>
    /// <param name="guid">The board's object id.</param>
    /// <param name="offset">Metres from the player.</param>
    public AcPosition? PlaceChessBoard(uint guid, Vector3 offset) => PlaceNear(StandInChessBoard.Make(guid), offset);

    /// <summary>True (the default) when the placeholder second player joins after the player; false: the player waits at the board, as alone on a live server.</summary>
    public bool ChessOpponent
    {
        get => World().ChessOpponent;
        set => World().ChessOpponent = value;
    }

    /// <summary>The next chess move is refused with <paramref name="code"/> (ACE's -1 for a move outside its legal list).</summary>
    public void RefuseNextChessMove(int code) => World().RefuseNextChessMove(code);

    /// <summary>The chess actions the stand-in took, in order: the type (0x0269 join, 0x026A quit, 0x026B move, 0x026D pass, 0x026E stalemate) and its first two words (a move's squares as x + 8 * y).</summary>
    public IReadOnlyList<(uint Type, uint First, uint Second)> ChessSends =>
        [.. Responder().ActionSends.Where(static s => s.Type is >= GameActionTypesChessFirst and <= GameActionTypesChessLast).Select(static s => (s.Type, s.First, s.Second))];

    /// <summary>The type of a ChessJoin in <see cref="ChessSends"/> (GameAction 0x0269).</summary>
    public const uint ChessJoinSend = Lifestone.Net.Messages.GameActionTypes.ChessJoin;

    /// <summary>The type of a ChessQuit in <see cref="ChessSends"/> (0x026A).</summary>
    public const uint ChessQuitSend = Lifestone.Net.Messages.GameActionTypes.ChessQuit;

    /// <summary>The type of a ChessMove in <see cref="ChessSends"/> (0x026B).</summary>
    public const uint ChessMoveSend = Lifestone.Net.Messages.GameActionTypes.ChessMove;

    /// <summary>The type of a ChessStalemate in <see cref="ChessSends"/> (0x026E).</summary>
    public const uint ChessStalemateSend = Lifestone.Net.Messages.GameActionTypes.ChessStalemate;

    private const uint GameActionTypesChessFirst = ChessJoinSend;

    private const uint GameActionTypesChessLast = ChessStalemateSend;

    /// <summary>Takes an object placed by <see cref="Place"/> out of the world (a check's clean-up).</summary>
    /// <param name="guid">The object's id.</param>
    public void Remove(uint guid) => World().RemoveObject(guid);

    /// <summary>The stand-in's own pop-up text (<see cref="SendPopup"/>).</summary>
    public const string PopupText = StandInWorld.StandInPopupText;

    /// <summary>The server sends a pop-up (GameEvent 0x0004) with <paramref name="text"/> after the stand-in's delay.</summary>
    public void SendPopup(string text = PopupText) => World().SendPopup(text);

    /// <summary>How many pop-ups the stand-in sent.</summary>
    public int PopupsSent => World().PopupsSent;

    /// <summary>The server asks a Yes/No question now (M5 6 k1; ACE's ConfirmationManager.EnqueueSend): the context, or 0 when a question of the type is open.</summary>
    public const string QuestionText = StandInWorld.StandInQuestionText;

    /// <summary>Asks the stand-in's Yes/No question with <paramref name="text"/> (default <see cref="QuestionText"/>).</summary>
    public uint AskQuestion(string text = QuestionText) => World().AskQuestion(StandInWorld.YesNoType, text);

    /// <summary>The chat windows' placeholder speaker (S06): an id in the player range that no stand-in character has.</summary>
    public const uint ChatSpeakerGuid = StandInWorld.ChatSpeakerGuid;

    /// <summary>The placeholder speaker's name.</summary>
    public const string ChatSpeakerName = StandInWorld.ChatSpeakerName;

    /// <summary>The placeholder speaker says <paramref name="text"/> (a HearSpeech, chat type 2) now.</summary>
    public void Say(string text, string speaker = ChatSpeakerName, uint guid = ChatSpeakerGuid) => World().SayNow(speaker, guid, text);

    /// <summary>The placeholder speaker tells the player <paramref name="text"/> (a Tell event, chat type 3) now.</summary>
    public void TellPlayer(string text, string sender = ChatSpeakerName, uint guid = ChatSpeakerGuid) => World().TellNow(sender, guid, text);

    /// <summary>
    /// The stand-in's fellowship invitation (ACE's <c>Fellowship.AddFellowshipMember</c>: a question of type 4 whose text is the inviter's name); Yes makes a two-member fellowship led by a
    /// placeholder fellow outside the world. Returns the context (0 when a type-4 question is open).
    /// </summary>
    public uint AskFellowshipInvite(string inviter) => World().AskFellowshipInvite(inviter);

    /// <summary>The social sends the stand-in took, by GameAction type.</summary>
    public IReadOnlyDictionary<uint, int> SocialSends => World().SocialSends;

    /// <summary>The members of the stand-in's last FellowshipFullUpdate (0 before one).</summary>
    public int LastFullUpdateMembers => World().LastFullUpdateMembers;

    /// <summary>The stand-in's placeholder fellow (the invitation's leader).</summary>
    public const uint PlaceholderFellowGuid = StandInWorld.PlaceholderFellowGuid;

    /// <summary>The GameAction keys of <see cref="SocialSends"/> the play checks read (the game names no network type).</summary>
    public const uint FellowshipUpdateRequestAction = Lifestone.Net.Messages.GameActionTypes.FellowshipUpdateRequest;

    /// <summary>GameAction 0x0291 FellowshipChangeOpenness, a key of <see cref="SocialSends"/>.</summary>
    public const uint FellowshipChangeOpennessAction = Lifestone.Net.Messages.GameActionTypes.FellowshipChangeOpenness;

    /// <summary>GameAction 0x0005 SetSingleCharacterOption, a key of <see cref="SocialSends"/>.</summary>
    public const uint SetSingleCharacterOptionAction = Lifestone.Net.Messages.GameActionTypes.SetSingleCharacterOption;

    /// <summary>The answers the client gave to the stand-in's questions: type, context, yes or no.</summary>
    public IReadOnlyList<(uint Type, uint Context, bool Accepted)> QuestionAnswers => World().QuestionAnswers;

    // Retail-gap S07 (allegiance): the play checks' hooks (StandInWorld.Allegiance.cs).

    /// <summary>Replaces the stand-in's scripted allegiance (null: none); it takes effect at the next update request or change.</summary>
    public void SetAllegiance(StandInAllegiance? allegiance) => World().SetAllegiance(allegiance);

    /// <summary>The stand-in's allegiance now.</summary>
    public StandInAllegiance? Allegiance => World().Allegiance;

    /// <summary>The allegiance actions the stand-in took: 0x001D swear (target), 0x001E break (target), 0x001F update request (1 or 0).</summary>
    public IReadOnlyList<(uint Type, uint Word)> AllegianceSends => World().AllegianceSends;

    /// <summary>Someone asks to swear allegiance to the player (a type-1 question whose text is the bare name, as ACE's): the context, or 0 when one is open.</summary>
    public uint AskSwearRequest(string name) => World().AskSwearRequest(name);

    /// <summary>A login notice (GameEvent 0x027A) for <paramref name="member"/> now; the script's online mark follows it.</summary>
    public void SendAllegianceLogin(uint member, bool online) => World().SendAllegianceLogin(member, online);

    /// <summary>How many 0x0276 the stand-in sent (ACE sends one only when a question times out).</summary>
    public int QuestionsClosed => World().QuestionsClosed.Count;

    /// <summary>The option words the stand-in stored from the client's 0x01A1, or null before one.</summary>
    public (uint One, uint Two)? StoredOptions => World().StoredOptions ?? Responder().StoredOptions;

    /// <summary>How many 0x01A1 SetCharacterOptions the stand-in took this visit.</summary>
    public int OptionBlocks => World().OptionSends;

    /// <summary>The 0x0005 SetSingleCharacterOption sends the stand-in took this visit, in order: retail's id and the value (<c>StandInWorld.Options.cs</c>).</summary>
    public IReadOnlyList<(uint Option, bool Value)> SingleOptionSends => World().SingleOptionSends;

    /// <summary>The emotes, tells and recalls the stand-in took, and its AFK state and message (M5 6 k1).</summary>
    public (IReadOnlyList<string> Emotes, IReadOnlyList<(string Target, string Text)> Tells, int LifestoneRecalls, int MarketplaceRecalls, bool Afk, string AfkMessage) ChatAnswers =>
        (World().Emotes, World().Tells, World().Recalls.Lifestone, World().Recalls.Marketplace, World().Afk, World().AfkMessage);

    /// <summary>Locks the placed chest <paramref name="chest"/> so a key of class id <see cref="KeyWcid"/> opens it (M5 6 k1; ACE's Chest lock): the client reads 0x02D2 Locked true.</summary>
    public void LockChest(uint chest) => World().LockChest(chest, StandInWorld.StandInKeyWcid);

    /// <summary>
    /// Unlocks the player's Aetheria sigil slots offline (retail-gap slice S16; a placeholder, <c>TODO(paperdoll-standin-aetheria)</c>): ACE's 0x02CD for int property 322 with <paramref name="bits"/> (1 blue, 2 yellow, 4 red), as
    /// <c>Player.Enlightenment</c> or the admin <c>HandleEnableAetheria</c> sends it. 0 locks them all again.
    /// </summary>
    public void UnlockAetheria(int bits) => World().SetAetheria(bits);

    /// <summary>The class id of the stand-in's key; spawn it with the tools' item request (a visit's <c>Items</c> must name it: <see cref="WithKey"/>).</summary>
    public static uint KeyWcid => StandInWorld.StandInKeyWcid;

    /// <summary>A visit's item kinds plus the stand-in key.</summary>
    public static IReadOnlyDictionary<uint, StandInItemKind> WithKey(IReadOnlyDictionary<uint, StandInItemKind>? kinds = null) => StandInWorld.WithStandInKey(kinds ?? StandInItemKind.Default);

    /// <summary>The class id of the stand-in's Book (ACE weenie 364: 50 pages; retail-gap S12); spawn it with the tools' item request (a visit's <c>Items</c> must name it: <see cref="WithBooks"/>).</summary>
    public static uint BookWcid => StandInWorld.BookWcid;

    /// <summary>The class id of the stand-in's Parchment (ACE weenie 365: 1 page; retail-gap S12).</summary>
    public static uint ParchmentWcid => StandInWorld.ParchmentWcid;

    /// <summary>A visit's item kinds plus the stand-in's Book and Parchment (retail-gap S12).</summary>
    public static IReadOnlyDictionary<uint, StandInItemKind> WithBooks(IReadOnlyDictionary<uint, StandInItemKind>? kinds = null) => StandInWorld.WithStandInBooks(kinds ?? StandInItemKind.Default);

    /// <summary>
    /// Replaces the pages of the pack book <paramref name="book"/> with <paramref name="texts"/>, each by the made-up author <paramref name="author"/> (id <paramref name="authorId"/>; Lifestone's own placeholder text only, never a real
    /// book's; retail-gap S12). False when it is not a stand-in book in the pack.
    /// </summary>
    public bool SeedBookPages(uint book, uint authorId, string author, bool ignoreAuthor, params string[] texts) =>
        World().SeedBookPages(book, texts.Select(t => new StandInBookPage(authorId, author, "stand-in scribe account (placeholder)", ignoreAuthor, t)));

    /// <summary>The pages the stand-in holds for the book <paramref name="book"/>: author id, author name and text (retail-gap S12); empty when it is not a book.</summary>
    public IReadOnlyList<(uint AuthorId, string AuthorName, string Text)> BookPages(uint book) =>
        World().Book(book) is { } stored ? stored.Pages.Select(static p => (p.AuthorId, p.AuthorName, p.Text)).ToList() : [];

    /// <summary>The book <paramref name="book"/> takes no more pages (ACE then answers an add with nothing; retail-gap S12).</summary>
    public bool MakeBookFull(uint book) => World().MakeBookFull(book);

    /// <summary>The GameAction types of the five book requests (0x00AA BookData, 0x00AB BookModifyPage, 0x00AC BookAddPage, 0x00AD BookDeletePage, 0x00AE BookPageData), so a play check can read <see cref="BookSends"/> without the net layer.</summary>
    public static (uint Data, uint Modify, uint Add, uint Delete, uint Page) BookSendTypes =>
        (Lifestone.Net.Messages.GameActionTypes.BookData, Lifestone.Net.Messages.GameActionTypes.BookModifyPage, Lifestone.Net.Messages.GameActionTypes.BookAddPage, Lifestone.Net.Messages.GameActionTypes.BookDeletePage, Lifestone.Net.Messages.GameActionTypes.BookPageData);

    /// <summary>The book requests the stand-in received, in order: the action type and its book (retail-gap S12).</summary>
    public IReadOnlyList<(uint Type, uint Book, int Page)> BookSends =>
        Responder().ActionSends.Where(static s => s.Type is >= 0x00AA and <= 0x00AE).Select(static s => (s.Type, s.First, unchecked((int)s.Second))).ToList();

    /// <summary>Deaths of the player the stand-in has played (a suicide counts).</summary>
    public int PlayerDeaths => World().PlayerDeaths;

    /// <summary>Corpses of the player the stand-in has created.</summary>
    public int Corpses => World().Corpses;

    /// <summary>True from the player's death until the vitals come back.</summary>
    public bool Dying => World().Dying;

    /// <summary>True while the lifestone protection holds.</summary>
    public bool UnderProtection => World().UnderProtection;

    /// <summary>
    /// Dispels the lifestone protection as a teleport does (<c>Player_Location.cs</c> 702-703, <c>LifestoneProtectionDispel</c>: the 0x028A-less system line "Your actions have dispelled the Lifestone's magic!"). The live death
    /// scenario's den teleport does this before the monsters come.
    /// </summary>
    public void DispelProtectionAsATeleportDoes() => World().DispelProtectionOnTeleport();

    /// <summary>True once a lifestone bound the player (the death's teleport then goes to it; before, to the visit's start).</summary>
    public bool Bound => World().Sanctuary is not null;

    /// <summary>
    /// M3 3.2 dd: when set, the stand-in unhides the player a second after each teleport it sends, as ACE does when the client's LoginComplete arrives (the offline session refuses LoginComplete, so the player would stay at
    /// <c>SelfTravel.TeleportArrived</c>). Off by default; the whole-death-loop play-check sets it, because the death scenario waits for the player to be present after its respawn.
    /// </summary>
    public bool UnhideAfterTeleport
    {
        get => World().UnhideAfterTeleport;
        set => World().UnhideAfterTeleport = value;
    }

    /// <summary>The WeenieError of the last 01A7 the stand-in sent (always 0x0036: an attack on a guid the stand-in does not hold ends as ACE ends one at a missing target), or null when it has sent none.</summary>
    public uint? LastAttackDoneError => World().AttackDoneErrors.Count == 0 ? null : World().AttackDoneErrors[^1];

    private StandInResponder Responder() =>
        _handler is GameStateReducer { LocalResponder: { } responder }
            ? responder
            : throw new InvalidOperationException("the stand-in has no responder (this is not an offline stand-in session)");

    private StandInWorld World() =>
        _handler is GameStateReducer { LocalResponder.World: { } world }
            ? world
            : throw new InvalidOperationException("the stand-in has no world part (StandInSessions.AnswerWorld was not called)");
}
