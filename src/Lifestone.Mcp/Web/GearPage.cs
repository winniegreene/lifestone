using System.Globalization;
using System.Net;
using Lifestone.Client.Session.Credentials;
using Lifestone.Data.Checkout;
using Lifestone.Mcp.Rpc;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Web;

/// <summary>
/// The owner's gear page, put together (docs/gear-page.md): its settings from the checkout's <c>server/runtime/gear-page.json</c>, a token for
/// this process, the icons cached in the checkout's <c>cache/gear-page/icons/</c>, the routes over the server's own tools, and the listener on
/// 127.0.0.1.
/// </summary>
public sealed class GearPage : IAsyncDisposable
{
    /// <summary>The icon cache, relative to the checkout (gitignored).</summary>
    public static readonly string IconCacheRelativePath = Path.Combine("cache", "gear-page", "icons");

    /// <summary>The UI picture cache, relative to the checkout (gitignored).</summary>
    public static readonly string UiCacheRelativePath = Path.Combine("cache", "gear-page", "ui");

    private readonly GearWeb _web;
    private readonly GearIcons _icons;
    private readonly GearLive? _live;
    private readonly CancellationTokenSource _looking = new();
    private readonly Task _looks;

    private GearPage(GearWeb web, GearIcons icons, GearApi api, GearLive? live)
    {
        _web = web;
        _icons = icons;
        _live = live;
        _looks = LookAsync(api, _looking.Token);
    }

    /// <summary>The address the page listens on.</summary>
    public IPEndPoint Endpoint => _web.Endpoint;

    /// <summary>Starts the page, or says on <paramref name="note"/> why it cannot and answers null.</summary>
    /// <param name="port">The port on 127.0.0.1; 0 takes a free one.</param>
    /// <param name="tools">The server's tools.</param>
    /// <param name="calls">The call log, or null.</param>
    /// <param name="note">The server's stderr.</param>
    /// <param name="checkout">The checkout whose settings and cache the page uses; null: the one this process runs in.</param>
    /// <param name="datDirectory">The dats' folder, or null for the default one.</param>
    /// <param name="runDirectory">The run folder the tools read now, where the picture of her is; null: the page shows none.</param>
    /// <param name="live">The live view's capture, or null: the page has none.</param>
    /// <param name="serverRuntime">Explicit backend runtime directory for the access settings, when launched from a different checkout.</param>
    public static GearPage? Start(int port, IReadOnlyList<ToolSpec> tools, CallLog? calls, TextWriter note, string? checkout = null, string? datDirectory = null, Func<string?>? runDirectory = null, ILiveSource? live = null, string? serverRuntime = null)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(note);
        checkout ??= CheckoutLocator.EnclosingCheckouts(CheckoutLocator.DefaultSearchRoots()).FirstOrDefault();
        var configPath = checkout is null ? null : Path.Combine(checkout, CheckoutLocator.ServerRuntimeRelativePath, GearPageConfig.FileName);
        if (!string.IsNullOrWhiteSpace(serverRuntime))
        {
            if (!ServerRuntimePaths.TryFind(serverRuntime, [], out var paths, out var problem))
            {
                note.WriteLine("lifestone-mcp: " + problem + "; the gear page is not started");
                return null;
            }

            configPath = Path.Combine(paths.Folder, GearPageConfig.FileName);
        }

        if (GearPageConfig.TryLoad(configPath, out var config) is { } bad)
        {
            note.WriteLine("lifestone-mcp: " + bad + "; the gear page is not started");
            return null;
        }

        var icons = new GearIcons(checkout is null ? null : Path.Combine(checkout, IconCacheRelativePath), note, datDirectory, checkout is null ? null : Path.Combine(checkout, UiCacheRelativePath));
        var token = GearSite.NewToken();
        var api = new GearApi(tools, calls, null, runDirectory);
        var hub = live is null ? null : new GearLive(live);
        GearWeb web;
        try
        {
            // The guard needs the port before the listener exists, so a port of 0 is resolved by a site made once the listener has one.
            GearSite? site = null;
            web = GearWeb.Start(port, (request, cancel) => site is { } ready ? ready.AnswerAsync(request, cancel) : Task.FromResult(PageResponse.Text(503, "starting")), note);
            site = new GearSite(new PageGuard(web.Endpoint.Port, config, token), api, icons, token, runDirectory, hub);
        }
        catch (System.Net.Sockets.SocketException e)
        {
            note.WriteLine(string.Create(CultureInfo.InvariantCulture, $"lifestone-mcp: the gear page cannot listen on 127.0.0.1:{port} ({e.SocketErrorCode}); it is not started"));
            icons.Dispose();
            return null;
        }

        var reach = config.TailnetHost is null
            ? "local only: no " + GearPageConfig.FileName + ", so a request through the tailnet is refused"
            : "and through tailscale serve for the one login " + GearPageConfig.FileName + " allows";
        note.WriteLine(string.Create(CultureInfo.InvariantCulture, $"lifestone-mcp: the gear page is on http://127.0.0.1:{web.Endpoint.Port}/ ({reach})"));
        return new GearPage(web, icons, api, hub);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _looking.CancelAsync().ConfigureAwait(false);
        await _looks.ConfigureAwait(false);
        _looking.Dispose();
        await _web.DisposeAsync().ConfigureAwait(false);
        if (_live is not null)
        {
            await _live.DisposeAsync().ConfigureAwait(false);
        }

        _icons.Dispose();
    }

    // Looks at her armour now and every GearApi.LookEvery until the page closes.
    private static async Task LookAsync(GearApi api, CancellationToken cancel)
    {
        using var timer = new PeriodicTimer(GearApi.LookEvery);
        try
        {
            do
            {
                await api.LookAsync(cancel).ConfigureAwait(false);
            }
            while (await timer.WaitForNextTickAsync(cancel).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
        }
    }
}
