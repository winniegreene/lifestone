namespace Lifestone.ServerMod.Tests.Core;

public sealed class FreshVillaTests
{
    [Fact]
    public void Only_the_replacement_can_clear_the_pending_owners_vacant_villa()
    {
        var pending = new AccountCharacter(10, "Qwinnie", false, 1, false);
        Assert.True(FormerVilla.Applies("Qwinnie", "qwinnie", pending));
        Assert.False(FormerVilla.Applies("Winnie", "qwinnie", pending));
        Assert.False(FormerVilla.Applies("Qwinnie", "test", pending));
        Assert.False(FormerVilla.Applies("Qwinnie", "qwinnie", pending with { IsOnline = true }));
        Assert.False(FormerVilla.Applies("Qwinnie", "qwinnie", pending with { DeleteTime = 0 }));
        Assert.False(FormerVilla.Applies("Qwinnie", "qwinnie", pending with { Name = "Dora" }));
        var former = new FormerVilla(10, 1423, 123);
        Assert.True(former.MayClear(10, 11, 123, 1423, null, true));
        Assert.False(former.MayClear(10, 10, 123, 1423, null, true));
        Assert.False(former.MayClear(12, 11, 123, 1423, null, true));
        Assert.False(former.MayClear(10, 11, 123, 1423, 12, true));
        Assert.False(former.MayClear(10, 11, 123, 1423, 10, true));
        Assert.False(former.MayClear(10, 11, 124, 1423, null, true));
        Assert.False(former.MayClear(10, 11, 123, 1426, null, true));
        Assert.False(former.MayClear(10, 11, 123, 1423, null, false));
    }
}
