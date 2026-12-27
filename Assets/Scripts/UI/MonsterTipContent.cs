using System.Text;
using UnityEngine;

/// <summary>
/// 怪物信息弹窗的文案唯一出口（2026-11-11 主人拍板「主要就是说明词条和弱点」）：
/// 冒险日志怪物 Tip（AdventureUI.ShowMonsterTip）与战斗内词条怪首次登场提示（AffixMonsterNoticeUI）
/// 共用同一份内容与排版，禁止各自再拼一份字符串。
///
/// 排布（段间空一行，标签行金色、说明行奶白，配合 MonsterTipPanel 的左对齐 + 自动宽高）：
///   出现：暮影森林
///   攻击方式：物理远程
///
///   词条                      ← 金色标签（仅表定词条怪有）
///   荆棘：近战攻击它会被反弹 15% 伤害
///   属性：生命 +30%
///
///   弱点 · 法术伤害            ← 「弱点 · 」金色，物/法字样分色
///
/// 【2026-12-27 主人当场口径】不写攻击/防御/生命数值，不写魔防与加成百分数；
/// 上面写「出现」（取冒险日志图鉴现成地点）+ 攻击方式简短简介，弱点只写「弱点 · 法术/物理伤害」。
/// 行长约束：MonsterTipPanel 正文净宽按实测行宽自适应（320~470px），22 号字。
///
/// 弱点口径（真源 = 战斗公式，不另编设定）：
///   怪物只分物理型 / 法术型，攻击与防御二选一（Monster.Init）：物理型物防有值、魔防 0；
///   法术型魔防有值、物防 0；DamageFormula 物理只扣 Defense、魔法只扣 MagicDefense，
///   且类型不同时额外 ×(1 + CrossTypeDamageBonus)。所以「魔法防御 0」的物理型就是怕法系，反之亦然。
///   2026-11-16 起掷骰整体停用：所有怪（含精英/Boss）的物理/法术类型都由
///   monster_attack_style 表 style 决定（确定性、每只固定），玩家可凭图鉴/外观预判弱点。
/// </summary>
public static class MonsterTipContent
{
    /// <summary>标签行色：报喜金（与默认弹窗标题同源）。</summary>
    static readonly string LabelHex = "#" + ColorUtility.ToHtmlStringRGB(RarityPalette.Gold);
    /// <summary>物理伤害强调色（与词条「暴击」橙同族）。</summary>
    static readonly string PhysicalHex = "#" + ColorUtility.ToHtmlStringRGB(new Color(1f, 0.68f, 0.42f));
    /// <summary>法术伤害强调色（与词条「铁壁」蓝同族）。</summary>
    static readonly string MagicHex = "#" + ColorUtility.ToHtmlStringRGB(new Color(0.62f, 0.78f, 1f));

    /// <summary>弹窗标题：取名，无名回退 id（不造名字）。</summary>
    public static string Title(MonsterConfig cfg)
    {
        if (cfg == null) return "";
        return string.IsNullOrEmpty(cfg.monsterName) ? cfg.id : cfg.monsterName;
    }

    /// <summary>
    /// 正文。<paramref name="gameChapter"/> 传**游戏章**（1~8，不是素材章）：
    /// 血量系数按章首算口径与图鉴一致，攻击方式表按 GameConfig.GetMonsterChapter 映射到素材章。
    /// </summary>
    public static string BuildBody(MonsterConfig cfg, int gameChapter, bool showJobCounterHint = false)
    {
        if (cfg == null) return "";
        int monsterChapter = GameConfig.GetMonsterChapter(gameChapter);

        // —— 第一段：简短简介（出现地点取冒险日志图鉴 + 攻击方式；攻击/防御/生命数值不写）——
        // 出现地点真源 = AdventureLogCatalog（与图鉴详情「出现：暮影森林」同一处，SceneTitle 已去「·普通关」后缀）；
        // 攻击方式按表内 style 固定（与 Monster.Init 同一真源），方便玩家一眼预判该带什么职业。
        string styleName = StyleName(MonsterAttackStyleTable.Get(monsterChapter, cfg.spriteIndex));
        var sb = new StringBuilder();
        string place = CodexPlaceOf(cfg, monsterChapter);
        if (!string.IsNullOrEmpty(place))
            sb.Append("出现：").Append(place).Append('\n');
        sb.Append("攻击方式：").Append(styleName);

        // —— 第二段：词条（表定词条怪才有；精英/Boss 的词缀是当局掷骰，不在 cfg 上）——
        var affixes = MonsterAffixDefs.ParseAffixList(cfg.tableAffix);
        if (affixes.Count > 0)
        {
            sb.Append("\n\n");
            sb.Append(Label("词条"));
            // 每个词条一行「名称：说明」（Describe 的唯一出口，多词条也读得清谁是谁）
            sb.Append('\n').Append(MonsterAffixDefs.Describe(affixes));
            // 【2026-12-22 主人拍板】战斗内弹窗：词缀克制玩家职业时加提示行（城镇图鉴不看，保持原样）
            if (showJobCounterHint)
            {
                bool countered = false;
                for (int i = 0; i < affixes.Count; i++)
                    if (JobAffixCounter.IsChallengeForCurrentJob(affixes[i])) { countered = true; break; }
                if (countered) sb.Append("\n注意：此怪克制你的职业");
            }
        }

        // —— 第三段：弱点（与战斗真源 MonsterAttackTypeResolver / Monster.Init 同一判定，按表固定，不随机）——
        // 只写「弱点 · 法术/物理伤害」，不写魔防/物防数值与加成百分数。
        sb.Append("\n\n");
        bool magicType = MonsterAttackTypeResolver.IsMagicMonster(monsterChapter, cfg.spriteIndex);
        if (magicType)
            sb.Append(Label("弱点 · ")).Append(Tint(PhysicalHex, "物理伤害"));
        else
            sb.Append(Label("弱点 · ")).Append(Tint(MagicHex, "法术伤害"));
        return sb.ToString();
    }

    /// <summary>冒险日志图鉴里的出现地点（按 AssetId = monster_stats.id 匹配，96/96 全覆盖）；无条目则不写。</summary>
    static string CodexPlaceOf(MonsterConfig cfg, int monsterChapter)
    {
        string assetId = !string.IsNullOrEmpty(cfg.id)
            ? cfg.id
            : AdventureCodex.GuessAssetIdFromSprite(monsterChapter, cfg.spriteIndex);
        if (string.IsNullOrEmpty(assetId)) return "";
        var list = AdventureLogCatalog.Monsters;
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i].AssetId == assetId)
                return AdventureCodex.SceneTitle(list[i]);
        }
        return "";
    }

    static string Label(string text) => Tint(LabelHex, text);

    static string Tint(string hex, string text) => "<color=" + hex + ">" + text + "</color>";

    /// <summary>攻击方式（近战 / 物理远程 / 法术远程）——按物法口径，与弱点对应。</summary>
    static string StyleName(MonsterAttackStyle style)
    {
        switch (style)
        {
            case MonsterAttackStyle.Ranged: return "法术远程";
            case MonsterAttackStyle.Bow: return "物理远程";
            default: return "近战";
        }
    }
}
