using System.Globalization;

namespace Lifestone.Client.Session.Fighter;

/// <summary>What a refused recall means, and what a caller does about it.</summary>
public enum RecallRefusalKind
{
    /// <summary>No refusal, or a code that is not a recall's.</summary>
    None,

    /// <summary>No lifestone is tied (0x049E): the journey's lifestone tie is lost, and the recall is no way home until a tie or an arrived recall proves it.</summary>
    NoLifestoneTie,

    /// <summary>No portal is tied (0x04A3): the ground's portal tie is untied, and the travel rule is asked again (the rung change for a routed ground).</summary>
    NoPortalTie,

    /// <summary>A spell component is missing (0x0400): the recall is unavailable for the rest of the run, and the way home goes without it.</summary>
    Components,

    /// <summary>Another recall refusal (0x049F, 0x04AD, 0x04CC): the recall failed, and no tie fact changes.</summary>
    Other,
}

/// <summary>
/// The one reading of the server's recall refusals: which code is which refusal, what each means, and ACE's name for it. Callers ask <see cref="Of"/> or <see cref="InText"/> and keep their own answers
/// to each kind (see <see cref="RecallRefusalKind"/>). Senders are in vendor-eval/ACE/Source/ACE.Server/WorldObjects.
/// </summary>
public static class RecallRefusal
{
    /// <summary>YouMustLinkToLifestoneToRecall: sent by WorldObject_Magic.cs, the LifestoneRecall1 case of the recall (lines 1087-1093).</summary>
    public const uint NoLifestoneTie = 0x049E;

    /// <summary>YouMustLinkToPortalToRecall: sent by WorldObject_Magic.cs, the PortalRecall case (lines 1073-1079) and the portal-tie cases after it (1107-1127).</summary>
    public const uint NoPortalTie = 0x04A3;

    /// <summary>YouDontHaveAllTheComponents: sent by Player_Magic.cs (the cast's component check, line 406); it ends the use, so it is no chat refusal of <see cref="IsRecallChat"/>'s list.</summary>
    public const uint Components = 0x0400;

    /// <summary>The refusal's text in a failure's detail, as the Action API names it (<c>0x049E</c>).</summary>
    public const string NoLifestoneTieText = "0x049E";

    /// <summary>The refusal's text in a failure's detail (<c>0x04A3</c>).</summary>
    public const string NoPortalTieText = "0x04A3";

    /// <summary>The refusal's text in a failure's detail (<c>0x0400</c>).</summary>
    public const string ComponentsText = "0x0400";

    /// <summary>The Action API's unpadded form of the components refusal (<c>(code 0x400)</c>).</summary>
    public const string ComponentsShortText = "0x400)";

    /// <summary>YouHaveMovedTooFar: the player moved more than 8 m during the motion of /lifestone (Player_Location.cs:183-189 @95ef426d).</summary>
    public const uint MovedTooFar = 0x0498;

    /// <summary>What refused the /lifestone command, as the recall's refusals are kept: the line of a player with no sanctuary has no code and is the missing tie's.</summary>
    /// <param name="outcome">The command's outcome.</param>
    internal static uint OfCommand(Contracts.ActionOutcome outcome) =>
        outcome.Detail?.Contains(Actions.Trackers.RecallTracker.NoSanctuaryLine, StringComparison.Ordinal) == true ? NoLifestoneTie : outcome.Code;

    /// <summary>What a code means to a recall.</summary>
    /// <param name="code">The WeenieError code, or 0.</param>
    public static RecallRefusalKind Of(uint code) => code switch
    {
        NoLifestoneTie => RecallRefusalKind.NoLifestoneTie,
        NoPortalTie => RecallRefusalKind.NoPortalTie,
        Components => RecallRefusalKind.Components,
        0x049F or 0x04AD or 0x04CC => RecallRefusalKind.Other,
        _ => RecallRefusalKind.None,
    };

    /// <summary>True for the WeenieError chat codes a running recall records as its refusal (0x049E, 0x049F, 0x04A3, 0x04AD, 0x04CC).</summary>
    /// <param name="code">The chat type.</param>
    public static bool IsRecallChat(uint code) => code != Components && Of(code) != RecallRefusalKind.None;

    /// <summary>True when a failure's text names the refusal: the code in hex (the components refusal also in the Action API's unpadded form).</summary>
    /// <param name="text">A failure or detail text, or null.</param>
    /// <param name="kind">The refusal asked for.</param>
    public static bool InText([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? text, RecallRefusalKind kind) => text is not null && kind switch
    {
        RecallRefusalKind.NoLifestoneTie => text.Contains(NoLifestoneTieText, StringComparison.Ordinal),
        RecallRefusalKind.NoPortalTie => text.Contains(NoPortalTieText, StringComparison.Ordinal),
        RecallRefusalKind.Components => text.Contains(ComponentsText, StringComparison.Ordinal) || text.Contains(ComponentsShortText, StringComparison.Ordinal),
        _ => false,
    };

    /// <summary>The name of an ACE WeenieError a recall can meet, with where ACE sends it, or null for a code that is not a recall's.</summary>
    /// <param name="code">The WeenieError code.</param>
    public static string? Name(uint code) => code switch
    {
        NoLifestoneTie => "YouMustLinkToLifestoneToRecall 0x049E (the character is bound to no lifestone; ACE @95ef426d WorldObject_Magic.cs:1087-1093, WeenieError.cs:658)",
        0x049F => "YouFailToRecallToLifestone 0x049F (WeenieError.cs:663; no ACE.Server sender)",
        NoPortalTie => "YouMustLinkToPortalToRecall 0x04A3 (the character is tied to no portal; WorldObject_Magic.cs:1107-1111, WeenieError.cs:683)",
        0x04AD => "YouCannotRecallPortal 0x04AD (the tied portal's destination forbids recall; WorldObject_Magic.cs:1154, WeenieError.cs:730)",
        0x04CC => "YouHaveBeenInPKBattleTooRecently 0x04CC (the PK timer is active; WorldObject_Magic.cs:1054-1058, WeenieError.cs:834)",
        MovedTooFar => "YouHaveMovedTooFar 0x0498 (over 8 m from where the motion began; Player_Location.cs:183-189)",
        0x055D => "ExitTrainingAcademyToUseCommand 0x055D (Player_Location.cs:140-144)",
        Components => "YouDontHaveAllTheComponents 0x0400 (Player_Magic.cs:406)",
        0x0401 => "YouDontHaveEnoughManaToCast 0x0401 (Player_Magic.cs:583)",
        0x0402 => "YourSpellFizzled 0x0402 (Player_Magic.cs:918)",
        _ => null,
    };

    /// <summary>A code in one phrase for a log line: ACE's name when <see cref="Name"/> knows it, else "WeenieError 0x...".</summary>
    /// <param name="code">The WeenieError code.</param>
    public static string Named(uint code) => Name(code) ?? string.Create(CultureInfo.InvariantCulture, $"WeenieError 0x{code:X4}");
}
