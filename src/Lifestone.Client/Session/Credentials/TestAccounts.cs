namespace Lifestone.Client.Session.Credentials;

/// <summary>
/// The four test accounts that automation may log in to (M4 D31) and the characters each one holds: the one list in code.
/// <c>tools\lib\Play.psm1</c> keeps the same keys in <c>$AutomatedAccounts</c> (a test pins that the two agree), and
/// <see cref="AutomatedAccountRule"/> refuses any other account for an automated run. Keys name entries of
/// <c>server\runtime\secrets.json</c> (names only, never a password).
/// </summary>
public static class TestAccounts
{
    /// <summary>The magic lane's account and the baseline characters' (<c>accounts.test</c>).</summary>
    public const string Test = PlayAccounts.TestKey;

    /// <summary>The melee lane's account (M4 D31): Holtburg Brawler.</summary>
    public const string Melee = "test-melee";

    /// <summary>The archer lane's account (M4 D31): Holtburg Archer.</summary>
    public const string Archer = "test-archer";

    /// <summary>The tools lane's account (M4 D39): Lifestone Throwaway, the character the throwaway and mod-verb tests create, level and purge, and Lifestone Tools, its purge caller (M4 D43: created once, never levelled or reset).</summary>
    public const string Tools = "test-tools";

    /// <summary>The local model's own account (the owner's decision): Qwinnie, and no lane of any gate.</summary>
    public const string Qwinnie = "qwinnie";

    /// <summary>The real buff bot's account (M6 D142, the owner, 2026-11-21): Koji the Enchanter, run only by its own windowless client and its own tools, and no lane of any gate.</summary>
    public const string BuffBot = "buffbot";

    /// <summary>The real buff bot's character (M6 D142).</summary>
    public const string BuffBotCharacter = "Koji the Enchanter";

    /// <summary>The live test character's account (docs/session.md section 219): Dora, whose build is granted, and nothing else logs in there.</summary>
    public const string Wren = "wren";
    public const string WrenCharacter = "Wren the Blurry";

    public const string Dora = "dora";

    /// <summary>The live test character.</summary>
    public const string DoraCharacter = "Dora";

    /// <summary>The swordsman's own account (docs/hazzard.md, "Starting him"): Hazzard, and no lane of any gate.</summary>
    public const string Hazzard = "hazzard";

    /// <summary>The climber who fights with a sword and a shield.</summary>
    public const string HazzardCharacter = "Hazzard";

    /// <summary>The account keys, in lane order, then the model's own, the bot's, the live test character's, Wren's and the swordsman's.</summary>
    public static IReadOnlyList<string> Keys { get; } = [Test, Melee, Archer, Tools, Qwinnie, BuffBot, Dora, Wren, Hazzard];

    /// <summary>Per account key, its characters.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Characters { get; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        [Test] = ["Lifestone Smoke", "Lifestone Loopback", "BSD Mage", "Holtburg Hunter", "Winnie"],
        [Melee] = ["Holtburg Brawler"],
        [Archer] = ["Holtburg Archer"],
        [Tools] = ["Lifestone Throwaway", "Lifestone Tools"],
        [Qwinnie] = ["Qwinnie"],
        [BuffBot] = [BuffBotCharacter],
        [Wren] = [WrenCharacter],
        [Dora] = [DoraCharacter],
        [Hazzard] = [HazzardCharacter],
    };

    /// <summary>True when <paramref name="account"/> is one of the keys (ordinal, case-sensitive).</summary>
    public static bool IsTestAccount(string? account) => account is not null && Characters.ContainsKey(account);

    /// <summary>The account key that holds <paramref name="characterName"/> (ignoring case), or null when no test account does.</summary>
    public static string? AccountOf(string characterName)
    {
        ArgumentNullException.ThrowIfNull(characterName);
        foreach (var (key, names) in Characters)
        {
            if (names.Any(n => string.Equals(n, characterName, StringComparison.OrdinalIgnoreCase)))
            {
                return key;
            }
        }

        return null;
    }
}
