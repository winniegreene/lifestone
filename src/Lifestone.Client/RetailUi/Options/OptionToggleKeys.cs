using Lifestone.Client.Diagnostics;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// The option toggle keys' resolver (docs/retail-ui.md section 21.8): an action of input map 0x10000008 flips its option, as <c>CPlayerSystem::OnAction</c> (11.6096 0x00562600) calls each
/// option's setter with the negation of its getter. The world keys register the map (<see cref="PlayerOptionTable.ToggleInputMap"/> at <see cref="PlayerOptionTable.ToggleMapPriority"/>)
/// and hand each of its actions here (<see cref="Panels.GameWorldKeys.OptionToggles"/>); this class registers nothing, so the map has one sink, and the action's option is
/// <see cref="PlayerOptionTable.ByToggleAction"/>'s. No default key map binds the map's actions: they act once a person binds one.
/// </summary>
public sealed class OptionToggleKeys
{
    private readonly GameOptions _options;
    private readonly ILogSink _log;
    private bool _cloakLogged;

    /// <summary>The resolver over <paramref name="options"/>.</summary>
    public OptionToggleKeys(GameOptions options, ILogSink log)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(log);
        _options = options;
        _log = log;
    }

    /// <summary>How many options a key flipped.</summary>
    public int Toggles { get; private set; }

    /// <summary>Flips the option <paramref name="action"/> toggles; false for an action that toggles none (and for the cloak's, which retail does not handle either; noted once).</summary>
    public bool TryToggle(uint action)
    {
        if (action == PlayerOptionTable.UnhandledCloakToggleAction)
        {
            if (!_cloakLogged)
            {
                _cloakLogged = true;
                _log.Info("options", "the cloak's toggle key (0x1000012F) does nothing, as in retail: CPlayerSystem::OnAction (11.6096 0x00562600) sends it to its default case, which answers false");
            }

            return false;
        }

        if (PlayerOptionTable.ByToggleAction(action) is not { } def)
        {
            return false;
        }

        _options.Toggle(def);
        Toggles++;
        _log.Info("options", $"the toggle key 0x{action:X8} flipped {def.Name}");
        return true;
    }
}
