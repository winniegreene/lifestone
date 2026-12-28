using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Hosting;

internal sealed class WrenOfficeFiles(string folder, string? run) : IWrenOfficeStorage
{
    internal static void SupplyFromEnvironment()
    {
        if (Environment.GetEnvironmentVariable("LIFESTONE_WREN_DIR") is { } folder)
            WrenOffice.Supply(new WrenOfficeFiles(folder, Environment.GetEnvironmentVariable("LIFESTONE_WREN_RUN")));
    }

    public bool HasRun => !string.IsNullOrEmpty(run);

    private string Resolve(string key) => Path.Combine(folder,
        key is "ready" or "stop" or "caster-pack" or "fire-next" or "bludgeon-next" or "offer" or "workshop-status" or "workshop-sheet"
            ? $"{key}-{run}" : key);

    public bool Exists(string key) => File.Exists(Resolve(key));

    public string? Read(string key)
    {
        try
        {
            using var stream = File.Open(Resolve(key), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (IOException)
        {
            return null;
        }
    }

    public void Publish(string key, string value)
    {
        var path = Resolve(key);
        File.WriteAllText(path + ".tmp", value);
        File.Move(path + ".tmp", path, overwrite: true);
    }
}
