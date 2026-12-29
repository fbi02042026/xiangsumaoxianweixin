using System;
using System.Collections.Generic;

/// <summary>
/// SaveData 的 JsonUtility 序列化条目类（2026-12-29 从 SaveData.cs 纯位移拆出，内容原样未改）。
/// StringIntEntry / StringIdEntry / ArenaBotEntry / SlgMarchEntry 等。
/// </summary>
/// <summary>JsonUtility 可序列化的 string→int 条目。</summary>
[Serializable]
public class StringIntEntry
{
    public string id;
    public int value;
}

/// <summary>JsonUtility 可序列化的 string id 条目。</summary>
[Serializable]
public class StringIdEntry
{
    public string id;
}

/// <summary>JsonUtility 可序列化的宠物喂养随机属性加成条目（键 = 本体 id）。</summary>
[Serializable]
public class PetAttrBonusEntry
{
    public string id;
    public int hp;
    public int atk;
    public int def;
}

/// <summary>JsonUtility 可序列化的动态难度橡皮筋阶段条目（键 = 玩法 mode，2026-11-22）。</summary>
[Serializable]
public class AdaptiveRubberEntry
{
    public string mode;
    /// <summary>0 无 / 1 过关后缓坡 / 2 陡坡反超。</summary>
    public int phase;
    /// <summary>当前阶段剩余关数。</summary>
    public int left;
}

/// <summary>JsonUtility 可序列化的 int id 条目。</summary>
[Serializable]
public class IntIdEntry
{
    public int id;
}

/// <summary>
/// 佣兵升阶（局外养成等级）存档条目（2026-10-23 施工单 T3）。
/// 按 hireId 键控（与 mercOutStars 同口径：已拥有真源是 unlockedMercIds，多数佣兵没有 MercenaryData 实例）。
/// 没有记录 = 该佣兵 Lv1 无加成（旧存档兼容，零报错）。
/// </summary>
[Serializable]
public class MercGrowEntry
{
    public string hireId;
    /// <summary>局外养成等级（默认 1；与局内属性基底 MercenaryData.level 完全无关）。</summary>
    public int level = 1;
    /// <summary>上一轮额外掷骰命中的属性项（0=攻 1=防 2=血；-1 = 还没掷过），保底轨道防 SL 刷。</summary>
    public int lastRolled = -1;
    /// <summary>已累计的资质加成（0.06f = +6%，掷定即存，升级时累加）。</summary>
    public float aptAtk = 0f;
    public float aptDef = 0f;
    public float aptHp = 0f;
    /// <summary>已过的升阶节点数（Lv10/20/30/40/50 各 +1，防重复领节点加码）。</summary>
    public int ascended = 0;
}

/// <summary>
/// 竞技场机器人存档条目（2026-10-29）：排行榜上的机器人（纯本机假人，名字/头像/积分都持久化，
/// 每天漂移一次积分，每月赛季重置时整批重新生成）。规则见 ArenaRules。
/// </summary>
[Serializable]
public class ArenaBotEntry
{
    /// <summary>机器人昵称（PlayerNameGen 生成）。</summary>
    public string name;
    /// <summary>头像编号 1~24 → 佣兵头像 H001~H024（MercPortraitSprites.GetHead）。</summary>
    public int avatar;
    /// <summary>当前积分（赛季战绩；榜单行显示的是战力，积分在详情里看）。</summary>
    public int points;
    /// <summary>机器人战力（按榜位曲线 PowerForRank 生成；0 = 老档未迁移，读取时懒补）。</summary>
    public int power;
    /// <summary>阵容档案种子：详情弹窗用它确定性生成佣兵/技能/装备（同一机器人每次打开看到的阵容一致）。</summary>
    public int seed;
}

/// <summary>
/// 竞技场对战记录一条（2026-10-29 晚主人拍板：只记 对手头像/名字/胜败/分值/时间，不记职业等其它）。
/// 新纪录插在最前（列表顺序 = 新→旧），写入见 ArenaRules.AddBattleRecord。
/// </summary>
[Serializable]
public class ArenaBattleRecord
{
    /// <summary>对手机器人昵称。</summary>
    public string name;
    /// <summary>对手头像编号 1~24 → 佣兵头像 H001~H024。</summary>
    public int avatar;
    /// <summary>true=我赢（胜）/ false=我输（败）。</summary>
    public bool won;
    /// <summary>我的积分变化（赢 +N / 输 -N，直接用结算时的 pointsGain）。</summary>
    public int points;
    /// <summary>对战时间（Unix 秒，UTC；显示时转本地）。</summary>
    public long time;
    /// <summary>true=防守战（离线期间被机器人挑战，2026-11-11 拍板「防守有输有赢」）；false=我主动发起的挑战。旧档缺省 false。</summary>
    public bool isDefense;
}

/// <summary>
/// 城镇入口 · 大地图行军单（2026-11-22 升级：真实计时 + 广告加速）。
/// 一支派出去的队伍 = 一条；胜负按战力比先算好存进 Rewards，到达后 UI 只做血条演出。
/// JsonUtility 可序列化；旧存档没有 slgMarches → 空列表，兼容。
/// </summary>
[Serializable]
public class SlgMarchEntry
{
    public string pointId;
    /// <summary>队伍 hireId（3 名闲置佣兵）。</summary>
    public List<string> squad = new List<string>();
    /// <summary>出发 Unix 秒。</summary>
    public int departUnix;
    /// <summary>到达 Unix 秒（= depart + 行军时长；广告加速会改这个）。</summary>
    public int arriveUnix;
    /// <summary>true=通商（安全半额），false=攻打/占矿/打怪。</summary>
    public bool peaceful;
    /// <summary>是否已结算入账（到达且占领倒计时完成后置 true，防重复领奖）。</summary>
    public bool settled;
    // ── 出发时按战力比算好的结算快照（演出只可视化，不改数值）──
    public float powerRate;
    public int merit, ore, stones, food;
    /// <summary>出发时按 slg_drop.csv 掷定的道具掉落快照（id=item_defs id，value=数量）。结算时经 ItemGrantSystem 入随身仓库；JsonUtility 可序列化。</summary>
    public List<StringIntEntry> dropItems = new List<StringIntEntry>();
    /// <summary>战斗胜负演出用：我方最终血量系数 0~1（胜高败低）。</summary>
    public float myHpFinal = 1f;
    /// <summary>敌方最终血量系数 0~1。</summary>
    public float enemyHpFinal = 0f;
}
