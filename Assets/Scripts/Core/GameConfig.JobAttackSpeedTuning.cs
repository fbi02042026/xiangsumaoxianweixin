/// <summary>
/// 【2026-11-30 主人拍板】所有玩家侧职业攻速 +50%。
/// 【2026-12-20 口径】整体节奏统一走 GameConfig.BATTLE_PACE_MUL（全体单位），
/// 本值维持 1.5 不再叠加（曾试改 1.8，已随整体倍率收口回退，避免双重加速）。
/// 唯一消费点 = UnitBase.GetAttackCooldown 的 isAlly 分支；
/// 怪物与竞技场敌方 isAlly=false 一律不吃，宠物按玩家侧职业处理。
/// </summary>
public static partial class GameConfig
{
    public const float ALL_JOB_ATTACK_SPEED_MUL = 1.5f;
}
