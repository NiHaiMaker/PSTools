using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class UpdateInfo
{
    public readonly Version Version;
    public readonly string Tag;
    public readonly string HtmlUrl;

    public UpdateInfo(Version version, string tag, string htmlUrl)
    {
        Version = version;
        Tag = tag;
        HtmlUrl = htmlUrl;
    }
}

internal static class UpdateService
{
    static readonly object Gate = new object();
    static Task<UpdateInfo> pending;

    static string LastCheckPath {
        get { return Path.Combine(ToolContext.DefaultRoot, "last-update-check.txt"); }
    }

    static bool ShouldRunAutomaticCheck()
    {
        try {
            if (!File.Exists(LastCheckPath)) return true;
            return DateTime.UtcNow - File.GetLastWriteTimeUtc(LastCheckPath) >= TimeSpan.FromDays(1);
        } catch { return true; }
    }

    static void RecordSuccessfulCheck()
    {
        try {
            Directory.CreateDirectory(ToolContext.DefaultRoot);
            File.WriteAllText(LastCheckPath, DateTime.UtcNow.ToString("O"), Encoding.UTF8);
        } catch { }
    }

    public static async Task<UpdateInfo> GetLatestAsync()
    {
        // .NET Framework 4.8 may inherit an older process default on some Windows installations.
        // GitHub requires TLS 1.2 or newer for the API request.
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        using (var client = new WebClient()) {
            client.Encoding = Encoding.UTF8;
            client.Headers[HttpRequestHeader.UserAgent] = "PSTools/" + AppInfo.Version;
            client.Headers[HttpRequestHeader.CacheControl] = "no-cache";
            string json = await client.DownloadStringTaskAsync(new Uri(AppInfo.LatestApiUrl + "?t=" + DateTime.UtcNow.Ticks));
            Match tag = Regex.Match(json, @"""tag_name""\s*:\s*""v?([0-9]+\.[0-9]+\.[0-9]+)""");
            if (!tag.Success) throw new InvalidDataException("更新清单缺少版本号。");
            Version version;
            if (!Version.TryParse(tag.Groups[1].Value, out version)) throw new InvalidDataException("更新版本号无效。");
            Match html = Regex.Match(json, @"""html_url""\s*:\s*""([^""\\]+)""");
            return new UpdateInfo(version, tag.Groups[1].Value, html.Success ? html.Groups[1].Value : AppInfo.ReleasesUrl);
        }
    }

    public static async Task CheckAsync(IWin32Window owner, bool manual)
    {
        if (!AppInfo.UpdateChecksEnabled) {
            if (manual) MessageBox.Show(owner, "当前为开发版，正式版本发布后开启更新检查。", "检查更新",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!manual && !ShouldRunAutomaticCheck()) return;
        try {
            Task<UpdateInfo> task;
            lock (Gate) {
                if (pending == null || pending.IsCompleted) pending = GetLatestAsync();
                task = pending;
            }
            UpdateInfo latest = await task;
            RecordSuccessfulCheck();
            Version current = new Version(AppInfo.Version);
            if (latest.Version <= current) {
                if (manual) MessageBox.Show(owner, "当前已经是最新版本 v" + AppInfo.Version + "。", "检查更新",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string message = "发现新版本 v" + latest.Tag + "。\r\n当前版本 v" + AppInfo.Version +
                "。\r\n\r\n将打开 GitHub 下载页面，下载后关闭旧程序再替换 PSTools.exe。";
            if (MessageBox.Show(owner, message, "发现新版本", MessageBoxButtons.YesNo, MessageBoxIcon.Information) ==
                DialogResult.Yes) {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    String.IsNullOrEmpty(latest.HtmlUrl) ? AppInfo.LatestDownloadUrl : latest.HtmlUrl) {
                    UseShellExecute = true
                });
            }
        } catch (Exception error) {
            if (!manual) return;
            MessageBox.Show(owner, "检查更新失败。\r\n" + error.GetBaseException().Message, "检查更新",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
