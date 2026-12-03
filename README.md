# 审计软件自动登录助手

Windows x64 自动登录工具，涵盖 EasyAudit、审计工具箱、新纪元以及容诚网站。桌面模块使用单文件 EXE，网站自动填写配合 Edge 或 Chrome 扩展。

当前维护初版为 **v0.5.4 暖砂棕**。在 `AA-Program` 打开 `EasLoginHelper.exe`。要使用网站自动填写，从同目录加载 `BrowserExtension`。首次启动、账号配置和浏览器设置见 [使用指南](AD-Devlog/A-UserGuide.md)。

| 目录 | 内容 |
| --- | --- |
| [AA-Program](AA-Program/) | EXE、浏览器扩展、重建入口与教程配方 |
| [AB-Graphic](AB-Graphic/) | 应用图标与网站教程图片 |
| [AC-Original Code](<AC-Original Code/>) | WinForms 和扩展源码、构建脚本与 OCR 数据 |
| [AD-Devlog](AD-Devlog/B0-Entry.md) | 使用说明、项目进度、开发经验与代码索引 |

自定义教程后，双击 `AA-Program/重新构建.bat` 生成新交付。编译命令、构建依赖和验证方式见 [维护规范](<AD-Devlog/B3-Spec Coding.md>)，版本与校验信息见 [项目档案](AD-Devlog/B1-Project-Files.md)。

源码采用 [MPL 2.0](LICENSE)。第三方模型与运行库遵循各自的许可，详见 [第三方说明](<AC-Original Code/THIRD-PARTY-NOTICES.md>)。
