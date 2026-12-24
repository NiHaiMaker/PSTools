# PSTools

Windows 上的独立 PSD 工具箱。选择一份已保存的 PSD，在左侧切换图层预览与批量描边导出。读取、预览、描边及写入全部在本机完成，无需安装或启动 Photoshop。

**[下载 PSTools.exe（Windows x64）](https://github.com/NiHaiMaker/PSTools/releases/latest/download/PSTools.exe)** · [版本记录](docs/changelog.md) · [接入新工具](docs/architecture.md)

## 使用

1. 下载后直接双击 **PSTools.exe**。需要 Windows x64 和 .NET Framework 4.8。程序未签名，GitHub 的 Source code 包需要自行构建。
2. 点击「选择 PSD」或拖入文件。也可以把 PSD 拖到程序图标上启动。
3. 在左侧选择工具。切换时保留当前文件及已填写的参数。点击「使用说明」查看当前工具的内置帮助，点击「版本日志」查看更新内容并手动检查新版本。

| 工具 | 用途 |
| --- | --- |
| [物品快速导出](PsdItemExport-Windows/使用说明.txt) | 自选描边、透明留白、画布尺寸和输出目录，按图层导出 PNG |
| [图层预览](LayerPreview-Windows/使用说明.txt) | 搜索可见图层，查看名称、尺寸和透明区域 |

**导出预设**　下拉列表只包含「默认」和个人预设。「默认」用于恢复初始参数，不能删除、重命名或覆盖。调好参数后点「另存为…」或「保存预设…」，命名后即可从下拉框直接切换。预设包含描边、透明留白、背景层过滤、画布、适配和输出方式。切换时保留当前 PSD 和输出目录。个人预设可点「更新」并确认覆盖。支持重命名、删除和重启恢复。预设仅保存在本机用户目录。

**输出位置**　试导出和全部导出默认直接写入指定目录，未指定时使用 PSD 同级目录。确认选择后立即记住目录，重启后仍然有效。点「跟随 PSD」可恢复输出到源文件旁，保留上次手选位置。有同名 PNG 时，写入前统一列出冲突文件，可选「覆盖同名文件」「新建文件夹」或「取消」。想保留每次的结果，可选「总是新建文件夹」。

导出默认按内容裁边。勾选「固定画布」可统一所有 PNG 的宽高，四周透明留白计入画布。可以只缩小超出范围的物品、将所有物品等比缩放到可用空间，或保留原尺寸并居中裁剪。若只想导出原始像素，可取消外描边并把留白设为 0。

建议使用每件物品独占一层的 sRGB、RGB 8 位 PSD，正常混合，图层和填充不透明度均为 100%。支持普通像素层和带已保存像素的智能对象，忽略旧图层样式。暂不支持分组、蒙版、剪贴、调整层、ZIP 压缩图层或 PSB。

## 从 1.x 升级

直接运行新版 EXE。新版没有 Photoshop 安装脚本、动作或 COM 依赖，不读取或修改旧版安装目录。原始 PSD 保持不变。本地抗锯齿算法与旧版 Photoshop 渲染存在细微差异，建议先试导出。最近文件与导出设置保存在 `%LOCALAPPDATA%\PSTools`。

## 版本日志与更新

程序左侧的「版本日志」会显示最近版本的更新内容。「检查更新」只访问 GitHub 公开 API，发现新版本后打开官方发布页。程序启动后每天最多自动检查一次。下载后关闭正在运行的旧程序，再用下载的 `PSTools.exe` 替换旧文件。检查失败不会影响本地 PSD 处理，程序也不会在后台替换正在运行的 EXE。

完整版本记录见 [docs/changelog.md](docs/changelog.md)。

## 构建与测试

在仓库根目录用 Windows PowerShell 5.1 或 PowerShell 7 运行。使用 .NET Framework 的 64 位 C# 编译器。

```powershell
.\build.ps1 -List                     # 按界面顺序列出已注册工具
.\build.ps1                           # 只发布 dist/PSTools.exe
.\build.ps1 -Tool PsdItemExport       # 单独构建物品导出
.\build.ps1 -Tool LayerPreview        # 单独构建图层预览
.\tests\Build.Tests.ps1              # 验证多模块构建及打包
powershell.exe -NoProfile -File .\tests\Export.Tests.ps1
powershell.exe -NoProfile -STA -File .\tests\Ui.Tests.ps1
powershell.exe -NoProfile -STA -File .\tests\Presets.Tests.ps1
```

分发时只需复制 `dist/PSTools.exe`。两个工具和使用说明均已内置。构建脚本在控制台显示 SHA-256，测试产物及单工具开发版本位于 `obj/`。
