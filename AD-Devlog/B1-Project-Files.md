# 项目档案与进度

## 项目与交付物

审计软件自动登录助手是一个 Windows x64 应用。EasyAudit 和审计工具箱共用 EAS 账号及设置，新纪元独立维护账号。网站模式配合 Edge 或 Chrome 扩展，为容诚邮箱系统、EasyGo 和资源下载平台提供站点内自动填写。

| 位置 | 档案 |
| --- | --- |
| `AA-Program` | 单文件 EXE、配套扩展、重建入口和教程配方 |
| `AB-Graphic/Branding` 与 `AB-Graphic/Tutorial` | 应用图标与内嵌教程图片 |
| `AC-Original Code/src` | WinForms 项目与扩展源码 |
| `AC-Original Code/scripts` 与 `AC-Original Code/resources/ocr` | 构建、资源生成、扩展测试和内嵌 OCR 数据 |
| `AD-Devlog` | 使用说明、开发交接、项目档案、开发经验、维护规范与代码索引 |
| `AE-Temporary Space` | 统一临时工作区（`build/` 构建暂存与校验、`scr/` 临时脚本与预览；版本稳定后可随时清空） |

## 初版与版本记录

| 版本 | 状态 | 功能与证据 |
| --- | --- | --- |
| v0.5.7 | [发行版](https://github.com/Xymircai/RsmAutologin/releases/tag/v0.5.7) | IPG 增量扫描发现加密文件后即时处理。 12 月 20 日改为三段式版本号管理并写入递增规则：`<Version>` 为唯一版本源，构建前校验版本格式与清单一致，程序显示、诊断与自检报告统一输出三段式版本。验证见本页 2026-12-20 v0.5.7 记录 |
| v0.5.6 | 本地维护 | 12 月 20 日将 IPG 快捷解密升级为边扫描边即时解密（流式分批枚举、消除只读预扫描阻塞、扫描期间插队消化后台新增文件）。最新交付校验见本页 2026-12-20 记录 |
| v0.5.6 | Windows x64 发行 | 统一主窗口交互与快捷键、表头单行与自适应列宽、修复复选框文字残影、全新问答式内置说明、修改账号显示已保存密码、修复 IPG 增量扫描与解密稳定性、规范目录结构与 `AE-Temporary Space`。交付范围与校验信息见 [GitHub Release](https://github.com/Xymircai/RsmAutologin/releases/tag/v0.5.6) |
| v0.5.5 | Windows x64 发行 | 默认暖砂棕、配色切换、页签过渡开关及可自定义的图文教程。交付范围与校验信息见 [GitHub Release](https://github.com/Xymircai/RsmAutologin/releases/tag/v0.5.5) |
| v0.5.4 暖砂棕 | 本地维护初版 | 三个模块及页签过渡、默认暖砂棕、开机自启路径同步、网站连接登记、可编译的图文教程。初版网站与界面自检 21 项通过 |
| v0.5.4 目录整理 | 维护结构 | 源码按功能分组，图像合并为一套，文档集中维护。重建先验证临时产物，再写入交付目录 |

**初版 EXE SHA-256** `90165fdcab4a76fe487049200625df4d7dd3b93f5bd5af300655703504970404`

初版为 `win-x64` 单文件，构建 SDK 为 `10.0.404`。原构建记录显示 Git HEAD 为 `2a2117f6d938c80672c51cabb07b197ab00465a5`，工作区有未提交内容。这个提交标识记录构建时的 Git 基点。原包的校验和构建记录在项目同级工作区 `_RsmAutologin-build\current`。成功重建后，此目录记录当前交付，初版哈希仍以本页为准。初版 EXE 内置构建时的说明，新布局的用户指南随下一次重建嵌入。

## 当前进度

- 桌面自动登录、后台捕获、OCR、网站后台进程和浏览器扩展均可用离线自检覆盖。真实业务系统的验收需在对应软件或浏览器环境中进行。
- 网站扩展的维护范围为 Edge 和 Chrome。移动解压加载的扩展目录后，需要从新位置加载。
- 每次交付在本页追加版本、变更、校验和实际验证结果。实现入口见 [代码索引](<B4-Code Index.md>)，排查过程见 [开发经验](B2-DevExperience.md)。

## 2026-11-25 目录迁移验证

| 验证 | 结果 |
| --- | --- |
| 初版 EXE 和扩展文件比对 | EXE 与指定包 SHA-256 一致，扩展的 5 个文件逐一一致 |
| Windows PowerShell 5.1 重建 | 在含中文及空格的临时副本中，从空交付目录成功重建。配方错误、构建失败和 EXE 占用时保全原交付 |
| 编译资源 | 核对新图片在程序集内的字节和解码结果，无图步骤没有图像条目。审阅了用户指南、图标、OCR 及许可的嵌入结果 |
| 网站和界面自检 | 初版与临时重建版的 `--website-selftest` 均通过 21 项，默认暖砂棕生效 |
| 浏览器扩展离线测试 | Node.js 测试通过 7 项 |
| OCR 与后台捕获 | 临时重建版 `--selftest` 返回 `SelfTest.Ready`，`--capture-selftest` 通过 |

## 2026-12-03 v0.5.5 发行验证

使用 .NET SDK `10.0.404` 从干净的 `b9d0b91` 提交构建 Windows x64 发行包。

| 验证 | 结果 |
| --- | --- |
| 重建与校验 | PowerShell 5.1 重建成功，教程配方生成 4 张配图，内嵌教程标记与扩展文件校验通过 |
| 浏览器扩展 | Node.js 离线测试 7 项通过 |
| 网站与界面 | `--website-selftest` 退出码 0，21 项通过 |
| OCR 与后台捕获 | `--selftest` 返回 `SelfTest.Ready`，`--capture-selftest` 退出码 0 |
| 完整发行包 | ZIP 内 8 个文件逐一比对 SHA-256，与单独打包的文件一致 |

- EXE SHA-256 `7d104091df0467365e09ce0a270eb0f194c6b0b30d80948dece4589d482a4c8e`
- ZIP SHA-256 `fb914b5ca8ce9f35bc3e406cd77d92db61ec1e46f4806f2115835e7aabb79014`

## 2026-12-04 v0.5.5 本地重建

「修改账号」窗口直接显示当前 Windows 用户凭据管理器中的已保存密码。可编辑密码后保存，留空时保留原密码。

| 验证 | 结果 |
| --- | --- |
| 重建与校验 | .NET SDK `10.0.404` 构建成功。`AA-Program` 四项结构、教程标记、扩展文件和 EXE SHA-256 校验通过 |
| 账号编辑 | 临时凭据的明文显示、保存、重新打开、留空、取消、新增账号遮蔽和凭据缺失等 9 项检查通过 |
| 网站与界面 | `--website-selftest` 退出码 0，`website-selftest.json` 中 21 项通过。浏览器扩展离线测试 7 项通过 |
| OCR 与后台捕获 | `--selftest` 退出码 0，`environment-selftest.json` 返回 `SelfTest.Ready`。`--capture-selftest` 退出码 0，`capture-selftest.json` 显示捕获成功 |

- EXE SHA-256 `d747fbc45b9a4d8b03d0e5429c20cdac78032772186f27229e6562e4b7fefb00`

## 2026-12-09 v0.5.5 新增「IPG快捷解密」模块（隐藏解锁入口、增量水位扫描、Explorer 代理与静默诊断日志）并优化界面排版

主窗口默认仅显示「EAS快捷登录」「新纪元快捷登录」「网站快捷登录」三个页签（托盘菜单与内置说明同样默认隐藏 IPG 入口）。在 10 秒内连续点击 10 次「EAS快捷登录」按钮后，会持久化解锁 `FeatureUnlocked` 并立即显示第四个页签「IPG快捷解密」与对应托盘子菜单。「IPG快捷解密」通过非提权桌面用户工作进程（`--ipg-worker`）优先在普通完整性上下文调用 IP-Guard 原生「文档加密系统 → 解密文件」（`TSafeDocContext` / `IContextMenu` + `IContextMenu2` + 全壳菜单回退 + `IpgExplorerShellProxy` 经 `explorer.exe` 进程外 COM `Verbs()`/`DoIt()` 代理回退，解决部分机器第三方进程被 IP-Guard 屏蔽右键菜单项导致「未检测到 IP-Guard」的问题），专注文件夹级批量解密：
- **隐藏解锁入口**：默认 `FeatureUnlocked = false` 时隐藏主窗口「IPG快捷解密」页签、托盘子菜单、托盘提示词中的 IPG 标识及后台监控；在 10 秒滑动窗口内连续点击 10 次「EAS快捷登录」（中途点击其他页签或超时则重置计数）即可解锁并持久化保存到 `ipg-decrypt.json`。
- **增量水位扫描**：首次添加目标文件夹时自动执行一次全量扫描与解密并持久化基准时间戳 `LastScannedUtc`；后续刷新状态、手动解密及后台自动监控仅扫描创建时间或修改时间在基准时间（含 2 秒缓冲）之后的新增/变更文件，自动跳过历史文件；勾选「包含子文件夹」开启时会自动重置基准以覆盖新增子目录。
- **可控操作、零闪现静默与诊断**：支持添加/移除文件夹、自动跳过 `$baksd`/`$LBak` 等系统目录、文件夹拖入、扫描/解密实时进度与手动「停止扫描」中断、后台自动监控、默认关闭的「静默解密（无提示弹窗）」开关（预热 IPG 进程/预存隐藏窗口以消除 330ms 钩子阻塞，创建瞬间零像素裁剪 `SetWindowRgn(0,0,0,0)` + Alpha=0 + 屏外隐藏 + 不抢焦点，匹配「解密文件完成！/解密成功」自动关闭并配合 `SPI_SETBEEP` + WASAPI 静音；含 `ipg-silent-trace.log` 毫秒级遥测日志与托盘「打开静默解密日志」）及「导出 IPG 诊断报告」。
- **经典菜单（「显示更多选项」）与 Explorer 代理适配**：兼容 Windows 11 现代菜单（`SDContext3` AppX）未出现、仅在经典菜单（「显示更多选项」，`TSafeDocContext` / `sdcontext64.dll`）中出现「解密文件」与「文档加密系统」的场景；`IpgShellDecryptor` 补齐真实父目录 PIDL、`HKCR\*` 键及 `CMF_EXPLORE` / `CMF_EXTENDEDVERBS` 探测，`IpgExplorerShellProxy` 识别资源管理器中的全部 IP-Guard 经典动词（含「申请解密」「申请外发」等）并结合 `sdfileicon64.dll` 锁图标叠加检测与 `InvokeVerbEx` 回退调用，同时提高网络盘 RPC 超时与自动重连稳定性。
- **失败/异常文件右键明细**：记录每个文件夹解密失败、待确认、无解密权限或检查异常的具体文件；目标文件夹列表行右键菜单仅保留「查看失败文件（N / 无）」与「在资源管理器中定位」两项，点击「查看失败文件」弹出明细窗口展示文件名、状态、原因说明与完整路径，支持双击/按钮在资源管理器中定位及一键复制全部路径。
- **界面排版**：优化「网站快捷登录」页面说明高度与控件间距，减少留白并提升账号列表空间利用率。

| 验证 | 结果 |
| --- | --- |
| 构建与交付校验 | .NET SDK `10.0.404` 单文件构建通过，`AA-Program/EasLoginHelper.exe` 与项目同级工作区 `current` 校验文件同步更新，SHA-256 一致 |
| IPG 模块与四页签自检 | `AA-Program/EasLoginHelper.exe --ipg-selftest` 退出码 0，`ipg-selftest.json` 中 8 项检查全部通过（菜单分类、经典 Explorer 动词与锁图标组合分类、增量水位过滤与 `$baksd`/取消令牌、仅文件夹配置与 `FeatureUnlocked`/`LastScannedUtc`/默认关闭静默、弹窗匹配与 WASAPI 静音校验、真实 Shell 只读探测、隐藏入口与 10 秒连点 10 次解锁/中断/超时/持久化校验、四页签/精简两项右键菜单及失败文件明细弹窗校验） |
| IPG 实机只读诊断 | `EasLoginHelper.exe --ipg-diagnose` 退出码 0，正常输出 `ipg-diagnose.json`（含 CLSID/DLL 版本、提权状态、锁图标叠加状态 `OverlayLocked`、原始菜单项及 Explorer 代理探测快照） |
| 浏览器扩展离线测试 | `node --test` 7 项通过 |
| 桌面会话相关自检说明 | 当前非交互终端会话下无法访问交互桌面 Explorer 窗口与图形捕获，真实桌面环境下可运行 `--website-selftest` 与 `--selftest` 复核 |

- EXE SHA-256 `12a3783273616ce1ad83b95084caf5b3800976a22b43904ebfa72ee161c841ae`

## 2026-12-10 v0.5.6 修复 IPG 解密结果误判并改进扫描状态文字

- **终态弹窗回传**：按观察序号关联每次调用的 IP-Guard 弹窗。“没有合法的文件”归为无需解密，含失败文本或 `0x40004` 等错误码的弹窗归为真实失败，不再统一显示为“文件可能被占用或权限受限”。静默模式记录并关闭已识别的终止提示；非静默模式只观察，不隐藏窗口或静音。
- **原生容器防护**：对 ZIP、XLSX、7Z 增加标准文件头辅助校验。仅在菜单显示可解密、文件头为标准格式且未检测到 IP-Guard 锁图标时归为无需解密，避免把普通压缩包送入解密流程；非标准头文件仍进入原流程。
- **延迟确认**：初次结果为“待确认”时，继续等待新弹窗并复查文件状态，最长再等待 30 秒。后台确认无需解密时清除旧的异常记录。
- **失败重试**：存在待确认或解密失败时不推进目标扫描时间；后续处理会把当前会话记录的异常文件重新加入。界面中的“基线”统一改为“上次扫描时间：”。

| 验证 | 结果 |
| --- | --- |
| 构建与交付校验 | .NET SDK `10.0.404` 单文件构建通过，`AA-Program/EasLoginHelper.exe` 版本 `0.5.6.0`，与项目同级工作区 `current` 的 SHA-256 一致 |
| IPG 模块自检 | 最终交付版 `--ipg-selftest` 退出码 0，9 项检查全部通过；新增 `IpgTerminalResultMapping` 覆盖标准文件头、非标准头、无合法文件、失败错误码、成功和进度弹窗分类 |
| 网站与界面 | 新版 `--website-selftest` 退出码 0，报告列出 24 项检查全部通过 |
| 浏览器扩展 | `node --test` 7 项通过 |
| OCR 与后台环境 | 新版 `--selftest` 返回 `SelfTest.Ready`，报告版本 `0.5.6.0` |
| IPG 实机只读诊断 | 最终交付版 `--ipg-diagnose` 退出码 0，IP-Guard 菜单与 Explorer 代理探测正常 |
| 原始文件批量验收 | 本次未直接批量改写用户原始文件；重启新版后需在桌面目标上复核。`UpDater.zip` 的 `0x40004` 将显示为真实失败，不代表该文件已被修复或成功解密 |

- EXE SHA-256 `891f757c6654dfb384381a3bac568b9a9c4b0a864a7b141b9c23628be12058dc`

## 2026-12-12 v0.5.6 界面与交互更新

保留文件版本 `0.5.6.0`。IPG 页签在版本署名右侧显示「该功能旨仅供学习参考用途」，窄窗口下移至下一行。原有连击入口与账号下的解锁记忆保持不变，连击仅用于防误触。

主窗口统一三套配色、页签图标、表格、状态栏和空列表提示。账号操作随选择变化，删除确认默认取消。新增 F1 帮助、F2 修改账号和 Ctrl + Tab 正反向切换可见页签。同步更新账号编辑、说明、网站教程和 IPG 界面。

| 验证 | 结果 |
| --- | --- |
| 构建交付 | SDK `10.0.404` 独立构建与正式 BAT 重建的 EXE 哈希一致。交付目录四项齐全，校验值与同级构建工作区 `current` 一致，扩展 5 个文件与源码逐一匹配 |
| IPG | `--ipg-selftest` 退出码 0，10 项通过。覆盖默认隐藏、连击与记忆、仅在 IPG 显示页脚、窗口缩窄和还原 |
| 网站与界面 | `--website-selftest` 退出码 0，26 项通过。新增可见页签切换与账号按钮状态检查 |
| 离线界面预览 | 使用隔离配置、示例账号和断开的站点工作进程，查看 125% 缩放与模拟 96 DPI 窗口。核对三套配色、空列表、默认账号、窄窗口、帮助和教程切换 |
| 扩展及桌面环境 | Node.js 扩展测试 7 项通过。`--selftest` 返回 `SelfTest.Ready`，`--capture-selftest` 返回 `Captured=true`，两项退出码均为 0 |

本次未登录真实业务系统，未对实际文件执行解密。旧版备份和本次自检报告分别保存在同级构建工作区的 `ui-review-20261212/original-v0.5.6` 与 `ui-review-20261212/final-tests`。

- EXE SHA-256 `cb06ad4be1aa65b840839ecf3e366eacf1988ba6bb1a8e54bf452aeb489999a5`

## 2026-12-12 v0.5.6 修复复选框文字重叠

修复自绘复选框残留版本号、页签等文字的问题。每次重绘先清除旧背景，控件大小改变时完整重画。EAS、新纪元、网站和 IPG 使用同一控件。文件版本保持 `0.5.6.0`，不改变账号、选项或解锁状态。

- 使用隔离配置，在三套配色下循环切换四个页签。修复前，120 DPI 下的 36 次模拟复用绘图缓冲区检查均有残留。修复后，120 DPI 与模拟 96 DPI 各 36 次检查均无残留。
- SDK `10.0.404` 独立构建与正式 BAT 重建哈希一致，交付目录四项齐全，扩展 5 个文件与源码一致。修复前的 EXE、预览和最终报告保存在同级构建工作区 `repaint-20261212` 下。
- 正式 EXE 四项自检均返回 0。网站与界面 27 项通过，包含新增的 `OptionBackgroundRepaint`。IPG 10 项通过，环境自检返回 `SelfTest.Ready`，后台捕获成功。Node.js 扩展测试 7 项通过。
- EXE SHA-256 `520206159e54a41c6f199b42d7a40364db0d2dfe154fcf31c2538087f9da42a6`

## 2026-12-12 v0.5.6 简化软件内的使用说明

「使用说明」改用[简明说明](A-QuickStart.txt)，按首次登录、再次使用、切换账号、更新密码、网站登录、填写失败和退出助手七个问题组织内容。问题标题加粗并跟随配色，正文可选择复制。诊断、维护命令等保留在项目的[详细指南](A-UserGuide.md)中。修改简明说明后通过正式入口重建，用户无需额外接收文本文件。

- 125% 缩放和模拟 96 DPI 下检查首屏、窄窗口换行、滚动到底部、标题格式及「许可」「自检报告」内容。文件版本保持 `0.5.6.0`。
- SDK `10.0.404` 独立构建和正式 BAT 重建的 EXE 哈希与 `current` 一致。交付目录四项齐全，扩展 5 个文件与源码一致。
- 正式 EXE 四项自检退出码均为 0。网站与界面 28 项通过，含新增的 `EmbeddedQuickStart`。IPG 10 项通过，环境自检返回 `SelfTest.Ready`，后台捕获成功。扩展离线测试 7 项通过。预览、旧版与自检报告保存于同级构建工作区 `guide-20261212`。
- EXE SHA-256 `deb7a057089fba31b5db2a6e63090225db049ee384699ca0d6f502f9086fe782`

## 2026-12-12 v0.5.6 表头单行显示与按内容调整列宽

桌面和网站账号、IPG 目标文件夹及失败文件列表共用 `GridColumnSizing`。根据表头字体、留白和当前 DPI 设置最小宽度，旧布局过窄时自动留足空间。双击表头右侧分隔线，或右键点击表头调整此列或所有列。内容过长时允许横向滚动。内置说明和详细指南均已更新。

- 在 125% 缩放下用旧布局 `[51, 258, 360]` 复现「默认」折行，调整后该列 73 像素，表头从 62 降至 38 像素。在 120 DPI 与模拟 96 DPI 均检查窄窗、切页、重新打开、超长文本和路径。另在 120 DPI 核对各表右键菜单和多行数据。示例预览与报告见同级构建目录 `grid-20261212`。
- SDK `10.0.404` 从项目独立编译，并在独立副本中通过 BAT 重建。比对 97 个源码与资源文件，副本使用项目相同的 `SourceRevisionId` 后两份 EXE 及副本 `current` 哈希一致。交付目录四项齐全，扩展 5 个文件与源码一致。
- 两份 EXE 的四项自检均返回 0。网站和界面 30 项、IPG 11 项通过，包括 `SingleLineHeaders`、`ColumnAutoFit` 与 `IpgTableHeaders`。环境自检为 `SelfTest.Ready`，后台捕获成功。扩展离线测试 7 项通过。
- 原目录的助手仍在运行，Windows 拒绝以写入方式打开旧 EXE。本次交付位于同级构建目录 `grid-release-20261212/自动登录/AA-Program`，原目录保留上次交付。退出托盘后使用原目录的 `重新构建.bat` 更新并复核。
- EXE SHA-256 `f1618f6516c337aeaa337a054f23bd1daf5f20190dde81b76fc2c0daa2529bd7`

## 2026-12-15 v0.5.6 修复 IPG 加密文件解密不稳定与增量扫描后无法解密的问题

保留文件版本 `0.5.6.0`，聚焦修复 IPG 解密链路、增量水位推进与并发控制中的多处根因：

- **消除工作进程线程与钩子泄漏**：`IpgWorker` 处理 `decrypt` 时不再分配未释放的 `IpgSilentDecryptScope(false)`，避免每解密一个文件就泄漏高优先级 STA 线程、全局 WinEvent 钩子与 40ms 轮询定时器导致 RPC 卡顿或超时；同时补全 STA 工作线程的 Win32 消息泵，并放宽工作进程冷启动超时、避免非幂等解密请求误重发。
- **打通 COM 与 Explorer 代理回退链**：修复直连 `TSafeDocContext` 抛异常、返回错误 HRESULT、仅展开根节点无子项、或 `InvokeCommand` 返回 `S_OK` 但未生效时未回退到完整 Shell / Explorer 代理的问题；扩展菜单标签归一化支持 `(&D)` / `...` 等快捷键后缀，并补充 `IContextMenu3.HandleMenuMsg2`。
- **修复 Explorer 经典动词回退与延迟确认**：将注册表内全部 IP-Guard 锁图标叠加处理器纳入动态发现；调整 `CanonicalDecryptVerbs` 顺序（优先 `"Decrypt file "` / `"Decrypt file"`）并逐项验证文件快照与弹窗后再停止，修复 `InvokeVerbEx("解密文件")` 静默无操作即提前退出的缺陷；延长无锁图标时的校验窗口，增加文件尾字节快照比对，并在 `ConfirmUnconfirmedAsync` 中支持 `ExplorerProxyReady` 解除锁图标/文件变更确认及一次 Explorer 代理兜底重试。
- **修复原生容器防护误判加密 `.xlsx`/`.zip`/`.7z`**：当 IP-Guard 菜单本身已表明文件加密（如「快速加密」置灰或「申请解密」/「查看文档属性」启用）或锁图标处理器不可用且无显式未加密信号时，不再把文件降级为未加密。
- **修复增量水位误推进与并发竞争**：通过串行门控避免手动扫描/解密与后台 `FileSystemWatcher` 并发开启双静默作用域或互相覆盖状态；后台单文件自动解密不再推进整个文件夹的 `LastScannedUtc`；存在检查失败、菜单未响应、冷却跳过或缺失文件时不再推进水位并纳入重试；放大 `FileSystemWatcher` 缓冲区（64KB）、监听 `Error` 触发增量恢复、跳过 `$baksd`/`$LBak` 备份目录、支持粘贴/移入子目录枚举以及写入占用文件延迟重试；修复映射网络盘重试过滤与冷却时间误判；弹窗抑制器清理已销毁句柄并等待关闭完成后再继续下一文件。

| 验证 | 结果 |
| --- | --- |
| 构建与交付校验 | .NET SDK `10.0.404` 独立 `Build.ps1` 与正式 `Rebuild.ps1` 重建的 EXE 哈希逐字节一致；`AA-Program` 四项结构齐全，与同级 `_RsmAutologin-build\current` 校验值一致，浏览器扩展 5 个文件与源码逐一匹配 |
| IPG 模块自检 | 正式交付版 `--ipg-selftest` 退出码 0，`ipg-selftest.json` 中 12 项检查全部通过（新增 `IpgContainerAndWatermarkGuards`，扩展 `IpgMenuClassification` 与 `IpgTerminalResultMapping`） |
| 网站与界面 | 正式交付版 `--website-selftest` 退出码 0，30 项通过；浏览器扩展离线测试 7 项通过 |
| OCR、捕获与诊断 | 正式交付版 `--selftest` 返回 `SelfTest.Ready`，`--capture-selftest` 返回 `Captured=true`，`--ipg-diagnose` 退出码 0（新增叠加图标 CLSID 与可用性诊断字段） |
| 真实 IP-Guard 实机复核 | 在本机（IP-Guard `sdcontext64.dll` `4, 87, 2224, 0`）使用正式重建版对桌面测试目录中 3 份真实加密 `.docx`（`%TSD-Hea` 头、`53248` 字节、`Overlay=Locked`）完成实测：Explorer 代理回退解密 1 份成功、`IpgDecryptMonitor` 静默批量解密其余 2 份成功（3 份均还原为 `47565` 字节明文 `PK\x03\x04`、`Overlay=NotLocked`、`State=NotEncrypted`），`ipg-silent-trace.log` 证实「正在处理」与「解密文件完成！」弹窗均在 `wasVis=False` 下被零像素拦截并静默关闭（`peak=0.000`），随后增量扫描准确跳过全部 3 份历史文件；本机交付版 `--ipg-selftest` 12/12 通过、`--ipg-diagnose` 退出码 0 |

- EXE SHA-256（无 Git 环境初建） `f7049cfefb6ab21525a07f14f12c684ef01f2ce2e84329c0554545f4ba74da49`
- EXE SHA-256（本机 `Rebuild.ps1` 正式交付，含 Git 基点 `f50f31e`） `a2ab4bd275ea6d685c78e3a214f9deefdd928d8e107b37a0c616c9625d224392`

## 2026-12-15 目录清理、临时空间统一与强制维护规范落地

按新目录治理规范完成项目根与源码树清理，并将强制目录白名单与文件归位规则写入 [AGENTS.md](../AGENTS.md) 与 [维护规范](<B3-Spec Coding.md>)：

- **冗余文件清理**：删除根目录 7 份无关 Python 安装日志（`python-install_000~006_*_JustForMe.log`，约 6.42 MB）、删除源码内残留编译目录 `AC-Original Code/src/EasLoginHelper/{bin,obj}` 及 `.vscode/`；将 `AD-Devlog/.local/workbuddy/memory/` 下 3 份独有历史记忆文件合并至 `.workbuddy/memory/` 后删除 `AD-Devlog/.local/`。
- **目录归位与临时空间统一**：保留 `AD-Devlog/` 集中维护全部 7 份正式文档；新增 `AE-Temporary Space/`（含 `build/`、`scr/` 与受跟踪 `README.md`），迁移原项目同级 `..\_RsmAutologin-build\current` 并删除旧同级构建目录；同步更新 `Build.ps1`、`自定义内容.py`、`New-AppIcon.ps1`、`.gitignore` 及全量文档链接。

| 验证 | 结果 |
| --- | --- |
| 正式重建与校验 | `Rebuild.ps1` 退出码 0，产物与校验写入 `AE-Temporary Space/build/current`；`自定义内容.py --verify` 退出码 0，EXE SHA-256 与迁移前逐字节一致；`AA-Program` 四项完整，原同级 `_RsmAutologin-build` 与 `src/EasLoginHelper/{bin,obj}` 均未再生成 |
| 内置文档与全部自检 | `--ipg-selftest` 退出码 0（12/12 通过）；`--website-selftest` 退出码 0（30/30 通过，含 `EmbeddedQuickStart=true`）；`--selftest` 退出码 0（`SelfTest.Ready`）；`--capture-selftest` 退出码 0（`Captured=true`）；`--ipg-diagnose` 退出码 0；Node.js 扩展测试 7/7 通过 |
| 目录与 Git 净度 | 根目录严格仅含白名单元文件/协作目录与 5 个顶层业务目录（`AA-Program` ～ `AE-Temporary Space`）；仓库内无旧路径残留引用；`git status --short -uall` 确认 `AE-Temporary Space/build` 与 `scr` 已被忽略、仅留受跟踪的 `AE-Temporary Space/README.md` |

- EXE SHA-256 `a2ab4bd275ea6d685c78e3a214f9deefdd928d8e107b37a0c616c9625d224392`

## 2026-12-15 v0.5.6 发行验证

使用 .NET SDK `10.0.404` 从干净的 `6121873` 提交构建 Windows x64 发行包（`SourceWorkingTreeClean: true`）。

| 验证 | 结果 |
| --- | --- |
| 重建与校验 | PowerShell 5.1 正式 `Rebuild.ps1` 构建成功，`自定义内容.py --verify` 通过，教程配方生成 4 张配图，内嵌教程标记与扩展 5 个文件校验通过 |
| 浏览器扩展 | Node.js 离线测试 7 项通过 |
| 网站与界面 | `--website-selftest` 退出码 0，30 项通过 |
| IPG 与只读诊断 | `--ipg-selftest` 退出码 0，12 项通过；`--ipg-diagnose` 退出码 0 |
| OCR 与后台捕获 | `--selftest` 返回 `SelfTest.Ready`（版本 `0.5.6.0`），`--capture-selftest` 返回 `Captured=true`，两项退出码均为 0 |
| 完整发行包 | `EasLoginHelper-v0.5.6-win-x64.zip` 内 8 个文件逐一比对 SHA-256，与单独交付文件一致 |

- EXE SHA-256 `105153c6b93d482545a0fa2d43dbee643149ff4a29235aaac8fe3ca6c22be000`
- ZIP SHA-256 `97c6168a5f2f15b284545cdb0539c8e5982a4d3c150782808599ae63ba80d602`

## 2026-12-20 v0.5.6 IPG 快捷解密支持边扫描边即时解密

保留文件版本 `0.5.6.0`，解决切入页签、刷新状态或扫描多个文件夹（含大型网络共享目录）时必须等全部路径/全部文件扫完才能解密的问题：

- **消除只读预扫描阻塞**：`IpgDecryptMonitor.RefreshStatusesAsync`（切入「IPG快捷解密」页签及点击「刷新状态」入口）改为直接执行边扫边解密流程，扫到已加密的增量文件立即解密并推进当前已完成文件夹的状态与扫描时间，无需等待后续文件夹扫描结束。
- **流式分批枚举与即时解密**：新增 `IpgFileEnumerationSession` 及桌面工作进程 `enum-start` / `enum-next` / `enum-close` 游标协议（每批最多返回 24 个增量文件或跳过 1000 个历史文件），在枚举大型目录或 SMB 共享时边取批、边检测、边即时解密，并实时展示「增量扫描并解密（已查 N，已解密 M）」进度；手动停止时立即关闭枚举游标且保全未完成文件夹的水位。
- **扫描期间插队响应后台新增文件**：在长目录流式扫描循环中复用同一操作门控与静默作用域，及时消化 `FileSystemWatcher` 捕获的新增/修改文件，避免新落盘的加密文件被慢速网络盘扫描阻塞。

| 验证 | 结果 |
| --- | --- |
| 构建与交付校验 | .NET SDK `10.0.404` 独立 `Build.ps1` 与正式 `Rebuild.ps1` 产出 EXE SHA-256 逐字节一致；`AA-Program` 四项结构与 `AE-Temporary Space/build/current` 校验一致，扩展 5 个文件与源码逐一匹配 |
| IPG 模块自检 | 正式交付版 `--ipg-selftest` 退出码 0，13 项检查全部通过（新增 `IpgStreamingScanAndDecrypt` 覆盖多级子目录流式分批、历史文件与 `$baksd` 过滤及实时进度文案） |
| 网站、扩展与环境 | `--website-selftest` 退出码 0（30/30 通过）；`--selftest` 返回 `SelfTest.Ready`；`--capture-selftest` 返回 `Captured=true`；`--ipg-diagnose` 退出码 0；Node.js 扩展离线测试 7/7 通过 |
| 目录规范复核 | 根目录严格符合白名单，未在源码树遗留 `bin`/`obj` 或临时文件 |

- EXE SHA-256 `95ed000fc8288260c408beaec767b9a70cdbbea2a9c9312d8cf959f0c45d7ee1`

## 2026-12-20 v0.5.7 三段式版本号管理

将应用版本号从四段式（如 `0.5.6.0`）统一为三段式（如 `0.5.7`），并把版本递增规则写入[维护规范](<B3-Spec Coding.md>)：

- **唯一版本源与派生**：`EasLoginHelper.csproj` 的 `<Version>` 改为 `0.5.7`；`AssemblyVersion`、`FileVersion` 由 `$(Version)` 派生，`InformationalVersion` 不附加源码修订号。`app.manifest` 同步为 `0.5.7.0`（Windows 清单格式要求四段式，取三段版本末尾补 `.0`）。
- **三段式输出**：移除 `Branding.FileVersion`，`UiTheme.Signature`、`Diagnostics`、`EnvironmentSelfTest`、`IpgWorker` 与 `IpgDecryptMonitor` 日志统一使用 `Branding.Version`（三段式）。
- **构建前校验**：`Build.ps1` 校验 `<Version>` 为三段式且次版本、修订号为 `0`–`9`，并校验 `app.manifest` 的 `assemblyIdentity version` 等于 `<Version>` 加 `.0`。
- **规则落地**：`B3-Spec Coding.md` 新增“版本号管理（三段式与递增规则）”，明确每次程序修改后修订号加 1、满 10 进 1（`0.5.9` → `0.6.0`、`0.9.9` → `1.0.0`）以及同步更新与记录要求。

| 验证 | 结果 |
| --- | --- |
| 独立构建与版本资源 | .NET SDK `10.0.404` 的 `Build.ps1` 构建通过，产物位于 `AE-Temporary Space/build/builds/EasLoginHelper-v0.5.7-win-x64`；EXE `FileVersion` 与 `ProductVersion` 均为 `0.5.7`，`BUILD-INFO.json` 的 `Version` 为 `0.5.7`，`SHA256SUMS.txt` 与实际哈希一致 |
| 教程与扩展校验 | `自定义内容.py --verify <构建输出>` 退出码 0；Node.js 扩展离线测试 7/7 通过 |
| 网站、IPG 与诊断 | `--website-selftest` 退出码 0（30/30 通过）；`--ipg-selftest` 退出码 0（13/13 通过）；`--ipg-diagnose` 退出码 0，报告 `ApplicationVersion=0.5.7` |
| OCR 与后台捕获 | `--selftest` 退出码 0，返回 `SelfTest.Ready`，报告 `ApplicationVersion=0.5.7`；`--capture-selftest` 退出码 0，返回 `Captured=true` |
| 交付目录 | 退出托盘后运行正式 `Rebuild.ps1`（与 `AA-Program/重新构建.bat` 相同入口）退出码 0，`AA-Program/EasLoginHelper.exe` 与 `AE-Temporary Space/build/current` 更新为 `0.5.7`；`自定义内容.py --verify` 通过，交付 EXE 哈希与独立构建一致；交付版五项自检退出码均为 0，报告版本 `0.5.7` |

- EXE SHA-256 `05540262613ba55c5e72639111ede43eab6f22400224e6cf26f43c193a045acc`
