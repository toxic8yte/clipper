using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace clipper.Services;

public enum PackageFormat { Portable, Msi, Setup }

public sealed class GitHubUpdates(HttpClient http, Version running, PackageFormat format)
{
    private const string Repo = "toxic8yte/clipper";
    private const long MaxSize = 512L * 1024 * 1024;
    private readonly Version current = new(running.Major, running.Minor, running.Build);

    public sealed record Package(Version Version, PackageFormat Format, long Size, string Digest)
    {
        public string Name => $"clipper-{Version}-win-x64" + (Format switch
        {
            PackageFormat.Msi => ".msi",
            PackageFormat.Setup => "-setup.exe",
            _ => ".zip"
        });
    }

    private HttpRequestMessage Request(Uri uri)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd($"Clipper/{current}");
        return request;
    }

    public async Task<Package?> CheckAsync(CancellationToken token)
    {
        using var request = Request(new Uri($"https://api.github.com/repos/{Repo}/releases/latest"));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(2 * 1024 * 1024, token);
        using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var release = json.RootElement;
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()) return null;
        var tag = release.GetProperty("tag_name").GetString();
        if (tag == null || !Regex.IsMatch(tag, @"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z")
            || !Version.TryParse(tag[1..], out var version) || tag != "v" + version)
            throw new InvalidDataException();
        if (version <= current) return null;
        var package = new Package(version, format, 0, "");
        var asset = release.GetProperty("assets").EnumerateArray().Single(a => a.GetProperty("name").GetString() == package.Name);
        var digest = asset.GetProperty("digest").GetString();
        long size = asset.GetProperty("size").GetInt64();
        if (size is <= 0 or > MaxSize || digest == null || !Regex.IsMatch(digest, @"\Asha256:[a-fA-F0-9]{64}\z"))
            throw new InvalidDataException();
        return package with { Size = size, Digest = digest[7..] };
    }

    // HttpClient is shared with the providers and has automatic redirects disabled.
    // Never use a URL supplied in the release JSON or pass credentials to the CDN.
    private async Task<HttpResponseMessage> OpenAsync(Package package, CancellationToken token)
    {
        var uri = new Uri($"https://github.com/{Repo}/releases/download/v{package.Version}/{package.Name}");
        for (int i = 0; i < 4; i++)
        {
            using var request = Request(uri);
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if (response.StatusCode == HttpStatusCode.OK) return response;
            using (response)
            {
                if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)
                    || response.Headers.Location is not { IsAbsoluteUri: true } next
                    || next.Scheme != "https" || !next.IsDefaultPort || next.UserInfo != ""
                    || next.Host is not ("github.com" or "release-assets.githubusercontent.com"))
                    throw new HttpRequestException();
                uri = next;
            }
        }
        throw new HttpRequestException();
    }

    public async Task<string> DownloadAsync(Package package, string directory, CancellationToken token)
    {
        if (package.Format != format || package.Version <= current || package.Size is <= 0 or > MaxSize)
            throw new InvalidDataException();
        using var response = await OpenAsync(package, token);
        if (response.Content.Headers.ContentLength is long length && length != package.Size)
            throw new InvalidDataException();
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, package.Name);
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using var source = await response.Content.ReadAsStreamAsync(token);
            await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, token)) > 0)
                {
                    if ((total += read) > package.Size) throw new InvalidDataException();
                    hash.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), token);
                }
                if (total != package.Size || !string.Equals(Convert.ToHexString(hash.GetHashAndReset()),
                    package.Digest, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp, target, true);
            return target;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
