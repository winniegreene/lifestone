namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// Every read of the bank's deposits in the session layer (<c>BankBook.Deposits(</c>) hands it a log, so a piece a pin or a keep holds back from the bank is named in the stop's log (docs/instructions.md section 4, "Pins and
/// keeps"; the read's own lines are proved in <c>BankBookTests</c>). The buff bot's stop runs the bank only at the real bot, which no station rig stands in for, so its calls are read here.
/// </summary>
public sealed class BankDepositLogTests
{
    private const string Session = "src/Lifestone.Client/Session/";
    private const string Call = "BankBook.Deposits(";

    [Fact]
    public void Every_bank_deposit_read_of_the_session_layer_passes_its_log()
    {
        var calls = new List<string>();
        var bare = new List<string>();
        foreach (var path in CheckoutFiles.CSharpUnder(Session))
        {
            var lines = CheckoutFiles.Lines(CheckoutFiles.ReadText(path));
            for (var i = 0; i < lines.Length; i++)
            {
                var code = lines[i].TrimStart();
                for (var at = code.IndexOf(Call, StringComparison.Ordinal); at >= 0 && !code.StartsWith("//", StringComparison.Ordinal); at = code.IndexOf(Call, at + Call.Length, StringComparison.Ordinal))
                {
                    var where = $"{path[Session.Length..]}:{i + 1}";
                    calls.Add(where);
                    if (Arguments(code, at + Call.Length) < 3)
                    {
                        bare.Add($"  {where}: {code}");
                    }
                }
            }
        }

        Assert.NotEmpty(calls); // the buff bot's stop reads the deposits at least once
        Assert.True(bare.Count == 0, "a read of the bank's deposits passes no log, so a piece a pin or a keep holds back is not named:\n" + string.Join("\n", bare));
    }

    /// <summary>The top-level arguments of a call whose list opens just before <paramref name="from"/>, read on one line; a list the line does not close counts as complete.</summary>
    private static int Arguments(string code, int from)
    {
        var (depth, commas) = (0, 0);
        for (var i = from; i < code.Length; i++)
        {
            switch (code[i])
            {
                case '(':
                    depth++;
                    break;
                case ')' when depth == 0:
                    return commas + 1;
                case ')':
                    depth--;
                    break;
                case ',' when depth == 0:
                    commas++;
                    break;
            }
        }

        return int.MaxValue;
    }
}
