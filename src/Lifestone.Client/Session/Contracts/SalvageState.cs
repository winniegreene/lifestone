using System.Collections.Immutable;

namespace Lifestone.Client.Session.Contracts;

/// <summary>One salvaged material of a <see cref="SalvageResults"/> (retail <c>SalvageResult</c>, 11.6096 <c>UnPack</c> 0x005CA850).</summary>
/// <param name="Material">The MaterialType the units are of.</param>
/// <param name="Workmanship">The average workmanship of the items salvaged into it.</param>
/// <param name="Units">The units obtained.</param>
public readonly record struct SalvageResultLine(uint Material, double Workmanship, uint Units);

/// <summary>
/// The last GameEvent 0x02B4 SalvageOperationsResult (<see cref="GameState.LastSalvage"/>): what a salvage obtained with one skill
/// (ACE sends one per skill used, <c>SalvageResults.GetMessages</c>). Client types, so the retail UI names no network type.
/// </summary>
/// <param name="Skill">The skill named (Salvaging 40, or a tinkering skill).</param>
/// <param name="NotSalvageable">The ids retail lists as not suitable (ACE: always empty).</param>
/// <param name="Results">The materials in the order the server first met each.</param>
/// <param name="AugBonus">The augmentation's return bonus in percent (0: none).</param>
/// <param name="ReceivedAt">The frame time it arrived.</param>
public sealed record SalvageResults(uint Skill, ImmutableArray<uint> NotSalvageable, ImmutableArray<SalvageResultLine> Results, int AugBonus, double ReceivedAt);

/// <summary>
/// A use of a salvage tool (the Ust) asked for the salvage window: retail's <c>CPlayerSystem::UsingItem</c> (11.6096 0x00563D10)
/// case 6 sends the UI notice <c>CM_Inventory::SendNotice_OpenSalvagePanel</c> (0x006AD4F0) and nothing on the wire. The salvage window opens
/// on it (<c>gmSalvageUI::RecvNotice_OpenSalvagePanel</c> 0x004CC090).
/// </summary>
/// <param name="Tool">The salvage tool's guid.</param>
/// <param name="Source">Who asked.</param>
public readonly record struct SalvagePanelOpened(uint Tool, ActionSource Source) : IGameEvent;

/// <summary>A GameEvent 0x02B4 arrived; <see cref="GameState.LastSalvage"/> holds it.</summary>
/// <param name="Results">The results.</param>
public readonly record struct SalvageResultsReceived(SalvageResults Results) : IGameEvent;

/// <summary>
/// The Action API refused an action with one of retail's <c>ItemHolder</c> lines (the trade-state lock, <see cref="TradeLockText"/>, or the
/// inventory-request check), which retail writes on the spew box (text type 0x1A) whatever the input path; the gameplay UI shows it.
/// </summary>
/// <param name="Item">The object the refusal tested.</param>
/// <param name="Line">Retail's line.</param>
public readonly record struct ItemRefusalLine(uint Item, string Line) : IGameEvent;
