using System.Collections.Immutable;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The player's spellbook (<see cref="SelfState.Spellbook"/>): the spells the character knows, the favourite-spell bars, the spellbook's filters and the desired components, as GameEvent 0x0013
/// PlayerDescription sets them (retail's <c>CSpellBook</c>, <c>PlayerModule::m_favorite_spells</c>, <c>PlayerModule::m_SpellbookFilters</c> and the desired-components table) and GameEvent 0x02C1
/// MagicUpdateSpell adds to (<c>ClientMagicSystem::Handle_Magic__UpdateSpell</c>, 11.4186 0x005677F0, 11.6096 0x00568590, which asks <c>CACQualities::AddSpell</c>, 0x0058F220 / 0x00590050).
/// Empty until the description arrives; <see cref="SpellbookChanged"/> follows every change.
/// </summary>
/// <remarks>
/// Read by the spellbook and favourites panels and by the spell-bar and cast trackers. Mutated only by the reducer. The collections are immutable snapshots: a reader may keep one.
/// GameEvent 0x01A8 MagicRemoveSpell takes a spell out (<c>ClientMagicSystem::Handle_Magic__RemoveSpell</c>, 11.6096 0x00568630, which asks <c>CACQualities::RemoveSpell</c> 0x005900B0; ACE sends it
/// for a spell the player deletes through the spellbook; retail gap S09). The filter word and the desired components change at the send too (GameAction 0x0286 and 0x0224), as retail's player
/// module stores them when the page sends them (<c>gmSpellbookUI::UpdateFilter</c> 0x0048B8C0, <c>PlayerModule::SetDesiredCompLevel</c> 0x005D5A90); ACE answers neither, and the next description
/// carries what it stored.
/// </remarks>
public sealed class Spellbook
{
    /// <summary>
    /// The largest desired component amount (retail gap S09): the bound <c>gmSpellComponentUI::ListenToElementMessage</c> (11.6096 0x0048A700) checks before it sends and <c>PlayerModule::SetDesiredCompLevel</c>
    /// (0x005D5A90) checks before it stores, both 0 to 5000.
    /// </summary>
    public const int MaxDesiredComponentLevel = 5000;

    /// <summary>
    /// The amount of retail's "clear the list" send, GameAction 0x0224 {0, -1}: <c>ClientCommunicationSystem::DoFillComponents</c> (11.6096 0x00570B20) sends it for <c>/fillcomps clear</c>, then
    /// <c>PlayerModule::ClearDesiredCompList</c> (0x005D3A00) empties the client's table. The weenie class is 0 (the global <c>i_wcid</c> the decompile reads, never set).
    /// </summary>
    public const int ClearDesiredComponentsAmount = -1;

    /// <summary>An empty spellbook. Only the session creates one.</summary>
    internal Spellbook()
    {
    }

    /// <summary>True once a PlayerDescription arrived.</summary>
    public bool IsKnown { get; internal set; }

    /// <summary>
    /// The known spells: spell id to the value the description gave (retail's <c>SpellBookPage::_casting_likelihood</c>; 0 for a spell learned since, which retail adds with 0:
    /// <c>CACQualities::AddSpell</c>).
    /// </summary>
    public ImmutableDictionary<uint, float> Spells { get; private set; } = ImmutableDictionary<uint, float>.Empty;

    /// <summary>How many spells the character knows.</summary>
    public int Count => Spells.Count;

    /// <summary>True when the character knows <paramref name="spellId"/>.</summary>
    /// <param name="spellId">The spell id.</param>
    public bool Knows(uint spellId) => Spells.ContainsKey(spellId);

    /// <summary>The value of a known spell (the description's number; 0 when it was learned since).</summary>
    /// <param name="spellId">The spell id.</param>
    /// <param name="value">The value.</param>
    public bool TryGetValue(uint spellId, out float value) => Spells.TryGetValue(spellId, out value);

    /// <summary>
    /// The favourite-spell bars in the order the description carries them (ACE sends eight: bar 0 is the first spell tab's bar; the lists hold spell ids in slot order). Empty until the description
    /// arrives. Nothing sent by the client changes it: <c>AddSpellFavorite</c> 0x01E3 and <c>RemoveSpellFavorite</c> 0x01E4 show at the next description.
    /// </summary>
    public ImmutableArray<ImmutableArray<uint>> SpellBars { get; private set; } = [];

    /// <summary>One favourite bar's spell ids in slot order, or an empty array when the bar does not exist.</summary>
    /// <param name="bar">The bar's index.</param>
    public ImmutableArray<uint> Bar(int bar) => bar >= 0 && bar < SpellBars.Length && !SpellBars[bar].IsDefault ? SpellBars[bar] : [];

    /// <summary>The spellbook's filter word (retail's default 0x3FFF when the description omits it; 0 until the description arrives), changed at once when the client sends GameAction 0x0286 (retail gap S09).</summary>
    public uint Filters { get; private set; }

    /// <summary>The components the character wants to rebuy: component id to amount, in the description's order. Empty until the description arrives.</summary>
    public ImmutableArray<DesiredComponentDesc> DesiredComponents { get; private set; } = [];

    /// <summary>
    /// The size of the player module's desired-components hash table: the description's (<c>PackableHashTable::UnPack</c>, 11.6096 0x005D5E40, reads it from the table's header; ACE writes 256), the
    /// <see cref="ClientDesiredComponentBuckets"/> of a table the client made, or 0 while there is no table (none in the description, or cleared).
    /// </summary>
    public int DesiredComponentBuckets { get; private set; }

    /// <summary>The bucket count of a table the client makes at its first set (<c>PlayerModule::SetDesiredCompLevel</c> 0x005D5A90 builds <c>PackableHashTable(0x100)</c>).</summary>
    public const int ClientDesiredComponentBuckets = 0x100;

    // Every key the table holds, oldest first: the description's in wire order, then each component the client added. A key with no row holds 0: retail stores a 0 in place, and adds a key for a
    // 0 set on a component it never held (PlayerModule::SetDesiredCompLevel 0x005D5A90 adds whatever the amount).
    private ImmutableArray<uint> _desiredKeys = [];

    /// <summary>Replaces everything with the description's spellbook, bars, filters and desired components.</summary>
    internal void ApplyDescription(PlayerDescriptionMsg message)
    {
        Spells = message.Spells ?? ImmutableDictionary<uint, float>.Empty;
        SpellBars = message.SpellBars.IsDefault ? [] : message.SpellBars;
        Filters = message.SpellbookFilters;
        DesiredComponents = message.DesiredComponents.IsDefault ? [] : message.DesiredComponents;
        DesiredComponentBuckets = message.DesiredComponentBuckets;
        _desiredKeys = [.. DesiredComponents.Select(static d => d.ComponentId).Distinct()];
        IsKnown = true;
    }

    /// <summary>
    /// The desired components in the order the player module's hash table walks them (<c>gmVendorUI::FillComponentList</c>, 11.6096 0x004C5130, iterates <c>PlayerModule::GetDesiredCompHashStart</c>
    /// 0x005D5490): bucket by bucket from the lowest (a component's bucket is its weenie class modulo <see cref="DesiredComponentBuckets"/>), and within a bucket the newest key first, as
    /// <c>PackableHashTable::add</c> (11.4186 0x0052D370) puts a new key at its bucket's head. Every key the table holds, a component set to 0 with the amount 0: the fill tests its limit before each.
    /// </summary>
    public IReadOnlyList<(uint Wcid, int Amount)> DesiredComponentsInWalkOrder()
    {
        var buckets = DesiredComponentBuckets;
        var order = new List<(uint Bucket, int Age, uint Wcid, int Amount)>(_desiredKeys.Length);
        for (var age = 0; age < _desiredKeys.Length; age++)
        {
            var wcid = _desiredKeys[age];
            var amount = 0;
            foreach (var row in DesiredComponents)
            {
                if (row.ComponentId == wcid)
                {
                    amount = row.Amount;
                    break;
                }
            }

            order.Add((buckets <= 0 ? 0 : wcid % (uint)buckets, age, wcid, amount));
        }

        if (buckets > 0)
        {
            order.Sort(static (a, b) => a.Bucket != b.Bucket ? a.Bucket.CompareTo(b.Bucket) : b.Age.CompareTo(a.Age));
        }

        return [.. order.Select(static o => (o.Wcid, o.Amount))];
    }

    /// <summary>
    /// Puts a spell on a bar as the client does when it sends AddSpellFavorite (M3 4.2 p1): retail's <c>SpellCastSubMenu::AddSpellToPlayerModule</c> (11.6096 0x004C70B0) asks
    /// <c>PlayerModule::AddSpellFavorite</c> (0x005D5460) before <c>CM_Character::Event_AddSpellFavorite</c> (0x006A1D90) goes out, so the client's own list changes at once. The rules are ACE's
    /// (<c>HandleActionAddSpellFavorite</c>, <c>AddSpellToBar</c>): a bar above 7 or a spell the book lacks changes nothing, a spell already on the bar stays where it is, the index is clamped to the bar's length.
    /// The next PlayerDescription replaces it. Returns true when the bar changed.
    /// </summary>
    internal bool AddFavorite(uint spellId, int index, int bar)
    {
        if (bar is < 0 or > 7 || spellId == 0 || !Knows(spellId))
        {
            return false;
        }

        var bars = GrowBars(bar);
        var list = bars[bar].IsDefault ? [] : bars[bar];
        if (list.Contains(spellId))
        {
            return false;
        }

        bars[bar] = list.Insert(Math.Clamp(index, 0, list.Length), spellId);
        SpellBars = bars.ToImmutable();
        return true;
    }

    /// <summary>
    /// Takes a spell off a bar as the client does when it sends RemoveSpellFavorite: <c>SpellCastSubMenu::RemoveSpellFromPlayerModule</c> (11.6096 0x004C7000) asks <c>PlayerModule::RemoveSpellFavorite</c>
    /// (0x005D5A60) before <c>CM_Character::Event_RemoveSpellFavorite</c> (0x006A26B0) goes out; the bar closes up. Returns true when the spell was on the bar.
    /// </summary>
    internal bool RemoveFavorite(uint spellId, int bar)
    {
        if (bar is < 0 or > 7 || bar >= SpellBars.Length || SpellBars[bar].IsDefault || !SpellBars[bar].Contains(spellId))
        {
            return false;
        }

        var bars = GrowBars(bar);
        bars[bar] = bars[bar].Remove(spellId);
        SpellBars = bars.ToImmutable();
        return true;
    }

    private ImmutableArray<ImmutableArray<uint>>.Builder GrowBars(int bar)
    {
        var bars = ImmutableArray.CreateBuilder<ImmutableArray<uint>>(Math.Max(SpellBars.Length, bar + 1));
        bars.AddRange(SpellBars);
        while (bars.Count <= bar)
        {
            bars.Add([]);
        }

        return bars;
    }

    /// <summary>Adds a learned spell (0x02C1) with the value 0 as retail does; a spell the book already holds keeps its value. Returns true when the spell was new.</summary>
    internal bool Learn(uint spellId)
    {
        if (spellId == 0 || Spells.ContainsKey(spellId))
        {
            return false;
        }

        Spells = Spells.Add(spellId, 0f);
        return true;
    }

    /// <summary>
    /// Takes a removed spell out of the book (GameEvent 0x01A8; retail gap S09), as <c>CACQualities::RemoveSpell</c> (11.6096 0x005900B0) does. The bars are left as they are: retail's spell bars clean
    /// themselves and tell the server (<c>SpellCastSubMenu::UpdateFromPlayerModule</c> 0x004C7160). Returns true when the book held the spell.
    /// </summary>
    internal bool Forget(uint spellId)
    {
        if (!Spells.ContainsKey(spellId))
        {
            return false;
        }

        Spells = Spells.Remove(spellId);
        return true;
    }

    /// <summary>Sets the filter word the client sent (GameAction 0x0286; retail's player module takes it in <c>gmSpellbookUI::UpdateFilter</c> 0x0048B8C0). Returns true when it changed.</summary>
    internal bool SetFilters(uint filters)
    {
        if (Filters == filters)
        {
            return false;
        }

        Filters = filters;
        return true;
    }

    /// <summary>
    /// Deletes the desired components' table (<c>PlayerModule::ClearDesiredCompList</c>, 11.6096 0x005D3A00) after the client sent retail's clear: the rows, the keys a 0 left and the size. Returns true
    /// when there was a table.
    /// </summary>
    internal bool ClearDesiredComponents()
    {
        if (DesiredComponents.IsEmpty && _desiredKeys.IsEmpty && DesiredComponentBuckets == 0)
        {
            return false;
        }

        DesiredComponents = [];
        DesiredComponentBuckets = 0;
        _desiredKeys = [];
        return true;
    }

    /// <summary>
    /// Sets the amount of one desired component the client sent (GameAction 0x0224; <c>PlayerModule::SetDesiredCompLevel</c> 0x005D5A90): an existing row is replaced in place, a new component is added
    /// at the end, and 0 removes the row, as ACE's <c>HandleSetDesiredComponentLevel</c> removes it and its next description leaves it out; the key stays, with the amount 0. Returns true when the rows
    /// changed.
    /// </summary>
    internal bool SetDesiredComponent(uint wcid, int amount)
    {
        var index = -1;
        for (var i = 0; i < DesiredComponents.Length; i++)
        {
            if (DesiredComponents[i].ComponentId == wcid)
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            if (DesiredComponentBuckets == 0)
            {
                DesiredComponentBuckets = ClientDesiredComponentBuckets;
            }

            if (!_desiredKeys.Contains(wcid))
            {
                _desiredKeys = _desiredKeys.Add(wcid);
            }

            if (amount == 0)
            {
                return false; // a key holding 0, no row
            }

            DesiredComponents = DesiredComponents.Add(new DesiredComponentDesc(wcid, amount));
            return true;
        }

        if (amount == 0)
        {
            DesiredComponents = DesiredComponents.RemoveAt(index);
            return true;
        }

        if (DesiredComponents[index].Amount == amount)
        {
            return false;
        }

        DesiredComponents = DesiredComponents.SetItem(index, new DesiredComponentDesc(wcid, amount));
        return true;
    }

    /// <summary>Forgets everything (the player left the world, or the session was reset).</summary>
    internal void Clear()
    {
        IsKnown = false;
        Spells = ImmutableDictionary<uint, float>.Empty;
        SpellBars = [];
        Filters = 0;
        DesiredComponents = [];
        DesiredComponentBuckets = 0;
        _desiredKeys = [];
    }
}
