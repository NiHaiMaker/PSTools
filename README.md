# PSTools

面向美术和游戏开发的 Photoshop 工具集合。完整下载后，按需安装各个工具。每个工具单独保存设置，可独立更新和卸载。

**[下载 Windows x64 工具包](https://github.com/NiHaiMaker/PSTools/releases/latest/download/PSTools-Windows-x64.zip)** · [版本记录](https://github.com/NiHaiMaker/PSTools/releases) · [框架规划和接入指南](docs/architecture.md)

## 工具目录

| 工具 | 用途 | Photoshop 入口 |
| --- | --- | --- |
| [物品快速导出](PsdItemExport-Windows/使用说明.txt) | 为可见图层统一外描边、裁边，按层导出透明 PNG | 动作 → 物品快速导出 → 描边并导出 PNG |

## 安装与使用

1. 下载并完整解压 `PSTools-Windows-x64.zip`。GitHub 自动生成的 Source code 包需要自行编译。
2. 进入所需工具的目录。物品快速导出位于 `PsdItemExport-Windows`，需要 Windows x64、.NET Framework 4.8 和支持 COM 的 Photoshop 桌面版。已在 Photoshop 2026（27.0）测试，程序未签名。
3. 在 Photoshop 选择 **文件 → 脚本 → 浏览**，运行该目录下的 `安装到Photoshop.jsx`。安装一次后，从 **窗口 → 动作**（Alt + F9）启动。
4. 保存目标 PSD，运行「描边并导出 PNG」。建议先用黑色 2 px 外描边、2 px 透明留白试导出第一张，确认后再导出全部。

物品快速导出适用于每件物品独占一层的 sRGB 8 位 PSD。工具读取磁盘上的图层像素，忽略原有图层样式，输出到新的同级目录。分组、蒙版、剪贴、调整图层、ZIP 压缩图层和 PSB 暂不支持。详细参数、更新和卸载步骤见对应的使用说明。

## 从源码构建

在 Windows PowerShell 5.1 或 PowerShell 7 中，从仓库根目录运行。物品快速导出使用 .NET Framework 自带的 64 位 C# 编译器。构建和自动测试无需启动 Photoshop。

```powershell
.\build.ps1 -List                  # 列出工具、ID 和版本
.\build.ps1 -Tool PsdItemExport    # 单独测试和打包一个工具
.\build.ps1                        # 测试并打包全部工具
.\tests\Build.Tests.ps1            # 检查多工具构建与打包隔离
```

压缩包和 SHA-256 校验文件位于 `dist/`。新增工具时，参考[工具目录约定和最小示例](docs/architecture.md#新增一个工具)，无需修改根构建脚本。
