using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>A button state the fellowship and friends tabs' rules choose (retail sets the normal state 1 or the ghosted state 0x0D; <see cref="Unchanged"/> leaves the button as it was).</summary>
public enum SocialButtonState
{
    /// <summary>Normal (clickable).</summary>
    Normal,

    /// <summary>Ghosted (state 0x0D).</summary>
    Ghosted,

    /// <summary>Left as it was (retail's <c>UpdateButtons</c> sets nothing).</summary>
    Unchanged,
}

/// <summary>The six in-fellowship buttons' states (<c>gmFellowshipUI::UpdateButtons</c>, 11.6096 0x0048E9A0).</summary>
/// <param name="Leader">Leader 0x1000027B.</param>
/// <param name="Quit">Quit 0x1000027C.</param>
/// <param name="Open">Open/Close 0x1000027D.</param>
/// <param name="Recruit">Recruit 0x1000027E.</param>
/// <param name="Dismiss">Dismiss 0x1000027F.</param>
/// <param name="Disband">Disband 0x10000280.</param>
public readonly record struct FellowshipButtons(SocialButtonState Leader, SocialButtonState Quit, SocialButtonState Open, SocialButtonState Recruit, SocialButtonState Dismiss, SocialButtonState Disband);

/// <summary>What a click on Leader, Recruit or Dismiss does (<c>AssignLeadershipToFellow</c> 0x0048F4C0, <c>RecruitFellow</c> 0x0048E810, <c>DismissFellow</c> 0x0048E750).</summary>
/// <param name="Send">True to send the action for <see cref="Target"/>.</param>
/// <param name="Target">The guid the action names.</param>
/// <param name="ErrorToken">The string token of the error shown in the spew box (table 0x10000001), or null.</param>
/// <param name="ErrorLiteral">The literal error shown in the spew box (retail's own text), or null.</param>
public readonly record struct FellowshipClick(bool Send, uint Target, string? ErrorToken = null, string? ErrorLiteral = null)
{
    /// <summary>Nothing happens (retail returns silently).</summary>
    public static FellowshipClick Nothing => default;
}

/// <summary>
/// The fellowship tab's rules (retail-gap S08, docs/retail-ui.md section 23.18.2): <c>gmFellowshipUI</c> (11.6096 0x0048E610 to 0x00490B60) and <c>FellowshipSystem</c>'s numbers re-expressed as pure
/// functions: the experience share column, the button matrix, the click errors, the chat lines, the next and previous fellow, and <c>CPlayerModule::OnChanged</c>'s option exclusion.
/// </summary>
public static class FellowshipRules
{
    /// <summary>PlayerOption IgnoreFellowshipRequests (ACE <c>CharacterOption</c>, whose comments name retail's PlayerOption).</summary>
    public const uint IgnoreFellowshipRequests = 0x02;

    /// <summary>PlayerOption FellowshipShareXP.</summary>
    public const uint FellowshipShareXP = 0x0F;

    /// <summary>PlayerOption FellowshipShareLoot.</summary>
    public const uint FellowshipShareLoot = 0x11;

    /// <summary>PlayerOption FellowshipAutoAcceptRequests.</summary>
    public const uint FellowshipAutoAcceptRequests = 0x12;

    /// <summary>The string table enum of the fellowship strings (<c>ID_Fellowship_*</c>).</summary>
    public const uint StringTableEnum = 0x10000001;

    /// <summary>
    /// <c>FellowshipSystem::GetEvenSplitXPPctg</c> (11.6096 0x005BACE0): the even share for 1 to 10 members as the float constants the decompile prints (0.60000002 for three, 0.44999999 for six,
    /// 0.34999999 for eight, 0.31111109 for nine), 0 otherwise.
    /// </summary>
    private static readonly float[] EvenSplitFloats = [1f, 0.75f, 0.6f, 0.55f, 0.5f, 0.45f, 0.4f, 0.35f, 0.31111109f, 0.28f];

    /// <summary>The same table as whole percents of its decimal values (100, 75, 60, 55, 50, 45, 40, 35, 31.11, 28, truncated): glitch 6.1e's fix.</summary>
    private static readonly int[] EvenSplitPercents = [100, 75, 60, 55, 50, 45, 40, 35, 31, 28];

    /// <summary>The four option boxes of the not-in frame, in layout order (0x10000270 to 0x10000273), with their PlayerOption numbers.</summary>
    public static IReadOnlyList<(uint ElementId, string Option, uint PlayerOption)> OptionBoxes { get; } =
    [
        (0x10000270, "IgnoreFellowshipRequests", IgnoreFellowshipRequests),
        (0x10000271, "FellowshipAutoAcceptRequests", FellowshipAutoAcceptRequests),
        (0x10000272, "FellowshipShareXP", FellowshipShareXP),
        (0x10000273, "FellowshipShareLoot", FellowshipShareLoot),
    ];

    /// <summary>
    /// The even share percent for <paramref name="members"/> fellows. Retail (<paramref name="retail"/>, <c>--retail-fellowship-tab</c>) multiplies the float constant by 100.0 on the x87 stack and truncates
    /// (<c>UpdateFellowStats</c>, 11.6096 0x0048EFAD: <c>fld dword</c>, <c>fmul dword [100.0f]</c>, then the float-to-integer call; <c>ClientMain::ConfigureFPU</c> 0x00401120 sets 53-bit precision,
    /// and <c>RenderDeviceD3D::Startup</c> 0x005A3910 keeps it: its <c>or ebx, 106h</c> at 0x005A3A17 puts D3DCREATE_FPU_PRESERVE, 0x2, in the CreateDevice flags), so six show 44 and eight 34; the
    /// default reads the decimal table (45 and 35, what ACE's <c>GetMemberSharePercent</c> grants).
    /// </summary>
    public static int EvenSplitPercent(int members, bool retail)
    {
        if (members < 1 || members > EvenSplitFloats.Length)
        {
            return 0;
        }

        return retail ? (int)((double)EvenSplitFloats[members - 1] * 100.0) : EvenSplitPercents[members - 1];
    }

    /// <summary>
    /// <c>FellowshipSystem::GetExperienceProportion</c> (0x005BACC0): <c>ExperienceSystem::ExperienceToRaiseLevel(level, level + 1)</c> (0x005C9610), the XpTable's level step. 0 for a level the table
    /// does not hold.
    /// </summary>
    public static ulong ExperienceToRaise(IReadOnlyList<ulong> levelXp, uint level)
    {
        ArgumentNullException.ThrowIfNull(levelXp);
        return level + 1 < (uint)levelXp.Count ? levelXp[(int)level + 1] - levelXp[(int)level] : 0;
    }

    /// <summary>
    /// The LVL/XP% column's share (<c>UpdateFellowStats</c>, 11.6096 0x0048EE00): 0 without shared experience; the even share; else the fellow's level step over the members' sum as a whole percent.
    /// Retail (<paramref name="retail"/>) sums and reads the steps as 32 bits (glitch 6.1d: wrong once a step passes 2^32) and holds the share in a float before it multiplies by 100 and truncates
    /// (glitch 6.1e: an exact 7/20 shows 34); the default takes floor(step * 100 / sum) in whole numbers of 64-bit steps. A sum of 0 shows 0. <paramref name="levelXp"/> null (no XpTable) shows 0.
    /// </summary>
    public static int XpPercent(FellowshipState fellowship, FellowEntry fellow, IReadOnlyList<ulong>? levelXp, bool retail)
    {
        ArgumentNullException.ThrowIfNull(fellowship);
        ArgumentNullException.ThrowIfNull(fellow);
        if (!fellowship.ShareXp)
        {
            return 0;
        }

        if (fellowship.EvenSplit)
        {
            return EvenSplitPercent(fellowship.Members.Count, retail);
        }

        if (levelXp is null)
        {
            return 0;
        }

        if (retail)
        {
            uint sum = 0;
            foreach (var member in fellowship.Members)
            {
                sum = unchecked(sum + (uint)ExperienceToRaise(levelXp, member.Level));
            }

            var share = sum == 0 ? 0 : (uint)ExperienceToRaise(levelXp, fellow.Level) / (double)sum;
            var held = (float)share; // fXPPercentage is a float
            return (int)((double)held * 100.0);
        }

        UInt128 total = 0;
        foreach (var member in fellowship.Members)
        {
            total += ExperienceToRaise(levelXp, member.Level);
        }

        return total == 0 ? 0 : (int)((UInt128)ExperienceToRaise(levelXp, fellow.Level) * 100 / total);
    }

    /// <summary>
    /// <c>gmFellowshipUI::UpdateButtons</c> (11.6096 0x0048E9A0), in a fellowship. <paramref name="selection"/> is the world selection (0 for none), <paramref name="selectionIsPlayer"/> whether it is a
    /// player object, <paramref name="remembered"/> the tab's remembered fellow (0 for none). Retail (<paramref name="retail"/>) leaves Recruit as it was for a non-leader of an open fellowship with no
    /// player selected (glitch 6.1b); the default ghosts it.
    /// </summary>
    public static FellowshipButtons Buttons(FellowshipState fellowship, uint player, uint selection, bool selectionIsPlayer, uint remembered, bool retail)
    {
        ArgumentNullException.ThrowIfNull(fellowship);
        var recruitable = selection != 0 && selectionIsPlayer && !fellowship.IsFellow(selection) && !fellowship.IsFull ? SocialButtonState.Normal : SocialButtonState.Ghosted;
        if (fellowship.Leader == player)
        {
            var own = remembered == 0 || remembered == player ? SocialButtonState.Ghosted : SocialButtonState.Normal;
            return new FellowshipButtons(own, SocialButtonState.Normal, SocialButtonState.Normal, recruitable, own, SocialButtonState.Normal);
        }

        SocialButtonState recruit;
        if (!fellowship.Open)
        {
            recruit = SocialButtonState.Ghosted;
        }
        else if (selection != 0 && selectionIsPlayer)
        {
            recruit = recruitable;
        }
        else
        {
            recruit = retail ? SocialButtonState.Unchanged : SocialButtonState.Ghosted;
        }

        return new FellowshipButtons(SocialButtonState.Ghosted, SocialButtonState.Normal, SocialButtonState.Ghosted, recruit, SocialButtonState.Ghosted, SocialButtonState.Ghosted);
    }

    /// <summary>The Open button's string token: Close while open, else Open (<c>UpdateButtons</c>).</summary>
    public static string OpenButtonToken(bool open) => open ? "ID_Fellowship_CloseFellowshipButtonText" : "ID_Fellowship_OpenFellowshipButtonText";

    /// <summary>Leader (<c>AssignLeadershipToFellow</c>, 11.6096 0x0048F4C0) for the remembered fellow.</summary>
    public static FellowshipClick Leader(FellowshipState fellowship, uint player, uint remembered)
    {
        ArgumentNullException.ThrowIfNull(fellowship);
        if (!fellowship.IsFellow(remembered))
        {
            return new FellowshipClick(false, remembered, ErrorLiteral: NotInFellowshipLine);
        }

        return remembered == player ? new FellowshipClick(false, remembered, "ID_Fellowship_Error_SelfAlreadyLeader") : new FellowshipClick(true, remembered);
    }

    /// <summary>Recruit (<c>RecruitFellow</c>, 0x0048E810) for the world selection: nothing for no selection or a non-player.</summary>
    public static FellowshipClick Recruit(FellowshipState fellowship, uint player, uint selection, bool selectionIsPlayer)
    {
        ArgumentNullException.ThrowIfNull(fellowship);
        if (selection == 0 || !selectionIsPlayer)
        {
            return FellowshipClick.Nothing;
        }

        if (fellowship.IsFellow(selection))
        {
            return new FellowshipClick(false, selection, selection == player ? "ID_Fellowship_Error_CantRecruitSelf" : "ID_Fellowship_Error_PlayerAlreadyInFellowship");
        }

        return new FellowshipClick(true, selection);
    }

    /// <summary>Dismiss (<c>DismissFellow</c>, 0x0048E750) for the remembered fellow.</summary>
    public static FellowshipClick Dismiss(FellowshipState fellowship, uint player, uint remembered)
    {
        ArgumentNullException.ThrowIfNull(fellowship);
        if (!fellowship.IsFellow(remembered))
        {
            return new FellowshipClick(false, remembered, "ID_Fellowship_Error_DismisseeNotInFellowship");
        }

        return remembered == player ? new FellowshipClick(false, remembered, "ID_Fellowship_Error_CantDismissSelf") : new FellowshipClick(true, remembered);
    }

    /// <summary>The spew-box literal of Leader for someone not in the fellowship (retail's own text, not in the dats).</summary>
    public const string NotInFellowshipLine = "That person is not in the fellowship.";

    /// <summary>
    /// The chat line a fellowship change writes (retail's <c>gmFellowshipUI</c> notices; the texts are the client's own literals): null when the change writes none. <paramref name="current"/> is the
    /// fellowship after the change (for the new fellowship's line).
    /// </summary>
    public static string? ChatLine(in FellowshipChanged change, FellowshipState? current, uint player)
    {
        switch (change.Change)
        {
            case FellowshipChange.FullUpdate when change.NewFellowship && current is not null:
                // RecvNotice_FellowshipUpdate (0x00490770): the first update of a fellowship.
                return current.Leader == player
                    ? $"You have created the Fellowship of {current.Name}."
                    : $"You have been recruited into the {current.Name} fellowship, {(current.Open ? "an open" : "a closed")} fellowship led by {current.LeaderEntry?.Name ?? string.Empty}.";
            case FellowshipChange.Disbanded:
                // FellowshipDisbanded (11.4186 0x0048F8A0; RecvNotice_FellowshipDisbanded 11.6096 0x004908B0).
                return change.PlayerLed ? "You have disbanded your Fellowship." : $"{change.LeaderName} has disbanded your Fellowship.";
            case FellowshipChange.Dismissed:
                // FellowDismissed (0x0048FC50).
                if (change.Fellow == player)
                {
                    return $"{change.LeaderName} has dismissed you from the Fellowship.";
                }

                return change.PlayerLed ? $"You dismiss {change.MemberName} from your Fellowship." : $"{change.MemberName} has been dismissed from the Fellowship.";
            case FellowshipChange.Quit:
                // FellowQuit (11.4186 0x0048FAE0; RecvNotice_FellowQuit 11.6096 0x004908C0).
                return change.Fellow == player ? $"You are no longer a member of the {change.FellowshipName} Fellowship." : $"{change.MemberName} has left your Fellowship.";
            case FellowshipChange.FellowAdded:
                // FellowAdded (0x0048FF00).
                return $"{change.MemberName} is now a member of your Fellowship.";
            default:
                return null;
        }
    }

    /// <summary>
    /// The single-option sends of a box set to <paramref name="value"/>, in <c>CPlayerModule::OnChanged</c>'s order (11.6096 0x0059B8F0): turning IgnoreFellowshipRequests on turns
    /// FellowshipAutoAcceptRequests off first (and the reverse), and that nested change is sent before the box's own. <paramref name="current"/> reads an option's value now by PlayerOption number.
    /// </summary>
    public static IReadOnlyList<(uint PlayerOption, bool Value)> OptionSends(uint playerOption, bool value, Func<uint, bool> current)
    {
        ArgumentNullException.ThrowIfNull(current);
        var other = playerOption switch
        {
            IgnoreFellowshipRequests => FellowshipAutoAcceptRequests,
            FellowshipAutoAcceptRequests => IgnoreFellowshipRequests,
            _ => 0u,
        };
        if (value && other != 0 && current(other))
        {
            return [(other, false), (playerOption, true)];
        }

        return [(playerOption, value)];
    }
}
