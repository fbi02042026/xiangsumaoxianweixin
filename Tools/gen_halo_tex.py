# -*- coding: utf-8 -*-
"""生成佛光轮的分层贴图（2027-01-01 主人：光环要大点、闪着辉光、像如来后面那种；23:00「一道一道地转」）：
  halo_glow.png  256×256 辉光盘（法轮环带亮峰 + 中心亮核 + 外溢柔晕 + 8 道宽柔光楔）
  halo_ray.png   32×128   单道细光束（底宽尖细的旧版形、整体压淡 0.72），
                          14 根各自缩放长度/亮度 → 运行时整组慢转 + 追光一道一道亮起 + 加色辉光两层
法轮本体复用 halo_1.png（双圈符文 + 四菱形）。
"""
import math, os
from PIL import Image

SIZE = 256
SS = 3                      # 超采样
OUT = "E:/xiangsumaoxian—weixin/Assets/Resources/UI/LicenceAppearance"


# ── halo_glow：辉光盘 ──
def build_glow():
    W = SIZE * SS
    CX = CY = W / 2.0
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    px = img.load()
    streaks = [2 * math.pi * i / 8 + 0.35 for i in range(8)]
    for y in range(W):
        for x in range(W):
            dx = (x - CX + 0.5) / SS
            dy = (y - CY + 0.5) / SS
            r = math.hypot(dx, dy)
            if r >= 128:
                continue
            band = math.exp(-((r - 84.0) / 20.0) ** 2)                # 法轮环带辉光主峰
            core = math.exp(-(r / 24.0) ** 2)                         # 中心亮核
            wide = math.exp(-(r / 88.0) ** 2)                         # 大范围外溢柔晕
            ang = math.atan2(dy, dx)
            streak = 0.0
            for sa in streaks:
                d = abs((ang - sa + math.pi) % (2 * math.pi) - math.pi)
                streak = max(streak, math.exp(-(d / 0.26) ** 2))      # ±15° 宽柔光楔
            streak *= min(1.0, r / 60.0) * math.exp(-(r / 118.0) ** 2)
            a = 0.54 * band + 0.42 * core + 0.36 * wide + 0.26 * streak
            a = min(0.96, a)
            # 外缘长长渐隐（80 → 127 平方淡到 0）：辉光向外散逸，不留圆盘硬边
            u = max(0.0, min(1.0, (127.5 - r) / 48.0))
            a *= u ** 1.6
            if a <= 0.004:
                continue
            k = min(1.0, r / 118.0)
            px[x, y] = (255, int((0.98 - 0.20 * k) * 255), int((0.88 - 0.46 * k) * 255), int(a * 255))
    return img.resize((SIZE, SIZE), Image.LANCZOS)


# ── halo_ray：单道细光束（底在图片下沿中点 → Sprite 用底中 pivot，绕根部旋出）──
# 2027-01-01 主人「太显眼了 淡化一些 就以前能细的一道一道的加上辉光试试」：
#   回到旧版 32×128 细长尖束（底宽尖细），但整体 alpha 压淡（峰值 1.0 → ≈0.7、亮芯减少），
#   发光交给运行时每道两层的加色辉光（Glow/Haze）。
def build_ray():
    W, H = 32, 128
    w, h = W * SS, H * SS
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    px = img.load()
    for y in range(h):
        v = 1.0 - (y + 0.5) / h          # 0 = 底（根部）→ 1 = 尖（顶端）
        if v >= 0.999:
            continue
        for x in range(w):
            u = ((x + 0.5) / w - 0.5) * 2.0       # -1..1
            hw = 0.95 * (1.0 - v) ** 0.80          # 半宽比例：底宽尖细
            if hw <= 1e-4:
                continue
            q = abs(u) / hw
            if q >= 1.0:
                continue
            shape = (1.0 - q * q) ** 1.3
            length_fade = (1.0 - v) ** 0.85
            hot = math.exp(-q * q * 2.5) * (1.0 - v) ** 1.4
            # 淡化：总亮度压到 0.72（原 1.0），亮芯 0.38 → 0.20
            a = min(0.72, 0.72 * shape + 0.20 * hot) * length_fade
            a *= min(1.0, v * 40.0)               # 根部 0 处柔起，避免矩形截面
            if a <= 0.004:
                continue
            cg = 0.98 - 0.18 * v
            cb = 0.88 - 0.44 * v
            px[x, y] = (255, int(cg * 255), int(cb * 255), int(a * 255))
    return img.resize((W, H), Image.LANCZOS)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    build_glow().save(os.path.join(OUT, "halo_glow.png"))
    build_ray().save(os.path.join(OUT, "halo_ray.png"))
    print("written halo_glow.png / halo_ray.png")
