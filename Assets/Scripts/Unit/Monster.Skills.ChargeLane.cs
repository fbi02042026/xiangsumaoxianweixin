using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

// 怪物单位 partial —— 石灵专属直线冲撞（长条预警/冲刺判定）（纯位移拆出，无逻辑改动）
public partial class Monster
{
    // ===== 【2026-11-28】前期肉盾 Boss「石灵」专属直线冲撞（mon_charge）=====
    // 长条预警演出中：锁方向 → 长条从 0 涨到满 → 沿条冲刺 → 矩形走廊逐帧判定。
    // 与砸地共用 _skillEnergy（头顶条）+ 血量档触发 + AI 演出闸门，只把「双圈」换成「双条」。
    bool _bossCharging;
    GameObject _chargeLaneRange;   // 满长度铺底的浅红长条
    GameObject _chargeLaneFill;    // 条内从左端 0→满的深红填充
    Vector3 _chargeLaneStart;      // 预警瞬间锁定的走廊起点（Boss 当时位置）
    float _chargeLaneDir;          // ±1：预警瞬间锁定的 X 方向，冲刺中不再追踪
    float _chargeLaneHalfHeight;   // 走廊半高（判定与演出同位）
    Vector3 _chargeLaneBaseScale;  // 填充条满尺寸基准缩放

    /// <summary>当前主动技是否为「直线冲撞」（石灵专属）。</summary>
    bool IsChargeSkill => _skillId == SkillRegistry.MonsterChargeSkillId;
    /// <summary>【2026-11-28】铺冲撞长条：起点 = Boss 当前位置，方向 = 预警瞬间玩家所在一侧。
    /// 两条叠在同一走廊上：浅色满长度底条 + 深红从左端 0 涨到满的填充条（由 AdvanceHpSkillCharge 驱动）。</summary>
    void StartChargeLaneTelegraph()
    {
        ClearChargeLane();
        float length = Mathf.Max(1f, GameConfig.BOSS_CHARGE_LENGTH);
        _chargeLaneHalfHeight = Mathf.Max(0.2f, GameConfig.BOSS_CHARGE_HALF_HEIGHT);
        // 起点用 Boss 自己（不是玩家），走廊从脚下往玩家方向铺出去；只认 X 左右，Y 走车道。
        Vector3 foot = new Vector3(transform.position.x, GROUND_Y + 0.02f, transform.position.z);
        _chargeLaneStart = foot;
        float dx = target != null ? target.transform.position.x - foot.x : 0f;
        _chargeLaneDir = Mathf.Abs(dx) < 0.05f ? GetVfxFacingDir() : Mathf.Sign(dx);
        if (Mathf.Abs(_chargeLaneDir) < 0.5f) _chargeLaneDir = 1f;
        Vector3 center = foot + Vector3.right * (_chargeLaneDir * length * 0.5f);
        float visualH = _chargeLaneHalfHeight * 2f;   // 世界高度 = 判定半高 ×2，演出与判定同位
        _chargeLaneBaseScale = new Vector3(length, visualH, 1f);

        Color? tint = _isBossUnit && GetBossPhase() >= 2 ? GameConfig.TELEGRAPH_ENRAGED_COLOR : (Color?)null;
        _chargeLaneRange = CreateChargeLaneBar("SkillChargeLaneRange", center,
            _chargeLaneBaseScale, GameConfig.CHARGE_LANE_RANGE_ALPHA, tint, false);
        // 填充条：初速 scale=0，由 AdvanceHpSkillCharge 同步 _skillEnergy；每帧把左端钉在 _chargeLaneStart。
        _chargeLaneFill = CreateChargeLaneBar("SkillChargeLaneFill", foot,
            Vector3.zero, GameConfig.CHARGE_LANE_PROGRESS_ALPHA, tint, true);
        ResetTelegraphTerminal();
    }

    /// <summary>1×1 世界尺寸白图专用（PPU=贴图宽），保证 scale.x 就是世界长度。</summary>
    static Sprite _chargeLaneSprite;
    static Sprite ChargeLaneWhite()
    {
        if (_chargeLaneSprite != null) return _chargeLaneSprite;
        var tex = Texture2D.whiteTexture;
        _chargeLaneSprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
            new Vector2(0.5f, 0.5f), tex.width);
        return _chargeLaneSprite;
    }

    /// <summary>生成一条长条图元（代码生成白图，不新增美术资源）。isFill 决定层级：底条 11 / 填充 12。</summary>
    static GameObject CreateChargeLaneBar(string name, Vector3 pos, Vector3 scale, float alpha,
                                          Color? tint, bool isFill)
    {
        var go = new GameObject(name);
        go.transform.position = pos;
        go.transform.localScale = scale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = ChargeLaneWhite();
        Color rgb = tint.HasValue ? tint.Value : new Color(0.9f, 0.07f, 0.06f, 1f);
        sr.color = new Color(rgb.r, rgb.g, rgb.b, alpha);
        sr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        sr.sortingOrder = GameConfig.SORT_MAPROOT + (isFill ? 2 : 1);
        return go;
    }

    /// <summary>把填充条按进度 grow 铺出去：左端始终钉在 _chargeLaneStart，往锁定方向延伸。</summary>
    void SyncChargeLaneFill(float grow)
    {
        if (_chargeLaneFill == null) return;
        float len = Mathf.Max(0.001f, _chargeLaneBaseScale.x * Mathf.Clamp01(grow));
        _chargeLaneFill.transform.localScale = new Vector3(len, _chargeLaneBaseScale.y, 1f);
        _chargeLaneFill.transform.position = _chargeLaneStart
            + Vector3.right * (_chargeLaneDir * len * 0.5f);
    }

    /// <summary>收掉冲撞长条； Death / 转交协程 / 对象池复用统一走这里。</summary>
    void ClearChargeLane()
    {
        if (_chargeLaneRange != null) { Destroy(_chargeLaneRange); _chargeLaneRange = null; }
        if (_chargeLaneFill != null) { Destroy(_chargeLaneFill); _chargeLaneFill = null; }
    }
}
