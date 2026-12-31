using System.Net.Http;

static class ReleaseCheck
{
    internal const string Latest = "https://github.com/sailingZ/codex-usage-monitor-windows/releases/latest";
    static readonly HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(10) };
    internal static Version Installed => Version.Parse(typeof(ReleaseCheck).Assembly.GetName().Version.ToString(3));

    internal static Version Parse(Uri location)
    {
        var target = new Uri(new Uri(Latest), location);
        string prefix = Latest[..^6] + "tag/";
        if (target.AbsoluteUri.StartsWith(prefix, StringComparison.Ordinal) &&
            Version.TryParse(target.AbsoluteUri[prefix.Length..].TrimStart('v','V'), out var version)
            && version.Build >= 0 && version.Revision < 0) return version;
        throw new InvalidDataException();
    }

    internal static async Task<Version> LatestVersion()
    {
        using var request = new HttpRequestMessage(HttpMethod.Head, Latest);
        request.Headers.UserAgent.ParseAdd($"CodexStrip/{Installed}");
        request.Headers.CacheControl = new() { NoCache = true };
        using var response = await client.SendAsync(request).ConfigureAwait(false);
        if ((int)response.StatusCode is < 300 or >= 400 || response.Headers.Location == null)
            throw new InvalidDataException();
        return Parse(response.Headers.Location);
    }
}
