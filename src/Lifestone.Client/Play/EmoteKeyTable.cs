namespace Lifestone.Client.Play;

/// <summary>
/// The emote keys' commands: the 91 (input action, motion command) pairs <c>ACCmdInterp::InitializeEmoteInputActionHash</c> (11.6096 0x0058C340) puts in
/// <c>m_hashEmoteInputActionsToCommands</c>, read from the 11.6096 client's data (the ids the function pushes). The first four actions are in the movement map 4, the rest in the emote
/// map 0x10000006 (ActionMap 0x26000000); the names in the comments are the actions' (string table 0x23000005). A press of one hands its command to the command interpreter
/// (<c>ACCmdInterp::SetMotion</c> 0x0058C140), docs/retail-ui.md section 10.1.
/// </summary>
public static class EmoteKeyTable
{
    private static readonly Dictionary<uint, uint> Commands = new()
    {
        [0x10000094] = 0x41000003, // Ready
        [0x10000095] = 0x41000012, // Crouch
        [0x10000096] = 0x41000013, // Sit
        [0x10000097] = 0x41000014, // Lay Down
        [0x100000CF] = 0x430000EA, // Shake Fist State
        [0x100000C7] = 0x430000EB, // Pray State
        [0x100000A1] = 0x430000EC, // Bow Deep State
        [0x100000A4] = 0x430000ED, // Clap Hands State
        [0x100000A6] = 0x430000EE, // Cross Arms State
        [0x100000D2] = 0x430000EF, // Shiver State
        [0x100000BE] = 0x430000F0, // Point State
        [0x100000E6] = 0x430000F1, // Wave State
        [0x1000009B] = 0x430000F2, // Akimbo State
        [0x100000CA] = 0x430000F3, // Salute State
        [0x100000CD] = 0x430000F4, // Scratch Head State
        [0x100000E1] = 0x430000F5, // Tap Foot State
        [0x100000B3] = 0x430000F6, // Lean State
        [0x100000B0] = 0x430000F7, // Kneel State
        [0x100000BC] = 0x430000F8, // Plead State
        [0x1000009A] = 0x420000F9, // ATOYOT State
        [0x100000D9] = 0x430000FA, // Slouch State
        [0x100000DE] = 0x430000FB, // Surrender State
        [0x100000EC] = 0x430000FC, // Woah State
        [0x100000EA] = 0x430000FD, // Winded State
        [0x100000DB] = 0x43000118, // Snow Angel State
        [0x100000A8] = 0x4300011A, // Curtsey State
        [0x10000098] = 0x4300011B, // AFK State
        [0x100000B4] = 0x4300011C, // Meditate State
        [0x100000D5] = 0x4300013D, // Sit State
        [0x100000D7] = 0x4300013E, // Sit Crosslegged State
        [0x100000D6] = 0x4300013F, // Sit Back State
        [0x100000C2] = 0x43000140, // Point Left State
        [0x100000C4] = 0x43000141, // Point Right State
        [0x100000DF] = 0x43000142, // Talk to the Hand State
        [0x100000C0] = 0x43000143, // Point Down State
        [0x100000AA] = 0x43000144, // Drudge Dance State
        [0x100000C5] = 0x43000145, // Possum State
        [0x100000C8] = 0x43000146, // Read State
        [0x100000E3] = 0x43000147, // Thinker State
        [0x100000AC] = 0x43000148, // Have a Seat State
        [0x1000009C] = 0x43000149, // At Ease State
        [0x100000A2] = 0x1300004C, // Cheer
        [0x100000A7] = 0x1300007F, // Cry
        [0x100000CE] = 0x13000079, // Shake Fist
        [0x1000009D] = 0x1300007A, // Beckon
        [0x1000009E] = 0x1300007B, // Be Seeing You
        [0x1000009F] = 0x1300007C, // Blow Kiss
        [0x100000A0] = 0x1300007D, // Bow Deep
        [0x100000A3] = 0x1300007E, // Clap Hands
        [0x100000B2] = 0x13000080, // Laugh
        [0x100000B6] = 0x13000081, // Mime Eating
        [0x100000B5] = 0x13000082, // Mime Drinking
        [0x100000B8] = 0x13000083, // Nod
        [0x100000BD] = 0x13000084, // Point
        [0x100000D0] = 0x13000085, // Shake Head
        [0x100000D4] = 0x13000086, // Shrug
        [0x100000E5] = 0x13000087, // Wave
        [0x10000099] = 0x13000088, // Akimbo
        [0x100000AD] = 0x13000089, // Hearty Laugh
        [0x100000C9] = 0x1300008A, // Salute
        [0x100000CC] = 0x1300008B, // Scratch Head
        [0x100000DA] = 0x1300008C, // Smack Head
        [0x100000E0] = 0x1300008D, // Tap Foot
        [0x100000E8] = 0x1300008E, // Wave High
        [0x100000E7] = 0x1300008F, // Wave Low
        [0x100000ED] = 0x13000090, // Yawn and Stretch
        [0x100000A5] = 0x13000091, // Cringe
        [0x100000AF] = 0x13000092, // Kneel
        [0x100000BB] = 0x13000093, // Plead
        [0x100000D1] = 0x13000094, // Shiver
        [0x100000D3] = 0x13000095, // Shoo
        [0x100000D8] = 0x13000096, // Slouch
        [0x100000DC] = 0x13000097, // Spit
        [0x100000DD] = 0x13000098, // Surrender
        [0x100000EB] = 0x13000099, // Woah
        [0x100000E9] = 0x1300009A, // Winded
        [0x100000EE] = 0x1200009B, // YMCA
        [0x100000C6] = 0x130000CA, // Pray
        [0x100000B7] = 0x130000CB, // Mock
        [0x100000E2] = 0x130000CC, // Teapot
        [0x100000E4] = 0x13000119, // Warm Hands
        [0x100000B9] = 0x1300014A, // Nudge Left
        [0x100000BA] = 0x1300014B, // Nudge Right
        [0x100000C1] = 0x1300014C, // Point Left
        [0x100000C3] = 0x1300014D, // Point Right
        [0x100000BF] = 0x1300014E, // Point Down
        [0x100000B1] = 0x1300014F, // Knock
        [0x100000CB] = 0x13000150, // Scan Horizon
        [0x100000A9] = 0x13000151, // Drudge Dance
        [0x100000AB] = 0x13000152, // Have a Seat
        [0x100000AE] = 0x13000135, // Helper
    };

    /// <summary>The pairs, by action.</summary>
    public static IReadOnlyDictionary<uint, uint> All => Commands;

    /// <summary>The motion command of the emote action <paramref name="action"/>, or false when it is not an emote.</summary>
    public static bool TryGet(uint action, out uint motion) => Commands.TryGetValue(action, out motion);
}
