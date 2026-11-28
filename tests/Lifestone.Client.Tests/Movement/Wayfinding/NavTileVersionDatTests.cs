using System.Security.Cryptography;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The guard on <see cref="NavMap.TileVersion"/>: a fingerprint of real tiles (each node's flags and height, each coarse region's cell and size) recorded with the version. A change to the tile builder or the regions that moves the
/// fingerprint fails here until the version is raised and the fingerprint recorded again, so a world routes file built from the old tiles is refused by name (<see cref="WorldRoutes.Load(Stream, int)"/>). Reads the dats and skips
/// without them.
/// </summary>
public sealed class NavTileVersionDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    /// <summary>The version the fingerprint was recorded at.</summary>
    private const int RecordedVersion = 1;

    /// <summary>The fingerprint of <see cref="Blocks"/> at <see cref="RecordedVersion"/>.</summary>
    private const string RecordedFingerprint = "5340312E80CA17E6";

    /// <summary>Holtburg's town, the Aerlinthe Reservoir Portal's slope (0xB5EA), the Aerlinthe landing (0xBAE8) and the crater's rim (0xB8EE): buildings, walkable slopes, water and cliffs.</summary>
    private static readonly (byte X, byte Y)[] Blocks = [(0xA9, 0xB4), (0xB5, 0xEA), (0xBA, 0xE8), (0xB8, 0xEE)];

    private DatSet Dats => fixture.Dats;

    [RequiresDatsFact]
    public void The_tiles_fingerprint_is_the_one_recorded_at_this_tile_version()
    {
        var collision = new LandblockCollisionBuilder(Dats);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var (x, y) in Blocks)
        {
            var coord = new LandblockCoord(x, y);
            var neighbours = new List<LandblockCollision>(8);
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    if ((dx != 0 || dy != 0) && coord.Offset(dx, dy) is { } near && LandDefs.IsOnMap(near))
                    {
                        neighbours.Add(collision.Build(near));
                    }
                }
            }

            var tile = NavTileBuilder.Build(collision.Build(coord), new NavBuildOptions { Neighbours = neighbours });
            var map = new NavMap();
            map.Attach(tile);
            hash.AppendData(MemoryMarshalBytes(tile.Flags));
            hash.AppendData(MemoryMarshalBytes(tile.Z.Select(z => (int)MathF.Round(z * 100f)).ToArray()));
            foreach (var region in map.RegionsOf(tile.LandblockId))
            {
                hash.AppendData(BitConverter.GetBytes(region.Cell));
                hash.AppendData(BitConverter.GetBytes(region.Nodes));
            }
        }

        var fingerprint = Convert.ToHexString(hash.GetHashAndReset())[..16];
        Assert.True(
            NavMap.TileVersion == RecordedVersion && fingerprint == RecordedFingerprint,
            $"the tiles' fingerprint is {fingerprint} at NavMap.TileVersion {NavMap.TileVersion}; recorded {RecordedFingerprint} at {RecordedVersion}. A change to the tiles or their regions raises NavMap.TileVersion and records the new fingerprint here (and the land graph is built again with the world walk's graph verb)");
    }

    private static byte[] MemoryMarshalBytes<T>(T[] values)
        where T : unmanaged => System.Runtime.InteropServices.MemoryMarshal.AsBytes(values.AsSpan()).ToArray();
}
