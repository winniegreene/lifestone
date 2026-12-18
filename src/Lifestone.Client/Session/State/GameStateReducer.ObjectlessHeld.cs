using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.State;

/// <summary>
/// A held entry that never gets a world object (<see cref="ReleaseObjectlessHeld"/>). Every reader of the pack counts by the weenie of each entry's object, so one entry without an object makes
/// the whole pack unreadable: the gear verify fails, the quartermaster reads nothing, the self-buff rule keeps its last answer.
/// </summary>
internal sealed partial class GameStateReducer
{
    /// <summary>
    /// How long a held entry may have no world object before the sweep lets it go. ACE sends an item's create right after its 0x0022 (capture.md C3: 1 to 10 ms), so a longer wait is no
    /// lag. It is shorter than the gear verify's own wait (10 s, then 5 s after its Identify) so the sweep settles the pack first.
    /// </summary>
    internal const double ObjectlessHeldSeconds = 12.0;

    private const double ObjectlessSweepSeconds = 1.0;

    private readonly Dictionary<uint, double> _objectlessSince = [];
    private readonly HashSet<uint> _objectlessSeen = [];
    private readonly List<uint> _objectlessDue = [];
    private double _nextObjectlessSweep;

    /// <summary>
    /// On by default. The replayer turns it off for a recording made before the rule (<see cref="Recording.RecordingHeader.ClientRulesQueuedContents"/>), so it replays to its own trailer digest.
    /// </summary>
    internal bool ReleasesObjectlessHeld { get; set; } = true;

    /// <summary>
    /// Releases a held entry that has had no world object for <see cref="ObjectlessHeldSeconds"/>, as a 0x0024 would, and says so in a WARN naming it. The server still holds the item. The one
    /// cause found, a corpse's F747 ahead of the pick-up's 0x0022 taking the item's object with it, is fixed in <c>DropContentsOf</c> (live: a Silver Pea, 0x80000586, held 3 h with no
    /// object, and the run stopped at its buff station); this is the net for any other create that never comes. The item is back at the next login, or when a 0x0022 names it again.
    /// Once a second, allocation-free while every entry has its object.
    /// </summary>
    private void ReleaseObjectlessHeld()
    {
        if (!ReleasesObjectlessHeld)
        {
            return;
        }

        var now = _clock.Now;
        if (now < _nextObjectlessSweep)
        {
            return;
        }

        _nextObjectlessSweep = now + ObjectlessSweepSeconds;
        var inventory = _state.Self.Inventory;
        if (_state.Self.Guid == 0 || !inventory.IsKnown || !inventory.ListsComplete)
        {
            _objectlessSince.Clear(); // the lists are not whole yet: an entry may be waiting for its create
            return;
        }

        _objectlessSeen.Clear();
        _objectlessDue.Clear();
        var pack = inventory.Pack;
        for (var i = 0; i < pack.Count; i++)
        {
            NoteObjectless(pack[i].Guid, now);
        }

        var sides = inventory.SidePacks;
        for (var i = 0; i < sides.Count; i++)
        {
            NoteObjectless(sides[i].Guid, now);
            var inside = inventory.ItemsIn(sides[i].Guid);
            for (var j = 0; j < inside.Count; j++)
            {
                NoteObjectless(inside[j].Guid, now);
            }
        }

        var equipped = inventory.Equipped;
        for (var i = 0; i < equipped.Count; i++)
        {
            NoteObjectless(equipped[i].Guid, now);
        }

        if (_objectlessSince.Count != 0)
        {
            foreach (var guid in _objectlessSince.Keys)
            {
                if (!_objectlessSeen.Contains(guid))
                {
                    _objectlessSince.Remove(guid); // its object came, or it left the pack
                }
            }
        }

        for (var i = 0; i < _objectlessDue.Count; i++)
        {
            var guid = _objectlessDue[i];
            var place = inventory.Find(guid);
            _log.Warn(
                ObjectsLogCategory,
                "TODO(m6-held-without-object): a held entry has had no world object for 12 s although the server holds it, so no reader of the pack could count it: released from the model; it is back at the next login (the cause is not known; the corpse-delete race is fixed)",
                new LogField("guid", guid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture)),
                new LogField("container", place.Container.ToString("X8", System.Globalization.CultureInfo.InvariantCulture)),
                new LogField("seconds", now - _objectlessSince[guid]));
            _objectlessSince.Remove(guid);
            Leave(guid, InventoryChangeKind.Removed, 0);
        }
    }

    private void NoteObjectless(uint guid, double now)
    {
        if (_state.Objects.Contains(guid))
        {
            return;
        }

        _objectlessSeen.Add(guid);
        if (!_objectlessSince.TryGetValue(guid, out var since))
        {
            _objectlessSince[guid] = now;
        }
        else if (now - since >= ObjectlessHeldSeconds)
        {
            _objectlessDue.Add(guid);
        }
    }
}
