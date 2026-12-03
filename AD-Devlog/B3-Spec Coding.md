# 维护规范

## 文件与版本

- `AA-Program` 保留两个交付产物和两个维护入口。修改网站逻辑时编辑扩展源码，调整教程时编辑配方与图源，再通过重建生成交付。
- 资源、脚本和文档引用使用相对于仓库或脚本位置的路径。可在任意当前目录调用重建。修改教程资源、目录或命令时，同步核对用户指南和代码索引。
- Git 跟踪源码、图片、OCR 数据、文档和两个重建文件。生成的 EXE、配套扩展、构建数据和本机工作笔记由忽略规则处理。浏览器扩展清单中的产品标识随现有实现维护。
- 应用版本以 WinForms 项目和清单为准。每次交付将验证结果写入 [项目档案](B1-Project-Files.md)。目录整理后的首次交付取指定初版的字节和校验值。

## 重建

运行程序需要 Windows x64。维护脚本另外需要 Python 3.8 或更高版本和 PowerShell，构建使用锁定的 .NET SDK `10.0.404`。首次获取 SDK 时校验下载文件并缓存到 `%LOCALAPPDATA%\RsmAutologin\BuildSdk\10.0.404`。测试浏览器扩展使用 Node.js。

1. 在 `AA-Program/自定义内容.py` 修改教程配方，把新增图片放在 `AB-Graphic/Tutorial`。生成的 `WebsiteTutorialContent.g.cs` 和 `Tutorial.g.props` 随配方迁移，通过构建入口更新。
2. 退出托盘中的当前交付程序，双击 `AA-Program/重新构建.bat`。脚本按 `RSM_PYTHON_EXE`、`AC-Original Code/artifacts/python-path.txt`、`py -3`、PATH 内 Python 的顺序寻找解释器。本机路径文件为 UTF-8 单行绝对路径。
3. 重建暂存于 `AC-Original Code/artifacts`。校验教程资源、EXE SHA-256 和扩展文件后更新 `AA-Program`。`artifacts/current` 保存本次交付的校验与版本信息。
4. 仅验证编译时，可从项目根运行下面的 PowerShell 命令。输出位于 `AC-Original Code/artifacts/builds`。可使用 `-OutputRoot 'artifacts\builds\local-check'` 指定编译输出，路径相对于 `AC-Original Code`。

```powershell
& '.\AC-Original Code\scripts\Build.ps1'
node --test '.\AC-Original Code\scripts\Test-WebsiteExtension.cjs'
```

经配置的 Python 可对配方运行 `--prepare` 生成两个教程文件，或用 `--verify <构建输出路径>` 核对相同配方的构建结果。正常交付使用 BAT。

## 验收与恢复

- 核对 `AA-Program` 的四项结构及 `artifacts/current` 的哈希。检查扩展测试和 EXE 的 `--website-selftest`，后者在普通权限 Windows 桌面运行。用 `--selftest` 和 `--capture-selftest` 分别检查内置 OCR、后台捕获和模拟输入。记录退出码与报告。
- 变更教程时，用含图与无图步骤检查生成结果，并在应用内核对标签顺序。迁移目录时，从带空格与中文的临时副本测试首次重建和失败回退。
- 构建失败后查看最早报错。修正配方或文件占用后重新运行。已生成过备份时，可以给 `自定义内容.py` 传 `--restore` 恢复上一组生成文件，再用对应配方重建。发生文件恢复错误时，以脚本报告的暂存目录为准核对和恢复。
