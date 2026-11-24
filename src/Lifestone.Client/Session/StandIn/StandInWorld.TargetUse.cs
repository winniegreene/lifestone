// Re-expresses ACEmulator/ACE@95ef426d Source/ACE.Server/WorldObjects/Player_Use.cs (HandleActionUseWithTarget 29-56: the source and target lookups) and
// Source/ACE.Server/Managers/RecipeManager.cs (UseObjectOnTarget 59-73: the item on itself, and no recipe) (AGPL-3.0)
// [with changes: the stand-in has no recipes, so every tool it does not know otherwise ends on ACE's no-recipe line; names are the objects' plain names (ACE's NameWithMaterial)].
using Lifestone.Net.Messages;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.StandIn;

// The UI's tool on a target (docs/retail-ui.md, "Using one item on another"). The stand-in answers what ACE's base path answers, so a first-session UI use of any held tool ends with
// a UseDone instead of the old NotSupportedException.
internal sealed partial class StandInWorld
{
    /// <summary>ACE's <c>ChatMessageType.Craft</c> (0x18), the type of the recipe manager's system lines.</summary>
    internal const int CraftChatType = 0x18;

    /// <summary>
    /// A GameAction 0x0035 for a tool neither the key rule nor the heal rules take: null for a Handy Healing Kit or a Potion of Healing (the heal rules answer them, or say loudly that the visit has none:
    /// <c>TODO(m4-standin-heal)</c>). ACE's order: a source the player does not
    /// hold, or a target that is neither the player nor a known object, is a bare UseDone (<c>Player_Use.cs:42-56</c>); the tool on itself is the "cannot be combined with itself" system line, the "on
    /// itself" transient and a UseDone (<c>RecipeManager.cs:59-65</c>); anything else has no recipe here: "The X cannot be used on the Y." and UseDone 0 (<c>RecipeManager.cs:69-73</c>).
    /// </summary>
    internal OutboundTicket? UseUnknownTool(uint item, uint target)
    {
        var held = InPack(item, out var tool);
        if (held && tool.Wcid is HandyKitWcid or HealingPotionWcid)
        {
            return null;
        }

        var state = _reducer.State;
        var self = state.Self.Guid;
        if (!held || target == 0 || (target != self && !state.Objects.Contains(target)))
        {
            Later(sink => UseDone(sink));
            return Ticket();
        }

        var toolName = NameOf(item, tool.Name);
        if (item == target)
        {
            Later(sink =>
            {
                AnswerLog.Add("F7E0");
                sink.OnServerMessage(Context(sink), new ServerMessageMsg("The " + toolName + " cannot be combined with itself.", CraftChatType));
                AnswerLog.Add("02EB");
                sink.OnTransientString(Context(sink), Header(0x02EB), new TransientStringEvent("You can't use the " + toolName + " on itself."));
                UseDone(sink);
            });
            return Ticket();
        }

        var targetName = NameOf(target, target == self ? state.Self.Name ?? "you" : "object");
        Later(sink =>
        {
            AnswerLog.Add("F7E0");
            sink.OnServerMessage(Context(sink), new ServerMessageMsg("The " + toolName + " cannot be used on the " + targetName + ".", CraftChatType));
            UseDone(sink);
        });
        return Ticket();
    }

    private string NameOf(uint guid, string fallback) => _reducer.State.Objects.TryGet(guid, out var o) ? o.Name : fallback;
}
