using Lifestone.Client.Diagnostics;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.StandIn;

/// <summary>
/// The spellbook and component page's sends (retail gap S09), answered as ACE answers them: GameAction 0x01A8 RemoveSpell (<c>Player_Spells.cs</c> <c>HandleActionMagicRemoveSpellId</c>: a known spell leaves
/// the book and GameEvent 0x01A8 answers it; an unknown one is an error in ACE's log and no answer), 0x0286 SpellbookFilter (<c>HandleSpellbookFilters</c>: the word is stored, no answer) and 0x0224
/// SetDesiredComponentLevel (<c>HandleSetDesiredComponentLevel</c>: a spell component's row is added, updated or removed, no answer). What the character stores rides the next visit's description, as ACE's
/// database carries it to the next login (the kept values live on the responder, as <see cref="StandInResponder.KeptBars"/> do).
/// </summary>
internal sealed partial class StandInWorld
{
    /// <summary>The three kinds of send, in the order they came, for the play checks: the action type, then its fields (the spell, the word, or the wcid and the amount).</summary>
    internal List<(uint Type, uint First, int Second)> SpellbookSends { get; } = [];

    /// <summary>GameAction 0x01A8: as ACE, a spell the character knows leaves the book and 0x01A8 answers it after the stand-in's delay; any other spell is logged as ACE logs it and answered with nothing.</summary>
    internal OutboundTicket RemoveSpell(uint spellId)
    {
        SpellbookSends.Add((Net.Messages.GameActionTypes.RemoveSpell, spellId, 0));
        var responder = _reducer.LocalResponder;
        if (!KnowsAsServer(spellId))
        {
            Log?.Info(SessionLog.Category, "stand-in: RemoveSpell " + spellId + ": Invalid spellId passed to Player.RemoveSpellFromSpellBook (ACE's error text; no answer)");
            return Ticket();
        }

        if (_knownSpells.TryGetValue(_reducer.State.Self.Guid, out var known))
        {
            known.Remove(spellId);
        }

        responder?.KeptRemovedSpells.Add(spellId);
        responder?.KeptLearnedSpells.Remove(spellId);
        var guid = _reducer.State.Self.Guid;
        Later(sink =>
        {
            AnswerLog.Add("01A8");
            sink.OnMagicRemoveSpell(Context(sink), new GameEventHeader(guid, 0, GameEventTypes.MagicRemoveSpell), new MagicRemoveSpellEvent((ushort)spellId, 0));
        });
        return Ticket();
    }

    /// <summary>GameAction 0x0286: the word is kept for the next visit's description; no answer.</summary>
    internal OutboundTicket SpellbookFilters(uint filters)
    {
        SpellbookSends.Add((Net.Messages.GameActionTypes.SpellbookFilter, filters, 0));
        if (_reducer.LocalResponder is { } responder)
        {
            responder.KeptFilters = filters;
        }

        return Ticket();
    }

    /// <summary>
    /// GameAction 0x0224: a weenie class that is not a spell component is dropped with ACE's warning (the pinned component map, <see cref="ComponentWeenies"/>, stands in for ACE's
    /// <c>SpellComponent.SpellComponentWCIDs</c>); an amount above 0 keeps the row, 0 removes it; no answer.
    /// </summary>
    internal OutboundTicket SetDesiredComponentLevel(uint wcid, int amount)
    {
        SpellbookSends.Add((Net.Messages.GameActionTypes.SetDesiredComponentLevel, wcid, amount));
        if (!ComponentWeenies.TryGetByWcid(wcid, out _))
        {
            Log?.Info(SessionLog.Category, "stand-in: HandleSetDesiredComponentLevel(" + wcid + ", " + amount + "): invalid spell component wcid (ACE's warning; dropped)");
            return Ticket();
        }

        if (_reducer.LocalResponder is { } responder)
        {
            var rows = responder.KeptDesiredComponents;
            var at = rows.FindIndex(r => r.ComponentId == wcid);
            if (at >= 0)
            {
                rows.RemoveAt(at);
            }

            // A kept 0 is a removal the next description must apply, so it is kept too (WithSpellbookKept reads it).
            rows.Add(new DesiredComponentDesc(wcid, amount));
        }

        return Ticket();
    }

    /// <summary>
    /// Whether ACE's book holds <paramref name="spellId"/> now: taught this visit, or in the client's book (the description, kept spells included) and not removed since. The client's book drops a removal only when the
    /// 0x01A8 answer arrives, while ACE's has dropped it at the send.
    /// </summary>
    private bool KnowsAsServer(uint spellId) =>
        (_knownSpells.TryGetValue(_reducer.State.Self.Guid, out var known) && known.Contains(spellId))
        || (_reducer.State.Self.Spellbook.Knows(spellId) && _reducer.LocalResponder?.KeptRemovedSpells.Contains(spellId) != true);

    /// <summary>A spell the stand-in teaches (0x02C1) is kept for the next visit's description and is no longer a kept removal.</summary>
    internal void NoteSpellLearned(uint spellId)
    {
        if (_reducer.LocalResponder is { } responder)
        {
            responder.KeptRemovedSpells.Remove(spellId);
            responder.KeptLearnedSpells.Add(spellId);
        }
    }

    /// <summary>
    /// <paramref name="description"/> with what the character stored this run: the learned spells added, the removed spells taken out, the kept filter word over the description's, and the kept desired
    /// components merged (a kept row replaces the description's, a kept 0 removes it, a new component goes at the end). Unchanged when nothing was sent.
    /// </summary>
    internal PlayerDescriptionMsg WithSpellbookKept(PlayerDescriptionMsg description)
    {
        if (_reducer.LocalResponder is not { } responder)
        {
            return description;
        }

        if (responder.KeptLearnedSpells.Count > 0)
        {
            const float learnedProbability = 2.0f; // BiotaExtensions.GetOrAddKnownSpell's default, which LearnSpellWithNetworking passes
            var learned = description.Spells;
            foreach (var id in responder.KeptLearnedSpells)
            {
                if (!learned.ContainsKey(id))
                {
                    learned = learned.Add(id, learnedProbability);
                }
            }

            description = description with { Spells = learned };
        }

        if (responder.KeptRemovedSpells.Count > 0 && description.Spells is { } spells)
        {
            description = description with { Spells = spells.RemoveRange(responder.KeptRemovedSpells) };
        }

        if (responder.KeptFilters is { } filters)
        {
            description = description with { SpellbookFilters = filters };
        }

        if (responder.KeptDesiredComponents.Count > 0)
        {
            var rows = (description.DesiredComponents.IsDefault ? [] : description.DesiredComponents).ToList();
            foreach (var kept in responder.KeptDesiredComponents)
            {
                var at = rows.FindIndex(r => r.ComponentId == kept.ComponentId);
                if (kept.Amount == 0)
                {
                    if (at >= 0)
                    {
                        rows.RemoveAt(at);
                    }
                }
                else if (at >= 0)
                {
                    rows[at] = kept;
                }
                else
                {
                    rows.Add(kept);
                }
            }

            // ACE's PackableHashTable.WriteOld: 256 buckets, the rows ordered by bucket (a stable sort, so a bucket keeps the stored order).
            description = description with { DesiredComponents = [.. rows.OrderBy(static r => r.ComponentId % 256)], DesiredComponentBuckets = 256 };
        }

        return description;
    }
}
