using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using static Lifestone.Client.Session.Autopilot.AutopilotSettingsFile;

namespace Lifestone.Client.Session.Autopilot;

// These rows also have launch switches. Only overlay values the player has changed,
// preserving the station's own account, spell profile, objectives and explicit overrides.
internal sealed class AutopilotTuning(AutopilotSettings settings, IReadOnlySet<string> keys)
{
    private readonly IReadOnlySet<string> _keys = keys;
    internal AutopilotSettings? For(string key) => _keys.Contains(key) ? settings : null;

    internal static AutopilotTuning? Update(AutopilotTuning? prior, AutopilotSettings before, AutopilotSettings after)
    {
        var changed = SettingRows.Where(r => !r.AtStart && r.Run is not null && r.Value.Text(before) != r.Value.Text(after))
            .Select(r => r.Key).ToHashSet(StringComparer.Ordinal);
        if (changed.Count == 0)
        {
            return prior;
        }

        if (prior is not null)
        {
            changed.UnionWith(prior._keys);
        }

        return new(after, changed);
    }

    internal BuffOptions Apply(BuffOptions current, bool field = false) => current with
    {
        // A fight's top-up and refresh passes have their own horizon.
        RebuffMarginSeconds = field ? current.RebuffMarginSeconds : For(RebuffMarginSecondsKey)?.RebuffMarginSeconds ?? current.RebuffMarginSeconds,
        HardMarginSeconds = For(BuffHardMarginSecondsKey)?.BuffHardMarginSeconds ?? current.HardMarginSeconds,
        LookaheadMarginSeconds = For(BuffLookaheadMarginSecondsKey)?.BuffLookaheadMarginSeconds ?? current.LookaheadMarginSeconds,
        ManaWaitSeconds = For(BuffManaWaitSecondsKey)?.BuffManaWaitSeconds ?? current.ManaWaitSeconds,
        TransferTries = For(BuffTransferTriesKey)?.BuffTransferTries ?? current.TransferTries,
    };

    internal FightOptions Apply(FightOptions current) => current with
    {
        Loot = current.Want.Count > 0 || current.Until is { Chat: null } || (For(LootKey)?.Loot ?? current.Loot),
        LootWalkSeconds = For(LootWalkSecondsKey)?.LootWalkSeconds ?? current.LootWalkSeconds,
        LootAggroMetres = For(LootAggroMetresKey)?.LootAggroMetres ?? current.LootAggroMetres,
        DefendForgetSeconds = For(DefendForgetSecondsKey)?.DefendForgetSeconds ?? current.DefendForgetSeconds,
        DefendHoldSeconds = For(DefendHoldSecondsKey)?.DefendHoldSeconds ?? current.DefendHoldSeconds,
        DrainUntilPercent = For(DrainUntilPercentKey)?.DrainUntilPercent ?? current.DrainUntilPercent,
        SurvivalMana = For(FightSurvivalManaKey)?.FightSurvivalMana ?? current.SurvivalMana,
    };

    internal VitalsOptions Apply(VitalsOptions current)
    {
        var r = current.Recovery;
        var below = For(HealBelowPercentKey)?.HealBelowPercent ?? r.BelowPercent;
        var until = For(HealUntilPercentKey)?.HealUntilPercent ?? r.UntilPercent;
        return current with
        {
            InFightPotion = For(VitalsInFightPotionKey)?.VitalsInFightPotion ?? current.InFightPotion,
            Recovery = r with
            {
                BelowPercent = below,
                UntilPercent = Math.Max(below, until),
                Chance = For(HealKitChancePercentKey)?.HealKitChancePercent / 100.0 ?? r.Chance,
            },
        };
    }
}
