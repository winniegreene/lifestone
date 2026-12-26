using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.World;
using Lifestone.Data.Magic;
using Lifestone.Data.World;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.Actions.Trackers;

/// <summary>
/// <see cref="IActionApi.Cast(uint, ActionSource)"/> and <see cref="IActionApi.Cast(uint, uint, ActionSource)"/>: GameAction 0x0048 (CM_Magic::Event_CastUntargetedSpell, 11.4186
/// 0x006A3150, 11.6096 0x006A3F70) and 0x004A (Event_CastTargetedSpell, 0x006A3040 / 0x006A3E60). ACE (Player_Magic.cs, ACEmulator/ACE@95ef426d) answers a cast with its effect, then
/// UseDone 0x01C7 once the cast and its recoil are over; a refusal is a UseDone with the code (0x0400 components, 0x0401 mana, 0x001D busy, ...); a fizzle is a WeenieError 0x028A
/// 0x0402 and a UseDone.
/// </summary>
/// <remarks>
/// <para>What confirms depends on the spell (SpellTable 0x0E00000E; the host gives it to the Action API, <see cref="ActionApi.SpellTable"/>):
/// <list type="bullet">
/// <item>a projectile spell (<see cref="SpellVisualResolver.IsProjectileMetaType"/>: <c>SpellInfo.MetaSpellType</c> Projectile, LifeProjectile or EnchantmentProjectile, ACE's
/// <c>NumProjectiles &gt; 0</c>) is confirmed by the projectile's CreateObject. The wire does not say who cast it (ACE keeps <c>ProjectileSource</c> server-side), so it is the first object
/// in the Missile physics state created while the cast is in flight that <see cref="RefuseProjectile"/> lets through (M3 1.2 fix R2: its origin within <see cref="ProjectileRangeMetres"/> of the player, its Setup the
/// spell's where the host knows it, and its heading: since M6 (docs/session.md section 150) at a known target from its own origin, within <see cref="ProjectileAimToleranceDegrees"/> and nearer the target than the
/// player, as ACE aims it, or along ACE's launch line from the player through its origin; untargeted, away from the player along her heading; an unknown player position refuses, and a self spell is never confirmed by a projectile, with or without a spell table):
/// <c>TODO(m3-cast-projectile-attribution)</c>, named in the outcome with what is still not proved;</item>
/// <item>a self spell (<c>MetaSpellType</c> Enchantment or FellowEnchantment, cast with no target, at the player, or with <c>SpellFlags.SelfTargeted</c>) is confirmed by the
/// <see cref="EnchantmentChanged"/> that adds or replaces its spell id on the player (the 0x02C2);</item>
/// <item>any other spell (a buff or debuff on another target, a heal, a portal, a transfer) has no proof on the wire (the target's enchantments and the spell's chat line are not
/// ours to read): the cast completes as <see cref="ActionOutcomeKind.Sent"/> when ACE ends it (UseDone 0), <c>TODO(m3-cast-other-target-proof)</c>;</item>
/// <item>without a spell table the kind is not known: the first of the enchantment and the projectile confirms, and UseDone 0 completes as Sent (<c>TODO(m3-cast-no-spell-table)</c>).</item>
/// </list></para>
/// <para>A UseDone with a code is a <see cref="ActionOutcomeKind.ServerError"/> with that code; so is a fizzle (0x0402); so is a UseDone 0 that ends a self or projectile cast
/// without its effect (ACE's invalid target and its already-stronger buff end that way). The lane stays busy after the outcome until the UseDone: ACE is busy until then, and a
/// cast sent sooner is answered "You're too busy" (<see cref="HoldsLane"/>).</para>
/// </remarks>
internal sealed class CastTracker(ActionHandle handle, uint spellId, uint target) : ActionTracker(handle, ActionLane.Magic, ActionPolicy.CastSeconds)
{
    /// <summary>The WeenieError of a fizzle (ACE <c>WeenieError.YourSpellFizzled</c>).</summary>
    internal const uint FizzleCode = 0x0402;

    /// <summary>The WeenieError ACE's UseDone carries for a cast without the components (<c>YouDontHaveAllTheComponents</c>).</summary>
    internal const uint ComponentsCode = 0x0400;

    /// <summary>The WeenieError ACE's UseDone carries for a cast without the mana (<c>YouDontHaveEnoughManaToCast</c>).</summary>
    internal const uint ManaCode = 0x0401;

    /// <summary>
    /// M5 7 D124: ACE's <c>TargetNotAcquired</c> (<c>WeenieError.cs</c>:389 @95ef426d). ACE sends it as a UseDone code when the target is gone at the cast's start, after the turn or at the wind-up (<c>Player_Magic.cs</c>:137-140, 173-179,
    /// 197-203), and as a WeenieError (028A) when it is gone at the release (<c>DoCastSpell</c>, 751-757), followed by <c>FinishCast</c>'s UseDone 0 (935-985): no projectile, the target died during the wind-up.
    /// </summary>
    internal const uint NotAcquiredCode = 0x042C;

    /// <summary>How far from the player a projectile may appear and still be taken for the player's: ACE spawns it a body's width in front of the caster, so a few metres, not the ten of the first cut (M3 1.2 fix R2).</summary>
    internal const float ProjectileRangeMetres = 5f;

    /// <summary>How far, in degrees, a projectile's velocity may point away from the aim (the target's direction, or the player's heading for an untargeted cast) and still be taken for the cast's.</summary>
    internal const double ProjectileAimToleranceDegrees = 60;

    // What a Missile object was refused for while the cast was in flight (named in the outcome of a cast that ends without its projectile).
    private readonly List<string> _rejected = [];

    private Expectation _expect = Expectation.Unknown;
    private ActionApi? _api;
    private uint _self;
    private bool _finished;
    private bool _targetSeen;

    /// <summary>The vital id of the mana maximum (ACE <c>PropertyAttribute2nd.MaxMana</c>).</summary>
    internal const uint MaxManaVital = MageTemplate.MaxMana;

    /// <summary>ACE's Mana Conversion skill id.</summary>
    internal const uint ManaConversionSkill = 16;

    /// <summary>ACE's <c>SkillAdvancementClass.Trained</c> (2; specialised is 3).</summary>
    internal const uint TrainedClass = 2;

    /// <summary>What a spell's outcome is looked for in.</summary>
    internal enum Expectation : byte
    {
        /// <summary>No spell table: the enchantment and the projectile both count.</summary>
        Unknown,

        /// <summary>The player gains the spell's enchantment.</summary>
        SelfEnchantment,

        /// <summary>A projectile appears.</summary>
        Projectile,

        /// <summary>Nothing on the wire proves it: UseDone 0 completes it as Sent.</summary>
        Other,
    }

    /// <summary>What the tracker looked for (known after the send).</summary>
    internal Expectation Expected => _expect;

    /// <summary>The spell the cast is of.</summary>
    internal uint SpellId => spellId;

    internal uint TargetGuid => target;

    /// <summary>The target the cast went out with (<see cref="SendTarget"/>), once sent.</summary>
    private uint _sentAt;

    /// <inheritdoc/>
    internal override string WouldSend => (_sentAt != 0 ? _sentAt : target) == 0
        ? "GameAction 0x0048 CastUntargetedSpell " + spellId
        : "GameAction 0x004A CastTargetedSpell " + spellId + " at " + ActionText.Hex(_sentAt != 0 ? _sentAt : target);

    /// <inheritdoc/>
    internal override bool HoldsLane => !_finished;

    /// <inheritdoc/>
    internal override bool ConsumesUseDone => true;

    /// <inheritdoc/>
    /// <remarks>
    /// M6 14 recall unblock: the cast is settled (its projectile or its enchantment came, or ACE's fizzle or target-lost line) and ACE has not ended it yet: the server ran this cast, and ACE sends a cast's UseDone when its recoil
    /// ends (<c>FinishCast</c>, <c>Player_Magic.cs</c> 935-990 @95ef426d), after any older action's: it refused (<c>VerifyBusy</c>, 375-383) or queued (117-122) this cast while busy.
    /// </remarks>
    internal override bool ClaimsUseDone(ActionApi api) => !_finished && Resolution is not null;

    /// <inheritdoc/>
    internal override void Accepted(ActionApi api) => _targetSeen = target != 0 && api.State.Objects.TryGet(target, out _);

    // The hands wait's bound, set when the wait began and again when her last cast's Ready came during it.
    private double? _handsDeadline;
    private bool _handsAwaitedReady;
    private bool _handsChecked;

    /// <inheritdoc/>
    /// <remarks>
    /// A cast a program sends, the automation's or a host's own (the buff bot's brain casts as <see cref="ActionSource.Host"/>), waits until the caster's
    /// sequence has played its gesture, its return to Ready and any stance change (<see cref="ActionApi.HandsBusySeconds"/>: her drawn body's, else the mirror's).
    /// ACE frees the caster a fixed second after the spell lands (<c>FinishCast</c>, "TODO: get actual recoil timing", <c>Player_Magic.cs</c> @95ef426d), and the
    /// client plays the next wind-up only after the queued links, so a cast sent sooner lands early in its own gesture (docs/session.md section 214). It also waits
    /// while ACE has not yet ended her last cast with Ready (<see cref="ActionApi.HandsAwaitReady"/>): a fizzle's WeenieError ends the cast for the client
    /// before that Ready, and ACE queues a cast asked then and starts it at its recoil's end (<c>HandleCastQueue</c>), as if sent the moment it freed her.
    /// A person's cast is sent at once, as retail's <c>ClientMagicSystem::CastSpell</c> (11.6096 0x00568DE0) does. The bound: the links' length plus
    /// <see cref="ActionPolicy.BusyChainMarginSeconds"/>, from the wait's start and again from the Ready's arrival; while the Ready is awaited, ACE's recoil
    /// (<see cref="CastGesturePlanner.RecoilSeconds"/>) plus the margin, as ACE sends the Ready at the fizzle and frees her the recoil after it. Past the bound
    /// the cast goes, with a warning.
    /// </remarks>
    internal override string? WaitReason(ActionApi api)
    {
        if (Handle.Source == ActionSource.Ui)
        {
            return null;
        }

        var left = api.HandsBusySeconds();
        var awaitsReady = api.HandsAwaitReady();
        if (!_handsChecked)
        {
            _handsChecked = true;
            HandsReport(api, left, awaitsReady);
        }

        if (left <= 0.0 && !awaitsReady)
        {
            return null;
        }

        var now = api.Clock.Now;
        if (_handsDeadline is not { } deadline)
        {
            _handsAwaitedReady = awaitsReady;
            _handsDeadline = now + (awaitsReady ? CastGesturePlanner.RecoilSeconds : left) + ActionPolicy.BusyChainMarginSeconds;
            api.Log.Info(SessionLog.Category, awaitsReady
                ? string.Create(CultureInfo.InvariantCulture, $"{Handle.Summary}: waits for her last cast's return to Ready, which the server has not sent yet ({left:F3} s of links now)")
                : string.Create(CultureInfo.InvariantCulture, $"{Handle.Summary}: waits {left:F3} s for her hands to come back to Ready"));
        }
        else if (_handsAwaitedReady && !awaitsReady)
        {
            _handsAwaitedReady = false;
            _handsDeadline = now + left + ActionPolicy.BusyChainMarginSeconds;
            api.Log.Info(SessionLog.Category, string.Create(CultureInfo.InvariantCulture, $"{Handle.Summary}: her last cast's Ready came; waits {left:F3} s more for her hands"));
        }
        else if (now >= deadline)
        {
            api.Log.Warn(SessionLog.Category, awaitsReady
                ? string.Create(CultureInfo.InvariantCulture, $"{Handle.Summary}: the server's Ready for her last cast has not come, past the wait's bound; the cast goes")
                : string.Create(CultureInfo.InvariantCulture, $"{Handle.Summary}: her hands are still busy {left:F3} s past the wait's bound (new motions came in); the cast goes"));
            return null;
        }

        return awaitsReady ? "her last cast's return to Ready has not come" : "her hands are still coming back to Ready";
    }

    // Report-only, at a program's cast's first check: her drawn body and the mirror disagreeing on her links by more than one world step, which the oracle's cast
    // scenes never show (docs/session.md section 214); the wait reads her body.
    private void HandsReport(ActionApi api, double left, bool awaitsReady)
    {
        if (api.HandsBodySeconds() is not { } body)
        {
            return;
        }

        var mirror = api.HandsMirrorSeconds();
        if (Math.Abs(body - mirror) > Lifestone.Data.Physics.PhysicsGlobals.MinQuantum)
        {
            api.Log.Info(SessionLog.Category, string.Create(CultureInfo.InvariantCulture, $"{Handle.Summary}: hands report-only: her drawn body has {body:F3} s of links left, the mirror {mirror:F3} s; the wait reads her body ({left:F3} s, the last cast's Ready {(awaitsReady ? "not come" : "come")})"));
        }
    }

    /// <inheritdoc/>
    /// <remarks>M5 7 D141's before-check: in the world; the target, seen when the cast was asked, still in the object table; and the mana the state holds against the spell's cost where the cost is certain (<see cref="ManaRefusal"/>). M6 15: last, the player's rule (<see cref="PlayerRulesGate.CastRefusal"/>).</remarks>
    internal override string? Refusal(ActionApi api) =>
        WorldTrackers.NotInWorld(api) ?? TargetGone(api, target, _targetSeen, "cast's target") ?? (ManaRefusal(api, spellId) is { } mana ? Refuse(ActionReason.NotEnoughMana, mana) : null)
        ?? api.PlayerRules.CastRefusal(spellId, Handle.Source); // M6 15: the automation's spell is on a spell bar, or the cast is refused by name

    /// <summary>
    /// M5 7 D141: why ACE would certainly refuse the cast for its mana (UseDone 0x0401), or null. ACE (<c>Player_Magic.cs</c> 566-585, <c>Creature_Magic.cs</c> 14-53 @95ef426d) charges the spell's base mana
    /// (plus a ManaMod per armour piece or fellow, only ever more) when Mana Conversion is untrained or the spell ignores it, so mana under the base is a certain refusal; a trained caster's cost is a roll that
    /// can fall to 1, so only no mana at all is certain (<see cref="Casting.ManaConversionModel.LandingChance"/>: the casting layer gates the tries in between, <c>CastAttempt</c>). Unknown (no spell table, no
    /// vitals, the skill not described) or a spell the wielded caster carries (ACE charges its ItemManaCost instead): never refused here, the server judges.
    /// </summary>
    internal static string? ManaRefusal(ActionApi api, uint spellId)
    {
        var q = api.State.Self.Qualities;
        if (api.FindSpell(spellId) is not { } info || !q.TryGetVitalLevels(MaxManaVital, out var mana, out _))
        {
            return null;
        }

        foreach (var held in api.State.Self.Inventory.Equipped)
        {
            if (api.State.Objects.TryGet(held.Guid, out var item) && item.Weenie.SpellId == spellId)
            {
                return null; // the caster's own spell: ACE charges the item's ItemManaCost (Creature_Magic.cs 20-22)
            }
        }

        var ignores = (info.Flags & SpellFlags.IgnoresManaConversion) != 0;
        bool? trained = q.TryGetSkill(ManaConversionSkill, out var skill) ? skill.AdvancementClass >= TrainedClass : null;
        if ((ignores || trained == false) && mana < info.BaseMana)
        {
            return "not enough mana: " + ActionText.Count(mana) + " held, the spell " + spellId + " costs " + ActionText.Count(info.BaseMana) +
                (ignores ? " (it ignores Mana Conversion)" : " (Mana Conversion untrained)") + "; ACE would answer 0x0401";
        }

        if (mana == 0 && info.BaseMana > 0)
        {
            return "not enough mana: none held, the spell " + spellId + " costs at least 1 (base " + ActionText.Count(info.BaseMana) + "); ACE would answer 0x0401";
        }

        return null;
    }

    /// <summary>What the outcome of <paramref name="info"/> cast at <paramref name="at"/> (0: no target) is looked for in (a pure rule, tested).</summary>
    internal static Expectation Classify(SpellInfo? info, uint at, uint self)
    {
        if (info is null)
        {
            return Expectation.Unknown;
        }

        if (SpellVisualResolver.IsProjectileMetaType(info))
        {
            return Expectation.Projectile;
        }

        var enchantment = info.MetaSpellType is DatReaderWriter.Enums.SpellType.Enchantment or DatReaderWriter.Enums.SpellType.FellowEnchantment;
        if (enchantment && info.School == DatReaderWriter.Enums.MagicSchool.ItemEnchantment && (info.Flags & SpellFlags.SelfTargeted) == 0)
        {
            // M3 2.1 s0b (plan D23): an Item Enchantment that is not SelfTargeted (Impenetrability, Bludgeon Bane: NonComponentTargetType Vestements) cast with the caster as the target is redirected by ACE
            // to every worn clothing piece and shield (WorldObject_Magic.cs 2067-2121, TryCastItemEnchantment_WithRedirects; Player_Magic.cs 1391-1393 accepts a creature for Vestements). Each piece
            // gets "You cast <spell> on <item>" in the Magic chat (WorldObject_Magic.cs 430-452) and the player gets no GameEvent 0x02C2: only the cast's UseDone 0 ends it, whatever the target.
            return Expectation.Other;
        }

        var onSelf = at == 0 || at == self || (info.Flags & SpellFlags.SelfTargeted) != 0;
        return enchantment && onSelf ? Expectation.SelfEnchantment : Expectation.Other;
    }

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        // The stance guard (M3 4.2 p3, D40): retail's UI cannot send a cast outside the magic combat mode (the spell window and the cast keys exist only there, RegisterInputMaps 0x0056B760) and its client makes
        // no check of its own (ClientMagicSystem::CastSpell 0x00568DE0), so ACE refuses it with a silent UseDone. Checked here, at the lane's turn, after any SetCombatMode ahead of it in the Magic lane has been confirmed.
        // A Lifestone guard; --retail-cast-any-mode sends it as retail's client would.
        if (!api.RetailCastAnyMode && api.State.Self.Qualities.CombatMode != CombatModes.Magic)
        {
            return new ActionOutcome(ActionOutcomeKind.Refused, 0, StanceGuards.CastRefusal, ActionReason.NotInMagicStance);
        }

        api.PlayerRules.CastSent(spellId, Handle.Source); // M6 15: the spellcasting panel shows the tab and selects the spell, as a person's cast does
        _self = api.State.Self.Guid;
        var info = api.FindSpell(spellId);
        _expect = Classify(info, target, _self);
        _sentAt = SendTarget(info, target, _self);
        if (_sentAt == 0)
        {
            session!.SendCastUntargetedSpell(spellId);
        }
        else
        {
            session!.SendCastTargetedSpell(_sentAt, spellId);
        }

        _api = api;
        api.PublishCastSent(spellId, _sentAt, Handle.Source);
        return null;
    }

    /// <summary>
    /// The target a cast goes out with (a pure rule, tested): retail's <c>ClientMagicSystem::CastSpell</c> (11.6096 0x00568DE0, 11.4186 0x00568040) sends a spell with <c>SpellFlags.SelfTargeted</c>
    /// as a targeted cast at the player's own id (<c>FreeHandsAndCastSpell</c>, 0x00567C90 / 0x00566EF0), and only a spell with no target type untargeted. ACE plays a cast's target effect only when the
    /// cast names a target (<c>WorldObject_Magic.cs</c> <c>DoSpellEffects</c> 355-367 @95ef426d), so the untargeted send this replaces lost every creature and life self buff's effect on the player
    /// (the orbs and the shells; m5-buff-effects-drawn). A cast asked for at a target keeps it; with no table entry or no player id it goes out as asked.
    /// </summary>
    internal static uint SendTarget(SpellInfo? info, uint target, uint self) =>
        target == 0 && self != 0 && info is not null && (info.Flags & SpellFlags.SelfTargeted) != 0 ? self : target;

    /// <inheritdoc/>
    internal override void OnEnchantment(in EnchantmentChanged e)
    {
        if (_expect is not (Expectation.SelfEnchantment or Expectation.Unknown) || e.Change is not (EnchantmentChange.Added or EnchantmentChange.Replaced))
        {
            return;
        }

        foreach (var spell in e.Spells)
        {
            if (spell.SpellId == spellId)
            {
                Resolve(new ActionOutcome(
                    ActionOutcomeKind.Confirmed,
                    0,
                    "the player " + (e.Change == EnchantmentChange.Added ? "gained" : "refreshed") + " the enchantment (spell " + spellId + ", layer " + spell.Layer + ")"));
                return;
            }
        }
    }

    /// <inheritdoc/>
    internal override void OnObjectCreated(in ObjectCreated e, ActionApi api)
    {
        // A self spell is never confirmed by a projectile, even when no spell table says so: an untargeted or self-targeted cast of unknown kind is a buff, not a bolt.
        var selfCast = target == 0 || target == _self;
        if (_expect is not (Expectation.Projectile or Expectation.Unknown) || (_expect == Expectation.Unknown && selfCast) || e.IsSelf || !api.State.Objects.TryGet(e.Guid, out var obj)
            || (obj.State & PhysicsState.Missile) == 0)
        {
            return;
        }

        CellFrame? targetAt = target != 0 && target != _self && api.State.Objects.TryGet(target, out var victim) ? victim.Position : null;
        var refusal = JudgeProjectile(api.State.Self.Position, obj.Position, obj.Velocity, targetAt, api.ProjectileSetupLookup?.Invoke(spellId), obj.Physics.SetupId, out var offAim);
        if (refusal is not null)
        {
            _rejected.Add(ActionText.Hex(e.Guid) + ": " + refusal);
            return;
        }

        var tolerance = ActionText.Count((long)ProjectileAimToleranceDegrees);
        var how = offAim is { } degrees
            ? " degrees of the line from the player through its origin, ACE's launch line (its heading reads " + degrees.ToString("F0", CultureInfo.InvariantCulture)
                + " degrees off the target's last report, which can be seconds old)"
            : " degrees of the target and nearer it than the player (ACE's aim from the spawn; an untargeted cast: away from the player along her heading)";
        Resolve(new ActionOutcome(
            ActionOutcomeKind.Confirmed,
            0,
            ProjectileDetailPrefix + e.Guid.ToString("X8", CultureInfo.InvariantCulture) + " created (TODO(m3-cast-projectile-attribution): the wire does not name the caster; taken for ours by its origin within "
            + ActionText.Count((long)ProjectileRangeMetres) + " m of the player, its heading from there within " + tolerance + how + ", and its Setup where the spell's is known; not proved: a missile"
            + " another caster launched from the same spot along the same line)"));
    }

    /// <summary>The start of a projectile cast's Confirmed detail, <c>projectile 0x&lt;guid&gt; created (...)</c>: the outcome is where the tracker names the Missile object it took, and <see cref="TryReadProjectile"/> reads it back.</summary>
    internal const string ProjectileDetailPrefix = "projectile 0x";

    /// <summary>Reads the projectile's guid from a projectile cast's Confirmed outcome (<see cref="ProjectileDetailPrefix"/>); false for any other outcome. Allocation-free (a span parse).</summary>
    /// <param name="outcome">The cast's outcome.</param>
    /// <param name="guid">The projectile's guid.</param>
    internal static bool TryReadProjectile(in ActionOutcome outcome, out uint guid)
    {
        guid = 0;
        return outcome.Kind == ActionOutcomeKind.Confirmed
            && outcome.Detail is { } detail
            && detail.Length >= ProjectileDetailPrefix.Length + 8
            && detail.StartsWith(ProjectileDetailPrefix, StringComparison.Ordinal)
            && uint.TryParse(detail.AsSpan(ProjectileDetailPrefix.Length, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out guid);
    }

    /// <summary>
    /// Why a Missile object created during a cast is not the cast's projectile, or null when it may be (a pure rule, tested). ACE spawns the player's projectile just in front of the player
    /// and launches it along the aim; another creature's bolt starts at that creature and, aimed at the player, flies toward the player.
    /// <para>M6 (docs/session.md section 150, <c>m6-own-bolt-aim</c>): a cast with a known target is judged by ACE's own aim, from where the projectile was made. ACE spawns a targeted projectile at the caster's
    /// server position plus the spell's offset turned toward the target (<c>LaunchSpellProjectiles</c>, WorldObject_Magic.cs 1784-1792 @95ef426d) and gives it the velocity from that spawn to the target
    /// (<c>CalculateProjectileVelocity</c>: <c>dir = Normalize(endPos - startPos)</c>, 1709-1756). So her bolt flies at her target from its own origin, and a creature's bolt at her flies at her. The old test
    /// (away from her recorded place, then within the tolerance of the line from her to the target) refused her own landed bolts at point-blank: the spawn can lie past a target that stands within the offset,
    /// and her recorded place was a metre from the server's (run 11, 2026-11-21 15:07:00.202: the bolt's origin 0.5 m north of her recorded place, its line 19 degrees off the target and 46 degrees off her;
    /// "You burn Tusker Guard for 149 points with Ilservian's Flame." 1 ms before its create). Runs 5, 6, 9 and 11 refused 15, 87, 81 and 8 casts' projectiles (116 "toward the player", 75 "off the aim"),
    /// 181 of the 191 with her own damage, resist or kill line within 0.1 s of the create. Untargeted casts keep the old test: ACE launches them along her heading (1703-1707).</para>
    /// </summary>
    /// <param name="player">The player's position, or null (unknown: refused, since nothing could be compared).</param>
    /// <param name="origin">The projectile's position, or null.</param>
    /// <param name="velocity">The projectile's velocity (AC axes, metres per second).</param>
    /// <param name="targetAt">The cast's target's position when it is known, else null (the aim is then the player's heading).</param>
    /// <param name="expectedSetup">The Setup the spell's projectile wears, or null when the host does not know it (not checked).</param>
    /// <param name="setup">The Setup the object wears.</param>
    internal static string? RefuseProjectile(CellFrame? player, CellFrame? origin, Vector3 velocity, CellFrame? targetAt, uint? expectedSetup, uint? setup) =>
        JudgeProjectile(player, origin, velocity, targetAt, expectedSetup, setup, out _);

    /// <summary>
    /// <see cref="RefuseProjectile"/>, and when the projectile was taken by its launch line alone, how many degrees its heading reads off the target (else null).
    /// </summary>
    /// <param name="player">The player's position, or null.</param>
    /// <param name="origin">The projectile's position, or null.</param>
    /// <param name="velocity">The projectile's velocity.</param>
    /// <param name="targetAt">The cast's target's position, or null.</param>
    /// <param name="expectedSetup">The spell's projectile Setup, or null.</param>
    /// <param name="setup">The Setup the object wears.</param>
    /// <param name="offAim">The heading's angle off the target when the launch line took it, else null.</param>
    internal static string? JudgeProjectile(CellFrame? player, CellFrame? origin, Vector3 velocity, CellFrame? targetAt, uint? expectedSetup, uint? setup, out double? offAim)
    {
        offAim = null;
        if (player is not { } mine)
        {
            return "the player's position is unknown";
        }

        if (origin is not { } there)
        {
            return "it has no position";
        }

        if (expectedSetup is { } want && setup != want)
        {
            return "its Setup " + (setup is { } got ? ActionText.Hex(got) : "(none)") + " is not the spell's projectile " + ActionText.Hex(want);
        }

        var here = mine.ToGlobal();
        var from = there.ToGlobal();
        var offset = new Vector3((float)(from.X - here.X), (float)(from.Y - here.Y), (float)(from.Z - here.Z));
        if (offset.Length() > ProjectileRangeMetres)
        {
            return "it started " + offset.Length().ToString("F1", CultureInfo.InvariantCulture) + " m from the player";
        }

        if (velocity.LengthSquared() < 1e-6f)
        {
            return "it carries no velocity, so its heading is not provable";
        }

        if (targetAt is { } victim)
        {
            return RefuseAimedAt(here, from, velocity, victim.ToGlobal(), out offAim);
        }

        var flat = new Vector2(offset.X, offset.Y);
        if (flat.Length() > 0.1f && Vector2.Dot(flat, new Vector2(velocity.X, velocity.Y)) < 0f)
        {
            return "it flies toward the player";
        }

        var aim = Vector3.Transform(Vector3.UnitY, mine.Orientation);
        if (aim.LengthSquared() > 1e-6f)
        {
            var cos = Vector3.Dot(Vector3.Normalize(aim), Vector3.Normalize(velocity));
            if (cos < Math.Cos(ProjectileAimToleranceDegrees * Math.PI / 180.0))
            {
                return "its heading is " + (Math.Acos(Math.Clamp(cos, -1f, 1f)) * 180.0 / Math.PI).ToString("F0", CultureInfo.InvariantCulture) + " degrees off the aim (the player's heading)";
            }
        }

        return null;
    }

    /// <summary>The flat distance under which a point stands on the projectile's origin, so no heading to it is read (the old test's own 0.1 m).</summary>
    internal const float OnTheOriginMetres = 0.1f;

    /// <summary>
    /// A targeted projectile by ACE's aim (docs/session.md section 150.2): from its own origin its flat heading points at the cast's target within <see cref="ProjectileAimToleranceDegrees"/>, and more nearly at the target than
    /// at the player (ACE aims every spell projectile at its own target from its spawn, so a creature's bolt at her points at her). Flat: ACE aims at the target's height times <c>ProjHeight</c> (1724), which the client does not
    /// hold, and at point-blank the pitch from a spawn above the feet is most of the angle.
    /// <para>Or, when that fails and the target's report stands within <see cref="ProjectileRangeMetres"/> of her, by ACE's launch line: the heading within the same tolerance of the line from her through the origin. ACE turns the
    /// spawn offset toward the target's server position (<c>LaunchSpellProjectiles</c>, WorldObject_Magic.cs 1784-1792 @95ef426d) and aims from that spawn at the same position (<c>CalculateProjectileVelocity</c>, 1715-1726),
    /// so her own bolt flies along the line from her through its spawn whatever the client last heard of the target. The target's report can be seconds old while it stands on her (a monster stuck to her is moved by the server with no position sent,
    /// Monster_Tick.cs 118-119): her bolt 0x800082F4 (r6 10:44:40.878) was made 0.55 m from her and read 61 degrees off a report sent 9.9 s before (10:44:31.014), 4 degrees off her launch line. A creature's bolt at her flies at her,
    /// 180 degrees off that line. Only near her: there her spawn can lie beside or past the target, and a stuck creature's report is the one that goes stale; the ten r5 to r7 drops whose last cast was "not taken for ours" had
    /// the target's report 0.4 to 1.6 m from her, 10 to 65 s old. A far target's report says where ACE aims. <paramref name="offAim"/> is the angle off the target when the launch line took it.</para>
    /// </summary>
    private static string? RefuseAimedAt(GlobalPosition player, GlobalPosition origin, Vector3 velocity, GlobalPosition target, out double? offAim)
    {
        offAim = null;
        var heading = new Vector2(velocity.X, velocity.Y);
        var toTarget = new Vector2((float)(target.X - origin.X), (float)(target.Y - origin.Y));
        if (toTarget.Length() <= OnTheOriginMetres)
        {
            return null; // made on the target: ACE's offset put the spawn at it, and its line is a few centimetres
        }

        if (heading.LengthSquared() < 1e-6f)
        {
            return "it flies straight up or down, not at the target";
        }

        var offTarget = DegreesBetween(heading, toTarget);
        if (offTarget > ProjectileAimToleranceDegrees)
        {
            var launch = new Vector2((float)(origin.X - player.X), (float)(origin.Y - player.Y));
            var near = new Vector2((float)(target.X - player.X), (float)(target.Y - player.Y)).Length() <= ProjectileRangeMetres;
            if (!near || launch.Length() <= OnTheOriginMetres)
            {
                return "its heading is " + offTarget.ToString("F0", CultureInfo.InvariantCulture) + " degrees off the aim (the target, from where it was made)";
            }

            var offLaunch = DegreesBetween(heading, launch);
            if (offLaunch <= ProjectileAimToleranceDegrees)
            {
                offAim = offTarget;
                return null;
            }

            return "its heading is " + offTarget.ToString("F0", CultureInfo.InvariantCulture) + " degrees off the aim (the target, from where it was made) and " + offLaunch.ToString("F0", CultureInfo.InvariantCulture)
                + " off the line from the player through its origin";
        }

        var toPlayer = new Vector2((float)(player.X - origin.X), (float)(player.Y - origin.Y));
        if (toPlayer.Length() > OnTheOriginMetres && DegreesBetween(heading, toPlayer) is var offPlayer && offPlayer < offTarget)
        {
            return "it flies at the player, not at her target (" + offPlayer.ToString("F0", CultureInfo.InvariantCulture) + " degrees off the player, " + offTarget.ToString("F0", CultureInfo.InvariantCulture)
                + " off the target, from where it was made)";
        }

        return null;
    }

    private static double DegreesBetween(Vector2 a, Vector2 b) =>
        Math.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(a), Vector2.Normalize(b)), -1f, 1f)) * 180.0 / Math.PI;

    /// <inheritdoc/>
    internal override bool OnChat(in ChatReceived e, ActionApi api)
    {
        if (e.Line.Kind != ChatKind.WeenieError || e.Line.ChatType is not (FizzleCode or NotAcquiredCode))
        {
            return false;
        }

        // M5 7 D124: the release's 0x042C settles the cast as that code (the UseDone 0 that follows still frees the lane, HoldsLane), not as "ended without a projectile".
        if (e.Line.ChatType == FizzleCode)
        {
            api.PublishFizzled(spellId);
        }

        Resolve(new ActionOutcome(ActionOutcomeKind.ServerError, e.Line.ChatType, Describe(e.Line.ChatType)));
        return true;
    }

    /// <inheritdoc/>
    internal override bool OnUseDone(in UseDone e)
    {
        _finished = true;
        if (e.WeenieError == FizzleCode && Resolution is null)
        {
            _api?.PublishFizzled(spellId); // FailCast's UseDone 0x0402 with no 0x028A before it (Player_Magic.cs 1310-1323 @95ef426d sends both; one fizzle is counted once)
        }

        if (e.WeenieError != 0)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.ServerError, e.WeenieError, "the server refused the cast: " + Describe(e.WeenieError)));
        }
        else if (_expect is Expectation.Other or Expectation.Unknown)
        {
            Resolve(new ActionOutcome(
                ActionOutcomeKind.Sent,
                0,
                _expect == Expectation.Other
                    ? "the server ended the cast; nothing on the wire proves its effect on another target (TODO(m3-cast-other-target-proof))"
                    : "the server ended the cast; the spell's kind is unknown without a spell table (TODO(m3-cast-no-spell-table))"));
        }

        // A UseDone 0 that ends a self or projectile cast without its effect is settled by Poll, after the tick's events.
        return true;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        if (!_finished || Resolution is not null)
        {
            return;
        }

        var hint = api.State.Self.Qualities.CombatMode != CombatModes.Magic ? " (the player is not in the magic combat mode)" : string.Empty;
        var seen = _rejected.Count == 0 ? string.Empty : "; not taken for ours: " + string.Join("; ", _rejected);
        Resolve(new ActionOutcome(
            ActionOutcomeKind.ServerError,
            0,
            "the server ended the cast without " + (_expect == Expectation.Projectile ? "a projectile" : "the enchantment") + hint + seen,
            hint.Length > 0 ? ActionReason.NotInMagicStance : ActionReason.NoEffect)); // M5 7 D141: the contrary result, typed
    }

    private static string Describe(uint code) => code switch
    {
        ComponentsCode => "the player lacks a spell component (WeenieError 0x0400)",
        ManaCode => "not enough mana (WeenieError 0x0401)",
        FizzleCode => "the spell fizzled (WeenieError 0x0402)",
        NotAcquiredCode => "the target was not acquired: ACE no longer holds it, it died during the wind-up (WeenieError 0x042C TargetNotAcquired)",
        _ => "WeenieError " + ActionText.Hex(code),
    };
}

/// <summary>
/// <see cref="IActionApi.SetCombatMode"/>: GameAction 0x0053, as retail's <c>CM_Combat::Event_ChangeCombatMode</c> sends it (11.4186 0x006A9A70, 11.6096 0x006AA9D0). ACE changes the
/// mode after the stance animation and tells it with the private int update 0x02CD for property 40 (Player_Combat.cs, <c>HandleActionChangeCombatMode</c>); the update
/// to the mode asked for (<see cref="CombatModeChanged"/>) confirms. A request for the mode the player is in completes at once as <see cref="ActionOutcomeKind.Local"/>, nothing sent.
/// ACE refuses a weapon mismatch (a melee mode with a wand wielded) with WeenieError ActionCancelled and puts the player back in peace: that is a
/// <see cref="ActionOutcomeKind.ServerError"/>; any other silence times out. Lane Magic: ACE fails a cast in progress when the mode changes, so the change waits for a cast's end.
/// <para>M4 3.1 g: <see cref="CombatModeGuard"/> asks the read model first, so a mode the wielded weapon forbids (melee with a wand or an orb, magic without a caster, missile without a launcher, or a wielded weapon whose
/// kind the object table cannot tell) is <see cref="ActionOutcomeKind.Refused"/> with the guard's text, which names the item, and nothing is sent (ACE would put the player back in peace and the client would draw the wrong stance for a moment).
/// The guard is asked when the action's turn comes, after any change ahead of it in the lane has been confirmed.</para>
/// </summary>
internal sealed class SetCombatModeTracker(ActionHandle handle, CombatMode mode) : ActionTracker(handle, ActionLane.Magic, ActionPolicy.CombatModeSeconds)
{
    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x0053 ChangeCombatMode " + (uint)mode;

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api)
    {
        if (WorldTrackers.NotInWorld(api) is { } notInWorld)
        {
            return notInWorld;
        }

        // A request for the mode the player is in completes Local (Send), whatever it wields; any other is checked against the wielded weapon. M5 7 D139 (l): a magic request with no caster held leads with the plain reason.
        if (api.State.Self.Qualities.CombatMode == (int)mode || CombatModeGuard.Check(mode, api.State) is not { } problem)
        {
            return null;
        }

        return mode == CombatMode.Magic && CombatModeGuard.Read(api.State) is { Caster: null, Unknown: 0 } ? Refuse(ActionReason.NoCasterHeld, NoCasterHeld + ": " + problem) : problem;
    }

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        if (api.State.Self.Qualities.CombatMode == (int)mode)
        {
            return new ActionOutcome(ActionOutcomeKind.Local, 0, "the player is already in combat mode " + (uint)mode);
        }

        session!.SendChangeCombatMode((uint)mode);
        return null;
    }

    /// <inheritdoc/>
    internal override void OnCombatMode(in CombatModeChanged e)
    {
        if (e.Mode == (int)mode)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "combat mode " + e.Previous + " -> " + e.Mode));
        }
    }

    /// <summary>
    /// M5 7 D139 (l): the server's answer that is not the mode asked fails the change at once. ACE sends the combat mode (PropertyInt 40) once per <c>SetCombatMode</c>, for the mode it sets (<c>Creature_Combat.cs</c> 120,
    /// 176, 201, 246 @95ef426d), and a refused request is answered by setting peace (<c>Player_Combat.cs</c> 812-822 melee with a caster or launcher, 824-835 missile with no launcher, 872-882 magic with no caster): the update
    /// is sent even when the player is at peace already, which the reducer stores without a <see cref="CombatModeChanged"/>, so the tracker reads every update of property 40 (round 13, 2026-10-30 03:07:24 UTC: three recalls
    /// waited 5 s each for a magic mode ACE had answered with peace).
    /// </summary>
    internal override void OnQuality(in QualitiesChanged e, ActionApi api)
    {
        if (e.Change != QualityChange.Int || e.Key != CombatModes.Property || Resolution is not null)
        {
            return;
        }

        var now = api.State.Self.Qualities.CombatMode;
        if (now == (int)mode)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "combat mode " + now));
            return;
        }

        // Peace is ACE's refusal of a combat mode; another combat mode is taken for a stale answer (an earlier request's, a stance swap's) unless what the hands hold now makes the asked mode impossible.
        var impossible = CombatModeGuard.Check(mode, api.State) is not null;
        if (now != CombatModes.NonCombat && !impossible)
        {
            return;
        }

        // M5 7 D141: typed: no caster held for a magic request, else a contrary result (the server's answer is not the mode asked).
        var noCaster = mode == CombatMode.Magic && CombatModeGuard.Read(api.State).Caster is null;
        var why = noCaster ? NoCasterHeld + ": " : string.Empty;
        Resolve(new ActionOutcome(ActionOutcomeKind.ServerError, 0, why + "the server answered combat mode " + now + ", not the " + (uint)mode + " asked (ACE sets peace for a mode the wielded item does not allow, Player_Combat.cs 812-882)", noCaster ? ActionReason.NoCasterHeld : ActionReason.ContraryResult));
    }

    /// <summary>M5 7 D139 (l): the plain reason a magic mode fails with no caster in the hands; its typed reason is <see cref="ActionReason.NoCasterHeld"/> (M5 7 D141).</summary>
    internal const string NoCasterHeld = "no caster held";

    /// <inheritdoc/>
    internal override bool OnChat(in ChatReceived e, ActionApi api)
    {
        if (e.Line.Kind != ChatKind.WeenieError || e.Line.ChatType != (uint)Lifestone.Data.Motion.WeenieError.ActionCancelled)
        {
            return false;
        }

        Resolve(new ActionOutcome(ActionOutcomeKind.ServerError, e.Line.ChatType, "the server cancelled the change (WeenieError ActionCancelled): the wielded weapon does not fit the mode"));
        return true;
    }
}

/// <summary>
/// Lifestone's stance guards on the Action API (M3 4.2 p3): the switch <c>--retail-cast-any-mode</c> is per session (<c>GameSession.RetailCastAnyMode</c>, read by <c>CastTracker.Send</c> through the Action API).
/// </summary>
public static class StanceGuards
{
    /// <summary>The refusal detail of a cast outside the magic combat mode.</summary>
    public const string CastRefusal = "the player is not in the magic combat mode: retail's UI cannot cast outside it (Lifestone guard; --retail-cast-any-mode sends it and leaves ACE to refuse)";
}
