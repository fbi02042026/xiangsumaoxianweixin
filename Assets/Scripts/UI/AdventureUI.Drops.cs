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

    /// <summary>掉落图标（框 + 图）整体缩放。【2026-12-27 主人「图标可以小点」】1 → 0.8，
    /// 60px 槽位缩成 48px、槽间留 12px 空隙；按原始尺寸算，重复调用不会越缩越小。</summary>
    const float DropIconScale = 0.8f;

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
    /// 关卡预览掉落（临时按章节规则）。待 <c>stage_preview_drop</c> 表接入后改读表。
    /// </summary>
    void CollectPreviewDrops(List<PreviewDropItem> outList)
    {
        outList.Clear();
        if (!IsModePlayable(_selectedMode)) return;
        if (IsActivityMode(_selectedMode))
        {
            // 【2026-12-27 口径·单一真源】活动副本「可能掉落」改读 activity_drop.csv
            // （与 MercGrowInventory.GrantBadge/Scroll/GiftDungeonDrops 实际发放同一张表），
            // 不再写死档位概率 / 难度分支。改表即改预览。
            int diff = Mathf.Clamp(_selectedDiff, 0, 2);
            string diffKey = diff.ToString();
            if (_selectedActivityKind == ActivityDungeonKind.Badge)
            {
                // 徽记本：该难度 Badge 行按掉率降序（槽位有限，先把最可能掉的摆出来）→ 职业照 BadgeJobKeys
                // 顺序：先列满最可能档的 6 职业，有空位再列下一档，最多 8 个槽。
                var tierRows = ActivityDropTable.FindAll(ActivityDropTable.ModeBadgeDungeon, diffKey, ActivityDropTable.DropKind.Badge);
                tierRows.Sort((a, b) => b.rate.CompareTo(a.rate));
                string[] jobs = MercGrowInventory.BadgeJobKeys;
                for (int t = 0; t < tierRows.Count && outList.Count < BadgePreviewMax; t++)
                {
                    var rarity = ParseTier(tierRows[t].param);
                    for (int j = 0; j < jobs.Length && outList.Count < BadgePreviewMax; j++)
                        outList.Add(new PreviewDropItem(PreviewDropKind.Badge, jobs[j], rarity));
                }
            }
            else if (_selectedActivityKind == ActivityDungeonKind.Gift)
            {
                if (ActivityDropTable.Find(ActivityDropTable.ModeGiftDungeon, diffKey, ActivityDropTable.DropKind.Gift) != null)
                    outList.Add(PreviewDropKind.Gift);
            }
            else if (_selectedActivityKind == ActivityDungeonKind.Scroll)
            {
                // 按表里该难度实际有的卷轴行显示（countMax=0 的行视为不掉）
                var commonRow = ActivityDropTable.Find(ActivityDropTable.ModeScrollDungeon, diffKey, ActivityDropTable.DropKind.ScrollCommon);
                var advRow = ActivityDropTable.Find(ActivityDropTable.ModeScrollDungeon, diffKey, ActivityDropTable.DropKind.ScrollLegendary);
                if (commonRow != null && commonRow.rate > 0f && commonRow.countMax > 0)
                    outList.Add(PreviewDropKind.ScrollCommon);
                if (advRow != null && advRow.rate > 0f && advRow.countMax > 0)
                    outList.Add(PreviewDropKind.ScrollLegendary);
            }
            else
            {
                if (ActivityDropTable.Find(ActivityDropTable.ModeGoldDungeon, diffKey, ActivityDropTable.DropKind.Gold) != null)
                    outList.Add(PreviewDropKind.Gold);
            }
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
        // 【2026-12-27 口径·单一真源】主线「可能掉落」＝当前关真实产出：
        // · 金币 / 经验：全章全关固定（金额见 StageGoldDefs / LevelSystem），恒排最前
        // · 钻石 / 天赋石 / 招募卷轴：全部读 stage_drop_rule.csv（与 BattleManager 实际发放同一张表，
        //   按表内行顺序列出 showInPreview=1 的项）—— 第 1 章整章无行 → 只剩金币、经验；
        //   改哪章掉什么只改表，不再写死章节判断
        // · 佣兵徽记：读 stage_drop.csv 的 Elite / Boss 行（Normal 行 rate=0），占剩余槽位（满 8 截断）
        // 本命碎片不走关卡掉落（只由三选一佣兵 / 邮件等发放）；分解材料等所有材料一律不进预览、也不在关卡掉落表产出。
        int chapterTotal = ChapterSubTotal(_selectedChapter, SaveSystem.Instance?.Data);
        int cur = FirstUnclearedStage(_selectedChapter, chapterTotal, SaveSystem.Instance?.Data, _selectedDiff);
        int stageIdx0 = Mathf.Clamp(cur - 1, 0, Mathf.Max(0, chapterTotal - 1));
        // 关型按位置取确定性判定（关 3/8 精英、关 5/10 Boss，与 ActProgressionDefs.TypeOfStage 同口径）；
        // 关 3/8 的精英是战斗内概率掷骰，预览按「可能」列全，不随刷新闪变。
        bool isBossStage = ActProgressionDefs.BossKindOfStage(stageIdx0) != 0;
        bool isEliteSlot = stageIdx0 == 2 || stageIdx0 == 7;
        string stageType = isBossStage ? "Boss" : isEliteSlot ? "Elite" : "Normal";
        outList.Add(PreviewDropKind.Gold);
        outList.Add(PreviewDropKind.Exp);
        var ruleList = StageDropRuleTable.GetPreviewRules(_selectedChapter, stageType);
        for (int i = 0; i < ruleList.Count && outList.Count < 8; i++)
        {
            switch (ruleList[i].kind)
            {
                case StageDropRuleTable.DropKind.Diamond: outList.Add(PreviewDropKind.Diamond); break;
                case StageDropRuleTable.DropKind.TalentStone: outList.Add(PreviewDropKind.TalentStone); break;
                case StageDropRuleTable.DropKind.ScrollCommon: outList.Add(PreviewDropKind.ScrollCommon); break;
                case StageDropRuleTable.DropKind.ScrollLegendary: outList.Add(PreviewDropKind.ScrollLegendary); break;
                case StageDropRuleTable.DropKind.EnchantStone:
                    // 【2026-12-29 主人拍板「按功能开放才会掉落」】洗炼未开放前预览不列洗练石（与 EnchantStoneSource 同源）
                    if (FeatureUnlock.RefineOpen(SaveSystem.Instance?.Data)) outList.Add(PreviewDropKind.EnchantStone);
                    break;
            }
        }
        var rows = StageDropTable.GetPreviewDrops(_selectedChapter, stageType);
        for (int i = 0; i < rows.Count && outList.Count < 8; i++)
        {
            if (rows[i].type == StageDropTable.DropType.Badge)
                outList.Add(new PreviewDropItem(PreviewDropKind.Badge, rows[i].jobKey, ParseTier(rows[i].tier)));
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
            case PreviewDropKind.Exp:
                // 与结算「获得经验 +N」同源（BattleSettlementUI.cs:479）
                return CommonIconSprites.Load("exp");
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
            case PreviewDropKind.EnchantStone:
                // 洗练石：与 MailDetailUI / DailyLoginUI 同源（蓝晶体带锤 icon_weapon_enhance）
                return CommonIconSprites.Load("icon_weapon_enhance");
            case PreviewDropKind.Badge:
                return MercGrowSprites.LoadJobBadge(item.BadgeJobKey, item.BadgeRarity);
            case PreviewDropKind.Gift:
                // 礼物副本掉落预览：拿礼物图组里的面包当代表图（随机礼物池见 MercFavorDefs.Gifts）
                return Resources.Load<Sprite>("UI/Art/礼物/32px-item301");
            case PreviewDropKind.Fragment:
                // 【2026-12-27 修「第4个碎片为什么没有头像」】旧版只贴通用碎片底版（白色齿轮状）；
                // 与货币店碎片商品同口径：优先显示该职业代表佣兵头像，缺图才退回底版。
                return LoadFragmentPreviewSprite(item);
            default:
                return null;
        }
    }

    /// <summary>碎片预览头像：按 csv 职业短名找该职业首位佣兵，取 MercPortraitSprites 统一出口。</summary>
    static Sprite LoadFragmentPreviewSprite(PreviewDropItem item)
    {
        string jobName = StageDropTable.MapShortJob(item.BadgeJobKey);
        var all = MercRosterDefs.All;
        Sprite fallback = null;
        for (int i = 0; i < all.Count; i++)
        {
            var def = all[i];
            if (!string.IsNullOrEmpty(jobName) &&
                !def.JobName.Equals(jobName, StringComparison.Ordinal) &&
                !def.JobName.Contains(jobName)) continue;
            if (fallback == null) fallback = MercGrowSprites.LoadFragmentBase(def.Rarity);
            var head = MercPortraitSprites.GetHead(def.HireId);
            if (head != null) return head;
        }
        return fallback ?? MercGrowSprites.LoadFragmentBase(item.BadgeRarity);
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
