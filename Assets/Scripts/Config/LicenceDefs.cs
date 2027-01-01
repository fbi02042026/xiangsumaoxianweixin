using UnityEngine;

/// <summary>
/// 冒险执照表（2026-12-11 主人拍板：执照靠考出来；**2027-01-01 主人改「执照按玩家等级解锁」**：
/// 报名只看玩家等级 ≥ UnlockLevel（2027-01-01 22:35 定稿：F6/E20/D35/C50/B70/A90/S110 —— F 落在 D2 开局，其余与章节门槛错峰做次日钩子），原战力/章节/进度消耗条件停用）。
/// <para>7 档 F/E/D/C/B/A/S，每档一场考核。</para>
/// <para>本表是**唯一数据真源**：改档位数、改名、换考官、换难度锚、改解锁等级，全部只改下面 Exam 数组，
/// 逻辑零改动。档位数量由 Count 自动得出，不写死 7。</para>
/// </summary>
public static class LicenceDefs
{
    /// <summary>考官种类。</summary>
    public const int KindMerc = 0;   // 人形考官：复用佣兵立绘与招式
    public const int KindBoss = 1;   // 怪物考官：复用章节 Boss 单位与技能

    /// <summary>进度消耗条件种类（2026-12-11 主人「根据玩家进度消耗的条件」）。</summary>
    public const int CostNone = 0;          // 无条件
    public const int CostDiamondSpent = 1;  // 累计消耗钻石 ≥ CostAmount
    public const int CostAdsWatched = 2;    // 累计观看广告 ≥ CostAmount
    public const int CostMercOwned = 3;     // 累计获得佣兵 ≥ CostAmount

    /// <summary>一档执照 + 它的考官 + 该档通过奖励（2026-12-11 定稿表，一次性首通）。</summary>
    public struct Exam
    {
        public string Id;             // 执照代号 "F".."S"（存档只存下标，此字段仅供日志/图鉴）
        public string Name;           // 名牌短名，越短越好（格子地图名牌很窄）
        public string Full;           // 角色页全称，给足仪式感
        public string Desc;           // 人设一句话 = 通过弹窗第二行
        public string Examiner;       // 考官名
        public int Kind;              // KindMerc / KindBoss
        public string AvatarHireId;   // 人形考官的战斗 hireId（H001~H024）；仅用于 SpawnEnemyMercenary 取模型/技能，Boss 留空
        public string CardSprite;     // 考官立绘资源名（供界面卡：MercStand id 或怪物 sprite 名，见《考官形象表》§二）
        public string CardColor;      // 考官卡主色 hex（描边/底板取色，同上）
        public int Chapter;           // 难度锚：以第几章的怪/Boss 强度为准（战斗层读它取数值）
        public string Point;          // 考点，给玩家一个「该练什么」的心理提示
        // ── 通过奖励（定稿表；旧口径 ExtraWavesPerPass/BonusCoinsPerPass 已作废）──
        public int Diamond;           // 钻石
        public int Gold;             // 金币（0 = 无）
        public int ScrollCommon;      // 普通招募卷
        public int ScrollLegendary;  // 高级招募卷
        public int RewardKind;       // 附加：0 无 / 1 里程武器（按职业发死）/ 2 传奇佣兵入队
        // ── 报名条件（2026-12-11；2027-01-01 主人改「执照按玩家等级解锁」：只看 UnlockLevel，
        //    PowerRequired / ChapterRequired / CostKind / CostAmount 四个字段停用，仅留档兼容不读）──
        public int UnlockLevel;       // 解锁等级（2027-01-01 22:35 定稿：F6/E20/D35/C50/B70/A90/S110；必须 ≥ 该档难度锚章节的等级门槛）
        public int PowerRequired;     // 【停用】战力门槛
        public int ChapterRequired;   // 【停用】需真通关的章节
        public int CostKind;          // 【停用】CostNone / CostDiamondSpent / CostAdsWatched / CostMercOwned
        public int CostAmount;        // 【停用】门槛量
        public int Mechanic;          // 机制类型：0无/1格挡反弹/2标记加深/3限时回血/4潮汐节拍/5反击窗口/6三阶段
        public string MechanicHint;   // 视觉提示字（玩家能看懂的机制名，如"反伤""标记""限时回血"）
    }

    /// <summary>
    /// 7 档真源（顺序即档位高低，下标 0 最低）。
    /// 人形 / 怪物交替出现：F 佣兵 → E 佣兵 → D Boss → C 佣兵 → B Boss → A 佣兵 → S Boss。
    /// 考官名 2026-12-15 拍板：名牌=立绘=战斗模型三者同源。F=马库斯(H001)、E=洛恩(H002)、
    /// D=花王、C=快弓艾拉(H015)、B=深潮之主、A=凯恩(H010)、S=冰霜守望者；立绘/卡色存 CardSprite/CardColor。
    /// 通过奖励 = 2026-12-11 定稿表（钻石合计 1650；一次性首通，打不过免费重打不掉资源）。
    /// </summary>
    static readonly Exam[] Table =
    {
        new Exam { Id="F", Name="F级", Full="F 级冒险者", Desc="刚在公会登记，只能接别人不要的委托",
                   Examiner="见习 · 马库斯", Kind=KindMerc, AvatarHireId="H001", Chapter=1, Point="基础剑术，教学局", CardSprite="H001", CardColor="#503838",
                   Diamond=50, Gold=2000, ScrollCommon=0, ScrollLegendary=0, RewardKind=0,
                   UnlockLevel=6, PowerRequired=0, ChapterRequired=0, CostKind=CostNone, CostAmount=0, Mechanic=0, MechanicHint="" },
        new Exam { Id="E", Name="E级", Full="E 级冒险者", Desc="能独立接活，公会开始记得你的名字",
                   Examiner="老兵 · 洛恩", Kind=KindMerc, AvatarHireId="H002", Chapter=2, Point="会格挡，考别硬顶", CardSprite="H002", CardColor="#683820",
                   Diamond=100, Gold=0, ScrollCommon=3, ScrollLegendary=0, RewardKind=0,
                   UnlockLevel=20, PowerRequired=400, ChapterRequired=1, CostKind=CostNone, CostAmount=0, Mechanic=1, MechanicHint="反伤" },
        new Exam { Id="D", Name="D级", Full="D 级冒险者", Desc="有队伍愿意跟你走",
                   Examiner="秘境花王", Kind=KindBoss, AvatarHireId="", Chapter=3, Point="血厚，考输出够不够", CardSprite="jungle_312", CardColor="#506838",
                   Diamond=250, Gold=0, ScrollCommon=0, ScrollLegendary=0, RewardKind=0,
                   UnlockLevel=35, PowerRequired=800, ChapterRequired=2, CostKind=CostDiamondSpent, CostAmount=100, Mechanic=3, MechanicHint="限时回血" },
        new Exam { Id="C", Name="C级", Full="C 级冒险者", Desc="现在是委托挑你，不是你挑委托",
                   Examiner="快弓 · 艾拉", Kind=KindMerc, AvatarHireId="H015", Chapter=4, Point="攻速高，考能不能站住", CardSprite="H015", CardColor="#500820",
                   Diamond=200, Gold=0, ScrollCommon=0, ScrollLegendary=2, RewardKind=0,
                   UnlockLevel=50, PowerRequired=1300, ChapterRequired=3, CostKind=CostMercOwned, CostAmount=3, Mechanic=2, MechanicHint="标记加深" },
        new Exam { Id="B", Name="B级", Full="B 级冒险者", Desc="周边村子出事，第一个想到的是你",
                   Examiner="深潮之主", Kind=KindBoss, AvatarHireId="", Chapter=5, Point="范围技，考减伤与站位", CardSprite="sea_512", CardColor="#386850",
                   Diamond=250, Gold=0, ScrollCommon=0, ScrollLegendary=0, RewardKind=1,
                   UnlockLevel=70, PowerRequired=2000, ChapterRequired=4, CostKind=CostAdsWatched, CostAmount=3, Mechanic=4, MechanicHint="潮汐节拍" },
        new Exam { Id="A", Name="A级", Full="A 级冒险者", Desc="王城发来的委托，指名要你",
                   Examiner="狂牙 · 凯恩", Kind=KindMerc, AvatarHireId="H010", Chapter=7, Point="高闪避＋反击，考配装", CardSprite="H010", CardColor="#683820",
                   Diamond=300, Gold=0, ScrollCommon=0, ScrollLegendary=0, RewardKind=2,
                   UnlockLevel=90, PowerRequired=2800, ChapterRequired=5, CostKind=CostMercOwned, CostAmount=8, Mechanic=5, MechanicHint="反击窗口" },
        new Exam { Id="S", Name="S级", Full="S 级冒险者", Desc="公会评级上限，全大陆不超过十人",
                   Examiner="冰霜守望者", Kind=KindBoss, AvatarHireId="", Chapter=8, Point="终局考核，多阶段", CardSprite="ice_812", CardColor="#3898C8",
                   Diamond=500, Gold=20000, ScrollCommon=0, ScrollLegendary=0, RewardKind=0,
                   UnlockLevel=110, PowerRequired=3800, ChapterRequired=6, CostKind=CostAdsWatched, CostAmount=8, Mechanic=6, MechanicHint="三阶段" },
    };

    /// <summary>档位数（= 考核场数）。改 Table 行数即自动生效。</summary>
    public static int Count => Table.Length;

    /// <summary>取第 idx 档的考官配置（越界钳制，不抛异常）。</summary>
    public static Exam Of(int idx) => Table[Mathf.Clamp(idx, 0, Table.Length - 1)];

    /// <summary>名牌短名，如「F级」。</summary>
    public static string NameOf(int idx) => Of(idx).Name;

    /// <summary>角色页全称，如「F 级冒险者」。</summary>
    public static string FullOf(int idx) => Of(idx).Full;

    /// <summary>该档说明（通过弹窗/图鉴）。</summary>
    public static string DescOf(int idx) => Of(idx).Desc;

    /// <summary>该档考核的完整标题，如「E级考核 · 老兵 · 洛恩」。</summary>
    public static string ExamTitleOf(int idx)
    {
        var e = Of(idx);
        return $"{e.Name}考核 · {e.Examiner}";
    }

    /// <summary>该档通过奖励的钻石数（定稿表唯一出口；UI「考核奖励」数量与结算发放都读这里）。</summary>
    public static int RewardDiamondOf(int idx) => Of(idx).Diamond;

    /// <summary>该档解锁等级（2027-01-01 22:35 定稿：6/20/35/50/70/90/110；报名唯一门槛）。</summary>
    public static int UnlockLevelOf(int idx) => Of(idx).UnlockLevel;

    /// <summary>该档通过奖励的附加物说明（UI 一行文案；结算按 RewardKind 发实物）。</summary>
    public static string RewardExtraOf(int idx)
    {
        var e = Of(idx);
        switch (e.RewardKind)
        {
            case 1: return "里程武器 ×1（按职业发放）";
            case 2: return "传奇佣兵「奥蕾莉亚」入队";
            default: return e.Gold > 0 ? "金币 ×" + e.Gold
                    : e.ScrollCommon > 0 ? "普通招募卷 ×" + e.ScrollCommon
                    : e.ScrollLegendary > 0 ? "高级招募卷 ×" + e.ScrollLegendary : "—";
        }
    }
}
