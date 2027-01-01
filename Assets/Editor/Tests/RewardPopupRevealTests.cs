using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// RewardPopupUI 逐个出现（2026-12-24 主人拍板）纯逻辑单测（EditMode，不实例化组件、不跑协程）。
/// 反射调用 private static 排布公式 CellTargetPos / CellWrapWidth，验证：
///   - 第 1 个在正中；2 个偏左右；3 个左中右；以此类推（按当前可见数居中对称）
///   - 每次只加不减，顺序不乱、格距 ≥ 格宽不重叠、多行各自成行
///   - 逐个出现全部结束后的最终位置 == 旧一次性布局公式（终态零变化）
///   - 节奏参数：间隔 0.30s（2026-12-27 由 0.5s 调低）、让位过渡时长 &lt; 间隔
/// </summary>
public class RewardPopupRevealTests
{
    const BindingFlags Flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static Type T => typeof(RewardPopupUI);

    static object Const(string name) => T.GetField(name, Flags).GetValue(null);

    static object CtxFor(int n, float adExtra)
    {
        var ctxType = T.GetNestedType("LayoutCtx", BindingFlags.NonPublic);
        int perRow = Mathf.Min((int)Const("PER_ROW_MAX"), n);
        int rows = Mathf.Max(1, Mathf.CeilToInt((float)n / perRow));
        float cellW = (float)Const("FB_CELL_W"), cellH = (float)Const("FB_CELL_H");
        float panelW = (float)Const("FB_PANEL_W"), labelW = (float)Const("FB_LABEL_W");
        float rowStep = cellH + (float)Const("ROW_GAP");
        if (rows > 1)
        {
            // 与 BuildLayoutContext 同式的 Label 向下溢出 + 图标顶估算（_base 取缺省值）
            float labelOverhang = 32f, iconTop = 50.64f;
            float needed = cellH * 0.5f + labelOverhang + (float)Const("WRAPPED_LINE_EXTRA") + iconTop + (float)Const("ROW_CLEARANCE");
            rowStep = Mathf.Max(rowStep, needed);
        }
        float grow = (rows - 1) * rowStep + adExtra * 2f;
        object ctx = Activator.CreateInstance(ctxType);
        Set(ctxType, ref ctx, "perRow", perRow);
        Set(ctxType, ref ctx, "cellW", cellW);
        Set(ctxType, ref ctx, "cellH", cellH);
        Set(ctxType, ref ctx, "panelW", panelW);
        Set(ctxType, ref ctx, "labelW", labelW);
        Set(ctxType, ref ctx, "rowStep", rowStep);
        Set(ctxType, ref ctx, "half", grow * 0.5f);
        Set(ctxType, ref ctx, "baseY", (float)Const("FB_CELL_Y"));
        Set(ctxType, ref ctx, "cellAnchor", new Vector2(0.5f, 0.5f));
        Set(ctxType, ref ctx, "cellPivot", new Vector2(0.5f, 0.5f));
        Set(ctxType, ref ctx, "cellSize", new Vector2(cellW, cellH));
        return ctx;
    }

    static void Set(Type t, ref object box, string field, object v) => t.GetField(field, Flags).SetValue(box, v);

    static Vector2 Pos(int i, int visibleCount, object ctx) =>
        (Vector2)T.GetMethod("CellTargetPos", Flags).Invoke(null, new object[] { i, visibleCount, ctx });

    static float WrapW(int i, int visibleCount, object ctx) =>
        (float)T.GetMethod("CellWrapWidth", Flags).Invoke(null, new object[] { i, visibleCount, ctx });

    [Test]
    public void SwitchOnByDefault_AndIntervalHalfSecond()
    {
        Assert.IsTrue((bool)Const("EnableSequentialReveal"), "EnableSequentialReveal 默认应开");
        float interval = (float)Const("REVEAL_INTERVAL");
        float moveT = (float)Const("REVEAL_MOVE_TIME");
        float popFrom = (float)Const("REVEAL_POP_FROM");
        Assert.AreEqual(0.30f, interval, 0.0001f, "间隔应为 0.30s（2026-12-27 调低）");
        Assert.Less(moveT, interval, "让位过渡时长必须小于间隔，否则动画叠加");
        Assert.Greater(popFrom, 0f);
        Assert.Less(popFrom, 1f);
    }

    [Test]
    public void FirstCenter_TwoLeftRight_ThreeLeftCenterRight()
    {
        // n=2：第 1 个先在正中 x=0，第 2 个出现后第 1 个偏左、第 2 个偏右
        object c2 = CtxFor(2, 0f);
        Assert.AreEqual(0f, Pos(0, 1, c2).x, 0.01f, "只有 1 个时应在正中");
        Assert.Less(Pos(0, 2, c2).x, 0f, "2 个时第 1 个偏左");
        Assert.Greater(Pos(1, 2, c2).x, 0f, "2 个时第 2 个偏右");

        // n=3：第 3 个出现后，第 1 个再往左移、第 2 个在中间、第 3 个在中间右边
        object c3 = CtxFor(3, 0f);
        float x0_k2 = Pos(0, 2, c3).x, x1_k2 = Pos(1, 2, c3).x;
        float x0_k3 = Pos(0, 3, c3).x, x1_k3 = Pos(1, 3, c3).x, x2_k3 = Pos(2, 3, c3).x;
        Assert.AreEqual(0f, Pos(0, 1, c3).x, 0.01f);
        Assert.Less(x0_k3, x0_k2, "第 3 个出现时第 1 个应继续往左移");
        Assert.Less(x1_k3, x1_k2, "第 3 个出现时原偏右（+73）的第 2 个应往左回到中间");
        Assert.Greater(x0_k3, Pos(0, 1, c3).x - 200f, "第 1 个仍是最左侧");
        Assert.AreEqual(0f, x1_k3, 0.01f, "3 个时第 2 个在中间");
        Assert.Greater(x2_k3, x1_k3, "第 3 个在中间右边");
        Assert.Greater(x1_k3, x0_k3, "顺序：第1 < 第2 < 第3");
    }

    [Test]
    public void EveryStep_SymmetricOrderedNoOverlap_AllCounts()
    {
        int perRowMax = (int)Const("PER_ROW_MAX");
        float cellW = (float)Const("FB_CELL_W"), labelW = (float)Const("FB_LABEL_W");
        foreach (float adExtra in new float[] { 0f, 90f })
        {
            for (int n = 1; n <= 12; n++)
            {
                object ctx = CtxFor(n, adExtra);
                for (int k = 1; k <= n; k++)
                {
                    var xs = new float[k];
                    var ys = new float[k];
                    for (int i = 0; i < k; i++) { var p = Pos(i, k, ctx); xs[i] = p.x; ys[i] = p.y; }

                    for (int r = 0; r * perRowMax < k; r++)
                    {
                        int rowStart = r * perRowMax, rowEnd = Mathf.Min(rowStart + perRowMax, k);
                        int inRow = rowEnd - rowStart;
                        float sum = 0f;
                        for (int i = rowStart; i < rowEnd; i++) sum += xs[i];
                        Assert.AreEqual(0f, sum, 0.05f, $"每行应左右对称居中：n={n} k={k} row={r}");
                        if (inRow == 1) Assert.AreEqual(0f, xs[rowStart], 0.05f, $"该行只 1 个应居中：n={n} k={k}");
                        for (int i = rowStart; i < rowEnd - 1; i++)
                            Assert.GreaterOrEqual(xs[i + 1] - xs[i], cellW - 0.01f, $"格距不足会重叠：n={n} k={k} i={i}");
                    }
                    float w = WrapW(0, k, ctx);
                    Assert.Greater(w, 0f);
                    Assert.LessOrEqual(w, labelW + 0.01f);
                }
            }
        }
    }

    [Test]
    public void FinalState_IdenticalToLegacyOneShotFormula()
    {
        foreach (float adExtra in new float[] { 0f, 90f })
        {
            for (int n = 1; n <= 12; n++)
            {
                object ctx = CtxFor(n, adExtra);
                int pr = Mathf.Min((int)Const("PER_ROW_MAX"), n);
                int rows = Mathf.Max(1, Mathf.CeilToInt((float)n / pr));
                float cellW = (float)Const("FB_CELL_W"), panelW = (float)Const("FB_PANEL_W"), labelW = (float)Const("FB_LABEL_W");
                float rowStep = ctx.GetType().GetField("rowStep").GetValue(ctx) is float rs ? rs : 0f;
                float half = (float)ctx.GetType().GetField("half").GetValue(ctx);
                float baseY = (float)Const("FB_CELL_Y");
                for (int i = 0; i < n; i++)
                {
                    int row = i / pr, col = i % pr;
                    int inRowOld = (row == rows - 1) ? (n - row * pr) : pr;
                    float pitch = RowPitchLegacy(inRowOld, panelW, cellW, labelW);
                    float expectX = (col - (inRowOld - 1) * 0.5f) * (pitch > 0f ? pitch : (cellW + (float)Const("COL_GAP")));
                    float expectY = baseY + half - row * rowStep;
                    var got = Pos(i, n, ctx);
                    Assert.AreEqual(expectX, got.x, 0.01f, $"终态 X 应与旧一次性公式一致：n={n} i={i}");
                    Assert.AreEqual(expectY, got.y, 0.01f, $"终态 Y 应与旧一次性公式一致：n={n} i={i}");
                    // 每行 Label 折行宽也应与旧公式一致
                    int inRowVis = Mathf.Clamp(n - row * pr, 0, pr);
                    float pitchVis = RowPitchLegacy(inRowVis, panelW, cellW, labelW);
                    float expectW = pitchVis > 0f ? Mathf.Min(labelW, pitchVis - 8f) : labelW;
                    Assert.AreEqual(expectW, WrapW(i, n, ctx), 0.01f, $"终态折行宽应与旧公式一致：n={n} i={i}");
                }
            }
        }
    }

    static float RowPitchLegacy(int inRow, float panelW, float cellW, float labelW)
    {
        if (inRow <= 1) return 0f;
        float fit = (panelW - 12f - cellW) / (inRow - 1);
        return Mathf.Min(labelW + (float)Const("LABEL_COL_PADDING"), Mathf.Max(cellW + (float)Const("COL_GAP"), fit));
    }
}
