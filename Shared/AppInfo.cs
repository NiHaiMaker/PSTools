[assembly: System.Reflection.AssemblyVersion(AppInfo.Version)]
[assembly: System.Reflection.AssemblyFileVersion(AppInfo.Version + ".0")]
[assembly: System.Reflection.AssemblyInformationalVersion(AppInfo.Version)]

internal static class AppInfo
{
    public const string Version = "0.0.1";
    public static readonly bool UpdateChecksEnabled = true;
    public const string RepositoryUrl = "https://github.com/NiHaiMaker/PSTools";
    public const string ReleasesUrl = RepositoryUrl + "/releases";
    public const string LatestApiUrl = "https://api.github.com/repos/NiHaiMaker/PSTools/releases/latest";
    public const string LatestDownloadUrl = ReleasesUrl + "/latest/download/PSTools.exe";

    public static readonly string ReleaseNotes =
        "PSTools v" + Version + "\r\n" +
        "• 透明留白可独立开关。默认关闭描边、留白和固定画布，画布预填 200 × 200 px，按原尺寸居中裁剪。\r\n" +
        "• 新增「直接覆盖」，同名 PNG 将直接替换，不再询问。默认仍在重名时询问。\r\n" +
        "• 选择 PSD 时会定位到上次的文件和目录。\r\n" +
        "• 可读取分组中的普通图层，带矢量蒙版描述的图层按已保存的像素处理。\r\n" +
        "• 修复留白开关错位、画布输入框边框遮挡。预设列表与输入框等宽，修改参数后只显示预设名。\r\n" +
        "• 旧预设可继续编辑，关闭留白后可保存小尺寸画布。改善更新检查的 TLS 兼容性。\r\n\r\n" +
        "PSTools v2.5.0\r\n" +
        "• 增加版本日志窗口，集中查看当前版本和最近更新。\r\n" +
        "• 可从 GitHub 检查更新并打开发布页。\r\n" +
        "• 使用说明和版本入口统一放在左侧导航，继续保持单 EXE 分发。\r\n\r\n" +
        "PSTools v2.4.2\r\n" +
        "• 合并「默认」与「自定义」，下拉列表只保留默认和个人预设。\r\n\r\n" +
        "PSTools v2.4.1\r\n" +
        "• 增加不能删除、重命名或覆盖的内置默认预设。\r\n" +
        "• 兼容旧版同名个人预设，并显示为「默认（个人）」。\r\n\r\n" +
        "PSTools v2.4.0\r\n" +
        "• 增加可命名的导出预设，支持保存、切换、更新、重命名和删除。\r\n" +
        "• 预设保存在本机用户目录，不写入 PSD，也不随 EXE 发送。";
}
