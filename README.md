# MCL (MineCraft Launcher) 忘却的旋律启动器 - 经典复刻版

![Version](https://img.shields.io/badge/version-5.1.3-blue.svg)
![Language](https://img.shields.io/badge/language-VB.NET-purple.svg)
![License](https://img.shields.io/badge/license-MIT-green.svg)
> 一个基于 VB.NET 编写的 Minecraft 启动器经典复刻项目。致敬经典，慢慢打磨。

## 📖 项目简介

本项目是对早期经典 Minecraft 启动器（MineCraft Launcher）的 UI 与功能复刻。当前已具备启动本地已安装版本的基础能力，并接入 LittleSkin Yggdrasil 外置登录。

## ✨ 当前进度

- [x] 经典 UI 界面复刻（背景、按钮、下拉框布局）
- [x] 扫描并选择 `.minecraft/versions` 中的本地版本
- [x] 自定义 `.minecraft` 根目录（设置 → 游戏管理 → 游戏目录位置）
- [x] 重命名版本（同步版本目录、JSON/JAR 文件名与 `inheritsFrom` / `jar` 引用）
- [x] 应用图标与自包含单文件 Release（无需安装 .NET 运行时）
- [x] 背景、图标嵌入 EXE，发布包不再依赖外部 `Images` 目录
- [x] LittleSkin 账号登录开关；未勾选时使用标准离线 UUID 启动
- [x] 主页版本号与 GitHub 仓库链接
- [x] GitHub Release 优先 + 站点 JSON 备用源自动更新（GitHub 不可用时改用站点；非强制，可跳过；下载失败可切换公共代理站）
- [x] 启动原版、Forge、Fabric 等已安装版本
- [x] 版本隔离（可在设置中开启，使用 `versions/<版本名>` 作为独立游戏目录）
- [x] 自动识别版本隔离（默认开启；版本专属数据或加载器自动隔离）
- [x] 依赖库自动补全、SHA-1 校验
- [x] LWJGL 原生库按版本解压，生成独立的 `natives` 目录
- [x] Java 路径下拉扫描、启动时按版本自动选择与内存分配（自动内存按版本范围、模组数量和系统内存估算）
- [x] LittleSkin Yggdrasil 登录（email/账号 + 密码，兼容多角色自动绑定首个角色）
- [x] authlib-injector 自动下载、SHA-256 校验和镜像回退
- [x] 启动时自动从 LittleSkin 角色档案加载皮肤（由 authlib-injector 完成）
- [x] 账号令牌使用 Windows DPAPI 加密保存，不保存密码
- [ ] Microsoft / Mojang 正版登录
- [x] 版本安装页：原版 / Fabric / Quilt / Forge / NeoForge / OptiFine（BMCLAPI + 官方安装器）
- [x] Fabric / Quilt 安装后自动从 Modrinth 选择匹配的 Fabric API 并下载到 mods
- [ ] NeoForge 1.20.1 专用客户端安装器
- [ ] 资源文件完整性补全
- [ ] 皮肤管理界面、多角色选择
- [x] 离线登录 / 标准离线 UUID
- [x] 独立游戏日志窗口（半透明天空背景、白底黑字、等级点击筛选、Log4j XML 清洗、自动滚动、导出、结束进程）
- [x] 下载页分类布局与 Mojang / BMCLAPI 自动源切换
- [x] 社区资源 Modrinth 搜索与下载到用户自选目录（纯文字列表）
- [x] Modrinth 项目详情：游戏版本/加载器筛选、预览版开关、指定版本文件下载
- [x] 版本类型筛选（正式版 / 远古版本 / 愚人节版本），完整显示所有版本
- [ ] 1.7.2 及更早版本的虚拟资源目录适配

## 🛠️ 开发环境

- IDE：Visual Studio 2022 或更高版本
- 语言：Visual Basic .NET
- 框架：.NET 10 (`net10.0-windows`)
- UI：WinForms

## 🚀 构建

```powershell
dotnet build MCLauncher.vbproj -c Release
```

生成目录：`bin/Release/net10.0-windows/`。也可以直接打开 `MCLauncher.slnx`。

发布工作流会生成自包含单文件版 `MCLauncher.exe`，普通用户运行 Release 包不需要额外安装 .NET；本地开发调试仍需要 .NET 10 SDK。

主页显示的版本号来自 `MCLauncher.vbproj` 的 `<Version>`，构建时自动带入；发布标签需与之一致（例如 `5.1.1` 对应标签 `v5.1.1`）。GitHub Actions 发布时会用标签或手动输入的版本覆盖程序版本号，并传入 `OfficialBuild=true`；**本地构建不传该参数，主页显示 `DEBUG`，且不会自动检查更新**。

自动更新优先检查 GitHub Release；GitHub 请求失败、超时、限流或无可用 Release 时，才改用站点 JSON（`https://www.redstonestudio.top/api/program.php?slug=mclauncher`）作为备用版本源。GitHub 正常返回但没有新版本时不再查询站点，也不会提示更新。通过站点备用源发现更新时，只提示版本信息，不自动下载（站点不托管安装包），窗口提供「我知道了」和「打开GitHub」按钮；断网且两个来源都不可用时静默跳过。更新包下载失败时可以改用公共 GitHub 代理站重试，不会强制更新。

站点 JSON 的 API Key 不会写进仓库。GitHub Actions 构建时从仓库 Secret **`PHP_API_KEY`** 读取并生成 `Services/GeneratedSecrets.vb`，发布包会包含该 Key。站点开启 API Key 校验后，必须配置这个 Secret；未配置时构建仍会成功，但会输出 warning，备用源将无法认证。API Key 位于客户端包内，只能用于挡普通爬虫，不是强安全凭据。

发布工作流在创建/更新 GitHub Release 后还会调用站点的 `POST /sync.php`（使用独立同步 Secret `SYNC_API_KEY`，300 秒节流），让备用源立即刷新版本数据；同步失败只输出 warning，不影响 Release 本身。`SYNC_API_KEY` 的值与站点后台「发布同步密钥」一致，不要与 `PHP_API_KEY` 混用。

非官方构建默认不检查更新；测试构建可以设置环境变量：

```powershell
$env:MCL_FORCE_UPDATE_CHECK="1"
.\MCLauncher.exe
```

如果只想测试站点备用源或只想测试 GitHub：

```powershell
$env:MCL_UPDATE_SOURCE="php"
# 或
$env:MCL_UPDATE_SOURCE="github"
```

`MCL_UPDATE_SOURCE=php` 会跳过 GitHub；如果 API Key 没注入或填错，就不会出现更新提示。通过 `MCL_UPDATE_SOURCE=php` 测试时，若发现更新会按“站点备用源”处理，只弹提示窗口，不自动下载。

更新安装使用隐藏的 PowerShell + robocopy 静默执行，不会弹出 CMD 窗口；会替换**当前正在运行的 exe 文件**并保留用户重命名后的文件名，然后启动同一个路径。

运行生成的 exe 需要安装 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)。

## 🎮 使用说明

1. 将已有 Minecraft 版本放入 `%APPDATA%\.minecraft\versions\<版本名>\`，并确保 `assets` 已存在。
2. 启动 `MCLauncher.exe`，选择版本并点击启动；如需使用其他整合包目录，可在设置中修改“游戏目录位置”。
3. 首次启动游戏时会要求登录 LittleSkin。登录成功后令牌会加密保存，后续启动会自动校验/刷新；在设置中取消“使用 LittleSkin 账号登录”即可切换到离线登录（标准 `OfflinePlayer` MD5 UUID）。使用 LittleSkin 账号时，游戏名字会自动显示为当前角色名，不需要也不允许手动修改；authlib-injector 会在账号启动时自动准备并加载角色皮肤。
4. Java 需要与游戏版本匹配：
   - 1.7.10 / 1.8.9 / 1.12.2：Java 8
   - 1.17 – 1.20.4：Java 17
   - 1.20.5+：Java 21（26.x 使用 Java 25）
5. Java 路径可直接选择“自动选择（启动时匹配版本）”，也可点“扫描”列出本机已安装 Java 后手动指定；当已选 Java 与版本要求不匹配时，启动器会自动改用兼容版本。
6. 在下载页双击版本可打开安装页，选择原版、Fabric、Quilt、Forge、NeoForge 或 OptiFine 后安装；Forge/NeoForge/OptiFine 会调用官方安装器，首次安装需要较长时间。

当前版本已支持从在线列表安装部分版本和加载器；Fabric/Quilt 安装完成后会自动匹配并下载 Fabric API。启动时仍会自动下载缺失的依赖库、natives 和资源索引。NeoForge 1.20.1 的专用客户端安装器尚未接入。

自动内存分配会按 Minecraft 版本基线和游戏目录下 `mods` / `coremods` 中的 `.jar` 数量估算，并按系统可用内存封顶；手动模式仍然优先使用设置中填写的固定值。

LittleSkin 外置登录依赖 authlib-injector；已在本机 1.7.10 Forge 和 1.20.4 Fabric 环境验证启动链路。1.7.2 及更早版本尚未适配旧版虚拟资源目录，启动器会明确提示不支持，请使用其他启动器或等待后续适配。

同一时间只启动一个游戏进程；需要再次启动时请先退出当前游戏。

## 🔐 账号与隐私

- LittleSkin 密码只用于一次登录请求，不写入配置、不写入日志。
- `accessToken` / `clientToken` 使用 Windows DPAPI（CurrentUser）保存在 `%APPDATA%\MinecraftLauncher531\account.dat`。
- 启动命令写入 `%APPDATA%\MinecraftLauncher531\logs\latest.log` 时会隐藏 access token 和 authlib 预取数据。
- 退出登录会删除本地账号文件。

## 📁 目录结构

```text
App/            应用生命周期事件
Controls/       自定义控件
Forms/          窗口
Services/       启动核心、LittleSkin 认证、自动更新、路径与设置
Images/         背景图
My Project/     VB 项目生成文件
```

启动核心按职责拆分：

- `Services/Launcher/VersionResolver.vb`：版本 JSON、继承、参数、依赖描述
- `Services/Launcher/LibraryResolver.vb`：规则过滤、依赖补全、LWJGL natives
- `Services/Launcher/AssetManager.vb`：资源索引、日志配置
- `Services/Launcher/LoaderCatalogService.vb`：BMCLAPI / Quilt Meta 加载器目录
- `Services/Launcher/VersionInstallService.vb`：原版、Fabric、Quilt、Forge、NeoForge 安装
- `Services/Launcher/LaunchArguments.vb`：命令参数和占位符
- `Services/Launcher/MinecraftGameLauncher.vb`：启动入口与进程管理
- `Services/Update/UpdateService.vb`：GitHub / 站点 JSON 更新检查、下载和退出后替换
- `Services/Auth/OfflineProfile.vb`：标准离线 UUID 与离线玩家档案
- `Services/EmbeddedAssets.vb`：内嵌背景资源加载
- `Services/Auth/LittleSkinAuth.vb`：Yggdrasil 登录、刷新、皮肤档案

便携/测试时可用环境变量覆盖目录：`MCL_MINECRAFT_DIR`、`MCL_DATA_DIR`。

## 🤝 参与贡献

欢迎提交 Issue 或 Pull Request。提交前请确保：

```powershell
dotnet build MCLauncher.vbproj -c Release
```

通过并尽量附上复现步骤/日志。

## 📝 开源协议

本项目采用 [MIT License](LICENSE.txt) 开源协议。

## 🙏 致谢

- 感谢当年原作者（忘却的旋律）给游戏社区带来的贡献。
- 感谢 authlib-injector 与 LittleSkin 提供的外置登录能力。
- 加载器目录与安装流程参考 PCL-CE（Apache-2.0）与 Mosslight 的公开实现，本项目用 VB.NET 重新实现。
- 感谢所有为 Minecraft 社区开源生态做出贡献的开发者。
