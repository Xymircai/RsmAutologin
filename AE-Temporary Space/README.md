# AE-Temporary Space（临时工作空间）

本目录统一存放本项目的全部临时与中间产物，禁止将这些文件散落在项目根目录、`AC-Original Code` 或项目外部同级目录。

| 子目录 | 用途 |
| --- | --- |
| `build/` | `Build.ps1` 与 `Rebuild.ps1` 的构建输出（`builds/`）、当前交付校验记录（`current/`）、教程回退备份（`tutorial-backup/`）与重建锁文件（`rebuild.lock`） |
| `scr/` | 临时验证脚本、调试日志、预览图（如 `New-AppIcon.ps1` 输出）等一次性工作文件 |

> 本目录下除本 `README.md` 外均已被 `.gitignore` 忽略。版本稳定后可直接清空 `build/` 与 `scr/` 内的内容。
