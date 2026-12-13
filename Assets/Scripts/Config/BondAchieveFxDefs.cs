using UnityEngine;

/// <summary>
/// 羁绊达成弹窗的庆祝特效配置（2026-12-13 主人拍板「庆祝用 ConfettiBlastOrangePurple」）。
/// <para>🔴 为什么用 SO 而不是把预制体塞进弹窗预制体：羁绊达成弹窗是<b>运行时建树</b>
/// （素材是 56 字符 guid，拖不进预制体、m_Sprite 不落盘，见 AGENTS.md §2.3），
/// 而 <see cref="ConfettiBlastOrangePurple"/> 在 <c>Assets/Art/Effects</c> 不在 Resources 下，
/// 运行时无法按路径加载。故把「预制体引用」留在这个 SO 里（Inspector 拖一次），
/// 弹窗按路径 <c>Resources.Load&lt;BondAchieveFxDefs&gt;("Config/BondAchieveFx")</c> 取用。</para>
/// <para>🔴 不复制美术到 Resources（AGENTS.md「不许为救断链而兜底」）：本资产只存引用。</para>
/// <para>主人口径：粒子大小要合适，<b>太小就放大</b> —— <see cref="sizeScale"/> 就是为此留的旋钮，
/// 不用改代码。</para>
/// </summary>
[CreateAssetMenu(fileName = "BondAchieveFx", menuName = "Config/BondAchieveFx")]
public class BondAchieveFxDefs : ScriptableObject
{
    [Header("庆祝特效预制体（默认 ConfettiBlastOrangePurple）")]
    [Tooltip("Resources 外部的粒子预制体；留空则弹窗无特效（只弹窗，不报错刷屏）。")]
    public GameObject confettiPrefab;

    [Header("粒子整体缩放（主人要求：太小就放大）")]
    [Min(0.1f)] public float sizeScale = 2.5f;

    [Header("相对相机的摆放（屏幕空间）")]
    [Tooltip("离相机多远：必须小于 UI Canvas 的 planeDistance(100)，否则会被 UI 面板挡住。")]
    public float distanceFromCamera = 30f;
    [Tooltip("画面高度比例偏移（0.5 = 屏幕中心；建议 0.62 左右从偏上洒下）。")]
    [Range(0.0f, 1.0f)] public float viewportY = 0.62f;

    [Header("粒子旋转修正（预制体按地面平面喷发，转成朝向相机）")]
    public Vector3 rotationEuler = new Vector3(90f, 0f, 0f);
}
