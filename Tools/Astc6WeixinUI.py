# -*- coding: utf-8 -*-
"""把 UI 界面/背景贴图的微信小游戏平台（WeixinMiniGame）格式从 Auto/8x8 统一为 ASTC_6x6。

口径（承接 2026-12-21「停用 8x8、最低 6x6」与前一次 8x8 批处理的筛选范围）：
  - 只看 Assets/Resources/UI；
  - 排除 Icons / EquipIcons / NavCharacter / MercStand / 佣兵立绘 / VFX / PixelFx / Skills / Talent / 立绘 / portrait；
  - 最小边 >= 128 且最大边 >= 256；
  - 只改 .meta 里 WeixinMiniGame 段（textureFormat、overridden），不动 maxTextureSize；
  - 另外把该范围内已经是 ASTC_8x8 的贴图一并改回 ASTC_6x6（合规兜底）。

用法：
  python Tools/Astc6WeixinUI.py            # 预览
  python Tools/Astc6WeixinUI.py --apply    # 应用
改完需在团结编辑器刷新重导入，再走「打 AB → 转换」才生效（只影响构建，不影响源码运行）。
"""
import os
import struct
import sys

ROOT = "Assets/Resources/UI"
EXCLUDE_DIRS = (
    "/Icons/", "/EquipIcons/", "/NavCharacter/", "/MercStand/", "/佣兵立绘/",
    "/VFX/", "/PixelFx/", "/Skills/", "/Talent/", "/立绘/",
)
EXCLUDE_NAME_KEYS = ("portrait",)
MIN_SIDE = 128
MIN_LONG_SIDE = 256
FMT_ASTC_6X6 = 50
FMT_ASTC_8X8 = 51


def png_dims(path):
    try:
        with open(path, "rb") as f:
            head = f.read(24)
        if head[:8] != b"\x89PNG\r\n\x1a\n":
            return None
        return struct.unpack(">II", head[16:24])
    except OSError:
        return None


def platform_block(lines, target):
    """返回 (start, end) 行号区间（含），对应 - serializedVersion 开头的 target 平台段；找不到返回 None。"""
    start = None
    for i, line in enumerate(lines):
        s = line.strip()
        if s.startswith("- serializedVersion") or s == "platformSettings:":
            if start is not None:
                # 新段开始，前一段结束
                pass
        if s == "buildTarget: %s" % target and start is not None:
            # 向前找段首（- serializedVersion）
            j = i
            while j >= 0 and not lines[j].lstrip().startswith("- serializedVersion"):
                j -= 1
            if j < 0:
                return None
            k = i + 1
            while k < len(lines):
                ss = lines[k].strip()
                if ss.startswith("- serializedVersion") or ss == "platformSettings:" or ss.startswith("spriteSheet:") or ss.startswith("spritePackingTag:") or ss.startswith("spriteBorder:") or ss.startswith("spritePivot:"):
                    break
                k += 1
            return (j, k)
        if s.startswith("- serializedVersion"):
            start = i
    return None


def read_platform_fmt(path):
    try:
        text = open(path, encoding="utf-8", errors="ignore").read()
    except OSError:
        return None, None
    lines = text.splitlines()
    blk = platform_block(lines, "WeixinMiniGame")
    if blk is None:
        return None, None
    fmt = None
    overridden = None
    for line in lines[blk[0]:blk[1]]:
        s = line.strip()
        if s.startswith("textureFormat:"):
            try:
                fmt = int(s.split(":", 1)[1])
            except ValueError:
                pass
        elif s.startswith("overridden:"):
            try:
                overridden = int(s.split(":", 1)[1])
            except ValueError:
                pass
    return fmt, overridden


def patch_meta(path):
    text = open(path, encoding="utf-8", errors="ignore").read()
    newline = "\r\n" if "\r\n" in text else "\n"
    lines = text.splitlines(keepends=True)
    blk = platform_block(lines, "WeixinMiniGame")
    if blk is None:
        return False
    p0, p1 = blk
    changed = False
    for idx in range(p0, p1):
        line = lines[idx]
        s = line.strip()
        eol = newline if line.endswith(("\n", "\r")) else ""
        if s.startswith("textureFormat:"):
            if s != "textureFormat: %d" % FMT_ASTC_6X6:
                lines[idx] = "    textureFormat: %d%s" % (FMT_ASTC_6X6, eol)
                changed = True
        elif s.startswith("overridden:"):
            if s != "overridden: 1":
                lines[idx] = "    overridden: 1%s" % eol
                changed = True
    if not changed:
        return False
    with open(path, "w", encoding="utf-8", newline="") as f:
        f.write("".join(lines))
    return True


def collect():
    rx, wrong8 = [], []
    if not os.path.isdir(ROOT):
        print("找不到目录 " + ROOT)
        return rx, wrong8
    for dp, _, fn in os.walk(ROOT):
        for name in fn:
            if not name.lower().endswith(".png"):
                continue
            rel = "/" + os.path.relpath(os.path.join(dp, name), ROOT).replace("\\", "/")
            if name.lower().endswith(".png.meta"):
                continue
            if any(k in rel for k in EXCLUDE_DIRS):
                continue
            if any(k in name.lower() for k in EXCLUDE_NAME_KEYS):
                continue
            d = png_dims(os.path.join(dp, name))
            if not d:
                continue
            w, h = d
            meta = os.path.join(dp, name) + ".meta"
            if not os.path.isfile(meta):
                continue
            fmt, ov = read_platform_fmt(meta)
            if fmt is None:
                continue
            if fmt == FMT_ASTC_8X8:
                wrong8.append(meta)
                continue
            if fmt in (-1, 4) and min(w, h) >= MIN_SIDE and max(w, h) >= MIN_LONG_SIDE:
                # 估算 RGBA32 vs ASTC6x6 显存（按 2048 封顶）
                ww = min(w, 2048)
                hh = min(h, 2048)
                rx.append((meta, w, h, ww * hh * 4, ((ww + 5) // 6) * ((hh + 5) // 6) * 16))
    return rx, wrong8


def main():
    apply = "--apply" in sys.argv
    rx, wrong8 = collect()
    cur = sum(x[3] for x in rx)
    nxt = sum(x[4] for x in rx)
    print("待转 ASTC_6x6：%d 张（约 %.1f MB → %.1f MB，省 %.1f MB）" % (
        len(rx), cur / 1048576, nxt / 1048576, (cur - nxt) / 1048576))
    print("顺带修回 ASTC_8x8：%d 张" % len(wrong8))
    for m in wrong8:
        print("   8x8 -> 6x6:", m)
    if not apply:
        print("预览模式；加 --apply 才会写文件。")
        return 0
    done = fixed8 = 0
    for meta, *_ in rx:
        if patch_meta(meta):
            done += 1
    for meta in wrong8:
        if patch_meta(meta):
            fixed8 += 1
    print("已写入：Auto→6x6 %d 张，8x8→6x6 %d 张" % (done, fixed8))
    return 0


if __name__ == "__main__":
    sys.exit(main())
