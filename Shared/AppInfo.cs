
internal static class AppInfo
{
    public const string Version = "2.4.2";
    public static readonly bool UpdateChecksEnabled = false;
    public const string RepositoryUrl = "https://github.com/NiHaiMaker/PSTools";
    public const string ReleasesUrl = RepositoryUrl + "/releases";
    public const string LatestApiUrl = "https://api.github.com/repos/NiHaiMaker/PSTools/releases/latest";
    public const string LatestDownloadUrl = ReleasesUrl + "/latest/download/PSTools.exe";

    public static readonly string ReleaseNotes =
        "开发中更新（未发布）\r\n" +
        "• 增加版本日志窗口，集中查看当前版本和最近更新。\r\n" +
        "• 增加手动检查更新，可直接打开官方单文件 EXE 下载。\r\n" +
        "• 使用说明和更新入口统一放在左侧导航，继续保持单 EXE 分发。\r\n\r\n" +
        "PSTools v2.4.2\r\n" +
        "• 合并「默认」与「自定义」，下拉列表只保留默认和个人预设。\r\n" +
        "• 修改预设时只在当前名称旁显示「已修改」，不增加临时选项。\r\n\r\n" +
        "PSTools v2.4.1\r\n" +
        "• 增加不能删除、重命名或覆盖的内置默认预设。\r\n" +
        "• 兼容旧版同名个人预设，并显示为「默认（个人）」。\r\n\r\n" +
        "PSTools v2.4.0\r\n" +
        "• 增加可命名的导出预设，支持保存、切换、更新、重命名和删除。\r\n" +
        "• 预设保存在本机用户目录，不写入 PSD，也不随 EXE 发送。";
}
