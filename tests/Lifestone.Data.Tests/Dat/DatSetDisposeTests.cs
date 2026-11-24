using DatReaderWriter.DBObjs;
using Lifestone.Data.Dat;

namespace Lifestone.Data.Tests.Dat;

/// <summary>
/// <see cref="DatSet.Dispose"/> closes the files under the read lock and refuses reads after it, so a worker still decoding
/// when its host closes the dats gets an <see cref="ObjectDisposedException"/>, not a read of unmapped memory (which ended
/// the test process with an access violation).
/// </summary>
public sealed class DatSetDisposeTests
{
    [RequiresDatsFact]
    public void A_read_after_dispose_throws_and_a_second_dispose_is_quiet()
    {
        var dats = DatSet.Open();
        Assert.True(dats.TryGetPortal<MotionTable>(0x09000001, out _)); // the human motion table, read while open
        dats.Dispose();

        Assert.Throws<ObjectDisposedException>(() => dats.TryGetPortal<MotionTable>(0x09000001, out _));
        Assert.Throws<ObjectDisposedException>(() => dats.TryGetCell<LandBlock>(0xA9B4FFFF, out _));
        Assert.Throws<ObjectDisposedException>(() => dats.Read(d => 0));
        dats.Dispose();
    }
}
