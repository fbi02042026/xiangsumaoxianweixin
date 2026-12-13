using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 内容填充：阵亡护符提示、星级居中、卡面与技能文案填充，以及 SetText/SetActive 小工具。
/// 【2026-10-23 主人拍板】原 MercObtainPopupUI.cs 已 929 行（项目约定 >600 行必须拆），
/// 按职责切成 4 个 partial，本文件是其中之一。代码为原样搬运，逻辑未改。
/// </summary>
public partial class MercObtainPopupUI : MonoBehaviour
{
    /// <summary>
    /// 【2026-11-13 主人拍板「没有重生护符这个道具了」】护符提示行整体下线：
    /// 不再运行时建「icon + ×N」节点、不再读 item_revive_charm（表行已删）。
    /// 方法签名保留供 Binding / ShowFallenFromEntry 旧调用点编译（空实现）。
    /// </summary>
    void EnsureReviveCharmHint()
    {
        _reviveCharmHint = null;
        _reviveCharmCount = null;
    }

    /// <summary>阵亡复活模式已下线（护符无来源），保留空实现供旧调用点。</summary>
    void ApplyFallenCharm()
    {
    }

    // ============================================================
    // 内容填充（只填数据，不碰排版）
    // ============================================================

    /// <summary>
    /// 【2026-10-14 主人拍板】亮 1 / 2 / 3 颗星都让整组居中：
    /// 以「满星 3 颗」的包围盒中心为基准（预制体的设计居中态），
    /// 亮 star 颗时把整组从原始位置平移 (基准中心 − star 颗组中心)。
    /// 每次都从 _starBasePos 出发重算，反复开弹窗不会累积偏移。
    /// </summary>
    void CenterActiveStars(int star)
    {
        if (_stars == null || _starBasePos == null) return;
        for (int i = 0; i < MaxStarNodes; i++)
            if (_stars[i] == null || _stars[i].GetComponent<RectTransform>() == null) return; // 结构缺失就不动，交给上面的 LogError

        Vector2 bMin = _starBasePos[0], bMax = _starBasePos[0];
        for (int i = 1; i < MaxStarNodes; i++)
        {
            bMin = Vector2.Min(bMin, _starBasePos[i]);
            bMax = Vector2.Max(bMax, _starBasePos[i]);
        }
        Vector2 baseCenter = (bMin + bMax) * 0.5f;

        Vector2 cMin = _starBasePos[0], cMax = _starBasePos[0];
        for (int i = 1; i < star; i++)
        {
            cMin = Vector2.Min(cMin, _starBasePos[i]);
            cMax = Vector2.Max(cMax, _starBasePos[i]);
        }
        Vector2 delta = baseCenter - (cMin + cMax) * 0.5f;

        for (int i = 0; i < MaxStarNodes; i++)
        {
            var rt = _stars[i].GetComponent<RectTransform>();
            rt.anchoredPosition = _starBasePos[i] + delta;
        }
    }

    /// <summary>
    /// 填内容。<paramref name="owned"/>=
    /// 【2026-11-14 主人拍板】该佣兵是否已获得：未获得（佣兵池图鉴预览）立绘全黑，
    /// 与佣兵池未获得列表卡同口径；已拥有/抽中/战斗头像/招募购买等入口走默认 true，外观不变。
    /// </summary>
    bool Fill(DraftCard card, bool owned = true)
    {
        if (_root == null)
        {
            Debug.LogError("[MercObtainPopup] 预制体缺少 Root 节点，本次获得佣兵弹窗跳过（onClosed 已回调，不卡抽奖）");
            return false;
        }

        // 1) 佣兵数据：HireId 优先，AssetId 兜底（旧档卡面两种填法都有过）
        bool ok = MercRosterDefs.TryGetByHireId(card.HireId, out var def);
        if (!ok) ok = MercRosterDefs.TryGetByAssetId(card.Id, out def);
        if (!ok)
        {
            Debug.LogError("[MercObtainPopup] 佣兵数据缺失：HireId=" + card.HireId + " Id=" + card.Id);
            return false;
        }

        // 2) 立绘（LoadPortrait 内部已 LogError，不重复刷屏）
        string hireId = string.IsNullOrEmpty(card.HireId) ? def.HireId : card.HireId;
        // 【2026-10-22 主人拍板】记下当前佣兵 hireId 并刷「进阶」钮显隐（已拥有才显示，见 ApplyAscendButton）
        _curHireId = hireId;
        // 【2026-11-26 主人拍板·彻底隔离】等级取<b>调用方传入的 card.MercLevel</b>，本弹窗不自己查：
        //   · 战斗内入口（BattleUI.CharacterBar 点头像）传本局等级 → 显示战斗等级；
        //   · 战斗外入口（酒馆招募 / 佣兵池详情）传存档等级 → 显示局外等级。
        // 这样同一个 DDOL 弹窗两套场景各显示各的，战斗等级不外溢到局外（反之亦然）。
        int savedLevel = Mathf.Max(1, card.MercLevel);
        ApplyAscendButton();
        var sp = MercJoinBannerUI.LoadPortrait(hireId);
        if (_icon == null)
            Debug.LogError("[MercObtainPopup] 缺少节点 Panel/zuo/Iconmask/Icon（立绘不显示）");
        else
        {
            _icon.sprite = sp;                 // sp 为 null 时清掉，不留上一次的图
            _icon.enabled = sp != null;
            // 【2026-11-14 主人拍板】未获得的佣兵打开详情，立绘也要全黑（与佣兵池未获得卡同口径：
            // 纯黑 Color.black，不挂材质）。本弹窗 DDOL 单例复用，每次 Fill 显式重设，
            // 已拥有一律复位纯白（预制体 authored 色就是 1,1,1,1），不残留上一次的黑色。
            _icon.color = owned ? Color.white : Color.black;
            MercRarityFx.ApplyPortraitShine(_icon, hireId);   // 【2026-11-05】传奇佣兵立绘金色流光（DDOL 复用，每次 Fill 复位）
        }

        // 3) 名字：要名字不要代号；仍为空 → 报出来，不静默显示空白
        string mercName = string.IsNullOrEmpty(def.Name) ? def.Nickname : def.Name;
        if (string.IsNullOrEmpty(mercName))
            Debug.LogError("[MercObtainPopup] 佣兵名字为空：HireId=" + def.HireId);
        SetText(_nameText, "Panel/zuo/namebg/Name", mercName);
        // 【2026-10-19 主人拍板】名字颜色随稀有度（RarityPalette 唯一配色表）：
        // 与下方名字底牌/卡框同一 def.Rarity 口径，色档与底牌图档同源不穿帮
        if (_nameText != null) _nameText.color = RarityPalette.Get(def.Rarity);

        // 3.2)【2026-10-18 主人拍板】名字底牌按稀有度换三档图（与佣兵池列表卡同口径，
        // 唯一入口 MercHireSession.LoadTavernNamePlate；取不到报错不静默）
        if (_nameBg == null)
            Debug.LogError("[MercObtainPopup] 缺少节点 Panel/zuo/namebg（名字底牌不随稀有度变化）");
        else
        {
            var plate = MercHireSession.LoadTavernNamePlate(def.Rarity);
            if (plate != null)
            {
                _nameBg.sprite = plate;
                _nameBg.type = Image.Type.Sliced;
                _nameBg.color = Color.white;
            }
            else
                Debug.LogError("[MercObtainPopup] 取不到稀有度名字底牌图：HireId=" + def.HireId
                    + " Rarity=" + def.Rarity);
        }

        // 3.3)【2026-10-18 主人拍板】立绘卡框（头像框）也随稀有度换三档图 —— 与名字底牌同一套
        // （同目录 Art/UI/Tavern/酒馆头像/，同佣兵池列表卡口径 LoadTavernCardFrame）。
        // 旧态只有名字底牌换、卡框是静态图 → 稀有佣兵「蓝名字框 + 灰卡框」不一致（主人报）。
        if (_zuoImg == null)
            Debug.LogError("[MercObtainPopup] 缺少节点 Panel/zuo（立绘卡框不随稀有度变化）");
        else
        {
            var cardFrame = MercHireSession.LoadTavernCardFrame(def.Rarity);
            if (cardFrame != null)
            {
                _zuoImg.sprite = cardFrame;
                _zuoImg.type = Image.Type.Sliced;
                _zuoImg.color = Color.white;
            }
            else
                Debug.LogError("[MercObtainPopup] 取不到稀有度卡框图：HireId=" + def.HireId
                    + " Rarity=" + def.Rarity);
        }

        // 3.5) Role 四分类图标：CombatBadge（自带 WarnOnce），取不到隐藏节点（T6）
        if (_role == null)
            Debug.LogError("[MercObtainPopup] 缺少节点 Panel/zuo/Role（四分类图标不显示）");
        else
        {
            var roleSp = JobIconResolver.CombatBadge(def.JobName);
            _role.sprite = roleSp;
            _role.enabled = roleSp != null;
            // 【2026-10-19 主人拍板】职业徽章素材原生 42×50，显示不许改变图片大小：
            // 节点尺寸跟随精灵原生宽高，不开 preserveAspect（那会按节点框改显示尺寸）
            if (roleSp != null)
            {
                _role.rectTransform.sizeDelta = new Vector2(roleSp.rect.width, roleSp.rect.height);
                _role.preserveAspect = false;
            }
        }

        // 4) 数值：生命/攻击/防御 = **最终战斗属性**（等级基底 × 局外星 × 养成资质），
        // 【2026-11-25 主人拍板「升星对战斗内有等级的属性不要算错或漏算」】
        // 唯一出口 = PowerCalc.TryMercFinalStats（与 Mercenary.SetupAttributes、MercPowerOf 同一套乘区）：
        // 旧写法只拿 ApplyCombatStats 的裸基底，升星/养成在这个框里看起来完全没生效，
        // 而旁边的战斗力却又算了星级 —— 同一个弹窗两个口径，必须是同一个数。
        // 不含局内 tempBuffs（石像赐福）：那是战斗实时层，面板不显示。
        float hp = 0f, atk = 0f, defVal = 0f, atkSpd = 0f, move = 0f, range = 0f;
        if (!PowerCalc.TryMercFinalStats(card.HireId, def.AssetId, savedLevel,
                out hp, out atk, out defVal, out _, out atkSpd, out move, out range))
        {
            // 花名册缺行属数据错误 → 报出来（不静默显示 0 当正常），数值按 0 显示
            Debug.LogError("[MercObtainPopup] 取不到佣兵最终属性（花名册缺行）：HireId=" + card.HireId
                + " AssetId=" + def.AssetId + " Lv" + savedLevel);
        }
        SetText(_attrHp, "Panel/you/AttrPanel/AttrHpRoot/AttrHp", Mathf.RoundToInt(hp).ToString());
        // 法术型佣兵：攻击/防御两行换成「法术攻击/法术防御」（数值同源，只换标签）
        bool magic = Mercenary.UsesMagicAttack(def.AssetId);
        SetActive(_attrAtkRoot, "Panel/you/AttrPanel/AttrAtkRoot", !magic);
        SetText(_attrAtk, "Panel/you/AttrPanel/AttrAtkRoot/AttrAtk", Mathf.RoundToInt(atk).ToString());
        SetActive(_attrMagicAtkRoot, "Panel/you/AttrPanel/AttrMagicAtkRoot", magic);
        SetText(_attrMagicAtk, "Panel/you/AttrPanel/AttrMagicAtkRoot/AttrMagicAtk", Mathf.RoundToInt(atk).ToString());
        SetActive(_attrDefRoot, "Panel/you/AttrPanel/AttrDefRoot", !magic);
        SetText(_attrDef, "Panel/you/AttrPanel/AttrDefRoot/AttrDef", Mathf.RoundToInt(defVal).ToString());
        SetActive(_attrMagicDefRoot, "Panel/you/AttrPanel/AttrMagicDefRoot", magic);
        SetText(_attrMagicDef, "Panel/you/AttrPanel/AttrMagicDefRoot/AttrMagicDef", Mathf.RoundToInt(defVal).ToString());
        // 速度 = 移动速度（主人 2026-10-14 口径）
        // 【2026-10-24 主人拍板】速度显示不用小数：原值 ×100 取整（0.85 → 85），只改显示口径，战斗数值不动。
        SetActive(_attrSpdRoot, "Panel/you/AttrPanel/AttrSpdRoot", true);
        SetText(_attrSpd, "Panel/you/AttrPanel/AttrSpdRoot/AttrSpd", Mathf.RoundToInt(move * 100f).ToString());
        // 暴击 = 本项目基础值（未计入星级/装备成长）；0.05 这类小数按百分比显示
        SetActive(_attrCritRoot, "Panel/you/AttrPanel/AttrCritRoot", true);
        float crit = GameConfig.BASE_CRIT_RATE;
        if (crit <= 1.5f) crit *= 100f;
        SetText(_attrCrit, "Panel/you/AttrPanel/AttrCritRoot/AttrCrit", crit.ToString("0.#") + "%");

        // 4.5)【2026-11-18 主人需求】左上角战斗力：与上面属性行同源（等级 = card.MercLevel、星级 = 局外星），
        //      数值口径见 PowerCalc.MercPowerOf（角色属性 × 星级乘区 × 养成资质）。
        //      该值同时原样计入本局总战力（RunLoadout.TotalPower），面板与总战力是同一个数字。
        //      战斗内入口（点头像看详情）同样显示 —— 与属性行口径一致，不另设分支。
        MercPowerBadge.Paint(_powerTitle, _powerDigits,
            PowerCalc.MercPowerOf(hireId, def.AssetId, savedLevel));

        // 5) 星星（4 个满星节点，2026-11-30 起上限 4 星；第 4 颗由主人补 prefab）。
        //    【2026-10-24 主人拍板 / 11-30 档位后移】星级显示统一 = 已拥有的局外星级（MercStarSystem.OutStarOf，
        //    唯一出口）：首次获得 1 星（亮 1 颗）；招募候选 / 战斗头像详情 / 复活框同口径。
        //    局内 star（1~5）体系不动 —— card.Star 是局内战力口径，不再用于显示。
        int outStar = MercStarSystem.OutStarOf(hireId);
        if (outStar < 0) outStar = 1;   // 非花名册（Fill 上方已保证能查到 def，理论到不了）按 1 星显示
        int star = Mathf.Clamp(outStar, 1, MaxStarNodes);
        for (int i = 0; i < _stars.Length; i++)
            if (_stars[i] != null) _stars[i].SetActive(i < star);
        CenterActiveStars(star);

        // 5.5) 等级 LvX：真源 = 调用方传入的 card.MercLevel（战斗内传本局等级、战斗外传存档等级）；
        //      美术节点 = Panel/zuo/LV，本弹窗不自己查等级表。
        FillLevel(savedLevel);

        // 6) 技能：【2026-11-25 主人拍板】没有主动技不再藏整栏，「无技能」写在下行技能信息位；有则填名字/简介/图标
        FillSkill(def.ActiveSkillId);

        // 7)【2026-12-06 主人改预制体】羁绊页：两个队友头像（拥有=亮/没有=灰）+ 羁绊队名 + 主动/被动；
        //    野队 / 不在小队写「无羁绊队伍」。数据真源 MercSquadDefs + SquadBondDefs（见 .Bond.cs）。
        ApplyBondPage(hireId);
        return true;
    }

    /// <summary>
    /// 技能栏填充（Fill 与酒馆招募入口共用）：【2026-11-25 主人拍板】skillId 为空时整栏仍显示、
    /// 下行技能信息位写「无技能」（主人 09:12 拍板要往下，介绍行 y=-15.9），名字与图标留空；
    /// 表里查不到属数据错误，仍整栏隐藏并报错；有则填名字/简介/图标。
    /// </summary>
    void FillSkill(string skillId)
    {
        if (string.IsNullOrEmpty(skillId))
        {
            SetActive(_skillRoot, "Panel/you/Skill", true);
            SetText(_skillName, "Panel/you/Skill/SkillName", "");
            SetText(_skillInfo, "Panel/you/Skill/Skillxinxi", "无技能");
            if (_skillIcon != null)
            {
                _skillIcon.sprite = null;
                _skillIcon.enabled = false;
            }
            return;
        }
        if (MercSkillTable.TryGet(skillId, out var row))
        {
            SetActive(_skillRoot, "Panel/you/Skill", true);
            SetText(_skillName, "Panel/you/Skill/SkillName", row.DisplayName ?? "");
            SetText(_skillInfo, "Panel/you/Skill/Skillxinxi", row.RecruitDesc ?? "");
            var si = MercSkillTable.LoadIcon(skillId);
            if (_skillIcon == null)
                Debug.LogError("[MercObtainPopup] 缺少节点 Panel/you/Skill/SkillIcon（技能图标不显示）");
            else
            {
                _skillIcon.sprite = si;
                _skillIcon.enabled = si != null;
            }
            if (si == null) Debug.LogError("[MercObtainPopup] 取不到佣兵技能图标 " + skillId);
        }
        else
        {
            Debug.LogError("[MercObtainPopup] 佣兵技能表查不到 " + skillId);
            SetActive(_skillRoot, "Panel/you/Skill", false);
        }
    }

    // ============================================================
    // 酒馆招募购买模式（2026-10-19 主人拍板）
    // ============================================================

    /// <summary>
    /// 酒馆招募卡点进来的「佣兵信息」弹窗：标题改佣兵信息，两钮换成 购买（带价格两行）/取消。
    /// <paramref name="tryBuy"/> 由招募界面传入（扣卷/扣金币 + 入队 + 刷新 + Toast），
    /// 返回 true 才关弹窗；失败留在弹窗由玩家改点取消。买不起时招募界面只弹字提示、不会进到这里，
    /// 弹窗内再点购买若失败（如中途金币变动）也只 Toast 不关弹窗。
    /// </summary>

    static void SetText(Text t, string nodePath, string value)
    {
        if (t == null)
        {
            Debug.LogError("[MercObtainPopup] 缺少文本节点 " + nodePath);
            return;
        }
        t.text = value ?? "";
    }

    static void SetActive(GameObject go, string nodePath, bool on)
    {
        if (go == null)
        {
            Debug.LogError("[MercObtainPopup] 缺少节点 " + nodePath);
            return;
        }
        go.SetActive(on);
    }

    // ============================================================
    // 【2026-11-26 主人拍板】信息框「等级 LvX」
    // 节点 = 美术摆的 Panel/zuo/LV（预制体自带 Text，字号/颜色/描边都以预制体为准）。
    // 旧实现在 Panel/you 下运行时建 MercLevel，与美术节点重复 → 已删，只留这一处。
    // ============================================================
    Text _levelText;

    void FillLevel(int level)
    {
        if (_levelText == null)
        {
            if (_root == null) return;
            Transform zuo = _root.transform.Find("Panel/zuo");
            if (zuo == null)
            {
                Debug.LogError("[MercObtainPopup] 缺少节点 Panel/zuo，等级文字加不上去");
                return;
            }
            Transform node = zuo.Find("LV");
            if (node == null)
            {
                Debug.LogError("[MercObtainPopup] 缺少节点 Panel/zuo/LV（等级不显示）——在 huodeyongbing 预制体里补上，不运行时造节点");
                return;
            }
            _levelText = node.GetComponent<Text>();
            if (_levelText == null)
            {
                Debug.LogError("[MercObtainPopup] Panel/zuo/LV 上没有 Text 组件（等级不显示）");
                return;
            }
        }
        _levelText.gameObject.SetActive(true);
        _levelText.text = $"Lv{Mathf.Max(1, level)}";
    }
}

