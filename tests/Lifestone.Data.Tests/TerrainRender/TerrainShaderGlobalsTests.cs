using System.Globalization;
using System.Text.RegularExpressions;
using Lifestone.Client.Tests;

namespace Lifestone.Data.Tests.TerrainRender;

/// <summary>
/// The terrain shader reads its lighting and fog from the render contract's <em>global</em> uniforms
/// (docs/render-contract.md §1), which <c>RenderGlobals</c> drives for every Lifestone shader. A global the project does
/// not declare, or declares with another type, fails the shader compile at run time (the golden test would then fail
/// with large differences); this pins it at test time.
/// </summary>
public sealed partial class TerrainShaderGlobalsTests
{
    /// <summary>The contract's terrain inputs (render-contract.md §1, §5): sun, landscape ambient, fog, mip cap.</summary>
    private static readonly string[] TerrainGlobals =
        ["ac_sun_dir", "ac_sun_color", "ac_land_ambient", "ac_fog_color", "ac_fog_start", "ac_fog_end", "ac_fog_enabled", "ac_max_mip_level"];

    [Fact]
    public void Terrain_lighting_and_fog_are_the_project_s_global_uniforms_with_matching_types()
    {
        var shader = Code(File.ReadAllText(RepoFile("src", "Lifestone.Game", "shaders", "terrain", "terrain.gdshader")));
        var project = File.ReadAllText(RepoFile("src", "Lifestone.Game", "project.godot"));

        var declared = ProjectGlobals().Matches(project).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        var used = ShaderGlobals().Matches(shader).ToDictionary(m => m.Groups[2].Value, m => m.Groups[1].Value);

        foreach (var name in TerrainGlobals)
        {
            Assert.True(used.ContainsKey(name), $"terrain.gdshader must read '{name}' as a global uniform");
        }

        foreach (var (name, type) in used)
        {
            Assert.True(declared.TryGetValue(name, out var projectType), $"'{name}' is not in project.godot [shader_globals]");
            Assert.Equal(projectType, type);
        }

        // No material-uniform fallback for the contract's inputs: one driver (RenderGlobals) lights everything.
        Assert.DoesNotMatch(new Regex(@"(?<!global\s)\buniform\s+\w+\s+ac_\w+"), shader);
        Assert.DoesNotContain("AC_GLOBAL_UNIFORMS", shader, StringComparison.Ordinal);
    }

    [Fact]
    public void The_written_copy_of_the_option_globals_starts_at_the_project_s_values()
    {
        // RenderGlobals.Written answers for globals Godot cannot read back outside the editor, so before the first write it holds what project.godot declares.
        var project = File.ReadAllText(RepoFile("src", "Lifestone.Game", "project.godot"));
        var source = File.ReadAllText(RepoFile("src", "Lifestone.Game", "scripts", "Render", "RenderGlobals.cs"));
        var declared = ProjectGlobalValues().Matches(project).ToDictionary(m => m.Groups[1].Value, m => (Type: m.Groups[2].Value, Value: m.Groups[3].Value));
        var names = GlobalNames().Matches(source).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        var written = source[source.IndexOf("public static class Written", StringComparison.Ordinal)..];
        var copies = WrittenCopies().Matches(written).ToList();

        Assert.Equal(["TextureFilter", "TextureMipBias", "LandMipFloor", "SurfaceMipFloor", "DetailOn", "MaxMipLevel"], copies.Select(static m => m.Groups[2].Value));
        foreach (var copy in copies)
        {
            var (type, member, initial) = (copy.Groups[1].Value, copy.Groups[2].Value, copy.Groups[3].Value);
            var global = names[member];
            Assert.True(declared.TryGetValue(global, out var inProject), $"'{global}' is not in project.godot [shader_globals]");
            Assert.Equal(inProject.Type, type);
            var start = initial.Length == 0 ? (type == "bool" ? "false" : "0") : initial.TrimEnd('f');
            if (type == "float")
            {
                Assert.Equal(double.Parse(inProject.Value, CultureInfo.InvariantCulture), double.Parse(start, CultureInfo.InvariantCulture));
            }
            else
            {
                Assert.Equal(inProject.Value, start);
            }
        }
    }

    [Fact]
    public void Only_RenderGlobals_writes_the_option_globals_so_its_written_copy_stays_true()
    {
        // The written copy is the only readable source of these globals outside the editor: a direct GlobalShaderParameterSet elsewhere would leave it stale.
        var scripts = RepoFile("src", "Lifestone.Game", "scripts");
        var renderGlobals = RepoFile("src", "Lifestone.Game", "scripts", "Render", "RenderGlobals.cs");
        var source = File.ReadAllText(renderGlobals);
        var names = GlobalNames().Matches(source).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        string[] options = ["TextureFilter", "TextureMipBias", "LandMipFloor", "SurfaceMipFloor", "DetailOn", "MaxMipLevel"];
        var direct = new Regex(
            @"GlobalShaderParameterSet\(\s*(?:" + string.Join('|', options.Select(o => $@"(?:RenderGlobals\.)?{o}\b|""{Regex.Escape(names[o])}""")) + ")");

        var offenders = Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories)
            .Where(f => !string.Equals(Path.GetFullPath(f), Path.GetFullPath(renderGlobals), StringComparison.OrdinalIgnoreCase))
            .Where(f => direct.IsMatch(Code(File.ReadAllText(f))))
            .Select(f => Path.GetRelativePath(scripts, f))
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Terrain_uses_the_landscape_ambient_not_the_object_ambient()
    {
        // CLandBlockStruct::calc_lighting lights terrain with ambient_color x ambient_level; ac_ambient is the object
        // ambient ambient_color x (ambient_level + 0.2 |sunlight|) (LScape::calc_object_light), brighter by design.
        var shader = Code(File.ReadAllText(RepoFile("src", "Lifestone.Game", "shaders", "terrain", "terrain.gdshader")));
        Assert.Matches(new Regex(@"ac_sun_color\s*\*\s*d\s*\+\s*ac_land_ambient"), shader);
        Assert.DoesNotMatch(new Regex(@"\bac_ambient\b"), shader);
    }

    [Fact]
    public void Every_sampler_the_anisotropic_path_reads_carries_the_anisotropic_hint()
    {
        // RenderDeviceD3D::SetSamplerFilterMode (11.6096 0x005A4460) turns every LINEAR sampler ANISOTROPIC, the landscape's
        // included. Godot applies the viewport's anisotropy only to a sampler with a *_anisotropic hint, so a textureGrad on
        // any other sampler would draw as Trilinear.
        var shader = Code(File.ReadAllText(RepoFile("src", "Lifestone.Game", "shaders", "terrain", "terrain.gdshader")));
        var hints = SamplerHints().Matches(shader).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        var graded = GradSamples().Matches(shader).Select(m => m.Groups[1].Value).Distinct().ToList();

        Assert.Equal(["terrain_layers", "alpha_layers"], graded);
        foreach (var sampler in graded)
        {
            Assert.Contains("filter_linear_mipmap_anisotropic", hints[sampler], StringComparison.Ordinal);
        }
    }

    /// <summary>The source without comment lines and trailing comments.</summary>
    private static string Code(string source) =>
        string.Join('\n', source.Split('\n').Select(l => l.Contains("//", StringComparison.Ordinal) ? l[..l.IndexOf("//", StringComparison.Ordinal)] : l));

    private static string RepoFile(params string[] parts) => RepositoryFiles.PathOf(parts);

    [GeneratedRegex(@"(?m)^(\w+)=\{\s*""type"":\s*""(\w+)""")]
    private static partial Regex ProjectGlobals();

    [GeneratedRegex(@"(?m)^(\w+)=\{\s*""type"":\s*""(\w+)"",\s*""value"":\s*([^\s}]+)")]
    private static partial Regex ProjectGlobalValues();

    [GeneratedRegex(@"public const string (\w+) = ""(ac_\w+)"";")]
    private static partial Regex GlobalNames();

    [GeneratedRegex(@"public static (int|float|bool) (\w+) \{ get; internal set; \}(?: = ([^;]+);)?")]
    private static partial Regex WrittenCopies();

    [GeneratedRegex(@"\bglobal\s+uniform\s+(\w+)\s+(\w+)\s*;")]
    private static partial Regex ShaderGlobals();

    [GeneratedRegex(@"\buniform\s+sampler2DArray\s+(\w+)\s*:\s*([^;]+);")]
    private static partial Regex SamplerHints();

    [GeneratedRegex(@"\btextureGrad\s*\(\s*(\w+)")]
    private static partial Regex GradSamples();
}
