# -*- coding: utf-8 -*-
# SPDX-License-Identifier: MPL-2.0
"""编辑配方后双击同目录的「重新构建.bat」，生成并验证内嵌教程。"""

# =============================================================================
#  配 方 区 ：只改下面这一块，保存后双击「重新构建.bat」即可
# =============================================================================

配方 = {
    # ---- 窗口与界面文字 ----
    "窗口标题栏":   "网站登录教程",
    "蓝色主标题":   "网站登录教程",
    "上一步按钮":   "上一步",
    "下一步按钮":   "下一步",
    "关闭按钮":     "关闭",

    # 计数格式：{0} = 当前步序号（从 1 开始），{1} = 总步数。只允许 {0} / {1}
    "计数格式":     "第 {0} / {1} 步",

    # 配置了图片但内嵌资源加载失败时追加到正文后的提示（无图步骤不会触发）
    "图片缺失提示": "内置教程图片缺失，请重新下载完整 EXE。",

    # ---- 步骤：增删字典即可改数量，顺序即显示顺序 ----
    #   标题 / 正文：任意中文，可含换行、引号、反斜杠，脚本自动做 C# 字面量转义
    #   图片：相对 AB-Graphic/Tutorial 的路径，可用正斜杠或反斜杠。None 或 "" 表示无图。
    #   缩放：Normal / StretchImage / CenterImage / Zoom
    #         （AutoSize 与 Dock=Fill 冲突会导致图片区域随图变化、布局跳动，已禁用）
    "步骤": [
        {
            "标题": "① 准备扩展文件夹",
            "正文": "将发行包里的 BrowserExtension 文件夹放在可以找得到的位置，例如桌面就可以，后续会用到该文件夹",
            "图片": "step1.jpg",
            "缩放": "Zoom",
        },
        {
            "标题": "② 加载解压缩的扩展",
            "正文": "在自己的浏览器中打开扩展页面或者直接在Edge地址栏输入 edge://extensions/，Chrome 输入 chrome://extensions/。开启「开发人员模式」，点击「加载解压缩的扩展」。",
            "图片": "step2.png",
            "缩放": "Zoom",
        },
        {
            "标题": "③ 选择扩展文件夹",
            "正文": "在弹出的选择文件夹窗口中，直接选中第 ① 步准备好的 BrowserExtension 文件夹，然后点击「选择文件夹」。",
            "图片": "step3.png",
            "缩放": "Zoom",
        },
        {
            "标题": "④ 确认扩展已添加",
            "正文": "随后就可以在浏览器的扩展列表中看到「容诚网站登录助手」，且开关处于开启状态，表示扩展已正常添加。回到助手点击「打开网站」即可自动填写；与浏览器的连接登记由助手自动完成，无需其他设置。",
            "图片": "step4.png",
            "缩放": "Zoom",
        },

        # ---- 无图步骤示例：取消注释即新增第 5 步，tab / 计数 / 资源自动跟着变 ----
        # {
        #     "标题": "⑤ 常见问题",
        #     "正文": "若扩展列表里没有出现助手，请确认选中的是 BrowserExtension 文件夹本身，而不是它上面的目录。",
        #     "图片": None,
        #     "缩放": "Zoom",
        # },
        # ---- 子目录 + 中文文件名 + 另一缩放方式示例 ----
        # {
        #     "标题": "⑥ 备用截图",
        #     "正文": "不同浏览器界面略有差异。",
        #     "图片": "edge/加载扩展.png",
        #     "缩放": "CenterImage",
        # },
    ],
}

# 允许的 GDI+ 图片扩展名（System.Drawing.Image.FromStream 在 Windows 可解码；webp 不支持）
允许的扩展名 = {".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".ico"}
允许的缩放   = {"Normal", "StretchImage", "CenterImage", "Zoom"}

# =============================================================================
#  应 用 逻 辑 区 （一般无需修改）
# =============================================================================

import argparse
import hashlib
import html
import json
import msvcrt
import os
import re
import shutil
import subprocess
import sys
import tempfile
from contextlib import contextmanager
from pathlib import Path

DELIVERY = Path(__file__).resolve().parent
ROOT = DELIVERY.parent
CODE = ROOT / "AC-Original Code"
TUTORIAL = ROOT / "AB-Graphic" / "Tutorial"
WEBSITE = CODE / "src" / "EasLoginHelper" / "Website"
EXTENSION_SOURCE = CODE / "src" / "BrowserExtension"
BUILD = CODE / "scripts" / "Build.ps1"
ARTIFACTS = ROOT / "AE-Temporary Space" / "build"
CURRENT = ARTIFACTS / "current"
BACKUP = ARTIFACTS / "tutorial-backup"
GEN_CS = WEBSITE / "WebsiteTutorialContent.g.cs"
GEN_PROPS = WEBSITE / "Tutorial.g.props"
GENERATED = (GEN_CS, GEN_PROPS)
EXE = "EasLoginHelper.exe"
EXTENSION = "BrowserExtension"
CHECKSUM = "SHA256SUMS.txt"
BUILD_INFO = "BUILD-INFO.json"

for _stream in (sys.stdout, sys.stderr):
    try:
        _stream.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass


def fail(msg):
    print("[错误] " + msg, file=sys.stderr)
    sys.exit(1)


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(4 * 1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def cs_string(s):
    """把任意 Python 字符串转成安全的 C# 普通字符串字面量（含两端引号）。"""
    s = s.replace("\r\n", "\n").replace("\r", "\n")
    out = []
    for ch in s:
        o = ord(ch)
        if ch == "\\":
            out.append("\\\\")
        elif ch == '"':
            out.append('\\"')
        elif ch == "\n":
            out.append("\\n")
        elif ch == "\t":
            out.append("\\t")
        elif o < 0x20 or o in (0x2028, 0x2029):
            out.append("\\u%04X" % o)
        else:
            out.append(ch)          # 中文、全角标点、{ } 原样保留
    return '"' + "".join(out) + '"'


def xml_attr(s):
    return html.escape(s, quote=True)


def check_text(label, s):
    if not isinstance(s, str):
        fail("%s 必须是字符串。" % label)
    if "\x00" in s:
        fail("%s 含 NUL 字符，会破坏 C# 源文件。" % label)
    try:
        s.encode("utf-8")
    except UnicodeEncodeError:
        fail("%s 含非法 Unicode 代理项。" % label)


def magic_ok(head):
    return (head.startswith(b"\x89PNG\r\n\x1a\n") or head.startswith(b"\xff\xd8\xff")
            or head.startswith(b"BM") or head[:4] == b"GIF8"
            or head[:4] in (b"II*\x00", b"MM\x00*")
            or head[:4] == b"\x00\x00\x01\x00")


def validate(cfg):
    for key in ("窗口标题栏", "蓝色主标题", "上一步按钮", "下一步按钮",
                "关闭按钮", "计数格式", "图片缺失提示", "步骤"):
        if key not in cfg:
            fail("配方缺少字段：%s" % key)

    steps = cfg["步骤"]
    if not isinstance(steps, list) or len(steps) < 1:
        fail("步骤列表至少需要 1 步。")

    fmt = cfg["计数格式"]
    check_text("计数格式", fmt)
    rest = fmt.replace("{0}", "").replace("{1}", "")
    if "{" in rest or "}" in rest:
        fail("计数格式只能含 {0} / {1}，不得出现孤立花括号或 {{ 转义：%r" % fmt)
    if "{0}" not in fmt or "{1}" not in fmt:
        fail("计数格式必须同时包含 {0} 与 {1}：%r" % fmt)

    for key in ("窗口标题栏", "蓝色主标题", "上一步按钮", "下一步按钮",
                "关闭按钮", "图片缺失提示"):
        check_text(key, cfg[key])

    base = TUTORIAL.resolve()
    forbidden = ";%$*?<>|\"'"
    for i, st in enumerate(steps, 1):
        if not isinstance(st, dict):
            fail("第 %d 步必须是字典。" % i)
        for key in ("标题", "正文", "图片", "缩放"):
            if key not in st:
                fail("第 %d 步缺少字段：%s" % (i, key))
        check_text("第 %d 步标题" % i, st["标题"])
        check_text("第 %d 步正文" % i, st["正文"])
        if not st["标题"].strip() or not st["正文"].strip():
            fail("第 %d 步标题/正文不能为空。" % i)
        if st["缩放"] not in 允许的缩放:
            fail("第 %d 步缩放 %r 非法。可选：%s；AutoSize 与 Dock=Fill 冲突会导致布局跳动，已禁用。"
                 % (i, st["缩放"], "/".join(sorted(允许的缩放))))

        pic = st["图片"]
        if pic is None or pic == "":
            st["_resolved"] = None
            continue
        if not isinstance(pic, str):
            fail("第 %d 步图片必须是路径字符串或 None。" % i)
        check_text("第 %d 步图片路径" % i, pic)
        if os.path.isabs(pic) or re.match(r"^[A-Za-z]:", pic):
            fail("第 %d 步图片请使用相对于 AB-Graphic/Tutorial 的路径：%s" % (i, pic))
        if any(c in pic for c in forbidden):
            fail("第 %d 步图片路径含 MSBuild/命令行元字符，请改名：%s" % (i, pic))
        p = (TUTORIAL / pic).resolve()
        try:
            p.relative_to(base)
        except ValueError:
            fail("第 %d 步图片路径越出 AB-Graphic/Tutorial：%s" % (i, pic))
        if not p.is_file():
            fail("第 %d 步图片不存在：%s\n请放入 AB-Graphic/Tutorial，或把该步 \"图片\" 设为 None。" % (i, p))
        if p.suffix.lower() not in 允许的扩展名:
            fail("第 %d 步图片扩展名不受 GDI+ 支持：%s（允许 %s）"
                 % (i, p.suffix, "/".join(sorted(允许的扩展名))))
        try:
            with open(p, "rb") as f:
                head = f.read(12)
        except OSError as e:
            fail("第 %d 步图片不可读：%s（%s）" % (i, p, e))
        if not magic_ok(head):
            fail("第 %d 步文件头不像受支持的图片（可能被改了扩展名）：%s" % (i, p))
        st["_resolved"] = p


def render_cs(cfg, tag):
    lines = [
        "// <auto-generated>由 自定义内容.py 生成，请勿手工修改。</auto-generated>",
        "// BUILD_TAG=" + tag,
        "#nullable enable",
        "namespace EasLoginHelper;",
        "",
        "internal sealed record TutorialStep(string Title, string Text, string? Resource, System.Windows.Forms.PictureBoxSizeMode SizeMode);",
        "",
        "internal static class TutorialContent",
        "{",
    ]
    pairs = [
        ("BuildTag", tag),
        ("WindowTitle", cfg["窗口标题栏"]),
        ("MainTitle", cfg["蓝色主标题"]),
        ("PreviousText", cfg["上一步按钮"]),
        ("NextText", cfg["下一步按钮"]),
        ("CloseText", cfg["关闭按钮"]),
        ("CounterFormat", cfg["计数格式"]),
        ("ImageMissingText", cfg["图片缺失提示"]),
    ]
    for name, value in pairs:
        lines.append("    public const string %s = %s;" % (name, cs_string(value)))
    lines += ["    public static readonly TutorialStep[] Steps =", "    ["]
    for i, st in enumerate(cfg["步骤"], 1):
        res = "null" if st["_resolved"] is None else cs_string("EasLoginHelper.Tutorial.Step%d" % i)
        lines.append("        new TutorialStep(%s, %s, %s, System.Windows.Forms.PictureBoxSizeMode.%s),"
                     % (cs_string(st["标题"]), cs_string(st["正文"]), res, st["缩放"]))
    lines += ["    ];", "}", ""]
    return "\n".join(lines)


def render_props(cfg):
    lines = [
        '<?xml version="1.0" encoding="utf-8"?>',
        "<Project>",
        "  <!-- 由 自定义内容.py 生成；图片路径来自 AB-Graphic/Tutorial。 -->",
        "  <ItemGroup>",
    ]
    base = TUTORIAL.resolve()
    for i, st in enumerate(cfg["步骤"], 1):
        if st["_resolved"] is None:
            continue
        rel = st["_resolved"].relative_to(base).as_posix()
        inc = "$(RsmGraphicsRoot)/Tutorial/" + rel
        lines.append('    <EmbeddedResource Include="%s" LogicalName="EasLoginHelper.Tutorial.Step%d" />'
                     % (xml_attr(inc), i))
    lines += ["  </ItemGroup>", "</Project>", ""]
    return "\n".join(lines)


def render_tutorial():
    validate(配方)
    props = render_props(配方).encode("utf-8")
    digest = hashlib.sha256(render_cs(配方, "").encode("utf-8") + props)
    resources = []
    for index, step in enumerate(配方["步骤"], 1):
        if step["_resolved"] is not None:
            digest.update(bytes.fromhex(sha256(step["_resolved"])))
            resources.append("EasLoginHelper.Tutorial.Step%d" % index)
    tag = "EASLOGIN_TUTORIAL_" + digest.hexdigest()[:12].upper()
    return {GEN_CS: render_cs(配方, tag).encode("utf-8"), GEN_PROPS: props}, [tag, *resources]


class RecoveryError(RuntimeError):
    """保留暂存目录供手工恢复。"""


@contextmanager
def build_lock():
    ARTIFACTS.mkdir(parents=True, exist_ok=True)
    with (ARTIFACTS / "rebuild.lock").open("a+b") as handle:
        handle.seek(0)
        try:
            msvcrt.locking(handle.fileno(), msvcrt.LK_NBLCK, 1)
        except OSError:
            fail("另一个重建任务正在运行。")
        yield


@contextmanager
def staging():
    work = Path(tempfile.mkdtemp(prefix="rebuild-", dir=ARTIFACTS)).resolve()
    if work.parent != ARTIFACTS.resolve() or not work.name.startswith("rebuild-"):
        raise RuntimeError("暂存目录不在预期的构建目录内。")
    preserve = False
    try:
        yield work
    except RecoveryError:
        preserve = True
        print("恢复所需的文件保存在 %s" % work, file=sys.stderr)
        raise
    finally:
        if not preserve:
            try:
                shutil.rmtree(work)
            except OSError as error:
                print("暂存目录未清理：%s（%s）" % (work, error), file=sys.stderr)


def replace_items(items, previous):
    """打包好的文件先进入暂存目录，再成组替换并在失败时倒序恢复。"""
    allowed_roots = (ROOT.resolve(), ARTIFACTS.resolve())
    for incoming, target in items:
        for path in (incoming, target):
            resolved = path.resolve()
            if not any(resolved == root or root in resolved.parents for root in allowed_roots):
                raise ValueError("替换路径越出项目或构建工作区：%s" % resolved)
    previous.mkdir()
    undo = []

    def move(source, destination):
        source.rename(destination)
        undo.append((destination, source))

    try:
        for incoming, target in items:
            if target.exists():
                move(target, previous / target.name)
            move(incoming, target)
    except BaseException:
        errors = []
        for source, destination in reversed(undo):
            try:
                source.rename(destination)
            except OSError as error:
                errors.append(str(error))
        if errors:
            raise RecoveryError("无法完整回退文件替换：" + "；".join(errors))
        raise


def install_tutorial(files, work, previous):
    existing = {path: path.read_bytes() for path in files}
    if existing == files:
        return False
    generated = work / "generated"
    generated.mkdir()
    for path, data in files.items():
        (generated / path.name).write_bytes(data)
    replace_items([(generated / path.name, path) for path in files], previous)
    return True


def restore_tutorial(backup, work):
    try:
        files = {path: (backup / path.name).read_bytes() for path in GENERATED}
        work.mkdir()
        install_tutorial(files, work, work / "displaced")
    except (OSError, ValueError) as error:
        raise RecoveryError("恢复教程生成文件失败：" + str(error)) from error


def check_markers(path, names):
    pending = {name: (name.encode("utf-8"), name.encode("utf-16-le")) for name in names}
    overlap = max(len(wide) for _, wide in pending.values()) - 1
    tail = b""
    with path.open("rb") as bundle:
        for chunk in iter(lambda: bundle.read(4 * 1024 * 1024), b""):
            data = tail + chunk
            pending = {name: patterns for name, patterns in pending.items()
                       if not any(pattern in data for pattern in patterns)}
            if not pending:
                return
            tail = data[-overlap:]
    raise RuntimeError("EXE 缺少内嵌教程标记：" + "、".join(pending))


def verify(output, markers):
    metadata = CURRENT if output == DELIVERY else output
    executable = output / EXE
    checksum = sha256(executable)
    expected_sum = (metadata / CHECKSUM).read_text("utf-8").strip()
    info = json.loads((metadata / BUILD_INFO).read_text("utf-8"))
    if expected_sum != "%s  %s" % (checksum, EXE) or info.get("ExeSHA256") != checksum:
        raise RuntimeError("EXE 的 SHA-256 与构建记录不一致。")
    source_files = {path.name: sha256(path) for path in EXTENSION_SOURCE.iterdir() if path.is_file()}
    extension_files = {path.name: sha256(path) if path.is_file() else None for path in (output / EXTENSION).iterdir()}
    if not source_files or source_files != extension_files:
        raise RuntimeError("BrowserExtension 的文件或内容与扩展源码不一致。")
    check_markers(executable, markers)
    return checksum


def build_and_promote(work, markers, previous):
    output = work / "publish"
    subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(BUILD),
                    "-OutputRoot", str(output)], check=True, cwd=CODE)
    checksum = verify(output, markers)
    metadata = work / CURRENT.name
    metadata.mkdir()
    for name in (CHECKSUM, BUILD_INFO):
        (output / name).rename(metadata / name)
    items = [(output / EXTENSION, DELIVERY / EXTENSION), (output / EXE, DELIVERY / EXE), (metadata, CURRENT)]
    if previous is not None:
        items.append((previous, BACKUP))
    replace_items(items, work / "previous-release")
    return checksum


def prepare(files, markers, publish):
    if publish and (DELIVERY / EXE).exists():
        try:
            with (DELIVERY / EXE).open("r+b"):
                pass
        except PermissionError:
            fail("EXE 正被占用或无法写入。请从托盘退出助手后重试。")
    with staging() as work:
        previous = work / BACKUP.name
        changed = install_tutorial(files, work, previous)
        try:
            if publish:
                checksum = build_and_promote(work, markers, previous if changed else None)
            elif changed:
                replace_items([(previous, BACKUP)], work / "previous-backup")
        except BaseException:
            if changed:
                restore_tutorial(previous, work / "restore")
            raise
    print("教程已生成，含 %d 张配图。" % (len(markers) - 1))
    if publish:
        print("交付已更新：%s" % (DELIVERY / EXE))
        print("SHA-256：%s" % checksum)


def main():
    parser = argparse.ArgumentParser(description="验证教程配方并重建自动登录助手。")
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--rebuild", action="store_true", help="生成、编译、验证并更新交付目录")
    mode.add_argument("--prepare", action="store_true", help="只生成教程源码和资源引用")
    mode.add_argument("--verify", type=Path, nargs="?", const=DELIVERY, help="校验指定构建目录，默认校验 AA-Program")
    mode.add_argument("--restore", action="store_true", help="恢复上次生成前的教程文件")
    args = parser.parse_args()
    try:
        with build_lock():
            if args.restore:
                if not BACKUP.is_dir():
                    fail("未找到上一版教程生成文件。")
                with staging() as work:
                    restore_tutorial(BACKUP, work / "restore")
                print("教程生成文件已恢复。")
                return
            files, markers = render_tutorial()
            if args.verify is not None:
                print("校验通过，SHA-256：%s" % verify(args.verify.resolve(), markers))
            else:
                prepare(files, markers, args.rebuild)
    except (OSError, ValueError, RuntimeError, subprocess.CalledProcessError) as error:
        fail(str(error))


if __name__ == "__main__":
    main()
