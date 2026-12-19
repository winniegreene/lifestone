using System.Globalization;
using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios;

public sealed partial class FightScenario
{
    // A cheaper bolt belongs to this decision only. The line's top level, range, and fizzle budget survive it.
    private WarOption? _finisher;
    private uint ShotCeiling => _finisher is { } shot ? GearCasts.ManaCeiling(_spells[shot.Row.Id], 0) : _manaNeeded;
    private uint ShotFloor => _finisher is { } shot ? FloorFor(_spells[shot.Row.Id]) : _manaFloor;

    private WarOption? FinisherFor(IGameSessionView session, double clock, uint guid, in CellFrame here)
    {
        var state = session.State;
        if (_options.ArenaHere || _options.SpellId != 0 || _finishGuid != 0 || _level <= 0
            || !state.Objects.TryGet(guid, out var target) || StandsAt(session, target) is not { } at
            || !ReadHealth(state.Objects, guid, clock, out var fraction, out _, out _, Threat.HealthReader.FightPicker)
            || !_spells.TryGetValue(_levelIds[_level], out var top))
        {
            return null;
        }

        var max = TargetStatsOf(target.Weenie.WeenieClassId).MaxHealth;
        var remaining = Math.Round(max * fraction) - InFlightDamageOn(guid, at.ToGlobal(), clock);
        if (remaining <= 0 || remaining >= max)
        {
            return null;
        }

        var distance = at.ToGlobal().DistanceTo(here.ToGlobal());
        var chosen = WarBoltPick.Finisher(state, _spells, top, target.Weenie.WeenieClassId, remaining, distance,
            _buffOptions.CastChance, _buffOptions.AccountName, _droppedSpells, _shortStockSpells,
            arrival => Picker.BoltMultiplier(guid, _boltElement, arrival), clock);
        if (chosen is null || !WarSpellData.TryGet(chosen.Id, out var row))
        {
            return null;
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"finisher: {chosen.Name} covers {remaining:0.#} expected health left on 0x{guid:X8} even on its lowest hit, saving mana over {top.Name}"));
        return WarOptionOf(chosen, _boltLineName, row);
    }
}
