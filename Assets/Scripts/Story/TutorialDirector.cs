using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 新手引导：新档直接进战斗（装备三抽 / 塔克剧情后直接上阵 / 本命技能）→ 回城接会长剧情/起名/职业 → 收尾。
/// 【2026-12-12 主人拍板】引导佣兵不再靠抽奖招募：塔克天降救场戏结束后由 RunDraftDirector.EnlistTutorialMerc 直接上阵。
/// 【2026-10-07 主人拍板】这位引导佣兵 = H003 塔克（重盾 / 剑盾卫士 / Rare），不再是 H011 路加（牧师）。
/// 【2026-10-08 补记】早前正文写的那位引导佣兵旧名已过时，与上述口径冲突，已统一为塔克。
/// 只编排节拍（停手、对白、提示、何时刷第 N 步）；刷怪/HP 走 BattleManager.QueueTutorialStep + tutorial_battle。
/// 正式第一章不走这里。
/// </summary>
public partial class TutorialDirector : Singleton<TutorialDirector>
{

    /// <summary>
    /// 引导局：引导佣兵（塔克，男）的头像栏要不要走「真人头像 + 职业 icon + 血条」（= 他已经在队里了）。
    /// <para>【2026-12-12 口径变更】塔克不再靠第 2 抽招募，真源改为局内出战账本 RunLoadout：
    /// 剧情后 EnlistTutorialMerc 入队即亮。原「抽数越过佣兵下标」判据随佣兵抽一起下线，
    /// SlotMachineSystem.TutorialMercDrawn 保留仅为历史注释，不再被任何消费点读取。</para>
    /// </summary>
    public bool ShowMercHud => RunLoadout.FindMerc(StoryProgress.TutorialMercHireId) != null;
    public bool WaitingEvacuate { get; set; }
    public bool SkillUsedThisStep { get; private set; }
    /// <summary>
    /// 引导正停在「点佣兵头像看新伙伴」那一步（CoWaitMercAvatarTap 期间）。
    /// BattleUI.OnMercAvatarClicked 据此放行头像点击；其余引导时刻点头像一律吞掉，
    /// 避免详情弹窗盖住引导（2026-11-20 主人报「引导让点开始战斗，误点头像弹窗、引导却停在原地」）。
    /// </summary>
    public bool WaitingMercAvatarTap { get; private set; }
    /// <summary>引导战斗：仅 heal 步骤允许点头像放技能。</summary>
    public bool AllowBattleSkillClick { get; private set; }

    bool _townFlowBusy;
    bool _battleTutorialFlowStarted;
    bool _extraHintShown;
    Coroutine _flow;

    // 2026-09-22：改用 FindObjectOfType 直查，不走 Singleton<BattleManager>.Instance ——
    // BattleUI.Awake 早于 AutoGameInitializer 装配 GameRoot，此时 getter 会命中
    // ICombatBoundSingleton 分支，每次进战斗都刷一条
    // "[Singleton] 战斗必需系统未挂载，拒绝自动创建空对象: BattleManager"。
    // 这里只是探测"当前是不是教学战"，拿不到就当 false，不该报错也不该建空物体。
    public static bool IsTutorialBattle
    {
        get
        {
            var bm = FindObjectOfType<BattleManager>();
            return bm != null && bm.IsTutorialRun;
        }
    }

    /// <summary>
    /// 首次强制软引导（FirstRunGuide）是否还在负责这一步。
    /// 负责时旧的「弱提示 / 硬提示」一律让位，不然同一个位置会叠两层指引
    /// （2026-10-15 主人报「上面一个引导 下面一个引导」后，PlayerJobSelectUI 的硬提示也改挂这个闸门）。
    /// </summary>
    public static bool GuideCovers(FirstRunGuide.GuideStep step)
    {
        var guide = FirstRunGuide.Instance;
        return guide != null && !guide.IsFinished && !guide.IsStepDone(step);
    }
}
