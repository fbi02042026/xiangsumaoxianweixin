using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 剧情立绘 ID。全部走佣兵立绘（<see cref="MercPortraitSprites.GetStand"/>），
/// 不再读 Resources/Story/Portraits。
/// </summary>
public static class StoryPortraits
{
    public const string Player = "player";
    public const string Receptionist = "receptionist";
    public const string GuildMaster = "guildmaster";
    public const string GuildMasterSitting = "guildmaster_sitting";    // 【2026-11-04 站姿改造】引导期会长坐姿图；站姿占 GuildMaster 本名
    public const string ReceptionistSitting = "receptionist_sitting";  // 【2026-11-04 站姿改造】引导期前台坐姿图；站姿占 Receptionist 本名
    public const string GuildMasterHidden = "guildmaster_hidden";
    public const string Hunter = "hunter";
    public const string Xiaomei = "xiaomei";
    public const string Altor = "altor";
    public const string LaoDun = "laodun";
    public const string Grey = "grey";
    /// <summary>【2026-12-15】小白 = 牧师 H011 的剧情别名（别名表见 MercRosterDefs.AliasToHireId），第 5 关入队剧情用。</summary>
    public const string Xiaobai = "xiaobai";

    // —— 叙事 V2.0 新增角色 ——
    /// <summary>梅莉莎（M）：公会装备科记录员，装箱的人。第 3 章出场。立绘已到位。</summary>
    public const string Melissa = "melissa";
    /// <summary>裂缝意志：第 8 章 HAPPY 结局出场。已定案不出正式立绘，长期用占位图。</summary>
    public const string RiftWill = "riftwill";
    /// <summary>老板娘：酒馆 NPC。2026-10-15 起用专属立绘（酒吧老板娘.png，经 MercPortraitSprites landlady 通道）。</summary>
    public const string Innkeeper = "innkeeper";

    // —— 乱入事件·敌对反派三人组（2026-11-20 主人供立绘三张并授权改名；MercStand 文件名即 id）——
    /// <summary>独眼老雷：强盗三人组·重武大哥（立绘与战斗同为 bandit_boss，数据 id 见 IntruderPicker）。</summary>
    public const string BanditBoss = "bandit_boss";
    /// <summary>夜薇：强盗三人组·女法师（立绘与战斗同为 bandit_witch）。</summary>
    public const string BanditWitch = "bandit_witch";
    /// <summary>阿刃：强盗三人组·狂战小弟（立绘与战斗同为 bandit_blade）。</summary>
    public const string BanditBlade = "bandit_blade";

    /// <summary>
    /// 已定案「不做正式立绘」的角色。这类角色**连占位图都不铺**，剧情里只出名字 + 对话框，
    /// 不会在结局里出现一张写着 ID 的灰盒子。
    /// （2026-09-21 修正：原来这个集合只用来免打警告，占位图照铺 —— 与「不出立绘」的定案矛盾。）
    /// 若以后要补图：把 ID 从这里移出并放好图即可。
    /// </summary>
    static readonly HashSet<string> AwaitingArt = new HashSet<string>
    {
        RiftWill
    };

    public static Sprite Get(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        var sp = MercPortraitSprites.GetStand(id);
        if (sp != null) return sp;

        // 定案不出立绘的角色：直接返回 null（不铺占位图），剧情按「无立绘」排版。
        if (AwaitingArt.Contains(id)) return null;

        // 其余缺图就顶一张占位图：标着角色 ID，美术补齐后自动换真图，不用改代码。
        var ph = PlaceholderArt.Portrait(id);
        if (ph != null)
        {
            PlaceholderArt.ReportMissing("立绘", id);
            return ph;
        }

        Debug.LogWarning("[StoryPortraits] missing MercStand for id=" + id);
        return null;
    }

    /// <summary>预热立绘缓存，避免开场卡顿。</summary>
    public static void Warmup(params string[] ids)
    {
        if (ids == null) return;
        for (int i = 0; i < ids.Length; i++)
            Get(ids[i]);
    }
}
