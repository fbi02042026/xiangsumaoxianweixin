using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 挂机奖励弹窗 partial —— 奖励渲染（RenderCells / BuildGrid / 徽记图标）。
/// <para>【2026-12-25】按参考图重拼：4 列 × 2 行可视，超出 2 行走 RewardScroll 上下滑动；
/// 道具格图标框：无品质道具 / 空白格统一走 <see cref="EquipRarityFrame.DefaultIconFrame"/>，
/// 装备 / 徽记等有品质道具走 <see cref="EquipRarityFrame.SpriteOf"/>（12-24 五档高清统一版）。</para>
/// <para>【2026-12-27 主人口径】图标框里只有图标，名字排在图标框外下方，数量压在图标框内右下角
/// （照邮件附件格 RewardCellTemplate 的格式：右下浅金加粗数字 + 黑描边、框外深棕名字），互不重叠、不裁切。</para>
/// </summary>
public partial class IdleRewardPopup
{
    const float PadV = 10f;
    const float FrameSize = 88f;        // 图标框边长（对齐邮件附件格 88×88，旧 76）
    const float FrameCenterY = 18f;     // 图标框中心相对格子中心（上移给框外名字留位）
    const float IconSize = 82f;         // 图标在框内四周留 3px（旧 54）
    const float LabelY = -44f;          // 名字行矩形中心（高 32 → 顶 -28 贴框底 -26 留 2px，单行底 -54）
    const int LabelFontSize = 26;       // 框外名字字号（旧 prefab 19）
    const int CountFontSize = 30;       // 框内数量字号（同邮件附件格 30 加粗）
    const float CountWidth = 80f;       // 数量行矩形（同邮件格子 80.2×28.89 口径）
    const float CountHeight = 36f;
    const float CountInsetX = 4f;       // 数量右下角距图标框右边 / 底边内缩
    const float CountInsetY = 2f;
    static readonly Color CountColor = new Color(0.95f, 0.85f, 0.55f, 1f); // 邮件附件格数量同款浅金

    /// <summary>
    /// 【2026-12-19 主人口径】点开宝箱那一刻，所有挂机所得都要出现：
    /// 固定三件（金币/经验/天赋石）+ 按挂机时间累积的概率项（钻石/装备/徽记）。
    /// 【2026-12-27 主人拍板】只有已攒满（HasReward）才列奖励；冷却中不预告任何奖励，格子清空只留倒计时，
    /// 避免「刚领完再点宝箱又看到一整排奖励」被误认成又能领了。
    /// </summary>
    void RenderCells()
    {
        if (_panel == null) return;
        bool ready = IdleChestSystem.HasReward;
        _renderedReady = ready;
        if (!ready)
        {
            ClearGrid();
            RefreshStatus();
            return;
        }
        var goldIcon = CommonIconSprites.Load("icon_gold");
        var expIcon = CommonIconSprites.Load("exp");
        var stoneIcon = CommonIconSprites.Load("icon_talent_stone");
        if (goldIcon == null || expIcon == null || stoneIcon == null) return;

        // 经验：只显示挂机累积的经验总数（玩家/佣兵分成不展示；发放口径见 IdleChestSystem.GrantExpShare）
        int expPreview = IdleChestSystem.PendingExp;

        var items = new List<RewardItem>
        {
            // 【2026-12-27 主人口径】货币/经验/材料无品质 → 默认图标框；只有装备/徽记按自身品质换品质框
            // 数量照邮件附件格格式只写数字（不带「×」），压在图标框内右下角
            new RewardItem(goldIcon, "金币", IdleChestSystem.GoldPerClaim.ToString()),
            // 【2026-12-27】数量角标只写数字（与获得奖励弹窗同口径；「/人」不带入角标，避免溢出图标框）
            new RewardItem(expIcon, "经验", expPreview.ToString()),
            new RewardItem(stoneIcon, "天赋石", IdleConfig.TalentStonePerClaim.ToString()),
        };

        // 钻石（挂机时间累积的待领量）
        if (IdleChestSystem.PendingDiamond > 0)
        {
            var diaIcon = CommonIconSprites.Load("icon_diamond_blue");
            if (diaIcon != null)
                items.Add(new RewardItem(diaIcon, "钻石", IdleChestSystem.PendingDiamond.ToString()));
        }

        // 装备（待领实例，图标走 EquipIcons 唯一口径；框走装备自身稀有度；单件无数量行）
        var cfg = ConfigManager.Instance;
        for (int i = 0; i < IdleChestSystem.PendingEquips.Count; i++)
        {
            var inst = IdleChestSystem.PendingEquips[i];
            if (inst == null) continue;
            Sprite sp = cfg != null ? cfg.GetEquipTemplate(inst.templateId)?.icon : null;
            if (sp == null) sp = EquipIcons.Resolve(inst);
            string name = !string.IsNullOrEmpty(inst.equipName) ? inst.equipName : inst.templateId;
            items.Add(new RewardItem(sp, name, "", EquipRarityFrame.SpriteOf(inst.rarity)));
        }

        // 徽记（待领，图标走 MercGrowSprites 唯一口径；框随徽记档位）
        foreach (var kv in IdleChestSystem.PendingBadges)
        {
            var sp = LoadBadgeIcon(kv.Key);
            if (sp == null) continue;
            string body = kv.Key.StartsWith(MercGrowInventory.BadgePrefix)
                ? kv.Key.Substring(MercGrowInventory.BadgePrefix.Length) : kv.Key;
            int colon = body.IndexOf(':');
            string job = colon > 0 ? body.Substring(0, colon) : body;
            string tier = colon > 0 ? body.Substring(colon + 1) : "";
            var frame = tier == "传奇" ? Rarity.Legendary : tier == "稀有" ? Rarity.Rare : Rarity.Common;
            items.Add(new RewardItem(sp, job + "徽记", kv.Value.ToString(), EquipRarityFrame.SpriteOf(frame)));
        }

        BuildGrid(items);
        RefreshStatus();
    }

    /// <summary>清空奖励格子（保留模板并隐藏）；冷却中调用，下次攒满 BuildGrid 会重新铺格。</summary>
    void ClearGrid()
    {
        if (_content == null || _cellTemplate == null) return;
        for (int i = _content.childCount - 1; i >= 0; i--)
        {
            var child = _content.GetChild(i);
            if (child != _cellTemplate) Destroy(child.gameObject);
        }
        if (_cellTemplate.gameObject.activeSelf) _cellTemplate.gameObject.SetActive(false);
        _lastContentH = -1f;
    }

    /// <summary>状态行：时长条显示挂机时长，提示行在未满时显示倒计时（全局口径不含章节名）。</summary>
    void RefreshStatus()
    {
        bool ready = IdleChestSystem.HasReward;
        if (_confirmBtn != null) _confirmBtn.interactable = ready;
        if (_doubleBtn != null) _doubleBtn.interactable = ready;
        if (_timeText != null) _timeText.text = FormatHms(IdleChestSystem.AccumulatedSeconds);
        if (_hintText != null)
        {
            // 【2026-12-27 主人要求「有奖励时不显示」】攒满有奖励 → 隐藏提示行，只留倒计时态显示（已居中）
            bool showHint = !ready;
            if (_hintText.gameObject.activeSelf != showHint) _hintText.gameObject.SetActive(showHint);
            if (showHint)
                _hintText.text = "还需 " + FormatHms(IdleChestSystem.RewardReadyRemainSec) + " 可领";
        }
    }

    static string FormatHms(long totalSec)
    {
        if (totalSec < 0) totalSec = 0;
        long h = totalSec / 3600;
        int m = (int)((totalSec % 3600) / 60);
        int s = (int)(totalSec % 60);
        return $"{h:D2}:{m:D2}:{s:D2}";
    }

    /// <summary>徽记 id（badge:职业:档位）→ 图标；档位映射 MercRarity。供领取成功「获得奖励」弹窗复用。</summary>
    public static Sprite LoadBadgeIcon(string badgeId)
    {
        if (string.IsNullOrEmpty(badgeId)) return null;
        string body = badgeId.StartsWith(MercGrowInventory.BadgePrefix)
            ? badgeId.Substring(MercGrowInventory.BadgePrefix.Length) : badgeId;
        string[] parts = body.Split(':');
        if (parts.Length < 2) return null;
        string tier = parts[1];
        var rarity = tier == "稀有" ? MercRosterDefs.MercRarity.Rare
                   : tier == "传奇" ? MercRosterDefs.MercRarity.Legendary
                   : MercRosterDefs.MercRarity.Common;
        return MercGrowSprites.LoadJobBadge(parts[0], rarity);
    }

    /// <summary>
    /// 在 CellTemplate 上幂等准备「独立图标框」骨架：
    /// 根 Image 停用（只作格子布局容器），Frame 子节点作为 Icon 的前一个兄弟绘制
    /// （EquipRarityFrame 中心实心，压在 Icon 之上会盖图，沿用 StaminaConfirmPopup 踩坑口径）。
    /// </summary>
    void EnsureCellFrameSkeleton()
    {
        var rootImg = _cellTemplate.GetComponent<Image>();
        if (rootImg != null) rootImg.enabled = false;

        var frameTf = _cellTemplate.Find(FrameNode);
        if (frameTf == null)
        {
            var frameGo = new GameObject(FrameNode, typeof(RectTransform), typeof(Image));
            frameTf = frameGo.transform;
            frameTf.SetParent(_cellTemplate, false);
            frameTf.SetSiblingIndex(0);
        }
        var frameRt = frameTf as RectTransform;
        if (frameRt != null)
        {
            frameRt.anchorMin = frameRt.anchorMax = new Vector2(0.5f, 0.5f);
            frameRt.pivot = new Vector2(0.5f, 0.5f);
            frameRt.sizeDelta = new Vector2(FrameSize, FrameSize);
            frameRt.anchoredPosition = new Vector2(0f, FrameCenterY);
        }
        var frameImg = frameTf.GetComponent<Image>();
        if (frameImg != null)
        {
            frameImg.type = Image.Type.Simple;
            frameImg.preserveAspect = true;
            frameImg.color = Color.white;
            frameImg.raycastTarget = false;
        }
    }

    void BuildGrid(List<RewardItem> items)
    {
        int count = items != null ? items.Count : 0;
        if (count <= 0) return;
        EnsureCellFrameSkeleton();

        // 定时刷新会重进这里：先清掉上一次克隆的格子，保留模板
        for (int i = _content.childCount - 1; i >= 0; i--)
        {
            var child = _content.GetChild(i);
            if (child != _cellTemplate) Destroy(child.gameObject);
        }

        int rows = Mathf.CeilToInt(count / (float)Cols);
        float viewportW = ((RectTransform)_content.parent).rect.width;
        if (viewportW < 10f) viewportW = 560f;
        float gridW = Cols * CellW + (Cols - 1) * GapX;
        float padX = Mathf.Max(6f, (viewportW - gridW) * 0.5f);
        float contentH = rows * CellH + (rows - 1) * GapY + 2f * PadV;
        bool sameHeight = Mathf.Abs(contentH - _lastContentH) <= 0.5f;
        float keepNorm = _scroll.verticalNormalizedPosition;
        _content.sizeDelta = new Vector2(0f, contentH);
        // 不足/刚好 2 行垂直居中；超过 2 行顶对齐，由 ScrollRect 上下滑动。
        // 定时刷新（每 DisplayRefreshInterval 秒）会重建格子：高度没变时不动 anchoredPosition，
        // 否则玩家手动滑到第 2 行也会被每 10 秒弹回顶部
        if (contentH <= ViewportH)
            _content.anchoredPosition = new Vector2(0f, -(ViewportH - contentH) * 0.5f);
        else if (!sameHeight)
            _content.anchoredPosition = Vector2.zero;
        _scroll.vertical = true;
        if (contentH > ViewportH)
            _scroll.verticalNormalizedPosition = sameHeight ? keepNorm : 1f;
        _lastContentH = contentH;

        _cellTemplate.gameObject.SetActive(false);
        for (int i = 0; i < count; i++)
        {
            int col = i % Cols;
            int row = i / Cols;
            var cell = Instantiate(_cellTemplate, _content, false);
            cell.name = "Cell_" + i;
            cell.localScale = Vector3.one;
            var cellRt = cell as RectTransform;
            cellRt.anchorMin = cellRt.anchorMax = new Vector2(0.5f, 1f);
            cellRt.pivot = new Vector2(0.5f, 0.5f);
            cellRt.sizeDelta = new Vector2(CellW, CellH);
            cellRt.anchoredPosition = new Vector2(
                padX + col * (CellW + GapX) + CellW * 0.5f - viewportW * 0.5f,
                -(PadV + row * (CellH + GapY) + CellH * 0.5f));

            // 【2026-12-27 主人口径】图标框只包图标（Frame 子节点，画在 Icon 之前），名字在框外下方、数量在框内右下角；
            // 无品质道具 / 空白格用 DefaultIconFrame()，有品质道具用本条目的品质框
            var frame = cell.Find(FrameNode);
            var frameImg = frame != null ? frame.GetComponent<Image>() : null;
            if (frameImg != null)
            {
                var frameSp = items[i].frameSprite != null ? items[i].frameSprite : EquipRarityFrame.DefaultIconFrame();
                if (frameSp != null) frameImg.sprite = frameSp;
                frameImg.raycastTarget = false;
            }

            // 【2026-12-27 主人口径】图标框里只有图标 + 右下角数量；名字在框外下方，互不重叠、不裁切。
            // 浅米底上沿用 Parchment 深棕字 + 奶油描边（12-27 道具告知窗统一色板），替代原深灰框内的白字黑影。
            var icon = cell.Find(IconNode);
            var iconRt = icon as RectTransform;
            if (iconRt != null)
            {
                iconRt.sizeDelta = new Vector2(IconSize, IconSize);
                iconRt.anchoredPosition = new Vector2(0f, FrameCenterY);
            }
            if (icon != null)
            {
                var img = icon.GetComponent<Image>();
                if (img != null)
                {
                    img.sprite = items[i].icon;
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                }
            }
            var label = cell.Find(LabelNode);
            var labelRt = label as RectTransform;
            if (labelRt != null)
            {
                labelRt.sizeDelta = new Vector2(108f, 32f);
                labelRt.anchoredPosition = new Vector2(0f, LabelY);
            }
            if (label != null)
            {
                var txt = label.GetComponent<Text>();
                if (txt != null)
                {
                    txt.text = items[i].name;
                    txt.fontSize = LabelFontSize;
                    txt.color = RarityPalette.ParchmentTitle;
                    txt.raycastTarget = false;
                    // 顶对齐 + 行距 0.95：名字从框底下方往下排，长名折两行也止于 -76 左右，
                    // 不压本格图标框（框底 -26），也不碰下一行图标框（下一格框顶 -80）
                    txt.alignment = TextAnchor.UpperCenter;
                    txt.lineSpacing = 0.95f;
                    txt.horizontalOverflow = HorizontalWrapMode.Wrap;
                    txt.verticalOverflow = VerticalWrapMode.Overflow;
                }
                var shadow = label.GetComponent<Shadow>();
                if (shadow != null)
                {
                    shadow.effectColor = RarityPalette.ParchmentOutline;
                    shadow.effectDistance = new Vector2(1f, -1f);
                }
                // 数量行：照邮件附件格格式压在图标框内右下角（浅金加粗 + 黑描边），
                // 克隆名字节点（继承字体/描边），数量为空（如单件装备）则隐藏。
                var countTf = cell.Find(CountNode);
                if (countTf == null)
                {
                    var countGo = Instantiate(label.gameObject, cell, false);
                    countGo.name = CountNode;
                    countTf = countGo.transform;
                }
                var countRt = countTf as RectTransform;
                if (countRt != null)
                {
                    countRt.anchorMin = countRt.anchorMax = new Vector2(1f, 0f);   // 右下角锚点
                    countRt.pivot = new Vector2(1f, 0f);
                    countRt.sizeDelta = new Vector2(CountWidth, CountHeight);
                    countRt.anchoredPosition = new Vector2(
                        FrameSize * 0.5f - CellW * 0.5f - CountInsetX,
                        FrameCenterY - FrameSize * 0.5f + CountInsetY + CellH * 0.5f);
                }
                var countTxt = countTf.GetComponent<Text>();
                if (countTxt != null)
                {
                    countTxt.text = items[i].count;
                    countTxt.fontSize = CountFontSize;
                    countTxt.fontStyle = FontStyle.Bold;
                    countTxt.color = CountColor;
                    countTxt.alignment = TextAnchor.LowerRight;
                    countTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
                    countTxt.verticalOverflow = VerticalWrapMode.Overflow;
                    countTxt.raycastTarget = false;
                }
                var countShadow = countTf.GetComponent<Shadow>();
                if (countShadow != null)
                {
                    countShadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
                    countShadow.effectDistance = new Vector2(1f, -1f);
                }
                countTf.gameObject.SetActive(!string.IsNullOrEmpty(items[i].count));
            }
            cell.gameObject.SetActive(true);
        }
    }
}
