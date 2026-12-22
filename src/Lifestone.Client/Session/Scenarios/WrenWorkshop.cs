using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Grounds;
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
    private double _until, _returnAfter;
    private IdentifyHandle? _inspection;
    private ActionHandle? _recipe;
    private uint? _answered;
    private long _chatMark;
    private uint _material;
    private double _jobStarted;
    private string? _offer;
    private uint? _fireOffer;
    private bool? _packReady;
    private bool _fireJob;
    private int _work;

    private static bool SafeRoll(GameState state, uint target, uint bag, int work)
    {
        var inventory = state.Self.Inventory;
        return inventory.Contains(bag) && inventory.Contains(target) && !inventory.TryGetEquipped(target, out _) &&
            state.Objects.TryGet(bag, out var o) && o.Weenie.WeenieClassId == WrenCasters.Red.BagWcid &&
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

    private static bool Eligible(Appraisal a) => a.Success && a.ArmorLevel is > 0 && a.Workmanship is > 0 &&
        (a.Int(114) ?? 0) == 0 && (a.Int(171) ?? 0) == 0 && (a.Int(179) ?? 0) == 0;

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
        stock.OrderBy(b => b.Guid).Select(b => FormattableString.Invariant($"{b.Material.Id} {b.Guid}")));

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
        var peridot = stock.Where(b => b.Material == Peridot).OrderByDescending(b => b.Workmanship)
            .ThenBy(b => b.Guid).FirstOrDefault().Guid;
        var red = stock.Where(b => b.Material == WrenCasters.Red && b.Workmanship > 0)
            .OrderByDescending(b => b.Workmanship).ThenBy(b => b.Guid).FirstOrDefault();
        var bags = Manifest(stock);
        if (_bags != bags)
        {
            WrenOffice.Publish("bags", bags);
            _bags = bags;
        }
        var offer = !WrenBuffs.InReach(state) ? "none" : foolproof != 0 ? "safe" : peridot != 0 ? "spare" : "none";
        if (_offer != offer)
        {
            WrenOffice.Publish("offer", offer);
            _offer = offer;
        }

        if (_recipe != null && state.PendingConfirmation is { Type: 5 } prompt && prompt.Context != _answered)
        {
            _answered = prompt.Context;
            return session.Actions.RespondToConfirmation(5, prompt.Context, now < _until && inv.Contains(_crafting) &&
                (!_fireJob || SafeRoll(state, _crafting, _material, _work)));
        }
        if (_recipe != null && now < _until)
        {
            // A dialog can end the initial Use before the actual recipe runs.
            if (!inv.Contains(_crafting) && !inv.Contains(_material) &&
                QuestReads.Since(state.Chat, _chatMark).Any(l => string.IsNullOrEmpty(l.Sender) &&
                    l.Text.Contains("destroy the target", StringComparison.OrdinalIgnoreCase)))
            {
                log.Info("wren", $"tinkering failed on spare {_crafting:X8}");
                WrenOffice.Publish("lost", _activeJob!);
                _recipe = null;
                _until = 0;
            }
            else if (inv.Contains(_material) || !_recipe.IsCompleted) return null;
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
            var available = red.Guid == 0 ? null : WrenCasters.Roster().Where(c => inv.Contains(c.Id)).ToList();
            var best = available?.FirstOrDefault(c => SafeRoll(state, c.Id, red.Guid, c.Work))
                ?? available?.MinBy(c => c.Work);
            var next = WrenBuffs.InReach(state) && packReady ? best?.Id ?? 0 : 0;
            if (next != _fireOffer)
            {
                WrenOffice.Publish("fire-next", next.ToString(CultureInfo.InvariantCulture));
                _fireOffer = next;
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
            _fireJob = risk == "fire";
            _checked = false;
            _triedArmor.Clear();
            _inspectedArmor.Clear();
            _inspection = null;
            _recipe = null;
            _until = 0;
        }
        if (risk is "fire" or "return" && !WrenCasters.Roster().Any(c => c.Id == item)) return null;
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
        else if (risk == "return") _checked = true;
        else if (WrenArmor.Roster().Any(p => p.Id == item)) return null; // never a recipe target
        if (!_checked)
        {
            if (_inspection == null) return _inspection = session.Actions.Identify(item);
            if (!_inspection.IsCompleted) return null;
            var face = _inspection.Result?.Appraisal;
            var candidate = _fireJob ? WrenCasters.Roster().FirstOrDefault(c => c.Id == item) : null;
            var valid = face != null && (_fireJob
                ? candidate != null && WrenCasters.Untouched(face) && face.Workmanship == candidate.Work &&
                    state.Objects.TryGet(item, out var caster) && caster.Weenie.WeenieClassId == candidate.Wcid &&
                    (caster.ItemType & SelfEquipJudge.CasterType) != 0 && !inv.TryGetEquipped(item, out _)
                : Eligible(face));
            if (_recipe == null && valid && WrenOffice.Read(key) == null)
            {
                var tool = _fireJob ? red.Guid : risk == "spare" ? peridot : foolproof;
                if (tool != 0 && state.Objects.TryGet(tool, out var source) &&
                    (_fireJob ? source.Weenie.WeenieClassId == WrenCasters.Red.BagWcid : Allowed(source.Weenie.WeenieClassId, risk == "spare")))
                {
                    if (!_buffs.Ready(session, item, now, _fireJob ? BuffBotWire.WeaponTinkering : BuffBotWire.ArmorTinkering, out var request))
                    {
                        if (now - _jobStarted < 65) return request;
                        if (_fireJob)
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
                        if (Dress(session, now, _fireJob ? WrenScenario.Weapon : WrenScenario.Armor, WrenArmor.Roster()) is { } change)
                            return change;
                    }
                    if (_fireJob)
                    {
                        _work = candidate!.Work;
                        if (!SafeRoll(state, item, tool, _work))
                        {
                            log.Info("wren", $"Fire Rending deferred on {item:X8}, below 25% with Weapon Tinkering {WrenCasters.Skill(state.Self.Qualities)}");
                            WrenOffice.Publish("defer", job);
                            return null;
                        }
                    }
                    _chatMark = state.Chat.Total;
                    _material = tool;
                    WrenOffice.Publish(key, "started");
                    _until = now + 30;
                    _inspection = null;
                    _recipe = session.Actions.UseRecipe(tool, item);
                    return null;
                }
            }
            _checked = true;
            _recipe = null;
            log.Info("wren", $"returning item {item:X8}, imbue={face?.Int(179)}");
        }
        if (now < _returnAfter || !state.Objects.TryGet(qwinnie, out var receiver) || receiver.Name != "Qwinnie") return null;
        _returnAfter = now + 3;
        return session.Actions.Give(qwinnie, item, 1);
    }

    // Equip only Wren's registered work clothes. Her live skill, including effects
    // that actually activated, remains the only input to the Red Garnet safety check.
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

    internal static IEnumerable<ActionHandle?> Visit(IGameSessionView session, HuntingGround ground)
    {
        var state = session.State;
        if (!WrenOffice.Paired(state) || !uint.TryParse(WrenOffice.Read("ready"), out var wren) ||
            !WrenOffice.Verified(state, wren) || !state.Objects.TryGet(wren, out var monarch) ||
            monarch.Position is not { } at || !BuffBotRule.AtPost(at)) yield break;

        var inv = state.Self.Inventory;
        var goals = SalvageGoals.For(state);
        var held = new List<uint>();
        GearInventory.Collect(state, held);
        foreach (var id in held)
        {
            if (!state.Objects.TryGet(id, out var o) || !goals.StoresBag(o)) continue;
            yield return session.Actions.Give(wren, id, 1, ActionSource.Automation);
            if (inv.Contains(id)) break;
        }

        if (string.IsNullOrEmpty(WrenOffice.Read("job")))
        {
            foreach (var action in WrenArmor.Deposit(session, wren, ground)) yield return action;
            if (string.IsNullOrEmpty(WrenOffice.Read("job")))
                foreach (var action in WrenCasters.Deposit(session, wren, ground)) yield return action;
        }
        foreach (var action in Service(session, wren, allowFire: true)) yield return action;
    }

    private static IEnumerable<ActionHandle?> Service(IGameSessionView session, uint wren, bool allowFire)
    {
        var state = session.State;
        var inv = state.Self.Inventory;
        var wardrobe = Wardrobe.For(state);
        var offer = WrenOffice.Read("offer");
        var job = WrenOffice.Read("job");
        uint item = 0, slot = 0;
        if (job?.Split(' ') is [var owner, var target, var risk] && uint.TryParse(owner, out var guid) && guid == state.Self.Guid &&
            uint.TryParse(target, out item))
        {
            uint.TryParse(risk, out slot);
        }
        else if (allowFire && WrenCasters.Active(state) && uint.TryParse(WrenOffice.Read("fire-next"), out var next) && next != 0 &&
            WrenCasters.Roster().Any(c => c.Id == next) && !inv.Contains(next) && WrenCasters.HasUsableFire(state, next))
        {
            item = next;
            WrenOffice.Publish("defer", "");
            WrenOffice.Publish("job", FormattableString.Invariant($"{state.Self.Guid} {item} fire"));
        }
        else
        {
            if (offer == "safe")
            {
                foreach (var worn in inv.Equipped)
                {
                    if (wardrobe.IsPinned(worn.Guid) || !session.TryGetAppraisal(worn.Guid, out var a) || !Eligible(a)) continue;
                    item = worn.Guid;
                    slot = worn.Location;
                    break;
                }
            }
            else if (offer == "spare" && GearKeepMemory.For(state).Plan is { Report: false } plan)
            {
                item = plan.Pieces.Where(p => p.Reason == GearKeepReason.Spare && p.Held &&
                    inv.Contains(p.Guid) && !inv.TryGetEquipped(p.Guid, out _) && !wardrobe.IsPinned(p.Guid) &&
                    state.Objects.TryGet(p.Guid, out var piece) && !WrenArmor.Held(state, piece) &&
                    session.TryGetAppraisal(p.Guid, out var a) && Eligible(a))
                    .OrderByDescending(p => p.Worth).Select(p => p.Guid).FirstOrDefault();
            }
            if (item == 0 || WrenOffice.Read(WrenCasters.Attempt(state.Self.Guid, item)) != null) yield break;
            var mode = slot == 0 ? "spare" : slot.ToString(CultureInfo.InvariantCulture);
            WrenOffice.Publish("job", FormattableString.Invariant($"{state.Self.Guid} {item} {mode}"));
            if (slot != 0) yield return session.Actions.MoveToPack(item);
            if (inv.Contains(item) && !inv.TryGetEquipped(item, out _) && !wardrobe.IsPinned(item))
                yield return session.Actions.Give(wren, item, 1, ActionSource.Automation);
        }

        var until = session.Clock.Now + 100;
        var pending = WrenOffice.Read("job");
        var poll = session.Clock.Now;
        while (!inv.Contains(item) && session.Clock.Now < until)
        {
            if (slot == 0 && session.Clock.Now >= poll)
            {
                if (allowFire && pending != null && WrenOffice.Read("defer") == pending)
                {
                    WrenOffice.Publish("job", "");
                    // A hard caster can wait for skill without blocking an armor job.
                    foreach (var action in Service(session, wren, allowFire: false)) yield return action;
                    yield break;
                }
                if (pending != null && WrenOffice.Read("lost") == pending)
                {
                    WrenCasters.Remove(item);
                    WrenOffice.Publish("job", "");
                    yield break;
                }
                poll += 1;
            }
            yield return null;
        }
        if (inv.Contains(item))
        {
            WrenCasters.Remove(item);
            WrenArmor.Remove(item);
            yield return session.Actions.Identify(item);
            if (slot != 0 && !inv.TryGetEquipped(item, out _))
                foreach (var action in Wardrobe.PutOn(session, new WieldRequest(item) { Location = slot }, new WieldResult()))
                    yield return action;
            WrenOffice.Publish("job", "");
        }
    }
}
