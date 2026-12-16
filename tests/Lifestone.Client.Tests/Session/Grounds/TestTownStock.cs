using System.Numerics;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// A test-made town stock line for the mechanics of a stop in another town: no ground profile buys a Mana Tincture (docs/autopilot-rules.md, the drinks), so the tests that prove the stop add this line to a ground themselves. It is
/// the line the Cave's profile held: Ludora the Healer 2229 of Dryreach sells the Mana Tincture 27322 at 775 pyreals (her create list, SellPrice 1.55 over Value 500, a SELECT on the world copy), burden 50, keep 30, trip line 10.
/// </summary>
internal static class TestTownStock
{
    /// <summary>Ludora the Healer of Dryreach, as the profiles listed her.</summary>
    public static GroundVendor Ludora { get; } = new("Ludora the Healer", 2229, 0x7DA75026, 0xDA75003C, new Vector3(177.166f, 78.3451f, 18.005f), 0xDA75003C, null, 0, [new VendorWare(27322, "Mana Tincture", 775)]);

    /// <summary>The Mana Tincture line: keep 30, trip line 10, at Ludora in Dryreach.</summary>
    public static TownStockLine ManaTincture { get; } = new(27322, "Mana Tincture", 30, 10, 775, 50, "Dryreach", Ludora);

    /// <summary><paramref name="ground"/> with <see cref="ManaTincture"/> first on its town stock.</summary>
    public static HuntingGround WithTincture(HuntingGround ground) => ground with { TownStock = [ManaTincture, .. ground.TownStock] };
}
