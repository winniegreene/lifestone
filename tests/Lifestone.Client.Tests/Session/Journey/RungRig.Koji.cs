using System.Numerics;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The buff bot's portals over the stand-in ACE: Koji as a player at his post, who hears her tells. <see cref="KojiAnswers"/> gives his line to the n-th portal tell; an <see cref="BuffBotPortalWire.Up"/> line makes his gateway
/// (weenie 1955) 3 m from him, whose Use drops at <see cref="KojiDrop"/>, as ACE's summon places it (WorldObject_Magic.cs HandleCastSpell_PortalSummon).
/// </summary>
internal sealed partial class RungRig
{
    /// <summary>Koji's guid in the rig (a player's: the database's in play).</summary>
    public const uint KojiGuid = 0x50000A0B;

    /// <summary>The gateway's guid the n-th Up line makes (the first: this).</summary>
    public const uint GatewayGuid = 0x80001955;

    private int _kojiTells;

    /// <summary>His answer to the n-th portal tell (1 the first) and its side, or null: he answers nothing.</summary>
    public Func<int, BuffBotPortalSide, string?>? KojiAnswers { get; set; }

    /// <summary>Where his gateway drops her.</summary>
    public (uint Cell, Vector3 At) KojiDrop { get; set; }

    /// <summary>The tells she sent him.</summary>
    public List<string> KojiHeard { get; } = [];

    /// <summary>Koji at his post (<see cref="BuffBotWire"/>'s cell and point), a player, in view.</summary>
    public void PlaceKoji()
    {
        var basis = ReducerHarness.Create(KojiGuid, ReducerHarness.Stamps(), new AcPosition(BuffBotWire.Cell, new Vector3(BuffBotWire.X, BuffBotWire.Y, BuffBotWire.Z), Quaternion.Identity), name: BuffBotWire.Name);
        R.H.R.Reducer.OnCreateObject(R.H.R.Context, basis with { Weenie = basis.Weenie with { Name = BuffBotWire.Name, ObjectDescriptionFlags = WorldObjectTable.PlayerFlag } }, isUpdate: false);
    }

    private void KojiHears(FakeSend send)
    {
        Events.Add("tell:" + send.Text);
        var text = send.Text ?? string.Empty;
        After(0.3, () => R.Raw(AceWireWriters.ServerMessage($"You tell {send.Target}, \"{text}\"", 0x04)));
        if (send.Target != BuffBotWire.Name || !BuffBotPortalWire.TryParse(text, out _, out var asked) || asked is not { } side)
        {
            return;
        }

        KojiHeard.Add(text);
        var n = ++_kojiTells;
        if (KojiAnswers?.Invoke(n, side) is not { } line)
        {
            return;
        }

        After(1.0, () =>
        {
            if (BuffBotPortalWire.TryReadUp(line, out _, out _, out _))
            {
                var guid = GatewayGuid + (uint)(n - 1);
                Object(guid, "Gateway", 1955, BuffBotWire.Cell, new Vector3(BuffBotWire.X + (side == BuffBotPortalSide.Left ? -3f : 3f), BuffBotWire.Y, BuffBotWire.Z));
                _drops[guid] = KojiDrop;
            }

            R.H.R.Reducer.OnTell(R.H.R.Context, R.H.Header, new TellEvent(line, BuffBotWire.Name, KojiGuid, WorldActionRig.Player, 3, 0));
        });
    }
}
