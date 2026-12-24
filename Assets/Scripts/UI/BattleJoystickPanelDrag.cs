using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 下面板（BackpackPanel）级手势入口：面板内任意位置滑动 = 摇杆，单次点击 = 原子控件照常生效。
///
/// <para>【2026-12-24 主人拍板】「点击下面的面板时 只要是滑动操作应该都是摇杆，单次点击是使用技能或者弹出对话框」。
/// 不盖任何全屏点击层：只给 BackpackPanel 挂拖拽接口，UGUI 在按下后沿父链找第一个 IDragHandler，
/// 面板内的 Button / 装备槽 / 技能槽 / 面板底图 都没有自己的拖拽处理器（2026-12-24 起技槽的 SkillOrderChip
/// 已停用不再挂载），于是：
/// <list type="bullet">
///   <item>手指移动超过拖拽阈值 → Unity 派发 OnBeginDrag/OnDrag/OnEndDrag 到这里 → 摇杆接管，
///     同时原生逻辑会给被按下的 Button 发 PointerUp 并取消 click，滑动不会误触技能。</item>
///   <item>手指原地点击（未超阈值）→ 不派发拖拽，Button/Toggle/点击层照常收到 PointerDown/PointerUp/Click，
///     施放技能 / 弹技能详情 / 弹装备属性框等一切保持原样。</item>
/// </list></para>
/// </summary>
public class BattleJoystickPanelDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public void OnBeginDrag(PointerEventData eventData) => BattleJoystick.Instance?.BeginPanelDrag(eventData);
    public void OnDrag(PointerEventData eventData) => BattleJoystick.Instance?.DragPanel(eventData);
    public void OnEndDrag(PointerEventData eventData) => BattleJoystick.Instance?.EndPanelDrag(eventData);
}
