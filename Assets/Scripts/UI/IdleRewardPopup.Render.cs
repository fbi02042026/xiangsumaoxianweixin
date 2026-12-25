using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 挂机奖励弹窗 partial —— 奖励渲染（RenderCells / BuildGrid / 徽记图标）。
/// <para>【2026-12-25】按参考图重拼：4 列 × 2 行可视，超出 2 行走 RewardScroll 上下滑动；
/// 道具格底框统一走 <see cref="EquipRarityFrame.SpriteOf"/>（12-24 五档高清统一版）。</para>
/// </summary>
public partial class IdleRewardPopup
{
    const float PadV = 10f;

    /// <summary>
    /// 【2026-12-19 主人口径】点开宝箱那一刻，所有挂机所得都要出现：
    /// 固定三件（金币/经验/天赋石）+ 按挂机时间累积的概率项（钻石/装备/徽记）。
    /// </summary>
    void RenderCells()
    {
        if (_panel == null) return;
        var goldIcon = CommonIconSprites.Load("icon_gold");
        var expIcon = CommonIconSprites.Load("exp");
        var stoneIcon = CommonIconSprites.Load("icon_talent_stone");
        if (goldIcon == null || expIcon == null || stoneIcon == null) return;

        // 经验按人头预览（与 IdleChestSystem.GrantExpSplit 同口径：玩家 + 队列佣兵）
        int heads = 1;
        var data = SaveSystem.Instance?.Data;
        if (data != null && data.mercDrawPool != null) heads += data.mercDrawPool.Count;
        int expEach = IdleChestSystem.PendingExp / heads;

        var items = new List<RewardItem>
        {
            new RewardItem(goldIcon, "金币 ×" + IdleChestSystem.GoldPerHour, Rarity.Legendary),
            new RewardItem(expIcon, "经验 ×" + expEach + "/人", Rarity.Rare),
            new RewardItem(stoneIcon, "天赋石 ×" + IdleConfig.TalentStonePerClaim, Rarity.Epic),
        };

        // 钻石（挂机时间累积的待领量）
        if (IdleChestSystem.PendingDiamond > 0)
        {
            var diaIcon = CommonIconSprites.Load("icon_diamond_blue");
            if (diaIcon != null)
                items.Add(new RewardItem(diaIcon, "钻石 ×" + IdleChestSystem.PendingDiamond, Rarity.Rare));
        }

        // 装备（待领实例，图标走 EquipIcons 唯一口径；框走装备自身稀有度）
        var cfg = ConfigManager.Instance;
        for (int i = 0; i < IdleChestSystem.PendingEquips.Count; i++)
        {
            var inst = IdleChestSystem.PendingEquips[i];
            if (inst == null) continue;
            Sprite sp = cfg != null ? cfg.GetEquipTemplate(inst.templateId)?.icon : null;
            if (sp == null) sp = EquipIcons.Resolve(inst);
            string name = !string.IsNullOrEmpty(inst.equipName) ? inst.equipName : inst.templateId;
            items.Add(new RewardItem(sp, name, inst.rarity));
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
            items.Add(new RewardItem(sp, job + "徽记 ×" + kv.Value, frame));
        }

        BuildGrid(items);
        RefreshStatus();
    }

    /// <summary>状态行：时长条显示挂机时长，提示行在未满时显示倒计时（全局口径不含章节名）。</summary>
    void RefreshStatus()
    {
        bool ready = IdleChestSystem.HasReward;
        if (_confirmBtn != null) _confirmBtn.interactable = ready;
        if (_doubleBtn != null) _doubleBtn.interactable = ready;
        if (_timeText != null) _timeText.text = FormatHms(IdleChestSystem.AccumulatedSeconds);
        if (_hintText != null)
            _hintText.text = ready
                ? "离线时间越长，获得的奖励越多哦~"
                : "还需 " + FormatHms(IdleChestSystem.RewardReadyRemainSec) + " 可领";
    }

    static string FormatHms(long totalSec)
    {
        if (totalSec < 0) totalSec = 0;
        long h = totalSec / 3600;
        int m = (int)((totalSec % 3600) / 60);
        int s = (int)(totalSec % 60);
        return $"{h:D2}:{m:D2}:{s:D2}";
    }

    /// <summary>徽记 id（badge:职业:档位）→ 图标；档位映射 MercRarity。</summary>
    static Sprite LoadBadgeIcon(string badgeId)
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

    void BuildGrid(List<RewardItem> items)
    {
        int count = items != null ? items.Count : 0;
        if (count <= 0) return;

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
        _content.sizeDelta = new Vector2(0f, contentH);
        // 不足/刚好 2 行垂直居中；超过 2 行顶对齐，由 ScrollRect 上下滑动
        _content.anchoredPosition = new Vector2(0f, contentH <= ViewportH ? -(ViewportH - contentH) * 0.5f : 0f);
        _scroll.vertical = true;
        if (contentH > ViewportH) _scroll.verticalNormalizedPosition = 1f;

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

            // 【2026-12-25 统一品质框】格子根 Image 在 Icon 子节点之前渲染，作为底框垫在图标下面
            // （EquipRarityFrame 中心实心，不能作为 Icon 子节点，否则盖住图标，见 StaminaConfirmPopup 踩坑）
            var cellImg = cell.GetComponent<Image>();
            if (cellImg != null)
            {
                var frameSp = EquipRarityFrame.SpriteOf(items[i].frame);
                if (frameSp != null)
                {
                    cellImg.sprite = frameSp;
                    cellImg.type = Image.Type.Simple;
                    cellImg.preserveAspect = true;
                    cellImg.color = Color.white;
                }
                cellImg.raycastTarget = false;
            }

            var icon = cell.Find(IconNode);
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
            if (label != null)
            {
                var txt = label.GetComponent<Text>();
                if (txt != null)
                {
                    txt.text = items[i].label;
                    txt.raycastTarget = false;
                }
            }
            cell.gameObject.SetActive(true);
        }
    }
}
