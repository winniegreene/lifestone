using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>One outstanding armor or caster job. A persisted attempt is never replayed after a disconnect.</summary>
internal sealed class WrenWorkshop(ILogSink log)
{
    // ACE RecipeManager.GetTinkerChance / foolproofTinkers. World recipe 4435 and 8016
    // have difficulty zero, so HandleRecipe does not award proficiency XP.
    internal const uint FoolproofPeridot = 30101;
    private static readonly SalvageMaterial Peridot = SalvageMaterials.ByName("peridot")!;
    private string? _bags;
    private uint _crafting;
    private uint _craftOwner;
    private double _until, _returnAfter;
    private IdentifyHandle? _inspection;
    private ActionHandle? _recipe;
    private uint? _answered;
    private long _chatMark;
    private uint _material;
    private double _jobStarted;
    private string? _offer;
    private uint? _fireOffer, _bludgeonOffer;
    private bool? _packReady;
    private bool _casterJob;
    private WrenCasterReview? _preview;
    private double _reviewUntil;
    private string? _reviewBags;
    private uint _element;
    private SalvageMaterial RendBag => WrenCasters.MaterialFor(_element);
    private (WrenGreen Order, Appraisal Face, WrenHistory.Roll Roll)? _green;
    private WrenHistory.Roll? _ordinary;
    private bool _preparedFollowups;
    private int _work;

    private static bool SafeRoll(GameState state, uint target, uint bag, int work, SalvageMaterial material)
    {
        var inventory = state.Self.Inventory;
        return inventory.Contains(bag) && inventory.Contains(target) && !inventory.TryGetEquipped(target, out _) &&
            state.Objects.TryGet(bag, out var o) && o.Weenie.WeenieClassId == material.BagWcid &&
            o.Weenie.Structure == SalvageMaterials.BagUnits &&
            WrenCasters.Chance(WrenCasters.Skill(state.Self.Qualities), work, o.Weenie.Workmanship ?? 0) >= 0.25;
    }
    private string? _activeJob;
    internal string? ActiveJob => _activeJob;
    private bool _checked;
    private readonly HashSet<uint> _inspectedArmor = [], _triedArmor = [];
    private double _wearAfter;
    private bool _putAway = true;
    private readonly WrenBuffs _buffs = new();

    internal static bool Allowed(uint materialWcid, bool spare) =>
        materialWcid == FoolproofPeridot || (spare && materialWcid == Peridot.BagWcid);

    // ACE RecipeManager broadcasts the result to everyone nearby (ChatMessageType.Craft).
    // A consumed bag alone is normal on success. The inventory and chat can arrive in either order.
    internal static bool ConfirmedLoss(ChatLog chat, long mark, bool targetHeld, bool materialHeld) =>
        !targetHeld && !materialHeld && QuestReads.Since(chat, mark).Any(line =>
            line.Kind == ChatKind.System && string.IsNullOrEmpty(line.Sender) &&
            ((line.ChatType == 0x18 &&
                line.Text.StartsWith(TestAccounts.WrenCharacter + " fails to apply the ", StringComparison.OrdinalIgnoreCase) &&
                line.Text.EndsWith(" The target is destroyed.", StringComparison.OrdinalIgnoreCase)) ||
             line.Text.Contains("destroy the target", StringComparison.OrdinalIgnoreCase)));

    private static bool WearableNow(GameState state, Appraisal face)
    {
        var skills = new QualitiesSkills(state.Self.Qualities);
        return PeridotUpgrade.Eligible(face) && SelfEquipJudge.WieldUnmet(face, skills) == null &&
            WearScore.SpellsOff(face, skills) == null;
    }

    private readonly WrenStorage _storage = new(log);

    internal static List<WrenStorage.Bag> Stock(GameState state)
    {
        var stock = new List<WrenStorage.Bag>();
        foreach (var entry in state.Self.Inventory.Carried)
        {
            if (entry.ContainerType != 0 || !state.Objects.TryGet(entry.Guid, out var o) ||
                (o.Weenie.Structure ?? 0) < SalvageMaterials.BagUnits) continue;
            var material = SalvageMaterials.All.FirstOrDefault(m => m.BagWcid == o.Weenie.WeenieClassId);
            if (material is not null)
                stock.Add(new(entry.Guid, material, o.Weenie.Workmanship ?? 0));
        }
        return stock;
    }

    internal static string Manifest(IEnumerable<WrenStorage.Bag> stock) => string.Join('\n',
        stock.OrderBy(b => b.Guid).Select(b => FormattableString.Invariant($"{b.Material.Id} {b.Guid} {b.Workmanship:R}")));

    private static int MagicSkill(IGameSessionView session) =>
        session.State.Self.Qualities.TryGetSkill(WrenScenario.MagicItem, out var s) &&
        s.AdvancementClass >= SkillRules.TrainedClass ? WrenOffice.Skill(session, WrenScenario.MagicItem) ?? 0 : 0;

    private bool Approved(IGameSessionView session, string bags) =>
        _preview != null && _reviewBags == bags && _preview.Skill == MagicSkill(session) &&
        WrenOffice.Read(WrenCasterReview.Approval) == _preview.Ticket.ToString();

    private bool Review(IGameSessionView session, double now, string job, WrenCasters.Candidate candidate,
        Appraisal face, List<WrenStorage.Bag> stock, string bags)
    {
        var state = session.State;
        if (WrenOffice.Read("defer") == job || WrenOffice.Read("job") != job) return false;
        if (_preview == null)
        {
            var terms = WrenFollowups.ReadCasting(_craftOwner, _crafting, _element);
            var history = WrenHistory.Read(_craftOwner);
            if (terms == null || terms.Review == Guid.Empty || history == null || !state.Self.Inventory.ListsComplete)
            {
                WrenOffice.Publish("defer", job);
                return false;
            }
            var available = WrenFollowups.Available(stock, WrenGreen.Read(_craftOwner, state.Self.Guid), history, _crafting);
            var others = WrenCasters.Best(WrenCasters.Roster()).Where(c => c.Id != _crafting &&
                state.Self.Inventory.Contains(c.Id) && SafeRoll(state, c.Id, WrenCasters.BestBag(stock, c.Element).Guid,
                    c.Work, WrenCasters.MaterialFor(c.Element))).Select(c => c.Id).ToArray();
            _preview = WrenCasterReview.Create(terms, candidate, face, MagicSkill(session), available, others);
            _reviewBags = bags;
            _reviewUntil = now + 8;
            WrenOffice.Publish(WrenCasterReview.Proposal, JsonSerializer.Serialize(_preview));
            return false;
        }
        if (now < _reviewUntil && now - _jobStarted < 80) return Approved(session, bags);
        WrenOffice.Publish("defer", job);
        return false;
    }

    internal ActionHandle? Step(IGameSessionView session, double now)
    {
        var state = session.State;
        var inv = state.Self.Inventory;
        var wardrobe = Wardrobe.For(state);
        var stock = Stock(state);
        var packReady = inv.ListsComplete && PackLayout.SidePacks(state).Count >= WrenStorage.PackCount;
        if (_packReady != packReady)
        {
            WrenOffice.Publish("caster-pack", packReady ? state.Self.Guid.ToString(CultureInfo.InvariantCulture) : "");
            _packReady = packReady;
        }
        var foolproof = inv.Carried.FirstOrDefault(e => state.Objects.TryGet(e.Guid, out var o) &&
            o.Weenie.WeenieClassId == FoolproofPeridot).Guid;
        var peridot = stock.Where(b => b.Material == Peridot && b.Workmanship is >= 1 and <= 10).OrderByDescending(b => b.Workmanship)
            .ThenBy(b => b.Guid).FirstOrDefault();
        var bags = Manifest(stock);
        if (_bags != bags)
        {
            WrenOffice.Publish("bags", bags);
            _bags = bags;
        }
        var offer = !WrenBuffs.InReach(state) ? "none" : foolproof != 0 ? "safe" :
            peridot.Guid != 0 && WrenOffice.Skill(session, WrenScenario.Armor) is > 0 and var skill
                ? FormattableString.Invariant($"spare {skill} {peridot.Workmanship:R}") : "none";
        if (_offer != offer)
        {
            WrenOffice.Publish("offer", offer);
            _offer = offer;
        }

        if (_recipe != null && state.PendingConfirmation is { Type: 5 } prompt && prompt.Context != _answered)
        {
            _answered = prompt.Context;
            var approve = now < _until && inv.Contains(_crafting) && WrenOffice.Read("job") == _activeJob;
            if (_ordinary is { } follow)
                approve &= WrenFollowups.StillSafe(session, follow, _material);
            else if (_casterJob)
                approve &= SafeRoll(state, _crafting, _material, _work, RendBag) && Approved(session, bags);
            if (_green is { } green)
                approve &= WrenOffice.Read("job") == _activeJob && WrenGreen.Read(_craftOwner, state.Self.Guid) == green.Order &&
                    green.Order.Plan(session, green.Face, green.Roll.Slot) is { } check &&
                    check.Skill == green.Roll.Skill && check.Chance == green.Roll.Chance && _material == green.Order.Bag(check.Slot);
            return session.Actions.RespondToConfirmation(5, prompt.Context, approve);
        }
        if (_recipe != null)
        {
            // A dialog can end the initial Use before the actual recipe runs.
            if (inv.ListsComplete && ConfirmedLoss(state.Chat, _chatMark, inv.Contains(_crafting), inv.Contains(_material)) &&
                _activeJob != null && WrenOffice.Read("job") == _activeJob)
            {
                log.Info("wren", $"tinkering consumed {_material:X8} and destroyed {_crafting:X8}");
                WrenHistory.Resolve(_craftOwner, _crafting, destroyed: true);
                WrenOffice.Publish("lost", _activeJob);
                _recipe = null;
                _until = 0;
            }
            else if (now < _until && (inv.Contains(_material) || !_recipe.IsCompleted)) return null;
        }
        if (_buffs.Leadership(session, now) is { } tell) return tell;
        var job = WrenOffice.Read("job");
        if (string.IsNullOrEmpty(job))
        {
            _activeJob = null;
            _recipe = null;
            if (_putAway && inv.ListsComplete && now >= _wearAfter)
            {
                var own = WrenArmor.Roster().FirstOrDefault(p => !wardrobe.IsPinned(p.Id) && inv.TryGetEquipped(p.Id, out _) &&
                    state.Objects.TryGet(p.Id, out var o) && o.Weenie.WeenieClassId == p.Wcid);
                if (own != null)
                {
                    _wearAfter = now + 2;
                    return session.Actions.MoveToPack(own.Id, source: ActionSource.Automation);
                }
                _putAway = false;
            }
            var ready = WrenBuffs.InReach(state) && packReady;
            var roster = ready ? WrenCasters.Best(WrenCasters.Roster()) : [];
            Offer("fire-next", WrenCasters.Fire, ref _fireOffer);
            Offer("bludgeon-next", WrenCasters.Bludgeon, ref _bludgeonOffer);

            void Offer(string key, uint element, ref uint? previous)
            {
                var bag = WrenCasters.BestBag(stock, element);
                var available = bag.Guid == 0 ? [] : roster.Where(c => c.Element == element && inv.Contains(c.Id)).ToList();
                var best = available.FirstOrDefault(c => SafeRoll(state, c.Id, bag.Guid, c.Work, bag.Material))
                    ?? available.MinBy(c => c.Work);
                var next = best?.Id ?? 0;
                if (previous == next) return;
                WrenOffice.Publish(key, next.ToString(CultureInfo.InvariantCulture));
                previous = next;
            }
        }
        if (job?.Split(' ') is not [var owner, var target, var risk] ||
            !uint.TryParse(owner, out var qwinnie) || !uint.TryParse(target, out var item) ||
            !inv.Contains(item) || state.Allegiance?.VassalsOf(state.Self.Guid).Any(v => v.Guid == qwinnie && v.Name == "Qwinnie") != true)
            return _storage.File(session, stock, now);

        var key = WrenCasters.Attempt(qwinnie, item);
        if (_activeJob != job)
        {
            _activeJob = job;
            _jobStarted = now;
            _crafting = item;
            _craftOwner = qwinnie;
            _casterJob = risk is "fire" or "bludgeon";
            _preview = null;
            _element = risk == "bludgeon" ? WrenCasters.Bludgeon : WrenCasters.Fire;
            _green = null;
            _ordinary = null;
            _preparedFollowups = false;
            _checked = false;
            _triedArmor.Clear();
            _inspectedArmor.Clear();
            _inspection = null;
            _recipe = null;
            _until = 0;
        }
        if (risk is "green" or "green-worn")
        {
            if (!_checked)
            {
                if (_inspection == null) return _inspection = session.Actions.Identify(item);
                if (!_inspection.IsCompleted) return null;
                if (GreenStep(session, now, _inspection.Result?.Appraisal) is { } action) return action;
                if (!_checked) return null;
            }
            return Return(session, now, qwinnie, item);
        }
        if ((_casterJob || risk == "return") && !WrenCasters.Roster().Any(c => c.Id == item)) return null;
        if (risk == "armor-return")
        {
            if (!state.Objects.TryGet(item, out var piece) ||
                !WrenArmor.Roster().Any(p => p.Id == item && p.Wcid == piece.Weenie.WeenieClassId)) return null;
            if (inv.TryGetEquipped(item, out _))
            {
                if (wardrobe.IsPinned(item)) return null;
                return session.Actions.MoveToPack(item, source: ActionSource.Automation);
            }
            _checked = true;
        }
        else if (risk == "return")
        {
            if (wardrobe.IsPinned(item) || inv.TryGetEquipped(item, out _) ||
                !state.Objects.TryGet(item, out var caster) || (caster.ItemType & SelfEquipJudge.CasterType) == 0 ||
                !WrenCasters.Roster().Any(c => c.Id == item && c.Wcid == caster.Weenie.WeenieClassId)) return null;
            _checked = true;
        }
        else if (WrenArmor.Roster().Any(p => p.Id == item)) return null; // never a recipe target
        if (!_checked)
        {
            if (_inspection == null) return _inspection = session.Actions.Identify(item);
            if (!_inspection.IsCompleted) return null;
            var face = _inspection.Result?.Appraisal;
            var candidate = _casterJob ? WrenCasters.Roster().FirstOrDefault(c => c.Id == item) : null;
            var valid = face != null && (_casterJob
                ? candidate != null && WrenCasters.Matches(candidate, _element, face) && WrenCasters.Untouched(face) && face.Workmanship == candidate.Work &&
                    state.Objects.TryGet(item, out var caster) && caster.Weenie.WeenieClassId == candidate.Wcid &&
                    (caster.ItemType & SelfEquipJudge.CasterType) != 0 && !inv.TryGetEquipped(item, out _)
                : PeridotUpgrade.Eligible(face));
            if (_recipe == null && valid && WrenOffice.Read(key) == null)
            {
                var rend = _casterJob ? WrenCasters.BestBag(stock, _element) : default;
                var tool = _casterJob ? rend.Guid : risk == "spare" ? peridot.Guid : foolproof;
                if (tool != 0 && state.Objects.TryGet(tool, out var source) &&
                    (_casterJob ? source.Weenie.WeenieClassId == RendBag.BagWcid : Allowed(source.Weenie.WeenieClassId, risk == "spare")))
                {
                    if (!_buffs.Ready(session, item, now, _casterJob ? BuffBotWire.WeaponTinkering : BuffBotWire.ArmorTinkering, out var request))
                    {
                        if (now - _jobStarted < 65) return request;
                        if (_casterJob)
                        {
                            WrenOffice.Publish("defer", job);
                            return null;
                        }
                        log.Warn("wren", "Koji's buffs did not land, returning the item unchanged");
                        _checked = true;
                        return null;
                    }
                    if (now - _jobStarted < 80)
                    {
                        if (now < _wearAfter) return null;
                        if (Dress(session, now, _casterJob ? WrenScenario.Weapon : WrenScenario.Armor, WrenArmor.Roster()) is { } change)
                            return change;
                    }
                    if (_casterJob)
                    {
                        _work = candidate!.Work;
                        if (!SafeRoll(state, item, tool, _work, RendBag))
                        {
                            log.Info("wren", $"{RendBag.Name} deferred on {item:X8}, below 25% with Weapon Tinkering {WrenCasters.Skill(state.Self.Qualities)}");
                            WrenOffice.Publish("defer", job);
                            return null;
                        }
                        if (!Review(session, now, job, candidate, face!, stock, bags)) return null;
                    }
                    var skillNow = _casterJob ? WrenCasters.Skill(state.Self.Qualities) : WrenOffice.Skill(session, WrenScenario.Armor);
                    var safe = tool == foolproof;
                    var work = face!.Workmanship!.Value;
                    var bagWork = _casterJob ? rend.Workmanship : peridot.Workmanship;
                    var odds = safe ? 1.0 : WrenCasters.Chance(skillNow ?? 0, work, bagWork);
                    if (!safe && (skillNow is not > 0 || !(odds > 0)))
                    {
                        log.Warn("wren", "Tinkering chance unread, returning the spare unchanged");
                        _checked = true;
                        return null;
                    }
                    var material = _casterJob ? RendBag.Name : safe ? "Foolproof Peridot" : "Peridot";
                    var name = state.Objects.TryGet(item, out var equipment) ? equipment.Name : null;
                    if (equipment?.MaterialType is > 0 and var type && session.MaterialName(type) is { Length: > 0 } prefix &&
                        name?.Contains(prefix, StringComparison.OrdinalIgnoreCase) == false) name = $"{prefix} {name}";
                    var roll = new WrenHistory.Roll(session.Clock.Time.GetUtcNow(), item, name ?? $"0x{item:X8}",
                        work, material, safe ? null : bagWork, skillNow, odds, "unconfirmed",
                        AutoWcid: _casterJob || risk == "spare" ? equipment?.Weenie.WeenieClassId ?? 0 : 0);
                    if (!WrenHistory.Begin(qwinnie, roll))
                    {
                        log.Warn("wren", "Cannot record a new attempt, returning the item without another roll");
                        _checked = true;
                        return null;
                    }
                    log.Info("wren", FormattableString.Invariant($"{material} on {item:X8} after buffs: {odds:P2} at skill {skillNow}, item {work}, bag {roll.BagWork:R}"));
                    _chatMark = state.Chat.Total;
                    _material = tool;
                    WrenOffice.Publish(key, "started");
                    _until = now + 30;
                    _inspection = null;
                    _recipe = session.Actions.UseRecipe(tool, item);
                    return null;
                }
            }
            _recipe = null;
            _ordinary = null;
            if (WrenOffice.Read(key) is not null)
            {
                WrenHistory.Resolve(qwinnie, item, destroyed: false, face);
                if ((_casterJob || risk == "spare") && face is { Success: true } && face.Guid == item &&
                    face.Int(171) is > 0 and < WrenFollowups.Limit && now - _jobStarted < 80)
                {
                    if (Follow(session, now, face, stock) is { } action) return action;
                    if (!_checked) return null;
                }
            }
            _checked = true;
            log.Info("wren", $"returning item {item:X8}, imbue={face?.Int(179)}");
        }
        return Return(session, now, qwinnie, item);
    }

    private ActionHandle? Follow(IGameSessionView session, double now, Appraisal face, List<WrenStorage.Bag> stock)
    {
        _checked = true;
        var state = session.State;
        var inv = state.Self.Inventory;
        if (!inv.ListsComplete || inv.TryGetEquipped(_crafting, out _) || !state.Objects.TryGet(_crafting, out var item) ||
            face.Workmanship is not { } work || face.Int(171) is not { } used || RareItems.Is(item) ||
            GearScore.Attuned(face) || GearScore.Bonded(face) || VendorStock.Retained(item, face)) return null;
        var history = WrenHistory.Read(_craftOwner);
        if (history == null) return null;
        var prior = history.Where(r => r.Target == _crafting).ToArray();
        var wcid = item.Weenie.WeenieClassId;
        var survival = WrenHistory.Survival(prior, wcid, work, used, _casterJob);
        if (survival < WrenFollowups.SurvivalFloor) return null;
        if (_casterJob
            ? (item.ItemType & SelfEquipJudge.CasterType) == 0 || !WarFactor.Rends(face, _element)
            : !WornPiece.HasPeridot(face.Ints) || !WrenFollowups.SteelTarget(item.ItemType, item.Weenie.ValidLocations, face))
            return null;

        // Refit once when moving from Weapon to Magic Item Tinkering. Koji's weapon
        // profile already supplies Focus. Never infer the new skill from the imbue.
        var skillId = _casterJob ? WrenScenario.MagicItem : WrenScenario.Armor;
        if (!_preparedFollowups)
        {
            _preparedFollowups = true;
            if (_casterJob) _triedArmor.Clear();
        }
        _checked = false;
        if (!_buffs.Ready(session, _crafting, now, _casterJob ? BuffBotWire.WeaponTinkering : BuffBotWire.ArmorTinkering,
            out var request)) return request;
        if (now < _wearAfter) return null;
        if (Dress(session, now, skillId, WrenArmor.Roster()) is { } change) return change;
        _checked = true;
        if (WrenOffice.Skill(session, skillId) is not { } skill) return null;
        int? armor = _casterJob ? null : ArmourBase.Level(face);
        var bonus = _casterJob && face.Int(SelfEquipJudge.DamageTypeInt) == _element
            ? WrenGreen.Bonus(face, CasterFold.None) : null;
        var mana = _casterJob ? WrenFollowups.ManaBonus(face) : 0;
        var casting = _casterJob ? WrenFollowups.ReadCasting(_craftOwner, _crafting, _element) : null;
        var available = WrenFollowups.Available(stock, WrenGreen.Read(_craftOwner, state.Self.Guid), history, _crafting);
        var plan = WrenFollowups.Choose(available, skill, work, used, survival, armor, bonus, mana, casting);
        if (plan == null)
        {
            log.Info("wren", FormattableString.Invariant($"Stopping {_crafting:X8} at {used} tinks, no worthwhile series with available bags at skill {skill} and {WrenFollowups.SurvivalFloor:P0} minimum survival"));
            return null;
        }
        var bag = plan.First;
        var material = bag.Material.Name;
        var roll = new WrenHistory.Roll(session.Clock.Time.GetUtcNow(), _crafting, prior[0].Item, work, material,
            bag.Workmanship, skill, plan.Chance, "unconfirmed", Slot: used + 1, AutoWcid: wcid,
            ExpectedFire: material == WrenGreen.Material && _element == WrenCasters.Fire ? bonus + 1 : null,
            ExpectedBludgeon: material == WrenGreen.Material && _element == WrenCasters.Bludgeon ? bonus + 1 : null,
            ExpectedArmor: material == WrenFollowups.Steel ? armor + WrenFollowups.ArmorGain : null,
            ExpectedMana: material == WrenFollowups.Opal ? mana + 1 : null,
            PlannedThrough: used + plan.Count, SeriesSurvival: plan.Survival);
        if (WrenOffice.Read("job") != _activeJob || !WrenFollowups.StillSafe(session, roll, bag.Guid) ||
            !WrenHistory.Begin(_craftOwner, roll)) return null;
        log.Info("wren", FormattableString.Invariant($"{material} #{roll.Slot} on {_crafting:X8}: {plan.Chance:P3} at skill {skill}, bag {bag.Guid:X8} WM {bag.Workmanship:R}, planning {plan.Count} more including this one, combined survival {plan.Survival:P3}, expected gain {plan.Expected - 1:P3}"));
        _ordinary = roll;
        _checked = false;
        _chatMark = state.Chat.Total;
        _material = bag.Guid;
        _until = now + 30;
        _inspection = null;
        _recipe = session.Actions.UseRecipe(_material, _crafting);
        return null;
    }

    private ActionHandle? Return(IGameSessionView session, double now, uint qwinnie, uint item)
    {
        if (now < _returnAfter || !session.State.Objects.TryGet(qwinnie, out var receiver) || receiver.Name != "Qwinnie") return null;
        _returnAfter = now + 3;
        return session.Actions.Give(qwinnie, item, 1);
    }

    private ActionHandle? GreenStep(IGameSessionView session, double now, Appraisal? face)
    {
        var state = session.State;
        _recipe = null;
        _green = null;
        if (face != null && WrenGreen.Read(_craftOwner, state.Self.Guid) is { } order &&
            order.Target == _crafting && order.Matches(state, face) && !state.Self.Inventory.TryGetEquipped(_crafting, out _))
        {
            // A fresh Identify also reconciles a success that arrived during a disconnect.
            WrenHistory.Resolve(_craftOwner, _crafting, false, face);
            var slot = order.Next(face, CasterFold.None);
            if (slot != 0 && now - _jobStarted < 80)
            {
                // Koji's existing weapon profile supplies Focus. Only live Magic Item Tinkering counts.
                if (!_buffs.Ready(session, _crafting, now, BuffBotWire.WeaponTinkering, out var request)) return request;
                if (now < _wearAfter) return null;
                if (Dress(session, now, WrenScenario.MagicItem, WrenArmor.Roster()) is { } change) return change;
                if (order.Plan(session, face, slot) is { } roll && WrenOffice.Read("job") == _activeJob &&
                    WrenHistory.Begin(_craftOwner, roll))
                {
                    _green = (order, face, roll);
                    _chatMark = state.Chat.Total;
                    _material = order.Bag(slot);
                    _until = now + 30;
                    _inspection = null;
                    log.Info("wren", FormattableString.Invariant($"Green Garnet #{slot} on {_crafting:X8}: {roll.Chance:P2} at Magic Item Tinkering {roll.Skill}, bag {_material:X8} WM {roll.BagWork:R}"));
                    _recipe = session.Actions.UseRecipe(_material, _crafting);
                    return null;
                }
                log.Warn("wren", $"Green Garnet #{slot} stopped on {_crafting:X8}, check stock, skill and history");
            }
        }
        _checked = true;
        log.Info("wren", $"returning {_crafting:X8} after Green Garnet check, tinks={face?.Int(171)}, elemental={face?.Float(AppraisalIds.ElementalDamageMod)}");
        return null;
    }

    // Equip only Wren's registered work clothes. Her live skill, including effects
    // that actually activated, remains the only input to the rending safety check.
    internal ActionHandle? Dress(IGameSessionView session, double now, uint skill, IReadOnlyList<WrenArmor.Piece> roster)
    {
        var state = session.State;
        var inv = state.Self.Inventory;
        var wardrobe = Wardrobe.For(state);
        var skills = new QualitiesSkills(state.Self.Qualities);
        uint slots = 0, coverage = 0;
        var available = new List<WrenArmor.Piece>();
        foreach (var worn in SelfEquipJudge.Worn(state))
        {
            if (!wardrobe.IsPinned(worn.Guid) && roster.Any(p => p.Id == worn.Guid)) continue;
            slots |= worn.Location;
            coverage |= worn.Coverage;
        }
        foreach (var p in roster)
        {
            if (!inv.Contains(p.Id) || !state.Objects.TryGet(p.Id, out var item) || item.Weenie.WeenieClassId != p.Wcid) continue;
            if (!session.TryGetAppraisal(p.Id, out var face))
            {
                if (_inspectedArmor.Add(p.Id)) return session.Actions.Identify(p.Id);
                continue;
            }
            if (WrenArmor.Wearable(item, face, skills) is { } read)
                available.Add(read);
        }

        var outfit = WrenArmor.Outfit(available, skill, slots, coverage);
        foreach (var piece in roster)
        {
            if (wardrobe.IsPinned(piece.Id) || !inv.TryGetEquipped(piece.Id, out _) || outfit.Any(p => p.Id == piece.Id) ||
                !state.Objects.TryGet(piece.Id, out var item) || item.Weenie.WeenieClassId != piece.Wcid || !_triedArmor.Add(piece.Id)) continue;
            _wearAfter = now + 1;
            return session.Actions.MoveToPack(piece.Id, source: ActionSource.Automation);
        }
        foreach (var piece in outfit)
        {
            if (inv.TryGetEquipped(piece.Id, out _) || !_triedArmor.Add(piece.Id)) continue;
            _putAway = true;
            _wearAfter = now + 1;
            log.Info("wren", $"wearing 0x{piece.Id:X8} for tinkering skill {skill}");
            return Wardrobe.Send(session, new WieldRequest(piece.Id) { Location = piece.Location }, new WieldResult());
        }
        return null;
    }

    internal delegate IEnumerable<ActionHandle?> Retrieve(int number, Action<uint> received);

    internal static IEnumerable<ActionHandle?> Visit(IGameSessionView session, HuntingGround ground, Action<string> note, Retrieve? retrieve = null)
    {
        var state = session.State;
        if (!WrenOffice.Paired(state) || !uint.TryParse(WrenOffice.Read("ready"), out var wren) ||
            !WrenOffice.Verified(state, wren) || !state.Objects.TryGet(wren, out var monarch) ||
            monarch.Position is not { } at || !BuffBotRule.AtPost(at)) yield break;

        var inv = state.Self.Inventory;
        var goals = SalvageGoals.For(state);
        var gaveWhite = false;
        var held = new List<uint>();
        GearInventory.Collect(state, held);
        foreach (var id in held)
        {
            if (!state.Objects.TryGet(id, out var o) || !goals.StoresBag(o)) continue;
            yield return session.Actions.Give(wren, id, 1, ActionSource.Automation);
            if (inv.Contains(id)) break;
            gaveWhite |= o.Weenie.WeenieClassId == WrenCasters.White.BagWcid;
        }

        if (string.IsNullOrEmpty(WrenOffice.Read("job")))
        {
            foreach (var action in WrenArmor.Deposit(session, wren, ground)) yield return action;
            if (string.IsNullOrEmpty(WrenOffice.Read("job")))
                foreach (var action in WrenCasters.Deposit(session, wren, ground)) yield return action;
        }
        foreach (var action in AwaitFirstBludgeonOffer(session, gaveWhite)) yield return action;
        foreach (var action in Service(session, wren, allowCaster: true, note, retrieve, ground)) yield return action;
    }

    // The last Give can finish on Qwinnie's client before Wren sees the bag or spare. Give
    // her one short chance to publish the matching offer before considering another job.
    internal static IEnumerable<ActionHandle?> AwaitFirstBludgeonOffer(IGameSessionView session, bool gaveWhite)
    {
        var state = session.State;
        if (!string.IsNullOrEmpty(WrenOffice.Read("job")) ||
            (!gaveWhite && WrenOffice.Read("bags")?.Split('\n').Any(line =>
                line.StartsWith(FormattableString.Invariant($"{WrenCasters.White.Id} "), StringComparison.Ordinal)) != true) ||
            !WrenCasters.Best(WrenCasters.Roster()).Any(c => c.Element == WrenCasters.Bludgeon && !state.Self.Inventory.Contains(c.Id) &&
                WrenOffice.Read(WrenCasters.Attempt(state.Self.Guid, c.Id)) is null) ||
            !WrenCasters.HasUsable(state, 0, WrenCasters.Bludgeon) ||
            WrenCasters.HasUsable(state, 0, WrenCasters.Bludgeon, requireRend: true)) yield break;

        var until = session.Clock.Now + 2;
        var poll = session.Clock.Now;
        while (session.Clock.Now < until)
        {
            if (session.Clock.Now >= poll)
            {
                if (!string.IsNullOrEmpty(WrenOffice.Read("job")) ||
                    WrenCasters.Requested(state)?.Element == WrenCasters.Bludgeon) yield break;
                poll = session.Clock.Now + 0.1;
            }
            yield return null;
        }
    }

    // A bank number is only a planning ID. Never send it to Wren or use it as an attempt ID.
    private static BankedPiece? BankSpare(GameState state, GearKeepPiece p)
    {
        if (p.Piece.Place != ArmourPlace.Koji || !p.Held || !p.IsSpare || p.Peridot is not { WorthDoing: true } gain ||
            !state.Policy.BanksWithBuffBot || !WrenOffice.Paired(state) ||
            !GearKeepMemory.For(state).Acts(OutfitScoreDesk.For(state).KeepMode) ||
            GearKeepMemory.For(state).Released.Contains(p.Guid) || Wardrobe.For(state).IsPinned(p.Guid) ||
            ArmourSetMemory.For(state).Plan.At(ArmourPlace.Koji).Any(w => w.BankNumber == p.Piece.BankNumber) ||
            BankBook.Shared.Find(p.Piece.BankNumber) is not { Whole: true } bank || bank.Guid != p.Guid ||
            !SameArmor(p.Piece.Piece, bank.Candidate()) || p.Piece.Piece.Appraisal is not { } face ||
            face.Workmanship != gain.Work || !WearableNow(state, face)) return null;
        var load = LootContext.Of(state);
        return GearKeep.TakesBack(PackView.ReceiveRoom(state), state.Self.Inventory.Burden is null ? null : load.Burden,
            load.Capacity, bank.Burden, out _) ? bank : null;
    }

    private static bool SameArmor(GearCandidate planned, GearCandidate actual) =>
        planned.Name == actual.Name && planned.ItemType == actual.ItemType && planned.Coverage == actual.Coverage &&
        planned.ValidLocations == actual.ValidLocations && planned.Appraisal is { } a && actual.Appraisal is { } b &&
        PeridotUpgrade.Eligible(a) && PeridotUpgrade.Eligible(b) && a.Workmanship == b.Workmanship && a.ArmorLevel == b.ArmorLevel &&
        a.Int(AppraisalIds.ArcaneLore) == b.Int(AppraisalIds.ArcaneLore) && a.WieldRequirements.SequenceEqual(b.WieldRequirements) &&
        a.Spells.Order().SequenceEqual(b.Spells.Order()) &&
        Enumerable.Range(13, 7).All(id => a.Float((uint)id) == b.Float((uint)id)); // ACE ArmorModVs protections

    internal static bool BankUpgradeDue(GameState state, GearKeepPlan plan) =>
        !plan.Report && WrenOffice.Paired(state) && string.IsNullOrEmpty(WrenOffice.Read("job")) &&
        uint.TryParse(WrenOffice.Read("ready"), out var wren) && WrenOffice.Verified(state, wren) &&
        BestSpare(plan.Pieces, WrenOffice.Read("offer"), p => BankSpare(state, p) != null, null) != 0;

    internal static uint BestSpare(IEnumerable<GearKeepPiece> pieces, string? offer,
        Func<GearKeepPiece, bool> available, Action<string>? note)
    {
        if (offer?.Split(' ') is not ["spare", var skillText, var bagText] ||
            !int.TryParse(skillText, CultureInfo.InvariantCulture, out var skill) || skill <= 0 ||
            !float.TryParse(bagText, NumberStyles.Float, CultureInfo.InvariantCulture, out var bag)) return 0;

        var spares = pieces.Where(p => p.Held && p.IsSpare).ToList();
        var upgrades = spares.Where(p => p.Peridot is { WorthDoing: true }).ToList();
        var best = upgrades.Where(available)
            .Select(p => (Piece: p, Chance: WrenCasters.Chance(skill, p.Peridot!.Work, bag)))
            .Where(x => x.Chance > 0)
            .OrderByDescending(x => x.Chance * x.Piece.Peridot!.Gain)
            .ThenByDescending(x => x.Chance).ThenBy(x => x.Piece.Guid).FirstOrDefault();
        if (best.Piece?.Peridot is not { } gain)
        {
            note?.Invoke($"Peridot skipped. {spares.Count} kept spares, {upgrades.Count} projected outfit upgrades, none available for a roll.");
            return 0;
        }
        note?.Invoke(FormattableString.Invariant($"Peridot on {best.Piece.Piece}: {gain.Profile} +{gain.Gain:0.###} equipment points if worn, {best.Chance:P2} at Armor Tinkering {skill} with bag {bag:R}, expected +{best.Chance * gain.Gain:0.###}."));
        return best.Piece.Guid;
    }

    internal static IEnumerable<ActionHandle?> Service(IGameSessionView session, uint wren, bool allowCaster, Action<string>? note = null, Retrieve? retrieve = null, HuntingGround? ground = null)
    {
        var state = session.State;
        var inv = state.Self.Inventory;
        var wardrobe = Wardrobe.For(state);
        var offer = WrenOffice.Read("offer");
        var job = WrenOffice.Read("job");
        uint item = 0, slot = 0;
        var review = Guid.Empty;
        WrenCasters.Candidate? reviewing = null;
        var declined = new HashSet<uint>();
        void Request(WrenCasters.Candidate next)
        {
            reviewing = next;
            item = next.Id;
            var mode = next.Element == WrenCasters.Bludgeon ? "bludgeon" : "fire";
            review = WrenFollowups.PublishCasting(state, item, next.Element);
            WrenOffice.Publish("defer", "");
            job = FormattableString.Invariant($"{state.Self.Guid} {item} {mode}");
            WrenOffice.Publish("job", job);
        }
        var resumed = !string.IsNullOrEmpty(job);
        var green = allowCaster && !resumed && WrenOffice.Paired(state) && WrenOffice.Verified(state, wren)
            ? WrenGreen.Read(state.Self.Guid, wren) : null;
        if (green != null && inv.Contains(green.Target) && !wardrobe.IsPinned(green.Target) &&
            WrenHistory.Read(state.Self.Guid)?.LastOrDefault(r => r.Target == green.Target) is { Outcome: "success", Slot: < 3 })
        {
            var check = session.Actions.Identify(green.Target);
            yield return check;
            if (check.Result?.Appraisal is { } a && green.Matches(state, a) && inv.Contains(green.Target) &&
                green.Supplied(WrenOffice.Read("bags"), green.Next(a, CasterFold.Of(state))) &&
                !wardrobe.IsPinned(green.Target) && string.IsNullOrEmpty(WrenOffice.Read("job")) &&
                (!inv.TryGetEquipped(green.Target, out var worn) ||
                    (worn.Location == SelfEquipJudge.Held && WrenCasters.HasUsable(state, green.Target, WrenCasters.Fire))))
            {
                item = green.Target;
                slot = worn.Location;
            }
        }
        if (resumed)
        {
            if (job!.Split(' ') is not [var owner, var target, var risk] || !uint.TryParse(owner, out var guid) ||
                guid != state.Self.Guid || !uint.TryParse(target, out item) || item == 0) yield break;
            if (risk == "green-worn") slot = SelfEquipJudge.Held;
            else uint.TryParse(risk, out slot);
        }
        else if (item != 0)
        {
            var mode = slot == 0 ? "green" : "green-worn";
            job = FormattableString.Invariant($"{state.Self.Guid} {item} {mode}");
            WrenOffice.Publish("job", job);
            if (slot != 0) yield return session.Actions.MoveToPack(item);
            if (inv.Contains(item) && !inv.TryGetEquipped(item, out _) && !wardrobe.IsPinned(item) &&
                WrenOffice.Read("job") == job && WrenGreen.Read(state.Self.Guid, wren) == green)
            {
                note?.Invoke($"Giving 0x{item:X8} to Wren for the authorized Green Garnet improvements.");
                yield return session.Actions.Give(wren, item, 1, ActionSource.Automation);
            }
        }
        else
        {
            var next = allowCaster && WrenCasters.Active(state) ? WrenCasters.Requested(state) : null;
            if (next == null || WrenCasters.HasUsable(state, next.Id, next.Element, requireRend: true))
            {
                if (offer == "safe")
                {
                    foreach (var worn in inv.Equipped)
                    {
                        if (wardrobe.IsPinned(worn.Guid) || !session.TryGetAppraisal(worn.Guid, out var a) || !WearableNow(state, a) ||
                            WrenOffice.Read(WrenCasters.Attempt(state.Self.Guid, worn.Guid)) != null) continue;
                        item = worn.Guid;
                        slot = worn.Location;
                        break;
                    }
                }
                else if (offer?.StartsWith("spare ", StringComparison.Ordinal) != true)
                    note?.Invoke("Peridot skipped. Wren has no active armor offer.");
                else if (GearKeepMemory.For(state) is { Plan: { Report: false } plan } keep)
                {
                    bool Available(uint id, int work) => !keep.Released.Contains(id) && inv.Contains(id) &&
                        !inv.TryGetEquipped(id, out _) && !wardrobe.IsPinned(id) &&
                        state.Objects.TryGet(id, out var piece) && !WrenArmor.Held(state, piece) &&
                        session.TryGetAppraisal(id, out var a) && WearableNow(state, a) && a.Workmanship == work &&
                        WrenOffice.Read(WrenCasters.Attempt(state.Self.Guid, id)) == null;

                    var winner = BestSpare(plan.Pieces, offer, p => p.Piece.Place == ArmourPlace.Pack
                        ? Available(p.Guid, p.Peridot!.Work)
                        : retrieve != null && BankSpare(state, p) != null, note);
                    if (plan.Of(winner) is { Piece.Place: ArmourPlace.Koji } stored)
                    {
                        var bank = BankSpare(state, stored);
                        if (bank == null || retrieve == null || !WrenOffice.Verified(state, wren) ||
                            !string.IsNullOrEmpty(WrenOffice.Read("job"))) yield break;

                        uint arrived = 0;
                        foreach (var h in retrieve(bank.Number, id => arrived = id)) yield return h;
                        if (arrived == 0 || !inv.Contains(arrived) || BankBook.Shared.Find(bank.Number) != null)
                        {
                            note?.Invoke($"Peridot skipped. No confirmed return of Koji's #{bank.Number}.");
                            yield break;
                        }
                        // The plan weighed a bank number. Until the next search the sale must hold the real item,
                        // even if an earlier visit had already weighed that GUID before banking it.
                        keep.Weighed.Remove(arrived);
                        var check = session.Actions.Identify(arrived, ActionSource.Automation);
                        yield return check;
                        if (check.Result?.Appraisal is not { Success: true } fresh ||
                            !state.Objects.TryGet(arrived, out var returned) || returned.Weenie.WeenieClassId != bank.Wcid ||
                            !SameArmor(stored.Piece.Piece, SelfEquipJudge.CandidateOf(returned, fresh)) ||
                            !Available(arrived, stored.Peridot!.Work) || keep.Plan != plan || keep.Released.Contains(winner) ||
                            wardrobe.IsPinned(winner) || !keep.Acts(OutfitScoreDesk.For(state).KeepMode) ||
                            !WrenOffice.Verified(state, wren) || WrenOffice.Read("ready") != wren.ToString(CultureInfo.InvariantCulture) ||
                            WrenOffice.Read("offer") != offer || !string.IsNullOrEmpty(WrenOffice.Read("job")))
                        {
                            note?.Invoke($"Peridot skipped. Koji's #{bank.Number} or the workshop changed during retrieval.");
                            yield break;
                        }
                        item = arrived;
                    }
                    else item = winner;
                }
                else note?.Invoke("Peridot skipped. No active gear review.");
            }
            else note?.Invoke("Peridot deferred for a missing usable rending caster.");

            if (item == 0)
            {
                if (next == null) yield break;
                Request(next);
            }
            else
            {
                var mode = slot == 0 ? "spare" : slot.ToString(CultureInfo.InvariantCulture);
                job = FormattableString.Invariant($"{state.Self.Guid} {item} {mode}");
                WrenOffice.Publish("job", job);
                if (slot != 0) yield return session.Actions.MoveToPack(item);
                if (inv.Contains(item) && !inv.TryGetEquipped(item, out _) && !wardrobe.IsPinned(item))
                    yield return session.Actions.Give(wren, item, 1, ActionSource.Automation);
            }
        }

        var until = session.Clock.Now + 100;
        var poll = session.Clock.Now;
        while (!inv.Contains(item))
        {
            if (session.Clock.Now >= poll)
            {
                if (WrenOffice.Read("job") != job) yield break;
                if (WrenOffice.Read("lost") == job)
                {
                    WrenCasters.Remove(item);
                    WrenOffice.Publish("job", "");
                    note?.Invoke($"Wren confirmed the loss of 0x{item:X8} during tinkering. The job is closed.");
                    yield break;
                }
                if (allowCaster && slot == 0 && WrenOffice.Read("defer") == job)
                {
                    WrenOffice.Publish("job", "");
                    // A hard caster can wait for skill without blocking an armor job.
                    foreach (var action in Service(session, wren, allowCaster: false, note, retrieve, ground)) yield return action;
                    yield break;
                }
                if (reviewing != null && WrenCasterReview.Read(review, item) is { } preview)
                {
                    var accept = preview.Approve(state, reviewing, ground, out var why);
                    note?.Invoke(FormattableString.Invariant($"Caster 0x{item:X8} {(accept ? "approved" : "skipped")}, {preview.Green} Green Garnet, {preview.Opal} Opal at Magic Item Tinkering {preview.Skill} ({preview.Survival:P2} survival). {why}"));
                    if (WrenOffice.Read("job") != job) yield break;
                    if (accept)
                    {
                        WrenOffice.Publish(WrenCasterReview.Approval, preview.Ticket.ToString());
                        reviewing = null;
                    }
                    else
                    {
                        declined.Add(item);
                        var other = WrenCasters.Best(WrenCasters.Roster()).FirstOrDefault(c =>
                            preview.Alternatives.Contains(c.Id) && !declined.Contains(c.Id) && !inv.Contains(c.Id) &&
                            WrenOffice.Read(WrenCasters.Attempt(state.Self.Guid, c.Id)) == null &&
                            WrenCasters.HasUsable(state, c.Id, c.Element));
                        if (other == null || session.Clock.Now >= until - 30)
                        {
                            WrenOffice.Publish("job", "");
                            yield break;
                        }
                        Request(other);
                    }
                }
                poll = session.Clock.Now + 1;
            }
            // Only the visit that requested a transfer waits for it. Keep an unresolved record
            // so Wren can still return the item and the next visit can reconcile it without another timeout.
            if (resumed || session.Clock.Now >= until)
            {
                note?.Invoke(resumed
                    ? $"Wren has no result yet for 0x{item:X8}. Continuing without waiting again."
                    : $"Wren has not returned 0x{item:X8} within the visit. Keeping the request open for a late return.");
                yield break;
            }
            yield return null;
        }
        if (WrenOffice.Read("job") == job)
        {
            WrenCasters.Remove(item);
            WrenArmor.Remove(item);
            yield return session.Actions.Identify(item);
            if (slot == 0 && session.TryGetAppraisal(item, out var returned) && WornPiece.HasPeridot(returned.Ints) &&
                state.Objects.TryGet(item, out var upgraded) && OutfitScoreDesk.For(state).FieldMode == GearJudgeMode.On)
                OutfitField.For(state).Mark(item, upgraded.Name ?? "imbued armor");
            if (slot != 0 && !inv.TryGetEquipped(item, out _))
                foreach (var action in Wardrobe.PutOn(session, new WieldRequest(item) { Location = slot }, new WieldResult()))
                    yield return action;
            if (WrenOffice.Read("job") == job) WrenOffice.Publish("job", "");
        }
    }
}
