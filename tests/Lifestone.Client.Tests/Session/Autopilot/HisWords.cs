using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>What the autopilot says as it leaves for a man's panel and chat (<see cref="AutopilotVoice"/>).</summary>
internal static class HisWords
{
    public static string Of(string text) => AutopilotVoice.Of(text, AutopilotVoice.Man);

    public static PlainNow Of(PlainNow now) => new(Of(now.Doing), Of(now.Why), AutopilotVoice.Of(now.Story, AutopilotVoice.Man));
}
