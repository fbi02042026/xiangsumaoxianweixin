/// <summary>
/// 【2026-11-30 主人拍板】所有玩家侧职业攻速 +50%。
/// 唯一消费点 = UnitBase.GetAttackCooldown 的 isAlly 分支；
/// 怪物与竞技场敌方 isAlly=false 一律不吃，宠物按玩家侧职业处理。
/// </summary>
public static partial class GameConfig
{
    public const float ALL_JOB_ATTACK_SPEED_MUL = 1.5f;
}
