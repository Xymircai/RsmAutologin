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
