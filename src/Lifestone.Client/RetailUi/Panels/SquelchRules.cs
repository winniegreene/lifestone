using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>One row of the squelch list: the squelched character's name and whether the squelch is of the account.</summary>
/// <param name="Name">The name.</param>
/// <param name="Account">True for an account squelch (the row's text state 0x10000057), false for a character's (0x10000056).</param>
public readonly record struct SquelchRow(string Name, bool Account);

/// <summary>The squelch tab's buttons' states (1 enabled, 13 disabled).</summary>
/// <param name="Remove">The Remove button.</param>
/// <param name="SquelchCharacter">The Squelch Character button.</param>
/// <param name="SquelchAccount">The Squelch Account button.</param>
public readonly record struct SquelchButtons(uint Remove, uint SquelchCharacter, uint SquelchAccount);

/// <summary>
/// The rules of the social page's squelch tab (<c>gmSquelchUI</c>, 11.6096 0x0048C440 to 0x0048D320; docs/retail-ui.md section 23.17), without the widgets.
/// </summary>
public static class SquelchRules
{
    /// <summary>A button's enabled state.</summary>
    public const uint Enabled = 1;

    /// <summary>A button's disabled state (13).</summary>
    public const uint Disabled = 0x0D;

    /// <summary>
    /// <c>gmSquelchUI::RefreshSquelchDisplay</c> (11.6096 0x0048C9F0): one row per character entry of the squelch DB, each inserted before the first row whose name compares greater (<c>FindSortedInsertPosition</c>,
    /// 0x0048C5E0: an ordinal wide compare, so "bob" sorts after "Zed"). An entry with an empty mask is skipped (Lifestone) or ends the list (retail's <c>NextSquelchIteration</c>, 0x0058A790, returns false there:
    /// G5, <paramref name="retail"/>). The accounts hash is never listed.
    /// </summary>
    public static IReadOnlyList<SquelchRow> Rows(SquelchState squelches, bool retail)
    {
        ArgumentNullException.ThrowIfNull(squelches);
        var rows = new List<SquelchRow>(squelches.Characters.Length);
        foreach (var entry in squelches.Characters)
        {
            if (entry.IsEmpty)
            {
                if (retail)
                {
                    break;
                }

                continue;
            }

            var at = rows.FindIndex(r => string.CompareOrdinal(r.Name, entry.Name) > 0);
            rows.Insert(at < 0 ? rows.Count : at, new SquelchRow(entry.Name, entry.Account));
        }

        return rows;
    }

    /// <summary>
    /// <c>gmSquelchUI::UpdateButtons</c> (11.6096 0x0048C520) and the edit box's text messages (<c>ListenToElementMessage</c>, 0x0048CB40): Remove is enabled with a selected row; the two squelch buttons are
    /// enabled with text in the name box. Retail's UpdateButtons (run by a refresh and by a list selection) enables them whatever the box holds (its 50-entry cap reads a list that is never
    /// filled), so they read enabled with an empty name (G4, <paramref name="retail"/> and <paramref name="afterRefresh"/>: true when UpdateButtons ran last).
    /// </summary>
    public static SquelchButtons Buttons(bool rowSelected, string nameText, bool retail, bool afterRefresh)
    {
        var hasName = !string.IsNullOrEmpty(nameText);
        var squelch = hasName || (retail && afterRefresh) ? Enabled : Disabled;
        return new SquelchButtons(rowSelected ? Enabled : Disabled, squelch, squelch);
    }

    /// <summary>G4 after a Squelch Character or Squelch Account click (<c>ListenToElementMessage</c>, 0x0048CB40): the box is cleared and only the clicked button is disabled.</summary>
    public static SquelchButtons AfterSquelchClick(SquelchButtons before, bool account) => account
        ? before with { SquelchAccount = Disabled }
        : before with { SquelchCharacter = Disabled };

    /// <summary>The Remove button's message for a row: an account row unsquelches the account, a character row the character with every type.</summary>
    public static CommandMessage RemoveMessage(SquelchRow row) => row.Account
        ? CommandMessage.Of(CommandOpcodes.ModifyAccountSquelch, CommandField.Flag(false), CommandField.Str(row.Name))
        : CommandMessage.Of(CommandOpcodes.ModifyCharacterSquelch, CommandField.Flag(false), CommandField.U32(0), CommandField.Str(row.Name), CommandField.U32(1));

    /// <summary>The Squelch Character (or Squelch Account) button's message for the name box's text.</summary>
    public static CommandMessage SquelchMessage(string name, bool account) => account
        ? CommandMessage.Of(CommandOpcodes.ModifyAccountSquelch, CommandField.Flag(true), CommandField.Str(name))
        : CommandMessage.Of(CommandOpcodes.ModifyCharacterSquelch, CommandField.Flag(true), CommandField.U32(0), CommandField.Str(name), CommandField.U32(1));
}
