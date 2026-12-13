# MCL (MineCraft Launcher) 忘却的旋律启动器 - 经典复刻版

![Version](https://img.shields.io/badge/version-5.31-blue.svg)
![Language](https://img.shields.io/badge/language-VB.NET-purple.svg)
![License](https://img.shields.io/badge/license-MIT-green.svg)

> 一个基于 VB.NET 编写的 Minecraft 启动器经典复刻项目。致敬经典，慢慢打磨。

## 📖 项目简介

本项目是对早期经典 Minecraft 启动器（MineCraft Launcher）的 UI 与功能复刻。当前已具备启动本地已安装版本的基础能力，并接入 LittleSkin Yggdrasil 外置登录。

## ✨ 当前进度

- [x] 经典 UI 界面复刻（背景、按钮、下拉框布局）
- [x] 扫描并选择 `.minecraft/versions` 中的本地版本
- [x] 启动原版、Forge、Fabric 等已安装版本
- [x] 版本隔离（`versions/<版本名>` 作为独立游戏目录）
- [x] 依赖库自动补全、SHA-1 校验
- [x] LWJGL 原生库按版本解压，生成独立的 `natives` 目录
- [x] Java 路径检测与版本兼容提示、内存分配
- [x] LittleSkin Yggdrasil 登录（email/账号 + 密码，兼容多角色自动绑定首个角色）
- [x] authlib-injector 自动下载、SHA-256 校验和镜像回退
- [x] 启动时自动从 LittleSkin 角色档案加载皮肤（由 authlib-injector 完成）
- [x] 账号令牌使用 Windows DPAPI 加密保存，不保存密码
- [ ] Microsoft / Mojang 正版登录
- [ ] 版本下载、资源文件补全与自动更新
- [ ] 皮肤管理界面、多角色选择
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

## 🎮 使用说明

1. 将已有 Minecraft 版本放入 `%APPDATA%\.minecraft\versions\<版本名>\`，并确保 `assets` 已存在。
2. 启动 `MCLauncher.exe`，选择版本。
3. 首次启动会要求登录 LittleSkin。登录成功后令牌会加密保存，后续启动会自动校验/刷新。
4. Java 需要与游戏版本匹配：
   - 1.7.10 / 1.8.9 / 1.12.2：Java 8
   - 1.17 – 1.20.4：Java 17
   - 1.20.5+：Java 21（26.x 使用 Java 25）
5. 如果 Java 不匹配，启动器会提示需要更换 Java，而不是直接启动后崩溃。

当前版本只启动**已安装**的版本。版本下载和资源文件完整性补全不在本次基础功能范围内；启动时会自动下载缺失的依赖库、natives 和资源索引。

LittleSkin 外置登录依赖 authlib-injector，当前已测试 1.7.10 及以上版本；1.7.2 及更早版本尚未适配旧版虚拟资源目录，请使用官方登录或其他启动器。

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
Services/       启动核心、LittleSkin 认证、路径与设置
Images/         背景图
My Project/     VB 项目生成文件
```

启动核心按职责拆分：

- `Services/Launcher/VersionResolver.vb`：版本 JSON、继承、参数、依赖描述
- `Services/Launcher/LibraryResolver.vb`：规则过滤、依赖补全、LWJGL natives
- `Services/Launcher/AssetManager.vb`：资源索引、日志配置
- `Services/Launcher/LaunchArguments.vb`：命令参数和占位符
- `Services/Launcher/MinecraftGameLauncher.vb`：启动入口与进程管理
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
- 感谢所有为 Minecraft 社区开源生态做出贡献的开发者。
