# Changelog

本文件记录 MCLauncher 的主要更新。发布新版本时，请添加对应的 `## [版本号] - YYYY-MM-DD` 章节；发布工作流会优先读取该章节作为 Release 说明，找不到时回退到 `Unreleased`。


## [Unreleased]

### Changed

- 回滚 DPI 感知锁定和固定像素字体改动，恢复 5.2.9 的字体渲染与布局；保留深色备用源提示窗口和设置白屏修复

### Fixed

- 自绘对话框启用整窗合成绘制并移除窗口半透明层，修复打开设置窗口时局部白色闪烁的问题
- 使用 LittleSkin 账号登录时，游戏名字自动同步为当前角色名并设为只读，保存设置不再误报游戏名字为空
- 自动内存分配改为按 Minecraft 版本范围、`mods`/`coremods` 数量和系统可用内存估算；手动模式保持不变
- 日志窗口忽略带缩进/嵌套的 Log4j XML 结束标签，避免原始 `</log4j:Event>` 混入显示

### Removed

- 移除未接入实际逻辑的“启动器皮肤”设置项（随机皮肤 / 默认皮肤）


## [5.3.0]

### Changed

- 站点备用源提示窗口改用与下载窗口一致的深蓝色主题

### Fixed

- 关闭应用 DPI 感知，让 Windows 对固定像素布局整体缩放，修复高分辨率/高缩放屏幕上文字与按钮被裁切的问题

## [5.2.9]

### Added
-修复了一些小问题，又产生了一些新bug

-本次更新需要测试API相关的获取

## [5.2.8]

### Changed

- 自动更新改为优先检查 GitHub Release；GitHub 不可用时才改用站点 JSON 备用源，GitHub 正常但无新版本时不再查询站点

### Added

- 站点备用源发现更新时弹出「我知道了 / 打开GitHub」提示窗口，不自动下载

## [5.2.7]

### Added
-修复了一些小问题，又产生了一些新bug

-本次更新需要测试API相关的获取

-测试软件部分内容的安全性

## [5.2.6]

### Added

- 自动更新增加站点 JSON 备用源：同时查询 GitHub Release 与 `www.redstonestudio.top/api/program.php`，取较新版本；备用源 API Key 在构建时通过 GitHub Secret `PHP_API_KEY` 注入
- 新增 `MCL_FORCE_UPDATE_CHECK=1` 环境变量，用于非官方测试构建强制触发更新检查
- 新增 `MCL_UPDATE_SOURCE=php` / `github` 环境变量，用于只测试站点备用源或 GitHub 源
- 发布工作流在创建 Release 后调用站点 `/sync.php`，让备用源立即同步（使用独立 `SYNC_API_KEY`，300 秒节流）

## [5.2.5]

### Changed

- 主窗口尺寸由 720×450 调整为 900×563，界面控件按 1.25 倍比例同步缩放
- 主界面文字微调：启动游戏 14.5pt、下载/设置 7.5pt、打开目录 8.0pt、版本号 7.5pt、底部版本信息 7.0pt

## [5.2.4]

### Added

- 设置新增「自动识别版本隔离」，默认开启；版本目录存在专属数据或检测到 Forge/Fabric/Quilt/NeoForge/OptiFine 等加载器时自动隔离
- 关闭自动识别后，仍可手动选择根目录或按版本隔离

### Fixed

- 主窗口启动时按当前屏幕工作区居中显示
- 屏幕工作区较小时自动限制窗口尺寸，避免窗口跑出屏幕
- 下载页左侧分类栏撑满内容高度，底部与右侧内容对齐

## [5.2.3] - 2026-12-14

### Added

- Java 路径改为扫描下拉框，并可按游戏版本自动选择兼容 Java
- 独立游戏日志窗口：行数限制、噪音过滤、自动滚动、导出日志、结束游戏进程
- 下载页分类：游戏版本、模组、整合包、数据包、资源包、光影包
- 版本列表自动合并 Mojang 与 BMCLAPI 源
- 版本类型筛选：正式版、远古版本、愚人节版本
- Modrinth 社区资源搜索、项目详情、游戏版本/加载器/预览版筛选与文件下载
- Minecraft 版本安装页：官方原版、Fabric、Quilt、Forge、NeoForge、OptiFine
- 加载器版本目录通过 BMCLAPI / Quilt Meta 获取，并显示版本数与最新版本
- Fabric / Quilt 安装后自动从 Modrinth 选择匹配的 Fabric API 并下载到 `mods`
- 游戏日志改为白底黑字，每行增加分割线；致命/错误/警告/信息/调试支持点击隐藏或恢复
- 清洗 log4j XML 事件，自动合并为 `[时间] [等级] 消息`

### Changed

- 下载页右侧内容延伸到底部，分类改为紧凑列表
- 安装页按可用加载器数量自适应高度，获取失败的加载器默认隐藏
- 安装页自动填入 `<游戏版本>-<加载器>_<加载器版本>` 名称
- 日志导出仅包含当前筛选后可见的内容

### Fixed

- 修正日志等级映射，避免 INFO 被误归入调试
- 修正 log4j 事件按 XML 原文显示、以及消息内容中的 ERROR/WARN 导致误计数的问题
- 修正安装页标题遮挡和底部空白
- 修正 Forge / NeoForge 安装器临时目录权限问题
- 修正 Fabric API 下载进度重复上报

## [5.1.3] - 2026-12-13

### Fixed

- 自动更新安装时替换当前正在运行的 exe，不再要求固定文件名 `MCLauncher.exe`
- 保留用户重命名后的文件名，静默等待退出后复制其他文件并重启同一路径

[Unreleased]: https://github.com/kongxia114/MCLauncher/compare/v5.2.4...HEAD
[5.2.4]: https://github.com/kongxia114/MCLauncher/releases/tag/v5.2.4
[5.1.3]: https://github.com/kongxia114/MCLauncher/releases/tag/v5.1.3
