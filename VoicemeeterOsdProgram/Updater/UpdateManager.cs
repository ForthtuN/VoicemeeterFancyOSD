using AtgDev.Utils;
using AtgDev.Utils.StreamExtensions;
using AtgDev.Utils.ZipFileExtensions;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using VoicemeeterOsdProgram.Updater.Types;

namespace VoicemeeterOsdProgram.Updater;

public static class UpdateManager
{
    public static Logger logger;

    private const string Owner = "ForthtuN";
    private const string RepoName = "VoicemeeterFancyOSD";
    private const string ExtractedFolder = "VoicemeeterFancyOSD";
    private const string apiUrl = $"api.github.com/repos/{Owner}/{RepoName}/releases/latest";
    private const string BackupFolderName = $".{RepoName}UpdBak";

    private static Assembly m_assembly = typeof(App).Assembly;
    private static HttpClient m_httpClient = new();
    private static Asset m_latestAsset;
    private static readonly object m_updateLock = new();
    private static CancellationTokenSource m_cts;

    public static Release LatestRelease
    {
        get;
        private set;
    }

    public static Version LatestVersion
    {
        get;
        private set;
    }

    public static OSPlatform DefaultOS { get; set; }

    public static Version CurrentVersion
    {
        get => m_assembly.GetName().Version;
    }

    public static UpdaterResult? LastResult { get; private set; }

    public static string RepoUrl
    {
        get => $"www.github.com/{Owner}/{RepoName}";
    }

    static UpdateManager()
    {
        //m_httpClient.DefaultRequestHeaders.UserAgent.TryParseAdd(m_assembly.GetName().Name);
    }

    public static async Task<UpdaterResult> TryCheckForUpdatesAsync()
    {
        UpdaterResult result = default;

        logger?.Log("Checking for updates");
        try
        {
            m_httpClient.DefaultRequestHeaders.UserAgent.TryParseAdd(m_assembly.GetName().Name);
            var release = await m_httpClient.GetFromJsonAsync<Release>($"https://{apiUrl}",
                new JsonSerializerOptions() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower });

            logger?.Log($"Parsed object from server response {JsonSerializer.Serialize(release)}");
            if ((release?.Assets?.Count ?? 0) == 0) return UpdaterResult.ReleasesNotFound;

            var latestVer = new Version(FilterVersionString(release.TagName));
            m_latestAsset = release.Assets.First((el) => IsArchitectureMatch(el.Name));

            result = latestVer > CurrentVersion ? UpdaterResult.NewVersionFound : UpdaterResult.VersionUpToDate;

            LatestVersion = latestVer;
            LatestRelease = release;
#if DEBUG // to be able download older version when debugging
            result = UpdaterResult.NewVersionFound;
#endif
        }
        catch (Exception e)
        {
            logger?.LogError($"Error checking for update {e}");

            if (e is HttpRequestException) result = UpdaterResult.ConnectionError;
            if (e is InvalidOperationException) result = UpdaterResult.ArchitectureNotFound;

            m_latestAsset = null;
        }

        LastResult = result;
        logger?.Log($"Checking for updates result: {result}");
        return result;
    }

    public static async Task<UpdaterResult> TryUpdateAsync(
        IProgress<CurrentTotalBytes> downloadProgress = null, 
        IProgress<double> extractionProgress = null, 
        IProgress<double> copyProgress = null)
    {
        CancellationToken token;
        lock (m_updateLock)
        {
            if (m_cts != null) return UpdaterResult.UpdateFailed;
            m_cts = new CancellationTokenSource();
            token = m_cts.Token;
        }

        try
        {
            var result = await TryCheckForUpdatesAsync();
            if (token.IsCancellationRequested) return UpdaterResult.Canceled;
            if (result != UpdaterResult.NewVersionFound) return result;

            var downloadRes = await TryDownloadAsync(m_latestAsset.BrowserDownloadUrl, m_latestAsset.Name, token, downloadProgress);
            if ((downloadRes.Res != UpdaterResult.Downloaded) || string.IsNullOrEmpty(downloadRes.Path)) return downloadRes.Res;

            var path = downloadRes.Path;
            var updateFolder = Path.GetDirectoryName(path);
            result = token.IsCancellationRequested
                ? UpdaterResult.Canceled
                : await TryUnzipAsync(path, token, extractionProgress);
            if (token.IsCancellationRequested) result = UpdaterResult.Canceled;

            if (result == UpdaterResult.Unpacked)
            {
                // Installation is synchronous and cannot safely be interrupted once started.
                result = TryCopyAndRestart(updateFolder, copyProgress)
                    ? UpdaterResult.Updated
                    : UpdaterResult.UpdateFailed;
            }
            else
            {
                TryDeleteFolder(updateFolder);
            }

            LastResult = result;
            return result;
        }
        finally
        {
            lock (m_updateLock)
            {
                m_cts.Dispose();
                m_cts = null;
            }
        }
    }

    public static bool TryDeleteBackup() =>
        TryDeleteFolder(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, BackupFolderName));

    public static void CancelUpdate()
    {
        lock (m_updateLock)
        {
            m_cts?.Cancel();
        }
    }

    private static bool TryCopyAndRestart(string updateFolder, IProgress<double> copyProgress = null)
    {
        try
        {
            string copyTo = Path.TrimEndingDirectorySeparator(AppDomain.CurrentDomain.BaseDirectory);
            string copyFrom = updateFolder + @$"\{ExtractedFolder}";
            string program = Environment.ProcessPath;

            // just in case
            bool isValidPaths = (Directory.GetParent(updateFolder).ToString() == copyTo) &&
                (Directory.GetParent(program).ToString() == copyTo);
            if (string.IsNullOrEmpty(program) || !isValidPaths) return false;

            if (!TryOvewriteFiles(copyFrom, copyTo, copyProgress))
            {
                return false;
            }

            TryDeleteFolder(updateFolder);

            Process.Start(program, ArgsHandler.Args.AfterUpdateArg);

            return true;
        }
        catch (Exception e) 
        {
            logger?.LogError($"Error restarting the program {e}");
        }
        return false;
    }

    private static bool TryOvewriteFiles(string fromFolder, string toFolder, IProgress<double> copyProgress = null)
    {
        return UpdaterFileInstaller.TryInstall(
            fromFolder,
            toFolder,
            BackupFolderName,
            copyProgress,
            e => logger?.LogError($"Error overwriting files {e}"));
    }

    private static async Task<UpdaterResult> TryUnzipAsync(string path, CancellationToken token, IProgress<double> progress = null)
    {
        var result = UpdaterResult.ArchiveExtractionFailed;
        try
        {
            await ZipFileExtension.ExtractToDirectoryAsync(path, Path.GetDirectoryName(path), totalProg: progress, cancellationToken: token);
            result = UpdaterResult.Unpacked;
        }
        catch (Exception e)
        { 
            if (e is TaskCanceledException || (e is OperationCanceledException && token.IsCancellationRequested)) result = UpdaterResult.Canceled;

            logger?.LogError($"Error unzipping update {e}");
        }
        return result;
    }

    private static async Task<(UpdaterResult Res, string Path)> TryDownloadAsync(string url, string fileName, CancellationToken token, IProgress<CurrentTotalBytes> progress = null)
    {
        var result = (Res: UpdaterResult.DownloadFailed, Path: string.Empty);
        string path = "";
        try
        {
            using var resp = await m_httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
            resp.EnsureSuccessStatusCode();

            var contentLen = resp.Content.Headers.ContentLength;

            path = $"{AppDomain.CurrentDomain.BaseDirectory}{GenerateName()}";
            Directory.CreateDirectory(path);
            result.Path = $@"{path}\{fileName}";

            await using FileStream fs = File.Create(result.Path);
            await using var download = await resp.Content.ReadAsStreamAsync(token);
            if ((contentLen is null) || (progress is null))
            {
                await download.CopyToAsync(fs, token);
            }
            else
            {
                CurrentTotalBytes bytes = new((ulong)contentLen.Value);
                var relProgress = new Progress<long>(readBytes =>
                {
                    bytes.Current = (ulong)readBytes;
                    progress.Report(bytes);
                });
                await download.CopyToAsync(fs, relProgress, token);
            }
            result.Res = UpdaterResult.Downloaded;
        }
        catch (Exception e)
        {
            if (e is TaskCanceledException || (e is OperationCanceledException && token.IsCancellationRequested)) result.Res = UpdaterResult.Canceled;

            result.Path = string.Empty;
            TryDeleteFolder(path);

            logger?.LogError($"Error downloading update {e}");
        }
        return result;
    }

    private static string GenerateName()
    {
        Random rand = new();
        StringBuilder sbIn = new(Guid.NewGuid().ToString());
        StringBuilder sbOut = new();
        var len = sbIn.Length;
        for (int i = 0; i < len; i++)
        {
            // randomly remove '-' from guid to obfuscate name
            if (sbIn[i] == '-')
            {
                if (rand.Next(100) < 60) continue;
            }
            sbOut.Append(sbIn[i]);
        }
        return sbOut.ToString();
    }

    private static bool TryDeleteFolder(string path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path))
            {
                Directory.Delete(path, true);
            }
            return true;
        }
        catch (Exception e)
        {
            logger?.LogError($"Error deleting folder {path} {e}");
        }
        return false;
    }

    private static bool IsArchitectureMatch(string name)
    {
        var arch = RuntimeInformation.ProcessArchitecture;
        switch (arch)
        {
            case Architecture.X86:
            case Architecture.X64:
            case Architecture.Arm:
            case Architecture.Arm64:
                return name.Contains(arch.ToString(), StringComparison.OrdinalIgnoreCase);
            default:
                return false;
        }
    }

    private static bool IsOsMatch(string name)
    {
        bool result = false;
        string strToCheck = "";
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            strToCheck = "win";
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            strToCheck = "linux";
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            strToCheck = "macos";
        }
        return result = name.Contains(strToCheck, StringComparison.OrdinalIgnoreCase);
    }

    private static string FilterVersionString(string ver)
    {
        StringBuilder versionIn = new(ver);
        StringBuilder versionOut = new();
        var len = versionIn.Length;
        for (int i = 0; i < len; i++)
        {
            var ch = versionIn[i];
            if (char.IsDigit(ch) || (ch == '.'))
            {
                versionOut.Append(ch);
            }
        }
        return versionOut.ToString();
    }
}
