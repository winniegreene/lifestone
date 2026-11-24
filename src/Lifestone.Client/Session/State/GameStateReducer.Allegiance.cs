using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.State;

/// <summary>
/// Retail-gap S07 (allegiance): the player's allegiance (docs/retail-ui.md section 23.18.1). GameEvent 0x0020 AllegianceUpdate replaces
/// <see cref="GameState.Allegiance"/> (retail <c>ClientAllegianceSystem::Handle_Allegiance__AllegianceUpdate</c>, 11.6096 0x0056AEC0); 0x027A writes retail's
/// login line for a member of the profile; 0x027C writes the <c>@allegiance info</c> lines; 0x0003 is published; 0x01C8 is logged (retail's dispatcher has no
/// case for it). The player's Patron (25) and Monarch (26) instance ids from a 0x02DA land in the qualities, so the allegiance tab re-asks.
/// </summary>
internal sealed partial class GameStateReducer
{
    /// <summary>PropertyInstanceId Patron (ACE <c>PropertyInstanceId.Patron</c>).</summary>
    internal const uint PatronInstanceProperty = 25;

    /// <summary>PropertyInstanceId Monarch (ACE <c>PropertyInstanceId.Monarch</c>).</summary>
    internal const uint MonarchInstanceProperty = 26;

    private bool _allegianceDoneLogged;

    /// <summary>GE 0x0020: the player's allegiance profile.</summary>
    public void OnAllegianceUpdate(in InboundContext context, in GameEventHeader header, AllegianceUpdateMsg message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var revision = ++_state.AllegianceRevision;
        var profile = AllegianceProfile.From(message.Rank, message.Profile, revision, _clock.Time.GetUtcNow());
        _state.Allegiance = profile;
        Changed();
        var self = _state.Self.Guid;
        _log.Info(
            SessionLog.Category,
            "allegiance update",
            new LogField("members", message.Profile.TotalMembers),
            new LogField("followers", message.Profile.TotalVassals),
            new LogField("records", message.Profile.Hierarchy.Nodes.Length),
            new LogField("monarch", profile.MonarchId),
            new LogField("patron", profile.PatronOf(self)?.Guid ?? 0),
            new LogField("vassals", profile.VassalsOf(self).Count),
            new LogField("version", message.Profile.Hierarchy.OldVersion));
        if (profile.Refusal is { } refusal)
        {
            // Retail's unpack stops at the refused record too and keeps what it has.
            _log.Warn(SessionLog.Category, "allegiance update: the tree stopped at a refused record (kept as retail keeps it)", new LogField("why", refusal));
        }

        Publish(new AllegianceChanged(revision));
    }

    /// <summary>GE 0x0003: the server gave up on an update (ACE never sends it).</summary>
    public void OnAllegianceUpdateAborted(in InboundContext context, in GameEventHeader header, in AllegianceUpdateAbortedEvent message)
    {
        _log.Info(SessionLog.Category, "allegiance update aborted", new LogField("error", message.Error));
        Publish(new AllegianceUpdateAborted(message.Error));
    }

    /// <summary>GE 0x01C8: ACE's follow-up to every 0x0020 (retail's dispatcher has no case for it, <c>UIQueueManager::ProcessNetBlobData</c> 11.6096 0x0055BCD0).</summary>
    public void OnAllegianceUpdateDone(in InboundContext context, in GameEventHeader header, in AllegianceUpdateDoneEvent message)
    {
        if (message.Error != 0)
        {
            _log.Warn(SessionLog.Category, "allegiance update done with an error (ACE always sends none)", new LogField("error", message.Error), new LogField("name", WeenieErrorText.NameOf(message.Error) ?? "unnamed"));
            return;
        }

        if (!_allegianceDoneLogged)
        {
            _allegianceDoneLogged = true;
            _log.Info(SessionLog.Category, "allegiance update done (0x01C8; retail has no handler for it; logged once a session)");
        }
    }

    /// <summary>
    /// GE 0x027A (<c>ClientAllegianceSystem::Handle_Allegiance__AllegianceLoginNotificationEvent</c>, 11.6096 0x0056AD90; <c>gmAllegianceUI::RecvNotice_AllegianceLogin</c> 0x00492500): for a member of
    /// the profile, the chat line "&lt;name&gt; is logged in." or "&lt;name&gt; has logged out." (type 0). ACE sends the notice to every online member of the whole allegiance, so most name a member
    /// outside the player's profile: retail writes no line for those, and neither does this.
    /// </summary>
    public void OnAllegianceLoginNotification(in InboundContext context, in GameEventHeader header, in AllegianceLoginNotificationEvent message)
    {
        if (_state.Allegiance?.Get(message.Member) is not { } member)
        {
            return;
        }

        AddChat(new ChatLine(_clock.Now, ChatKind.System, 0, null, 0, member.Name + (message.LoggedIn ? " is logged in." : " has logged out.")));
        Publish(new AllegianceLoginNoticed(message.Member, message.LoggedIn));
    }

    /// <summary>
    /// GE 0x027C (<c>ClientAllegianceSystem::Handle_Allegiance__AllegianceInfoResponseEvent</c>, 11.6096 0x0056AF70): the <c>@allegiance info</c> answer as retail writes it to chat (type 0), when
    /// the target is in the answer's profile: the asterisk note, the target, its patron and its vassals, each full name followed by " *" when logged in.
    /// </summary>
    public void OnAllegianceInfoResponse(in InboundContext context, in GameEventHeader header, AllegianceInfoResponseMsg message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var profile = AllegianceProfile.From(0, message.Profile, _state.AllegianceRevision, _clock.Time.GetUtcNow());
        if (profile.Get(message.Target) is not { } target)
        {
            _log.Info(SessionLog.Category, "allegiance info response for a target not in its own profile: no lines (as retail)", new LogField("target", message.Target));
            return;
        }

        foreach (var line in AllegianceInfoLines(profile, target))
        {
            AddChat(new ChatLine(_clock.Now, ChatKind.System, 0, null, 0, line));
        }
    }

    /// <summary>The info response's lines (retail <c>Handle_Allegiance__AllegianceInfoResponseEvent</c>, 11.6096 0x0056AF70).</summary>
    internal static IEnumerable<string> AllegianceInfoLines(AllegianceProfile profile, AllegianceMember target)
    {
        yield return "Note: An asterisk (*) indicates that the character is currently online.";
        yield return "Allegiance information for " + Online(target) + ":";
        if (profile.PatronOf(target.Guid) is { } patron)
        {
            yield return "   Patron: " + Online(patron);
        }

        var vassals = profile.VassalsOf(target.Guid);
        if (vassals.Count > 0)
        {
            yield return "   Vassals: ";
            foreach (var vassal in vassals)
            {
                yield return "      " + Online(vassal);
            }
        }

        static string Online(AllegianceMember member) => AllegianceRules.FullName(member) + (member.LoggedIn ? " *" : string.Empty);
    }

    /// <summary>
    /// A 0x02DA for the player's Patron (25) or Monarch (26): written to the player's instance ids (0 removes) with <see cref="QualitiesChanged"/>, so the allegiance tab re-asks
    /// (<c>gmAllegianceUI::OnQualityChanged</c>, 11.6096 0x00491090). False for another object or property (the caller logs it as before).
    /// </summary>
    private bool ApplyPlayerAllegianceInstanceId(in PublicUpdateInstanceIdMsg message)
    {
        if (message.Guid != _state.Self.Guid || message.Property is not (PatronInstanceProperty or MonarchInstanceProperty))
        {
            return false;
        }

        var ids = _state.Self.Qualities.InstanceIds;
        if (message.Value == 0)
        {
            ids.Remove(message.Property);
        }
        else
        {
            ids[message.Property] = message.Value;
        }

        Changed();
        _log.Info(SessionLog.Category, "the player's allegiance instance id", new LogField("property", message.Property), new LogField("value", message.Value));
        Publish(new QualitiesChanged(QualityChange.InstanceId, message.Property));
        return true;
    }

    /// <summary>The world was left: the profile is forgotten (<c>ClientAllegianceSystem::OnEndCharacterSession</c>, 11.6096 0x0056AD40).</summary>
    private void DropAllegianceForLeave()
    {
        _state.Allegiance = null;
        _allegianceDoneLogged = false;
    }
}
