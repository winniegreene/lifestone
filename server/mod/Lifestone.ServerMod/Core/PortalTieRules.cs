using Lifestone.ServerTools;

namespace Lifestone.ServerMod;

/// <summary>The decision of <c>@lifestone portal tie</c> that needs nothing from ACE, so Lifestone.ServerMod.Tests runs it: who may be given a tie. PortalVerb feeds the rest ACE's facts.</summary>
internal static class PortalTieRules
{
    /// <summary>The one character a tie may be given to: the buff bot (CLAUDE.md, "Accounts"; docs/development.md, "Live tests and the live gate").</summary>
    public const string Target = "Koji the Enchanter";

    /// <summary>The refusal for the calling character, or null.</summary>
    /// <param name="caller">The calling player's name.</param>
    public static ToolError? CallerRefusal(string caller) =>
        string.Equals(caller, Target, StringComparison.OrdinalIgnoreCase)
            ? null
            : new ToolError(ToolErrors.NotTieTarget, "only " + Target + " may be given a portal tie; you are " + caller);
}
