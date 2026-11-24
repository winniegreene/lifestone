using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.StandIn;

/// <summary>
/// The stand-in's Aetheria slots (retail-gap slice S16, docs/retail-ui.md section 23.5): a host hook unlocks the player's sigil slots offline, so the paperdoll's sigil slots show as ACE's unlock shows them. A placeholder
/// (<c>TODO(paperdoll-standin-aetheria)</c>, noted once): ACE unlocks them through <c>Player.Enlightenment</c> (Enlightenment.cs:195-196) or the admin command <c>DeveloperCommands.HandleEnableAetheria</c>
/// (DeveloperCommands.cs:2042-2051), each <c>Player.UpdateProperty(AetheriaBitfield)</c>, which sends the private int update 0x02CD for property 322; the stand-in has neither, so the host sends that update.
/// The stand-in's PlayerDescription is built from its fixed profile (StandInVisit), so a re-login on the stand-in does not carry the value as ACE's <c>[SendOnLogin]</c> 322 would (PropertyInt.cs:500-501).
/// </summary>
internal sealed partial class StandInWorld
{
    /// <summary>The player's int property of unlocked Aetheria slots (ACE <c>PropertyInt.AetheriaBitfield</c>, 322).</summary>
    internal const uint AetheriaBitfieldProperty = 322;

    /// <summary>Sends ACE's 0x02CD for property 322 with <paramref name="bits"/> (1 blue, 2 yellow, 4 red; ACE <c>AetheriaBitfield</c>), after the stand-in's usual delay.</summary>
    internal void SetAetheria(int bits)
    {
        NotePlaceholder("paperdoll-standin-aetheria", "the sigil slots are unlocked by a host call (StandInServer.UnlockAetheria), not by ACE's Enlightenment or its admin command");
        Later(sink => PrivateUpdate(sink, PrivateUpdateKind.PropertyInt, AetheriaBitfieldProperty, bits));
    }
}
