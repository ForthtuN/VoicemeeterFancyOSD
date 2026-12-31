using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using VoicemeeterOsdProgram.Updater.Types;

namespace VoicemeeterOsdProgram.Updater;

internal static class ReleaseClient
{
    internal const string Owner = "ForthtuN";
    internal const string Repository = "VoicemeeterFancyOSD";
    internal const string LatestStableUrl = "https://api.github.com/repos/" + Owner + "/" + Repository + "/releases/latest";

    internal static async Task<Release> GetLatestStableAsync(HttpClient client, CancellationToken token)
    {
        var release = await client.GetFromJsonAsync<Release>(LatestStableUrl,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower }, token);
        token.ThrowIfCancellationRequested();
        // The latest endpoint excludes prereleases; retain that policy even if a response violates it.
        return release?.Prerelease == true ? null : release;
    }
}
