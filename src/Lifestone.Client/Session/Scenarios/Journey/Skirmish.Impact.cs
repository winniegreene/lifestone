using System.Globalization;
using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.Session.Tools;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios.Journey;

internal sealed partial class Skirmish
{
    private sealed record Shot(uint Guid, string Name, SpellInfo Spell, bool Life, double Metres, double Sent, FightMoveKind Move)
    {
        public bool Instant => Move is FightMoveKind.DrainHealth or FightMoveKind.Debuff;
        public List<ThreatStander>? RingOthers;
        public bool Proved;
        public uint Projectile;
        public ProjectilesInFlight.Cast? Flight;
        public ShotPlace? Launch;
        public double Released;
        public double Wait;
        public bool Confirmed;
        public string? Answer;
        public double AnsweredAt;
        public bool Zero;
    }

    // Only one creature is aimed at. Keep the aim through every cast at it and consume each chat
    // line once, including lines received while the next cast's action handle was running.
    private sealed class PendingShots(Skirmish fight) : IDisposable
    {
        private readonly List<Shot> _shots = new(ShotLedger.WastedBeforeDrop);
        private readonly ProjectilesInFlight _flight = new();
        private long _mark;
        private IGameSessionView Session => fight.S;
        private HealthPicture Picture => ThreatBoard.For(Session).Health;
        public Shot? Target => _shots.Count == 0 ? null : _shots[0];

        // Only one unanswered bolt can accompany the next decision. A reported hit is already
        // in the health picture, so it must not be subtracted a second time.
        public double Incoming => Target is { Answer: null, Flight: { } flight } ? flight.MeanHit : 0;

        private readonly List<ThreatStander> _threats = [];
        private FightSnapshot _proposal;
        private SpellInfo? _bolt;

        public void Propose(in FightSnapshot snapshot, SpellInfo spell)
        {
            _proposal = snapshot;
            _bolt = spell;
            fight.Context.Facts.EmergencyFinish = CanFinish;
        }

        public void ClearProposal()
        {
            _bolt = null;
            if (Target is null)
            {
                Unpublish();
            }
        }

        private void Unpublish()
        {
            var facts = fight.Context.Facts;
            if (facts.EmergencyFinish is not null && facts.EmergencyFinish == CanFinish)
            {
                facts.EmergencyFinish = null;
            }
        }

        private bool CanFinish(IncomingRead read, double rate, double seconds)
        {
            var guid = _proposal.TargetGuid;
            var now = Session.Clock.Now;
            if (guid == 0 || !fight.Alive(guid) || !Session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var hp, out _))
            {
                return false;
            }

            fight.GatherThreats(_threats);
            var health = Picture.Read(guid, now);
            if (_threats.Count != 1 || _threats[0].Guid != guid || !health.Known || health.Basis == HealthBasis.Full || health.Health <= 0)
            {
                return false;
            }

            if (Target is { } shot)
            {
                ReadAnswers();
                return shot.Guid == guid && shot.Answer is null && shot.Flight is { Active: true } flight
                    && flight.Arrival > now && flight.MeanHit >= health.Health && read.Survives(hp, flight.Arrival - now);
            }

            if (_bolt is not { } bolt || fight.ManaNow() is not { } mana || mana < bolt.BaseMana
                || fight.PlanarMetres(guid, _threats[0].Metres) > fight.SpellReach(bolt) || !ShotLedger.CanAim(Session, bolt.Id, guid))
            {
                return false;
            }

            var snapshot = _proposal;
            snapshot.Health = hp;
            snapshot.TargetHealthFraction = health.Health / health.Max;
            return fight.Picker.Finishing(in snapshot, in read, rate, seconds, 0, now).Wins;
        }

        public Shot Begin(uint guid, string name, SpellInfo spell, bool life, double metres, FightMoveKind move)
        {
            if (_shots.Count == 0)
            {
                _mark = Session.State.Chat.Total;
            }

            Picture.Aim(guid);
            var shot = new Shot(guid, name, spell, life, metres, Session.Clock.Now, move);
            if (move == FightMoveKind.War && WarSpellData.TryGet(spell.Id, out var row) && row.Kind == WarKind.Ring)
            {
                // Only the targets priced for this ring can be credited as collateral kills.
                var reach = fight.SpellReach(spell);
                shot.RingOthers = fight._attackers.Where(a => a.Guid != guid && a.Metres <= reach &&
                    fight._clear.Contains((a.Guid, a.Metres)) && fight.Alive(a.Guid)).ToList();
            }

            _shots.Add(shot);
            return shot;
        }

        public void Confirm(Shot shot, ActionHandle? handle, uint wcid)
        {
            shot.Released = Session.Clock.Now;
            shot.Wait = shot.Instant ? KillNoticeGraceSeconds : BoltWaitFor(shot.Spell.Id, shot.Metres);
            ReadAnswers();
            if (handle?.Outcome is not { Kind: ActionOutcomeKind.Confirmed } outcome)
            {
                return;
            }

            shot.Confirmed = true;
            shot.Launch = fight.ShotPosition(shot.Guid);
            var state = Session.State;
            if (shot.Instant || shot.Life || shot.Answer is not null || !CastTracker.TryReadProjectile(in outcome, out shot.Projectile)
                || !state.Objects.TryGet(shot.Projectile, out var bolt) || bolt.Velocity.Length() < FightScenario.MinProjectileSpeed
                || !WarSpellData.TryGet(shot.Spell.Id, out var row) || row.Kind != WarKind.Bolt
                || (bolt.Position ?? state.Self.Position) is not { } origin
                || !GearCasts.TryCurrentSkill(state.Self.Qualities, MageTemplate.WarMagic, out var skill, out _))
            {
                return;
            }

            var option = FightScenario.WarOptionOf(shot.Spell, shot.Spell.Name, row, skill);
            var distance = state.Objects.TryGet(shot.Guid, out var victim) && (Session.Live.At(victim) ?? victim.Position) is { } at
                ? PositionAgreement.DistanceMetres(in origin, in at) : shot.Metres;
            if (!double.IsFinite(distance))
            {
                distance = shot.Metres;
            }

            shot.Wait = FightScenario.HitWaitFor(distance, bolt.Velocity.Length());
            var flight = _flight.Enter(shot.Guid, shot.Name, option, 0, origin.ToGlobal(), distance, shot.Released, shot.Sent);
            WarBoltPick.TrackBolt(state, fight.Picker, flight, wcid, skill, shot.Released, shot.Wait);
            shot.Flight = flight;
        }

        public bool Ready()
        {
            if (Target is null)
            {
                return true;
            }

            ReadAnswers();
            var now = Session.Clock.Now;
            while (Target is { } shot)
            {
                if (shot.Answer is null && now - shot.Released < shot.Wait)
                {
                    var health = Picture.Read(shot.Guid, now);
                    return _shots.Count == 1 && health.Known
                        && WarBoltPick.CanFollow(Session, fight._lineShots, shot.Flight, shot.Projectile, _shots.Count, health.Health - Incoming);
                }

                if (!shot.Instant && shot.Answer is not null && now - shot.AnsweredAt < KillNoticeGraceSeconds)
                {
                    return false;
                }

                fight.Settle(shot);
                Cancel(shot);
            }

            return true;
        }

        private void ReadAnswers()
        {
            var chat = Session.State.Chat;
            var fresh = (int)Math.Min(chat.Count, chat.Total - _mark);
            _mark = chat.Total;
            for (var i = chat.Count - fresh; i < chat.Count; i++)
            {
                var line = chat[i];
                if (line.Kind != ChatKind.System || line.ChatType != FightTally.MagicChatType || Target is not { } target)
                {
                    continue;
                }

                var text = line.Text;
                foreach (var cast in _shots)
                {
                    if (cast.Instant && cast.Answer is null && CastChatProof.Classify(text, cast.Spell.Name, cast.Name) == CastProofResult.Proved)
                    {
                        if (cast.Move == FightMoveKind.DrainHealth)
                        {
                            fight.NoteDrainGain(cast, text);
                        }

                        cast.Proved = true;
                        cast.Answer = "cast confirmed";
                        cast.AnsweredAt = Session.Clock.Now;
                        break;
                    }
                }

                var kind = FightTally.Classify(text, out var amount, out _);
                var answer = kind switch
                {
                    MagicLineKind.DamageDealt when FightScenario.DealtTarget(text) == target.Name => "its damage line",
                    MagicLineKind.DamageDealt when target.RingOthers is not null
                        && text.EndsWith(" with " + target.Spell.Name + ".", StringComparison.Ordinal) => "a ring hit",
                    MagicLineKind.Resist when text == target.Name + " resists your spell" => "the target resisted it",
                    MagicLineKind.DrainDealt when FightTally.TryHarmDealt(text, out _, out _, out var victim) && victim.SequenceEqual(target.Name) => "its drain line (Harm Other's)",
                    _ => null,
                };
                if (answer is null)
                {
                    continue;
                }

                // A resist names no spell. Damage identifies a downranked bolt even if it overtakes
                // the first one. Otherwise use the oldest unanswered cast at this creature.
                Shot? match = null;
                foreach (var shot in _shots)
                {
                    if (shot.Answer is not null || (kind != MagicLineKind.Resist && (shot.Instant || shot.Life != (kind == MagicLineKind.DrainDealt))))
                    {
                        continue;
                    }

                    match ??= shot;
                    if (kind == MagicLineKind.DamageDealt && text.EndsWith(shot.Flight?.LineEnd ?? " with " + shot.Spell.Name + ".", StringComparison.Ordinal))
                    {
                        match = shot;
                        break;
                    }
                }

                if (match is not null)
                {
                    match.Answer = answer;
                    match.AnsweredAt = Session.Clock.Now;
                    match.Zero = kind != MagicLineKind.Resist && amount <= 0;
                    match.Flight?.NoteHit(match.Guid);
                }
            }
        }

        public void Cancel(Shot shot)
        {
            if (shot.Flight is { } flight)
            {
                flight.Active = false;
            }

            _shots.Remove(shot);
            if (_shots.Count == 0)
            {
                Picture.Release(shot.Guid);
            }
        }

        public void Clear()
        {
            while (Target is { } shot)
            {
                Cancel(shot);
            }
        }

        public void Dispose()
        {
            Unpublish();
            Clear();
        }
    }

    private void Settle(Shot shot)
    {
        if (shot.Instant)
        {
            NoteInstant(shot);
            if (shot.Life)
            {
                NoteNoLine(shot.Guid, shot.Name, shot.Spell.Name, true, shot.Proved && !shot.Zero, false);
            }

            return;
        }

        Log(shot.Answer is null
            ? string.Create(CultureInfo.InvariantCulture, $"fight-back: no damage or resist line for {shot.Spell.Name} at '{shot.Name}' 0x{shot.Guid:X8} within {shot.Wait:0.#} s (a wall hit or a projectile lost): the next cast")
            : string.Create(CultureInfo.InvariantCulture, $"fight-back: {shot.Spell.Name} resolved at '{shot.Name}' 0x{shot.Guid:X8} ({shot.Answer}) {shot.AnsweredAt - shot.Released:0.0} s after the cast's end"));
        NoteNoLine(shot.Guid, shot.Name, shot.Spell.Name, shot.Life, resolved: shot.Answer is not null && !shot.Zero,
            flew: shot.Zero || shot.Confirmed, launch: shot.Launch, zeroHit: shot.Zero);
    }
}
