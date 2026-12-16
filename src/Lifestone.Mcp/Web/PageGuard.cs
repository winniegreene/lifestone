using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Lifestone.Mcp.Web;

/// <summary>
/// The gear page's own settings, from the gitignored <c>server/runtime/gear-page.json</c> (docs/gear-page.md, "Settings"):
/// <c>{"tailnet_host":"...","allowed_login":"...","tailnet_port":8787}</c>, the port being optional. No file: the page is local only.
/// </summary>
/// <param name="TailnetHost">The machine's tailnet name that <c>tailscale serve</c> answers on, or null.</param>
/// <param name="AllowedLogin">The one tailnet login the page serves through <c>tailscale serve</c>, or null.</param>
/// <param name="TailnetPort">The HTTPS port <c>tailscale serve</c> answers on when it is not 443, or null.</param>
public sealed record GearPageConfig(string? TailnetHost, string? AllowedLogin, int? TailnetPort = null)
{
    /// <summary>The settings file's name, in the checkout's <c>server/runtime</c>.</summary>
    public const string FileName = "gear-page.json";

    /// <summary>Local only: no tailnet name, no login.</summary>
    public static GearPageConfig LocalOnly { get; } = new(null, null);

    /// <summary>Reads the settings, or says why they cannot be read. A missing file is <see cref="LocalOnly"/>, not a problem.</summary>
    /// <param name="path">The file, or null for none.</param>
    /// <param name="config">The settings, when read.</param>
    /// <returns>Null when read, else the refusal (it never holds the file's values).</returns>
    public static string? TryLoad(string? path, out GearPageConfig config)
    {
        config = LocalOnly;
        if (path is null || !File.Exists(path))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return "bad-gear-config: " + FileName + " is not a JSON object";
            }

            foreach (var property in root.EnumerateObject())
            {
                var ok = property.Name switch
                {
                    "tailnet_host" or "allowed_login" => property.Value.ValueKind == JsonValueKind.String,
                    "tailnet_port" => property.Value.ValueKind == JsonValueKind.Number,
                    _ => false,
                };
                if (!ok)
                {
                    return "bad-gear-config: " + FileName + " holds only tailnet_host and allowed_login (strings) and tailnet_port (a number)";
                }
            }

            var host = Text(root, "tailnet_host");
            var login = Text(root, "allowed_login");
            if ((host is null) != (login is null))
            {
                return "bad-gear-config: " + FileName + " needs both tailnet_host and allowed_login, or neither";
            }

            if (host is not null && host.Any(c => c <= ' ' || c is ':' or '/' || c > '~'))
            {
                return "bad-gear-config: tailnet_host is a host name alone (no scheme, port or path)";
            }

            int? port = null;
            if (root.TryGetProperty("tailnet_port", out var number))
            {
                if (host is null)
                {
                    return "bad-gear-config: tailnet_port needs tailnet_host";
                }

                if (!number.TryGetInt32(out var value) || value is < 1 or > 65535)
                {
                    return "bad-gear-config: tailnet_port is a port number from 1 to 65535";
                }

                port = value;
            }

            config = new GearPageConfig(host, login, port);
            return null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return "bad-gear-config: " + FileName + " cannot be read (" + e.GetType().Name + ")";
        }
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.GetString() is { } s && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;
}

/// <summary>
/// The gear page's checks on every request (docs/gear-page.md, "Security"): the Host header names this page (which blocks DNS
/// rebinding); a request that carries the tailnet's identity header carries the one allowed login; and every POST carries this
/// process's token, which only the served page holds (which blocks posts from other sites). A refusal never quotes the token or the login.
/// </summary>
public sealed class PageGuard
{
    /// <summary>The identity header <c>tailscale serve</c> adds for a tailnet user.</summary>
    public const string LoginHeader = "Tailscale-User-Login";

    /// <summary>The header each POST carries the page's token in.</summary>
    public const string TokenHeader = "X-Gear-Token";

    private static readonly string[] ForwardHeaders = ["X-Forwarded-For", "X-Forwarded-Host", "X-Forwarded-Proto", "Forwarded", "Via"];

    private readonly string[] _localHosts;
    private readonly string[] _tailnetHosts;
    private readonly byte[]? _login;
    private readonly byte[] _token;

    /// <summary>Creates the checks.</summary>
    /// <param name="port">The port the page listens on.</param>
    /// <param name="config">The settings.</param>
    /// <param name="token">This process's token.</param>
    public PageGuard(int port, GearPageConfig config, string token)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentException.ThrowIfNullOrEmpty(token);
        var p = port.ToString(CultureInfo.InvariantCulture);
        _localHosts = ["127.0.0.1:" + p, "localhost:" + p];
        _tailnetHosts = config.TailnetHost is { } host
            ? [host, host + ":443", .. config.TailnetPort is { } served ? [host + ":" + served.ToString(CultureInfo.InvariantCulture)] : Array.Empty<string>()]
            : [];
        _login = config.AllowedLogin is { } login ? Encoding.UTF8.GetBytes(login.ToLowerInvariant()) : null;
        _token = Encoding.UTF8.GetBytes(token);
    }

    /// <summary>Why the request is refused, or null when it may be served.</summary>
    /// <param name="request">The request.</param>
    public string? Refuse(PageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var host = request.Header("Host");
        if (request.HeaderCount("Host") != 1 || host is null)
        {
            return "host: the request needs one Host header";
        }

        var local = _localHosts.Contains(host, StringComparer.OrdinalIgnoreCase);
        var tailnet = _tailnetHosts.Contains(host, StringComparer.OrdinalIgnoreCase);
        if (!local && !tailnet)
        {
            return "host: the Host header does not name this page (127.0.0.1 or localhost with its port, or the tailnet name in " + GearPageConfig.FileName + ")";
        }

        // A proxy may pass the request on with its Host rewritten to 127.0.0.1, and a tailnet device with no user (a tagged one)
        // gets no login header from tailscale serve; a forwarding header marks either as not from this machine's own browser.
        var logins = request.HeaderCount(LoginHeader);
        if (logins > 0 || tailnet || ForwardHeaders.Any(h => request.HeaderCount(h) > 0))
        {
            if (_login is null)
            {
                return "login: a request through the tailnet is refused: " + GearPageConfig.FileName + " names no allowed login";
            }

            if (logins != 1 || request.Header(LoginHeader) is not { } login
                || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(login.ToLowerInvariant()), _login))
            {
                return "login: this tailnet login is not the one " + GearPageConfig.FileName + " allows";
            }
        }

        if (request.Method == "POST" && !HasToken(request))
        {
            return "token: an order needs the token of the page this server served (reload the page)";
        }

        return null;
    }

    /// <summary>True when the request carries this process's token. The live view asks it of a GET too, so another site cannot start the capture.</summary>
    /// <param name="request">The request.</param>
    public bool HasToken(PageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.HeaderCount(TokenHeader) == 1 && request.Header(TokenHeader) is { } token
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(token), _token);
    }
}
