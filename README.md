# PSTools

Windows 上的独立 PSD 工具箱。选择一份已保存的 PSD，在左侧切换图层预览与批量描边导出。读取、预览、描边及写入全部在本机完成，无需安装或启动 Photoshop。

**[下载 Windows x64 工具包](https://github.com/NiHaiMaker/PSTools/releases/latest/download/PSTools-Windows-x64.zip)** · [版本记录](https://github.com/NiHaiMaker/PSTools/releases) · [接入新工具](docs/architecture.md)

## 使用

1. 解压 `PSTools-Windows-x64.zip`，双击根目录的 **PSTools.exe**。需要 Windows x64 和 .NET Framework 4.8。程序未签名，GitHub 的 Source code 包需要自行构建。
2. 点击「选择 PSD」或拖入文件。也可以把 PSD 拖到程序图标上启动。
3. 在左侧选择工具。切换时保留当前文件及已填写的参数。

| 工具 | 用途 |
| --- | --- |
| [物品快速导出](PsdItemExport-Windows/使用说明.txt) | 自选描边、透明留白、画布尺寸和输出目录，按图层导出 PNG |
| [图层预览](LayerPreview-Windows/使用说明.txt) | 搜索可见图层，查看名称、尺寸和透明区域 |

**输出位置**　试导出和全部导出默认直接写入指定目录，未指定时使用 PSD 同级目录。确认选择后立即记住目录，重启后仍然有效。点「跟随 PSD」可恢复输出到源文件旁，保留上次手选位置。有同名 PNG 时，写入前统一列出冲突文件，可选「覆盖同名文件」「新建文件夹」或「取消」。想保留每次的结果，可选「总是新建文件夹」。

导出默认按内容裁边。勾选「固定画布」可统一所有 PNG 的宽高，四周透明留白计入画布。可以只缩小超出范围的物品、将所有物品等比缩放到可用空间，或保留原尺寸并居中裁剪。若只想导出原始像素，可取消外描边并把留白设为 0。

建议使用每件物品独占一层的 sRGB、RGB 8 位 PSD，正常混合，图层和填充不透明度均为 100%。支持普通像素层和带已保存像素的智能对象，忽略旧图层样式。暂不支持分组、蒙版、剪贴、调整层、ZIP 压缩图层或 PSB。

## 从 1.x 升级

请解压到新目录，直接使用新版 EXE。新版没有 Photoshop 安装脚本、动作或 COM 依赖，不读取或修改旧版安装目录。原始 PSD 保持不变。本地抗锯齿算法与旧版 Photoshop 渲染存在细微差异，建议先试导出。最近文件与导出设置保存在 `%LOCALAPPDATA%\PSTools`。

## 构建与测试

在仓库根目录用 Windows PowerShell 5.1 或 PowerShell 7 运行。使用 .NET Framework 的 64 位 C# 编译器。

```powershell
.\build.ps1 -List                     # 按界面顺序列出已注册工具
.\build.ps1                           # 生成 dist/PSTools.exe 和完整 ZIP
.\build.ps1 -Tool PsdItemExport       # 单独构建物品导出
.\build.ps1 -Tool LayerPreview        # 单独构建图层预览
.\tests\Build.Tests.ps1              # 验证多模块构建及打包
powershell.exe -NoProfile -File .\tests\Export.Tests.ps1
powershell.exe -NoProfile -STA -File .\tests\Ui.Tests.ps1
```

运行包包含一个独立 EXE 和工具说明。源代码、构建脚本及测试保存在仓库中。ZIP 旁附有 SHA-256 校验文件。
