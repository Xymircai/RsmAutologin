# 代码索引

WinForms 源码位于 [EasLoginHelper](<../AC-Original Code/src/EasLoginHelper/>)。下表中的 WinForms 路径相对于该目录。进程入口为 `Program.cs`，交互界面从 `Infrastructure/TrayContext.cs` 打开。

| 功能或入口 | 实现 | 相关资源与自检 |
| --- | --- | --- |
| 主窗口切换、布局记忆、外观、图标与页脚 | `UI/AccountForms.cs`、`UI/AccountsForm.Layout.cs`、`UI/UiAppearance.cs`、`UI/ResponsiveLayout.cs`、`UI/UiTheme.cs`、`UI/UiSymbols.cs` | `SelfTests/WebsiteSelfTest.cs` 覆盖复选框背景重绘、可见页签循环、账号操作状态、默认暖砂棕和偏好恢复。`SelfTests/IpgSelfTest.cs` 覆盖 IPG 专属页脚和宽窄窗口切换 |
| 表头单行显示、双击分隔线和右键调整列宽 | `UI/GridColumnSizing.cs`，在桌面账号、网站账号、目标文件夹和失败文件列表创建完列后调用 `Attach` | `SelfTests/GridSelfTest.cs` 共用表头检查，网站与 IPG 自检覆盖旧列宽、页面切换、长文本和窗口内的表格 |
| 桌面账号编辑、默认账号、复制账号 | `UI/AccountForms.cs`、`Accounts/SettingsStore.cs`、`Accounts/CredentialVault.cs`、`Accounts/Models.cs` | 账号元数据和 Windows 凭据分别存储 |
| EAS 与审计工具箱自动登录 | `DesktopLogin/LoginMonitor.cs`、`DesktopLogin/LoginLocator.cs`、`DesktopLogin/EasLoginTransaction.cs`、`DesktopLogin/BoundLoginWriter.cs` | `Program.cs` 的桌面一次性命令与 `SelfTests/EnvironmentSelfTest.cs` |
| 新纪元自动登录 | `DesktopLogin/NewEraMonitor.cs`、`DesktopLogin/NewEraAutomation.cs`、`DesktopLogin/NewEraOneShot.cs` | 托盘的新纪元菜单及对应 `--module new-era` 命令 |
| EAS 验证码、窗口捕获、校准 | `DesktopLogin/CaptchaRecognizer.cs`、`DesktopLogin/WindowCaptureSource.cs`、`UI/CalibrationForm.cs` | [OCR 资源](<../AC-Original Code/resources/ocr/>)、`SelfTests/CaptureSelfTest.cs`、`SelfTests/EnvironmentSelfTest.cs` |
| 网站页签、站点切换、保存账号、打开网站 | `Website/WebsitePanel.cs`、`Website/WebsiteSelector.cs`、`Website/WebsiteSettingsStore.cs`、`Website/WebsiteWorkerClient.cs`、`Website/WebsiteWorker.cs` | `SelfTests/WebsiteSelfTest.cs` 的后台连接和站点账号检查 |
| 扩展填写、提交和状态反馈 | `Website/WebsiteBrowserBridge.cs`、`Website/WebsiteLaunchTickets.cs` 与 [扩展源码](<../AC-Original Code/src/BrowserExtension/>) | [扩展离线测试](<../AC-Original Code/scripts/Test-WebsiteExtension.cjs>) |
| 网站登录教程 | `Website/WebsiteTutorialForm.cs`、`Website/WebsiteTutorialContent.g.cs`、`Website/Tutorial.g.props` | [配方](../AA-Program/自定义内容.py)、[教程图片](../AB-Graphic/Tutorial/) |
| IPG 快捷解密、隐藏解锁入口、路径监控与 Shell 解密调用 | `UI/AccountForms.cs`（10 秒连点 10 次「EAS快捷登录」解锁 `FeatureUnlocked`）、`IpgDecrypt/IpgDecryptPanel.cs`、`IpgDecrypt/IpgDecryptMonitor.cs`、`IpgDecrypt/IpgShellDecryptor.cs`、`IpgDecrypt/IpgExplorerShellProxy.cs`、`IpgDecrypt/IpgWorker.cs`、`IpgDecrypt/IpgSilentDecryptScope.cs`、`IpgDecrypt/IpgSilentTrace.cs`、`IpgDecrypt/IpgDecryptSettingsStore.cs`、`IpgDecrypt/IpgDecryptModels.cs` | `SelfTests/WebsiteSelfTest.cs`、`SelfTests/IpgSelfTest.cs` 覆盖隐藏解锁手势、页签切换、菜单状态分类、原生容器文件头、终态弹窗及错误码结果映射、静默弹窗、增量水位、目录取消与配置持久化；`--ipg-diagnose` 与 `ipg-silent-trace.log` 用于实机诊断 |
| 托盘、任务计划自启、诊断和内嵌说明 | `Infrastructure/TrayContext.cs`、`Infrastructure/StartupTask.cs`、`Infrastructure/Diagnostics.cs`、`Infrastructure/RuntimeStatus.cs`、`Infrastructure/EmbeddedAssets.cs`、`UI/InformationForm.cs` | [内嵌简明说明](A-QuickStart.txt)、[详细指南](A-UserGuide.md)、[应用图标](../AB-Graphic/Branding/) |
| 构建与资源生成 | [Build.ps1](<../AC-Original Code/scripts/Build.ps1>)、[Rebuild.ps1](<../AC-Original Code/scripts/Rebuild.ps1>)、`EasLoginHelper.csproj`、`Infrastructure/Branding.cs` | [维护规范](<B3-Spec Coding.md>)（版本号三段式与递增规则、构建暂存与校验位于 `AE-Temporary Space/build`） |
