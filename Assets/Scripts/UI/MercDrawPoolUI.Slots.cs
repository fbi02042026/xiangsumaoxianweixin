using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>佣兵抽奖池 UI · 池格（top/PoolGrid/SlotN）刷新与锁格提示。</summary>
public partial class MercDrawPoolUI : MonoBehaviour
{
    // 【2026-10-16 主人拍板】池格框/名字底牌也按稀有度走（与列表卡同口径）：
    // 三档框图 + 三档名字框图都是现成美术（酒馆头像/ 目录），只换图、不代码改色。
    // 预制体原图首次刷新留档，空格/锁格还原，不污染预制体序列化值。
    readonly Dictionary<GameObject, Sprite> _slotDefaultFrames = new Dictionary<GameObject, Sprite>();
    readonly Dictionary<GameObject, Sprite> _slotDefaultNamePlates = new Dictionary<GameObject, Sprite>();
    /// <summary>【2026-10-20 主人拍板】名字字色按稀有度走；空格/锁格还原预制体原色（同框图留档模式）。</summary>
    readonly Dictionary<GameObject, Color> _slotDefaultNameColors = new Dictionary<GameObject, Color>();

    void RefreshPoolSlot(GameObject slot, int index, bool open, string hireId)
    {
        // 预制体格（有卡组模板结构）走填充，不销毁子节点；非预制体格不该出现，直接报错
        if (slot.transform.Find("Iconmask") != null)
        {
            RefreshPrefabPoolSlot(slot, index, open, hireId);
            return;
        }

        Debug.LogError("[MercDrawPoolUI] 池格不是预制体格（缺 Iconmask），无法填充");
    }

    /// <summary>
    /// 预制体池格填充（2026-10-15 主人重做预制体后）：不销毁子节点，按状态只填
    /// 头像 / 名字 / quxiao / suo（尺寸保持预制体原样）；空格与锁格清空卡面。
    /// 【2026-10-16 主人拍板】池格卡框 + 名字底牌也按稀有度换图（传奇金/稀有蓝/普通银三档现成美术，
    /// 卡框 <see cref="MercHireSession.LoadTavernCardFrame"/> / 名字底牌 <see cref="MercHireSession.LoadTavernNamePlate"/>，
    /// 只换图不代码改色）。
    /// </summary>
    void RefreshPrefabPoolSlot(GameObject slot, int index, bool open, string hireId)
    {
        // 替换点选标记（SwapSel）不残留：每次重刷先清，点选态由 Refresh 末尾统一重打
        var staleMark = slot.transform.Find("SwapSel");
        if (staleMark != null) Destroy(staleMark.gameObject);

        EnsurePoolSlotRole(slot);

        var icon = slot.transform.Find("Iconmask/Icon")?.GetComponent<Image>();
        var nameT = slot.transform.Find("namebg/Name")?.GetComponent<Text>();
        var nameBgImg = slot.transform.Find("namebg")?.GetComponent<Image>();
        var qxTr = slot.transform.Find("quxiao");
        var suoTr = slot.transform.Find("suo");
        var slotImg = slot.GetComponent<Image>();

        // 预制体原图首次刷新留档（out var 作用域问题：变量在方法级声明，后面还原才能用）
        Sprite defaultFrame = null;
        if (slotImg != null)
        {
            if (!_slotDefaultFrames.TryGetValue(slot, out defaultFrame))
            {
                defaultFrame = slotImg.sprite;
                _slotDefaultFrames[slot] = defaultFrame;
            }
        }

        Sprite defaultNamePlate = null;
        if (nameBgImg != null)
        {
            if (!_slotDefaultNamePlates.TryGetValue(slot, out defaultNamePlate))
            {
                defaultNamePlate = nameBgImg.sprite;
                _slotDefaultNamePlates[slot] = defaultNamePlate;
            }
        }

        // 名字字色留档（同框图模式）：格子复用，空格还原原色，防残留上一任佣兵的稀有度色
        if (nameT != null && !_slotDefaultNameColors.ContainsKey(slot))
            _slotDefaultNameColors[slot] = nameT.color;

        bool filled = open && !string.IsNullOrEmpty(hireId);
        if (!filled)
        {
            if (icon != null)
            {
                icon.sprite = null;
                icon.enabled = false;
                icon.color = Color.white;
                MercRarityFx.ApplyPortraitShine(icon, null);   // 清格时材质一并复位
            }
            if (nameT != null)
            {
                // 【2026-11-01 主人拍板】锁格名字统一显示「未解锁」，解锁条件改由点击 toast 弹
                // （Swap.OnPoolSlotClick）；原「锁格名字直接显示解锁条件」口径作废。
                // 【2026-12-28 主人拍板】已解锁空槽名从「空格」改「空位」，与项目内空槽叫法统一。
                nameT.text = open ? "空位" : "未解锁";
                if (_slotDefaultNameColors.TryGetValue(slot, out var defColor))
                    nameT.color = defColor;
            }
            // 【2026-11-03 主人拍板】空格/锁格不带稀有度边框：统一压成白色素框（酒馆三档里的
            // 「普通头像框」= 银白素色，与传奇金/稀有蓝同目录同款），不再还原预制体里的
            // 稀有度色演示框；上阵佣兵后由下方 filled 分支按该佣兵稀有度换框。
            // 名字底牌仍还原预制体原样（主人只点了边框）。
            if (slotImg != null)
            {
                var plainFrame = MercHireSession.LoadTavernCardFrame(MercRosterDefs.MercRarity.Common);
                if (plainFrame != null)
                {
                    slotImg.sprite = plainFrame;
                    slotImg.type = Image.Type.Sliced;
                    slotImg.color = Color.white;
                }
                else
                {
                    slotImg.sprite = defaultFrame;   // 取不到白框退回预制体原样（不静默）
                    Debug.LogError("[MercDrawPoolUI] 白色（普通）框加载为空，空格/锁格退回预制体原框");
                }
            }
            if (nameBgImg != null) nameBgImg.sprite = defaultNamePlate;
            HideRoleIcon(slot.transform);
            if (qxTr != null) qxTr.gameObject.SetActive(false);
            if (suoTr != null) suoTr.gameObject.SetActive(!open);
            // 【2026-12-28 主人拍板】已解锁空槽：卡面压半透明黑 + 中央「空位」，弱化头像框自带的剪影占位
            SetEmptySlotMask(slot, open);
            return;
        }

        bool hasDef = MercRosterDefs.TryGetByHireId(hireId, out var def);
        // 【2026-10-16 主人纠正】池格放全身立绘（GetStand），不是头像；取景是主人调好的，只换图
        var sp = MercPortraitSprites.GetStand(hireId);
        if (sp == null && !string.IsNullOrEmpty(def.AssetId)) sp = MercPortraitSprites.GetStand(def.AssetId);
        if (icon != null)
        {
            icon.sprite = sp;
            icon.enabled = sp != null;
            icon.color = Color.white;
            MercRarityFx.ApplyPortraitShine(icon, hireId);   // 【2026-11-05】传奇佣兵立绘金色流光
        }
        // 【2026-10-20 主人拍板】名字颜色与稀有度对齐（RarityPalette），与下方已拥有/未拥有列表卡同口径
        if (nameT != null)
        {
            nameT.text = def.Name;
            if (hasDef) nameT.color = RarityPalette.Get(def.Rarity);
        }
        // 卡框 + 名字底牌按稀有度换图（传奇/稀有/普通三档都是现成美术，主人拍板不代码改色）；取不到报错不静默
        var cardFrame = hasDef ? MercHireSession.LoadTavernCardFrame(def.Rarity) : null;
        var namePlate = hasDef ? MercHireSession.LoadTavernNamePlate(def.Rarity) : null;
        if (hasDef && (cardFrame == null || namePlate == null))
            Debug.LogError("[MercDrawPoolUI] 池格换稀有度框/名字底牌失败：hireId=" + hireId
                + "（cardFrame=" + (cardFrame != null) + " namePlate=" + (namePlate != null) + "）");
        if (slotImg != null && cardFrame != null)
        {
            slotImg.sprite = cardFrame;
            slotImg.type = Image.Type.Sliced;
            slotImg.color = Color.white;
        }
        if (nameBgImg != null && namePlate != null)
        {
            nameBgImg.sprite = namePlate;
            nameBgImg.type = Image.Type.Sliced;
            nameBgImg.color = Color.white;
        }
        // 【2026-10-16 主人拍板】尺寸/节点一律保持预制体原样，只换框图/名字底牌/立绘。
        // 【2026-10-23 主人拍板】quxiao 红「−」下架钮作废：队列中的佣兵不许取消（防抽奖池变小），
        // 换人走已拥有列表卡详情弹窗的「替换」；节点在预制体保留，代码只负责压掉不点亮。
        if (qxTr != null) qxTr.gameObject.SetActive(false);
        if (suoTr != null) suoTr.gameObject.SetActive(false);
        SetEmptySlotMask(slot, false);
    }

    /// <summary>
    /// 【2026-12-28 主人拍板】空槽卡面遮罩：已解锁、未上阵的格子压一层半透明黑，
    /// 中央居中显示「空位」，把「普通头像框」美术自带的剪影占位弱化成背景。
    /// 节点一次性建好（按名字幂等复用），填充佣兵/锁格时整体隐藏；矩形对齐 Iconmask 立绘区，
    /// 不盖名字底牌，也不动预制体手摆值。
    /// </summary>
    void SetEmptySlotMask(GameObject slot, bool on)
    {
        var maskTr = slot.transform.Find("EmptyMask");
        if (!on)
        {
            if (maskTr != null && maskTr.gameObject.activeSelf) maskTr.gameObject.SetActive(false);
            return;
        }

        if (maskTr == null)
        {
            var faceTr = slot.transform.Find("Iconmask");
            var faceRt = faceTr as RectTransform;
            var faceImg = faceTr != null ? faceTr.GetComponent<Image>() : null;
            // 复用 Iconmask 的立绘遮罩图做形状（无新美术资源）：黑色块跟随圆角轮廓，不露方角
            var img = NewImage(slot.transform, "EmptyMask", new Color(0f, 0f, 0f, 0.45f));
            img.sprite = faceImg != null ? faceImg.sprite : null;
            img.type = faceImg != null ? faceImg.type : Image.Type.Simple;
            var rt = img.rectTransform;
            if (faceRt != null)
            {
                rt.anchorMin = faceRt.anchorMin;
                rt.anchorMax = faceRt.anchorMax;
                rt.pivot = faceRt.pivot;
                rt.anchoredPosition = faceRt.anchoredPosition;
                rt.sizeDelta = faceRt.sizeDelta;
            }

            var txt = MakeText(rt, "EmptyText", "空位", 40);
            txt.fontStyle = FontStyle.Bold;
            txt.color = new Color(1f, 0.96f, 0.9f, 0.95f);
            maskTr = rt;
        }

        maskTr.SetAsLastSibling();                   // 盖在立绘/剪影之上
        if (!maskTr.gameObject.activeSelf) maskTr.gameObject.SetActive(true);
    }

    /// <summary>池格缺 Role（Slot1-4）时运行时从 top 池模板 Slot0 克隆一份，布局参数原样复制。
    /// （2026-10-17 注：Role 来源必须仍是池 Slot0——列表模板 Panel/Slot 的 Role 被主人停在场外，不能当源）</summary>
    void EnsurePoolSlotRole(GameObject slot)
    {
        if (slot.transform.Find("Role") != null) return;
        GameObject tmpl = null;
        for (int i = 0; i < _poolSlots.Count; i++)
            if (_poolSlots[i] != null && _poolSlots[i].name == "Slot0") { tmpl = _poolSlots[i]; break; }
        if (tmpl == null && _poolSlots.Count > 0) tmpl = _poolSlots[0];
        if (tmpl == null) return;
        var src = tmpl.transform.Find("Role");
        if (src == null) return;
        var clone = Object.Instantiate(src.gameObject);
        clone.name = "Role";
        clone.transform.SetParent(slot.transform, false);
        var srt = src as RectTransform;
        var crt = clone.GetComponent<RectTransform>();
        if (srt != null && crt != null)
        {
            crt.anchorMin = srt.anchorMin;
            crt.anchorMax = srt.anchorMax;
            crt.pivot = srt.pivot;
            crt.anchoredPosition = srt.anchoredPosition;
            crt.sizeDelta = srt.sizeDelta;
            crt.localScale = srt.localScale;
        }
    }

    // ============================================================
    // 卡片构建（统一头像，主人拍板）
    // ============================================================

    // 【2026-10-23 主人拍板】BuildMercFace 已删除：唯一调用点在被废弃的 RefreshReplacePanel 里。
}
