# 项目维护入口

从 [开发接手入口](AD-Devlog/B0-Entry.md) 开始。目录、重建、验收和文档维护规则以 [维护规范（Spec）](<AD-Devlog/B3-Spec Coding.md>) 为准。

## 强制目录与文件归位规范（所有后续 Agent 修改必须遵守）

1. **根目录白名单**：项目根目录仅允许保留以下内容，严禁在根目录随意新增其他文件或目录：
   - **必要元文件**：`AGENTS.md`、`README.md`、`LICENSE`、`.gitignore`、`.gitattributes`
   - **Git / GitHub 与 Agent 记忆/协作目录**：`.git/`、`.github/`、`.workbuddy/`、`.ai-memory/`
   - **固定一级业务目录（仅此五个）**：`AA-Program/`、`AB-Graphic/`、`AC-Original Code/`、`AD-Devlog/`、`AE-Temporary Space/`
2. **严格分类归位，不得随意创建文件**：
   - 交付产物与教程重建入口 → `AA-Program/`
   - 应用图标与教程图片源 → `AB-Graphic/`
   - 源码、脚本与内嵌 OCR 资源 → `AC-Original Code/`
   - 项目正式文档、开发交接、档案、经验、规范与代码索引 → `AD-Devlog/`
   - 一切临时文件（构建输出与校验 `build/`、临时脚本/测试/调试日志/预览截图 `scr/`）→ `AE-Temporary Space/`
3. **禁止冗余残留与收尾核查**：
   - 严禁在根目录、源码树、文档目录（如 `AD-Devlog/.local`）或项目外部同级目录遗留安装包日志（如 `python-install_*.log`）、本地 `bin/`/`obj/`、备份副本（`*-副本*`、`*.bak`、`*.tmp`）或未归类的临时文件。
   - `AE-Temporary Space/` 中除 `README.md` 外均不入库，版本稳定后可安全清空 `build/` 与 `scr/`。
   - 每次修改收尾前，必须执行根目录与 `git status` 检查，确认无未归位或无关冗余文件。
