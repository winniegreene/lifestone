namespace Lifestone.ServerTools;

/// <summary>
/// The verbs of the <c>@lifestone</c> command (m2-plan §4.12, owner decision D51), as they appear on the wire and in a
/// reply's <c>verb</c> field. Requests match them ignoring case (ACE's command table is OrdinalIgnoreCase,
/// CommandManager.cs:22); replies always carry these lower-case spellings.
/// </summary>
public static class ToolVerbs
{
    /// <summary>The mod's state: versions, host, access level, auto-promotion, world status (<see cref="StatusData"/>).</summary>
    public const string Status = "status";

    /// <summary>Where the server thinks the player is (<see cref="WhereData"/>).</summary>
    public const string Where = "where";

    /// <summary>ACE's server-wide packet counters since boot (<see cref="NetData"/>).</summary>
    public const string Net = "net";

    /// <summary>ACE's points of interest and their destinations (<see cref="PlacesData"/>).</summary>
    public const string Places = "places";

    /// <summary>Adds experience to the player (<see cref="XpData"/>).</summary>
    public const string Xp = "xp";

    /// <summary>Teleports the player to a point of interest or an exact location (<see cref="PlaceData"/>).</summary>
    public const string Place = "place";

    /// <summary>The <c>place</c> form that names a point of interest.</summary>
    public const string PlacePoi = "poi";

    /// <summary>The <c>place</c> form that gives a cell and a frame.</summary>
    public const string PlaceLoc = "loc";

    /// <summary>Stamps, erases or checks one of the player's own quests (<see cref="QuestData"/>).</summary>
    public const string Quest = "quest";

    /// <summary>The <c>quest</c> form that stamps a quest, as ACE's quest scripts do (<see cref="QuestAction.Stamp"/>).</summary>
    public const string QuestStamp = "stamp";

    /// <summary>The <c>quest</c> form that erases a quest from the registry (<see cref="QuestAction.Erase"/>).</summary>
    public const string QuestErase = "erase";

    /// <summary>The <c>quest</c> form that reads a quest from the registry (<see cref="QuestAction.Has"/>).</summary>
    public const string QuestHas = "has";

    /// <summary>Acts on one of the caller's account's characters (<see cref="CharPurgeData"/>).</summary>
    public const string Char = "char";

    /// <summary>The <c>char</c> form that removes a character already marked for deletion from the server's database.</summary>
    public const string CharPurge = "purge";

    /// <summary>Acts on the player's own spellbook (<see cref="SpellLearnData"/>).</summary>
    public const string Spell = "spell";

    /// <summary>The <c>spell</c> form that teaches the player spells by id (ACE's Player.LearnSpellWithNetworking).</summary>
    public const string SpellLearn = "learn";

    /// <summary>Creates an item in the player's own pack (<see cref="ItemData"/>).</summary>
    public const string Item = "item";

    /// <summary>The <c>item</c> form that builds one item from the property rows the request carries, in the caller's main pack or one of its side packs (<see cref="ItemBuildData"/>); only a test account's character may call it.</summary>
    public const string ItemBuild = "build";

    /// <summary>The <c>item</c> form that removes one item from the caller's pack for good (<see cref="ItemRemoveData"/>); only a test account's character may call it.</summary>
    public const string ItemRemove = "remove";

    /// <summary>Acts on the corpses the player's own characters left in the landblock the player is in (<see cref="CorpsesData"/>).</summary>
    public const string Corpses = "corpses";

    /// <summary>The <c>corpses</c> form that sets the caller's character's own player corpses in the landblock to rot, by ACE's own decay.</summary>
    public const string CorpsesRot = "rot";

    /// <summary>Sets the player's own health, stamina and mana to their maximums, as ACE's <c>@heal</c> does (<see cref="VitalsData"/>).</summary>
    public const string Vitals = "vitals";

    /// <summary>Acts on a portal the player ties to, or reads the player's two portal ties (<see cref="PortalData"/>).</summary>
    public const string Portal = "portal";

    /// <summary>The <c>portal</c> form that sets one of the caller's two portal ties to a portal weenie (<see cref="PortalAction.TiePrimary"/>, <see cref="PortalAction.TieSecondary"/>); the buff bot only.</summary>
    public const string PortalTie = "tie";

    /// <summary>The side word of <c>portal tie</c> that sets LinkedPortalOneDID, what Primary Portal Tie sets.</summary>
    public const string PortalPrimary = "primary";

    /// <summary>The side word of <c>portal tie</c> that sets LinkedPortalTwoDID, what Secondary Portal Tie sets.</summary>
    public const string PortalSecondary = "secondary";

    /// <summary>The <c>portal</c> form that reads the player's Primary and Secondary portal ties (<see cref="PortalAction.Ties"/>).</summary>
    public const string PortalTies = "ties";
}

/// <summary>
/// One <c>@lifestone</c> request. <see cref="ToolsWire.Request"/> writes it as chat text; the mod reads it back with
/// <see cref="ToolsWire.TryParseRequest"/>. Every request may carry an <see cref="Id"/>, which the reply echoes so a
/// client can match the two.
/// </summary>
/// <param name="Id">The correlation id: 1 to 16 of <c>A-Z a-z 0-9 -</c>, or null for none.</param>
public abstract record ToolRequest(string? Id)
{
    /// <summary>The request's verb (<see cref="ToolVerbs"/>), as the reply's <c>verb</c> field carries it.</summary>
    public abstract string Verb { get; }
}

/// <summary><c>@lifestone status</c>.</summary>
/// <param name="Id">The correlation id, or null.</param>
public sealed record StatusRequest(string? Id = null) : ToolRequest(Id)
{
    /// <inheritdoc/>
    public override string Verb => ToolVerbs.Status;
}

/// <summary><c>@lifestone where</c>.</summary>
/// <param name="Id">The correlation id, or null.</param>
public sealed record WhereRequest(string? Id = null) : ToolRequest(Id)
{
    /// <inheritdoc/>
    public override string Verb => ToolVerbs.Where;
}

/// <summary><c>@lifestone net</c>.</summary>
/// <param name="Id">The correlation id, or null.</param>
public sealed record NetRequest(string? Id = null) : ToolRequest(Id)
{
    /// <inheritdoc/>
    public override string Verb => ToolVerbs.Net;
}

/// <summary><c>@lifestone places</c>.</summary>
/// <param name="Id">The correlation id, or null.</param>
public sealed record PlacesRequest(string? Id = null) : ToolRequest(Id)
{
    /// <inheritdoc/>
    public override string Verb => ToolVerbs.Places;
}

/// <summary><c>@lifestone xp &lt;amount&gt;</c>.</summary>
/// <param name="Amount">Experience to add: 1 to <see cref="ToolRequestParser.MaxXp"/> (ACE's own grantxp limit).</param>
/// <param name="Id">The correlation id, or null.</param>
public sealed record XpRequest(long Amount, string? Id = null) : ToolRequest(Id)
{
    /// <inheritdoc/>
    public override string Verb => ToolVerbs.Xp;
}

/// <summary><c>@lifestone place poi "&lt;name&gt;"</c>: teleport to one of ACE's points of interest.</summary>
/// <param name="Name">
/// The point of interest, as ACE's <c>points_of_interest</c> table names it (matched ignoring case): 1 to
/// <see cref="ToolRequestParser.MaxNameLength"/> of <c>A-Z a-z 0-9</c>, space, apostrophe and hyphen.
/// </param>
/// <param name="Id">The correlation id, or null.</param>
public sealed record PlacePoiRequest(string Name, string? Id = null) : ToolRequest(Id)
{
    /// <inheritdoc/>
    public override string Verb => ToolVerbs.Place;
}

/// <summary><c>@lifestone place loc &lt;cell&gt; &lt;x&gt; &lt;y&gt; &lt;z&gt; [&lt;qw&gt; &lt;qx&gt; &lt;qy&gt; &lt;qz&gt;]</c>: teleport to an exact location.</summary>
/// <param name="At">The destination.</param>
/// <param name="Id">The correlation id, or null.</param>
public sealed record PlaceLocRequest(ToolLocation At, string? Id = null) : ToolRequest(Id)
{
    /// <inheritdoc/>
    public override string Verb => ToolVerbs.Place;
}

/// <summary>What a <see cref="QuestRequest"/> does to the quest.</summary>
public enum QuestAction
{
    /// <summary>Stamps the quest (ACE's <c>QuestManager.Stamp</c>, what a quest script's StampQuest emote does).</summary>
    Stamp,

    /// <summary>Erases the quest from the registry (<c>QuestManager.Erase</c>).</summary>
    Erase,

    /// <summary>Only reads whether the registry holds the quest.</summary>
    Has,
}

/// <summary>
/// <c>@lifestone quest stamp|erase|has &lt;name&gt;</c>: one of the calling player's own quests. A quest is a named row in
/// the character's quest registry; a portal, a door or a conversation tests it. The mod acts on the requesting
/// player's character only, never on another.
/// </summary>
/// <param name="Action">What to do with the quest.</param>
/// <param name="Name">
/// The quest's name as ACE spells it (matched ignoring case): 1 to <see cref="ToolRequestParser.MaxQuestNameLength"/>
/// of <c>A-Z a-z 0-9</c>, <c>_</c>, <c>-</c>, <c>(</c> and <c>)</c>. Never <c>@</c>: ACE reads what follows it as a comment.
/// </param>
/// <param name="Id">The correlation id, or null.</param>
public sealed record QuestRequest(QuestAction Action, string Name, string? Id = null) : ToolRequest(Id)
{
    /// <inheritdoc/>
    public override string Verb => ToolVerbs.Quest;
}

/// <summary>
/// <c>@lifestone char purge "&lt;name&gt;"</c>: removes a character that is already marked for deletion from the server's
/// database, for good (owner decision D59). Only a character on the caller's own account that was deleted through the
/// retail character screens is purged; the graduated test characters, the caller's own character, a character that is
/// online and any other account's characters are refused (<see cref="ToolErrors.Graduated"/> and its neighbours).
/// </summary>
/// <param name="Name">
/// The character's name (matched ignoring case): 1 to <see cref="ToolRequestParser.MaxCharacterNameLength"/> of <c>A-Z a-z
/// 0-9</c>, space, apostrophe and hyphen, not starting or ending with a space.
/// </param>
/// <param name="Id">The correlation id, or null.</param>
public sealed record CharPurgeRequest(string Name, string? Id = null) : ToolRequest(Id)
{
    /// <inheritdoc/>
    public override string Verb => ToolVerbs.Char;
}

/// <summary>
/// <c>@lifestone spell learn &lt;id&gt;[,&lt;id&gt;...]</c>: teaches the calling player's own character spells by id, as ACE's
/// <c>@addspell</c> does (Player.LearnSpellWithNetworking). The reply has one typed outcome per id (<see cref="SpellOutcomes"/>).
/// </summary>
/// <param name="SpellIds">
/// The spell ids, in request order: 1 to <see cref="ToolRequestParser.MaxSpellIds"/> whole numbers (0 to 4,294,967,295), written
/// comma-separated with no spaces. An id may repeat; the second is then answered as already known. An id that is not in ACE's spell table is
/// answered as unknown and nothing is learned for it.
/// </param>
/// <param name="Id">The correlation id, or null.</param>
public sealed record SpellLearnRequest(IReadOnlyList<uint> SpellIds, string? Id = null) : ToolRequest(Id)
{
    /// <inheritdoc/>
    public override string Verb => ToolVerbs.Spell;

    /// <summary>Equal when the ids are equal in order (a record's default would compare the list by reference).</summary>
    public bool Equals(SpellLearnRequest? other) => other is not null && Id == other.Id && SpellIds.SequenceEqual(other.SpellIds);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Id);
        foreach (var id in SpellIds)
        {
            hash.Add(id);
        }

        return hash.ToHashCode();
    }
}

/// <summary>
/// <c>@lifestone item &lt;wcid&gt; [&lt;stack&gt;] [palette=&lt;n&gt;] [shade=&lt;f&gt;]</c>: creates an item in the calling player's own pack, as ACE's <c>@ci</c> does (AdminCommands.HandleCI:
/// the weenie, one new world object, its stack size, TryCreateInInventoryWithNetworking). Like <c>@ci</c>, a stack above the item's
/// maximum is clamped to it, and a stack for an item that does not stack is ignored (one item is created); the reply says what was created.
/// </summary>
/// <param name="Wcid">The weenie class id: a whole number from 0 to 4,294,967,295 (the world database decides whether it exists).</param>
/// <param name="Stack">The stack size asked for: 1 to <see cref="ToolRequestParser.MaxItemStack"/> (@ci's own limit), or null for the weenie's own.</param>
/// <param name="Id">The correlation id, or null.</param>
/// <param name="Palette">The <c>PaletteTemplate</c> to give the object (ACE's <c>@ci</c> sets <c>obj.PaletteTemplate</c> before it gives the item, AdminCommands.cs:2559-2560), 1 to <see cref="ToolRequestParser.MaxItemPalette"/>, or null for the weenie's own.</param>
/// <param name="Shade">The shade (<c>obj.Shade</c>, AdminCommands.cs:2562-2563), 0 to 1, or null for the weenie's own.</param>
public sealed record ItemRequest(uint Wcid, int? Stack = null, string? Id = null, int? Palette = null, double? Shade = null) : ToolRequest(Id)
{
    /// <inheritdoc/>
    public override string Verb => ToolVerbs.Item;
}

/// <summary>
/// <c>@lifestone item build &lt;wcid&gt; &lt;main|0xGUID&gt; &lt;position&gt; &lt;rows&gt;</c>: builds one item of the weenie <see cref="Wcid"/> whose property rows are exactly <see cref="Rows"/> (a rolled loot item as a
/// character file saved it), and puts it in the calling player's main pack or in one of the caller's side packs at <see cref="Position"/>. The mod refuses a caller whose account is not a test account that
/// may be granted items, a weenie the world does not have, a row that names no ACE property or that the pack sets itself, a pack that is not the caller's, and a pack with no room.
/// </summary>
/// <param name="Wcid">The weenie class id the item is made from.</param>
/// <param name="Container">0 for the main pack (<c>main</c> on the wire), else the guid of a side pack the caller holds (<c>0x</c> and 8 hexadecimal digits).</param>
/// <param name="Position">Where the item goes among the container's items of its kind (ACE's PlacementPosition): 0 puts it first and moves the others over; a position past the end puts it last.</param>
/// <param name="Rows">The item's property rows (<see cref="ItemRowsWire"/>); every row of every table the item has, none from the weenie.</param>
/// <param name="Id">The correlation id, or null.</param>
public sealed record ItemBuildRequest(uint Wcid, uint Container, int Position, IReadOnlyList<ItemRow> Rows, string? Id = null) : ToolRequest(Id)
{
    /// <inheritdoc/>
    public override string Verb => ToolVerbs.Item;

    /// <summary>Equal when the rows are equal in order (a record's default would compare the list by reference).</summary>
    public bool Equals(ItemBuildRequest? other) => other is not null && Wcid == other.Wcid && Container == other.Container && Position == other.Position && Id == other.Id && Rows.SequenceEqual(other.Rows);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Wcid, Container, Position, Id, Rows.Count);
}

/// <summary>
/// <c>@lifestone item remove &lt;0xGUID&gt;</c>: removes the item of that guid from the calling player's main pack or one of its side packs, as ACE removes an item it consumes (the burden and the client's view follow).
/// It is for what no player action removes: an attuned item, which ACE will not let a player drop, such as the ones a new character starts with. The mod refuses a caller whose account is not a test account that
/// may be granted items, an item the caller does not hold in a pack (a worn one included), and an item that holds other items.
/// </summary>
/// <param name="Item">The guid of the item to remove.</param>
/// <param name="Id">The correlation id, or null.</param>
public sealed record ItemRemoveRequest(uint Item, string? Id = null) : ToolRequest(Id)
{
    /// <inheritdoc/>
    public override string Verb => ToolVerbs.Item;
}

/// <summary>
/// <c>@lifestone corpses rot</c>: in the landblock the calling player is in, every player corpse named "Corpse of " and the caller's
/// own character's name (every generation of a re-created character shares the name) is set to rot in ACE's
/// <c>Corpse.EmptyDecayTime</c>, so ACE's own decay removes it, as it does for a player over the per-landblock corpse limit. It takes no
/// argument: corpses in other landblocks, creature corpses and any other name are never touched.
/// </summary>
/// <param name="Id">The correlation id, or null.</param>
public sealed record CorpsesRotRequest(string? Id = null) : ToolRequest(Id)
{
    /// <inheritdoc/>
    public override string Verb => ToolVerbs.Corpses;
}

/// <summary>
/// <c>@lifestone vitals</c>: sets the calling player's own health, stamina and mana to their maximums, as ACE's <c>@heal</c> does for a player with
/// nothing selected. It takes no argument: it never acts on another player or a creature.
/// </summary>
/// <param name="Id">The correlation id, or null.</param>
public sealed record VitalsRequest(string? Id = null) : ToolRequest(Id)
{
    /// <inheritdoc/>
    public override string Verb => ToolVerbs.Vitals;
}

/// <summary>What a <see cref="PortalRequest"/> does.</summary>
public enum PortalAction
{
    /// <summary>Only reads the player's LinkedPortalOneDID and LinkedPortalTwoDID.</summary>
    Ties,

    /// <summary>Sets the player's LinkedPortalOneDID to the portal weenie, as ACE's Primary Portal Tie does.</summary>
    TiePrimary,

    /// <summary>Sets the player's LinkedPortalTwoDID to the portal weenie, as ACE's Secondary Portal Tie does.</summary>
    TieSecondary,
}

/// <summary>
/// <c>@lifestone portal tie primary|secondary &lt;wcid&gt;</c> or <c>@lifestone portal ties</c>: the buff bot's portal kit (docs/session.md section 171). <c>tie</c> gives the calling player a portal tie in place, as the tie spell
/// would set it, with no teleport and no cast; only Koji the Enchanter may call it. <c>ties</c> reads the player's own two ties. Both answer the ties as ACE holds them.
/// </summary>
/// <param name="Action">What to do.</param>
/// <param name="Wcid">The portal weenie to tie to (a tie action), else 0.</param>
/// <param name="Id">The correlation id, or null.</param>
public sealed record PortalRequest(PortalAction Action, uint Wcid = 0, string? Id = null) : ToolRequest(Id)
{
    /// <inheritdoc/>
    public override string Verb => ToolVerbs.Portal;
}

/// <summary>
/// A location in AC terms: a cell id and a frame in its landblock (metres; outdoor x and y in [0, 192)), with the
/// rotation as a quaternion in wire order W, X, Y, Z. The constructor's defaults give the identity rotation; note that
/// <c>default(ToolLocation)</c> has an all-zero quaternion, which no request accepts.
/// </summary>
/// <param name="Cell">The cell id: an outdoor cell (low word 0x0001-0x0040) or an EnvCell (0x0100-0xFFFD).</param>
/// <param name="X">Origin x in the landblock frame.</param>
/// <param name="Y">Origin y in the landblock frame.</param>
/// <param name="Z">Origin z.</param>
/// <param name="Qw">Rotation w.</param>
/// <param name="Qx">Rotation x.</param>
/// <param name="Qy">Rotation y.</param>
/// <param name="Qz">Rotation z.</param>
public readonly record struct ToolLocation(uint Cell, float X, float Y, float Z, float Qw = 1, float Qx = 0, float Qy = 0, float Qz = 0)
{
    /// <summary>True unless the rotation is exactly the identity (1, 0, 0, 0), so a request must spell it out.</summary>
    public bool HasRotation => Qw != 1 || Qx != 0 || Qy != 0 || Qz != 0;
}
