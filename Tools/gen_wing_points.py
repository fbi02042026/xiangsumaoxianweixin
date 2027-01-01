# -*- coding: utf-8 -*-
"""生成翅膀绚落粒子的出生点表（2027-01-01）：
读 Assets/Resources/UI/LicenceAppearance/wing_0/1/2.png 的 alpha 轮廓，按网格采样翼面点
（覆盖整翼、含中下部），写 Assets/Resources/UI/LicenceAppearance/wing_points.txt。

格式：每款一行 `item|x,y;x,y;...`，坐标＝256 贴图像素（x 向右、y 图顶向下）。
运行时 HeroAppearanceFx.Particles 读取，并随当前扇动角换算到主角本地坐标。
贴图换了重跑：python Tools/gen_wing_points.py
"""
import os
import random

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DIR = os.path.join(ROOT, "Assets", "Resources", "UI", "LicenceAppearance")
WINGS = ["wing_0", "wing_1", "wing_2"]
STEP = 7
LIMIT = 200
ALPHA_MIN = 90


def sample(name):
    im = Image.open(os.path.join(DIR, name + ".png")).convert("RGBA")
    a = im.split()[3]
    w, h = a.size
    px = a.load()
    pts = [(x, y) for y in range(2, h, STEP) for x in range(2, w, STEP) if px[x, y] > ALPHA_MIN]
    rnd = random.Random(1234)
    if len(pts) > LIMIT:
        pts = rnd.sample(pts, LIMIT)
    pts.sort(key=lambda p: (p[1], p[0]))
    return pts


def main():
    lines = ["# 翅膀粒子出生点（Tools/gen_wing_points.py 生成，勿手改）",
             "# item|x,y;...  256 贴图像素，y 图顶向下"]
    for name in WINGS:
        pts = sample(name)
        lines.append(name + "|" + ";".join(f"{x},{y}" for x, y in pts))
        ys = [p[1] for p in pts]
        print(f"{name}: {len(pts)} pts, y {min(ys)}-{max(ys)}")
    out = os.path.join(DIR, "wing_points.txt")
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    print("written", out)


if __name__ == "__main__":
    main()
