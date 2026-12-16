namespace Lifestone.Client.Session.Contracts;

/// <summary>What an <see cref="ActionHandle"/> is for. One value per <see cref="IActionApi"/>, <see cref="PlayerTools"/> and
/// <see cref="MoveIntents"/> member.</summary>
public enum ActionKind
{
    /// <summary><see cref="IActionApi.Login"/>.</summary>
    Login,

    /// <summary><see cref="IActionApi.SelectCharacter"/>.</summary>
    SelectCharacter,

    /// <summary><see cref="IActionApi.CreateCharacter"/>.</summary>
    CreateCharacter,

    /// <summary><see cref="IActionApi.DeleteCharacter"/>.</summary>
    DeleteCharacter,

    /// <summary><see cref="IActionApi.RestoreCharacter"/>.</summary>
    RestoreCharacter,

    /// <summary><see cref="IActionApi.EnterWorld"/>.</summary>
    EnterWorld,

    /// <summary><see cref="IActionApi.LoginComplete"/>.</summary>
    LoginComplete,

    /// <summary><see cref="IActionApi.Use"/>.</summary>
    Use,

    /// <summary><see cref="IActionApi.QueryHealth"/>.</summary>
    QueryHealth,

    /// <summary><see cref="IActionApi.Talk"/>.</summary>
    Talk,

    /// <summary><see cref="IActionApi.Tell"/>.</summary>
    Tell,

    /// <summary><see cref="IActionApi.LogOff"/>.</summary>
    LogOff,

    /// <summary><see cref="IActionApi.Quit"/>.</summary>
    Quit,

    /// <summary><see cref="PlayerTools.Status"/>.</summary>
    ToolStatus,

    /// <summary><see cref="PlayerTools.Place"/>.</summary>
    ToolPlace,

    /// <summary><see cref="PlayerTools.WhereAmI"/>.</summary>
    ToolWhereAmI,

    /// <summary><see cref="PlayerTools.AddXp"/>.</summary>
    ToolAddXp,

    /// <summary><see cref="PlayerTools.StampQuest"/>, <see cref="PlayerTools.EraseQuest"/> and <see cref="PlayerTools.HasQuest"/>.</summary>
    ToolQuest,

    /// <summary><see cref="PlayerTools.PurgeCharacter"/>.</summary>
    ToolCharPurge,

    /// <summary>A <see cref="MoveIntents"/> intent (automation driving the player's movement controller).</summary>
    MoveIntent,

    /// <summary><see cref="IActionApi.RaiseAttribute"/> (M3 1.1; appended, so the values above stay stable).</summary>
    RaiseAttribute,

    /// <summary><see cref="IActionApi.RaiseVital"/>.</summary>
    RaiseVital,

    /// <summary><see cref="IActionApi.RaiseSkill"/>.</summary>
    RaiseSkill,

    /// <summary><see cref="IActionApi.TrainSkill"/>.</summary>
    TrainSkill,

    /// <summary><see cref="PlayerTools.LearnSpells"/> (M3 1.1 s2b; appended).</summary>
    ToolSpell,

    /// <summary><see cref="PlayerTools.SpawnItem"/>.</summary>
    ToolItem,

    /// <summary><see cref="IActionApi.Cast(uint, ActionSource)"/> and <see cref="IActionApi.Cast(uint, uint, ActionSource)"/> (M3 1.2 s4a; appended).</summary>
    CastSpell,

    /// <summary><see cref="IActionApi.SetCombatMode"/>.</summary>
    SetCombatMode,

    /// <summary><see cref="IActionApi.Wield"/>.</summary>
    Wield,

    /// <summary><see cref="IActionApi.Unwield"/>.</summary>
    Unwield,

    /// <summary><see cref="IActionApi.MoveToPack"/>.</summary>
    MoveToPack,

    /// <summary><see cref="IActionApi.MergeStack"/> (M3 1.4 fix A; appended).</summary>
    MergeStack,

    /// <summary><see cref="IActionApi.Suicide"/> (M3 3.2 s0; appended).</summary>
    Suicide,

    /// <summary><see cref="IActionApi.AddSpellFavorite"/> (M3 3.2 s0).</summary>
    AddSpellFavorite,

    /// <summary><see cref="IActionApi.RemoveSpellFavorite"/> (M3 4.2 p1).</summary>
    RemoveSpellFavorite,

    /// <summary><see cref="IActionApi.Attack"/> (M4 1.2 s2; appended).</summary>
    Attack,

    /// <summary><see cref="IActionApi.MissileAttack"/>.</summary>
    MissileAttack,

    /// <summary><see cref="IActionApi.CancelAttack"/>.</summary>
    CancelAttack,

    /// <summary><see cref="IActionApi.OpenContainer"/> (M4 2.1 s2; appended).</summary>
    OpenContainer,

    /// <summary><see cref="IActionApi.CloseContainer"/>.</summary>
    CloseContainer,

    /// <summary><see cref="IActionApi.PickUp"/>.</summary>
    PickUp,

    /// <summary><see cref="IActionApi.Drop"/>.</summary>
    Drop,

    /// <summary><see cref="IActionApi.SplitToContainer"/>.</summary>
    SplitToContainer,

    /// <summary><see cref="IActionApi.SplitTo3D"/>.</summary>
    SplitTo3D,

    /// <summary><see cref="IActionApi.SplitToWield"/>.</summary>
    SplitToWield,

    /// <summary><see cref="IActionApi.Give"/>.</summary>
    Give,

    /// <summary><see cref="IActionApi.UseWithTarget"/> (M4 3.1 s1; appended).</summary>
    UseWithTarget,

    /// <summary><see cref="IActionApi.Drink"/>.</summary>
    Drink,

    /// <summary><see cref="IActionApi.AddShortcut"/> (M4 3.2 h1; appended).</summary>
    AddShortcut,

    /// <summary><see cref="IActionApi.RemoveShortcut"/>.</summary>
    RemoveShortcut,

    /// <summary><see cref="IActionApi.UseShortcut"/>: only the refused or not-built answer carries this kind; a routed use returns the underlying action's handle.</summary>
    UseShortcut,
    /// <summary><see cref="IActionApi.Identify"/> (M4 3.2 s2; appended).</summary>
    Identify,

    /// <summary><see cref="IActionApi.OpenVendor"/> (M4 3.2 s1; appended).</summary>
    OpenVendor,

    /// <summary><see cref="IActionApi.Buy"/>.</summary>
    Buy,

    /// <summary><see cref="IActionApi.Sell"/>.</summary>
    Sell,

    /// <summary><see cref="IActionApi.UseManaStone"/>; appended.</summary>
    UseManaStone,

    /// <summary><see cref="PlayerTools.RotCorpses"/> (M4 hero step; appended).</summary>
    ToolCorpsesRot,

    /// <summary><see cref="IActionApi.RespondToConfirmation"/> (M5 6 w2; appended).</summary>
    RespondToConfirmation,

    /// <summary><see cref="IActionApi.SetCharacterOptions"/> (M5 6 w2, D32; appended).</summary>
    SetCharacterOptions,

    /// <summary><see cref="IActionApi.RecallLifestone"/> (M5 6 w2; appended).</summary>
    RecallLifestone,

    /// <summary><see cref="IActionApi.RecallMarketplace"/> (M5 6 w2; appended).</summary>
    RecallMarketplace,

    /// <summary><see cref="IActionApi.Emote"/> (M5 6 w2; appended).</summary>
    Emote,

    /// <summary><see cref="IActionApi.SetAfk"/> (M5 6 w2; appended).</summary>
    SetAfk,

    /// <summary><see cref="IActionApi.SetInscription"/> (M5 7 D137; appended).</summary>
    SetInscription,

    /// <summary><see cref="IActionApi.UseRecipe"/> (M6 8 A; appended).</summary>
    UseRecipe,

    /// <summary><see cref="IActionApi.TalkDirect"/> (M6 14; appended).</summary>
    TalkDirect,

    /// <summary><see cref="IActionApi.BuyHouse"/> (M6 villa; appended).</summary>
    BuyHouse,

    /// <summary><see cref="IActionApi.PayRent"/> (M6 villa; appended).</summary>
    PayRent,

    /// <summary><see cref="IActionApi.RecallHouse"/> (M6 villa; appended).</summary>
    RecallHouse,

    /// <summary><see cref="IActionApi.QueryHouse"/> (M6 villa; appended).</summary>
    QueryHouse,

    /// <summary><see cref="IActionApi.AbandonContract"/> (quest page e1; appended).</summary>
    AbandonContract,

    /// <summary><see cref="IActionApi.UseOnTarget"/> (the UI's tool on a target).</summary>
    UseOnTarget,

    /// <summary><see cref="IActionApi.RemoveSpell"/> (retail gap S09; appended).</summary>
    RemoveSpell,

    /// <summary><see cref="IActionApi.SetSpellbookFilters"/> (retail gap S09; appended).</summary>
    SetSpellbookFilters,

    /// <summary><see cref="IActionApi.SetDesiredComponentLevel"/> (retail gap S09; appended).</summary>
    SetDesiredComponentLevel,

    /// <summary><see cref="IActionApi.SetDisplayTitle"/> (the titles tab; appended).</summary>
    SetDisplayTitle,

    /// <summary><see cref="IActionApi.CommandAction"/> (appended).</summary>
    CommandAction,

    /// <summary><see cref="IActionApi.ChatChannel"/> (appended).</summary>
    ChatChannel,

    /// <summary><see cref="IActionApi.TurbineChat"/> (appended).</summary>
    TurbineChat,

    /// <summary><see cref="IActionApi.SetCharacterOption"/> (appended).</summary>
    SetCharacterOption,

    /// <summary><see cref="IActionApi.RequestAllegianceUpdate"/> (appended).</summary>
    RequestAllegianceUpdate,

    /// <summary><see cref="IActionApi.SwearAllegiance"/> (appended).</summary>
    SwearAllegiance,

    /// <summary><see cref="IActionApi.BreakAllegiance"/> (appended).</summary>
    BreakAllegiance,

    /// <summary><see cref="IActionApi.CreateFellowship"/> (appended).</summary>
    CreateFellowship,

    /// <summary><see cref="IActionApi.QuitFellowship"/> (appended).</summary>
    QuitFellowship,

    /// <summary><see cref="IActionApi.DismissFellow"/> (appended).</summary>
    DismissFellow,

    /// <summary><see cref="IActionApi.RecruitFellow"/> (appended).</summary>
    RecruitFellow,

    /// <summary><see cref="IActionApi.FellowshipUpdateRequest"/> (appended).</summary>
    FellowshipUpdateRequest,

    /// <summary><see cref="IActionApi.AssignFellowshipLeader"/> (appended).</summary>
    AssignFellowshipLeader,

    /// <summary><see cref="IActionApi.SetFellowshipOpenness"/> (appended).</summary>
    SetFellowshipOpenness,

    /// <summary><see cref="IActionApi.AddFriend"/> (appended).</summary>
    AddFriend,

    /// <summary><see cref="IActionApi.RemoveFriend"/> (appended).</summary>
    RemoveFriend,

    /// <summary><see cref="IActionApi.RemoveAllFriends"/> (appended).</summary>
    RemoveAllFriends,

    /// <summary><see cref="IActionApi.ReadBook"/> (appended).</summary>
    ReadBook,

    /// <summary><see cref="IActionApi.ReadBookPage"/> (appended).</summary>
    ReadBookPage,

    /// <summary><see cref="IActionApi.AddBookPage"/> (appended).</summary>
    AddBookPage,

    /// <summary><see cref="IActionApi.ModifyBookPage"/> (appended).</summary>
    ModifyBookPage,

    /// <summary><see cref="IActionApi.DeleteBookPage"/> (appended).</summary>
    DeleteBookPage,

    /// <summary><see cref="IActionApi.Salvage"/> (appended).</summary>
    Salvage,

    /// <summary><see cref="IActionApi.SetTradeState"/> (appended): local, nothing sent.</summary>
    TradeState,

    /// <summary><see cref="IActionApi.OpenTrade"/> (appended).</summary>
    OpenTrade,

    /// <summary><see cref="IActionApi.AddToTrade"/> (appended).</summary>
    AddToTrade,

    /// <summary><see cref="IActionApi.AcceptTrade"/> (appended).</summary>
    AcceptTrade,

    /// <summary><see cref="IActionApi.DeclineTrade"/> (appended).</summary>
    DeclineTrade,

    /// <summary><see cref="IActionApi.ResetTrade"/> (appended).</summary>
    ResetTrade,

    /// <summary><see cref="IActionApi.CloseTrade"/> (appended).</summary>
    CloseTrade,

    /// <summary><see cref="IActionApi.FinishBarber"/> (the barber window; appended).</summary>
    FinishBarber,

    /// <summary><see cref="IActionApi.RequestPing"/> (the link status page; appended).</summary>
    RequestPing,

    /// <summary><see cref="IActionApi.ReportAbuse"/> (the abuse report page; appended).</summary>
    ReportAbuse,

    /// <summary><see cref="IActionApi.ChessJoin"/> (the mini-game page; appended).</summary>
    ChessJoin,

    /// <summary><see cref="IActionApi.ChessMove"/> (the mini-game page; appended).</summary>
    ChessMove,

    /// <summary><see cref="IActionApi.ChessMovePass"/> (the mini-game page; appended).</summary>
    ChessMovePass,

    /// <summary><see cref="IActionApi.ChessQuit"/> (the mini-game page; appended).</summary>
    ChessQuit,

    /// <summary><see cref="IActionApi.ChessStalemate"/> (the mini-game page; appended).</summary>
    ChessStalemate,

    /// <summary><see cref="IActionApi.FriendsOld"/> (<c>/friends old</c>; appended).</summary>
    FriendsOld,

    /// <summary><see cref="PlayerTools.FillVitals"/> (appended).</summary>
    ToolVitals,

    /// <summary><see cref="PlayerTools.GrantPortalTie"/> (appended).</summary>
    ToolPortalTie,

    /// <summary><see cref="PlayerTools.ReadPortalTies"/> (appended).</summary>
    ToolPortalTies,
}

/// <summary>The height of an attack (ACE's <c>AttackHeight</c>, the value on the wire; retail's group box 0x10000056 selects it).</summary>
public enum AttackHeight : uint
{
    /// <summary>A high attack.</summary>
    High = 1,

    /// <summary>A medium attack.</summary>
    Medium = 2,

    /// <summary>A low attack.</summary>
    Low = 3,
}

/// <summary>Where an <see cref="ActionHandle"/> is in its life.</summary>
public enum ActionStatus
{
    /// <summary>Accepted and waiting: for its turn (one session-phase action at a time), or for a rate limit.</summary>
    Queued,

    /// <summary>Sent to the server; waiting for the confirmation.</summary>
    Sent,

    /// <summary>Finished; <see cref="ActionHandle.Outcome"/> says how.</summary>
    Completed,
}
