using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.StandIn;

/// <summary>ACE's verdict on a FinishBarber it read (<c>Player.HandleActionFinishBarber</c>, <c>Player_Character.cs</c> 404-596).</summary>
/// <param name="Reason">Which check failed.</param>
/// <param name="AceThrows">True when ACE's check throws instead of refusing (<c>ValidateHairTexture</c> over no hair style, 728): <c>BarberActive</c> then stays set.</param>
public readonly record struct StandInBarberRefusal(string Reason, bool AceThrows);

/// <summary>One FinishBarber the stand-in received.</summary>
/// <param name="Requested">The sixteen words.</param>
/// <param name="Refusal">ACE's refusal, or null when it was accepted or ignored.</param>
/// <param name="Ignored">True when it came without a StartBarber (ACE returns at once, 406).</param>
public readonly record struct StandInBarberFinish(BarberIds Requested, StandInBarberRefusal? Refusal, bool Ignored);

/// <summary>
/// The barber the host gives the stand-in (<see cref="StandInVisit.Barber"/>; the host has the dats): the stand-in player's appearance as ACE's <c>GameEventStartBarber</c> writes it,
/// ACE's checks of a FinishBarber (<see cref="StandInBarberCheck"/>) and the player's new look once one is accepted.
/// </summary>
public interface IStandInBarber
{
    /// <summary>The player's heritage (PropertyInt 188).</summary>
    uint Heritage { get; }

    /// <summary>The player's gender (PropertyInt 113).</summary>
    uint Gender { get; }

    /// <summary>The player's appearance now, as ACE's StartBarber writes it.</summary>
    BarberIds Current { get; }

    /// <summary>ACE's refusal of <paramref name="requested"/>, or null when ACE accepts it.</summary>
    StandInBarberRefusal? Refusal(in BarberIds requested);

    /// <summary>Takes the accepted <paramref name="requested"/> as the player's look (<see cref="Current"/> follows) and gives the dresser that draws it.</summary>
    IStandInDresser Restyle(in BarberIds requested);
}

// The stand-in's barber (docs/retail-ui.md section 23.22): StartBarber as ACE's Player.StartBarber sends it, FinishBarber as HandleActionFinishBarber checks and answers it.
internal sealed partial class StandInWorld
{
    private readonly List<StandInBarberFinish> _barberFinishes = [];

    internal bool BarberActive { get; private set; }

    internal int BarberStarts { get; private set; }

    internal IReadOnlyList<StandInBarberFinish> BarberFinishes => _barberFinishes;

    /// <summary>
    /// ACE's <c>Player.StartBarber</c> (<c>Player_Character.cs</c> 398-402): <c>BarberActive</c>, then GameEvent 0x0075 with the player's appearance. The stand-in's description
    /// carries no heritage or gender, so it sends ints 113 and 188 first when the player lacks them (<c>TODO(barber-standin-description)</c>, a placeholder).
    /// </summary>
    internal bool StartBarber()
    {
        if (_visit.Barber is not { } barber)
        {
            Placeholder("barber-standin-hook", "the host gave the stand-in no barber (StandInVisit.Barber), so a StartBarber sends nothing");
            return false;
        }

        BarberActive = true;
        Later(sink =>
        {
            var qualities = _reducer.State.Self.Qualities;
            if (!qualities.TryGetInt(113, out _) || !qualities.TryGetInt(188, out _))
            {
                Placeholder("barber-standin-description", "the stand-in's player description has no gender (int 113) or heritage (int 188); they are sent as private updates before the StartBarber");
                sink.OnPrivateUpdate(Context(sink), new PrivateUpdateMsg(PrivateUpdateKind.PropertyInt, 210, 113, barber.Gender, default, default, default));
                sink.OnPrivateUpdate(Context(sink), new PrivateUpdateMsg(PrivateUpdateKind.PropertyInt, 211, 188, barber.Heritage, default, default, default));
            }

            BarberStarts++;
            AnswerLog.Add("0075");
            sink.OnStartBarber(Context(sink), new GameEventHeader(_reducer.State.Self.Guid, 0, GameEventTypes.StartBarber), new StartBarberEvent(BarberAppearance.FromWords(barber.Current.ToWords())));
        });
        return true;
    }

    /// <summary>
    /// ACE's <c>Player.HandleActionFinishBarber</c>: ignored without <c>BarberActive</c> (406); otherwise every field is checked; a refusal is silent (487-492) and a throwing
    /// check leaves <c>BarberActive</c> set; an accepted request restyles the player and broadcasts F625 (580). The Empyrean motion-table update is not modelled
    /// (<c>TODO(barber-standin-empyrean)</c>).
    /// </summary>
    internal OutboundTicket FinishBarber(in BarberAppearance appearance)
    {
        var requested = BarberIds.FromWords(appearance.ToWords());
        if (!BarberActive || _visit.Barber is not { } barber)
        {
            _barberFinishes.Add(new StandInBarberFinish(requested, null, Ignored: true));
            return Ticket();
        }

        var refusal = barber.Refusal(requested);
        _barberFinishes.Add(new StandInBarberFinish(requested, refusal, Ignored: false));
        if (refusal is { } refused)
        {
            BarberActive = refused.AceThrows;
            return Ticket();
        }

        BarberActive = false;
        if (barber.Heritage == 9)
        {
            Placeholder("barber-standin-empyrean", "ACE sends an Empyrean a PrivateUpdateDataID with its float or bound motion table after a FinishBarber (Player_Character.cs 542-577); the stand-in does not");
        }

        _visit.Dresser = barber.Restyle(requested);
        Later(sink => SendLook(sink, null, always: true));
        return Ticket();
    }
}
