namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// Every action a human or a bot can take in a session (A0's Action API, automation-vision.md §1.3): the retail
/// screens, the portal bridge, the tools panel, the scenarios and the automation engines all go through it, so the UI
/// and a bot take the same path (R2). Built by steps ST9 to ST11.
/// </summary>
/// <remarks>
/// <para><b>Handles.</b> Each call returns an <see cref="ActionHandle"/> at once and never blocks or throws for a
/// rejected request: a wrong phase, a bad argument or an offline session completes the handle with
/// <see cref="ActionOutcomeKind.Refused"/>, and an action that is not built yet with
/// <see cref="ActionOutcomeKind.NotImplemented"/> (a loud stub, logged as an ERROR). A handle completes on the server's
/// confirmation, the server's error or its timeout, inside <c>GameSession.Tick</c> (docs/session.md, "Actions").</para>
/// <para><b>Order and limits.</b> Session-phase actions (login, character operations, entering the world, logoff,
/// quit) run one at a time, in call order. Chat, use and tool requests are rate-limited, and wait in the queue rather
/// than being dropped. Stat raises, the magic lane (casts and combat-mode changes), the inventory lane (wield, unwield, move) and the heal lane (a kit, a potion) each
/// run one at a time, in call order, because the server's answers carry no request id; a cast also keeps the magic lane busy after its outcome until the server
/// ends the cast (UseDone), as ACE is busy until then. The defaults are in docs/session.md (owner decision D49).</para>
/// <para><b>Safety.</b> <see cref="KillSwitch"/> and <see cref="DryRun"/> apply to <see cref="ActionSource.Automation"/>
/// only. Automation actions also need a loopback server (R1); an offline session refuses every server action.</para>
/// <para>Game thread only.</para>
/// </remarks>
public interface IActionApi
{
    /// <summary>
    /// Logs in with the account the session was created for (the host chose it; no secret passes through here). Completes
    /// when the data check is complete and the character list is in; fails on a boot, a data mismatch, a character error
    /// after its retries, or a timeout.
    /// </summary>
    ActionHandle Login(ActionSource source = ActionSource.Host);

    /// <summary>
    /// Selects a character in the list, or none with 0 (<see cref="CharacterListState.SelectedGuid"/>). Local: no message is
    /// sent; completes at once with <see cref="ActionOutcomeKind.Local"/>.
    /// </summary>
    ActionHandle SelectCharacter(uint guid, ActionSource source);

    /// <summary>
    /// Creates a character (F656). Refused before sending unless the intent validates
    /// (<see cref="CharacterCreateIntent.TryValidate"/>: exactly 55 skills, a printable-ASCII name). Completes on F643
    /// <c>Ok</c>, or with <see cref="ActionOutcomeKind.ServerError"/> and the CharGenResult code.
    /// </summary>
    ActionHandle CreateCharacter(CharacterCreateIntent intent, ActionSource source);

    /// <summary>
    /// Deletes a character (F655 with its index in the server's list, which this finds and range-checks; ACE does not).
    /// Refused for an unknown character or one already pending deletion. Completes on the F655 acknowledgement and the
    /// list that follows it.
    /// </summary>
    ActionHandle DeleteCharacter(uint guid, ActionSource source);

    /// <summary>Restores a character pending deletion (F7D9). Completes on F643 for that character.</summary>
    ActionHandle RestoreCharacter(uint guid, ActionSource source);

    /// <summary>
    /// Enters the world with a character (F7C8, then F657 when F7DF arrives). Refused for a character pending deletion
    /// (retail ghosts Enter). Completes when F746 PlayerCreate and the player's CreateObject have arrived.
    /// </summary>
    ActionHandle EnterWorld(uint guid, ActionSource source);

    /// <summary>
    /// Sends LoginComplete (GameAction 0x00A1) when portal space ends, as retail's
    /// <c>CPlayerSystem::SendLoginCompleteNotification</c> does (11.4186 0x00562E90, 11.6096 0x00563C30). Allowed only while
    /// the player is <see cref="SelfTravel.Arriving"/> or <see cref="SelfTravel.TeleportArrived"/>, and once per arrival: a
    /// second call is refused loudly. Completes when the server clears Hidden (<see cref="SelfTravel.Present"/>).
    /// </summary>
    ActionHandle LoginComplete(ActionSource source = ActionSource.Client);

    /// <summary>Uses an object (GameAction 0x0036). Completes on GameEvent 0x01C7 UseDone: code 0 confirms, any other is a server error.</summary>
    ActionHandle Use(uint guid, ActionSource source);

    /// <summary>Asks for an object's health (GameAction 0x01BF). Completes on GameEvent 0x01C0 UpdateHealth for it.</summary>
    ActionHandle QueryHealth(uint guid, ActionSource source);

    /// <summary>Says <paramref name="text"/> aloud (GameAction 0x0015). Completes on the server's echo of the player's own speech.</summary>
    ActionHandle Talk(string text, ActionSource source);

    /// <summary>
    /// Tells <paramref name="text"/> to the character named <paramref name="target"/> (GameAction 0x005D). Completes on the
    /// server's confirmation line, or with a server error when the character is not available.
    /// </summary>
    ActionHandle Tell(string target, string text, ActionSource source);

    /// <summary>
    /// Spends <paramref name="xpToSpend"/> experience on raising one of the character's attributes (GameAction 0x0045,
    /// retail <c>CM_Train::Event_TrainAttribute</c>; wire in <c>StatActionCodecs</c>). ACE answers with the private
    /// attribute update 0x02E3 and the line "Your base X is now N!".
    /// Lane Stats: one stat action in flight at a time, in call order; timeout 5 s from the send. Completes <see cref="ActionOutcomeKind.Confirmed"/> on the
    /// attribute's private update with more experience spent; ACE's told refusal ("Your attempt to raise X has failed.") is a <see cref="ActionOutcomeKind.ServerError"/>;
    /// more experience than the character has is dropped without a word and times out.
    /// </summary>
    /// <param name="attribute">The attribute id (<c>PropertyAttribute</c>: 1 Strength, 2 Endurance, 3 Coordination, 4 Quickness, 5 Focus, 6 Self; the key of <see cref="PlayerQualities.TryGetAttribute"/>).</param>
    /// <param name="xpToSpend">The experience to spend. The wire carries it as an unsigned 32-bit value: the XP to level 126 (4,286,609,098) is above <see cref="int.MaxValue"/> but fits.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle RaiseAttribute(uint attribute, uint xpToSpend, ActionSource source);

    /// <summary>
    /// Spends <paramref name="xpToSpend"/> experience on raising one of the character's vitals (GameAction 0x0044, retail
    /// <c>CM_Train::Event_TrainAttribute2nd</c>). ACE answers with the private vital update 0x02E7 and the "Your base X is now N!" line.
    /// Lane Stats. Confirmed on the vital's own update (0x02E7, not the current value's 0x02E9); more experience than the character has gets ACE's refusal line (a ServerError).
    /// </summary>
    /// <param name="vital">The vital's maximum id (<c>PropertyAttribute2nd</c>: 1 health, 3 stamina, 5 mana; the key of <see cref="PlayerQualities.TryGetVital"/>).</param>
    /// <param name="xpToSpend">The experience to spend (unsigned 32-bit on the wire).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle RaiseVital(uint vital, uint xpToSpend, ActionSource source);

    /// <summary>
    /// Spends <paramref name="xpToSpend"/> experience on raising a trained or specialised skill (GameAction 0x0046,
    /// retail <c>CM_Train::Event_TrainSkill</c>). ACE answers with the private skill update 0x02DD and the "Your base X is now N!" line.
    /// Lane Stats. Confirmed on the skill's update with more experience spent; ACE tells no refusal (an untrained skill, too much experience, the rank cap), so those time out.
    /// </summary>
    /// <param name="skill">The skill id (<c>Skill</c>, the key of <see cref="PlayerQualities.TryGetSkill"/>).</param>
    /// <param name="xpToSpend">The experience to spend (unsigned 32-bit on the wire).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle RaiseSkill(uint skill, uint xpToSpend, ActionSource source);

    /// <summary>
    /// Trains an untrained skill, spending <paramref name="creditsToSpend"/> skill credits (GameAction 0x0047, retail
    /// <c>CM_Train::Event_TrainSkillAdvancementClass</c>). ACE answers with the private skill update 0x02DD, the credits (0x02CD) and "X trained.".
    /// Lane Stats. Confirmed when the skill's update shows it trained and the credits' update has arrived; an already-trained skill gets ACE's "Failed to train X!" line (a ServerError);
    /// credits that differ from the skill's cost, or more than the character has, are dropped without a word and time out.
    /// </summary>
    /// <param name="skill">The skill id (<c>Skill</c>).</param>
    /// <param name="creditsToSpend">The credits to spend: a signed 32-bit value on the wire (ACE reads an Int32).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle TrainSkill(uint skill, int creditsToSpend, ActionSource source);

    /// <summary>
    /// Casts a spell that needs no target: a self, item-less or area spell (GameAction 0x0048, retail <c>CM_Magic::Event_CastUntargetedSpell</c>, 11.6096 0x006A3F70).
    /// Lane Magic (one cast or combat-mode change in flight at a time, in call order; the lane stays busy after the outcome until ACE's UseDone 0x01C7, because ACE answers a
    /// cast sent sooner with "You're too busy"). Confirmed on the enchantment the spell adds to or refreshes on the player (a self spell: <see cref="EnchantmentChanged"/>) or the projectile's
    /// CreateObject from the player (a war spell; the wire does not name the caster, so it is the first Missile object that started within 5 m of the player, flies away from the player along the aim and wears the spell's Setup where the host knows it, <c>TODO(m3-cast-projectile-attribution)</c>). A Use and a Cast are never out together (ACE's UseDone names no request): the one waits for the other, and a UseDone owed by an action that ended without one is dropped for 5 s. Which a
    /// spell is comes from the SpellTable (<c>SpellInfo.MetaSpellType</c>, <c>SpellInfo.Flags</c> SelfTargeted); a spell that is neither (a buff on another target) has no proof on the wire and
    /// completes as <see cref="ActionOutcomeKind.Sent"/> when ACE ends the cast (<c>TODO(m3-cast-other-target-proof)</c>). A fizzle (GameEvent 0x028A, code 0x0402), a refusal (UseDone
    /// 0x0400 components, 0x0401 mana, any other code) or a UseDone 0 that ends a self or projectile cast without its effect is a <see cref="ActionOutcomeKind.ServerError"/> with the code;
    /// 10 s timeout. Refused at once for spell 0 (no spell) and when the player is not in the world. Casting needs the magic combat mode (<see cref="SetCombatMode"/>): ACE ends a cast made
    /// in another mode with UseDone 0 and no effect.
    /// </summary>
    /// <param name="spellId">The spell id (<c>SpellTable</c>, a spell the character knows).</param>
    /// <param name="source">Who is asking.</param>
    /// <remarks>
    /// <para>A literal <c>Cast(id, 0)</c> binds this overload (0 converts to <see cref="ActionSource"/>) unless the int overload below takes it: see <see cref="Cast(uint, int, ActionSource)"/>.</para>
    /// <para><b>The player's rule</b> (M6 item 15; every cast overload, <see cref="ActionSource.Automation"/> only, <c>--autopilot-player-rules</c>, on by default): a spell that is on none of the character's spell bars is put on
    /// one first, as a player puts it (<see cref="AddSpellFavorite"/>, and <see cref="RemoveSpellFavorite"/> for the lower level of its line it replaces: <c>SpellBarRule</c>), queued ahead of the cast; a cast whose spell is
    /// still on no bar at its turn (the spellbook lacks it) is <see cref="ActionOutcomeKind.Refused"/> by name; and <see cref="SpellBarCast"/> is published as the cast goes out.</para>
    /// </remarks>
    ActionHandle Cast(uint spellId, ActionSource source = ActionSource.Host);

    /// <summary>The object the last targeted cast, melee attack or missile attack aimed at (not the player), or 0 before any (M5 7: what <c>--examine-capture-creatures</c> follows).</summary>
    uint LastAttackTarget => 0;

    /// <summary>When <see cref="LastAttackTarget"/> was last set, on the action layer's frame clock, or NaN.</summary>
    double LastAttackTargetAt => double.NaN;

    /// <summary>
    /// Casts a spell at a target (GameAction 0x004A {target, spell}, retail <c>CM_Magic::Event_CastTargetedSpell</c>, 11.6096 0x006A3E60). Lane Magic.
    /// Completes as <see cref="Cast(uint, ActionSource)"/> does (a bolt or streak has a projectile, a self spell cast at the player's own guid an enchantment, a buff on another
    /// target completes as <see cref="ActionOutcomeKind.Sent"/>); 10 s timeout. Refused at once for spell 0 or target 0.
    /// </summary>
    /// <param name="spellId">The spell id (<c>SpellTable</c>).</param>
    /// <param name="target">The target's guid (a creature, an item or the player's own guid).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle Cast(uint spellId, uint target, ActionSource source = ActionSource.Host);

    /// <summary>
    /// The same targeted cast for an <see cref="int"/> target. It exists for one reason: a literal 0 or any int literal as the second argument would otherwise bind
    /// <see cref="Cast(uint, ActionSource)"/> (a constant 0 converts to the enumeration) and send an untargeted cast; an <see cref="int"/> parameter is an identity match and wins, so
    /// <c>Cast(id, 0)</c> is the refused "no target" and <c>Cast(id, 5)</c> is a cast at object 5. Only 0 is the refused "no target"; every other value, negative ones included, is the guid's bits
    /// passed through unchecked as the <see cref="uint"/> of <see cref="Cast(uint, uint, ActionSource)"/> (M3 1.2 review R7: a guid of 0x80000000 or more, every monster and every item the server
    /// creates, is a negative <see cref="int"/>, and refusing it made it the "no target"). A default interface method: an implementation need not provide it.
    /// </summary>
    /// <param name="spellId">The spell id.</param>
    /// <param name="target">The target's guid as an int (refused when 0; a negative value is a guid of 0x80000000 or more).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle Cast(uint spellId, int target, ActionSource source = ActionSource.Host) =>
        target != 0 ? Cast(spellId, unchecked((uint)target), source) : Cast(spellId, 0u, source);

    /// <summary>
    /// Changes the player's combat mode (GameAction 0x0053, retail <c>CM_Combat::Event_ChangeCombatMode</c>, 11.6096 0x006AA9D0). ACE answers with the private int update 0x02CD
    /// for property 40. Lane Magic (the same lane as <see cref="Cast(uint, ActionSource)"/>: ACE fails a cast in progress when the mode changes, and a cast needs the mode, so the change
    /// waits behind a cast and a cast behind the change). Confirmed on <see cref="CombatModeChanged"/> to the mode asked for; completes at once as <see cref="ActionOutcomeKind.Local"/>,
    /// sending nothing, when <see cref="PlayerQualities.CombatMode"/> already holds it. ACE's one told refusal (a weapon that does not fit the mode: WeenieError ActionCancelled) is a
    /// <see cref="ActionOutcomeKind.ServerError"/>; any other missing update is a <see cref="ActionOutcomeKind.TimedOut"/>; 5 s timeout.
    /// Refused at once for a value that is not one of <see cref="CombatMode"/>. A mode the wielded weapon forbids (melee with a caster or a launcher in hand, magic with no caster, missile with no launcher) is
    /// <see cref="ActionOutcomeKind.Refused"/> at once and never sent: the client-side guard (M4 3.1 lane g, <see cref="CombatModeGuard"/>; the owner's rule D23): ACE reverts such a mode itself (silently for one weapon, with ActionCancelled for an illegal pair).
    /// </summary>
    /// <param name="mode">The mode wanted.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle SetCombatMode(CombatMode mode, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Wields or wears an item the character carries (GameAction 0x001A {item, location}, retail <c>CM_Inventory::Event_GetAndWieldItem</c>, 11.6096 0x006AC950).
    /// Lane Inventory (one wield, unwield or move in flight at a time, in call order). Confirmed on the wield message for the item (GameEvent 0x0023, <see cref="InventoryChangeKind.Wielded"/>;
    /// ACE's 0x02DA and 0x02CE zeros before it are not the answer); ACE's refusal (GameEvent 0x00A0, <see cref="InventoryFailed"/>: the item and a weenie error, 0 for most refusals) is a
    /// <see cref="ActionOutcomeKind.ServerError"/>; 5 s timeout.
    /// Refused at once for item 0, an empty <paramref name="location"/>, an item the player neither holds nor sees, or one already wielded at that location. Retail-gap S10: an item the player sees but does not hold (in the
    /// viewed container, a corpse's or chest's, or on the ground: in the world, in no container, wielded by no one and not a creature) is wielded from the world; anything else she does not hold is refused at once, as retail's paperdoll asks: ACE walks to it and picks it up first (the pick-up's 25 s timeout and busy chain), and
    /// refuses outside peace with "Cannot pick that up and wield it while not at peace!" and its 0x00A0.
    /// </summary>
    /// <param name="item">The item's guid.</param>
    /// <param name="location">Where to wield it: the <see cref="EquipMask"/> slot (the weapon's own slot for a weapon).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle Wield(uint item, EquipMask location, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Takes a wielded or worn item off into the main pack (unwielding is a put into the player's own pack: GameAction 0x0019 {item, the player's guid, placement 0},
    /// <c>CM_Inventory::Event_PutItemInContainer</c>, 11.6096 0x006ACC80). Lane Inventory. Confirmed on the item's move into the pack
    /// (<see cref="InventoryChangeKind.Unwielded"/>); a refusal (GameEvent 0x00A0) is a <see cref="ActionOutcomeKind.ServerError"/>; 5 s timeout.
    /// Refused at once for item 0 or an item the inventory model does not have equipped.
    /// </summary>
    /// <param name="item">The item's guid.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle Unwield(uint item, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Moves an item the player holds into a pack (GameAction 0x0019 {item, container, placement}, retail <c>CM_Inventory::Event_PutItemInContainer</c>, 11.6096 0x006ACC80):
    /// from one pack to another, from a side pack to the main pack, or off the body. Lane Inventory. Confirmed on the item's put into the container
    /// (GameEvent 0x0022: <see cref="InventoryChangeKind.Moved"/>, or <see cref="InventoryChangeKind.Unwielded"/> for a worn item); a refusal (GameEvent 0x00A0) is a
    /// <see cref="ActionOutcomeKind.ServerError"/>; 5 s timeout.
    /// Refused at once for item 0. An item the player does not hold is picked up: <c>TODO(m3-pickup)</c> is closed (M4 2.1 s2) and this call is then <see cref="PickUp"/> under the kind
    /// <see cref="ActionKind.MoveToPack"/> (the same GameAction, the pick-up tracker, its 25 s timeout and its busy chain).
    /// </summary>
    /// <param name="item">The item's guid.</param>
    /// <param name="container">The pack's guid; 0 is the main pack (the player's own guid, filled in when it is sent).</param>
    /// <param name="placement">The slot in the pack (0 is the first).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle MoveToPack(uint item, uint container = 0, uint placement = 0, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Opens a corpse or chest (GameAction 0x0036 Use, retail <c>CM_Inventory::Event_UseEvent</c> 11.6096 0x006AD310; the sender of 0x0195 and the handlers of GameEvent 0x0196 and 0x0052 are unknown in retail, named
    /// <c>TODO(m4-retail-handler-0196)</c>). Lane Use. Confirmed on the 0196 for <paramref name="container"/> once every listed entry's world object is known (at most
    /// 3 s after the 0196; past it Confirmed with the missing guids logged). ACE's UseDone 0 comes between the 0196 and the contents' F745s and is not the end.
    /// A <see cref="ActionOutcomeKind.ServerError"/> when a UseDone arrives with no 0196 since the send: the detail carries the 02EB text, or "locked" when the container played its sound 0x94 (a locked chest sends no text).
    /// A container that is already open: Confirmed at once, nothing sent. 20 s timeout. Refused at once for guid 0.
    /// </summary>
    /// <param name="container">The corpse's or chest's guid.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle OpenContainer(uint container, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Closes the open ground container (GameAction 0x0195 NoLongerViewingContents). Lane Use. Confirmed on the 0052 for it (at once for a corpse, 0.42 s later for a chest); a container that is not open: Confirmed
    /// at once, nothing sent. 5 s timeout. Refused at once for guid 0.
    /// </summary>
    /// <param name="container">The container's guid.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle CloseContainer(uint container, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Picks an item up from the ground or an open container into the player's pack or a side pack (GameAction 0x0019 {item, container, placement}, retail <c>CM_Inventory::Event_PutItemInContainer</c> 0x006ACC80;
    /// ACE walks the player to the item first). Lane Inventory. Confirmed on the 0022 {item, container == the requested one}; a <see cref="ActionOutcomeKind.ServerError"/> on the 0x00A0 for the item, its code the
    /// preceding 028A's (0x001D busy, 0x0029) and its detail the 028A's or 02EB's text ("Source item not found!", "You are too encumbered ..."). 25 s timeout. After the confirmation the lane holds the next move
    /// until the pickup chain ends (the own return-stance F74C and one more motion length: 0.74 s from the ground, 1.35 s from a container), and until 3 s after an own teleport.
    /// </summary>
    /// <param name="item">The item's guid.</param>
    /// <param name="container">The pack's guid; 0 is the main pack (the player's own guid).</param>
    /// <param name="placement">The slot in the pack.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle PickUp(uint item, uint container = 0, int placement = 0, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Drops an item the player holds to the ground (GameAction 0x001B DropItem). Lane Inventory. Confirmed on the 0x019A for the item; a refusal (0x00A0) is a <see cref="ActionOutcomeKind.ServerError"/>. 5 s timeout.
    /// The lane holds the next move for the drop's chain (0.74 s).
    /// </summary>
    /// <param name="item">The item's guid.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle Drop(uint item, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Splits <paramref name="amount"/> from a stack the player holds into a pack (GameAction 0x0055). Lane Inventory. Confirmed on the 0022 of a new guid into that container (it precedes the new stack's F745 and the old
    /// stack's 0197). 5 s timeout. Retail-gap S10: a stack in the viewed container (a corpse's, a chest's) splits too (ACE searches LocationsICanMove and walks to it first: 25 s, the pick-up's timeout and busy chain).
    /// </summary>
    /// <param name="stack">The stack's guid.</param>
    /// <param name="container">The pack's guid; 0 is the main pack.</param>
    /// <param name="placement">The slot in the pack.</param>
    /// <param name="amount">How many to split off.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle SplitToContainer(uint stack, uint container, int placement, int amount, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Splits <paramref name="amount"/> from a stack the player holds onto the ground (GameAction 0x0056). Lane Inventory. Confirmed on the old stack's 0197, then the new ground stack's F745 (at most 3 s later). 5 s timeout.
    /// The lane holds the next move for the split's chain (0.74 s).
    /// </summary>
    /// <param name="stack">The stack's guid.</param>
    /// <param name="amount">How many to split off.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle SplitTo3D(uint stack, int amount, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Splits <paramref name="amount"/> from a stack the player holds, or one in the viewed container (retail-gap S10: ACE's LocationsICanMove), and wields it (GameAction 0x019B). Lane Inventory. Confirmed on the 0x0023 of a new guid at <paramref name="location"/>; a
    /// <see cref="ActionOutcomeKind.ServerError"/> on the 02EB text and the 0x00A0 (the old stack's 0197 is restored by the server). 5 s timeout; 25 s and the pick-up's busy chain for a stack in the viewed container (ACE walks to it).
    /// </summary>
    /// <param name="stack">The stack's guid.</param>
    /// <param name="location">The <see cref="EquipMask"/> to wield it at.</param>
    /// <param name="amount">How many to split off.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle SplitToWield(uint stack, EquipMask location, int amount, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Gives an item the player holds to a player or an NPC (GameAction 0x00CD {target, item, amount}). Lane Inventory. Confirmed on the 0x0024 for the item, or the 0x0022 naming the target, or the 0x0197 of a part stack;
    /// a <see cref="ActionOutcomeKind.ServerError"/> on the 028B 0x046A (an NPC with no Give emote for the item: ACE answers it also for an NPC with other emotes), 0x03EF, 0x04CE, or the 0x00A0 (0x04CD), each with its
    /// text; 028A 0x001D when the server is busy (a move or give before the post-teleport LoginComplete, or during a pick-up's chain). 20 s timeout.
    /// </summary>
    /// <param name="target">The receiver's guid.</param>
    /// <param name="item">The item's guid.</param>
    /// <param name="amount">How many to give (1 for an item that does not stack).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle Give(uint target, uint item, int amount, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Uses an item on a target (GameAction 0x0035 {item, target}, retail <c>CM_Inventory::Event_UseWithTargetEvent</c>, 11.6096 0x006AD3E0): a healing kit on the player's own guid is the hunt's heal
    /// (ACE <c>Healer.DoHealing</c>, spec §5.7). Lane Heal: one heal in flight at a time, in call order, and the lane holds the next heal until this one's UseDone AND the player's own Ready F74C AND 0.1 s have passed (ACE is
    /// busy until the Ready: a repeat at the UseDone is refused 0x001D, capture.md C2). The handle is a <see cref="HealHandle"/>; its <see cref="HealHandle.Result"/> says what the F7E0 line read.
    /// <para>Confirmed iff the UseDone 0x01C7 came with code 0 and the kit's 0x02CE Structure (property 92) fell since the send, or the kit was consumed (0x0024): a won roll (<see cref="HealResultKind.Healed"/>) and a lost roll
    /// (<see cref="HealResultKind.FailedRoll"/>: a use spent, nothing healed, never an error) both confirm. A UseDone with a code is a <see cref="ActionOutcomeKind.ServerError"/> with that code (0x04FC untrained in Healing, 0x001D busy,
    /// 0x04FE not a player target, 0x04EB jumping); a 0x028B 0x04FF (a full vital) or a 0x02EB text is a refusal read the same way (<c>TODO(m4-heal-full-vital-live)</c>: not captured live); a silent UseDone 0 with no Structure change
    /// (a kit not held, no target) is a <see cref="ActionOutcomeKind.ServerError"/> "nothing happened". A use takes about 1.5 s; 20 s timeout. Refused at once for item 0 or target 0, and offline.</para>
    /// </summary>
    /// <param name="item">The kit's guid.</param>
    /// <param name="target">The target's guid (the player's own for a self heal).</param>
    /// <param name="source">Who is asking.</param>
    HealHandle UseWithTarget(uint item, uint target, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Drinks a potion or eats food (GameAction 0x0036 Use, as <see cref="Use"/>), with the potion's own tracker. Lane Heal (the same lane and hold as <see cref="UseWithTarget"/>: ACE's chain is busy until its UseDone, and
    /// its F74C Ready comes before it). Confirmed iff the UseDone came with code 0 and the potion's stack fell (0x0197 with one fewer) or the item was removed (0x0024, the last one); the restored amount is read from the F7E0 line
    /// "The &lt;name&gt; restores N points of your &lt;Vital&gt;." (<see cref="HealResultKind.Drank"/>); N of 0 is <see cref="HealResultKind.Wasted"/>, still Confirmed, because ACE spends a potion drunk at a full vital (capture.md C3).
    /// A refusal (0x028A 0x001D busy, 0x04EB jumping) ends at the UseDone as a <see cref="ActionOutcomeKind.ServerError"/> with its code, as does a UseDone with a code. The effect comes about 0.75 s after the send and the UseDone about 1.5 s;
    /// 20 s timeout. Refused at once for item 0, and offline.
    /// <para><b>The player's rule</b> (M6 item 15; <see cref="ActionSource.Automation"/> only, <c>--autopilot-player-rules</c>, on by default): the drink is the use of the shortcut bar's item of that kind. The item drunk is
    /// the one the kind's shortcut holds (another stack of the same weenie class is swapped for it, and the handle names the item drunk); a kind with no shortcut gets one first (<see cref="AddShortcut"/> on the slot
    /// <c>DrinkBarRule</c> names, queued ahead of the drink); an item that is on no slot at its turn (a full bar) is <see cref="ActionOutcomeKind.Refused"/> by name.</para>
    /// </summary>
    /// <param name="item">The potion's or food's guid.</param>
    /// <param name="source">Who is asking.</param>
    HealHandle Drink(uint item, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Uses a charged mana stone (a Mana Charge) on the player or on one of the player's items (GameAction 0x0035 {stone, target}, retail <c>CM_Inventory::Event_UseWithTargetEvent</c>, 11.6096 0x006AD3E0).
    /// ACE (<c>ManaStone.HandleActionUseOnTarget</c>, ACE 95ef426d <c>ManaStone.cs:59-233</c>): on the player the stone's mana goes to every equipped item below its maximum, rationed evenly until the stone is empty or every item full (:121-190), with the line
    /// "The Mana Stone gives N points of mana to the following items: ...", then "Your items are fully charged." or "You need M more mana ..."; on an item it fills that item (:192-225, "The Mana Stone gives N points of mana to the X."). Then the stone's destroy roll
    /// (:235-252; a retail charge's ManaStoneDestroyChance is 1, so it is consumed: 0x0024) and UseDone 0. No motion, no busy chain. Lane Heal (one use with a UseDone at a time; it holds nothing after its UseDone).
    /// <para>Confirmed iff the UseDone came with code 0 and the "gives" line was read or the stone was removed; the detail names the mana given and what is still needed. A UseDone with a code is a <see cref="ActionOutcomeKind.ServerError"/> with it and the line before it
    /// (0x0036 ActionCancelled with "You have no items equipped that need mana."; 0x04C8 ItemDoesntHaveEnoughMana; 0x04BE YouDoNotOwnThatItem); "The X is already full of mana." before a UseDone 0 is a ServerError too (nothing was given; the stone is kept).
    /// <b>An empty stone used on an item destroys that item</b> to drain it (:84-113): the caller checks the stone's ItemCurMana (an appraisal) first. 20 s timeout. Refused at once for stone 0 or target 0, and offline.
    /// The default body throws: a view that cannot send it does not implement it.</para>
    /// </summary>
    /// <param name="stone">The charged stone's guid.</param>
    /// <param name="target">The player's own guid (every equipped item), or an item's.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle UseManaStone(uint stone, uint target, ActionSource source = ActionSource.Host) => throw new NotSupportedException("IActionApi.UseManaStone is not implemented by this view");

    /// <summary>
    /// Uses one held item on another as a crafting recipe (GameAction 0x0035 {source, target}, retail <c>CM_Inventory::Event_UseWithTargetEvent</c>, 11.6096 0x006AD3E0; ACE <c>RecipeManager.UseObjectOnTarget</c>, @95ef426d <c>Managers/RecipeManager.cs:43-149</c>). Lane Heal (one use with a UseDone at a time).
    /// Not <see cref="UseWithTarget"/>: that tracker confirms only a kit's Structure falling or the item's removal, so a recipe that keeps its source (6068) would read as a false "nothing happened", and the handle says nothing about what the recipe did.
    /// <para>The handle says only how the server ended the use: <see cref="ActionOutcomeKind.Confirmed"/> on UseDone 0 with no refusal; <see cref="ActionOutcomeKind.ServerError"/> with the code on a UseDone with a code (0x001D busy, 0x043A combat mode, 0x0437 requirements), on the WeenieError ACE sends before a UseDone 0 (0x043B untrained), or with code 0 on the
    /// refusal lines. Whether the recipe succeeded is <see cref="Quests.RecipeOutcomes.Read"/>'s to say, from the items. Holds nothing after its UseDone (ACE clears its busy flag in the same action: <c>RecipeManager.cs:137-143</c>). 20 s timeout. Refused at once for 0 guids, one item used on itself, an item not held, and offline.</para>
    /// The default body throws: a view that cannot send it does not implement it.
    /// </summary>
    /// <param name="sourceItem">The source's guid.</param>
    /// <param name="targetItem">The target's guid (a different object from the source).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle UseRecipe(uint sourceItem, uint targetItem, ActionSource source = ActionSource.Host) => throw new NotSupportedException("IActionApi.UseRecipe is not implemented by this view");

    /// <summary>
    /// Uses a held tool on any target, as the UI's <c>ItemHolder::TargetAcquired</c> does (GameAction 0x0035 UseWithTarget {item, target}, retail <c>CM_Inventory::Event_UseWithTargetEvent</c>, 11.6096 0x006AD3E0,
    /// docs/retail-ui.md "Using one item on another"): a key on a chest, a kit on a player, a stone, a dye or salvage on an item. The server's handler decides what happens; the handle says only
    /// how it ended: <see cref="ActionOutcomeKind.Confirmed"/> on UseDone 0 (the detail is the last transient or system line heard), <see cref="ActionOutcomeKind.ServerError"/> on a UseDone with a code or a
    /// WeenieError heard before a UseDone 0. Lane Heal (one use with a UseDone at a time). 20 s timeout. Refused at once for 0 guids, a tool not held, and offline. The automation keeps its own
    /// <see cref="UseWithTarget"/>, <see cref="UseManaStone"/> and <see cref="UseRecipe"/>, whose trackers read what the use did. The default body throws: a view that cannot send it does not implement it.
    /// </summary>
    /// <param name="item">The tool's guid (held by the player).</param>
    /// <param name="target">The target's guid (held, equipped, the player, or an object in the world).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle UseOnTarget(uint item, uint target, ActionSource source = ActionSource.Host) => throw new NotSupportedException("IActionApi.UseOnTarget is not implemented by this view");

    /// <summary>
    /// Merges <paramref name="amount"/> units of one stack into another stack of the same item (GameAction 0x0054 {from, to, amount}, retail
    /// <c>CM_Inventory::Event_StackableMerge</c>, 11.6096 0x006ACDD0; ACE <c>Player.HandleActionStackableMerge</c>). Lane Inventory. Confirmed when the target's stack size
    /// (GameMessage 0x0197, <see cref="InventoryChangeKind.StackChanged"/> for a held target, the object table for one on the ground or in the open container) is the size it had plus <paramref name="amount"/> and the source
    /// is gone (the whole stack: ACE's 0x0024 comes first) or has shrunk by <paramref name="amount"/> (its own 0x0197 comes first); a refusal (GameEvent 0x00A0) is a <see cref="ActionOutcomeKind.ServerError"/>; 5 s timeout.
    /// Refused at once for a guid of 0, the same stack twice, an amount of 0 or less or above the source's stack, a source or a target neither held, in the open container nor on
    /// the ground (ACE's <c>LocationsICanMove</c>), two different items, a stack the model has no size for, or a target that would pass its maximum stack.
    /// </summary>
    /// <param name="from">The source stack's guid.</param>
    /// <param name="to">The target stack's guid (the same weenie class).</param>
    /// <param name="amount">How many units to move.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle MergeStack(uint from, uint to, int amount, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Kills the player on purpose (GameAction 0x0279, no payload; retail <c>CM_Character::Event_Suicide</c>, 11.6096 0x006A2920; ACE <c>GameActionDie</c>). ACE has the player say five lines 3 s apart ("I feel faint..." and on), then
    /// the death without a victim notice (no 0x01AC): the Dead motion, health 0x02E9 to 0, NumDeaths 0x02CD up, the vitae, the purge of every enchantment, the corpse and the lifestone teleport. Completes
    /// <see cref="ActionOutcomeKind.Confirmed"/> when the player's death is seen (health 0 and NumDeaths up, in either order); the player already dead or teleporting gets WeenieError YoureTooBusy, which completes
    /// it <see cref="ActionOutcomeKind.Refused"/> with code 0x001D. Time limit 30 s on the session clock from the send (<see cref="ActionOutcomeKind.TimedOut"/>). Refused at once when the player is not in the world.
    /// </summary>
    /// <param name="source">Who is asking.</param>
    ActionHandle Suicide(ActionSource source = ActionSource.Host);

    /// <summary>
    /// Puts a spell on one of the character's spell bars (GameAction 0x01E3 {spell, index, bar}; retail <c>CM_Character::Event_AddSpellFavorite</c>, 11.6096 0x006A1D90; ACE <c>GameActionAddSpellFavorite</c>). ACE answers nothing
    /// (it ignores a bar above 7 and a spell the player does not know), so this completes as <see cref="ActionOutcomeKind.Sent"/> when it is sent. Refused at once for spell 0, a negative index, a bar outside 0 to 7, or when
    /// the player is not in the world.
    /// </summary>
    /// <param name="spellId">The spell id.</param>
    /// <param name="index">The position on the bar (0 is the first).</param>
    /// <param name="bar">The bar, 0 to 7.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle AddSpellFavorite(uint spellId, int index, int bar, ActionSource source = ActionSource.Host);

    /// <summary>
    /// M6 sprint (owner ruling 2026-11-19: a spell she learns goes on her spell bar, as a player puts it there): puts the known spell <paramref name="spellId"/> on a spell bar where the player rules place it (the line's tab, in the
    /// place of the line's lower level), as the rules do before a cast; nothing when it is on a bar already, unknown, or the book is unread. <paramref name="when"/> names the moment in the log line. A test double does nothing.
    /// </summary>
    /// <param name="spellId">The spell.</param>
    /// <param name="when">The moment, for the log line (for example "on its learning").</param>
    /// <param name="source">Who is asking.</param>
    void PlaceOnBar(uint spellId, string when, ActionSource source = ActionSource.Automation)
    {
    }

    /// <summary>
    /// Takes a spell off one of the character's spell bars (GameAction 0x01E4 {spell, bar}; retail <c>CM_Character::Event_RemoveSpellFavorite</c>, 11.6096 0x006A26B0; ACE <c>GameActionRemoveSpellFavorite</c>). ACE answers
    /// nothing (a spell that is not on the bar is ignored), so this completes as <see cref="ActionOutcomeKind.Sent"/> when it is sent. Refused at once for spell 0, a bar outside 0 to 7, or when the player is not in the world.
    /// </summary>
    /// <param name="spellId">The spell id.</param>
    /// <param name="bar">The bar, 0 to 7.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle RemoveSpellFavorite(uint spellId, int bar, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Starts a melee attack on <paramref name="target"/>: GameAction 0x0008 TargetedMeleeAttack {target, height, power} (retail <c>CM_Combat::Event_TargetedMeleeAttack</c>; ACE <c>Player.HandleActionTargetedMeleeAttack</c>,
    /// W/Player_Melee.cs). ACE walks the player to the target, swings, and repeats by itself while AutoRepeatAttacks is on, so ONE call gives a whole run of swings: the outcome says whether ACE took the attack,
    /// and the run's end is <see cref="IGameSessionView.Attack"/> (Done on GameEvent 0x01A7 {0x0036}). Completes <see cref="ActionOutcomeKind.Confirmed"/> on the first sign ACE took it (its approach, the swing, a combat notice for the target), also
    /// at once with the detail "queued" when a sequence is already running (ACE queues the power and answers nothing); <see cref="ActionOutcomeKind.ServerError"/> on its refusals; a 0x01A7 with a code and no start is a silent refusal
    /// (<see cref="ActionOutcomeKind.ServerError"/>, the code kept). Time limit 20 s on the session clock from the send (the approach can take up to 15 s). Refused at once for a power outside 0 to 1 (or not finite), height outside 1 to 3, or no target.
    /// </summary>
    /// <param name="target">The target's object id.</param>
    /// <param name="height">The attack height.</param>
    /// <param name="power">The power bar, 0 to 1 (ACE clamps it).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle Attack(uint target, AttackHeight height, float power, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Starts a missile attack on <paramref name="target"/>: GameAction 0x000A TargetedMissileAttack {target, height, accuracy} (ACE W/Player_Missile.cs). Like <see cref="Attack"/> one call gives a run of shots (capture.md C3).
    /// Completes <see cref="ActionOutcomeKind.Confirmed"/> on the first launch (the sequence's start, the held ammunition's stack falling, or the arrow's F745 taken for ours by the war-spell projectile rule),
    /// <see cref="ActionOutcomeKind.ServerError"/> on a refusal (out of range, out of ammunition, busy). Time limit 10 s. Refused at once for an accuracy outside 0 to 1 (or not finite), height outside 1 to 3, or no target.
    /// </summary>
    /// <param name="target">The target's object id.</param>
    /// <param name="height">The attack height.</param>
    /// <param name="accuracy">The accuracy bar, 0 to 1 (ACE clamps it).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle MissileAttack(uint target, AttackHeight height, float accuracy, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Cancels the attack sequence: GameAction 0x01B7 CancelAttack (ACE <c>Player.HandleActionCancelAttack</c>, W/Player_Melee.cs 240-250). The swing in progress finishes first; the sequence ends with GameEvent 0x01A7 {0x0036}, which completes
    /// this <see cref="ActionOutcomeKind.Confirmed"/>. With no sequence running ACE answers nothing and this completes at once as <see cref="ActionOutcomeKind.Sent"/>. Time limit 5 s.
    /// </summary>
    /// <param name="source">Who is asking.</param>
    ActionHandle CancelAttack(ActionSource source = ActionSource.Host);

    /// <summary>
    /// Logs the character off: adds "Logging off..." to the chat as retail does, sends F653 (the only sender), and
    /// publishes <see cref="LogOffRequested"/> for portal space. Completes when the server's F653 and the character list
    /// have arrived.
    /// </summary>
    ActionHandle LogOff(ActionSource source);

    /// <summary>
    /// Registers <paramref name="save"/>, run at every <see cref="LogOff"/> call before the F653 is queued, whoever asks: retail's <c>CPlayerSystem::LogOffCharacter</c> (11.6096 0x005642C0)
    /// calls <c>CPlayerModule::SaveToServer(false)</c> before each log off. What it queues on the Immediate lane leaves ahead of the F653, since the tick sends in call order. The retail UI's
    /// options (<c>GameOptions</c>) register their waiting 0x01A1 this way. Disposing the result forgets it. Game thread only.
    /// </summary>
    IDisposable BeforeLogOff(Action save);

    /// <summary>
    /// Changes one of the character's option bits in the player's own words: the reducer applies it as a session-local override over the PlayerDescription's words
    /// (<see cref="PlayerQualities.CharacterOptions1"/> and <see cref="PlayerQualities.CharacterOptions2"/>), publishes <see cref="QualitiesChanged"/> (<see cref="QualityChange.Options"/>)
    /// and records it. Nothing goes to the server: the retail UI's options (<c>GameOptions</c>) set a non-auto-save option this way, as retail's <c>PlayerModule</c> holds it, until the next
    /// <see cref="SetCharacterOptions"/> carries it (docs/retail-ui.md section 21.8). It applies at once and is not a handle. Game thread only.
    /// </summary>
    /// <param name="word">1 or 2: which option word.</param>
    /// <param name="mask">The option's bit in that word.</param>
    /// <param name="value">Whether the option is on.</param>
    void SetSessionOption(int word, uint mask, bool value);

    /// <summary>
    /// Ends the session: in the world F653 then a Disconnect at once, otherwise the Disconnect only (DoD 11). Completes
    /// with <see cref="ActionOutcomeKind.Sent"/>, since ACE never answers a Disconnect. In the world the <see cref="BeforeLogOff"/> saves run first and what they queue
    /// goes out ahead of the quit (<c>CPlayerSystem::LogOffCharacter(1)</c>, 11.6096 0x005642C0); everything else waiting or in flight is cancelled.
    /// </summary>
    ActionHandle Quit(ActionSource source);

    /// <summary>
    /// Where the player's movement controller (physics) sends MoveToState, AutonomousPosition and Jump. The sink stamps
    /// each with the player's current sequences; it has no handles and allocates nothing per send.
    /// </summary>
    IMovementSink Movement { get; }

    /// <summary>The automation path into the same movement controller the keyboard drives (R2).</summary>
    MoveIntents Move { get; }

    /// <summary>
    /// True refuses every new <see cref="ActionSource.Automation"/> action and cancels the queued ones
    /// (<see cref="ActionOutcomeKind.Cancelled"/>). Other sources are unaffected.
    /// </summary>
    bool KillSwitch { get; set; }

    /// <summary>
    /// True logs <see cref="ActionSource.Automation"/> actions with what they would have sent and completes them with
    /// <see cref="ActionOutcomeKind.DryRun"/>; nothing is sent. Other sources are unaffected.
    /// </summary>
    bool DryRun { get; set; }

    /// <summary>
    /// Why ACE would answer a new action "You're too busy" (WeenieError 0x001D) now, by this API's own lane rule, or null when nothing holds (M4 P5b fix FC-a1). ACE's busy state is the player's, not a lane's
    /// (<c>Player.IsBusy</c>, @95ef426d <c>Player_Inventory.cs</c> 759-782: a pickup sets it until the return stance and one more motion length; <c>Player_Magic.cs</c> 375-383 <c>VerifyBusy</c>), while the lanes serialise only their own
    /// actions: a cast sent while the Inventory lane still holds a corpse pickup's chain was refused 0x001D live (P5b gate round 1, the mage's death station). The reasons, in order: an action of the Inventory, Heal, Use or Magic lane
    /// in flight; one of those lanes held after its outcome (a move's chain, 1.35 s after a corpse pickup's return stance, a heal's Ready, a container's or a cast's UseDone); the wait after an own teleport until the LoginComplete.
    /// A caller that must not send into a busy chain (<c>RecallHome</c>) waits on it, bounded; it never retries a refusal.
    /// </summary>
    string? BusyReason { get; }

    /// <summary>
    /// M6 sprint (<c>m6-walk-after-action</c>): <see cref="BusyReason"/>'s lane reasons alone, without the wait after an own teleport: why ACE is still running one of the player's own actions now (an action of the Inventory,
    /// Heal, Use or Magic lane sent and unanswered, or one of those lanes held after its answer: a pick-up's chain, a heal's Ready, a container's or a cast's UseDone), or null. The fight's walks wait on it: a key pressed
    /// inside ACE's action does not move her. Allocates nothing. The default is <see cref="BusyReason"/>.
    /// </summary>
    string? ActionBusyReason => BusyReason;

    /// <summary>
    /// Why ACE would answer a Use of a world object "You're too busy" now (its <c>IsBusy</c>, Player_Use.cs:199-203 @95ef426d), or null. It is <see cref="ActionBusyReason"/>, except that a pick-up's chain counts only until ACE's own end
    /// of it: <c>EnqueuePickupDone</c> clears the busy state one pick-up motion after the return stance (Player_Inventory.cs:765-787), well before the Inventory lane frees the next move. The fight's corpse open waits on it
    /// (docs/session.md section 147.3). Allocates nothing. The default is <see cref="ActionBusyReason"/>.
    /// </summary>
    string? UseBusyReason => ActionBusyReason;

    /// <summary>
    /// M6 sprint (<c>m6-loot-close-after-pickup</c>; run 12, 2026-11-21 20:06:15.333 to 20:06:16.814 UTC): the item of a pick-up asked and not yet answered (waiting its turn in the Inventory lane, or sent), the oldest first, or 0.
    /// ACE looks the item up again when the pick-up's chain runs, in the container she has open and views (<c>FindObject</c> with <c>SearchLocations.LastUsedContainer</c>, Player_Inventory.cs 558-575; a pick-up asked while the last
    /// one's return stance runs is queued and verified then, <c>NextPickup</c>, 806-816, 821-828 @95ef426d), so a close of that container before the answer makes ACE answer "Source item not found!" and the pick-up is lost. A closer
    /// of a ground container reads this first (<see cref="Fighter.PickUpGate"/>). Allocates nothing. The default is 0 (a view with no lanes).
    /// </summary>
    uint PickUpUnanswered => 0;

    /// <summary>
    /// M6 14 (the fight's cast-wait line): the actions this API still has out, by number and kind, in one line for a log: each one sent and unanswered with the seconds since its send, each lane held after an outcome, and each one
    /// still waiting its turn (movement intents left out) with the seconds it has waited; "nothing" when there is none. A caller whose own action gets no answer writes it so the log says what it waits behind
    /// (a Use and a Cast are never out together: ACE's UseDone names no request). Allocates: for a log line, not for every frame. The default is <see cref="BusyReason"/>'s text.
    /// </summary>
    string PendingText => BusyReason ?? "nothing";

    /// <summary>Outstanding work by action kind, for incident diagnostics.</summary>
    IReadOnlyList<PendingActions> PendingByKind() => [];

    /// <summary>
    /// M6 14 recall unblock (live 2026-11-14 17:27:27 to 17:27:39 UTC: the fight stopped its Harm Other try when the trip home was asked, but the cast stayed queued behind a held Use lane, went out 12 s later and was the busy
    /// reason the recall failed on): withdraws an action its caller no longer wants while it still waits its turn. It completes <see cref="ActionOutcomeKind.Cancelled"/> with <paramref name="why"/>, nothing sent. True when it was
    /// withdrawn; false when it was already sent (an action on the wire cannot be unsent: its answer still comes), already complete, or not this API's. The default withdraws nothing.
    /// </summary>
    /// <param name="handle">The handle the call returned.</param>
    /// <param name="why">Why, for the outcome and the log.</param>
    bool Withdraw(ActionHandle handle, string why) => false;

    // ---- M4 3.2 h1: the shortcut bar's actions (appended) ----

    /// <summary>
    /// Puts an item the player holds on the shortcut bar (GameAction 0x019C {slot, item, spell 0}; retail <c>gmToolbarUI::AddShortcut</c>, 11.6096 0x004BE630, through <c>CreateShortcutToItem</c> 0x004BE750; ACE <c>Player.HandleActionAddShortcut</c>).
    /// ACE answers nothing and keeps the list for the next login, so the action completes as <see cref="ActionOutcomeKind.Sent"/> when it is sent and <see cref="SelfState.Shortcuts"/> changes at once. Retail's rules: an item already on the bar
    /// moves (RemoveShortcut for its old slot is sent first); a slot that is occupied is cleared first and its occupant goes to the first empty slot to the right (<c>GetFirstEmptyShortcutToTheRightOf</c> 0x004BE1F0; with none free it leaves the bar, and a
    /// RemoveShortcut for the slot is the only send); the item already in that slot is left alone (nothing is sent). Lane Immediate, no limit.
    /// <para>Refused at once for item 0, a slot outside 0 to 17 other than <see cref="ShortcutBar.AutoSlot"/> (the first empty slot; refused when there is none: "There are no free shortcut slots"), and an item the player does not hold or a pyreal stack
    /// (<c>gmToolbarUI::IsShortcutEligible</c> 0x004BDE60 and <c>ACCWeenieObject::IsCoinstack</c> 0x004BDEE0; the rest of eligibility is unread: <c>TODO(m4-shortcut-eligible-flags)</c>), and offline.</para>
    /// </summary>
    /// <param name="slot">The slot, 0 to 17 (<see cref="ShortcutBar.AutoSlot"/> for the first empty one).</param>
    /// <param name="item">The item's guid.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle AddShortcut(int slot, uint item, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Empties a shortcut slot (GameAction 0x019D {slot}; retail <c>gmToolbarUI::RemoveShortcut</c>, 0x004BE0E0 and <c>RemoveShortcutInSlotNum</c> 0x004BE180). ACE answers nothing, so the action completes as <see cref="ActionOutcomeKind.Sent"/> when it
    /// is sent and <see cref="SelfState.Shortcuts"/> changes at once. A slot that is already empty is refused (nothing to remove; no send). Refused at once for a slot outside 0 to 17, and offline. Lane Immediate, no limit.
    /// </summary>
    /// <param name="slot">The slot, 0 to 17.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle RemoveShortcut(int slot, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Uses the item on a shortcut slot (<c>gmToolbarUI::UseShortcut</c>, 11.6096 0x004BDFE0, which uses the slot's object as a click on it does). It routes to the action that does the job and returns that action's handle, so the caller sees its outcome:
    /// a healing kit is <see cref="UseWithTarget"/> on the player, a potion or food is <see cref="Drink"/>, anything else is <see cref="Use"/> (a wieldable item: whatever Use does today). The client has no WeenieType, so the kit and the potion are told by
    /// their weenie class and name (<c>ShortcutRouting</c>, <c>TODO(m4-shortcut-classify)</c>). An empty slot, a slot out of range and an object the player does not hold are refused at once; so is a spell-only row (a spell and no object),
    /// retail-exact: retail's toolbar reads only a row's object (<c>gmToolbarUI::UseShortcut</c> 0x004BDFE0; <c>UpdateFromPlayerDesc</c> 0x004C04A0 adds no cell for such a row, and ACE never sends one; retail gap S09).
    /// The handle of a refusal has kind <see cref="ActionKind.UseShortcut"/>.
    /// </summary>
    /// <param name="slot">The slot, 0 to 17.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle UseShortcut(int slot, ActionSource source = ActionSource.Host);
    /// <summary>
    /// Asks the server to appraise an object (GameAction 0x00C8 Identify; M4 3.2 s2), the item list's examine and the paperdoll's figure click. ACE has no range or busy check: it finds the object in the pack, worn,
    /// on the landblock, in the open container or vendor stock, and answers with one GameEvent 0x00C9 1 to 10 ms later (capture.md C3), so the Query lane (rate-limited, no hold) carries it. Completes
    /// <see cref="ActionOutcomeKind.Confirmed"/> on the next 0x00C9 for the guid, whatever it says: <see cref="IdentifyHandle.Result"/> reads <see cref="IdentifyResultKind.Appraised"/>, <see cref="IdentifyResultKind.Failed"/>
    /// (a creature's failed roll: the detail says "the roll failed", the tables are kept, the profiles are withheld) or <see cref="IdentifyResultKind.NotFound"/> (flags 0, success 0), and
    /// <see cref="IGameSessionView.TryGetAppraisal"/> holds the answer. A repeat within 5 s of a failed answer on the same guid is answered failed by ACE with no roll (<see cref="IdentifyResult.Cooldown"/>); a repeat on the
    /// current successful target is answered again with no roll. Two Identifies of one guid leave one after the other, so each takes its own answer. 5 s timeout. Refused at once for guid 0 (ACE clears its target and answers
    /// nothing, spec 5.6) and offline.
    /// </summary>
    /// <param name="guid">The object's guid.</param>
    /// <param name="source">Who is asking.</param>
    IdentifyHandle Identify(uint guid, ActionSource source = ActionSource.Host);

    /// <summary>
    /// Opens a vendor (M4 3.2 s1): GameAction 0x0036 Use on the vendor, as <see cref="Use"/> (lane Use; one vendor action at a time). ACE turns the player to the vendor, answers UseDone 0 about 0.8 s later and sends the stock
    /// (GameEvent 0x0062) 0.65 to 1.04 s after that (capture.md C1, C2), so it is <see cref="ActionOutcomeKind.Confirmed"/> on the 0062 for <paramref name="vendor"/> (<see cref="IGameSessionView.Vendor"/> then holds it), not on the UseDone.
    /// A UseDone with a code is a <see cref="ActionOutcomeKind.ServerError"/>; a UseDone 0 with no 0062 for the vendor within <c>ActionPolicy.OpenVendorMarginSeconds</c> is <see cref="ActionOutcomeKind.Refused"/>
    /// "vendor did not open" (a closed shop, or a walk that failed: both a bare UseDone 0). 20 s. The player must be within the vendor's use radius: this does not walk through a door (<c>TODO(m4-vendor-approach)</c>).
    /// The default body throws: a view that keeps no vendor (a test fake) does not implement it.
    /// </summary>
    /// <param name="vendor">The vendor's object id.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle OpenVendor(uint vendor, ActionSource source = ActionSource.Host) => throw new NotSupportedException("IActionApi.OpenVendor is not implemented by this view (M4 3.2 s1)");

    /// <summary>
    /// Buys from a vendor (M4 3.2 s1): GameAction 0x005F {vendor, count, count x {i32 amount, u32 item}}, the items named by the guids of <see cref="VendorStock.Entries"/>. Lane Use (one vendor action at a time). Complete at ACE's UseDone:
    /// <see cref="ActionOutcomeKind.Confirmed"/> iff no GameEvent 0x00A0 arrived since the send, then the pyreals paid (CoinValue before minus after) are compared with <see cref="VendorStock.PriceToBuy(uint, uint)"/> over the open stock and the F745 of each
    /// item the server announced is awaited for 5 s; a mismatch or a missing object is a WARN in the outcome's detail and in <see cref="VendorTradeHandle.Result"/>, never a failure. A 00A0 is a <see cref="ActionOutcomeKind.ServerError"/> with code 0 and
    /// the reason (the last 02EB, 028B or F7E0 line; none for too few pyreals: the detail then names the shortfall); a UseDone with a code (0x001D busy, 0x0038 no vendor, 0x0506 trading) is a ServerError with it. 10 s. ACE rejects the whole buy for
    /// an invalid amount and skips an unknown guid silently. Refused at once for no vendor, no item, a guid of 0 or an amount of 0.
    /// The default body throws: a view that keeps no vendor does not implement it.
    /// </summary>
    /// <param name="vendor">The vendor's object id.</param>
    /// <param name="items">What to buy: the stock guid and how many.</param>
    /// <param name="source">Who is asking.</param>
    VendorTradeHandle Buy(uint vendor, IReadOnlyList<(uint item, uint amount)> items, ActionSource source = ActionSource.Host) => throw new NotSupportedException("IActionApi.Buy is not implemented by this view (M4 3.2 s1)");

    /// <summary>
    /// Sells to a vendor (M4 3.2 s1): GameAction 0x0060, the same layout as <see cref="Buy"/> with the player's items; the amount sent is each item's whole stack, because ACE sells and pays the whole stack whatever the amount says
    /// (an item the model does not hold is sent with 1). Lane Use. Complete at the UseDone, as <see cref="Buy"/>: Confirmed iff no 00A0 since the send, the payout (CoinValue after minus before) compared with the sum of
    /// <see cref="VendorStock.PayoutFor(WorldObject)"/> over the items the vendor's mask takes. An item ACE will not take is dropped with a 02EB line ("The X is unsellable.") and the sale goes on; a sale of nothing is the 00A0 (ServerError, code 0,
    /// the reason). Refused at once for no vendor, no item or a guid of 0. The default body throws: a view that keeps no vendor does not implement it.
    /// </summary>
    /// <param name="vendor">The vendor's object id.</param>
    /// <param name="items">The player's items to sell.</param>
    /// <param name="source">Who is asking.</param>
    VendorTradeHandle Sell(uint vendor, IReadOnlyList<uint> items, ActionSource source = ActionSource.Host) => throw new NotSupportedException("IActionApi.Sell is not implemented by this view (M4 3.2 s1)");

    // ---- M5 6 w2: the first retail tranche (DoD 11). Each has a throwing default: a view that cannot send it does not implement it. ----

    /// <summary>
    /// Answers the server's open question (<see cref="GameState.PendingConfirmation"/>; GameAction 0x0275 {type, context, accepted}, retail <c>CM_Character::Event_ConfirmationResponse</c>,
    /// 11.6096 0x006A2030). ACE sends nothing back for an answer, so it completes as <see cref="ActionOutcomeKind.Sent"/>, and the question closes locally at once
    /// (<see cref="ConfirmationClosed"/>, <see cref="ConfirmationCloseReason.Answered"/>). Refused at once outside the world, and when no question of that type and context is open. Lane Immediate.
    /// </summary>
    /// <param name="type">The question's type word (<see cref="PendingConfirmation.Type"/>).</param>
    /// <param name="context">The question's context word (<see cref="PendingConfirmation.Context"/>).</param>
    /// <param name="accepted">Yes or no.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle RespondToConfirmation(uint type, uint context, bool accepted, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.RespondToConfirmation is not implemented by this view (M5 6)");

    /// <summary>
    /// Sets both character option words (D32; GameAction 0x01A1, retail <c>CM_Character::Event_CharacterOptionsEvent</c>, 11.6096 0x006A1EE0): the block goes out built from the read model
    /// (the filters, the shortcut bar, the favourite bars, the desired components), and once it is sent the reducer applies the words as the server's
    /// (<see cref="PlayerQualities.CharacterOptions1"/>, <see cref="PlayerQualities.CharacterOptions2"/>; a <see cref="SetSessionOption"/> override the words hold is dropped, one set after the
    /// block was asked for stays on top) and publishes
    /// <see cref="QualitiesChanged"/> (<see cref="QualityChange.Options"/>). ACE stores the words and answers nothing; the next PlayerDescription returns them. Completes as
    /// <see cref="ActionOutcomeKind.Sent"/>. Refused at once outside the world and before the description arrived. Lane Immediate.
    /// </summary>
    /// <param name="options1">The first word (retail's <c>PlayerModule::options_</c>).</param>
    /// <param name="options2">The second word.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle SetCharacterOptions(uint options1, uint options2, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.SetCharacterOptions is not implemented by this view (M5 6)");

    /// <summary>
    /// Sets one character option (GameAction 0x0005 SetSingleCharacterOption, retail's <c>CM_Character::Event_PlayerOptionChangedEvent</c>, 11.6096 0x006A2330, which retail sends at once for
    /// an auto-save option, <c>CPlayerModule::IsAutoSaveOption</c> 0x0059B600). ACE's <c>GameActionSetSingleCharacterOption</c> stores the bit and runs its side effects (the look for ShowHelm
    /// and ShowCloak, the chat rooms for the Hear options, appear offline) and answers nothing. Once sent, the reducer applies the bit to the server's word (the session-local overrides stay on
    /// top) and publishes <see cref="QualitiesChanged"/> (<see cref="QualityChange.Options"/>). Completes as <see cref="ActionOutcomeKind.Sent"/>. Refused at once outside the world, before the description
    /// arrived, and for an id that is not a retail <c>PlayerOption</c>. Lane Immediate.
    /// </summary>
    /// <param name="option">Retail's <c>PlayerOption</c> id (ACE's <c>CharacterOption</c>).</param>
    /// <param name="value">On or off.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle SetCharacterOption(uint option, bool value, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.SetCharacterOption is not implemented by this view");

    /// <summary>
    /// <c>/lifestone</c>: GameAction 0x0063 TeleToLifestone (retail <c>CM_Character::Event_TeleToLifestone</c>, 11.6096 0x006A29B0). ACE plays the recall motion and then teleports the
    /// player to the sanctuary (<c>Player_Location.cs:132-195</c>, @95ef426d): <see cref="ActionOutcomeKind.Confirmed"/> on the teleport; a refusal (WeenieError YoureTooBusy,
    /// YouHaveBeenInPKBattleTooRecently, ExitTrainingAcademyToUseCommand or YouHaveMovedTooFar, or the line "Your spirit has not been attuned to a sanctuary location.") is a
    /// <see cref="ActionOutcomeKind.ServerError"/> naming it; 38 s (ACE's delay is the motion's length, not read here: <c>TODO(m5-6-recall-anim-length)</c>). Never retried. Lane Magic.
    /// </summary>
    /// <param name="source">Who is asking.</param>
    ActionHandle RecallLifestone(ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.RecallLifestone is not implemented by this view (M5 6)");

    /// <summary>
    /// The guardian window's Buy button (M6 villa): GameAction 0x021C BuyHouse {guardian, the stacks placed in the purchase pane}. ACE checks them against the
    /// price and takes what it needs (<c>Player_House.HandleActionBuyHouse</c>, @95ef426d): <see cref="ActionOutcomeKind.Confirmed"/> on "Congratulations!  You now own this
    /// dwelling."; a refusal it says (already own, level, rank, the 30-day and 15-day rules) is a <see cref="ActionOutcomeKind.ServerError"/>; a silent refusal (items short of
    /// the price, no guardian on the landblock) times out after 10 s, named. Refused at once for an empty pane or an item not in the inventory. Never retried. Lane Use.
    /// Call it from the window (<c>GuardianWindowModel.PressBuy</c>), never with items a player could not have placed.
    /// </summary>
    /// <param name="guardian">The guardian's guid.</param>
    /// <param name="items">The stacks in the purchase pane.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle BuyHouse(uint guardian, IReadOnlyList<uint> items, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.BuyHouse is not implemented by this view (M6 villa)");

    /// <summary>
    /// The guardian window's Pay button (M6 villa): GameAction 0x0221 RentHouse {guardian, the stacks placed in the rent pane}
    /// (<c>Player_House.HandleActionRentHouse</c>): <see cref="ActionOutcomeKind.Confirmed"/> on "Maintenance paid." or "Maintenance partially paid." (the detail says
    /// "partially paid"); "already been paid" and the several-houses line are a <see cref="ActionOutcomeKind.ServerError"/>; 10 s. Never retried. Lane Use.
    /// </summary>
    /// <param name="guardian">The guardian's guid.</param>
    /// <param name="items">The stacks in the rent pane.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle PayRent(uint guardian, IReadOnlyList<uint> items, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.PayRent is not implemented by this view (M6 villa)");

    /// <summary>
    /// Opens the salvage window for a salvage tool the player holds: local, nothing sent, as retail's <c>CPlayerSystem::UsingItem</c>
    /// (11.6096 0x00563D10) case 6 sends only a UI notice. Publishes <see cref="SalvagePanelOpened"/> and completes <see cref="ActionOutcomeKind.Local"/>;
    /// refused for an object the player does not hold or that is not a salvage tool. <see cref="Use"/> of a held salvage tool does the same. No 0.2 s repeat guard is kept here: that guard is
    /// <c>ItemHolder::UseObject</c>'s (11.6096 0x005898B0), the UI's use, which a person's use of the tool passes before it comes here. A caller other than <see cref="ActionSource.Ui"/> is refused while an
    /// attack or an inventory request is in flight on its lane; the UI's own ready test came first (docs/retail-ui.md section 23.20).
    /// </summary>
    /// <param name="tool">The salvage tool (the Ust).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle OpenSalvagePanel(uint tool, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.OpenSalvagePanel is not implemented by this view");

    /// <summary>
    /// The salvage window's Salvage button: GameAction 0x027D CreateTinkeringTool {tool, the listed items}
    /// (<c>Player_Crafting.HandleSalvaging</c>): <see cref="ActionOutcomeKind.Confirmed"/> on the first GameEvent 0x02B4; WeenieError NotASalvageTool (0x052A) or
    /// YouDoNotOwnThatSalvageTool (0x04BD) is a <see cref="ActionOutcomeKind.ServerError"/>; nothing salvaged times out after 5 s, named. Refused at once for tool 0
    /// or an empty list (retail sends nothing). Never retried. Lane Inventory.
    /// </summary>
    /// <param name="tool">The salvage tool the window opened with.</param>
    /// <param name="items">The listed items, in the order retail sends them (the last listed first).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle Salvage(uint tool, IReadOnlyList<uint> items, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.Salvage is not implemented by this view");

    /// <summary>
    /// Sets an object's client-side trade state (retail <c>ACCWeenieObject::SetTradeState</c>, 11.6096 0x0058CF70): 1 while the salvage window
    /// (or a secure trade) lists it, 0 to clear. Local, nothing sent; completes <see cref="ActionOutcomeKind.Local"/>. While it is set, <see cref="Drop"/>, <see cref="Give"/>,
    /// <see cref="MoveToPack"/>, <see cref="MergeStack"/>, <see cref="UseManaStone"/>, <see cref="UseRecipe"/>, <see cref="UseWithTarget"/> and <see cref="UseOnTarget"/> on it and <see cref="Use"/> of it are refused
    /// with retail's line (<see cref="TradeLockText"/>).
    /// </summary>
    /// <param name="item">The object.</param>
    /// <param name="state">The state (0: none, 1: being traded).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle SetTradeState(uint item, int state, ActionSource source = ActionSource.Ui) =>
        throw new NotSupportedException("IActionApi.SetTradeState is not implemented by this view");

    /// <summary>
    /// <c>/house recall</c> (M6 villa): GameAction 0x0262 TeleToHouse (<c>Player_Location.HandleActionTeleToHouse</c>): <see cref="ActionOutcomeKind.Confirmed"/> on the teleport to
    /// the house's guardian; a refusal (WeenieError YouMustOwnHouseToUseCommand, YoureTooBusy, YouHaveMovedTooFar, ...) is a <see cref="ActionOutcomeKind.ServerError"/>
    /// naming it; 38 s. Never retried. Lane Magic.
    /// </summary>
    /// <param name="source">Who is asking.</param>
    ActionHandle RecallHouse(ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.RecallHouse is not implemented by this view (M6 villa)");

    /// <summary>
    /// GameAction 0x021E HouseQuery (M6 villa; retail sends it at sign-in): <see cref="ActionOutcomeKind.Confirmed"/> when HouseData or HouseStatus answers
    /// (<see cref="GameState.HouseStatus"/>, <see cref="GameState.House"/>); 5 s. Lane Query.
    /// </summary>
    /// <param name="source">Who is asking.</param>
    ActionHandle QueryHouse(ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.QueryHouse is not implemented by this view (M6 villa)");

    // Retail-gap S07 (allegiance): the allegiance tab's actions (docs/retail-ui.md section 23.18.1).

    /// <summary>
    /// GameAction 0x001F AllegianceUpdateRequest {u32 on} (retail <c>CM_Allegiance::Event_UpdateRequest</c>, 11.6096 0x006A81C0): the allegiance tab asks at its build and when it shows (on) and when it
    /// hides (off). ACE ignores the word and answers 0x0020 then 0x01C8. <see cref="ActionOutcomeKind.Confirmed"/> when <see cref="GameState.AllegianceRevision"/> rises; 5 s. Lane Query.
    /// </summary>
    /// <param name="on">True when the tab shows.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle RequestAllegianceUpdate(bool on, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.RequestAllegianceUpdate is not implemented by this view (retail-gap S07)");

    /// <summary>
    /// GameAction 0x001D SwearAllegiance {u32 target} (retail <c>CM_Allegiance::Event_SwearAllegiance</c>, 11.6096 0x006A80F0). ACE asks the target; <see cref="ActionOutcomeKind.Confirmed"/> when a
    /// later profile shows the target as the player's patron; every refusal is a chat line or nothing, so it ends as a timeout after 40 s. Lane Use. Never sent by automation.
    /// </summary>
    /// <param name="target">The player to swear to.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle SwearAllegiance(uint target, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.SwearAllegiance is not implemented by this view (retail-gap S07)");

    /// <summary>
    /// GameAction 0x001E BreakAllegiance {u32 target} (retail <c>CM_Allegiance::Event_BreakAllegiance</c>, 11.6096 0x006A78E0): the patron (Break) or a vassal (Kick).
    /// <see cref="ActionOutcomeKind.Confirmed"/> when a later profile no longer links the target to the player; 10 s. Lane Use. Never sent by automation.
    /// </summary>
    /// <param name="target">The patron or the vassal.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle BreakAllegiance(uint target, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.BreakAllegiance is not implemented by this view (retail-gap S07)");

    /// <summary>
    /// GameAction 0x01E9 PingRequest (no payload), retail <c>CM_Character::Event_RequestPing</c> (11.6096 0x006A27C0), the link status page's: ACE answers GameEvent 0x01EA at once
    /// (<see cref="PingReturned"/>). <see cref="ActionOutcomeKind.Sent"/> when sent. Lane Immediate.
    /// </summary>
    /// <param name="source">Who is asking.</param>
    ActionHandle RequestPing(ActionSource source = ActionSource.Client) =>
        throw new NotSupportedException("IActionApi.RequestPing is not implemented by this view");

    /// <summary>
    /// GameAction 0x0140 AbuseLogRequest {name, status 1, complaint}, retail <c>CM_Character::Event_AbuseLogRequest</c> (11.6096 0x006A3850), the abuse page's Continue. ACE has
    /// no handler for it and answers nothing: <see cref="ActionOutcomeKind.Sent"/> when sent. Refused for an empty name or complaint and for a name that is not ASCII. Lane Immediate.
    /// </summary>
    /// <param name="name">The character reported.</param>
    /// <param name="complaint">The complaint.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle ReportAbuse(string name, string complaint, ActionSource source = ActionSource.Ui) =>
        throw new NotSupportedException("IActionApi.ReportAbuse is not implemented by this view");

    /// <summary>
    /// Abandons a contract the player holds (quest page e1; the Contracts tab's Abandon button): GameAction 0x0316 AbandonContract {u32 contract id}, retail <c>CM_Social::Event_AbandonContract</c>
    /// (11.6096 0x006A6450). ACE erases it and answers GameEvent 0x0315 with the delete word (<c>ContractManager.Erase</c>, @95ef426d <c>WorldObjects/Managers/ContractManager.cs</c> 191-207), so it is
    /// <see cref="ActionOutcomeKind.Confirmed"/> when <see cref="GameState.Contracts"/> no longer holds it; 5 s. Refused at once outside the world, for id 0 and for a contract the table does not hold
    /// (ACE would answer nothing). Lane Query.
    /// </summary>
    /// <param name="contractId">The contract id (<see cref="ContractTracker.ContractId"/>).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle AbandonContract(uint contractId, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.AbandonContract is not implemented by this view (quest page e1)");

    // Retail-gap S08: the social page's fellowship and friends tabs (docs/retail-ui.md sections 23.18.2 and 23.18.3).

    /// <summary>Creates a fellowship led by the player (the fellowship tab's Create): GameAction 0x00A2 FellowshipCreate {name, share XP}, retail <c>CM_Fellowship::Event_Create</c> (11.6096 0x006A7700). Confirmed when a fellowship the player leads arrives; 5 s. Refused outside the world and for an empty name. Lane Immediate (retail-gap S08).</summary>
    ActionHandle CreateFellowship(string name, bool shareXp, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.CreateFellowship is not implemented by this view (retail-gap S08)");

    /// <summary>Quits (or, for the leader, disbands) the fellowship: GameAction 0x00A3 FellowshipQuit {disband} (<c>Event_Quit</c>, 11.6096 0x006A7140). Confirmed when the player is in no fellowship; 5 s. Refused outside the world and with no fellowship. Lane Immediate (retail-gap S08).</summary>
    ActionHandle QuitFellowship(bool disband, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.QuitFellowship is not implemented by this view (retail-gap S08)");

    /// <summary>Dismisses a fellow (leader only at the server): GameAction 0x00A4 FellowshipDismiss {guid} (<c>Event_Dismiss</c>, 11.6096 0x006A7070). Confirmed when the member left; 5 s. Lane Immediate (retail-gap S08).</summary>
    ActionHandle DismissFellow(uint guid, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.DismissFellow is not implemented by this view (retail-gap S08)");

    /// <summary>Invites a player into the fellowship: GameAction 0x00A5 FellowshipRecruit {guid} (<c>Event_Recruit</c>, 11.6096 0x006A7210). Sent: the answer is the other player's. Lane Immediate (retail-gap S08).</summary>
    ActionHandle RecruitFellow(uint guid, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.RecruitFellow is not implemented by this view (retail-gap S08)");

    /// <summary>Tells the server the fellowship tab shows or hides: GameAction 0x00A6 FellowshipUpdateRequest {panel open} (<c>Event_UpdateRequest</c>, 11.6096 0x006A72E0; ACE answers a FullUpdate when open and in a fellowship and sends vitals only to fellows with it on). Sent. Lane Immediate (retail-gap S08).</summary>
    ActionHandle FellowshipUpdateRequest(bool panelOpen, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.FellowshipUpdateRequest is not implemented by this view (retail-gap S08)");

    /// <summary>Hands the leadership to a fellow: GameAction 0x0290 FellowshipAssignNewLeader {guid} (<c>Event_AssignNewLeader</c>, 11.6096 0x006A6ED0). Confirmed when the leader is the guid; 5 s. Lane Immediate (retail-gap S08).</summary>
    ActionHandle AssignFellowshipLeader(uint guid, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.AssignFellowshipLeader is not implemented by this view (retail-gap S08)");

    /// <summary>Opens or closes the fellowship: GameAction 0x0291 FellowshipChangeOpenness {open} (<c>Event_ChangeFellowOpeness</c>, 11.6096 0x006A6FA0). Confirmed when the fellowship's Open equals it; 5 s (a locked fellowship is refused by ACE: timed out). Lane Immediate (retail-gap S08).</summary>
    ActionHandle SetFellowshipOpenness(bool open, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.SetFellowshipOpenness is not implemented by this view (retail-gap S08)");

    /// <summary>Adds a friend by name: GameAction 0x0018 AddFriend {name} (<c>CM_Social::Event_AddFriend</c>, 11.6096 0x006A6B70). Confirmed when a friend of that name (ignoring case) is listed after the send; 5 s (ACE refuses with a chat line: timed out). Refused for an empty name. Lane Immediate (retail-gap S08).</summary>
    ActionHandle AddFriend(string name, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.AddFriend is not implemented by this view (retail-gap S08)");

    /// <summary>Removes a friend: GameAction 0x0017 RemoveFriend {id} (<c>CM_Social::Event_RemoveFriend</c>, 11.6096 0x006A65B0). Confirmed when the id left the list; 5 s. Lane Immediate (retail-gap S08).</summary>
    ActionHandle RemoveFriend(uint friendId, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.RemoveFriend is not implemented by this view (retail-gap S08)");

    /// <summary>Clears the friends list (<c>/friends remove -all</c>): GameAction 0x0025 RemoveAllFriends (<c>CM_Social::Event_ClearFriends</c>, 11.6096 0x006A6520). ACE answers nothing; the list is cleared locally at the send. Sent. Lane Immediate (retail-gap S08).</summary>
    ActionHandle RemoveAllFriends(ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.RemoveAllFriends is not implemented by this view (retail-gap S08)");

    /// <summary>
    /// Makes a held title the display title (retail-gap S15; the character titles tab's button): GameAction 0x002C SetDisplayCharacterTitle {u32 title}, retail
    /// <c>CM_Social::Event_SetDisplayCharacterTitle</c> (11.6096 0x006A6680). ACE answers GameEvent 0x002B (title, 1) (<c>Player.HandleActionSetTitle</c>, <c>AddTitle</c>,
    /// @95ef426d <c>WorldObjects/Player_Character.cs</c> 326-370), so it is <see cref="ActionOutcomeKind.Confirmed"/> when <see cref="GameState.Titles"/> shows it as the display title; 5 s.
    /// Refused at once outside the world, for title 0, before the title table arrived, for a title the table does not hold (ACE would GRANT it: cheat-free, never sent) and for the
    /// display title already (retail's button is ghosted; ACE answers nothing). Lane Query.
    /// </summary>
    /// <param name="titleId">The title id (one of <see cref="CharacterTitleTable.Titles"/>).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle SetDisplayTitle(uint titleId, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.SetDisplayTitle is not implemented by this view (retail-gap S15)");

    // The books page's requests (docs/retail-ui.md section 23.19). Each is lane Immediate with a 5 s answer time (a Lifestone policy), confirmed by the
    // matching answer in GameState.Books; ACE answers nothing for a book outside the pack and the last-used hook (Player_Book.cs), which ends as TimedOut.

    /// <summary>
    /// GameAction 0x00AA BookData {u32 book}: the whole book again (retail <c>CM_Writing::Event_BookData</c>, 11.6096 0x006AA260, sent only by the books page's add-page answer). ACE
    /// <c>Player.ReadBook</c> answers a BookDataResponse. Refused at once outside the world and for book 0.
    /// </summary>
    /// <param name="book">The book's guid.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle ReadBook(uint book, ActionSource source = ActionSource.Ui) =>
        throw new NotSupportedException("IActionApi.ReadBook is not implemented by this view (the books page)");

    /// <summary>
    /// GameAction 0x00AE BookPageData {u32 book, i32 page}: one page's text (retail <c>CM_Writing::Event_BookPageData</c>, 11.6096 0x006AA440). ACE <c>Player.ReadBookPage</c> answers a
    /// BookPageDataResponse when the page exists. Refused at once outside the world, for book 0 and for a page below 0.
    /// </summary>
    /// <param name="book">The book's guid.</param>
    /// <param name="page">The page (0-based).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle ReadBookPage(uint book, int page, ActionSource source = ActionSource.Ui) =>
        throw new NotSupportedException("IActionApi.ReadBookPage is not implemented by this view (the books page)");

    /// <summary>
    /// GameAction 0x00AC BookAddPage {u32 book}: a new page by the player at the end (retail <c>CM_Writing::Event_BookAddPage</c>, 11.6096 0x006AA190). ACE <c>Book.AddPage</c> answers
    /// BookAddPageResponse, or nothing for a full book. Refused at once outside the world and for book 0.
    /// </summary>
    /// <param name="book">The book's guid.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle AddBookPage(uint book, ActionSource source = ActionSource.Ui) =>
        throw new NotSupportedException("IActionApi.AddBookPage is not implemented by this view (the books page)");

    /// <summary>
    /// GameAction 0x00AB BookModifyPage {u32 book, i32 page, String16L text}: a page's text written (retail <c>CM_Writing::Event_BookModifyPage</c>, 11.6096 0x006AA6E0). ACE
    /// <c>Book.ModifyPage</c> writes it for the page's author or an ignore-author page and answers true always. Refused at once outside the world, for book 0 and a page below 0; a text
    /// Windows-1252 cannot write or a String16L cannot hold is refused when it would be sent (the writer's ArgumentException), and nothing goes.
    /// </summary>
    /// <param name="book">The book's guid.</param>
    /// <param name="page">The page (0-based).</param>
    /// <param name="text">The page's text.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle ModifyBookPage(uint book, int page, string text, ActionSource source = ActionSource.Ui) =>
        throw new NotSupportedException("IActionApi.ModifyBookPage is not implemented by this view (the books page)");

    /// <summary>
    /// GameAction 0x00AD BookDeletePage {u32 book, i32 page} (retail <c>CM_Writing::Event_BookDeletePage</c>, 11.6096 0x006AA330). ACE <c>Book.DeletePage</c> removes it for its author or
    /// an ignore-author page and answers BookDeletePageResponse with the success (false is a <see cref="ActionOutcomeKind.ServerError"/>). Refused at once outside the world, for book 0
    /// and a page below 0.
    /// </summary>
    /// <param name="book">The book's guid.</param>
    /// <param name="page">The page (0-based).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle DeleteBookPage(uint book, int page, ActionSource source = ActionSource.Ui) =>
        throw new NotSupportedException("IActionApi.DeleteBookPage is not implemented by this view (the books page)");

    // Secure trade (ACE WorldObjects/Player_Trade.cs; retail CM_Trade and ClientTradeSystem).

    /// <summary>
    /// Asks <paramref name="partner"/> for a trade: GameAction 0x01F6 OpenTradeNegotiations (retail <c>ClientTradeSystem::AttemptToOpenTradeNegotiations</c>,
    /// 11.6096 0x0056EC90). Refused before sending when not in the world, for the player or 0, and out of peace mode ("You need to be in peace mode to trade.").
    /// <see cref="ActionOutcomeKind.Confirmed"/> on the RegisterTrade naming the partner; <see cref="ActionOutcomeKind.ServerError"/> on ACE's WeenieError
    /// 0x044C (the partner ignores trade requests), 0x044E (could not reach the partner), 0x044F (either is already trading) or 0x0455 (not in peace);
    /// timed out after 30 s (ACE answers nothing when the partner is no online player). Lane Use.
    /// </summary>
    ActionHandle OpenTrade(uint partner, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.OpenTrade is not implemented by this view (the secure trade)");

    /// <summary>
    /// Offers <paramref name="item"/>: GameAction 0x01F8 AddToTrade (retail <c>ClientTradeSystem::AddItemToSelfTradeList</c> 0x0056E780; the UI always sends
    /// slot 0). Refused with no open trade, for an item the player does not hold ("You can only trade items you are carrying") and one already listed.
    /// Confirmed on its AddToTrade echo; <see cref="ActionOutcomeKind.ServerError"/> on a TradeFailure for it (the code is ACE's WeenieError); 5 s. Lane Query.
    /// </summary>
    ActionHandle AddToTrade(uint item, uint slot = 0, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.AddToTrade is not implemented by this view (the secure trade)");

    /// <summary>
    /// Accepts the offer: GameAction 0x01FA AcceptTrade with the trade packed from <see cref="GameState.Trade"/> (retail <c>ClientTradeSystem::AcceptTrade</c>
    /// 0x0056E7A0). Refused with no open trade or both lists empty (retail's ghosted button). Confirmed when the player's AcceptTrade arrives; 5 s. Lane Query.
    /// </summary>
    ActionHandle AcceptTrade(ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.AcceptTrade is not implemented by this view (the secure trade)");

    /// <summary>Withdraws the player's acceptance: GameAction 0x01FB DeclineTrade (<c>ClientTradeSystem::DeclineTrade</c> 0x0056E7C0). Confirmed on the player's DeclineTrade; 5 s. Lane Query.</summary>
    ActionHandle DeclineTrade(ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.DeclineTrade is not implemented by this view (the secure trade)");

    /// <summary>Empties both lists (the window's Clear All): GameAction 0x0204 ResetTrade. Confirmed on the player's ResetTrade; 5 s (ACE answers nothing when the partner is not online). Lane Query.</summary>
    ActionHandle ResetTrade(ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.ResetTrade is not implemented by this view (the secure trade)");

    /// <summary>Ends the trade (the window's close): GameAction 0x01F7 CloseTradeNegotiations. Confirmed on the CloseTrade; 5 s (ACE answers nothing when the partner is not online). Lane Query.</summary>
    ActionHandle CloseTrade(ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.CloseTrade is not implemented by this view (the secure trade)");

    /// <summary>
    /// The barber window's Apply: GameAction 0x0311 FinishBarber with <paramref name="appearance"/>'s sixteen words, retail <c>CM_Character::Event_FinishBarber</c> (11.6096 0x006A2CE0).
    /// ACE applies a valid request and broadcasts F625 ObjDescEvent, so it is <see cref="ActionOutcomeKind.Confirmed"/> when a later F625 gives the player a model with the
    /// requested hair palette and head object (an unrelated F625 does not confirm); it drops an invalid one silently (<c>Player_Character.cs</c> 487-492), which times out
    /// after 5 s. Refused at once outside the world, before a StartBarber this world entry, and once a FinishBarber went out for that start
    /// (<see cref="BarberStart.Finished"/>: ACE closes the barber at every FinishBarber it reads). Lane Query.
    /// </summary>
    /// <param name="appearance">The words the window composed.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle FinishBarber(in BarberIds appearance, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.FinishBarber is not implemented by this view (the barber window)");

    /// <summary>
    /// Joins a chess game at <paramref name="board"/> (the mini-game page's <c>TryToJoinGame</c>): GameAction 0x0269 ChessJoin {board, -1}, retail <c>CM_Game::Event_Join</c> (11.6096 0x006A9950).
    /// <see cref="ActionOutcomeKind.Confirmed"/> when JoinGameResponse names a team, <see cref="ActionOutcomeKind.ServerError"/> -1 when it says -1 (both sides taken); 30 s, the walk to the board
    /// included (ACE answers nothing when the board is not on the player's landblock: named at the timeout). Refused at once outside the world and for board 0. Lane Query.
    /// </summary>
    /// <param name="board">The game board's guid.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle ChessJoin(uint board, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.ChessJoin is not implemented by this view (chess)");

    /// <summary>
    /// Moves a chess piece from (<paramref name="x0"/>, <paramref name="y0"/>) to (<paramref name="x1"/>, <paramref name="y1"/>) (file and rank, 0 to 7): GameAction 0x026B ChessMove, retail
    /// <c>CM_Game::Event_Move</c> (0x006A9A60). <see cref="ActionOutcomeKind.Confirmed"/> on a MoveResponse above 0, <see cref="ActionOutcomeKind.ServerError"/> with the code at 0 or below; 20 s (ACE drops
    /// a move out of turn unanswered). Refused at once outside the world and for a square off the board. Lane Query.
    /// </summary>
    /// <param name="x0">The file moved from.</param>
    /// <param name="y0">The rank moved from.</param>
    /// <param name="x1">The file moved to.</param>
    /// <param name="y1">The rank moved to.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle ChessMove(int x0, int y0, int x1, int y1, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.ChessMove is not implemented by this view (chess)");

    /// <summary>Passes a chess move: GameAction 0x026D ChessMovePass (<c>CM_Game::Event_MovePass</c>, 0x006A9BF0); ACE does nothing with it. <see cref="ActionOutcomeKind.Sent"/>. Lane Immediate.</summary>
    /// <param name="source">Who is asking.</param>
    ActionHandle ChessMovePass(ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.ChessMovePass is not implemented by this view (chess)");

    /// <summary>Quits (resigns) the chess game: GameAction 0x026A ChessQuit (<c>CM_Game::Event_Quit</c>, 0x006A9C80); the game's end comes as a GameOver. <see cref="ActionOutcomeKind.Sent"/>. Lane Immediate.</summary>
    /// <param name="source">Who is asking.</param>
    ActionHandle ChessQuit(ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.ChessQuit is not implemented by this view (chess)");

    /// <summary>Offers (<paramref name="on"/>) or withdraws a chess stalemate: GameAction 0x026E ChessStalemate (<c>CM_Game::Event_Stalemate</c>, 0x006A9D10). <see cref="ActionOutcomeKind.Sent"/>. Lane Immediate.</summary>
    /// <param name="on">True to offer, false to withdraw.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle ChessStalemate(bool on, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.ChessStalemate is not implemented by this view (chess)");

    /// <summary>
    /// <c>/friends old</c>: the top-level message 0xF7CD {u32 0, empty String16L} on the control queue (<c>Proto_UI::SendFriendsCommand</c>, 11.6096 0x00547810). ACE's <c>FriendsOldHandler</c> answers the
    /// system line "That command is not used in the emulator.", which <see cref="ActionOutcomeKind.Confirmed"/> it; <see cref="ActionOutcomeKind.Sent"/> after the talk policy's 5 s of
    /// silence. Refused outside the world. Lane Chat.
    /// </summary>
    /// <param name="source">Who is asking.</param>
    ActionHandle FriendsOld(ActionSource source = ActionSource.Ui) =>
        throw new NotSupportedException("IActionApi.FriendsOld is not implemented by this view");

    /// <summary>
    /// <c>/marketplace</c>: GameAction 0x028D TeleToMarketPlace (retail <c>CM_Character::Event_TeleToMarketplace</c>, 11.6096 0x006A2A40). ACE plays the recall motion, waits 14 s and
    /// teleports the player to the marketplace (<c>Player_Location.cs:199-262</c>, @95ef426d): <see cref="ActionOutcomeKind.Confirmed"/> on the teleport; a refusal (as
    /// <see cref="RecallLifestone"/>'s WeenieErrors, plus OlthoiCanOnlyRecallToLifestone) is a <see cref="ActionOutcomeKind.ServerError"/> naming it; 24 s. Never retried. Lane Magic.
    /// </summary>
    /// <param name="source">Who is asking.</param>
    ActionHandle RecallMarketplace(ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.RecallMarketplace is not implemented by this view (M5 6)");

    /// <summary>
    /// <c>/e</c>: GameAction 0x01DF Emote (retail <c>CM_Communication::Event_Emote</c>, 11.6096 0x006A4F40). ACE echoes the emote to the player as GameMessage 0x01E0
    /// (<c>Player.cs:822-831</c>, @95ef426d), which makes it <see cref="ActionOutcomeKind.Confirmed"/>; the gag line is a <see cref="ActionOutcomeKind.ServerError"/>. 5 s. Refused at once for an
    /// empty text. Lane Chat (rate-limited with Talk and Tell).
    /// </summary>
    /// <param name="text">The emote, as typed after <c>/e</c>.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle Emote(string text, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.Emote is not implemented by this view (M5 6)");

    /// <summary>
    /// <c>/afk</c>: away with <paramref name="message"/> sends GameAction 0x0010 SetAfkMessage then 0x000F SetAfkMode 1; away without one, or back, sends 0x000F alone (retail
    /// <c>CM_Communication::Event_SetAFKMessage</c> 11.6096 0x006A5260, <c>Event_SetAFKMode</c> 0x006A4D00). ACE answers every 0x000F with GameMessage 0x02D1 Afk
    /// (<c>Player_Networking.cs:438-443</c>, @95ef426d): <see cref="ActionOutcomeKind.Confirmed"/> when <see cref="PlayerQualities.Afk"/> reads <paramref name="afk"/> after it. 5 s. Lane Chat.
    /// </summary>
    /// <param name="afk">True to go away, false to come back.</param>
    /// <param name="message">The away message, or null for none (ACE then keeps its default line); ignored when coming back.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle SetAfk(bool afk, string? message, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.SetAfk is not implemented by this view (M5 6)");

    /// <summary>
    /// <c>/afk msg</c>: stores the away message and leaves the mode as it is (GameAction 0x0010 SetAfkMessage alone; retail's <c>CM_Communication::Event_SetAFKMessage</c> 11.6096 0x006A5260). ACE
    /// stores it, an empty one as its default line, and answers nothing (<c>HandleActionSetAFKMessage</c>, <c>Player_Networking.cs:447-453</c>, @95ef426d), so the outcome is <see cref="ActionOutcomeKind.Sent"/>. Lane Chat.
    /// </summary>
    /// <param name="message">The away message; empty for ACE's default line.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle SetAfkMessage(string message, ActionSource source = ActionSource.Host) =>
        throw new NotSupportedException("IActionApi.SetAfkMessage is not implemented by this view");

    /// <summary>
    /// Writes (or with an empty <paramref name="inscription"/>, clears) the inscription of <paramref name="item"/>: GameAction 0x00BF SetInscription (retail <c>CM_Writing::Event_SetInscription</c>, 11.6096 0x006AA810, sent by the
    /// examination window's inscription box when it loses the focus, <c>ItemExamineUI::HandleInscriptionLosingFocus</c> 0x004AE9A0; M5 7 D137). ACE answers nothing (<c>Player_Inventory.cs</c> 3634ff
    /// <c>HandleActionSetInscription</c>, @95ef426d: an inscribable item in the player's inventory or equipped, uninscribed or inscribed by this character), so it completes <see cref="ActionOutcomeKind.Sent"/>; the next appraisal shows it.
    /// Refused at once for item 0. Lane Immediate.
    /// </summary>
    /// <param name="item">The item's guid.</param>
    /// <param name="inscription">The text; empty clears the inscription and the scribe.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle SetInscription(uint item, string inscription, ActionSource source = ActionSource.Ui) =>
        throw new NotSupportedException("IActionApi.SetInscription is not implemented by this view (M5 7)");

    /// <summary>
    /// Deletes a spell from the spellbook: GameAction 0x01A8 RemoveSpell (retail <c>CM_Magic::Event_RemoveSpell</c>, 11.6096 0x006A4040, sent when the player answers Yes to the spellbook's delete question,
    /// <c>gmSpellbookUI::DeleteSpellDialogCallback</c> 0x0048BEF0; retail gap S09). ACE (<c>Player_Spells.cs</c> <c>HandleActionMagicRemoveSpellId</c>) removes a known spell and answers GameEvent 0x01A8, which takes it out
    /// of <see cref="SelfState.Spellbook"/>; an unknown spell is logged on the server and answered with nothing. Completes <see cref="ActionOutcomeKind.Sent"/> at the send. Refused at once for spell 0 and outside the world;
    /// a spell the book lacks is not refused (retail sends what its selection names; the page guards it). Lane Immediate.
    /// </summary>
    /// <param name="spellId">The spell id.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle RemoveSpell(uint spellId, ActionSource source = ActionSource.Ui) =>
        throw new NotSupportedException("IActionApi.RemoveSpell is not implemented by this view (retail gap S09)");

    /// <summary>
    /// Sets the spellbook's filter word: GameAction 0x0286 SpellbookFilter (retail <c>CM_Character::Event_SpellbookFilterEvent</c>, 11.6096 0x006A2850, sent by <c>gmSpellbookUI::UpdateFilter</c> 0x0048B8C0; retail
    /// gap S09). <see cref="Spellbook.Filters"/> changes at the send, as retail's player module does; ACE stores the word (<c>HandleSpellbookFilters</c>) and answers nothing, so it completes <see cref="ActionOutcomeKind.Sent"/>.
    /// Refused at once outside the world. Lane Immediate.
    /// </summary>
    /// <param name="filters">The whole word (school bits 1, 2, 4, 8, 0x2000; level bits 0x10 to 0x1000).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle SetSpellbookFilters(uint filters, ActionSource source = ActionSource.Ui) =>
        throw new NotSupportedException("IActionApi.SetSpellbookFilters is not implemented by this view (retail gap S09)");

    /// <summary>
    /// Sets how many of a component the character wants to rebuy: GameAction 0x0224 SetDesiredComponentLevel (retail <c>CM_Character::Event_SetDesiredComponentLevel</c>, 11.6096 0x006A3170, sent by the components page's
    /// buy-rate box, <c>gmSpellComponentUI::ListenToElementMessage</c> 0x0048A700; retail gap S09). <see cref="Spellbook.DesiredComponents"/> changes at the send (<c>PlayerModule::SetDesiredCompLevel</c> 0x005D5A90); ACE
    /// (<c>HandleSetDesiredComponentLevel</c>) keeps the row of a spell component, removes it for 0, and answers nothing, so it completes <see cref="ActionOutcomeKind.Sent"/>. Wcid 0 with
    /// <see cref="Spellbook.ClearDesiredComponentsAmount"/> is retail's clear of the whole list (<c>/fillcomps clear</c>): the book empties at the send (ACE drops wcid 0 as not a spell component, so its stored
    /// list stays). Refused at once for any other wcid 0, an amount outside 0 to <see cref="Spellbook.MaxDesiredComponentLevel"/> (the player module's bounds) and outside the world. Lane Immediate.
    /// </summary>
    /// <param name="wcid">The component's weenie class.</param>
    /// <param name="amount">The amount, 0 to 5000.</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle SetDesiredComponentLevel(uint wcid, int amount, ActionSource source = ActionSource.Ui) =>
        throw new NotSupportedException("IActionApi.SetDesiredComponentLevel is not implemented by this view (retail gap S09)");

    /// <summary>
    /// Tells <paramref name="text"/> to the object <paramref name="target"/> by its id (M6 14): GameAction 0x0032 TalkDirect, the tell a creature that is not a player hears (ACE sends a tell by name,
    /// <see cref="Tell"/>, to online players only). ACE looks the id up on the player's landblock (<c>GameActionTalkDirect.cs:21-50</c>, @95ef426d): a creature there gets the text (an NPC runs its
    /// answer to it) and the teller the line <c>You tell NAME, "TEXT"</c> of chat type OutgoingTell (0x04), which makes it <see cref="ActionOutcomeKind.Confirmed"/>; any other id is answered WeenieError
    /// CharacterNotAvailable (0x052B), a <see cref="ActionOutcomeKind.ServerError"/>. 5 s. Refused at once for target 0 or an empty text. Lane Chat (rate-limited with Talk and Tell). The NPC's answer is
    /// not part of the action: its tells arrive as <see cref="ChatKind.Tell"/> lines from its id.
    /// </summary>
    /// <param name="target">The object's id.</param>
    /// <param name="text">The message (ASCII).</param>
    /// <param name="source">Who is asking.</param>
    ActionHandle TalkDirect(uint target, string text, ActionSource source) =>
        throw new NotSupportedException("IActionApi.TalkDirect is not implemented by this view (M6 14)");

    /// <summary>
    /// S05 chat-commands: sends one allow-listed chat command message (the network layer's <c>CommandActions.Table</c>: the squelch, allegiance, house, consent, permit, PK, age and channel
    /// administration messages the <c>/</c> commands send). Refused at once for an opcode outside the table or fields that do not match its row; completes as <see cref="ActionOutcomeKind.Sent"/> (ACE
    /// answers with chat lines). Called only by the chat commands and the squelch tab.
    /// </summary>
    ActionHandle CommandAction(CommandMessage action, ActionSource source = ActionSource.Ui) =>
        throw new NotSupportedException("IActionApi.CommandAction is not implemented by this view (S05)");

    /// <summary>
    /// S05: a group channel's line, GameAction 0x0147 ChatChannel {channel, text} (fellowship 0x800, vassals 0x1000, patron 0x2000, monarch 0x4000, co-vassals 0x01000000, allegiance broadcast
    /// 0x02000000 and the rest of ACE's <c>Channel</c>). Confirmed by the sender's echo, a ServerError on ACE's WeenieError, Sent after 5 s of silence. Lane Chat.
    /// </summary>
    ActionHandle ChatChannel(uint channel, string text, ActionSource source = ActionSource.Ui) =>
        throw new NotSupportedException("IActionApi.ChatChannel is not implemented by this view (S05)");

    /// <summary>
    /// S05: a line to a TurbineChat room (0xF7DE; General, Trade, LFG, Roleplay, Society, Olthoi and the allegiance's room), with ACE's chat type. Confirmed by the player's own line in the room, a
    /// ServerError on ACE's rejection line, Sent after 5 s of silence. Lane Chat.
    /// </summary>
    ActionHandle TurbineChat(uint room, uint chatType, string text, ActionSource source = ActionSource.Ui) =>
        throw new NotSupportedException("IActionApi.TurbineChat is not implemented by this view (S05)");

    /// <summary>M6 8 L: the check both fights ask before a bolt is paid for, or null on a host with no physics (the wasted-cast count is then the only guard). The default is null.</summary>
    Lifestone.Client.Session.Casting.IShotCheck? Shots => null;

    /// <summary>M6 sprint (docs/session.md section 150, m6-cast-wait): each spell's measured answer time this session, from the cast's send to ACE's answer, or null on a view that keeps none (the default).</summary>
    Lifestone.Client.Session.Casting.CastAnswerMeasure? CastAnswers => null;

    /// <summary>M6 8 L: gives the fights their shot check (the host that owns the player's physics world). The default does nothing.</summary>
    /// <param name="shots">The check.</param>
    void UseShots(Lifestone.Client.Session.Casting.IShotCheck shots)
    {
    }

    /// <summary>
    /// Gives a program's cast her drawn body to wait on (docs/session.md section 214): the host whose body plays every motion she plays, the server's,
    /// her own and its MoveTo's. The function answers null while there is no body. Without one the cast waits on her mirrored sequence. The default
    /// does nothing.
    /// </summary>
    /// <param name="body">Her body's animation sequence, or null.</param>
    void UseHands(Func<Lifestone.Data.Animation.AnimSequence?> body)
    {
    }
}

public readonly record struct PendingActions(string Kind, int Count, double OldestSeconds);
