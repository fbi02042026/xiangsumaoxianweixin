using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 挂机奖励弹窗 partial —— 奖励渲染（RenderCells / BuildGrid / 徽记图标）。
/// </summary>
public partial class IdleRewardPopup
{
    /// <summary>
    /// 【2026-12-19 主人口径】点开宝箱那一刻，所有挂机所得都要出现：
    /// 固定三件（金币/经验/天赋石）+ 按挂机时间累积的概率项（钻石/装备/徽记）。
    /// </summary>
    void RenderCells()
    {
        var goldIcon = LoadIcon(IconGold);
        var expIcon = LoadIcon(IconExp);
        var stoneIcon = LoadIcon(IconStone);
        if (goldIcon == null || expIcon == null || stoneIcon == null) return;

        // 经验按人头预览（与 IdleChestSystem.GrantExpSplit 同口径：玩家 + 队列佣兵）
        int heads = 1;
        var data = SaveSystem.Instance?.Data;
        if (data != null && data.mercDrawPool != null) heads += data.mercDrawPool.Count;
        int expEach = IdleChestSystem.PendingExp / heads;

        var items = new List<RewardItem>
        {
            new RewardItem(goldIcon, "金币 ×" + Mathf.RoundToInt(IdleConfig.GoldPerMin * 60f * IdleChestSystem.K)),
            new RewardItem(expIcon, "经验 ×" + expEach + "/人"),
            new RewardItem(stoneIcon, "天赋石 ×" + IdleConfig.TalentStonePerClaim),
        };

        // 钻石（挂机时间累积的待领量）
        if (IdleChestSystem.PendingDiamond > 0)
        {
            var diaIcon = LoadIcon(IconDiamond);
            if (diaIcon != null)
                items.Add(new RewardItem(diaIcon, "钻石 ×" + IdleChestSystem.PendingDiamond));
        }

        // 装备（待领实例，图标走 EquipIcons 唯一口径）
        var cfg = ConfigManager.Instance;
        for (int i = 0; i < IdleChestSystem.PendingEquips.Count; i++)
        {
            var inst = IdleChestSystem.PendingEquips[i];
            if (inst == null) continue;
            Sprite sp = cfg != null ? cfg.GetEquipTemplate(inst.templateId)?.icon : null;
            if (sp == null) sp = EquipIcons.Resolve(inst);
            string name = !string.IsNullOrEmpty(inst.equipName) ? inst.equipName : inst.templateId;
            items.Add(new RewardItem(sp, name));
        }

        // 徽记（待领，图标走 MercGrowSprites 唯一口径）
        foreach (var kv in IdleChestSystem.PendingBadges)
        {
            var sp = LoadBadgeIcon(kv.Key);
            if (sp == null) continue;
            string body = kv.Key.StartsWith(MercGrowInventory.BadgePrefix)
                ? kv.Key.Substring(MercGrowInventory.BadgePrefix.Length) : kv.Key;
            int colon = body.IndexOf(':');
            string job = colon > 0 ? body.Substring(0, colon) : body;
            items.Add(new RewardItem(sp, job + "徽记 ×" + kv.Value));
        }

        BuildGrid(items);
    }

    /// <summary>徽记 id（badge:职业:档位）→ 图标；档位映射 MercRarity。</summary>
    static Sprite LoadBadgeIcon(string badgeId)
    {
        if (string.IsNullOrEmpty(badgeId)) return null;
        string body = badgeId.StartsWith(MercGrowInventory.BadgePrefix) ? badgeId.Substring(MercGrowInventory.BadgePrefix.Length) : badgeId;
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
        int count = items.Count;
        if (count <= 0) return;

        int rows = Mathf.CeilToInt(count / (float)Cols);
        float contentH = rows * CellH + (rows - 1) * Gap;
        float panelW = Mathf.Max(500f, Cols * CellW + (Cols - 1) * Gap + 2f * SidePad);
        float panelH = TileH + SectionGap + contentH + SectionGap + BtnH + SectionGap;

        // 面板随内容伸缩（锚点居中，改 sizeDelta 即整体居中放大）
        _panel.sizeDelta = new Vector2(panelW, panelH);

        // 顶部 Tile 贴面板上沿
        var tile = (RectTransform)_panel.Find(TileNode);
        tile.anchoredPosition = new Vector2(0f, panelH * 0.5f - TileH * 0.5f - SectionGap * 0.5f);
        // 收取按钮贴面板下沿
        var btn = (RectTransform)_panel.Find(ConfirmNode);
        btn.anchoredPosition = new Vector2(0f, -panelH * 0.5f + BtnH * 0.5f + SectionGap * 0.5f);

        // 【2026-12-22 主人拍板】收取按钮文案按次数分支：第 1 次免费、第 2 次钻石×100 或广告、第 3 次钻石×200 或广告
        int claimIdx = IdleChestSystem.ClaimCount;
        string btnLabel = claimIdx == 0 ? "免费收取"
                        : claimIdx == 1 ? $"钻石×{IdleConfig.DiamondCost2nd} 或 看广告"
                        : $"钻石×{IdleConfig.DiamondCost3rd} 或 看广告";
        // prefab 的 ConfirmBtn 只有 Image+Button 无 Text 子节点 → 运行时补一个居中文字
        var btnText = btn.GetComponentInChildren<Text>();
        if (btnText == null)
        {
            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(btn, false);
            var lrt = labelGo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;
            btnText = labelGo.AddComponent<Text>();
            btnText.alignment = TextAnchor.MiddleCenter;
            btnText.fontSize = 26;
            btnText.color = Color.white;
            btnText.font = GameFonts.GetChinese();
            if (btnText.font == null) btnText.font = GameFonts.GetDefault();
            btnText.raycastTarget = false;
        }
        btnText.text = btnLabel;

        // 内容区：Tile 之下、按钮之上，网格垂直居中
        float contentTop = tile.anchoredPosition.y - TileH * 0.5f - SectionGap;
        float contentBottom = btn.anchoredPosition.y + BtnH * 0.5f + SectionGap;
        float centerY = (contentTop + contentBottom) * 0.5f;

        // 模板隐藏，克隆格子挂面板
        _cellTemplate.gameObject.SetActive(false);
        for (int i = 0; i < count; i++)
        {
            int col = i % Cols;
            int row = i / Cols;
            var cell = Instantiate(_cellTemplate, _panel, false);
            cell.name = "Cell_" + i;
            cell.localScale = Vector3.one;
            var cellRt = cell as RectTransform;
            cellRt.anchorMin = cellRt.anchorMax = new Vector2(0.5f, 0.5f);
            cellRt.pivot = new Vector2(0.5f, 0.5f);
            cellRt.sizeDelta = new Vector2(CellW, CellH);
            cellRt.anchoredPosition = new Vector2(
                (col - (Cols - 1) * 0.5f) * (CellW + Gap),
                centerY - (row - (rows - 1) * 0.5f) * (CellH + Gap));

            var icon = cell.Find(IconNode);
            if (icon != null)
            {
                var img = icon.GetComponent<Image>();
                if (img != null) img.sprite = items[i].icon;
            }
            var label = cell.Find(LabelNode);
            if (label != null)
            {
                var txt = label.GetComponent<Text>();
                if (txt != null) txt.text = items[i].label;
            }
            cell.gameObject.SetActive(true);
        }
    }
}
