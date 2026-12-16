using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Lifestone.Mcp.Web;

/// <summary>
/// The gear page's routes (docs/gear-page.md, "Endpoints"): the page itself, its JSON endpoints, its icons, UI pictures and the picture of her, each behind
/// <see cref="PageGuard"/>. The page is one embedded file; it fetches nothing from anywhere else, and its policy says so.
/// </summary>
public sealed class GearSite
{
    /// <summary>The embedded page's resource name.</summary>
    public const string PageResource = "Lifestone.Mcp.Web.GearPage.html";

    /// <summary>The picture of her the doll shows, in the run folder: the <c>doll_render</c> probe's combat stance.</summary>
    public static readonly string DollPicture = Path.Combine("shots", "doll-combat.png");

    /// <summary>The largest picture of her served, in bytes: a 400 by 600 RGBA picture unpacked is under 1 MB.</summary>
    public const int DollPictureMaxBytes = 4 * 1024 * 1024;

    /// <summary>The longest one write of the live view may take.</summary>
    public static readonly TimeSpan LiveWriteTimeout = TimeSpan.FromSeconds(10);

    private const string TokenMark = "{{TOKEN}}";
    private const string NonceMark = "{{NONCE}}";

    private readonly PageGuard _guard;
    private readonly GearApi _api;
    private readonly GearIcons _icons;
    private readonly string _token;
    private readonly string _page;
    private readonly Func<string?> _runDirectory;
    private readonly GearLive? _live;

    /// <summary>Creates the routes.</summary>
    /// <param name="guard">The checks.</param>
    /// <param name="api">The endpoints.</param>
    /// <param name="icons">The icons.</param>
    /// <param name="token">This process's token, written into the page it serves.</param>
    /// <param name="runDirectory">The run folder read now, or null when there is none; null: none ever.</param>
    /// <param name="live">The live view of her game, or null when the server has none.</param>
    public GearSite(PageGuard guard, GearApi api, GearIcons icons, string token, Func<string?>? runDirectory = null, GearLive? live = null)
    {
        _runDirectory = runDirectory ?? (() => null);
        _live = live;
        _guard = guard ?? throw new ArgumentNullException(nameof(guard));
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _icons = icons ?? throw new ArgumentNullException(nameof(icons));
        ArgumentException.ThrowIfNullOrEmpty(token);
        _token = token;
        using var stream = typeof(GearSite).Assembly.GetManifestResourceStream(PageResource) ?? throw new InvalidOperationException("the gear page is not embedded: " + PageResource);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        _page = reader.ReadToEnd();
    }

    /// <summary>A new token: 32 random bytes in hex.</summary>
    public static string NewToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    /// <summary>Answers one request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancel">Ends the work.</param>
    public async Task<PageResponse> AnswerAsync(PageRequest request, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_guard.Refuse(request) is { } refused)
        {
            return PageResponse.Text(403, "refused: " + refused);
        }

        switch (request.Method, request.Path)
        {
            case ("GET", "/"):
                return Page();
            case ("GET", "/api/state"):
                return PageResponse.Json(200, await _api.StateAsync(cancel).ConfigureAwait(false));
            case ("GET", "/api/stats"):
                return PageResponse.Json(200, await _api.StatsAsync(cancel).ConfigureAwait(false));
            case ("GET", "/api/doll"):
                return PageResponse.Json(200, await _api.DollAsync(cancel).ConfigureAwait(false));
            case ("GET", "/api/examine"):
                var (lookStatus, look) = await _api.ExamineAsync(request.Query.GetValueOrDefault("guid"), false, cancel).ConfigureAwait(false);
                return PageResponse.Json(lookStatus, look);
            case ("POST", "/api/examine"):
                var (examineStatus, examined) = await _api.ExaminePostAsync(request.Body, cancel).ConfigureAwait(false);
                return PageResponse.Json(examineStatus, examined);
            case ("POST", "/api/doll-render"):
                var (renderStatus, rendered) = await _api.DollRenderAsync(request.Body, cancel).ConfigureAwait(false);
                return PageResponse.Json(renderStatus, rendered);
            case ("GET", "/doll.png"):
                return DollPng();
            case ("GET", "/api/live"):
                return PageResponse.Json(200, new JsonObject { ["ok"] = true, ["available"] = _live is not null, ["max_viewers"] = GearLive.MaxViewers });
            case ("GET", "/live.mp4"):
                return await LiveAsync(request, cancel).ConfigureAwait(false);
            case ("GET", _) when request.Path.StartsWith("/ui/", StringComparison.Ordinal):
                if (!GearIcons.TryParseUi(request.Path["/ui/".Length..], out var did))
                {
                    return PageResponse.Text(400, "a UI picture is /ui/0x06<six hex digits>.png");
                }

                return _icons.UiPng(did) is { } ui ? new PageResponse(200, "image/png", ui) : PageResponse.Text(404, "the game's files hold no such picture");
            case ("GET", "/api/wait"):
                var (waitStatus, waited) = await _api.WaitAsync(request.Query.GetValueOrDefault("id"), cancel).ConfigureAwait(false);
                return PageResponse.Json(waitStatus, waited);
            case ("POST", _) when request.Path.StartsWith("/api/", StringComparison.Ordinal):
                var (status, body) = await _api.PostAsync(request.Path, request.Body, cancel).ConfigureAwait(false);
                return PageResponse.Json(status, body);
            case ("GET", _) when request.Path.StartsWith("/icon/", StringComparison.Ordinal):
                return GearIcons.TryParse(request.Path["/icon/".Length..], request.Query, out var icon)
                    ? new PageResponse(200, "image/png", _icons.Png(icon))
                    : PageResponse.Text(400, "an icon is /icon/<id>?u=<underlay>&o=<overlay>&t=<type>&e=<effects>, each a number");
            default:
                return PageResponse.Json(404, new JsonObject { ["ok"] = false, ["refused"] = "not-found: " + request.Method + " " + request.Path + " is not served here" });
        }
    }

    // Her game's window as fragmented H.264 for the page's Media Source, until the client leaves (docs/gear-page.md, "The live view"). The token is asked
    // of this GET as of a POST: only the page this process served holds it.
    private async Task<PageResponse> LiveAsync(PageRequest request, CancellationToken cancel)
    {
        if (_live is null)
        {
            return PageResponse.Text(404, "no live view: the server was started without --mcp-live-script and --mcp-live-match");
        }

        if (!_guard.HasToken(request))
        {
            return PageResponse.Text(403, "refused: token: the live view needs the token of the page this server served (reload the page)");
        }

        var opening = await _live.OpenAsync(cancel).ConfigureAwait(false);
        if (opening.Viewer is not { } viewer)
        {
            return PageResponse.Text(opening.Status, opening.Why);
        }

        return PageResponse.Streaming("video/mp4", new PageStream(async (stream, token) =>
        {
            await WriteFragmentAsync(stream, viewer.Init, token).ConfigureAwait(false);
            await foreach (var fragment in viewer.Fragments.ReadAllAsync(token).ConfigureAwait(false))
            {
                await WriteFragmentAsync(stream, fragment, token).ConfigureAwait(false);
            }
        }, new Dictionary<string, string> { ["X-Video-Codec"] = viewer.Codec }, viewer));
    }

    // A client that stops reading must not hold the viewer for ever: a write that takes this long ends the stream.
    private static async Task WriteFragmentAsync(Stream stream, byte[] bytes, CancellationToken cancel)
    {
        using var writing = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        writing.CancelAfter(LiveWriteTimeout);
        await stream.WriteAsync(bytes, writing.Token).ConfigureAwait(false);
        await stream.FlushAsync(writing.Token).ConfigureAwait(false);
    }

    // The latest picture of her from the run folder: the bytes as the game wrote them, never kept (each answer is no-store), or a plain 404.
    private PageResponse DollPng()
    {
        if (_runDirectory() is not { } run)
        {
            return PageResponse.Text(404, "no picture of her yet: no run is being read");
        }

        var path = Path.Combine(run, DollPicture);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return PageResponse.Text(404, "no picture of her yet: the game has not drawn one in this run");
            }

            if (info.Length > DollPictureMaxBytes)
            {
                return PageResponse.Text(404, "the picture of her is larger than the page serves");
            }

            var bytes = File.ReadAllBytes(path);
            return bytes.AsSpan().StartsWith(PngWriter.Signature)
                ? new PageResponse(200, "image/png", bytes)
                : PageResponse.Text(404, "the picture of her is not a PNG file");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return PageResponse.Text(404, "the picture of her could not be read now (" + e.GetType().Name + ")");
        }
    }

    // The page with this process's token and a fresh nonce for its one script; its policy lets it load nothing from elsewhere.
    private PageResponse Page()
    {
        var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));
        var html = _page.Replace(TokenMark, _token, StringComparison.Ordinal).Replace(NonceMark, nonce, StringComparison.Ordinal);
        var policy = $"default-src 'none'; script-src 'nonce-{nonce}'; style-src 'unsafe-inline'; img-src 'self'; media-src blob:; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
        return new PageResponse(200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(html), policy);
    }
}
