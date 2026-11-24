using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Lifestone.Data.Physics.Primitives;

namespace Lifestone.RetailOracle;

/// <summary>
/// The retail oracle's verbs (docs/retail-oracle.md). Each differential verb calls one retail collision function and Lifestone's port of it on the same
/// inputs and compares the results bit for bit. Exit code 0: every sample the same; 1: a difference (listed); 2: a bad command line.
/// </summary>
internal static unsafe partial class Program
{
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;

    /// <summary>Every differential verb, in the order <c>sweep</c> runs them.</summary>
    private static (string Name, Func<RetailImage, Options, int> Run)[] Differential =>
    [
        ("sphere-toc", SphereTimeOfCollision),
        ("which-side", WhichSide),
        .. PrimitiveVerbs,
        .. MoveVerbs,
        .. WorldVerbs,
        .. BspVerbs,
        .. StepVerbs,
        .. FrameVerbs,
        .. LockstepVerbs,
        .. MotionVerbs,
        .. CastVerbs,
    ];

    public static int Main(string[] args)
    {
        if (Environment.Is64BitProcess)
        {
            Console.Error.WriteLine("the retail client is 32-bit: run this tool with the 32-bit dotnet.exe (docs/retail-oracle.md)");
            return 2;
        }

        if (args.Length == 0)
        {
            Console.Error.WriteLine($"usage: RetailOracle <map|sweep|{string.Join('|', Differential.Select(d => d.Name))}> [--client=PATH] [--samples=N] [--seed=N] [--fpu=53|24]");
            return 2;
        }

        var options = Options.Parse(args.Skip(1));
        var policy = new ImportPolicy();
        var image = RetailImage.Map(options.Client, policy, Console.Out);
        Fpu.Configure(options.FpuBits);
        Crash.Install(image);
        RunInitialisers(image, options.AllInitialisers);
        ClientWorld.Install(image, options.Client);
        Console.WriteLine($"x87 control word 0x{Fpu.Read():X5} (precision {options.FpuBits}-bit, as ClientMain::ConfigureFPU, 11.4186 0x00401120, sets 53)");
        var verb = args[0];
        int result;
        if (verb == "map")
        {
            result = MapReport(policy);
        }
        else if (verb == "sweep")
        {
            result = Sweep(image, options);
        }
        else if (Differential.FirstOrDefault(d => d.Name == verb) is { Run: not null } found)
        {
            result = found.Run(image, options);
        }
        else
        {
            Console.Error.WriteLine($"unknown verb '{verb}'");
            return 2;
        }

        Console.WriteLine($"x87 control word after: 0x{Fpu.Read():X5}");
        return result;
    }

    /// <summary>Runs every differential verb on the same options and prints one line each; 1 when any differs.</summary>
    private static int Sweep(RetailImage image, Options o)
    {
        var worst = 0;
        foreach (var (name, run) in Differential)
        {
            // Each verb reports its own requests; over a whole sweep the list outgrew the 32-bit address space (a fatal error in the hook).
            ClientWorld.Requests.Clear();
            worst = Math.Max(worst, run(image, o));
        }

        Console.WriteLine();
        Console.WriteLine("sweep summary:");
        foreach (var line in Tally.Lines)
        {
            Console.WriteLine("  " + line);
        }

        return worst;
    }

    private static int MapReport(ImportPolicy policy)
    {
        foreach (var real in policy.RealImports)
        {
            Console.WriteLine("  real: " + real);
        }

        Console.WriteLine($"  trapped: {policy.TrappedImports.Count} imports (every other function of KERNEL32 and MSVCR70, and all of ADVAPI32, USER32, GDI32, WSOCK32, DSOUND, WINMM, ole32, OLEAUT32, SHELL32, RPCRT4, IMM32, COMCTL32, VERSION, MSACM32, MSVCP70, zlib1)");
        return 0;
    }

    /// <summary>
    /// <c>CSphere::find_time_of_collision</c> (11.6096 0x00537630, 11.4186 0x005368F0; <c>double __stdcall (Vector3 *movement, Vector3 *disp, float radsum)</c>)
    /// against <see cref="PhysSphere.FindTimeOfCollision"/>. ACE's Sphere.FindTimeOfCollision negates both roots (docs/third-party/physics.md, ACE deviation 1).
    /// </summary>
    private static int SphereTimeOfCollision(RetailImage image, Options o)
    {
        var retail = (delegate* unmanaged[Stdcall]<Vector3*, Vector3*, float, double>)image.At(0x00537630);
        var random = new Random(o.Seed);
        var tally = new Tally("sphere-toc");
        for (var i = 0; i < o.Samples; i++)
        {
            var (movement, disp, radsum) = SphereCase(random, i);
            var m = movement;
            var d = disp;
            var theirs = retail(&m, &d, radsum);
            var ours = PhysSphere.FindTimeOfCollision(movement, disp, radsum);
            tally.Add(BitConverter.DoubleToInt64Bits(theirs) == BitConverter.DoubleToInt64Bits(ours), () => string.Create(C, $"movement {V(movement)} disp {V(disp)} radsum {radsum:R}: retail {theirs:R} ours {ours:R}"));
        }

        return tally.Report();
    }

    /// <summary>Inputs that reach every branch: approaching, receding, grazing, overlapping, a movement under the epsilon, and plain random ones.</summary>
    private static (Vector3 Movement, Vector3 Disp, float Radsum) SphereCase(Random r, int i)
    {
        var radsum = (float)(0.05 + (r.NextDouble() * 3.0));
        var dir = Unit(r);
        switch (i % 6)
        {
            case 0: // approaching from outside
                {
                    var disp = dir * (radsum + (float)(r.NextDouble() * 4.0));
                    return (-disp * (float)(0.2 + r.NextDouble()) + (Unit(r) * (float)(r.NextDouble() * radsum)), disp, radsum);
                }

            case 1: // receding
                {
                    var disp = dir * (radsum + (float)(r.NextDouble() * 4.0));
                    return (disp * (float)r.NextDouble(), disp, radsum);
                }

            case 2: // grazing: the movement passes at about the radius sum
                {
                    var disp = dir * (radsum * 3f);
                    var side = Vector3.Normalize(Vector3.Cross(dir, Unit(r)));
                    return ((-disp) + (side * radsum * (float)(0.98 + (r.NextDouble() * 0.04))), disp, radsum);
                }

            case 3: // overlapping already
                return (Unit(r), dir * (radsum * (float)r.NextDouble()), radsum);
            case 4: // a movement about the epsilon
                return (Unit(r) * (float)(r.NextDouble() * 0.0004), dir * (radsum + 1f), radsum);
            default:
                return (Unit(r) * (float)(r.NextDouble() * 6.0), Unit(r) * (float)(r.NextDouble() * 6.0), radsum);
        }
    }

    /// <summary>
    /// <c>Plane::which_side</c> (11.6096 0x00444880, 11.4186 0x00444720; <c>int __thiscall (Plane *this, Vector3 *v, float epsilon)</c>) against
    /// <see cref="PlaneMath.WhichSide"/>. ACE's GetSide adds the epsilon as a bias (ACE deviation 12).
    /// </summary>
    private static int WhichSide(RetailImage image, Options o)
    {
        var retail = (delegate* unmanaged[Thiscall]<Plane*, Vector3*, float, int>)image.At(0x00444880);
        var random = new Random(o.Seed);
        var tally = new Tally("which-side");
        for (var i = 0; i < o.Samples; i++)
        {
            var plane = new Plane(Unit(random), (float)((random.NextDouble() - 0.5) * 200.0));
            var epsilon = (i % 4) switch { 0 => 0.0002f, 1 => 0f, 2 => 0.01f, _ => (float)random.NextDouble() };
            var onPlane = (-plane.D * plane.Normal) + (Vector3.Normalize(Vector3.Cross(plane.Normal, Unit(random))) * (float)(random.NextDouble() * 50.0));
            var off = (i % 3) switch { 0 => 0f, 1 => (float)((random.NextDouble() - 0.5) * epsilon * 4.0), _ => (float)((random.NextDouble() - 0.5) * 20.0) };
            var point = onPlane + (plane.Normal * off);
            var p = plane;
            var v = point;
            var theirs = retail(&p, &v, epsilon);
            var ours = (int)plane.WhichSide(point, epsilon);
            tally.Add(theirs == ours, () => string.Create(C, $"plane {V(plane.Normal)} d {plane.D:R} point {V(point)} epsilon {epsilon:R}: retail {theirs} ours {ours}"));
        }

        return tally.Report();
    }

    private static Vector3 Unit(Random r)
    {
        while (true)
        {
            var v = new Vector3((float)((r.NextDouble() * 2) - 1), (float)((r.NextDouble() * 2) - 1), (float)((r.NextDouble() * 2) - 1));
            var l = v.Length();
            if (l is > 0.05f and <= 1f)
            {
                return v / l;
            }
        }
    }

    private static string V(Vector3 v) => string.Create(C, $"({v.X:R}, {v.Y:R}, {v.Z:R})");

    private sealed class Tally(string name)
    {
        private readonly List<string> _examples = [];

        public int Same { get; private set; }

        public int Different { get; private set; }

        public void Add(bool same, Func<string> describe)
        {
            if (same)
            {
                Same++;
                return;
            }

            Different++;
            if (_examples.Count < Examples)
            {
                _examples.Add(describe());
            }
        }

        /// <summary>How many differing samples a report prints (<c>--examples</c>).</summary>
        public static int Examples { get; set; } = 10;

        /// <summary>Every report line so far, for the sweep's summary.</summary>
        public static List<string> Lines { get; } = [];

        public int Report()
        {
            var line = $"{name}: {Same + Different} samples, {Same} the same bit for bit, {Different} different";
            Lines.Add(line);
            Console.WriteLine(line);
            foreach (var e in _examples)
            {
                Console.WriteLine("  differs: " + e);
            }

            return Different == 0 ? 0 : 1;
        }
    }

    private sealed record Options(string Client, int Samples, int Seed, int FpuBits, uint Cell = 0xA9B4001F, bool AllInitialisers = true, bool ViewAll = false, uint Trace = 0, string Heading = "north", int Walk = 0, float Stride = 1.4f, int Sample = 0)
    {
        public static Options Parse(IEnumerable<string> args)
        {
            var o = new Options(Path.Combine(RepoRoot(), "client", "acclient.exe"), 100_000, 1, 53);
            foreach (var a in args)
            {
                var (key, value) = a.Split('=', 2) is [var k, var v] ? (k, v) : (a, string.Empty);
                o = key switch
                {
                    "--client" => o with { Client = value },
                    "--samples" => o with { Samples = int.Parse(value, C) },
                    "--seed" => o with { Seed = int.Parse(value, C) },
                    "--examples" => SetExamples(o, value is "all" ? int.MaxValue : int.Parse(value, C)),
                    "--fpu" => o with { FpuBits = value is "24" ? 24 : value is "53" ? 53 : throw new ArgumentException("--fpu is 53 or 24") },
                    "--initialisers" => o with { AllInitialisers = value is "all" ? true : value is "hand" ? false : throw new ArgumentException("--initialisers is all or hand") },
                    "--view" => o with { ViewAll = value is "all" ? true : value is "stab" ? false : throw new ArgumentException("--view is stab or all") },
                    "--heading" => o with { Heading = value is "north" or "way" or "random" ? value : throw new ArgumentException("--heading is north, way or random") },
                    "--walk" => o with { Walk = int.Parse(value, C) },
                    "--stride" => o with { Stride = float.Parse(value, C) },
                    "--sample" => o with { Sample = int.Parse(value, C) },
                    "--trace" => o with { Trace = uint.Parse(value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? value[2..] : value, NumberStyles.HexNumber, C) },
                    "--cell" => o with { Cell = uint.Parse(value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? value[2..] : value, NumberStyles.HexNumber, C) },
                    _ => throw new ArgumentException($"unknown option {key}"),
                };
            }

            return o;
        }

        private static Options SetExamples(Options o, int examples)
        {
            Tally.Examples = examples;
            return o;
        }

        private static string RepoRoot()
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            {
                if (File.Exists(Path.Combine(d.FullName, "Lifestone.slnx")))
                {
                    return d.FullName;
                }
            }

            return Directory.GetCurrentDirectory();
        }
    }

    /// <summary>The x87 control word, through the system msvcrt's <c>_control87</c> (the retail code's floating point is x87).</summary>
    private static class Fpu
    {
        private static readonly delegate* unmanaged[Cdecl]<uint, uint, uint> Control87 =
            (delegate* unmanaged[Cdecl]<uint, uint, uint>)NativeLibrary.GetExport(NativeLibrary.Load(Path.Combine(Environment.SystemDirectory, "msvcrt.dll")), "_control87");

        /// <summary>As retail <c>ClientMain::ConfigureFPU</c> (11.4186 0x00401120): the precision (_MCW_PC 0x30000: 53-bit 0x10000, or 24-bit 0x20000 to test), round to nearest (_MCW_RC 0x300 cleared), projective infinity (_MCW_IC 0x40000 cleared).</summary>
        public static void Configure(int bits)
        {
            _ = Control87(bits == 24 ? 0x20000u : 0x10000u, 0x30000u);
            _ = Control87(0u, 0x300u);
            _ = Control87(0u, 0x40000u);
        }

        public static uint Read() => Control87(0u, 0u);
    }
}
