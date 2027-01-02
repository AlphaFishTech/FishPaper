# FishPaper 微软商店上架材料（提交时使用）

## 应用信息
- **名称**：FishPaper
- **版本**：2.0.0.0（Package: FishPaper_2.0.0.0_x64.msix，dist/）
- **框架**：WinUI 3 / Windows App SDK 2.3.1（WindowsAppSDKSelfContained 自包含运行时）
- **架构**：x64
- **分类**：个性化（Personalization）> 壁纸
- **开发者**：AlphaFishTech（智鱼工作室）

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

## 截图（建议提交 4-6 张，1366x768+）
- screenshots/rel-today.png —— 今日壁纸主页
- screenshots/rel-preview.png —— 壁纸库预览（缩略图网格）
- screenshots/rel-download.png —— 下载页（联动 + 命名规则）
- screenshots/rel-wallpaper.png —— 设置壁纸（显示器预览）
- screenshots/rel-settings.png —— 软件设置（Win11 风格卡片）
- screenshots/tray-right.png —— 托盘菜单（可选）

## 提交注意事项
1. Package.appxmanifest 的 Identity Name/Publisher 由 Partner Center 分配后回填（提交时在网页用商店分配值替换，或首次提交留默认让商店改）。
2. 年龄分级问卷：无暴力/赌博/社交等 → 全部 3+ / Everyone。
3. 系统要求：Windows 10 19041+ / Windows 11（自包含 WASDK 运行时）。
4. 功能声明：无需特殊 capabilities（普通文件写入 + 网络 + 锁屏 API 均为默认权限）。锁屏 SetImageFileAsync 属于 uap 默认授权。
5. 上架费用：个人开发者账号 $19（一次性）；注册后需 1-3 天身份验证。

## 提交方式
A. 手动：Partner Center → Apps → New product → 上传 dist/FishPaper_2.0.0.0_x64.msixupload（商店上传格式，由 msix 组装） → 填 listing → 提交审核（一般 1-3 个工作日）。
B. API：需要 Azure AD 应用绑定 Partner Center（等用户账号就绪后可配置自动提交）。
