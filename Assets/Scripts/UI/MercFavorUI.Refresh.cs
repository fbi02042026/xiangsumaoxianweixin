using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 佣兵好感界面 partial —— 面板/礼物/羁绊刷新（纯位移拆出，无逻辑改动）
public partial class MercFavorUI
{
    // ———————— 刷新 ————————

    void Select(int idx)
    {
        if (idx < 0 || idx >= _mercIds.Length || _mercIds[idx] == null) return;
        _selected = idx;
        RefreshAll();
    }

    SaveData Data => SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;

    void RefreshAll()
    {
        var d = Data;
        if (d == null) return;
        MercFavorSystem.EnsureTalkDay(d);

        // 左列表：已拥有佣兵（花名册表序过滤 unlocked），可滚动、不封顶 6 格（2026-10-27 主人拍板）
        if (_mercIds == null)
        {
            var all = MercRosterDefs.All;
            // 【2026-11-16 主人拍板】左列按稀有度排序：传奇→稀有→普通，同档保持花名册表序（稳定）。
            // 只排序展示顺序，不改解锁/好感数据；排序做在 _mercIds 一次成型处，行渲染/选中索引全沿用。
            var tierOrder = new List<string>();
            for (int tier = (int)MercRosterDefs.MercRarity.Legendary;
                 tier >= (int)MercRosterDefs.MercRarity.Common; tier--)
                for (int i = 0; i < all.Count; i++)
                    if ((int)all[i].Rarity == tier && d.IsMercUnlocked(all[i].HireId))
                        tierOrder.Add(all[i].HireId);
            _mercIds = tierOrder.ToArray();
        }

        // 【2026-10-31】一个佣兵都没有时：RefreshMercPanel 会因 hireId 为空直接 return，
        // 右侧就露出 prefab 里预置的立绘/名字（假数据）。这里直接拦掉并给出去处。
        if (_mercIds.Length == 0)
        {
            GlobalToastUI.Show("还没有佣兵。先去酒馆「佣兵招募」招一位，再来聊。", true);
            Close();
            return;
        }

        // 默认选中：外部指定 hireId → 找它；否则第一个
        if (_selected < 0)
        {
            int want = -1;
            if (!string.IsNullOrEmpty(_initialHireId))
            {
                for (int i = 0; i < _mercIds.Length; i++)
                    if (_mercIds[i] == _initialHireId) { want = i; break; }
            }
            _selected = want >= 0 ? want : (_mercIds.Length > 0 ? 0 : -1);
        }

        // 保证行数 = 已拥有数（超出 6 个克隆 Row_0 补行），并布位 / 设内容高 / 滚到选中
        EnsureRowCount(_mercIds.Length);

        // 左列表渲染
        for (int i = 0; i < _mercIds.Length; i++)
        {
            if (i >= _rowGos.Count || _rowGos[i] == null) continue;
            _rowGos[i].SetActive(true);
            var sp = MercPortraitSprites.GetHead(_mercIds[i]);
            if (sp != null && i < _rowIcons.Count && _rowIcons[i] != null) _rowIcons[i].sprite = sp;
            // 【2026-11-16 主人拍板恢复】头像框随本格佣兵稀有度换三档（唯一入口 LoadTavernCardFrame，普通银/稀有蓝/传奇金）。
            // 旧「按 prefab 效果来、代码不换框」口径作废——主人当场指出边框必须随稀有度变化。
            if (i < _rowBgs.Count && _rowBgs[i] != null)
            {
                if (MercRosterDefs.TryGetByHireId(_mercIds[i], out var rowDef))
                    _rowBgs[i].sprite = MercHireSession.LoadTavernCardFrame(rowDef.Rarity);
                else
                    Debug.LogError(LogTag + "花名册里查不到佣兵 " + _mercIds[i] + "，头像框不换（表被改过？）");
            }
        }
        // 左列每格好感百分比（2026-10-27 主人拍板：爱心旁显示当前进度；FavorPct 由 Tools/好感界面/第三批构建 生成）
        for (int i = 0; i < _mercIds.Length && i < _rowPcts.Count; i++)
        {
            if (_rowPcts[i] == null) continue;
            float ratio = Mathf.Clamp01(MercFavorSystem.GetFavor(d, _mercIds[i]) / (float)MercFavorDefs.FavorMax);
            _rowPcts[i].text = Mathf.RoundToInt(ratio * 100f) + "%";
        }
        // 多余行（正常不会有多余，随 GO 销毁；此处保险隐藏）
        for (int i = _mercIds.Length; i < _rowGos.Count; i++)
            if (_rowGos[i] != null) _rowGos[i].SetActive(false);

        RefreshMercPanel(d);
        RefreshGifts(d);
    }

    void RefreshMercPanel(SaveData d)
    {
        string hireId = _currentHireId;
        if (string.IsNullOrEmpty(hireId)) return;
        if (!MercRosterDefs.TryGetByHireId(hireId, out var def))
        {
            Debug.LogError(LogTag + "花名册里查不到佣兵 " + hireId + "（表被改过？）");
            return;   // fail closed：查不到就整块不刷，不给半套 UI
        }

        // 立绘 / 头像：取不到保留 prefab 原图（不造图）
        // 【2026-11-11 主人拍板「所有头像立绘都是该佣兵自己的立绘」】Top1 头像区（Iconmask/Icon，
        // prefab 摆的就是整幅佣兵立绘 1171×1345、preserveAspect=1）同样用 GetStand 的整幅立绘替换，
        // 不再用 MercHead 200×200 方头像覆盖——方图与 prefab 原图尺寸不同，preserveAspect 下会改变显示大小。
        var stand = MercPortraitSprites.GetStand(hireId);
        if (stand != null) _standIcon.sprite = stand;
        if (stand != null) _headIcon.sprite = stand;

        // 【2026-11-16 主人拍板定稿】右侧半身像区（Top/mask + Top/bg）用 prefab 摆好的酒馆内景背景，代码不设图。
        // 根因：mask 与 bg 几何完全重叠（都 835×470）、mask 渲染在 bg 之上；三档稀有度头像框卡片是
        // 不透明整图（深蓝底+剪影+银柱），设到 mask 上会整个盖住 bg 的酒馆内景——即主人反馈的「背景没有了」。
        // 稀有度换框只在左列头像列表（见 RefreshAll）；右侧不换图，回归 2026-10-27「mask 只做裁剪」口径。
        // _standFrame / _standFrameBg 保留绑定不设图（死字段只报告不清理，铁律 18）。
        // 立绘只按 hireId 提供 sprite 内容，显示尺寸 / preserveAspect 全交给 prefab 节点。

        // 名字（2026-11-16 主人拍板）：只写真名，不拼外号（花名册 Nickname 字段此处不用）
        if (_nameText != null)
            _nameText.text = def.Name;

        // 好感进度（2026-10-31 主人拍板）：爱心本体就是进度条——每颗心内部随进度一点点涨满，
        // 不是数值够 10 就整颗一下点亮。实现：实心（爱心N 本体）常驻满图铺底，
        // 空心（子节点）改 Filled 竖向裁剪、fillAmount = 1 − 该心进度（fillOrigin=Top）：
        // 空心从上往下缩、底下的粉色实心从下往上一点点露出；满一颗时空心整体隐藏。
        // （空心图中心不透明、又画在实心之上，直接给实心做 Filled 会被它盖住——裁空心才能露出填充。）
        int favor = MercFavorSystem.GetFavor(d, hireId);
        for (int i = 0; i < MercFavorDefs.HeartCount; i++)
        {
            float frac = Mathf.Clamp01(
                (favor - i * MercFavorDefs.FavorPerHeart) / (float)MercFavorDefs.FavorPerHeart);
            var fill = _heartFills != null && i < _heartFills.Length ? _heartFills[i] : null;
            var empty = _heartEmpties != null && i < _heartEmpties.Length ? _heartEmpties[i] : null;
            if (fill != null) fill.enabled = true;   // 实心铺底常显，露出多少由空心裁剪决定
            if (empty == null) continue;
            empty.enabled = frac < 1f;               // 满一颗 = 空心整体隐藏
            if (frac < 1f)
            {
                if (empty.type != Image.Type.Filled)
                {
                    empty.type = Image.Type.Filled;
                    empty.fillMethod = Image.FillMethod.Vertical;
                    empty.fillOrigin = (int)Image.OriginVertical.Top;   // 空心从上往下退 → 实心从下往上亮
                }
                empty.fillAmount = 1f - frac;
            }
        }

        // 【T5】顶部「当前/满值」好感数值（真源唯一：GetFavor + FavorMax）
        if (_favorValueText != null) _favorValueText.text = favor + "/" + MercFavorDefs.FavorMax;

        // 【T4】一天一轮、一轮一问：可聊 = 今天的题；已聊 = 展示明天的题（下一题次日才真正可答）。
        // 换题动画期间跳过本区，避免把气泡里的回话 / 新题覆盖掉（动画结束会 RefreshAll 收口）。
        if (!_talkAnimating)
        {
            bool canTalk = MercFavorSystem.CanTalk(d, hireId);
            int dayKey = canTalk ? MercFavorSystem.TodayKey() : MercFavorSystem.TomorrowKey();
            int talkIdx = MercFavorDefs.TalkIndexOfDay(hireId, dayKey);
            MercFavorDefs.GetTalk(hireId, talkIdx, out var question, out var options, out _);
            if (_questionText != null) _questionText.text = question;

            for (int i = 0; i < MercFavorDefs.DialogueOptionCount; i++)
            {
                _talkBtns[i].interactable = canTalk;
                if (_talkImgs[i] != null)
                    _talkImgs[i].color = canTalk ? _talkImgOrigColor : DisabledLabelColor;
                if (_talkTexts[i] != null) _talkTexts[i].text = options[i];
            }
        }

        // 底部羁绊区
        if (_mapNameText != null) _mapNameText.text = MercFavorDefs.BondMapName(hireId);
        bool full = MercFavorSystem.IsBondOpen(d, hireId);
        bool cleared = MercFavorSystem.IsBondCleared(d, hireId);
        // 【2026-11-09 口径】满好感只是开门、通关才加属性：顶部面板压暗把两态在视觉上分开。
        // S0 不变暗 / S1「好感值已满」/ S2「羁绊已建立」。
        ApplyBondFullOverlay(cleared ? "羁绊已建立" : full ? "好感值已满" : null);
        // 【T5】满好感遮罩是运行时后建、层级在上；把数值文本提到最上层，避免「当前/满值」被黑罩压暗。
        if (_favorValueText != null) _favorValueText.transform.SetAsLastSibling();
        // 【2026-11-16 主人拍板】底部说明文案用 prefab 里摆好的原文（Info 节点，字体/字号都已设好），
        // 代码不再写死覆盖三态文案。状态区分仍由顶部压暗 ApplyBondFullOverlay + 按钮文字体现。
        _bondBtn.interactable = full && !cleared;
        if (_bondBtnLabel != null)
        {
            _bondBtnLabel.text = cleared ? "已建立" : full ? "可挑战" : "未开放";
            // 禁用压灰用存档色恢复原色（不改 prefab 摆好的颜色值，只在禁/可用间切换）
            _bondBtnLabel.color = _bondBtn.interactable ? _bondLabelOrigColor : DisabledLabelColor;
        }
    }

    void RefreshGifts(SaveData d)
    {
        // 模板隐藏是常态：panl 本体只在「第一个礼物」时复用，其余克隆
        ClearGiftClones();

        var gifts = MercFavorDefs.Gifts;
        int shown = 0;
        bool useScroll = _giftContent != null;    // 第三批 GiftScroll 结构已构建（Tools/好感界面/第三批构建）
        float step = _giftTemplate.sizeDelta.x;   // 旧定位（结构未构建时的过渡路径）：步进 = 模板自身宽（不发明布局数值）
        Vector2 basePos = _giftTemplate.anchoredPosition;
        for (int i = 0; i < gifts.Length; i++)
        {
            int count = d.GetFavorGiftCount(gifts[i].Id);
            if (count <= 0) continue;

            RectTransform slot;
            if (useScroll)
            {
                // 新结构：克隆进 Content，排布交给 Content 上的 HorizontalLayoutGroup（prefab 内可调）
                slot = Object.Instantiate(_giftTemplate, _giftContent);
                slot.gameObject.SetActive(true);          // 模板在 prefab 里常态隐藏，克隆激活
                slot.name = "gift_" + gifts[i].Id;
            }
            else if (shown == 0)
            {
                slot = _giftTemplate;
                slot.gameObject.SetActive(true);
            }
            else
            {
                slot = Object.Instantiate(_giftTemplate, _giftTemplate.parent);
                slot.name = "gift_" + gifts[i].Id;
                // 横排步进 = 模板自身宽度：主人点名的「礼物横排列表」列表填充必要介入（铁律 20 例外注明）
                slot.anchoredPosition = basePos + new Vector2(step * shown, 0f);
            }
            shown++;

            var iconT = slot.Find("Iconbg/Icon");
            var icon = iconT != null ? iconT.GetComponent<Image>() : null;
            var sp = Resources.Load<Sprite>(gifts[i].IconPath);
            if (icon != null && sp != null) icon.sprite = sp;
            else if (sp == null) Debug.LogError(LogTag + "礼物图标加载失败：" + gifts[i].IconPath);

            var nameT = slot.Find("Iconbg/Name");
            var nameTx = nameT != null ? nameT.GetComponent<Text>() : null;
            if (nameTx != null)
            {
                // 【2026-10-31 主人拍板】文字行 = 品质标签(着色) + 名字 + 好感值；数量挪到右下角爱心角标
                string qTag = MercFavorDefs.QualityName(gifts[i].Quality);
                nameTx.text = "【" + qTag + "】" + gifts[i].Name + " +" + gifts[i].Favor;
                if (ColorUtility.TryParseHtmlString("#" + MercFavorDefs.QualityColorHex(gifts[i].Quality), out var qc))
                    nameTx.color = qc;
            }
            EnsureCountBadge(slot, count);   // 右下角爱心数量角标（照设计稿）

            string giftId = gifts[i].Id;
            var btn = slot.GetComponent<Button>();
            if (btn == null) btn = slot.gameObject.AddComponent<Button>();   // Unity 伪 null 不能走 ?? 判空
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => OnGiftClicked(giftId));

            // 命中区覆盖整槽（2026-10-27 二批）：panl 本体无 Image，按钮没有可点的自身 Graphic，
            // 默认只能点到子节点图上；补一块透明命中图作 targetGraphic（画在子图之下，纯命中用）
            if (slot.GetComponent<Image>() == null)
            {
                var hitImg = slot.gameObject.AddComponent<Image>();
                hitImg.color = new Color(1f, 1f, 1f, 0f);
                hitImg.raycastTarget = true;
                btn.targetGraphic = hitImg;
            }

            // 按压反馈：UICanvasSetup.ApplyPopup 先于 BindNodes 执行，运行时补的按钮没被自动挂。
            // 注意 AttachUnder 的 ShouldSkip 会跳过全透明命中层，故对漏挂的直接补组件
            //（缩放反馈仍生效；变暗作用在透明图上无视觉副作用）
            if (slot.GetComponent<UiButtonPressFeedback>() == null)
            {
                UiButtonPressFeedback.AttachUnder(slot);   // prefab 已挂（第三批构建）就跳过，防重复
                if (slot.GetComponent<UiButtonPressFeedback>() == null)
                    slot.gameObject.AddComponent<UiButtonPressFeedback>();   // AttachUnder 会跳过全透明命中层，此处兜底
            }
        }

        if (_giftScrollGo != null) _giftScrollGo.SetActive(shown > 0);   // 新结构：没礼物整排隐藏
        else if (shown == 0)
        {
            _giftTemplate.gameObject.SetActive(false);   // 没有礼物：整排隐藏（来源 = 每日回礼 + 礼物副本掉落，见 SaveData.favorGifts）
        }
        // 模板本体一律不参与显示：prefab 里 panl 可能是激活态，新结构分支不隐藏会露出「好感+99」占位卡
        if (useScroll && _giftTemplate != null) _giftTemplate.gameObject.SetActive(false);

        // 空行提示（2026-10-31 主人拍板：行框 Tile/bg 留着，框上写提示文案）
        var tip = EnsureGiftEmptyTip();
        if (tip != null) tip.gameObject.SetActive(shown == 0);
    }

    /// <summary>
    /// 【2026-11-09】好感满 / 羁绊已建立时，顶部面板压暗 + 居中文字。
    /// 运行时建节点，预制体一字不动；遮罩 raycastTarget=false，对话 / 送礼点击不受影响。
    /// 传 null = S0（未满），只隐藏遮罩；节点认不出 LogError，不静默造半套 UI。
    /// </summary>
    void ApplyBondFullOverlay(string label)
    {
        var top = transform.Find("Panel/Right/Top") as RectTransform;
        if (top == null)
        {
            Debug.LogError(LogTag + "缺 Panel/Right/Top 节点，好感满遮罩挂不上（结构被改过？）");
            return;
        }

        var exist = top.Find("BondFullOverlay");
        GameObject go;
        if (exist != null)
        {
            go = exist.gameObject;
        }
        else
        {
            var font = GameFonts.GetChinese();
            if (font == null)
            {
                Debug.LogError(LogTag + "PixelFont 字体取不到，好感满遮罩不建（不拿其它字体顶替）");
                return;
            }
            go = new GameObject("BondFullOverlay", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(top, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.color = new Color(0f, 0f, 0f, 0.6f);
            img.raycastTarget = false;

            var textGo = new GameObject("Label", typeof(RectTransform));
            textGo.transform.SetParent(go.transform, false);
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 0.5f);
            trt.pivot = new Vector2(0.5f, 0.5f);
            trt.anchoredPosition = Vector2.zero;
            trt.sizeDelta = new Vector2(360f, 60f);
            var t = textGo.AddComponent<Text>();
            t.font = font;
            t.fontSize = 36;   // fusion-pixel 12px 点阵的整倍数
            t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
        }

        bool show = !string.IsNullOrEmpty(label);
        go.SetActive(show);
        if (!show) return;
        var labelText = go.transform.Find("Label")?.GetComponent<Text>();
        if (labelText == null)
        {
            Debug.LogError(LogTag + "好感满遮罩缺 Label 节点（结构被改过？）");
            return;
        }
        labelText.text = label;
        go.transform.SetAsLastSibling();
    }
}
