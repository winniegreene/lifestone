namespace Lifestone.Client.Session.Autopilot.Steer;

/// <summary>The host's camera for the <c>capture</c> order. The read-back is the game thread's cost; saving is done elsewhere.</summary>
public interface ISteerCamera
{
    /// <summary>Reads the frame back now, on the game thread, and leaves the saving to another thread.</summary>
    /// <param name="name">The screenshot's name (a checked file name, without the extension).</param>
    /// <returns>The shot on its way to disk; null when no frame could be read.</returns>
    SteerShot? Take(string name);
}

/// <summary>One screenshot on its way to disk, and what it cost.</summary>
/// <param name="readbackMilliseconds">The game thread's time reading the frame back.</param>
/// <param name="priorFrameMilliseconds">The whole frame before the capture.</param>
/// <param name="width">The frame's width.</param>
/// <param name="height">The frame's height.</param>
public sealed class SteerShot(double readbackMilliseconds, double priorFrameMilliseconds, int width, int height)
{
    private volatile bool _saved;
    private volatile string? _failure;

    /// <summary>The game thread's time reading the frame back.</summary>
    public double ReadbackMilliseconds { get; } = readbackMilliseconds;

    /// <summary>The whole frame before the capture.</summary>
    public double PriorFrameMilliseconds { get; } = priorFrameMilliseconds;

    /// <summary>The frame's width.</summary>
    public int Width { get; } = width;

    /// <summary>The frame's height.</summary>
    public int Height { get; } = height;

    /// <summary>The whole frame that paid for the read-back; null until the next frame has begun. Game thread only.</summary>
    public double? FrameMilliseconds { get; set; }

    /// <summary>True once the file is on disk.</summary>
    public bool Saved => _saved;

    /// <summary>Why the file could not be saved; null when it was or is still on its way.</summary>
    public string? Failure => _failure;

    /// <summary>The file is on disk.</summary>
    public void MarkSaved() => _saved = true;

    /// <summary>The file could not be saved.</summary>
    /// <param name="why">Why.</param>
    public void MarkFailed(string why) => _failure = why;
}

/// <summary>The host's off-screen figure for the <c>doll_render</c> probe (docs/autopilot-steer-contract.md, "The doll picture"). Game thread only.</summary>
public interface ISteerDoll
{
    /// <summary>
    /// Starts one render of her figure in <paramref name="stance"/> (<c>combat</c> or <c>rest</c>), to be written as <paramref name="file"/> (a path under the run folder). Returns the render under way, or a refusal by name
    /// (<c>no-stance</c>: her motion table has no ready pose for the stance; <c>no-figure</c>: the figure cannot be made now) with its reason.
    /// </summary>
    /// <param name="stance">The stance.</param>
    /// <param name="file">The run-folder path of the PNG.</param>
    /// <param name="refusal">The refusal's name and reason; null when a render started.</param>
    SteerDollRender? Render(string stance, string file, out (string Name, string Detail)? refusal);
}

/// <summary>One doll render under way: posed, drawn by a later frame, read back on the game thread and saved on the spool's thread.</summary>
/// <param name="stance">The stance drawn.</param>
/// <param name="width">The picture's width.</param>
/// <param name="height">The picture's height.</param>
public sealed class SteerDollRender(string stance, int width, int height)
{
    private volatile bool _saved;
    private volatile string? _failure;

    /// <summary>The stance drawn.</summary>
    public string Stance { get; } = stance;

    /// <summary>The picture's width.</summary>
    public int Width { get; } = width;

    /// <summary>The picture's height.</summary>
    public int Height { get; } = height;

    /// <summary>The motion style held (the combat pose's <c>MotionStance</c>), or 0 for the rest pose.</summary>
    public uint Style { get; init; }

    /// <summary>True when the stance took a launcher for a bow (<c>CombatStances.StyleTodo</c>).</summary>
    public bool StyleAssumed { get; init; }

    /// <summary>The game thread's whole time on the render, in milliseconds: <see cref="SetupMilliseconds"/>, <see cref="PoseMilliseconds"/> and <see cref="ReadbackMilliseconds"/> added; null until the read-back is done. Game thread only.</summary>
    public double? MainThreadMilliseconds { get; set; }

    /// <summary>Making the figure and its view, in milliseconds; null until known. Game thread only.</summary>
    public double? SetupMilliseconds { get; set; }

    /// <summary>The view's poses of the figure (its meshes built), in milliseconds; null until known. Game thread only.</summary>
    public double? PoseMilliseconds { get; set; }

    /// <summary>Reading the picture back and freeing the view, in milliseconds; null until known. Game thread only.</summary>
    public double? ReadbackMilliseconds { get; set; }

    /// <summary>The whole frame that drew the figure, in milliseconds; null until known. Game thread only.</summary>
    public double? FrameMilliseconds { get; set; }

    /// <summary>True when the picture's corner pixel read back fully transparent (the background check); null until read back. Game thread only.</summary>
    public bool? Transparent { get; set; }

    /// <summary>True once the file is on disk.</summary>
    public bool Saved => _saved;

    /// <summary>Why the render or its file failed; null when it did or is still under way.</summary>
    public string? Failure => _failure;

    /// <summary>The file is on disk.</summary>
    public void MarkSaved() => _saved = true;

    /// <summary>The render or its file failed.</summary>
    /// <param name="why">Why.</param>
    public void MarkFailed(string why) => _failure = why;
}
