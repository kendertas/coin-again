using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Portfolio;

partial class Tests
{
    static async Task UpdateTests(string path)
    {
        var current = Version.Parse(AppVersion.Number);
        var newer = new Version(current.Major, current.Minor + 1, 0);
        string edition = OperatingSystem.IsWindows() ? "windows-x64.zip" : "ubuntu-24.04.tar.gz";
        string name = $"CoinAgain-{newer}-{edition}";
        byte[] bytes = [1, 2, 3];
        string digest = "sha256:" + Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        string tag = "v" + current;
        int downloads = 0;
        using var http = new HttpClient(new Handler(request =>
        {
            if (request.RequestUri!.Host == "api.github.com")
            {
                var release = new { tag_name = tag, draft = false, prerelease = false, assets = new[] {
                    new { name = "other-platform", digest, size = 8 }, new { name, digest, size = bytes.Length } } };
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                    Content = new StringContent(JsonSerializer.Serialize(release), Encoding.UTF8, "application/json") });
            }
            Check(request.RequestUri.AbsoluteUri == $"https://github.com/kendertas/coin-again/releases/download/{tag}/{name}",
                "updater downloads the matching platform asset from the published tag");
            downloads++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
        }));
        var folder = Directory.CreateDirectory(Path.Combine(path, "update")).FullName;
        Task<Version?> Download() => AppUpdates.Download(folder, CancellationToken.None, http);
        Check(await Download() == null && downloads == 0, "current release needs no download");
        tag = "v" + newer;
        Check(await Download() == newer && File.ReadAllBytes(Path.Combine(folder, name)).SequenceEqual(bytes),
            "verified update is available before installation");
        File.Delete(Path.Combine(folder, name));
        bytes[0] ^= 1;
        try { await Download(); throw new Exception("Damaged package accepted"); }
        catch (InvalidDataException) { Check(true, "updater rejects a package with a different SHA-256 digest"); }
    }
}
