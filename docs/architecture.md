# PSTools 桌面工具框架

## 当前结构

PSTools 在构建时把选定的工具面板和使用说明编译进一个 WinForms 程序。完整构建和单工具构建共用同一个窗口，不扫描用户目录，也不加载第三方脚本或程序集。程序只读取已经保存在磁盘上的 PSD，不连接图像编辑器。

| 位置 | 职责 |
| --- | --- |
| [Shared/Shell.cs](../Shared/Shell.cs) | 导航、窗口、文件选择、拖放和任务状态。首次选择时创建面板，切换时保留实例 |
| [Shared/Ui.cs](../Shared/Ui.cs) | 各工具共用的配色、图标绘制、卡片、输入框和按钮。应用图标由构建脚本从 `Shared/PSTools.ico` 编入 EXE |
| [Shared/AppInfo.cs](../Shared/AppInfo.cs) | 集合版本号、GitHub 发布地址和内置版本日志 |
| [Shared/UpdateService.cs](../Shared/UpdateService.cs) | GitHub 最新版本检查。只提示并打开官方下载页，不在运行中替换 EXE |
| [Shared/PsdReader.cs](../Shared/PsdReader.cs) | 解码 PSD 图层并返回从上到下的非预乘 BGRA 像素，检查格式和背景范围 |
| [PsdItemExport-Windows](../PsdItemExport-Windows) | 配置、描边、透明裁切、输出命名和并行写入 |
| [LayerPreview-Windows](../LayerPreview-Windows) | 名称过滤、异步预览、棋盘格和尺寸显示 |
| [build.ps1](../build.ps1) | 读取清单、调用模块测试、生成 Catalog.cs、编译和打包 |
| [tests](../tests) | 共享读取器、模块隔离及窗口交互测试 |

## 新增一个工具

在根目录新增 `<Id>-Windows/`。ID 用字母开头，可包含字母、数字和短横线。保留 PSTools 作为集合名称。下面是只读示例，不属于已发布工具。

```text
LayerInfo-Windows/
├── tool.json
├── Source/
│   └── LayerInfoPanel.cs
├── 使用说明.txt
└── build.ps1                 # 可选的模块测试入口
```

```json
{
  "name": "图层信息",
  "version": "1.0.0",
  "order": 30,
  "description": "查看所选文件的信息。",
  "panel": "LayerInfoPanel",
  "entry": "LayerInfo.exe",
  "files": ["使用说明.txt"]
}
```

`order` 决定导航顺序，同值按 ID 排序。每个面板类名和单工具 EXE 文件名应唯一。构建时由注册表生成面板工厂，编译器会检查面板类型和构造函数。根窗口不包含具体工具的分支。

```csharp
using System;
using System.Windows.Forms;

public sealed class LayerInfoPanel : UserControl
{
    public LayerInfoPanel(ToolContext context)
    {
        var label = new Label { Dock = DockStyle.Fill, UseMnemonic = false };
        Controls.Add(label);
        EventHandler refresh = delegate { label.Text = context.FilePath; };
        context.FileChanged += refresh;
        Disposed += delegate { context.FileChanged -= refresh; };
        refresh(this, EventArgs.Empty);
    }
}
```

- `Source/` 直属 C# 文件随模块参与编译，不单独声明 Main。模块间只依赖公共契约，不能依赖另一模块才能启动。
- `ToolContext.FilePath` 是当前文件，初始可为空。通过 `FileChanged` 刷新界面。耗时操作放到后台，拒绝过期预览结果。不可中断的任务用 `SetBusy(true)` 锁定文件和导航，在 finally 中恢复。
- 每个工具的设置位于 `ToolContext.DataRoot/<Id>/`，最近文件由外壳管理。测试使用独立配置目录。
- 模块的 `build.ps1` 接收 `-OutputDirectory`。测试失败时抛出异常。根脚本把 `files` 中列出的静态文件作为程序集资源嵌入 EXE，资源名为 `<Id>-Windows/相对路径`。各工具提供 `使用说明.txt` 供界面读取，禁止把本地配置、动作、脚本、程序和图片加入该清单。程序由构建脚本单独编译。
- 用 `./build.ps1 -Tool LayerInfo` 检查独立构建，再运行全集构建、`tests/Build.Tests.ps1` 和 `tests/Ui.Tests.ps1`。同步更新 README 的工具表。

## 发布与兼容

全集仅发布 `dist/PSTools.exe`，GitHub Release 只上传这一份可执行文件。无需外置资源或配置文件。构建脚本把校验值打印在控制台，将测试程序和生成的注册表放在 `obj/`。单工具开发构建输出到 `obj/standalone/`，不会改动全集。集合使用 Git 标签管理版本，模块使用清单版本。

2.0 起移除旧动作安装器、启动脚本、文档请求文件与 Photoshop COM 渲染。原有安装目录由用户管理。新版本不修改、删除或执行旧版文件。
