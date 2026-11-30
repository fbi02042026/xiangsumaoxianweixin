/// <summary>
/// 【2026-11-30 主人拍板】怪物血量节奏调整：非引导关「无词条普通怪」额外血量乘区。
/// 唯一消费点 = Monster.Init 的 MaxHp 写入处；词条怪 / 精英 / Boss（含小 Boss）/ 引导关恒 1，
/// 裂隙与副本同样生效（主人拍板「除引导关外所有关卡」）。
/// </summary>
public static partial class GameConfig
{
    public const float NON_TUTORIAL_PLAIN_MOB_HP_MUL = 0.5f;
}
