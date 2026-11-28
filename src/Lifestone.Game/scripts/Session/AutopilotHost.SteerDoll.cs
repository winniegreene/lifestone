using System.Collections.Concurrent;
using Godot;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Game.Core;
using Lifestone.Game.RetailUi;

namespace Lifestone.Game.Sessions;

/// <summary>The steer desk's <c>doll_render</c> probe on the Godot side (docs/autopilot-steer-contract.md, "The doll picture").</summary>
public sealed partial class AutopilotHost
{
    private SteerDoll? _steerDoll;

    /// <summary>
    /// Her figure alone in an off-screen view: a second <see cref="PaperDollFigure"/> drawn by its own <see cref="CharGenViewportBinder"/> into a transparent 400x600 view that is never shown, posed by stance, drawn by one frame,
    /// read back on the game thread and saved as a PNG by the engine's encoder on the spool's thread. The view is freed after the read-back.
    /// </summary>
    private sealed class SteerDoll(AutopilotHost host, string folder) : ISteerDoll
    {
        /// <summary>The picture's size (the format's 400x600).</summary>
        public const int Width = 400;

        /// <summary>The picture's height.</summary>
        public const int Height = 600;

        /// <summary>The frames a render may wait for its pose to be drawn before it fails by name; a pose is drawn by the frame after it is set.</summary>
        private const int MaxWaitFrames = 30;

        private readonly ConcurrentQueue<(SteerDollRender Render, Image Image, string Path)> _waiting = new();
        private Job? _job;

        private sealed class Job(SteerDollRender render, CharGenViewportBinder binder, string path, double setupMilliseconds)
        {
            public SteerDollRender Render { get; } = render;

            public CharGenViewportBinder Binder { get; } = binder;

            public string Path { get; } = path;

            public double SetupMilliseconds { get; } = setupMilliseconds;

            public long? PosedBy { get; set; }

            public int Waited { get; set; }
        }

        public SteerDollRender? Render(string stance, string file, out (string Name, string Detail)? refusal)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            refusal = null;
            if (_job is not null)
            {
                refusal = ("busy", "the last doll picture is still being drawn");
                return null;
            }

            if (host._services is not { } services || host._ui?.Screens?.Context.CharGen?.View3D is not { } data || host._host.Session is not { } session)
            {
                refusal = ("no-figure", "the figure's dat data or the session is not loaded");
                return null;
            }

            var figure = new PaperDollFigure(data, session, GodotLogSink.Instance);
            if (!figure.Update(session.Clock.Now))
            {
                refusal = ("no-figure", "her object or its Setup is not known yet");
                return null;
            }

            uint style = 0;
            var assumed = false;
            if (stance == DollStance.Combat)
            {
                if (!DollStance.TryCombat(session.State, figure.MotionTableId, data.Sources.GetMotionTable, out var pose, out assumed, out var why))
                {
                    Log.Warn(LogCategory, $"autopilot steer: doll_render refused {DollStance.NoStance}: {why}");
                    refusal = (DollStance.NoStance, why);
                    return null;
                }

                figure.HoldPose(pose);
                style = pose.Style;
                Log.Info(LogCategory, "autopilot steer: doll pose", ("style", Lifestone.Client.Session.Contracts.CombatStances.Name(pose.Style)), ("substate", $"0x{pose.Substate:X8}"), ("animation", $"0x{pose.Animation:X8}"), ("frame", pose.Frame), ("table", $"0x{figure.MotionTableId:X8}"), ("assumed", assumed));
            }

            var binder = new CharGenViewportBinder(services, figure, "doll") { Transparent = true };
            host.AddChild(binder);
            binder.Bound(new Rect2I(0, 0, Width, Height), visible: true);
            var render = new SteerDollRender(stance, Width, Height) { Style = style, StyleAssumed = assumed };
            var path = System.IO.Path.Combine(folder, file.Replace('/', System.IO.Path.DirectorySeparatorChar));
            _job = new Job(render, binder, path, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return render;
        }

        /// <summary>Game thread, at the start of a frame (<paramref name="milliseconds"/> is the frame just ended): waits for the pose to be drawn, then reads the picture back and frees the view.</summary>
        public void NoteFrame(double milliseconds)
        {
            if (_job is not { } job)
            {
                return;
            }

            var drawn = (long)Engine.GetFramesDrawn();
            if (job.PosedBy is not { } posedBy)
            {
                if (job.Binder.Redraws > 0)
                {
                    job.PosedBy = drawn; // the pose is set; the first frame drawn after this count has it
                }
                else if (++job.Waited > MaxWaitFrames)
                {
                    End(job, $"the figure was not posed within {MaxWaitFrames} frames");
                }

                return;
            }

            if (drawn <= posedBy)
            {
                if (++job.Waited > MaxWaitFrames)
                {
                    End(job, $"the posed figure was not drawn within {MaxWaitFrames} frames");
                }

                return;
            }

            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            Image? image = null;
            try
            {
                image = job.Binder.View.GetTexture()?.GetImage();
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException)
            {
                Log.Warn(LogCategory, $"autopilot steer: the doll picture could not be read ({e.GetType().Name})");
            }

            if (image is null || image.IsEmpty() || image.GetWidth() != Width || image.GetHeight() != Height)
            {
                var size = image is null ? "none" : $"{image.GetWidth()}x{image.GetHeight()}";
                image?.Dispose();
                End(job, $"the doll picture read back as {size}, not {Width}x{Height}");
                return;
            }

            job.Render.Transparent = image.GetPixel(0, 0).A == 0f; // the background check: the corner is outside the figure at this camera
            var pose = job.Binder.PoseMilliseconds;
            Free(job);
            job.Render.FrameMilliseconds = milliseconds;
            Measure(job, pose, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            _waiting.Enqueue((job.Render, image, job.Path));
            Log.Info(LogCategory, "autopilot steer: doll picture read back", ("stance", job.Render.Stance), ("main_thread_ms", job.Render.MainThreadMilliseconds), ("setup_ms", job.Render.SetupMilliseconds), ("pose_ms", job.Render.PoseMilliseconds), ("readback_ms", job.Render.ReadbackMilliseconds), ("frame_ms", milliseconds), ("transparent", job.Render.Transparent));
        }

        /// <summary>The spool's thread: writes the pictures read back.</summary>
        public void SaveWaiting()
        {
            while (_waiting.TryDequeue(out var job))
            {
                try
                {
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(job.Path)!);
                    var error = job.Image.SavePng(job.Path);
                    if (error == Error.Ok)
                    {
                        job.Render.MarkSaved();
                    }
                    else
                    {
                        job.Render.MarkFailed($"saving the PNG answered {error}");
                    }
                }
                catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
                {
                    job.Render.MarkFailed(e.GetType().Name);
                }
                finally
                {
                    job.Image.Dispose();
                }
            }
        }

        /// <summary>The desk is closing: a render still under way is ended by name and its view freed.</summary>
        public void Abandon()
        {
            if (_job is { } job)
            {
                End(job, "the desk closed before the picture was drawn");
            }
        }

        private void End(SteerDollRender render, string why)
        {
            Log.Warn(LogCategory, $"autopilot steer: doll_render failed: {why}");
            render.MarkFailed(why);
        }

        private void End(Job job, string why)
        {
            var pose = GodotObject.IsInstanceValid(job.Binder) ? job.Binder.PoseMilliseconds : 0;
            Free(job);
            if (job.Render.MainThreadMilliseconds is null)
            {
                Measure(job, pose, 0);
            }

            End(job.Render, why);
        }

        /// <summary>Each main-thread part of the render and their sum.</summary>
        private static void Measure(Job job, double pose, double readback)
        {
            job.Render.SetupMilliseconds = job.SetupMilliseconds;
            job.Render.PoseMilliseconds = pose;
            job.Render.ReadbackMilliseconds = readback;
            job.Render.MainThreadMilliseconds = job.SetupMilliseconds + pose + readback;
        }

        private void Free(Job job)
        {
            _job = null;
            if (GodotObject.IsInstanceValid(job.Binder))
            {
                job.Binder.Bound(new Rect2I(0, 0, 0, 0), visible: false);
                job.Binder.QueueFree();
            }
        }
    }
}
