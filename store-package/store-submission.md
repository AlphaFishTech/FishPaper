# FishPaper 微软商店上架材料（提交时使用）

> 状态：材料已就绪。待办：开发者账号注册（$19）→ Partner Center 手动提交。

## 应用信息
- **名称**：FishPaper
- **版本**：2.0.0.0
- **上传包**：`store-package/FishPaper_2.0.0.0_x64.msixupload`（40.7MB，Partner Center 直传格式，本地不签名、商店重签）
- **框架**：WinUI 3 / Windows App SDK 2.3.1（WindowsAppSDKSelfContained 自包含运行时）
- **架构**：x64
- **分类**：个性化（Personalization）> 壁纸
- **开发者**：AlphaFishTech（智鱼工作室）
- **默认壁纸目录**：`C:\WorldNo1Steve\FishPaper`（品牌目录，体现开发者与产品名；系统盘根目录不可写时自动回退 `%USERPROFILE%\FishPaper`，旧版目录与配置自动迁移）

## 描述（简短，≤200 字符）
FishPaper —— 每日必应壁纸，一键到手。Fluent Design 全新界面，内置 2000+ 张带日期与分类的历史壁纸库，支持多分辨率下载、每日自动换壁纸、幻灯片放映与锁屏同步。列表带签名校验，安全可靠。

## 详细描述
FishPaper 是一款现代化的 Windows 必应壁纸工具（WinUI 3 · Fluent Design）：

🎨 **今日壁纸** —— 每天一张必应精选，720P / 1080P / 4K 预览自由切换
📚 **壁纸库** —— 内置 2021 年至今 2000+ 张历史壁纸，带日期、标题与分类，点击即预览
⬇️ **批量下载** —— 方向 / 宽高比 / 分辨率三级联动，横竖屏全覆盖；命名规则可选（原名 / 日期 / 编号）；历史壁纸按列表锁定日期范围
🖼 **一键设置** —— 桌面 / 锁屏一步到位，幻灯片切换时间与系统设置同步
🌙 **每日壁纸** —— 每天自动把当日必应大图设为桌面背景
🖥 **原生体验** —— Mica 云母背景、Win11 大标题栏按钮、深浅色主题与五种强调色即时切换、托盘常驻
🔒 **安全** —— 壁纸列表经 RSA-2048 签名 + SHA256 校验，防止篡改
🌐 **双源容灾** —— GitHub Pages 主源 + 官网备用源

开源地址：https://github.com/AlphaFishTech/FishPaper

## 关键词（Tags）
壁纸, bing, wallpaper, daily, 桌布, 每日, 必应, fluent

## 隐私政策 URL
https://alphafishtech.github.io/fishpaper-privacy.html

## 截图（建议提交 4-6 张，1366x768+；均已备好，位于本目录 screenshots/）
- store-01-today.png —— 今日壁纸主页
- store-02-download.png —— 下载页（联动 + 命名规则 + 品牌默认目录）
- store-03-preview.png —— 壁纸库预览（缩略图网格）
- store-04-wallpaper.png —— 设置壁纸（显示器预览）
- store-05-about.png —— 关于
- store-06-settings.png —— 软件设置（Win11 风格卡片）

## 提交步骤（Partner Center 手动）
1. 注册 Windows 开发者计划（个人 $19 一次性，1-3 天身份验证）。
2. Apps → New product → MSIX application，名称填 FishPaper。
3. 上传 `FishPaper_2.0.0.0_x64.msixupload`。
4. 商店分配的 Package Identity Name/Publisher 会自动重签包（本地无需签名）。
5. 填写 Listing：描述/截图/关键词/隐私政策 URL（上面已备好）。
6. 年龄分级问卷：无暴力/赌博/社交等 → 全部 3+ / Everyone。
7. 系统要求：Windows 10 19041+ / Windows 11（自包含 WASDK 运行时）。
8. 提交审核（一般 1-3 个工作日）。
