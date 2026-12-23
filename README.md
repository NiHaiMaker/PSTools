# PSTools

在 Photoshop 里为可见图层统一添加外描边，并将每层单独导出为透明 PNG。适合道具、图标等一层一件的素材。

**[下载 Windows 安装包](https://github.com/NiHaiMaker/PSTools/releases/latest/download/PSTools-Windows-x64.zip)** · [版本记录](https://github.com/NiHaiMaker/PSTools/releases) · [使用说明](PsdItemExport-Windows/使用说明.txt)

## 安装与使用

需要 Windows x64、.NET Framework 4.8 和支持 COM 的 Photoshop 桌面版。已在 Photoshop 2026（27.0）上测试。程序未签名，仓库和安装包均含源码。

1. 下载并完整解压 `PSTools-Windows-x64.zip`。GitHub 自动生成的 Source code 压缩包需要自行编译。
2. 在 Photoshop 中选择 **文件 → 脚本 → 浏览**，运行 `PsdItemExport-Windows/安装到Photoshop.jsx`。每台电脑安装一次即可。
3. 保存目标 PSD。按 **Alt + F9** 打开动作面板，展开 **物品快速导出**，选中 **描边并导出 PNG**，点击底部 ▶。
4. 设置参数，点 **试导出第一张** 检查最上方可见物品，再点 **导出全部**。也可以直接打开 `ItemExport.exe`，拖入 PSD。

| 参数 | 默认值 | 说明 |
| --- | --- | --- |
| 外描边 | 2 px | 1–64 px，纯色、不透明 |
| 描边颜色 | `#000000` | 六位十六进制 RGB |
| 透明留白 | 2 px | 描边以外每侧增加 0–128 px |
| 跳过背景 | 开启 | 多层文件中，跳过完全不透明且覆盖整张画布的最底层 |

每次导出在 PSD 旁新建目录，按图层名生成 PNG，重名时自动编号。工具记住上次导出的路径和参数。原 PSD 保持不变。

## 适用范围

- 使用 sRGB、RGB 8 位的 PSD，图层为普通像素层或带已保存像素的智能对象。要求正常混合，图层和填充不透明度均为 100%。
- 工具读取磁盘上已保存的像素，忽略原图层样式，将物品排进临时图集，交给 Photoshop 一次描边，再按各自范围裁切。已经画进像素的描边仍会保留。部分智能对象与逐层重算可能有细微差异。
- 当前不支持分组、蒙版、剪贴、调整层、ZIP 压缩图层及 PSB。图集过大时可分批处理。导出期间请保持 Photoshop 空闲。

## 从源码构建

在 Windows 上克隆仓库，在根目录用 PowerShell 运行以下命令。构建使用 .NET Framework 自带的 64 位 C# 编译器，无需安装 Photoshop 即可运行读取器测试。

```powershell
git clone https://github.com/NiHaiMaker/PSTools.git
cd PSTools
.\build.ps1
```

脚本运行 `tests/PsdReaderTests.cs`，编译应用，并生成 `dist/PSTools-Windows-x64.zip` 和校验文件。只编译应用可双击 `PsdItemExport-Windows/Source/build.cmd`。运行安装脚本和实际描边需要 Photoshop。

## 更新与卸载

关闭导出工具，解压新版本，再次运行安装脚本即可更新。卸载时，在动作面板删除「物品快速导出」动作组，然后删除 `%LOCALAPPDATA%\PsdItemExport`。如直接运行过解压目录中的程序，个人参数保存在该目录的 `options.txt`。
