namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The link status page's numbers and timing (<c>gmLinkStatusUI</c>, page 8; docs/retail-ui.md section 23.23), without the UI: what the page prints and when it
/// updates and pings. <see cref="LinkPageClock"/> holds the timing state.
/// </summary>
public static class LinkStatusPageRules
{
    /// <summary>The page rebuilds its text this often while it shows: the double at 0x0079A1B0 that <c>ListenToGlobalMessage</c> (11.6096 0x004AB490) adds, read from the exe.</summary>
    public const double UpdateSeconds = 5.0;

    /// <summary>A ping is asked for again after this long without one: the double at 0x007AFCD8 that <c>Update</c> (11.6096 0x004AB220) compares with, read from the exe.</summary>
    public const double PingRepeatSeconds = 120.0;

    /// <summary>The decimals of the loss (<c>Update</c> adds it with precision 2).</summary>
    public const int LossPrecision = 2;

    /// <summary>The decimals of the ping in milliseconds (precision 0).</summary>
    public const int PingPrecision = 0;

    /// <summary>The ping's text when the round trip is not above 0 (<c>Update</c>'s literal).</summary>
    public const string UnknownPing = "????";

    /// <summary>The index in <see cref="Tokens"/> of the loss string, which carries <see cref="LossVariable"/>.</summary>
    public const int LossLine = 3;

    /// <summary>The index in <see cref="Tokens"/> of the ping string, which carries <see cref="PingVariable"/>.</summary>
    public const int PingLine = 4;

    /// <summary>The loss string's variable (its id 0x0AD86373 is the hash of the name).</summary>
    public const string LossVariable = "PACKET_LOSS";

    /// <summary>The ping string's variable (its id 0x00054E27 is the hash of the name).</summary>
    public const string PingVariable = "PING";

    /// <summary>The page's five strings in order, of table enum 0x10000001.</summary>
    public static IReadOnlyList<string> Tokens { get; } = ["ID_LinkStatus_Info", "ID_LinkStatus_Colors", "ID_LinkStatus_Disconnect", "ID_LinkStatus_PacketLoss", "ID_LinkStatus_Ping"];

    /// <summary>
    /// The loss number the page prints for Lifestone's <paramref name="lossPercent"/> (100 x the loss ratio). Retail's
    /// <c>CLinkStatusAverages::GetAveragePacketLoss</c> (11.6096 0x005471D0) returns twice the ratio, never x100 (read from the exe), which
    /// <paramref name="retail"/> reproduces: percent / 50. The default prints the percentage.
    /// </summary>
    public static double ShownLoss(double lossPercent, bool retail) => retail ? lossPercent / 50.0 : lossPercent;

    /// <summary>The ping in milliseconds for a round trip in seconds, or null when it is not above 0 (the page prints <see cref="UnknownPing"/>).</summary>
    public static double? PingMilliseconds(double roundTripSeconds) => roundTripSeconds > 0 ? roundTripSeconds * 1000.0 : null;
}

/// <summary>
/// The link status page's timing state (<c>gmLinkStatusUI</c>: the constructor 11.6096 0x004AB090 starts the three times at -1 and the request flag clear). The page calls
/// <see cref="OnShown"/>, <see cref="OnHidden"/>, <see cref="Tick"/> each frame while shown, <see cref="ShouldPing"/> and <see cref="Pinged"/> at the end of each update, and
/// <see cref="OnPing"/> when the server's answer comes.
/// </summary>
public sealed class LinkPageClock
{
    /// <summary>When the next update is due (UI clock seconds).</summary>
    public double NextUpdate { get; private set; } = -1.0;

    /// <summary>When the last ping was asked for.</summary>
    public double LastPingRequest { get; private set; } = -1.0;

    /// <summary>The last ping's round trip in seconds (-1 before any answer).</summary>
    public double RoundTrip { get; private set; } = -1.0;

    /// <summary>True when the next update asks for a ping.</summary>
    public bool PleaseRequestPing { get; private set; }

    /// <summary>The page showed (<c>ListenToElementMessage</c> 0x004AB430): a ping is wanted; the page then updates at once.</summary>
    public void OnShown() => PleaseRequestPing = true;

    /// <summary>The page hid: no ping is wanted.</summary>
    public void OnHidden() => PleaseRequestPing = false;

    /// <summary>A frame while shown (<c>ListenToGlobalMessage</c> 0x004AB490): true when an update is due now, which moves the next one <see cref="LinkStatusPageRules.UpdateSeconds"/> on.</summary>
    public bool Tick(double now)
    {
        if (now < NextUpdate)
        {
            return false;
        }

        NextUpdate = now + LinkStatusPageRules.UpdateSeconds;
        return true;
    }

    /// <summary>The end of an update (<c>Update</c> 0x004AB220): true when a ping is wanted or the last was asked <see cref="LinkStatusPageRules.PingRepeatSeconds"/> or more ago.</summary>
    public bool ShouldPing(double now) => PleaseRequestPing || now - LastPingRequest >= LinkStatusPageRules.PingRepeatSeconds;

    /// <summary>A ping was asked for now.</summary>
    public void Pinged(double now)
    {
        LastPingRequest = now;
        PleaseRequestPing = false;
    }

    /// <summary>
    /// The server answered (<c>RecvNotice_Ping</c> 0x004AB4D0): the round trip is timed against the latest request; while the page shows the next update asks again, and true
    /// when that update is due now (<see cref="Tick"/>).
    /// </summary>
    public bool OnPing(double now, bool shown)
    {
        RoundTrip = now - LastPingRequest;
        if (!shown)
        {
            return false;
        }

        PleaseRequestPing = true;
        return Tick(now);
    }
}
