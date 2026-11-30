# Changelog / 更新日志

## v1.4.2

### What's New / 更新内容
- **Open Window After Setup / 安装完成后自动打开主界面**: Passing `--show` when launching the app after installation in `SetupWindow` ensures the main window always opens and activates instead of silently hiding to the tray when `StartMinimizedToTray` is enabled.
- **Zone Overlay Text Wrapping / 避让区域框选与修改文字支持换行**:
  - Enabled automatic text wrapping (`TextWrapping="Wrap"`) and compact spacing for `SelectionSizeText` in `ZoneSelectorWindow`, preventing dimension/coordinate labels (e.g., narrow regions like `102×722 px (2280, 635)`) from clipping.
  - Enabled wrapping on `OverlayHintText` and existing reference zone labels.
- **Separated Auto-Arrange & Takeover Status / 侧边栏分开显示自动排布与接管状态**:
  - Updated the sidebar status card so auto-arrange mode displays **自动排布 / Auto Align**, while system takeover status (`接管状态：已接管` / `接管状态：未接管`) is displayed cleanly on its own dedicated line across all 5 languages.
- **HarmonyOS Sans Typography / 界面字体切换为 HarmonyOS Sans**:
  - Updated WPF typography across the main window, theme styles, zone overlay, and installer to prioritize `HarmonyOS Sans SC, HarmonyOS Sans` with graceful system fallback (`Microsoft YaHei UI, Segoe UI`).

### Downloads / 下载
- **Portable Edition / 免安装绿色版**: `Windows Desktop Enhance.exe`
- **Installer Edition / 安装版**: `Windows Desktop Enhance Setup.exe`

---

## v1.4.1

### What's New / 更新内容
- **Unified On-Desktop Zone Selection & Interactive Resize / 统一桌面框选并支持拖动调整大小**:
  - Both **Exclude Zone (框选避让)** and **Edit (修改)** always use the full-screen desktop marquee overlay (`ZoneSelectorWindow`), keeping aspect ratios purely for automatic categorization and cross-resolution mapping.
  - Editing a zone displays 8 corner/edge resize grip handles and supports dragging inside to move, dragging any edge/corner to resize, redrawing outside, double-clicking or pressing `Enter` / clicking **Save** to confirm.
- **Exclusion Zone Reliability / 修复避让区域概率失效问题**:
  - Fixed `Win32Interop.GetPrimaryDesktopMonitorInfo` and `GetDesktopDpi` falling back to `rcMonitor = rcWork` when `MonitorFromWindow` transiently returned `IntPtr.Zero`, preventing `16:9` monitors from being misread as work-area ratios (`24:13`) and skipping matching exclusion zones.
  - Cleared `FWF_SNAPTOGRID` alongside `FWF_AUTOARRANGE` during takeover/exclusion arrangement so Windows Explorer does not snap icons back into exclusion zones.
  - Updated `NeedsRightAlignTakeover` to detect icons sitting inside active exclusion zones even when drift is within `<= 40px`.
  - Replaced integer-division `PackCellKey` with exact `RECT` overlap checks (`IsSlotOccupied`) for mixed left/right alignment, serialized Shell COM operations with `_shellSyncLock`, and synchronized watcher configuration on zone edits.
  - Updated `ZoneSelectorWindow` DPI transform lookup after `SetWindowPos` and `UpdateLayout()`.
- **Integer Aspect Ratio Formatting / 屏幕比例统一整数比显示**: Always format detected and custom screen aspect ratios as compact reduced integers (`A:B`, e.g., `16:9`, `11:6`, `20:13`) rather than decimal or slash fractions.
- **Automated Detailed GitHub Release Notes / 自动化详尽 Release 更新日志**: Added `CHANGELOG.md` and upgraded `.github/workflows/release.yml` so every release automatically publishes full bilingual update details and asset links instead of a bare changelog URL.

### Downloads / 下载
- **Portable Edition / 免安装绿色版**: `Windows Desktop Enhance.exe`
- **Installer Edition / 安装版**: `Windows Desktop Enhance Setup.exe`

---

## v1.4.0

### What's New / 更新内容
- **In-App Auto-Update (Portable & Installed) / 应用内自动更新（便携版与安装版）**:
  - Added GitHub Releases update checker (`UpdateService`) supporting both automatic background checks on startup and manual checks from the Settings page or system tray menu.
  - Displays a global update notification banner with download progress bar (`UpdateBannerProgress`), one-click **Update Now**, release details, and dismiss controls.
  - Added self-updating workflows for both editions: automated PowerShell replacement & relaunch for the Portable edition (`Windows Desktop Enhance.exe`), and silent `--update` in-place upgrade mode in the Installer (`Windows Desktop Enhance Setup.exe`) preserving registry metadata.
  - Configurable **Auto-check on startup** and **Auto-download & install** toggles in Settings, localized across all 5 languages (EN / 简体中文 / 繁體中文 / 日本語 / 한국어).
- **Repository Cleanup / 仓库清理**: Removed tracked IDE metadata directories (`.idea`, `.codex`) and added them to `.gitignore`.

### Downloads / 下载
- **Portable Edition / 免安装绿色版**: `Windows Desktop Enhance.exe`
- **Installer Edition / 安装版**: `Windows Desktop Enhance Setup.exe`

---

## v1.3.0

### What's New / 更新内容
- **Adaptive DPI Scaling / 自适应 DPI 缩放**:
  - Enabled Per-Monitor V2 DPI awareness across both the main application and installer (`Win32Interop.GetDesktopDpi` / `WM_DPICHANGED` handling).
  - Automatically scales desktop margins, custom grid spacing, layout snapshots, and UI window bounds when moving across monitors or changing Windows display scaling.
- **Dynamic Aspect-Ratio Exclusion Zone Mapping / 同比例跨分辨率避让区域动态映射**:
  - Normalized exclusion zone geometry (`NormLeft`, `NormTop`, `NormWidth`, `NormHeight`) and aspect ratio matching (`AspectRatioHelper`), allowing rules to map proportionally across any resolution sharing the same aspect ratio (e.g., `1920×1080` ↔ `2560×1440`, `2160×1440` ↔ `3000×2000`).
  - Added per-ratio tabs, reminder banners for off-screen saved ratios, and live preview switching in the Overview card.
  - Synchronized DPI and work-area change detection in `DesktopWatcherService` to re-adapt icon placement automatically after display switches.

### Downloads / 下载
- **Portable Edition / 免安装绿色版**: `Windows Desktop Enhance.exe`
- **Installer Edition / 安装版**: `Windows Desktop Enhance Setup.exe`

---

## v1.2.1

### What's New / 更新内容
- **Custom Transparent App Icon / 自定义透明应用图标**: Added a custom transparent application icon (`app.ico` / `app_icon.png`) across the executable, main window, system tray icon, and installer setup window.

### Downloads / 下载
- **Portable Edition / 免安装绿色版**: `Windows Desktop Enhance.exe`
- **Installer Edition / 安装版**: `Windows Desktop Enhance Setup.exe`

---

## v1.2.0

### What's New / 更新内容
- **Auto Left-Align & Per-Category Alignment / 自动左对齐与分类左右对齐**: Added automatic left-alignment and per-category left/right alignment support for desktop icons (System Icons, Folders, Files & Shortcuts).
- **Tray Menu Sync / 托盘菜单同步**: Synchronized alignment settings and quick actions with the system tray icon menu and localization strings.

### Downloads / 下载
- **Portable Edition / 免安装绿色版**: `Windows Desktop Enhance.exe`
- **Installer Edition / 安装版**: `Windows Desktop Enhance Setup.exe`

---

## v1.1.1

### What's New / 更新内容
- **Automated Code Signing / 自动化代码签名**: Integrated automated SignPath code signing into the GitHub Actions release workflow for both the Portable and Installer editions.
- **Project Metadata & CI / 项目规范与自动构建**: Added MIT `LICENSE`, unified `VERSION` management, and automated GitHub Actions build & release pipeline.

### Downloads / 下载
- **Portable Edition / 免安装绿色版**: `Windows Desktop Enhance.exe`
- **Installer Edition / 安装版**: `Windows Desktop Enhance Setup.exe`

---

## v1.1

### What's New / 更新内容
- **Improved Icon Grouping / 优化图标分组顺序**: Desktop folder icons are now always arranged immediately after Windows system icons (User, This PC, Network, Recycle Bin, Control Panel), followed by regular files and shortcuts — consistent across all 4 native sort modes (Name, Size, Item Type, Date Modified) and both Ascending/Descending orders.
- **Archive Distinction / 精准识别文件夹**: Distinguishes real filesystem folders from virtual shell folders and .zip archive streams (SFGAO_STREAM).

### Downloads / 下载
- **Portable Edition / 免安装绿色版**: `Windows Desktop Enhance.exe`
- **Installer Edition / 安装版**: `Windows Desktop Enhance Setup.exe`

---

## v1.0.0

### Downloads / 下载
- **Portable Edition / 免安装绿色版**: `Windows Desktop Enhance.exe`
- **Installer Edition / 安装版**: `Windows Desktop Enhance Setup.exe`

### Highlights / 核心亮点
- Native Shell COM (IFolderView2 / IShellFolder2::CompareIDs) right-alignment preserving Windows native sorting (**Name**, **Size**, **Item Type**, **Date Modified**)
- Auto right-align with automatic Windows FWF_AUTOARRANGE takeover
- Desktop exclusion zones (draw, edit, toggle, remove directly on desktop)
- Layout snapshot backup & auto-restore guard on system reset / resolution change / Explorer restart
- Material Design 3 rounded UI with 6 theme colors, Dark/Light/Pure Black modes & 5 languages (EN / 简体中文 / 繁體中文 / 日本語 / 한국어)
