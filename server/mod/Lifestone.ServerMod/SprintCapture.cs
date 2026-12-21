using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using ACE.Server.Entity.Actions;
using ACE.Server.Managers;
using ACE.Server.Mods;
using ACE.Server.WorldObjects;

namespace Lifestone.ServerMod;

/// <summary>The local sprint launcher owns the archive. No file writes, database
/// saves or socket listeners in the mod. Only the world thread reads the player.</summary>
internal sealed class SprintCapture : IDisposable
{
    private readonly CancellationTokenSource stop = new();
    private readonly Thread writer;
    private volatile Run? active;
    private static readonly string Request = Path.Combine(AppContext.BaseDirectory, "..", "sprint-capture.json");

    public SprintCapture()
    {
        writer = new Thread(Serve) { IsBackground = true, Name = "Lifestone sprint saves" };
        writer.Start();
    }

    public void Dispose()
    {
        stop.Cancel();
        writer.Join(TimeSpan.FromSeconds(2));
    }

    private void Serve()
    {
        while (!stop.Token.WaitHandle.WaitOne(500))
        {
            try
            {
                if (!File.Exists(Request))
                {
                    continue;
                }

                using var request = JsonDocument.Parse(File.ReadAllBytes(Request));
                var id = Guid.ParseExact(request.RootElement.GetProperty("id").GetString()!, "N").ToString("N");
                var name = request.RootElement.GetProperty("character").GetString()!;
                using var pipe = new NamedPipeClientStream(".", "ls-sprint-" + id, PipeDirection.Out,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                pipe.Connect(2000);
                using var output = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
                var run = new Run(id, name);
                active = run;
                WorldManager.DelayManager.EnqueueAction(new Pass(this, run));
                output.WriteLine(id);
                while (!stop.IsCancellationRequested)
                {
                    if (run.Saves.TryTake(out var save, 1000, stop.Token))
                    {
                        output.WriteLine(JsonSerializer.Serialize(save, LiveCharacter.Json));
                    }
                    else if (!File.Exists(Request))
                    {
                        break;
                    }
                    else
                    {
                        output.WriteLine(); // notice an abandoned receiver
                    }
                }
            }
            catch (Exception e)
            {
                if (!stop.IsCancellationRequested)
                {
                    ModManager.Log("Sprint capture unavailable: " + e.Message, ModManager.LogLevel.Warn);
                    stop.Token.WaitHandle.WaitOne(5000);
                }
            }
            finally
            {
                active = null;
            }
        }
    }

    private sealed class Pass(SprintCapture owner, Run run) : DelayAction(0)
    {
        public override Tuple<IActor, IAction> Act()
        {
            if (ReferenceEquals(owner.active, run))
            {
                try
                {
                    if (PlayerManager.GetOnlinePlayer(run.Name) is { } player)
                    {
                        run.Observe(player);
                    }
                }
                catch (Exception e)
                {
                    ModManager.Log("Sprint snapshot failed: " + e.Message, ModManager.LogLevel.Warn);
                }

                WorldManager.DelayManager.EnqueueAction(new Pass(owner, run));
            }

            return base.Act();
        }
    }

    private sealed class Run(string id, string name)
    {
        public string Name => name;
        public readonly BlockingCollection<LiveCharacter> Saves = new(32);
        private Player? last;
        private int level;
        private long sequence;
        private long spent;
        private long changed;
        private int spells;
        private int buffs;
        private int deaths;
        private int quests;
        private bool loggingOut;
        private long retryAfter;
        private readonly HashSet<ACE.Entity.ObjectGuid> equipped = [];

        public void Observe(Player player)
        {
            if (player.Level is not > 0 || player.Account?.AccountName is not { Length: > 0 } account)
            {
                return;
            }

            var now = Environment.TickCount64;
            if (now < retryAfter)
            {
                return;
            }

            var currentSpent = (player.TotalExperience ?? 0) - (player.AvailableExperience ?? 0);
            var book = player.Biota.PropertiesSpellBook?.Count ?? 0;
            var effects = player.Biota.PropertiesEnchantmentRegistry?.Count ?? 0;
            var questCount = player.Character.CharacterPropertiesQuestRegistry.Count;
            var first = !ReferenceEquals(last, player);
            var reason = first ? "login" : player.Level != level ? "level"
                : player.IsLoggingOut && !loggingOut ? "logout"
                : player.NumDeaths > deaths ? "death"
                : questCount != quests ? "quest" : null;
            if (!player.IsLoggingOut)
            {
                loggingOut = false;
            }

            if (first || currentSpent != spent || spells != book || effects != buffs || !equipped.SetEquals(player.EquippedObjects.Keys))
            {
                changed = now;
                spent = currentSpent;
                spells = book;
                buffs = effects;
                equipped.Clear();
                equipped.UnionWith(player.EquippedObjects.Keys);
            }

            if (reason is null && changed > 0 && now - changed >= 2000)
            {
                reason = "build";
            }

            if (reason is null)
            {
                return;
            }

            var save = LiveCharacter.Capture(player, account, id, ++sequence, first ? 0 : level, reason);
            if (!Saves.TryAdd(save))
            {
                retryAfter = now + 500;
                ModManager.Log("Sprint snapshot queue full", ModManager.LogLevel.Error);
                return;
            }

            last = player;
            level = save.Level;
            quests = questCount;
            loggingOut = player.IsLoggingOut;
            deaths = player.NumDeaths;
            changed = 0;
        }
    }
}
