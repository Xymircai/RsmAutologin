# 项目档案与进度

## 项目与交付物

审计软件自动登录助手是一个 Windows x64 应用。EasyAudit 和审计工具箱共用 EAS 账号及设置，新纪元独立维护账号。网站模式配合 Edge 或 Chrome 扩展，为容诚邮箱系统、EasyGo 和资源下载平台提供站点内自动填写。

| 位置 | 档案 |
| --- | --- |
| `AA-Program` | 单文件 EXE、配套扩展、重建入口和教程配方 |
| `AB-Graphic/Branding` 与 `AB-Graphic/Tutorial` | 应用图标与内嵌教程图片 |
| `AC-Original Code/src` | WinForms 项目与扩展源码 |
| `AC-Original Code/scripts` 与 `AC-Original Code/resources/ocr` | 构建、资源生成、扩展测试和内嵌 OCR 数据 |
| `AD-Devlog` | 用户指南、开发交接、进度和经验 |

## 初版与版本记录

| 版本 | 状态 | 功能与证据 |
| --- | --- | --- |
| v0.5.5 | Windows x64 发行 | 默认暖砂棕、配色切换、页签过渡开关及可自定义的图文教程。交付范围与校验信息见 [GitHub Release](https://github.com/Xymircai/RsmAutologin/releases/tag/v0.5.5) |
| v0.5.4 暖砂棕 | 本地维护初版 | 三个模块及页签过渡、默认暖砂棕、开机自启路径同步、网站连接登记、可编译的图文教程。初版网站与界面自检 21 项通过 |
| v0.5.4 目录整理 | 维护结构 | 源码按功能分组，图像合并为一套，文档集中维护。重建先验证临时产物，再写入交付目录 |

**初版 EXE SHA-256** `90165fdcab4a76fe487049200625df4d7dd3b93f5bd5af300655703504970404`

初版为 `win-x64` 单文件，构建 SDK 为 `10.0.404`。原构建记录显示 Git HEAD 为 `2a2117f6d938c80672c51cabb07b197ab00465a5`，工作区有未提交内容。这个提交标识记录构建时的 Git 基点。原包的校验和构建记录在 `AC-Original Code/artifacts/current`。成功重建后，此目录记录当前交付，初版哈希仍以本页为准。初版 EXE 内置构建时的说明，新布局的用户指南随下一次重建嵌入。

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
| 构建与交付校验 | .NET SDK `10.0.404` 单文件构建通过，`AA-Program/EasLoginHelper.exe` 与 `AC-Original Code/artifacts/current` 校验文件同步更新，SHA-256 一致 |
| IPG 模块与四页签自检 | `AA-Program/EasLoginHelper.exe --ipg-selftest` 退出码 0，`ipg-selftest.json` 中 8 项检查全部通过（菜单分类、经典 Explorer 动词与锁图标组合分类、增量水位过滤与 `$baksd`/取消令牌、仅文件夹配置与 `FeatureUnlocked`/`LastScannedUtc`/默认关闭静默、弹窗匹配与 WASAPI 静音校验、真实 Shell 只读探测、隐藏入口与 10 秒连点 10 次解锁/中断/超时/持久化校验、四页签/精简两项右键菜单及失败文件明细弹窗校验） |
| IPG 实机只读诊断 | `EasLoginHelper.exe --ipg-diagnose` 退出码 0，正常输出 `ipg-diagnose.json`（含 CLSID/DLL 版本、提权状态、锁图标叠加状态 `OverlayLocked`、原始菜单项及 Explorer 代理探测快照） |
| 浏览器扩展离线测试 | `node --test` 7 项通过 |
| 桌面会话相关自检说明 | 当前非交互终端会话下无法访问交互桌面 Explorer 窗口与图形捕获，真实桌面环境下可运行 `--website-selftest` 与 `--selftest` 复核 |

- EXE SHA-256 `12a3783273616ce1ad83b95084caf5b3800976a22b43904ebfa72ee161c841ae`
