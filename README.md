# FishPaper

[简体中文](#中文) | [English](#english)

## 中文

### ℹ 简介

**FishPaper** 是一款基于 **WinUI 3 / Fluent Design** 的必应每日壁纸工具，由 BingPaper 改进而来。
展示与下载今日壁纸、浏览历史壁纸归档、一键设置桌面壁纸 / 幻灯片放映 / 锁屏壁纸。

### ✔ 功能

- 🏠 **今日壁纸**：展示当日必应壁纸与信息，可切换 720p / 1080p / UHD 预览
- ⬇ **下载壁纸**：按比例与分辨率下载最近 15 天内的历史壁纸，支持竖屏与多线程并发
- 🖼 **壁纸预览**：内置壁纸归档列表（2021-02 起，持续更新），按主题筛选浏览，支持悬停放大
- ⌛ **设置壁纸**：一键设置今日壁纸 / 幻灯片放映 / 锁屏壁纸；切换时间自动与 Windows 系统设置同步
- 🎨 **个性化**：Mica / Acrylic 背景材质、亮暗主题、强调色（蓝 / 绿 / 橙 / 紫 / 粉），均在软件设置中配置
- 🌐 **多语言**：简体中文 / 繁體中文（香港、台湾）/ English
- 🔒 **列表签名校验**：壁纸列表经 RSA-2048 + SHA256 签名，下载后本地验证，防止篡改与恶意内容
- 📦 **MSIX 打包**：支持 MSIX 封装，计划上架 Microsoft Store

### 📥 下载源

| 源 | 说明 |
|---|---|
| GitHub Pages（推荐） | `https://alphafishtech.github.io/res/list.xml` |
| 官网直连（不推荐） | `http://8.163.103.106/res/list.xml`，仅在 GitHub 源不可用时建议连接 |

壁纸数据归档来自 [niumoo/bing-wallpaper](https://github.com/niumoo/bing-wallpaper)，分类参照 BingPaper 早期分类列表，由 `tools/ListBuilder` 自动构建与签名。

### 🔨 构建

- Windows 10 1809+ / Windows 11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) 与 Windows App SDK 运行时

```bash
dotnet build FishPaper.csproj -p:Platform=x64
```

发布与 MSIX 打包：

```bash
dotnet publish FishPaper.csproj -c Release -r win-x64 -p:Platform=x64
# 使用 Windows SDK（NuGet 缓存内）makeappx.exe 按布局打包 .msix
```

### 🔒 许可证

本项目基于 **GPL-3.0** 发布，允许二次编辑与分发，不允许闭源。
原始项目 [BingPaper](https://github.com/AlphaFishTech/BingPaper) by 世一史蒂夫（WorldNo1Steve）。

### ❓ 反馈

欢迎提交 Issue。

## English

**FishPaper** is a Bing daily wallpaper tool built with **WinUI 3 / Fluent Design**, evolved from BingPaper.
It shows and downloads today's wallpaper, browses the full historical archive (since 2021-02), and sets desktop wallpaper / slideshow / lock screen with one click.

Key features: resolution picker (720p/1080p/UHD, portrait support), concurrent downloads, tagged wallpaper gallery, Mica/Acrylic backdrops, light/dark theme with custom accent colors, multi-language UI, and **RSA-2048 + SHA256 signed wallpaper list** to prevent tampering.

Downloads: [GitHub Pages list (recommended)](https://alphafishtech.github.io/res/list.xml), official IP mirror (not recommended, fallback only).

License: **GPL-3.0**. Based on [BingPaper](https://github.com/AlphaFishTech/BingPaper) by WorldNo1Steve.
