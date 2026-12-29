namespace FinanceSentry.Gateway;

/// <summary>
/// Security response headers (CSP, nosniff, referrer, framing, permissions) on every gateway response:
/// its own endpoints, proxied ones and rejections alike. The set is declarative in
/// <c>Gateway:SecurityHeaders</c> (header name → value) and is kept in step by hand with the frontend container's
/// <c>docker/nginx.security-headers.conf</c>; the gateway's value replaces any copy the upstream sent, so
/// a response never carries two policies. The one difference is the browser reporter's tracker origin, appended to <c>connect-src</c> from <c>Gateway:ErrorReporterDsn</c>. HSTS is not set here: the gateway serves plain HTTP and TLS ends in front of it.
/// </summary>
public static class GatewaySecurityHeaders
{
    public const string SectionKey = "Gateway:SecurityHeaders";

    /// <summary>The browser reporter's DSN; its origin joins the policy's <c>connect-src</c> so the page may send to the tracker.</summary>
    public const string ErrorReporterDsnKey = "Gateway:ErrorReporterDsn";

    private const string ContentSecurityPolicy = "Content-Security-Policy";
    private const string ConnectSrc = "connect-src";

    public static IReadOnlyDictionary<string, string> FromConfig(IConfiguration config)
    {
        var headers = config.GetSection(SectionKey).GetChildren()
            .Where(header => !string.IsNullOrWhiteSpace(header.Value))
            .ToDictionary(header => header.Key, header => header.Value!, StringComparer.OrdinalIgnoreCase);

        // Only an https DSN contributes an origin; anything else leaves the policy as configured.
        if (headers.TryGetValue(ContentSecurityPolicy, out var policy)
            && Uri.TryCreate(config[ErrorReporterDsnKey], UriKind.Absolute, out var dsn)
            && dsn.Scheme == Uri.UriSchemeHttps)
        {
            var origin = $"{dsn.Scheme}://{dsn.Host}{(dsn.IsDefaultPort ? "" : $":{dsn.Port}")}";
            headers[ContentSecurityPolicy] = policy.Replace($"{ConnectSrc} 'self'", $"{ConnectSrc} 'self' {origin}", StringComparison.Ordinal);
        }

        return headers;
    }

    public static IApplicationBuilder UseGatewaySecurityHeaders(this IApplicationBuilder app, IConfiguration config)
    {
        var headers = FromConfig(config);

        return app.Use((context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                foreach (var (name, value) in headers)
                    context.Response.Headers[name] = value;
                return Task.CompletedTask;
            });
            return next(context);
        });
    }
}
