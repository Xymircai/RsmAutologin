# 维护规范

## 目录结构与文件归位强制规范（所有后续 Agent 必须遵守）

本节为项目硬性约束，任何人类维护者及 AI Agent 在执行代码修改、调试、构建或文档更新时均必须严格遵守，不得违反：

1. **项目根目录白名单**：根目录仅允许保留必要元文件、Git/GitHub 与 Agent 记忆/协作目录，以及五个固定一级业务目录：

| 类别 | 允许保留的根目录条目 | 说明 |
| --- | --- | --- |
| 必要元文件 | `AGENTS.md`、`README.md`、`LICENSE`、`.gitignore`、`.gitattributes` | 维护入口、说明、内嵌开源许可与 Git 规则 |
| Git / GitHub 与 Agent 协作 | `.git/`、`.github/`、`.workbuddy/`、`.ai-memory/` | 版本库、GitHub 配置及 Agent 记忆/协作文件 |
| 交付目录 | `AA-Program/` | 仅保留单文件 EXE、配套扩展、`自定义内容.py`、`重新构建.bat` 四项 |
| 图像源目录 | `AB-Graphic/` | 应用图标（`Branding/`）与教程图源（`Tutorial/`） |
| 源码目录 | `AC-Original Code/` | `src/`、`scripts/`、`resources/` 及构建配置文件 |
| 文档目录 | `AD-Devlog/` | 使用说明、开发交接、项目档案、开发经验、维护规范与代码索引 |
| 临时工作空间 | `AE-Temporary Space/` | 统一存放 `build/`（构建输出/暂存/校验）与 `scr/`（临时脚本、预览图、测试输出、调试日志）；除 `README.md` 外均已被 `.gitignore` 忽略，版本稳定后可随时清空 |

2. **严格分类归位，禁止随意创建文件**：
   - 严禁在项目根目录、源码目录、文档目录或项目外部同级目录随意新建散落文件、临时目录或测试输出。
   - 严禁遗留与项目无关的冗余文件，包括但不限于软件安装日志（如 `python-install_*.log`）、手工编译残留的 `AC-Original Code/src/**/bin` 与 `obj`、备份副本（`*-副本*`、`*.bak`、`*.tmp`）以及嵌套重复的本地工作笔记目录（如 `AD-Devlog/.local`）。
   - 所有一次性脚本、排查报告、截图预览与编译产物必须归位至 `AE-Temporary Space/scr/` 或 `AE-Temporary Space/build/`，或在验证完毕后立即清理。
3. **收尾必检**：每次任务结束前，Agent 必须核对根目录列表与 `git status`，确保没有新增违规文件或未清理的临时残留。

## 文件与版本

- `AA-Program` 保留两个交付产物和两个维护入口。修改网站逻辑时编辑扩展源码，调整教程时编辑配方与图源，再通过重建生成交付。
- 资源、脚本和文档引用使用相对于仓库或脚本位置的路径。可在任意当前目录调用重建。修改教程资源、目录或命令时，同步核对用户指南和代码索引。
- Git 跟踪源码、图片、OCR 数据、正式文档（`AD-Devlog`）、`AE-Temporary Space/README.md` 和两个重建文件。生成的 EXE、配套扩展、`AE-Temporary Space` 内的临时产物和本机 Agent 记忆由忽略规则处理。浏览器扩展清单中的产品标识随现有实现维护。
- 应用版本以 WinForms 项目为准，每次交付将验证结果写入 [项目档案](B1-Project-Files.md)。目录整理后的首次交付取指定初版的字节和校验值。

### 版本号管理（三段式与递增规则）

以下规则适用于应用版本号，所有后续维护与 Agent 修改必须遵守：

1. **三段式格式**：版本号统一写成 `主版本.次版本.修订号`（如 `0.5.7`），禁止使用四段式（如 `0.5.7.0`）作为版本号。主版本为非负整数且不设位数上限；次版本与修订号各为一位十进制数字（`0`–`9`）。
2. **唯一版本源**：`AC-Original Code/src/EasLoginHelper/EasLoginHelper.csproj` 的 `<Version>` 是唯一版本源，只写三段式。`AssemblyVersion` 与 `FileVersion` 使用 `$(Version)` 派生，`InformationalVersion` 不附加源码修订号，不在项目或代码中另写固定版本号。程序内显示、诊断报告与自检报告统一读取 `Branding.Version`（三段式）。
3. **清单同步**：`AC-Original Code/src/EasLoginHelper/app.manifest` 的 `assemblyIdentity version` 受 Windows 清单格式限制，写三段版本末尾补 `.0` 的四段式（如 `0.5.7` 对应 `0.5.7.0`），必须与 `<Version>` 保持一致。`Build.ps1` 在构建前校验版本格式和清单一致性，不一致时终止构建。
4. **每次修改递增**：每次修改程序（WinForms 源码、内嵌资源、项目文件、清单、构建脚本或随程序内嵌的文档）后，在交付或重建前必须将修订号加 1，例如 `0.5.6` → `0.5.7`。同一批修改只递增一次，验证性重复构建不再递增；仅修改不进入程序产物的文档（如 `README.md`、`AD-Devlog` 中的说明）时不递增。
5. **满 10 进 1**：修订号为 `9` 时再加 1，修订号归 `0`、次版本加 1（`0.5.9` → `0.6.0`）；次版本为 `9` 时同理向主版本进 1（`0.9.9` → `1.0.0`）；主版本继续增长（`9.9.9` → `10.0.0`，仍为三段式）。不得出现 `0.5.10` 或 `0.6.10` 等未进位的写法。
6. **同步更新与记录**：递增后同步更新 `app.manifest`、根目录 `README.md` 的当前版本及 [项目档案](B1-Project-Files.md) 的版本记录；`BUILD-INFO.json` 由构建脚本自动写入新版本。交付前按“验收与恢复”核对 EXE 版本资源（`FileVersion`、`ProductVersion` 为三段式）与哈希。

## 重建

运行程序需要 Windows x64。维护脚本另外需要 Python 3.8 或更高版本和 PowerShell，构建使用锁定的 .NET SDK `10.0.404`。首次获取 SDK 时校验下载文件并缓存到 `%LOCALAPPDATA%\RsmAutologin\BuildSdk\10.0.404`。测试浏览器扩展使用 Node.js。

1. 在 `AA-Program/自定义内容.py` 修改教程配方，把新增图片放在 `AB-Graphic/Tutorial`。生成的 `WebsiteTutorialContent.g.cs` 和 `Tutorial.g.props` 随配方迁移，通过构建入口更新。
2. 退出托盘中的当前交付程序，双击 `AA-Program/重新构建.bat`。脚本按 `RSM_PYTHON_EXE`、`py -3`、PATH 内 Python、WorkBuddy 内置 Python 的顺序寻找解释器。
3. 重建暂存于项目内 `AE-Temporary Space/build`（与项目同卷，保证交付文件的原子替换，且不污染项目外部目录）。校验教程资源、EXE SHA-256 和扩展文件后更新 `AA-Program`。该工作区的 `current` 目录保存本次交付的校验与版本信息。
4. 仅验证编译时，可从项目根运行下面的 PowerShell 命令。输出位于 `AE-Temporary Space\build\builds`。`-OutputRoot` 可指定绝对路径或相对于 `AC-Original Code` 的相对路径，但必须位于 `AE-Temporary Space\build` 内。

```powershell
& '.\AC-Original Code\scripts\Build.ps1'
node --test '.\AC-Original Code\scripts\Test-WebsiteExtension.cjs'
```

经配置的 Python 可对配方运行 `--prepare` 生成两个教程文件，或用 `--verify <构建输出路径>` 核对相同配方的构建结果。正常交付使用 BAT。

## 验收与恢复

- 核对 `AA-Program` 的四项结构及 `AE-Temporary Space\build\current` 的哈希。核对 EXE 版本资源的 `FileVersion`、`ProductVersion` 与 `BUILD-INFO.json` 的 `Version` 均为三段式且一致。检查扩展测试和 EXE 的 `--website-selftest`，后者在普通权限 Windows 桌面运行。用 `--selftest` 和 `--capture-selftest` 分别检查内置 OCR、后台捕获和模拟输入。记录退出码与报告。
- 变更教程时，用含图与无图步骤检查生成结果，并在应用内核对标签顺序。迁移目录时，从带空格与中文的临时副本测试首次重建和失败回退。
- 构建失败后查看最早报错。修正配方或文件占用后重新运行。已生成过备份时，可以给 `自定义内容.py` 传 `--restore` 恢复上一组生成文件，再用对应配方重建。发生文件恢复错误时，以脚本报告的暂存目录为准核对和恢复。
