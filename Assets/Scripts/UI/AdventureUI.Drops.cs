using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

#if UNITY_EDITOR
using UnityEditor;
#endif

// 冒险界面 partial —— 2026-10-18 由 AdventureUI.cs 纯位移拆出（无逻辑改动）
// 职责：掉落预览图标（刷新、缩放、图标加载与缓存；2026-10-29 主人拍板「不要下面那个名字」，
//       图标下的小字名牌废除，图标回预制体原始尺寸）
public partial class AdventureUI
{

    void RefreshDropIcons()
    {
        if (dropIconContainer == null) return;

        var slots = new List<DropSlot>();
        // 【2026-10-19 主人拍板】预制体掉落槽扩到 8 个（Iconkuang0..7 / Icon0..7），扫描跟着扩，
        // 多出来的槽没有对应掉落种类时仍会隐藏
        for (int i = 0; i < 8; i++)
        {
            var kuang = dropIconContainer.Find($"Iconkuang{i}");
            // 【2026-12-27 修「可能掉落还是假数据」根因】预制体把 Icon{i} 改成 Iconkuang{i} 的子节点
            // （12-13 d198b20f 重摆预制体时嵌套，旧版是 DropIcons 直属兄弟）。只按直属 Find("Icon{i}")
            // 恒为 null → 整个换图分支被跳过，槽里一直显示预制体自带的 4 张占位图（重复两排）。
            // 两种层级都兼容：先找框下子节点，找不到再回退直属兄弟。
            var icon = kuang != null ? kuang.Find($"Icon{i}") : null;
            if (icon == null) icon = dropIconContainer.Find($"Icon{i}");
            if (kuang == null && icon == null) continue;
            slots.Add(new DropSlot { kuang = kuang, icon = icon });
        }

        CollectPreviewDrops(_previewDrops);
        int showCount = Mathf.Min(slots.Count, _previewDrops.Count);
        for (int i = 0; i < slots.Count; i++)
        {
            bool on = i < showCount;
            // 掉落图标缩放（当前 =1 原始尺寸；2026-10-29 主人拍板改大回预制体原始值 —— 见 ApplyDropIconShrink）
            ApplyDropIconShrink(slots[i].kuang);
            ApplyDropIconShrink(slots[i].icon);
            // 【12-05 主人「掉落物品最少要显示两行」】8 个槽（2 行 × 4）的框恒显示，
            // 只有真实掉落项才往框里塞图标；旧写法连框一起藏，少于 4 种掉落时只剩一行。
            // 【2026-12-27 修正】Icon{i} 现已嵌套在 Iconkuang{i} 内：框恒亮会把预制体占位图标
            // 一起露出来 → 框跟随真实掉落数显隐（on），无掉落/超出的槽连同占位图一起隐藏。
            if (slots[i].kuang != null) slots[i].kuang.gameObject.SetActive(on);
            if (slots[i].icon != null) slots[i].icon.gameObject.SetActive(on);
            if (!on || slots[i].icon == null) continue;
            var img = slots[i].icon.GetComponent<Image>();
            if (img == null) continue;
            var sp = LoadPreviewDropSprite(_previewDrops[i]);
            if (sp == null)
            {
                Debug.LogWarning($"[AdventureUI] 可能掉落图标加载失败 kind={_previewDrops[i]}");
                // 缺图也不外露预制体占位图：该槽直接隐藏，避免假数据上屏
                slots[i].icon.gameObject.SetActive(false);
                continue;
            }
            img.sprite = sp;
            img.color = Color.white;
            img.preserveAspect = true;

            // 【2026-10-29 主人拍板「可能掉落的图标…不要下面那个名字了」】名牌废除：
            // 不再创建；本会话早前已建过的 DropName 一并清掉
            var staleTag = (slots[i].kuang != null ? slots[i].kuang : slots[i].icon)?.Find("DropName");
            if (staleTag != null) Destroy(staleTag.gameObject);
        }
    }

    /// <summary>掉落图标（框 + 图）整体缩放。2026-10-11 主人拍板缩 10%；【2026-10-29 主人拍板
    /// 「可能掉落的图标改大点」】回到预制体原始尺寸（=1）。槽位 pitch 60px，再大要动预制体间距。</summary>
    const float DropIconScale = 1f;

    /// <summary>
    /// 掉落图标/框的原始尺寸（每个节点第一次读到就记下）。
    /// 缩小走 sizeDelta 而不是 localScale —— 名字是图标框的子节点，用 localScale 会把名字一起缩掉。
    /// </summary>
    readonly Dictionary<int, Vector2> _dropIconBaseSize = new Dictionary<int, Vector2>();

    /// <summary>把掉落图标/框缩到 <see cref="DropIconScale"/>（按原始尺寸算，重复调用不会越缩越小）。</summary>
    void ApplyDropIconShrink(Transform t)
    {
        if (t == null) return;
        var rt = t as RectTransform;
        if (rt == null) return;
        int key = rt.GetInstanceID();
        Vector2 baseSize;
        if (!_dropIconBaseSize.TryGetValue(key, out baseSize))
        {
            baseSize = rt.sizeDelta;
            _dropIconBaseSize[key] = baseSize;
        }
        rt.sizeDelta = baseSize * DropIconScale;
    }

    /// <summary>徽记副本「可能掉落」最多展示 8 个（= 预制体槽数：6 职业一整轮 + 下一档 2 个）。</summary>
    const int BadgePreviewMax = 8;

    /// <summary>
    /// 徽记副本可掉档位，**按该难度实际掉率从高到低**排（槽位有限，先把最可能掉的摆出来）。
    /// 真源 = MercGrowInventory.GrantBadgeDungeonDrops 档位表，改那边概率这里必须同步：
    ///   普通(0) 普通 90 / 稀有 10 / 传奇 0
    ///   困难(1) 普通 55 / 稀有 40 / 传奇 5
    ///   噩梦(2) 普通 25 / 稀有 60 / 传奇 15
    /// 【2026-12-27 对齐】旧表按稀有度从高到低（稀有先普通后）+ 上限 5 → 普通难度只摆 5 个稀有徽记，
    /// 90% 实际掉的普通徽记一个都不显示、还漏一个职业；改为按概率降序 + 6 职业整轮。
    /// </summary>
    static MercRosterDefs.MercRarity[] BadgePreviewTiersByDropRate(int difficulty)
    {
        if (difficulty >= 2)
            return new[] { MercRosterDefs.MercRarity.Rare, MercRosterDefs.MercRarity.Common, MercRosterDefs.MercRarity.Legendary };
        if (difficulty == 1)
            return new[] { MercRosterDefs.MercRarity.Common, MercRosterDefs.MercRarity.Rare, MercRosterDefs.MercRarity.Legendary };
        return new[] { MercRosterDefs.MercRarity.Common, MercRosterDefs.MercRarity.Rare };
    }

    /// <summary>
    /// 关卡预览掉落（临时按章节规则）。待 <c>stage_preview_drop</c> 表接入后改读表。
    /// </summary>
    void CollectPreviewDrops(List<PreviewDropItem> outList)
    {
        outList.Clear();
        if (!IsModePlayable(_selectedMode)) return;
        if (IsActivityMode(_selectedMode))
        {
            // 【2026-10-23 拍板「活动副本一拆二」+ 2026-10-24 加卷轴】
            // 金币横条→金币；
            // 卷轴横条→按所选难度预览（2026-10-24 主人拍板：普通=普通卷3-5 / 困难=普通3-5+高级0-1 / 噩梦=高级1-3 只掉高级）
            if (_selectedActivityKind == ActivityDungeonKind.Badge)
            {
                // 【2026-11-10】徽记本「可能掉落」按真实掉落池列：真源 = MercGrowInventory.GrantBadgeDungeonDrops
                // （6 职业等权 × 普通/稀有/传奇，档位概率随难度）。
                // 【2026-12-27 对齐】档位按实际掉率降序（见 BadgePreviewTiersByDropRate），
                // 职业照 BadgeJobKeys 顺序：先列满最可能档的 6 职业，有空位再列下一档，最多 8 个槽。
                var tiers = BadgePreviewTiersByDropRate(Mathf.Clamp(_selectedDiff, 0, 2));
                string[] jobs = MercGrowInventory.BadgeJobKeys;
                for (int t = 0; t < tiers.Length && outList.Count < BadgePreviewMax; t++)
                    for (int j = 0; j < jobs.Length && outList.Count < BadgePreviewMax; j++)
                        outList.Add(new PreviewDropItem(PreviewDropKind.Badge, jobs[j], tiers[t]));
            }
            else if (_selectedActivityKind == ActivityDungeonKind.Gift)
                outList.Add(PreviewDropKind.Gift);   // 礼物副本：随机好感礼物，难度越高数量越多（2/3/4）
            else if (_selectedActivityKind == ActivityDungeonKind.Scroll)
            {
                if (_selectedDiff >= 2)
                    outList.Add(PreviewDropKind.ScrollLegendary);   // 噩梦：只掉高级
                else
                {
                    outList.Add(PreviewDropKind.ScrollCommon);      // 普通/困难：都掉普通 3~5
                    if (_selectedDiff >= 1)
                        outList.Add(PreviewDropKind.ScrollLegendary);   // 困难：追加高级 0~1
                }
            }
            else
                outList.Add(PreviewDropKind.Gold);
            return;
        }
        // 【2026-12-27 对齐真源 BattleManager.SettleEndlessStageClear】
        // 旧清单里的「抽奖币」在 12-16 已随局内抽奖整体下线（SlotMachineDefs.RUN_DRAFT_ENABLED=false，
        // 裂隙改每层固定免费抽、不再发币）→ 不能再当掉落展示。
        // 按实际每层结算列可掉产出：金币（每层宝箱/首通/复刷）、天赋石（10 层 BOSS 首通）、
        // 钻石（10 层 BOSS 存档层）、普通招募卷（每 10 层固定宝箱）、高级招募卷（50 层起每 10 层加发）、
        // 职业徽记（每 5 层精英，6 职业轮换、档位随轮次升，取下一次精英层的真源职业/档位）。
        if (IsEndlessMode(_selectedMode))
        {
            outList.Add(PreviewDropKind.Gold);
            outList.Add(PreviewDropKind.TalentStone);
            outList.Add(PreviewDropKind.Diamond);
            outList.Add(PreviewDropKind.ScrollCommon);
            outList.Add(PreviewDropKind.ScrollLegendary);
            int eliteStage = Mathf.Max(1, EndlessRiftRules.StartStage());
            for (int guard = 0; guard < 12 && !GameConfig.IsEndlessEliteStage(eliteStage); guard++) eliteStage++;
            GameConfig.EndlessEliteBadge(eliteStage, out string badgeJob, out string badgeTier);
            outList.Add(new PreviewDropItem(PreviewDropKind.Badge, badgeJob, ParseTier(badgeTier)));
            return;
        }
        // 【2026-12-26 主人拍板「掉落道具是不是也没有绑定数据」】主线「可能掉落」改读 stage_drop.csv 真源
        // （与 MercGrowInventory.GrantStageDrops / BattleManager.GrantStageGrowDrops 同一张表），
        // 按当前章 + 当前关型（Normal / Elite / Boss）列出 rate>0 的可掉种类：徽记 / 本命碎片 / 分解材料。
        // 不再按章节硬编码金币 / 天赋石 / 卷轴——那些是战斗结算或 Boss 概率掉落，不是 stage_drop 表内容。
        int chapterTotal = ChapterSubTotal(_selectedChapter, SaveSystem.Instance?.Data);
        int cur = FirstUnclearedStage(_selectedChapter, chapterTotal, SaveSystem.Instance?.Data, _selectedDiff);
        int stageIdx0 = Mathf.Clamp(cur - 1, 0, Mathf.Max(0, chapterTotal - 1));
        // 关型只取确定性判定（BossKindOfStage）；关 3/8 的精英是战斗内概率掷骰，预览不跟着随机闪，
        // 且 Normal 行已覆盖本章主产徽记 / 碎片 / 分解材料，稳定不跳变。
        string stageType = ActProgressionDefs.BossKindOfStage(stageIdx0) != 0 ? "Boss" : "Normal";
        var rows = StageDropTable.GetPreviewDrops(_selectedChapter, stageType);
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (r.type == StageDropTable.DropType.Badge)
                outList.Add(new PreviewDropItem(PreviewDropKind.Badge, r.jobKey, ParseTier(r.tier)));
            else if (r.type == StageDropTable.DropType.Fragment)
                outList.Add(new PreviewDropItem(PreviewDropKind.Fragment, null, ParseTier(r.tier)));
            else if (r.type == StageDropTable.DropType.Item)
                outList.Add(PreviewDropKind.DecomposeMat);   // 当前 stage_drop.csv 的 Item 只有 item_mat_decompose
        }
    }

    /// <summary>stage_drop.csv 档位中文 → 徽记/碎片稀有度。</summary>
    static MercRosterDefs.MercRarity ParseTier(string tier)
    {
        if (string.IsNullOrEmpty(tier)) return MercRosterDefs.MercRarity.Common;
        if (tier == "传奇") return MercRosterDefs.MercRarity.Legendary;
        if (tier == "稀有") return MercRosterDefs.MercRarity.Rare;
        return MercRosterDefs.MercRarity.Common;
    }

    Sprite LoadPreviewDropSprite(PreviewDropItem item)
    {
        switch (item.Kind)
        {
            case PreviewDropKind.Gold:
                return LoadGoldDropSprite();
            case PreviewDropKind.DraftCoin:
                return LoadDraftCoinDropSprite();
            case PreviewDropKind.TalentStone:
                return LoadTalentDropSprite();
            case PreviewDropKind.Diamond:
                // 无限裂隙 10 层 BOSS 存档层钻石：与结算/奖励弹窗同源（StageClearRewardDirector/邮件）
                return CommonIconSprites.Load("icon_diamond_blue");
            case PreviewDropKind.ScrollCommon:
                return LoadScrollDropSprite(MercRosterDefs.MercRarity.Common);
            case PreviewDropKind.ScrollRare:
                return LoadScrollDropSprite(MercRosterDefs.MercRarity.Rare);
            case PreviewDropKind.ScrollLegendary:
                return LoadScrollDropSprite(MercRosterDefs.MercRarity.Legendary);
            case PreviewDropKind.Badge:
                return MercGrowSprites.LoadJobBadge(item.BadgeJobKey, item.BadgeRarity);
            case PreviewDropKind.Gift:
                // 礼物副本掉落预览：拿礼物图组里的面包当代表图（随机礼物池见 MercFavorDefs.Gifts）
                return Resources.Load<Sprite>("UI/Art/礼物/32px-item301");
            case PreviewDropKind.Fragment:
                // 主线 stage_drop.csv 本命碎片底版：按档位（普通/稀有/传奇碎片），与 MercGrowUI 同源
                return MercGrowSprites.LoadFragmentBase(item.BadgeRarity);
            case PreviewDropKind.DecomposeMat:
                // 主线 stage_drop.csv 分解材料 item_mat_decompose，与邮件/奖励弹窗同源
                return CommonIconSprites.Load("icon_decompose_mat");
            default:
                return null;
        }
    }

    struct DropSlot
    {
        public Transform kuang;
        public Transform icon;
    }

    const string CommonDropArtRoot = "Assets/Art/UI/Icons/Common/";
    const string CommonDropResourcesPath = "UI/Icons/Common/";

    /// <summary>
    /// 可能掉落图标：优先 Resources/UI/Icons/Common，编辑器回退 Art/UI/Icons/Common。
    /// </summary>
    static Sprite LoadCommonDropIcon(string fileNameWithoutExt)
    {
        if (string.IsNullOrEmpty(fileNameWithoutExt)) return null;

        string resPath = CommonDropResourcesPath + fileNameWithoutExt;
        var sp = Resources.Load<Sprite>(resPath);
        if (sp != null) return sp;

        var all = Resources.LoadAll<Sprite>(resPath);
        if (all != null && all.Length > 0)
        {
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].name == fileNameWithoutExt)
                    return all[i];
            }
            return all[0];
        }

        var tex = Resources.Load<Texture2D>(resPath);
        if (tex != null)
        {
            var made = Sprite.Create(
                tex,
                new Rect(0f, 0f, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                100f);
            made.name = fileNameWithoutExt;
            return made;
        }

#if UNITY_EDITOR
        // 2026-09-28 主人拍板：编辑器不再回退美术源目录/AssetDatabase，缺图直接露白框。
        if (DeviceParity.EditorFallbackEnabled)
        {
            string assetPath = CommonDropArtRoot + fileNameWithoutExt + ".png";
            var ed = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (ed != null) return ed;
            var edAll = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            if (edAll != null)
            {
                for (int i = 0; i < edAll.Length; i++)
                {
                    if (edAll[i] is Sprite spEd) return spEd;
                }
            }
            var edTex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (edTex != null)
            {
                var made = Sprite.Create(
                    edTex,
                    new Rect(0f, 0f, edTex.width, edTex.height),
                    new Vector2(0.5f, 0.5f),
                    100f);
                made.name = fileNameWithoutExt;
                return made;
            }
        }
#endif
        return null;
    }

    /// <summary>
    /// 【2026-12-27 对齐】通用图标先走 CommonIconSprites 新图（UI/Art/Icons/Common，与主界面/结算
    /// 奖励弹窗同源），旧 UI/Icons/Common 是 10-04 老图（金币/天赋石与新版像素不同）→ 只作缺图回退。
    /// </summary>
    static Sprite LoadCommonDropIconPreferNew(string fileNameWithoutExt)
        => CommonIconSprites.Load(fileNameWithoutExt) ?? LoadCommonDropIcon(fileNameWithoutExt);

    Sprite LoadGoldDropSprite()
    {
        if (_goldDropSprite != null) return _goldDropSprite;
        return _goldDropSprite = LoadCommonDropIconPreferNew("icon_gold");
    }

    Sprite LoadDraftCoinDropSprite()
    {
        if (_draftCoinDropSprite != null) return _draftCoinDropSprite;
        return _draftCoinDropSprite = LoadCommonDropIconPreferNew("icon_draft_coin");
    }

    Sprite LoadTalentDropSprite()
    {
        if (_talentDropSprite != null) return _talentDropSprite;
        return _talentDropSprite = LoadCommonDropIconPreferNew("icon_talent_stone");
    }

    Sprite LoadScrollDropSprite(MercRosterDefs.MercRarity rarity)
    {
        // Common 目录仅一张雇佣卷轴，各稀有度共用；传奇（高级招募卷轴）优先用主人 2026-10-17 放入的新图
        if (rarity == MercRosterDefs.MercRarity.Legendary)
        {
            if (_scrollLegendarySprite != null) return _scrollLegendarySprite;
            // 主人 2026-10-17 放入的高级招募卷轴新图（在 Resources/Art/ 下，路径不同，直接加载）
            var adv = Resources.Load<Sprite>("UI/Art/Icons/Common/高级招募卷轴");
            return _scrollLegendarySprite = adv != null ? adv : LoadCommonDropIconPreferNew("icon_hire_scroll");
        }
        if (rarity == MercRosterDefs.MercRarity.Rare)
        {
            if (_scrollRareSprite != null) return _scrollRareSprite;
            return _scrollRareSprite = LoadCommonDropIconPreferNew("icon_hire_scroll");
        }
        if (_scrollCommonSprite != null) return _scrollCommonSprite;
        return _scrollCommonSprite = LoadCommonDropIconPreferNew("icon_hire_scroll");
    }

    Sprite LoadStaminaIconSprite()
    {
        if (_staminaIconSprite != null) return _staminaIconSprite;
        Transform hall = GuildHallUI.Instance != null ? GuildHallUI.Instance.transform : null;
        if (hall != null)
        {
            Transform staminaPanel = TownSharedChrome.FindDeep(hall, "体力Panel");
            if (staminaPanel != null)
            {
                Transform coin = staminaPanel.Find("CoinIcon");
                if (coin != null)
                {
                    var img = coin.GetComponent<Image>();
                    if (img != null && img.sprite != null)
                        return _staminaIconSprite = img.sprite;
                }
            }
        }
        // 主人 2026-10-17 放入的体力新图（Resources/Art/ 下，路径与 Art 源不同）
        _staminaIconSprite = Resources.Load<Sprite>("UI/Art/Icons/Common/icon_stamina");
        return _staminaIconSprite;
    }
}
