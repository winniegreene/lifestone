using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Instructions.Kinds;

namespace Lifestone.Client.Session.Autopilot.Commands;

/// <summary>One pin or keep an order's item claims (docs/instructions.md section 4, "Pins and keeps").</summary>
/// <param name="Pin">True for a pin (<see cref="Value"/> a guid), false for a keep (a weenie class id).</param>
/// <param name="Value">The guid or the weenie class id.</param>
/// <param name="Have">A keep's count, for the report; 1 for a pin.</param>
/// <param name="Until">A pin's asked lifetime; forever for a keep.</param>
internal readonly record struct PolicyClaim(bool Pin, uint Value, int Have, PinAsk Until = default);

/// <summary>
/// The runner's pins and keeps (docs/instructions.md section 4, "Pins and keeps"): the one writer of the process's <see cref="OrderPolicy"/>. A policy order is never an entry: it is stored at once, saved in the order book at once,
/// and read by the run at her next safe point. An order's items claim theirs at their first ask, and an item never taken, or refused at its take, gives them back at its end.
/// </summary>
public sealed partial class CommandRunner
{
    private const string PolicyFullToken = "policy-full";
    private const string OwnerOnlyToken = "owner-only";

    /// <summary>The process's pins and keeps (<see cref="ICommandDial.Policy"/>), or null when the dial has none.</summary>
    public OrderPolicy? PolicyStore => _dial.Policy;

    /// <summary>
    /// A pin, unpin, keep or unkeep, by the checks in order: the set and its value (<c>unknown-value</c>, <c>bad-args</c>); a policy holder (<c>no-policy-holder</c>); an order book bound to her (<c>no-book</c>, <c>book-unbound</c>);
    /// for a pin, its lifetime (<c>bad-until</c>: <see cref="PinAsk.At"/>) and that she holds the piece (<c>not-held</c>); room (<c>policy-full</c>). Then it is stored (the book saved at once) or <c>already</c> as asked; a dry run stores nothing. The roles are the desk's: a person's
    /// chat line always passes.
    /// </summary>
    /// <param name="set"><c>pin</c>, <c>unpin</c>, <c>keep</c> or <c>unkeep</c>.</param>
    /// <param name="value">The guid (<c>0x80001234</c>, a pin) or the weenie class id (a keep) as written, or null.</param>
    /// <param name="have">A keep's count, from 1 (the report's; the sale keeps every stack).</param>
    /// <param name="by">Who asks: an order's id or a chat id.</param>
    /// <param name="person">True for a person's chat line.</param>
    /// <param name="dryRun">True to check only.</param>
    /// <param name="until">A pin's asked lifetime; forever by default. Hours become a UTC time here, when it is stored.</param>
    public PolicyAnswer Policy(string set, string? value, int have, string by, bool person, bool dryRun, PinAsk until = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentException.ThrowIfNullOrEmpty(by);
        var said = $"{by} {set} {value ?? "(none)"}{(until.Forever ? string.Empty : " " + until.Words)} ({(person ? "a person's" : "a model's")}{(dryRun ? ", a dry run" : string.Empty)})";
        var pin = set is "pin" or "unpin";
        if (set is not ("pin" or "unpin" or "keep" or "unkeep"))
        {
            return PolicyRefused(said, "unknown-value", $"set must be pin, unpin, keep or unkeep; '{set}' is none of them; nothing was stored");
        }

        if (set == "unpin" && value is not null && PolicyBody.UnpinScopes.Contains(value))
        {
            return UnpinScope(value, said, by, dryRun);
        }

        if ((pin ? InstructionKinds.GuidArg(value) : InstructionKinds.WcidArg(value)) is not { } target)
        {
            return PolicyRefused(said, "bad-args", pin ? $"{set} takes a held piece's guid (0x80001234); '{value}' is not one; nothing was stored" : $"{set} takes a weenie class id (a whole number from 1); '{value}' is not one; nothing was stored");
        }

        if (set != "pin" && !until.Forever)
        {
            return PolicyRefused(said, "bad-args", $"a lifetime ({until.Words}) is a pin's alone; {set} takes none; nothing was stored");
        }

        var (pinUntil, untilFault) = set == "pin" ? until.At(_dial.Level, _dial.Utc) : (PinUntil.Forever, null);
        if (untilFault is not null)
        {
            return PolicyRefused(said, PinAsk.BadUntil, untilFault + "; nothing was stored");
        }

        if (set == "keep" && have < 1)
        {
            return PolicyRefused(said, "bad-args", string.Create(CultureInfo.InvariantCulture, $"keep's have must be a whole number from 1 ({have}); nothing was stored"));
        }

        if (_dial.Policy is not { } policy)
        {
            return PolicyRefused(said, "no-policy-holder", "the dial holds no pins and keeps (a fault in the host); nothing was stored");
        }

        if (PolicyUnbound(policy) is { } unbound)
        {
            return PolicyRefused(said, unbound.Name, unbound.Detail);
        }

        var held = set == "pin" ? _dial.Held(target) : null;
        if (set == "pin" && held is null)
        {
            return PolicyRefused(said, "not-held", string.Create(CultureInfo.InvariantCulture, $"she does not hold 0x{target:X8} (her packs, side packs and what she wears were read): only a held piece is pinned; nothing was stored"));
        }

        var full = set switch
        {
            "pin" => !policy.Pins.Any(p => p.Guid == target) && policy.Pins.Count >= InstructionLimits.PolicyCap,
            "keep" => !policy.Keeps.Any(k => k.Wcid == target) && policy.Keeps.Count >= InstructionLimits.PolicyCap,
            _ => false,
        };
        if (full)
        {
            return PolicyRefused(said, PolicyFullToken, string.Create(CultureInfo.InvariantCulture, $"the {(pin ? "pins" : "keeps")} are at the cap, {InstructionLimits.PolicyCap} (TODO(m7-policy-cap)): end one first; nothing was stored"));
        }

        if (dryRun)
        {
            _log.Info(LogCategory, $"autopilot policy: {said}: checked: every check passed; nothing was stored");
            return new PolicyAnswer(false, "dry-run", "every check passed; nothing was stored", policy.Revision);
        }

        var name = held is { } h ? h.Name : null;
        var (change, detail) = set switch
        {
            "pin" => PinNow(policy, target, name!, held!.Value.Worn, by, _dial.Utc, pinUntil),
            "unpin" => UnpinNow(policy, target),
            "keep" => KeepNow(policy, target, have, by, _dial.Utc),
            _ => UnkeepNow(policy, target),
        };
        if (change != PolicyChange.Stored)
        {
            if (change == PolicyChange.Joined)
            {
                QueueVersion++; // a new claimant of a standing pin: the answer is already, but the book saves the claimant
                SaveNow();
            }

            _log.Info(LogCategory, $"autopilot policy: {said}: already: {detail}");
            return new PolicyAnswer(false, AlreadyName, detail, policy.Revision);
        }

        QueueVersion++; // the book's write and the desk's picture follow the queue's version
        SaveNow();
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot policy: {by} {set} {value}: stored, revision {policy.Revision}: {detail}"));
        return new PolicyAnswer(true, "stored", detail, policy.Revision);
    }

    // An unpin of a scope (PolicyBody.UnpinScopes): every pin of the worn pieces, of the rest, or all, each read against what she wears now.
    private PolicyAnswer UnpinScope(string scope, string said, string by, bool dryRun)
    {
        if (_dial.Policy is not { } policy)
        {
            return PolicyRefused(said, "no-policy-holder", "the dial holds no pins and keeps (a fault in the host); nothing was stored");
        }

        if (PolicyUnbound(policy) is { } unbound)
        {
            return PolicyRefused(said, unbound.Name, unbound.Detail);
        }

        var chosen = policy.Pins
            .Select(p => (p.Guid, Held: _dial.Held(p.Guid)))
            .Where(p => scope == "all" || (scope == "worn") == (p.Held is { Worn: true }))
            .ToList();
        string Named(IEnumerable<(uint Guid, (string Name, bool Worn)? Held)> pins) => string.Join(", ", pins.Select(p => string.Create(CultureInfo.InvariantCulture, $"0x{p.Guid:X8} '{p.Held?.Name ?? "not held"}'")));
        if (chosen.Count == 0)
        {
            var none = $"unpin {scope}: no pin stands {(scope == "all" ? "at all" : "on a " + scope + " piece")}";
            _log.Info(LogCategory, $"autopilot policy: {said}: already: {none}");
            return new PolicyAnswer(false, AlreadyName, none, policy.Revision);
        }

        if (dryRun)
        {
            _log.Info(LogCategory, $"autopilot policy: {said}: checked: would end {chosen.Count} pins: {Named(chosen)}; nothing was stored");
            return new PolicyAnswer(false, "dry-run", string.Create(CultureInfo.InvariantCulture, $"every check passed; would end {chosen.Count} pins: {Named(chosen)}; nothing was stored"), policy.Revision);
        }

        foreach (var (guid, _) in chosen)
        {
            policy.Unpin(guid);
        }

        QueueVersion++; // the book's write and the desk's picture follow the queue's version
        SaveNow();
        var detail = string.Create(CultureInfo.InvariantCulture, $"unpin {scope}: {chosen.Count} pins end at her next safe point: {Named(chosen)}");
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot policy: {by} unpin {scope}: stored, revision {policy.Revision}: {detail}"));
        return new PolicyAnswer(true, "stored", detail, policy.Revision);
    }

    private PolicyAnswer PolicyRefused(string said, string name, string detail)
    {
        _log.Warn(LogCategory, $"autopilot policy: {said}: refused {name}: {detail}");
        return new PolicyAnswer(false, name, detail, _dial.Policy?.Revision ?? 0);
    }

    /// <summary>Why a pin or keep cannot be stored now (no book in this run, or the book not bound to the character in the world), or null.</summary>
    private (string Name, string Detail)? PolicyUnbound(OrderPolicy policy)
    {
        if (_book is null)
        {
            return ("no-book", "no order book is bound in this run (another client holds the character's book, or the run keeps none): a pin or keep would not be saved for her; nothing was stored");
        }

        return _bookGuidPending || _bookGuid == 0 || policy.CharacterGuid != _bookGuid
            ? ("book-unbound", "the order book is not bound to her yet (her guid is not read, or another character is in the world): a pin or keep belongs to her book; nothing was stored")
            : null;
    }

    private static (PolicyChange, string) PinNow(OrderPolicy policy, uint guid, string name, bool worn, string by, DateTimeOffset utc, PinUntil until)
    {
        var standing = policy.Pins.FirstOrDefault(p => p.Guid == guid);
        var change = policy.Pin(guid, by, utc, until);
        if (standing is not null)
        {
            var lifetime = until.Kind == PinUntilKind.Forever ? string.Empty : " " + until.Words;
            var joined = change == PolicyChange.Joined ? $"; {by} joins its claimants{lifetime}, so it stands until an unpin or until none of them claims it" : string.Empty;
            return (change, string.Create(CultureInfo.InvariantCulture, $"pin 0x{guid:X8} '{name}': already pinned (by {standing.ByWords}){joined}"));
        }

        var timed = until.Kind == PinUntilKind.Forever ? string.Empty : " " + until.Words;
        return (change, string.Create(CultureInfo.InvariantCulture, $"pin 0x{guid:X8} '{name}': pinned{timed} ({(worn ? "worn" : "not worn yet: in force once worn")}); in force at her next safe point"));
    }

    private static (PolicyChange, string) UnpinNow(OrderPolicy policy, uint guid)
    {
        if (policy.Pins.FirstOrDefault(p => p.Guid == guid) is not { } standing)
        {
            return (PolicyChange.Already, string.Create(CultureInfo.InvariantCulture, $"unpin 0x{guid:X8}: it is not pinned"));
        }

        return (policy.Unpin(guid), string.Create(CultureInfo.InvariantCulture, $"unpin 0x{guid:X8}: the pin (by {string.Join(", ", standing.By)}) ends at her next safe point"));
    }

    private static (PolicyChange, string) KeepNow(OrderPolicy policy, uint wcid, int have, string by, DateTimeOffset utc)
    {
        var change = policy.Keep(wcid, have, by, utc);
        var keep = policy.Keeps.First(k => k.Wcid == wcid);
        return change == PolicyChange.Stored
            ? (change, string.Create(CultureInfo.InvariantCulture, $"keep {wcid} ({keep.Have}): kept from the sale, a drop for room and the bank (by {string.Join(", ", keep.By)}); in force at her next safe point"))
            : (change, string.Create(CultureInfo.InvariantCulture, $"keep {wcid}: already kept ({keep.Have}, by {string.Join(", ", keep.By)})"));
    }

    private static (PolicyChange, string) UnkeepNow(OrderPolicy policy, uint wcid)
    {
        if (policy.Keeps.FirstOrDefault(k => k.Wcid == wcid) is not { } standing)
        {
            return (PolicyChange.Already, string.Create(CultureInfo.InvariantCulture, $"unkeep {wcid}: it is not kept"));
        }

        return (policy.Unkeep(wcid), string.Create(CultureInfo.InvariantCulture, $"unkeep {wcid}: the keep ({standing.Have}, by {string.Join(", ", standing.By)}) ends at her next safe point"));
    }

    // ---------------------------------------------------------------------------------------------- an order's claims

    /// <summary>
    /// The pins and keeps an item's line claims: a <c>buy</c> and a <c>get</c> keep their weenie with their count; <c>equip 0x&lt;guid&gt; pin</c> pins the guid (<see cref="Equip.PinOf"/>); a hunt with
    /// <c>until item</c> keeps its weenie with its count. Every other line claims none: an equip's ware is the pin's, and a give or use consumes what it names.
    /// </summary>
    /// <param name="command">The command's name (aliases resolved), or null.</param>
    /// <param name="args">The words after it.</param>
    internal static IReadOnlyList<PolicyClaim> ClaimsOf(string? command, IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        switch (command)
        {
            case "buy" or "get" when args.Count >= 2 && InstructionKinds.WcidArg(args[0]) is { } ware && InstructionKinds.HaveArg(args[1]) is { } have:
                return [new PolicyClaim(false, ware, have)];
            case "equip" when Equip.PinOf(args) is { } guid:
                return [new PolicyClaim(true, guid, 1, Equip.PinUntilOf(args))];
            case "hunt" when HuntLineOf(args) is { Until: { Kind: HuntUntilKind.Item, Wcid: { } wcid } until }:
                return [new PolicyClaim(false, wcid, until.N)];
            default:
                return [];
        }
    }

    private static IReadOnlyList<PolicyClaim> ClaimsOf(CommandEntry entry) => entry.Request is { } request ? ClaimsOf(entry.Spec?.Name, request.Args) : [];

    /// <summary>
    /// The first of <paramref name="entries"/> whose claims would pass <see cref="InstructionLimits.PolicyCap"/> (the pins or the keeps standing, and the new ones of the entries before it and its own), with the refusal's words, or
    /// null. A claim of a guid or weenie that stands already takes no room.
    /// </summary>
    private (int Index, string Detail)? PolicyFull(IReadOnlyList<CommandEntry> entries)
    {
        if (_dial.Policy is not { } policy)
        {
            return null;
        }

        var (pins, keeps) = (new HashSet<uint>(), new HashSet<uint>());
        for (var i = 0; i < entries.Count; i++)
        {
            foreach (var claim in ClaimsOf(entries[i]))
            {
                var (list, standing, cap) = claim.Pin ? (pins, policy.Pins.Any(p => p.Guid == claim.Value), policy.Pins.Count) : (keeps, policy.Keeps.Any(k => k.Wcid == claim.Value), policy.Keeps.Count);
                if (!standing && list.Add(claim.Value) && cap + list.Count > InstructionLimits.PolicyCap)
                {
                    var what = claim.Pin ? string.Create(CultureInfo.InvariantCulture, $"its pin of 0x{claim.Value:X8}") : string.Create(CultureInfo.InvariantCulture, $"its keep of {claim.Value}");
                    return (i, string.Create(CultureInfo.InvariantCulture, $"{what} would pass the cap of {InstructionLimits.PolicyCap} {(claim.Pin ? "pins" : "keeps")} (TODO(m7-policy-cap)): {cap} stand; end one first (/unpin, /unkeep, or the owner's policy order)"));
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The <c>owner-only</c> refusal of an item neither a person nor the owner role wrote whose line claims a pin (a director's pin could block the owner's own orders), or that is a retrieve or a discard (the owner's ruling of
    /// 2026-11-24: a retrieve pins what it takes, and a discard throws pieces away), or null. A keep is open to any writer.
    /// </summary>
    private static (string Name, string Detail)? PinNotOwners(CommandEntry entry)
    {
        if (entry.Person || entry.By == OwnerBy)
        {
            return null;
        }

        if (entry.Spec?.Action is CommandAction.Retrieve or CommandAction.Discard)
        {
            return (OwnerOnlyToken, OwnerOnly(entry.Spec.Name, entry.By));
        }

        return ClaimsOf(entry).Any(c => c.Pin) ? (OwnerOnlyToken, OwnerOnly("pin", entry.By)) : null;
    }

    private static string OwnerOnly(string name, string by) => $"{name} is the {OwnerBy} role's alone, or a person's; {by} may not set it; nothing was stored";

    /// <summary>
    /// Claims the pins and keeps of <paramref name="unit"/>'s items, each by its own id, at each item's first ask (<see cref="CommandEntry.ClaimsMade"/>, saved in the book), so the run reads them at the take's own safe point and a
    /// retake or a resume never makes again what a person ended. Returns the refusal before any is made: a pin claim neither a person's nor the owner's (<c>owner-only</c>); a pin claim while no book is bound to her (its token, as
    /// <c>/pin</c> is refused); a claim past the cap (<c>policy-full</c>). A keep claim while no book is bound is not made, and its item runs with the token as a warning (<see cref="CommandEntry.ClaimWarnings"/>).
    /// </summary>
    private (string Name, string Detail)? Claim(IReadOnlyList<CommandEntry> unit)
    {
        var fresh = unit.Where(e => !e.ClaimsMade).ToList();
        var claims = fresh.SelectMany(e => ClaimsOf(e).Select(c => (Entry: e, Claim: c))).ToList();
        if (claims.Count == 0 || _dial.Policy is not { } policy)
        {
            return null;
        }

        foreach (var entry in fresh)
        {
            entry.ClaimWarnings = [];
            if (PinNotOwners(entry) is { } notOwners)
            {
                return notOwners;
            }
        }

        if (PolicyUnbound(policy) is { } unbound)
        {
            if (claims.Exists(c => c.Claim.Pin))
            {
                return unbound;
            }

            foreach (var (entry, claim) in claims)
            {
                entry.ClaimWarnings = [.. entry.ClaimWarnings, string.Create(CultureInfo.InvariantCulture, $"{unbound.Name}: its keep of {claim.Value} ({claim.Have}) is not made: {unbound.Detail}")];
            }

            return null;
        }

        if (PolicyFull(fresh) is { } full)
        {
            return (PolicyFullToken, full.Detail);
        }

        var untils = new PinUntil[claims.Count];
        for (var i = 0; i < claims.Count; i++)
        {
            var (until, fault) = claims[i].Claim.Pin ? claims[i].Claim.Until.At(_dial.Level, _dial.Utc) : (PinUntil.Forever, null); // hours become a time now, when the pin is stored
            if (fault is not null)
            {
                return (PinAsk.BadUntil, string.Create(CultureInfo.InvariantCulture, $"its pin of 0x{claims[i].Claim.Value:X8} {claims[i].Claim.Until.Words}: {fault}; nothing was stored"));
            }

            untils[i] = until;
        }

        var stored = 0;
        for (var i = 0; i < claims.Count; i++)
        {
            var (entry, claim) = claims[i];
            var change = claim.Pin ? policy.Pin(claim.Value, entry.Id, _dial.Utc, untils[i]) : policy.Keep(claim.Value, claim.Have, entry.Id, _dial.Utc);
            stored += change is PolicyChange.Stored or PolicyChange.Joined ? 1 : 0;
        }

        foreach (var entry in fresh)
        {
            entry.ClaimsMade = true;
        }

        QueueVersion++; // the book saves the claims, and that they were made
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot policy: claimed at the ask of {unit[0].Id}: {string.Join(", ", claims.Select((c, i) => (c.Claim.Pin ? $"pin 0x{c.Claim.Value:X8} {untils[i].Words}" : $"keep {c.Claim.Value} ({c.Claim.Have})") + " by " + c.Entry.Id))}; {stored} stored, revision {policy.Revision}"));
        return null;
    }

    /// <summary>A hunt's take armed its lease: its <c>until item</c> claims its keep now. A claim refused or not made is a warning on its report, since the lease runs already.</summary>
    private void ClaimLease(CommandEntry entry)
    {
        var refused = Claim([entry]);
        entry.TakeWarnings = [.. entry.TakeWarnings, .. refused is { } r ? [r.Name + ": " + r.Detail] : entry.ClaimWarnings];
        entry.ClaimWarnings = []; // the lease's reports name its take's warnings
    }

    /// <summary>Logs each warning a claim left on <paramref name="unit"/>'s items, once, as <see cref="WithWarnings"/> does.</summary>
    private void SayClaimWarnings(IReadOnlyList<CommandEntry> unit)
    {
        foreach (var entry in unit)
        {
            foreach (var warning in entry.ClaimWarnings)
            {
                _log.Warn(LogCategory, $"autopilot order: {entry.Label} ({entry.Id}): warning {warning}");
            }
        }
    }

    /// <summary>The warnings a claim left on <paramref name="entry"/>, as its report names them, or empty.</summary>
    private static string ClaimSaid(CommandEntry entry) => entry.ClaimWarnings.Count == 0 ? string.Empty : "; " + string.Join("; ", entry.ClaimWarnings.Select(w => "warning " + w));

    /// <summary>
    /// An item that ends any way but done and was never taken, in this process or an earlier one, gives its claims back (cancelled or expired before it, a dependency failed), and so does one refused at its take: a refusal
    /// is named by the check before, before anything of it acts, though an errand asked in a fight is taken at the lull for the way home first. Any other end keeps them, since a taken order may have bought some; so does
    /// a hunt whose lease armed in an earlier process (<see cref="CommandEntry.TakenBefore"/>), at a refusal of its retake too.
    /// </summary>
    private void WithdrawClaims(CommandEntry entry, CommandEntryState state)
    {
        var refusedAtTake = state == CommandEntryState.Refused && entry.Taken;
        if (state == CommandEntryState.Done || (entry.Taken && !refusedAtTake) || entry.TakenBefore || entry.MayHaveBegun || entry.DryRun || entry.Spec?.Action is not (CommandAction.Errand or CommandAction.Hunt) || _dial.Policy is not { } policy)
        {
            return;
        }

        if (policy.Withdraw(entry.Id) is var n and > 0)
        {
            var how = refusedAtTake ? "at its take's check before, nothing of it begun" : "and was never taken";
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot policy: {entry.Label} ({entry.Id}) ended {StateWord(state)} {how}: its {n} claim(s) are withdrawn, revision {policy.Revision}"));
        }
    }

    /// <summary>
    /// A retrieve or discard that ends done, or fails once taken (the pieces it took are still taken): each piece it names that she holds now (<see cref="ICommandDial.Held"/>, the check after) is pinned by the item's id
    /// (a retrieve) or put on the discard list (a discard), and the book is saved at once. A pin or a discard needs a book bound to her; with none, or at the cap, the piece is named and held unpinned or unlisted. Returns the
    /// words its report adds, empty when it is neither or holds nothing.
    /// </summary>
    private string SettleStorage(CommandEntry entry, CommandEntryState state)
    {
        if (entry.Spec?.Action is not (CommandAction.Retrieve or CommandAction.Discard) || entry.DryRun || !(state == CommandEntryState.Done || (state == CommandEntryState.Failed && entry.Taken))
            || StorageAskOf(entry.Spec.Action, entry.Request!.Args) is not { } ask)
        {
            return string.Empty;
        }

        var c = CultureInfo.InvariantCulture;
        var held = ask.Guids.Select(g => (Guid: g, Held: _dial.Held(g))).Where(h => h.Held is not null).ToList();
        if (held.Count == 0)
        {
            return string.Empty;
        }

        var what = ask.Discard ? "discard list" : "pin";
        var policy = _dial.Policy;
        if ((policy is null ? ("no-policy-holder", "the dial holds no pins and keeps (a fault in the host)") : PolicyUnbound(policy)) is { } unbound)
        {
            _log.Warn(LogCategory, $"autopilot order: {entry.Label} ({entry.Id}): {held.Count} piece(s) held, none put on the {what}: {unbound.Name}: {unbound.Detail}");
            return $"; she holds {held.Count} piece(s), none put on the {what}: {unbound.Name}: {unbound.Detail}";
        }

        var done = new List<string>();
        var full = new List<string>();
        foreach (var (guid, piece) in held)
        {
            var name = piece!.Value.Name;
            var change = ask.Discard ? policy!.Discard(guid, name, entry.Id, _dial.Utc) : policy!.Pin(guid, entry.Id, _dial.Utc);
            (change == PolicyChange.Full ? full : done).Add(string.Create(c, $"'{name}' 0x{guid:X8}"));
        }

        QueueVersion++;
        SaveNow();
        var words = string.Create(c, $"; {(ask.Discard ? "on the discard list (dropped at home on her next town trip)" : "pinned (until an unpin)")}: {(done.Count == 0 ? "none" : string.Join(", ", done))}");
        _log.Info(LogCategory, $"autopilot policy: {entry.Label} ({entry.Id}){words[1..]}; revision {policy!.Revision}");
        if (full.Count > 0)
        {
            var past = string.Create(c, $"; policy-full: the {what} is at its cap of {InstructionLimits.PolicyCap} (TODO(m7-policy-cap)), so these are held and not on it: {string.Join(", ", full)}");
            _log.Warn(LogCategory, $"autopilot order: {entry.Label} ({entry.Id}){past[1..]}");
            words += past;
        }

        return words;
    }

    /// <summary>
    /// Each tick: the discard drops' ends the run passed on (<see cref="AutopilotScenario.TakeDiscardEnds"/>) strike their pieces from the discard list, each logged, and the book is saved by the queue's version.
    /// </summary>
    private void StrikeDiscards()
    {
        if (_dial.Scenario?.TakeDiscardEnds() is not { Count: > 0 } ends || _dial.Policy is not { } policy)
        {
            return;
        }

        var struck = 0;
        foreach (var (guid, outcome) in ends)
        {
            if (policy.Strike(guid) == PolicyChange.Stored)
            {
                struck++;
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot policy: discard 0x{guid:X8} ended {outcome}: struck from the discard list, revision {policy.Revision}"));
            }
        }

        if (struck > 0)
        {
            QueueVersion++;
            SaveNow(); // saved at once, as every policy change: a restart never asks the drop again of a piece already on the ground
        }
    }

    /// <summary>
    /// Each tick: when the run ended claims by their lifetime at her safe point (<see cref="AutopilotScenario.TakePinsExpired"/>), the book is saved at once, so a restart never brings back a pin that ended.
    /// </summary>
    private void SaveExpiredPins()
    {
        if (_dial.Scenario?.TakePinsExpired() != true)
        {
            return;
        }

        QueueVersion++;
        SaveNow();
    }

    /// <summary>The order was taken at its safe point: it and its fused items keep their claims whatever their end.</summary>
    private static void MarkTaken(CommandEntry lead)
    {
        foreach (var entry in UnitOf(lead))
        {
            entry.Taken = true;
        }
    }

    // ---------------------------------------------------------------------------------------------- the chat lines

    /// <summary>
    /// A pin, unpin, keep or unkeep line (<c>/pin 0x80001234</c>, <c>/pin 0x80001234 until level 60</c>, <c>/pin 0x80001234 for 6 h</c>, <c>/keep 2434 5</c>), answered at once and never queued. <c>/pin</c> and <c>/keep</c> alone list what stands. A person's line always passes the roles; a model's
    /// line through the desk's command kind is the owner's alone (<c>owner-only</c>), as the desk's policy order is.
    /// </summary>
    private CommandEntry PolicyLine(CommandEntry entry, bool dryRun)
    {
        var (name, args) = (entry.Spec!.Name, entry.Request!.Args);
        if (args.Count == 0)
        {
            entry.Lines = [Prefix + (name == "pin" ? PinsLine() : KeepsLine())];
            return End(entry, CommandEntryState.Answered, name, entry.Lines[0], lines: entry.Lines);
        }

        if (!entry.Person && entry.By != OwnerBy)
        {
            return Refuse(entry, OwnerOnlyToken, OwnerOnly(name, entry.By));
        }

        var have = name == "keep" && args.Count == 2 ? InstructionKinds.HaveArg(args[1]) ?? 0 : 1;
        var (until, fault) = name == "pin" ? PinAsk.Read([.. args.Skip(1)]) : (default, null);
        if (fault is not null)
        {
            return Refuse(entry, PinAsk.BadUntil, fault + "; nothing was stored");
        }

        var answer = Policy(name, args[0], have, entry.Id, entry.Person, dryRun, until);
        if (answer.Name == "dry-run")
        {
            return End(entry, CommandEntryState.Checked, answer.Name, answer.Detail);
        }

        if (answer.Name is "stored" or AlreadyName)
        {
            entry.Lines = [Prefix + answer.Detail];
            return End(entry, CommandEntryState.Answered, answer.Name, answer.Detail, lines: entry.Lines);
        }

        return Refuse(entry, answer.Name, answer.Detail);
    }

    /// <summary>The pins, each with its name, guid, whether worn, its lifetime and its claimants with theirs.</summary>
    private string PinsLine()
    {
        var pins = _dial.Policy?.Pins ?? [];
        if (pins.Count == 0)
        {
            return "pins: none.";
        }

        var (level, now) = (_dial.Level, _dial.Utc);
        return string.Create(CultureInfo.InvariantCulture, $"pins ({pins.Count}): ") + string.Join("; ", pins.Select(p => (_dial.Held(p.Guid) is { } held
            ? string.Create(CultureInfo.InvariantCulture, $"'{held.Name}' 0x{p.Guid:X8} {(held.Worn ? "worn" : "not worn")}")
            : string.Create(CultureInfo.InvariantCulture, $"0x{p.Guid:X8} not held")) + $", {LifetimeWords(p, level, now)} (by {p.ByWords})")) + ".";
    }

    /// <summary>A pin's lifetime in words: <c>forever</c>, <c>until level 60 (5 levels to go)</c>, <c>until 2026-11-26T18:00:00Z (2.5 h left)</c>, or both joined by <c>and</c>.</summary>
    internal static string LifetimeWords(PolicyPin pin, int level, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(pin);
        var (atLevel, atUtc) = pin.Lifetime();
        if (atLevel is null && atUtc is null)
        {
            return "forever";
        }

        var c = CultureInfo.InvariantCulture;
        var parts = new List<string>();
        if (atLevel is { } l)
        {
            parts.Add(level > 0 ? string.Create(c, $"until level {l} ({Math.Max(0, l - level)} levels to go)") : string.Create(c, $"until level {l} (her level not read)"));
        }

        if (atUtc is { } t)
        {
            parts.Add(string.Create(c, $"until {t.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ} ({Math.Max(0, (t - now).TotalHours):0.##} h left)"));
        }

        return string.Join(" and ", parts);
    }

    /// <summary>The keeps, each with its weenie, its count, what she holds and its claimants.</summary>
    private string KeepsLine()
    {
        var keeps = _dial.Policy?.Keeps ?? [];
        if (keeps.Count == 0)
        {
            return "keeps: none.";
        }

        var run = _dial.Scenario is not null;
        return string.Create(CultureInfo.InvariantCulture, $"keeps ({keeps.Count}): ") + string.Join("; ", keeps.Select(k =>
            string.Create(CultureInfo.InvariantCulture, $"{k.Wcid} ({k.Have}), held {(run ? HeldOf(k.Wcid).ToString(CultureInfo.InvariantCulture) : "unread: no run")} (by {string.Join(", ", k.By)})"))) + ".";
    }
}
