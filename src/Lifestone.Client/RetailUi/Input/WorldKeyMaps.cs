namespace Lifestone.Client.RetailUi.Input;

/// <summary>The keyboard selection searches of <c>CPlayerSystem::SelectNext</c> (11.6096 0x00560710): the type constants its call sites push.</summary>
public enum UiSelectionType
{
    /// <summary>An item on the ground (no wielder; no radar behaviour, or a portal, lifestone or bindstone).</summary>
    Item = 1,

    /// <summary>What the compass (radar) shows.</summary>
    CompassItem = 2,

    /// <summary>An attackable creature that is not a vendor or a fellow.</summary>
    Monster = 3,

    /// <summary>A player shown on the radar.</summary>
    Player = 4,

    /// <summary>A corpse the player has not opened.</summary>
    UnopenedCorpse = 5,
}

/// <summary>
/// The world's input maps and actions retail's <c>CPlayerSystem</c> and <c>ClientUISystem</c> answer (ActionMap 0x26000000; names from its string table 0x23000005), as
/// <see cref="Panels.GameWorldKeys"/> answers them (docs/retail-ui.md section 10.1).
/// </summary>
public static class WorldKeyMaps
{
    /// <summary>The emote keys (the command interpreter's second map, <c>CPlayerSystem::RegisterInputMaps</c> 11.6096 0x0055EAA0).</summary>
    public const uint Emotes = 0x10000006;

    /// <summary>The selection and item keys (<c>CPlayerSystem</c>).</summary>
    public const uint PlayerSystem = 0x10000007;

    /// <summary>The character option toggles (<c>CPlayerSystem</c>; no default binding): each action's option is <see cref="Options.PlayerOptionTable.ByToggleAction"/>'s.</summary>
    public const uint OptionToggles = 0x10000008;

    /// <summary>The gameplay keys (<c>ClientUISystem::OnBeginCharacterSession</c> 11.6096 0x00565380): Escape, use, examine, the panels, the screenshot, help.</summary>
    public const uint Gameplay = Play.EndSessionKey.InputMap;

    /// <summary>The priority retail registers these maps at.</summary>
    public const int Priority = 1000;

    /// <summary>"Select Self" (unbound in gmDefault).</summary>
    public const uint SelectSelf = 0x1000002A;

    /// <summary>"Place Selected Object in Inventory" (F).</summary>
    public const uint PlaceInInventory = 0x1000002C;

    /// <summary>"Place Selected Object in Main Pack" (unbound).</summary>
    public const uint PlaceInMainPack = 0x1000011C;

    /// <summary>"Split Selected Stack" (T).</summary>
    public const uint SplitStack = 0x1000002D;

    /// <summary>"Select Previous Selection" (P).</summary>
    public const uint SelectPreviousSelection = 0x1000002E;

    /// <summary>"Select Closest Compass Item" (Backspace).</summary>
    public const uint SelectClosestCompassItem = 0x1000002F;

    /// <summary>"Select Previous Compass Item" (Minus).</summary>
    public const uint SelectPreviousCompassItem = 0x10000030;

    /// <summary>"Select Next Compass Item" (Equals).</summary>
    public const uint SelectNextCompassItem = 0x10000031;

    /// <summary>"Select Closest Item" (Backslash).</summary>
    public const uint SelectClosestItem = 0x10000032;

    /// <summary>"Select Previous Item" ([).</summary>
    public const uint SelectPreviousItem = 0x10000033;

    /// <summary>"Select Next Item" (]).</summary>
    public const uint SelectNextItem = 0x10000034;

    /// <summary>"Select Closest Monster" (Apostrophe).</summary>
    public const uint SelectClosestMonster = 0x10000035;

    /// <summary>"Select Previous Monster" (L).</summary>
    public const uint SelectPreviousMonster = 0x10000036;

    /// <summary>"Select Next Monster" (Semicolon).</summary>
    public const uint SelectNextMonster = 0x10000037;

    /// <summary>"Select Last Attacker" (Home).</summary>
    public const uint SelectLastAttacker = 0x10000038;

    /// <summary>"Select Closest Player" (Slash).</summary>
    public const uint SelectClosestPlayer = 0x10000039;

    /// <summary>"Select Previous Player" (Comma).</summary>
    public const uint SelectPreviousPlayer = 0x1000003A;

    /// <summary>"Select Next Player" (Period).</summary>
    public const uint SelectNextPlayer = 0x1000003B;

    /// <summary>"Select Previous Fellow" (N).</summary>
    public const uint SelectPreviousFellow = 0x1000003C;

    /// <summary>"Select Next Fellow" (M).</summary>
    public const uint SelectNextFellow = 0x1000003D;

    /// <summary>"Use Closest Unopened Corpse" (unbound).</summary>
    public const uint UseClosestUnopenedCorpse = 0x1000003E;

    /// <summary>"Use Next Unopened Corpse" (unbound).</summary>
    public const uint UseNextUnopenedCorpse = 0x1000003F;

    /// <summary>"Give Selected Object to Target" (unbound).</summary>
    public const uint GiveSelectedToTarget = 0x10000040;

    /// <summary>"Drop Selected Object" (unbound).</summary>
    public const uint DropSelected = 0x10000041;

    /// <summary>"Select Closest Unopened Corpse" (unbound).</summary>
    public const uint SelectClosestUnopenedCorpse = 0x10000121;

    /// <summary>"Select Next Unopened Corpse" (unbound).</summary>
    public const uint SelectNextUnopenedCorpse = 0x10000122;

    /// <summary>Escape (class 0: not rebindable).</summary>
    public const uint Escape = 0x27;

    /// <summary>"Take Screenshot" (numpad *).</summary>
    public const uint TakeScreenshot = 0x55;

    /// <summary>"Open Help" (F1).</summary>
    public const uint OpenHelp = 0x7B;

    /// <summary>"Display Plugin Manager" (Ctrl+Alt+F1).</summary>
    public const uint PluginManager = 0x7C;

    /// <summary>"Use Selected Object" (R).</summary>
    public const uint UseSelected = 0x10000025;

    /// <summary>"Examine Selected Object" (E).</summary>
    public const uint ExamineSelected = 0x1000002B;

    /// <summary>"Show/Hide Gameplay Options Page", the visibility toggle a standing Escape fires.</summary>
    public const uint GameplayOptionsPage = 0x1000001B;

    /// <summary>The Options page's Gameplay tab (<c>gmGameplayOptionsUI</c>), the element registered for <see cref="GameplayOptionsPage"/> (properties 0x57 and 0x58 in layout 0x2100002B).</summary>
    public const uint GameplayOptionsTab = 0x10000212;

    /// <summary>"Show/Hide Compass" (unbound).</summary>
    public const uint ToggleCompass = 0x1000001E;

    /// <summary>The player's instance-id property CurrentAttacker (ACE <c>PropertyInstanceId.CurrentAttacker</c>, sent as 0x02D9 by <c>Player_Combat.SetCurrentAttacker</c>).</summary>
    public const uint CurrentAttackerProperty = 11;
}
