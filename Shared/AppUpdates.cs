using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace Portfolio;

public static class AppUpdates
{
    const string Repository = "kendertas/coin-again";
    static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(5) };

    // The caller owns a private temporary directory and removes it on every exit path.
    public static async Task<Version?> Download(string folder, CancellationToken token, HttpClient? http = null)
    {
        http ??= Client;
        string edition = OperatingSystem.IsWindows() ? "windows-x64.zip" : "ubuntu-24.04.tar.gz";
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
        request.Headers.UserAgent.ParseAdd("CoinAgain/" + AppVersion.Number);
        using var response = await http.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(token));
        var release = document.RootElement;
        string tag = release.GetProperty("tag_name").GetString() ?? "";
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean())
            return null;
        if (!tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version) || tag != "v" + version)
            throw new InvalidDataException("Invalid release version.");
        if (version <= Version.Parse(AppVersion.Number)) return null;

        string name = $"CoinAgain-{version}-{edition}";
        var asset = release.GetProperty("assets").EnumerateArray().Single(a => a.GetProperty("name").GetString() == name);
        string digest = asset.GetProperty("digest").GetString() ?? "";
        long size = asset.GetProperty("size").GetInt64();
        if (size <= 0 || !digest.StartsWith("sha256:", StringComparison.Ordinal) || digest.Length != 71)
            throw new InvalidDataException("Missing release size or SHA-256 digest.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        using var download = await http.GetAsync($"https://github.com/{Repository}/releases/download/{tag}/{name}",
            HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        download.EnsureSuccessStatusCode();
        using var stream = await download.Content.ReadAsStreamAsync(timeout.Token);
        using var file = new FileStream(Path.Combine(folder, name), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[81920];
        int count;
        while ((count = await stream.ReadAsync(buffer, timeout.Token)) > 0)
        {
            if (count > size - file.Position) throw new InvalidDataException("Unexpected release size.");
            hash.AppendData(buffer, 0, count);
            await file.WriteAsync(buffer.AsMemory(0, count), timeout.Token);
        }
        if (file.Position != size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(digest[7..], StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Release package failed verification.");
        return version;
    }
}
