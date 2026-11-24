namespace Lifestone.Client.RetailUi.Panels;

/// <summary>What the examine window does when the selection changes (<c>gmExaminationUI::RecvNotice_SelectionChanged</c>, 11.6096 0x004AB750).</summary>
public enum ExamineFollow
{
    /// <summary>Nothing changes.</summary>
    None,

    /// <summary>The selection cleared: the window hides.</summary>
    Hide,

    /// <summary>A new object was selected: the window examines it.</summary>
    Examine,
}

/// <summary>
/// The examine window's re-ask and selection rules, pure (docs/retail-ui.md section 23, "The re-ask, the creature view and the words"): <c>gmExaminationUI::UseTime</c> (11.6096 0x004AB8B0) re-asks a creature's appraisal every
/// <see cref="PollSeconds"/> while the window shows and the player is out of peace, and <c>RecvNotice_SelectionChanged</c> (0x004AB750) follows the selection while the window shows.
/// </summary>
public static class ExaminePollRules
{
    /// <summary>The re-ask period, seconds: <c>UseTime</c> sets <c>m_timeNextUpdate</c> to now + 0.75 (the client's literal).</summary>
    public const double PollSeconds = 0.75;

    /// <summary>
    /// True when <c>UseTime</c>'s test passes: the window's own visible bit, the frame clock at or past <paramref name="next"/>, and the player out of peace. Retail's client-side mode starts at 1 (non-combat,
    /// <c>ClientCombatSystem::Begin</c> 0x0056B1A0) and is never 0; Lifestone reads the server's 0x02CD, which is 0 before it first arrives, so 0 counts as peace too.
    /// </summary>
    public static bool PollDue(bool visible, double now, double next, int combatMode) => visible && now >= next && combatMode is not (0 or NonCombat);

    /// <summary>True when the due re-ask sends an Identify: only the creature and character windows ask, and only for a current id (<c>UseTime</c>); items never re-ask.</summary>
    public static bool PollAsks(ExamineKind kind, uint current) => kind == ExamineKind.Creature && current != 0;

    /// <summary>
    /// <c>RecvNotice_SelectionChanged</c>: with the window shown and the selection changed since the last frame (<paramref name="lastSeen"/>, tracked whether or not the window showed), a cleared selection hides it and a new object is
    /// examined. A re-selection of the object shown (<paramref name="shown"/>) or awaited (<paramref name="awaiting"/>) does nothing: retail sends a second, identical Identify there, which changes nothing on screen (a Lifestone guard).
    /// </summary>
    public static ExamineFollow Follow(bool visible, uint selected, uint lastSeen, uint shown, uint awaiting)
    {
        if (!visible || selected == lastSeen)
        {
            return ExamineFollow.None;
        }

        if (selected == 0)
        {
            return ExamineFollow.Hide;
        }

        return selected == shown || selected == awaiting ? ExamineFollow.None : ExamineFollow.Examine;
    }

    /// <summary>The non-combat mode (PropertyInt 40 CombatMode 1; ACE <c>CombatMode.NonCombat</c>).</summary>
    public const int NonCombat = 1;
}
