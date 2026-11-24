// Follows ACEmulator/ACE@95ef426d Source/ACE.Server/Managers/GuidManager.cs (the dynamic allocator's fields) and Source/ACE.Common/ThreadSafeRandom.cs (its per-thread System.Random) (AGPL-3.0), and Lifestone's
// fight simulator (tools/fight-sim/AceOffline.cs and AceRandom.cs: the offline boot, after the loot simulator on m5/loot-sim). No ACE source is copied (docs/third-party/fight-sim.md).

using System.Reflection;
using System.Runtime.CompilerServices;
using ACE.Common;
using ACE.DatLoader;
using ACE.Entity;
using ACE.Server.Managers;
using ACE.Server.Physics;
using ACE.Server.Physics.Common;
using log4net;
using log4net.Appender;
using log4net.Config;
using log4net.Layout;

namespace Lifestone.LootTable;

/// <summary>Just enough of ACE to build creatures and run the loot factory on them, all in memory (Program.cs says what is never touched).</summary>
internal static class AceOffline
{
    /// <summary>Boots ACE's configuration, the dats, the physics engine object and an in-memory GUID allocator.</summary>
    /// <param name="aceDir">The folder of the ACE build (its Config.js beside it).</param>
    public static void Boot(string aceDir)
    {
        // ACE's own loggers to the error stream, errors only, so the report on the output stream stays the report.
        var repository = LogManager.GetRepository(Assembly.GetEntryAssembly()!);
        var appender = new ConsoleAppender { Target = ConsoleAppender.ConsoleError, Layout = new PatternLayout("ACE %level %logger{1}: %message%newline") };
        appender.ActivateOptions();
        BasicConfigurator.Configure(repository, appender);
        repository.Threshold = log4net.Core.Level.Error;

        // The dats' strings are code page 1252 (ACE.DatLoader BinaryReaderExtensions.ReadObfuscatedString).
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

        // The server's own Config.js: the world and shard connections (127.0.0.1) and the dat folder. Never printed.
        ConfigManager.Initialize(Path.Combine(aceDir, "Config.js"));

        // The spell table (an item's spells and their mana) and the clothing tables (LootGenerationFactory.MutateColor). The cell dat is not needed.
        DatManager.Initialize(ConfigManager.Config.Server.DatFilesDirectory, keepOpen: true, loadCell: false);
        if (DatManager.PortalDat == null)
        {
            throw new InvalidOperationException("the portal dat did not open (ConfigManager.Config.Server.DatFilesDirectory)");
        }

        // The physics engine object, as WorldManager.Initialize makes it (server mode); no landblock is loaded and nothing ticks.
        _ = new PhysicsEngine(new ObjectMaint(), new SmartBox()) { Server = true };

        InstallMemoryGuids();
    }

    /// <summary>
    /// WorldObjectFactory.CreateNewWorldObject takes a GUID from GuidManager's dynamic allocator (GuidManager.cs:353), whose constructor reads the shard's biota table and is built by GuidManager.Initialize, which this tool
    /// never calls. An allocator object with its constructor skipped counts up from ObjectGuid.DynamicMin in memory instead; the GUIDs mean nothing outside this process.
    /// </summary>
    private static void InstallMemoryGuids()
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var allocatorType = typeof(GuidManager).GetNestedType("DynamicGuidAllocator", BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("GuidManager.DynamicGuidAllocator is not in this ACE build");
        var allocator = RuntimeHelpers.GetUninitializedObject(allocatorType);

        void Set(string field, object value) => (allocatorType.GetField(field, Instance)
            ?? throw new InvalidOperationException($"DynamicGuidAllocator.{field} is not in this ACE build")).SetValue(allocator, value);
        Set("min", ObjectGuid.DynamicMin);
        Set("max", ObjectGuid.DynamicMax);
        Set("current", ObjectGuid.DynamicMin);
        Set("name", "loot-table (memory only)");
        Set("recycledGuids", new Queue<Tuple<DateTime, uint>>());
        Set("availableIDs", new LinkedList<(uint start, uint end)>());

        (typeof(GuidManager).GetField("dynamicAlloc", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("GuidManager.dynamicAlloc is not in this ACE build")).SetValue(null, allocator);
    }

    private static readonly ThreadLocal<Random> RandomSource = typeof(ThreadSafeRandom).GetField("random", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as ThreadLocal<Random>
        ?? throw new InvalidOperationException("TODO(loot-table-ace-random): ACE's ThreadSafeRandom holds no static ThreadLocal<Random> named 'random'; its rolls cannot be seeded");

    /// <summary>Seeds ACE's rolls on this thread, so one seed draws the same corpses in every process; proves the hook on its first use.</summary>
    /// <param name="seed">The seed.</param>
    public static void Seed(int seed)
    {
        RandomSource.Value = new Random(seed);
        var first = ThreadSafeRandom.Next(0, int.MaxValue - 1);
        RandomSource.Value = new Random(seed);
        if (ThreadSafeRandom.Next(0, int.MaxValue - 1) != first)
        {
            throw new InvalidOperationException("TODO(loot-table-ace-random): seeding ACE's ThreadSafeRandom did not repeat its rolls");
        }

        RandomSource.Value = new Random(seed);
    }
}
