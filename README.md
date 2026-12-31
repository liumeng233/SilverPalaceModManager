# 白银之城 · Mod 管理器（SilverPalaceModManager）

《白银之城》（Silver Palace）的 Windows 桌面 Mod 管理器。用 C# / WPF 编写，单文件 exe，无需安装。

> 管理 Mod 库 → 一键启用/停用 → 应用更改时只把已启用的 Mod 复制到游戏 `AuroraMods` 目录；支持预览外观图、在 GameBanana / Nexus Mods 搜索并下载 Mod、检查并直接覆盖更新已拥有的 Mod，以及把英文简介机器翻译成中文。

![主界面](docs/screenshots/main.jpg)

![在线获取与翻译](docs/screenshots/online.jpg)

## 使用前提（重要）

本程序只是 **Mod 管理器**，不是 Mod 加载器：

- 它只负责管理 Mod 库、预览外观、下载 Mod，并把启用的 Mod 复制到 `SilverPalace\Content\Paks\AuroraMods\`。
- **它不包含、不下载、不安装 Mod 加载器**，也不会修改 `Binaries\Win64\` 下的任何文件。
- 要让 `AuroraMods` 里的 Mod 真正被游戏加载，需要你的游戏**已经安装可用的 Aurora 加载器**：即 **Aurora Launcher**（作者 Daturaxoxo / Aurora 团队），安装后会在 `SilverPalace\Binaries\Win64\` 下提供 `AuroraEngine.dll` 等加载器文件。
- **Aurora Launcher 官方获取渠道**（请只从官方渠道下载，谨防假冒域名）：
  - 官方网站：<https://getaurora.moe/> ，下载页：<https://getaurora.moe/en/download>
  - GitHub：<https://github.com/Daturaxoxo/Aurora>
  - GameBanana：<https://gamebanana.com/tools/25428>
- 使用步骤：先从上述官方渠道下载并安装 Aurora Launcher → 在 Aurora 中配置 / 启动《白银之城》→ 确认 `SilverPalace\Binaries\Win64\AuroraEngine.dll` 等加载器文件存在 → 再用本管理器把 Mod 复制到 `AuroraMods`，并通过 Aurora 启动游戏。
- 如果未安装 Aurora Launcher，管理器仍能正常复制 Mod 到 `AuroraMods`，但游戏启动时不会读取这些 Mod。
- 游戏更新后加载器可能失效或被覆盖，此时需要重新安装对应版本的 Aurora Launcher，再打开管理器点「重新部署」。

> 注意：Aurora Launcher 是独立的第三方项目，使用 **Aurora Application License v1.2**（不是 GPL）。本仓库与 Release **不附带、不分发**其安装包或任何加载器文件，只提供官方获取链接。

## 内容分级与免责声明

- 本管理器仅提供 Mod 管理功能，**不制作、不托管、不打包、不分发任何 Mod 内容**；所有 Mod 均来自 GameBanana / Nexus Mods 等第三方网站，其内容由 Mod 作者负责。
- 第三方网站可能包含成人 / 色情或敏感内容。管理器**默认隐藏**第三方分级信息标记的成人 / 敏感条目；过滤仅依据公开分级字段与关键词，**无法保证 100% 准确**。
- 如需查看，用户必须手动勾选「显示 R18 / 成人内容」并在弹窗中确认**已年满 18 周岁**（或所在地法定成年年龄）、自愿查看且不会向未成年人或他人传播。该确认仅代表用户本人承诺，**不免除用户遵守所在地法律法规的义务**。
- 请勿向未成年人展示或传播成人内容，也请勿通过网盘、群聊或其他渠道向他人分发。因查看、下载、安装或使用第三方 Mod 产生的一切后果由用户自行承担，作者与贡献者不承担任何责任。

## 功能特性

- **Mod 库管理**：所有 Mod 统一放在 `Mods\` 文件夹，管理器里随时启用/停用；「应用更改」会清理 `AuroraMods` 并只复制已启用的 Mod。
- **模型外观预览**：读取每个 Mod 自带的 `preview.jpg` / `icon.png`，支持滚轮缩放、拖拽平移、双击还原和全屏查看。
- **冲突提示**：同一角色的多个 Mod 同时启用时给出同角色冲突提醒。
- **在线获取 Mod**：
  - **GameBanana**：直接列出《白银之城》Mod（约 197 个），支持最多下载 / 最新发布 / 最近更新 / 最多点赞 / 最多浏览 / 名称排序，本地即时搜索筛选，查看大图、简介、文件列表，一键下载并自动解压 zip / 7z / rar 导入 Mod 库。
  - **Nexus Mods**：填写自己的 Personal API Key（保存在本机 `config.json`）后可在管理器内浏览热门 / 最新 / 最近更新列表与文件列表。免费账号无法 API 直链下载时，会打开 Mod 页面供手动下载，再用「导入本地压缩包」导入；Premium 账号可尝试 API 直链。
  - **隐藏已拥有 Mod**：获取列表会自动隐藏 Mod 库中已经拥有的 Mod（优先按来源 ID 判断，没有来源 ID 时按名称判断），避免重复下载；底部会显示已隐藏数量。想查看已拥有的 Mod 请用「可更新 Mod」页面或主界面 Mod 库。
- **翻译简介**：在线 Mod 详情页提供「翻译简介」按钮，一键把英文简介机器翻译为中文，可随时切回原文并缓存译文；无需 API Key（需联网）。
- **可更新 Mod**：
  - 主界面顶栏新增「可更新 Mod」入口，自动根据 Mod 的来源信息（GameBanana / Nexus Mods）检查已安装版本与来源最新版本；默认显示全部已拥有的 Mod（可更新项排在最前），勾选「仅显示可更新」可只看可更新项。
  - 来源和本地都带有版本号时按版本号比较（`1.03` 与 `1.3`、`1.0` 与 `1.0.0` 视为等价）；来源未标版本号时，按来源文件更新时间与本地导入时间判断是否可能更新；旧 Mod 缺少来源信息时会提示无法自动检查。
  - 在详情中点击「更新此 Mod」即可下载所选文件并覆盖 Mod 库中的原文件夹：保留原文件夹名、启用状态和旧预览图（新包没有预览图时）；更新已启用的 Mod 后，主界面会把它计入「待应用更改」，点击「应用更改」后才会写入 `AuroraMods`。
  - Nexus Mods 来源仍需填写 API Key；免费账号不支持 API 直链下载时，请手动下载新版本后用「导入本地压缩包」覆盖导入。若同一条来源页面包含多个变体，更新会使用来源页面的最新文件覆盖当前文件夹，请先确认文件适用于当前变体。
- **内容安全过滤与年龄确认**：默认隐藏第三方网站标记为成人 / 敏感（GameBanana 内容分级 warn / hide、Nexus `adult_content` 标记及明显成人关键词）的 Mod；勾选「显示 R18 / 成人内容」时必须先确认已年满 18 周岁，点「否」自动保持隐藏；每次启动默认保持隐藏，不写入配置。
- **本地导入**：支持导入 Mod 文件夹，或 zip / 7z / rar 压缩包（也支持单个 `.pak` / `.dll` / `.asi` 文件）。
- **其他**：F5 刷新、Ctrl+F 搜索、移除到回收站、自动检测游戏是否正在运行、日志与错误提示。

## 下载与使用

1. 从本仓库的 **Releases** 下载 `SilverPalaceModManager-v1.1.zip` 并解压到任意目录（例如 `E:\SilverPalaceModManager`）。
2. 双击 `白银之城Mod管理器.exe`。
3. 首次运行如未找到游戏目录，请确认游戏位于默认路径或编辑 `config.json` 中的 `GameRoot`：
   ```json
   {
     "GameRoot": "E:\\SilverPalaceLauncherCN\\Silver Palace\\SilverPalace",
     "LibraryDir": "E:\\SilverPalaceModManager\\Mods"
   }
   ```
4. 在管理器内启用 Mod 后，点击右上角 **应用更改** 同步到：
   `...\SilverPalace\Content\Paks\AuroraMods\`

> 请先完全退出游戏再点击「应用更改」；管理器检测到游戏运行时也会拒绝覆盖。

更详细的操作说明见 [`使用说明.txt`](使用说明.txt)。

## Nexus Mods API Key 说明

- Nexus 网页受 Cloudflare 保护，下载必须登录账号，因此管理器通过 Nexus 官方 API + 用户自己的 Personal API Key 访问。
- 在管理器内点「获取 API Key」或访问 <https://www.nexusmods.com/users/myaccount?tab=api> 生成 Key，粘贴后点「保存并加载」。
- API Key 只保存在本机 `config.json` 中；本仓库的 `.gitignore` 已排除 `config.json`，不会上传密钥与个人路径。

## 目录结构

```text
SilverPalaceModManager/
├─ 白银之城Mod管理器.exe      可直接运行的 v1.1 程序
├─ 使用说明.txt              中文使用说明
├─ README.md / LICENSE / NOTICE
├─ docs/screenshots/         界面截图
├─ Source/                   完整源码（C# 5 / WPF / XAML）
│  ├─ MainWindow.cs / UI.xaml
│  ├─ OnlineService.cs / OnlineWindow.cs / OnlineUI.xaml
│  ├─ TranslationService.cs
│  ├─ ModService.cs / Models.cs / PreviewWindow.cs / Program.cs
│  ├─ build.ps1 / app.manifest / app.ico
└─ config.json（本地生成，不提交）
```

## 从源码构建

`Source/build.ps1` 会调用 Windows 自带的 .NET Framework 4.x 编译器（`csc.exe`，C# 5 语法），生成单文件 `白银之城Mod管理器.exe`：

```powershell
pwsh -NoProfile -File .\Source\build.ps1
```

依赖仅限 Windows 自带的 .NET Framework 4.8 与 WPF 程序集；无需 Visual Studio、NuGet 或第三方运行库。

## 致谢与开源许可

本项目以 **GNU General Public License v3.0（GPL-3.0）** 开源，完整条款见 [`LICENSE`](LICENSE)，补充声明见 [`NOTICE`](NOTICE)。

- **BD2ModManager by bruhnn** — <https://github.com/bruhnn/BD2ModManager>（GPL-3.0）  
  本项目的「Mod 库 + 启用/停用 + 一键复制同步到游戏目录」工作模式、卡片墙布局与若干交互体验参考了 bruhnn 的棕色尘埃 2 Mod 管理器 BD2ModManager。
  BD2ModManager Copyright (c) 2025 bruhnn。
  本项目是针对《白银之城》独立重写的 C# / WPF 实现，**不是** BD2ModManager 的官方版本，也未获得 bruhnn 的背书；本仓库不包含 BD2ModManager 的源代码。若后续引入了来源自 BD2ModManager 的代码或素材，同样按 GPL-3.0 发布并保留 `BD2ModManager by bruhnn` 署名及其 NOTICE 附加条款。
- GameBanana / Nexus Mods 的 Mod 内容与简介归各 Mod 作者所有；本管理器仅提供管理与获取工具。
- 翻译简介使用免费公共翻译服务，机器翻译结果仅供参考。

## 免责声明

本工具仅用于管理用户本地的游戏 Mod，不包含任何游戏本体文件或 Mod 文件。使用 Mod 前请自行确认遵守游戏服务条款及当地法律法规；因使用 Mod 产生的任何问题由使用者自行承担。