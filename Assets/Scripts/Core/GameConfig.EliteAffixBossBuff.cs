/// <summary>
/// 【2026-11-30 主人拍板】词条怪 / 精英 / Boss（含 10 号小 Boss）强化：血量 ×2、攻击 ×1.5。
/// 唯一消费点 = Monster.Init 的 MaxHp / Attack / MagicAttack 三处写入；
/// 判据复用与挂词缀同源的 hasAffix（表定词条 || 精英 || Boss），与「普通怪血量减半」互为补集，
/// 同一只怪不会同时吃到两条。引导关不参与（沿用同日「除引导关外」口径）。
/// </summary>
public static partial class GameConfig
{
    public const float AFFIX_ELITE_BOSS_HP_MUL = 2f;
    public const float AFFIX_ELITE_BOSS_ATK_MUL = 1.5f;
}
