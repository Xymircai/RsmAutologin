# 审计软件自动登录助手

在 Windows 上为 EasyAudit、审计工具箱、新纪元和容诚网站填写登录信息。使用桌面软件时只需 `EasLoginHelper.exe`，网站自动填写还需安装配套的 Edge 或 Chrome 扩展。

当前版本为 **v0.5.7**，支持 Windows 10（内部版本 19041）及以上的 x64 系统。可直接前往 [GitHub 最新发行版](https://github.com/Xymircai/RsmAutologin/releases/latest) 下载。

## v0.5.7 更新

- IPG 快捷解密在增量扫描时发现加密文件就开始处理，无需等待整个文件夹扫描完成。
- 程序界面、诊断报告和构建信息统一显示三段式版本号，方便核对安装版本。

[下载 Windows x64 完整包](https://github.com/Xymircai/RsmAutologin/releases/download/v0.5.7/EasLoginHelper-v0.5.7-win-x64.zip)（含浏览器扩展）。只使用桌面功能时，可在[发行页](https://github.com/Xymircai/RsmAutologin/releases/tag/v0.5.7)单独下载 EXE。

## 第一次使用

解压下载的发行包，运行 `EasLoginHelper.exe`。如果下载的是源代码，请先按下方的[重建步骤](#从源码重建)生成程序。

| 要登录的软件或网站 | 怎么设置 |
| --- | --- |
| EasyAudit、审计工具箱 | 点「EAS快捷登录」→「新增账号」，保存后照常打开软件。两款软件共用默认账号。 |
| 新纪元 | 点「新纪元快捷登录」，新增账号，或点「从 EAS 复制账号」。复制后两边的账号可以分别修改。 |
| 容诚邮箱、EasyGo、资源下载平台 | 在「网站快捷登录」中选择网站并添加账号。首次使用时按「网站登录教程」加载同目录的 `BrowserExtension` 文件夹，以后从助手点「打开网站」。资源下载平台的四位验证码需要手动输入。 |

点窗口右上角的「×」后，助手会继续在后台运行。双击电脑右下角的助手图标可以重新打开窗口，右键点击图标并选「退出助手」可彻底关闭。

## 常用操作

| 想做什么 | 操作方法 |
| --- | --- |
| 更换默认账号 | 选中账号，点「设为默认」。双击账号可以修改信息，桌面软件的账号表也支持按 `F2` 修改。 |
| 临时换一次账号 | 先打开审计软件的登录窗口，再回到助手选中账号，点「立即填充」。 |
| 调整列宽 | 表头保持单行显示。双击表头右侧的分隔线，按内容调整这一列。也可右键点击任意表头，选「自动调整所有列宽度」。 |
| 切换页签和配色 | 按 `Ctrl + Tab` 切换到下一页，按 `Ctrl + Shift + Tab` 返回上一页。在「外观」中可选暖砂棕、经典蓝或青竹绿，也可关闭页签过渡动画。 |
| 查看帮助 | 按 `F1` 打开[简明使用说明](AD-Devlog/A-QuickStart.txt)。更多设置与排查步骤见[详细指南](AD-Devlog/A-UserGuide.md)。 |

## 从源码重建

1. 在 Windows x64 上准备 Python 3.8 或更高版本和 PowerShell。首次构建会下载并校验项目指定的 .NET SDK。
2. 如果助手正在运行，先从右下角托盘退出，再双击 `AA-Program/重新构建.bat`。
3. 构建完成后，在 `AA-Program` 中运行 `EasLoginHelper.exe`。同目录的 `BrowserExtension` 可用于网站自动填写。构建暂存与校验记录统一写入 `AE-Temporary Space/build`，版本稳定后可随时清空。

网站教程的图片和文字可通过本地配方调整。构建命令与验证步骤见[维护规范](<AD-Devlog/B3-Spec Coding.md>)，历次构建记录见[项目档案](AD-Devlog/B1-Project-Files.md)。

## 项目目录

| 目录 | 内容 |
| --- | --- |
| [AA-Program](AA-Program/) | 重建入口与教程配方，构建后生成 EXE 和浏览器扩展 |
| [AB-Graphic](AB-Graphic/) | 应用图标与网站教程图片 |
| [AC-Original Code](<AC-Original Code/>) | WinForms 和扩展源码、构建脚本与 OCR 数据 |
| [AD-Devlog](AD-Devlog/B0-Entry.md) | 详细使用说明、开发交接、项目档案、开发经验、维护规范与代码索引 |
| [AE-Temporary Space](<AE-Temporary Space/README.md>) | 统一临时工作区，存放 `build/` 构建暂存与 `scr/` 临时脚本/预览文件（版本稳定后可随时清空） |

源码采用 [MPL 2.0](LICENSE)。第三方模型与运行库遵循各自的许可，详见 [第三方说明](<AC-Original Code/THIRD-PARTY-NOTICES.md>)。
