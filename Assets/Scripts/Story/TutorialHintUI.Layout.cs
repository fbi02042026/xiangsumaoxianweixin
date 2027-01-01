using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// TutorialHintUI 布局摆放与指针动画（2026-12-29 从 TutorialHintUI.cs 纯位移拆出，内容原样未改）。
/// 遮罩原色缓存、RefreshLayout、PlaceForRect/PlaceBanner、指针滑动与跟随框测。
/// </summary>
public partial class TutorialHintUI
{
    /// <summary>
    /// 【2026-12-22】首次使用时缓存四条遮罩的原色（预制体 / Build 两路径都覆盖）。
    /// 之后软遮罩把 alpha 压到 SoftDimAlpha，硬引导与纯软引导还原此原色，互不串味。
    /// </summary>
    void CacheDimColors()
    {
        if (_dimOriginalColors != null) return;
        Color[] colors = new Color[_dims != null ? _dims.Length : 4];
        for (int i = 0; i < colors.Length; i++)
        {
            Image img = _dims != null && i < _dims.Length && _dims[i] != null
                ? _dims[i].GetComponent<Image>() : null;
            colors[i] = img != null ? img.color : new Color(0f, 0f, 0f, 0.38f);
        }
        _dimOriginalColors = colors;
    }

    /// <summary>
    /// 【2026-12-22】按本次引导是否软遮罩设置遮罩颜色：软=0.55 压暗，硬/普通=原色。
    /// 只改 alpha，RGB 沿用原色（保持黑带色调一致）；_dims 为空时静默跳过。
    /// </summary>
    void ApplyDimColors(bool soft)
    {
        if (_dims == null) return;
        CacheDimColors();
        for (int i = 0; i < _dims.Length; i++)
        {
            if (_dims[i] == null) continue;
            var img = _dims[i].GetComponent<Image>();
            if (img == null) continue;
            Color c = i < _dimOriginalColors.Length ? _dimOriginalColors[i] : img.color;
            img.color = soft ? new Color(c.r, c.g, c.b, SoftDimAlpha) : c;
        }
    }

    void SetDimsActive(bool on)
    {
        if (_dims == null) return;
        for (int i = 0; i < _dims.Length; i++)
        {
            if (_dims[i] != null)
                _dims[i].gameObject.SetActive(on);
        }
    }

    void RefreshLayout()
    {
        if (!HasUsableFollow())
        {
            // 目标没了（换场景 / 节点被隐藏或重建）：必须收掉遮罩与挖空，
            // 否则四条黑带会盖在新界面上、并且全屏挡点击。
            // 但**横幅要沿用上一次的位置** —— 原来这里直接 PlaceBanner(null)，
            // 会把引导条甩到「无目标」的默认位置（root 高度 +32%，屏幕偏上），
            // 表现就是「拖动技能顺序的引导跑到场景上面去了」（G）。
            SetDimsActive(false);
            if (_holeRt != null) _holeRt.gameObject.SetActive(false);
            HidePointer();
            if (_hasLastFollowRect)
                PlaceForRect(_lastMinX, _lastMaxX, _lastMinY, _lastMaxY, ghost: true);
            else
                PlaceBanner(null);
            return;
        }

        if (!TryGetFollowLocalRect(out float minX, out float maxX, out float minY, out float maxY))
            return;   // 这一帧量不到就保持上一帧画面，不要乱跳

        _hasLastFollowRect = true;
        _lastMinX = minX;
        _lastMaxX = maxX;
        _lastMinY = minY;
        _lastMaxY = maxY;
        PlaceForRect(minX, maxX, minY, maxY, ghost: false);
    }

    /// <summary>
    /// 目标是否还可用。注意必须用 Unity 的 null 比较：
    /// 目标 RectTransform 被 Destroy 后，引用本身不为 null，但 == null 成立。
    /// </summary>
    bool HasUsableFollow()
    {
        if (_follow == null) return false;
        var go = _follow.gameObject;
        return go != null && go.activeInHierarchy;
    }

    /// <summary>
    /// 按目标矩形摆放遮罩 / 挖空 / 手指 / 横幅。
    /// ghost=true 表示目标已失效，只沿用位置，**不画任何遮挡**（避免挡住点击）。
    /// </summary>
    void PlaceForRect(float rawMinX, float rawMaxX, float rawMinY, float rawMaxY, bool ghost)
    {
        float pad = 8f;
        float minX = rawMinX - pad;
        float maxX = rawMaxX + pad;
        float minY = rawMinY - pad;
        float maxY = rawMaxY + pad;

        var root = transform as RectTransform;
        if (root == null) return;
        float left = root.rect.xMin;
        float right = root.rect.xMax;
        float bot = root.rect.yMin;
        float top = root.rect.yMax;

        // 【2026-12-22】软遮罩也要挖空：软引导(_softDim)同样画四周黑带、给目标留亮洞。
        bool punch = (_hard || _softDim) && !ghost;

        if (punch && _dims != null && _dims.Length == 4)
        {
            PlaceStrip(_dims[0], left, right, maxY, top);
            PlaceStrip(_dims[1], left, right, bot, minY);
            PlaceStrip(_dims[2], left, minX, minY, maxY);
            PlaceStrip(_dims[3], maxX, right, minY, maxY);
            SetDimsActive(true);
        }
        else
        {
            SetDimsActive(false);
        }

        if (_holeRt != null)
        {
            // 【2026-12-22】Hole 是转发点击的按钮，只允许硬引导设；软遮罩只要视觉挖空，
            // 不设 Hole，否则透明按钮会吞掉目标点击。软遮罩下目标本来就点得到（射线未开）。
            bool showHole = _hard && !ghost;
            _holeRt.gameObject.SetActive(showHole);
            if (showHole) PlaceStrip(_holeRt, minX, maxX, minY, maxY);
        }

        if (ghost)
        {
            HidePointer();
            PlaceBannerGhost(rawMinX, rawMaxX, rawMinY, rawMaxY);
            return;
        }

        float centerX = (minX + maxX) * 0.5f;

        // 指尖始终落在 anchoredPosition 上（pivot 顶部）：
        // 上方模式旋转 180°，手身往上伸，不会盖住按钮；上方塞不下才退回下方朝上指。
        float handH = _pointerRt != null ? _pointerRt.sizeDelta.y : HandSize;
        const float gap = 10f;
        if (_joystickCircleOnce)
        {
            // 【2026-12-25】画圈演示：手身朝上（旋转 180°，指尖落在 anchoredPosition），
            // 落点由 UpdatePointerMotion 每帧贴住演示摇杆球，这里先给目标区域中心作初始位。
            _pointerAbove = true;
            _pointerTarget = ClampPointerTarget(root, new Vector2(centerX, (minY + maxY) * 0.5f));
            if (_pointerRt != null)
                _pointerRt.localRotation = Quaternion.Euler(0f, 0f, 180f);
        }
        else if (_joystickSwipeOnce)
        {
            // 【2026-12-24】摇杆区滑动：指尖落在目标矩形内（触控带中线），手身朝上（旋转 180°，不占屏幕底边），
            // 左右界取目标矩形内缩 12%（再夹进屏内），UpdatePointerMotion 在两点之间平滑往返。
            _pointerAbove = true;
            float cy = Mathf.Clamp((minY + maxY) * 0.5f, bot + 12f, top - handH - 8f);
            _pointerTarget = ClampPointerTarget(root, new Vector2(centerX, cy));
            float halfHandW = (_pointerRt != null ? _pointerRt.sizeDelta.x : HandSize) * 0.5f;
            float minBound = root.rect.xMin + halfHandW + 6f;
            float maxBound = root.rect.xMax - halfHandW - 6f;
            float inset = (maxX - minX) * 0.12f;
            _joystickSwipeLeftX = Mathf.Clamp(minX + inset, minBound, maxBound);
            _joystickSwipeRightX = Mathf.Clamp(maxX - inset, minBound, maxBound);
            if (_joystickSwipeRightX < _joystickSwipeLeftX)
                _joystickSwipeRightX = _joystickSwipeLeftX;
            if (_pointerRt != null)
                _pointerRt.localRotation = Quaternion.Euler(0f, 0f, 180f);
        }
        else if (_horizontalPointerOnce)
        {
            // 【2026-11-25】横指：手放到目标侧边（贴屏幕左的任务栏 → 手在右侧朝左指），
            // 指尖（pivot 在顶部）落在 anchoredPosition，旋转 ±90° 改指向。
            bool placeRight = centerX <= 0f;
            _pointerAbove = false;   // 手在侧边，不占上方空间，横幅不预留手部让位
            _pointerTarget = new Vector2(placeRight ? maxX + gap : minX - gap, (minY + maxY) * 0.5f);
            _pointerTarget = ClampPointerTarget(root, _pointerTarget);
            if (_pointerRt != null)
                _pointerRt.localRotation = Quaternion.Euler(0f, 0f, placeRight ? 90f : -90f);
        }
        else
        {
            _pointerAbove = (maxY + gap + handH) <= (top - 8f);
            if (_pointerAbove)
                _pointerTarget = new Vector2(centerX, maxY + gap);
            else
                _pointerTarget = new Vector2(centerX, minY - gap);
            _pointerTarget = ClampPointerTarget(root, _pointerTarget);
            if (_pointerRt != null)
                _pointerRt.localRotation = Quaternion.Euler(0f, 0f, _pointerAbove ? 180f : 0f);
        }

        // 气泡模式没有手，横幅不需要给手让位（让位会把气泡推离按钮，尖角就指不上了）
        // 【2026-11-16】尖角朝上：气泡摆到目标下方、尖角指上方按钮 → 目标传上沿 maxY
        bool pointUp = _bannerSpriteOverride != null && _bubblePointUpOnce;
        PlaceBanner(new Vector2(centerX, pointUp ? maxY : minY), maxY, top, bot,
            _bannerSpriteOverride != null ? 0f : (_pointerAbove ? handH + gap : 0f));
    }

    /// <summary>目标失效时的横幅落位：贴着上一次目标的下沿，不再用「无目标」的屏幕偏上默认值。</summary>
    void PlaceBannerGhost(float minX, float maxX, float minY, float maxY)
    {
        var root = transform as RectTransform;
        if (root == null || _bannerRt == null) return;
        PlaceBanner(new Vector2((minX + maxX) * 0.5f, minY), maxY,
                    root.rect.yMax, root.rect.yMin, 0f);
    }

    /// <summary>文字横幅：高度随文字行数自适应（下限 100 不改变原观感，上限 340 防刷屏）。</summary>
    void PlaceBanner(Vector2? target, float targetTop = 0f, float top = 0f, float bot = 0f,
        float extraTopClearance = 0f)
    {
        if (_bannerRt == null) return;
        var root = transform as RectTransform;
        if (root == null) return;

        // 【2026-11-25】一次性「气泡出屏 / 文字留屏」：只对本条 Show 生效，Hide 随 layout 清空。
        bool keepTextIn = _bannerSpriteOverride != null && !SideTip
            && _activeLayout.HasValue && _activeLayout.Value.BubbleAllowOffscreenKeepTextIn;

        // 左右各留 8px（2026-10-10 主人要横幅尽量大：原各 12px）
        // 2026-11-07 主人当场「边框缩小点」：左右各留 24px，720 逻辑宽下框宽 704→672；
        // BannerPadX 同步 56→40，文字可用宽度仍是 592，行数不会被挤多。
        float width = Mathf.Max(280f, root.rect.width - 48f);
        // 2026-09-28 主人反馈：字多时溢出底框 —— 高度改为按文字实测行高自适应（原写死 100）。
        float bannerH = MeasureBannerHeight(width);
        // 【2026-10-31】气泡模式（自定义底框 = 带尖角的气泡）：按原图比例等比放大到 2 倍宽
        //（正常 720 宽屏 → 400×192），高度跟着比例走、不按文字自适应 —— 像素气泡拉伸会变形；
        // 水平对准目标中心，让底部尖角正好指在目标上（原来 x 恒为 0，只能指屏幕中线）。
        float x = 0f;
        if (_bannerSpriteOverride != null)
        {
            width = CurBubbleWidth;
            bannerH = CurBubbleHeight;
            if (target.HasValue)
            {
                if (SideTip)
                {
                    // 侧放：整框旋 90°，屏幕显示宽 = 原高度；尖角在侧边正中，
                    // 气泡中心按「显示宽/2 + 留白」推开，尖角即落在目标中心旁 SideTipGap。
                    float displayW = bannerH;
                    x = target.Value.x + (SideBubbleOnRight(target.Value.x) ? 1f : -1f)
                        * (displayW * 0.5f + SideTipGap);
                    x = Mathf.Clamp(x, root.rect.xMin + displayW * 0.5f + 4f,
                                       root.rect.xMax - displayW * 0.5f - 4f);
                }
                else if (keepTextIn)
                {
                    // 【2026-11-25】气泡本体允许出屏：中心直接对齐目标，尖角严丝合缝；
                    // 文字靠下面的 offset 补偿留在屏内，不跟着气泡出屏。
                    // 【2026-11-25 追加】一次性水平偏移：只按本条 layout 给的值挪，默认 0 = 原样。
                    x = target.Value.x + (_activeLayout.HasValue ? _activeLayout.Value.BubbleOffsetX : 0f);
                }
                else
                    x = Mathf.Clamp(target.Value.x,
                                    root.rect.xMin + width * 0.5f + 8f,
                                    root.rect.xMax - width * 0.5f - 8f);
            }
        }
        _bannerRt.anchorMin = _bannerRt.anchorMax = new Vector2(0.5f, 0.5f);
        _bannerRt.pivot = new Vector2(0.5f, 0.5f);
        _bannerRt.sizeDelta = new Vector2(width, bannerH);

        // 【2026-11-07 主人当场「直接让字往上点就行」】气泡底框下方有尖角，文字整体上抬一点；
        // 上下 offset 同加一个值 = 纯平移，文字区高度不变、两行字不会被挤压。普通引导不上抬。
        // 放在 PlaceBanner：每次 Show 都经过，Hide 清掉 override 后下一次普通引导自动还原。
        if (_label != null)
        {
            var lrt = _label.rectTransform;
            // 【2026-11-16】窄气泡（单条覆盖 250×120）里 20px 会顶到上边框 → 按气泡高度等比缩放；
            // 默认 192 高时系数正好 1，四条 400×192 气泡的观感一个像素不动。
            // 【2026-11-16】局部镜像修正：文字节点被 localScale.y=-1 反向补翻后，其 offset 的 y 方向
            // 也跟着镜像（+offsetMin.y 变成屏幕下方），故尖角朝上时 lift 取 +BubbleTextLift 才是原来的屏幕位移。
            float lift = _bannerSpriteOverride != null
                ? (_bubblePointUpOnce ? BubbleTextLift : BubbleTextLift) * (bannerH / BubbleBannerHeight) : 0f;
            // 【2026-11-24】侧放时整框旋 90°，文字节点反向补翻后其局部轴 = 屏幕轴：
            // 中心锚点 + 屏幕尺寸（旋转后屏幕上 = 270 宽 × 130 高的横向气泡）。
            // 文字整体沿屏幕水平方向让出 CurPadX 给侧边尖角；父旋转 ∓90° 时屏幕水平 = 父局部 ±y，
            // 两种选边方向都恰是父局部 y 增大，故 anchoredPosition.y 统一取 +CurPadX。
            if (SideTip && target.HasValue)
            {
                float screenW = bannerH - CurPadX * 2f;
                float screenH = width - CurPadY * 2f;
                lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
                lrt.pivot = new Vector2(0.5f, 0.5f);
                lrt.sizeDelta = new Vector2(screenW, screenH);
                lrt.anchoredPosition = new Vector2(0f, CurPadX);
            }
            else
            {
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.pivot = new Vector2(0.5f, 0.5f);
                // 【2026-11-25】气泡出屏时文字单独补偿回屏内：气泡中心 x 可能贴边或出屏，
                // 文字中心夹到 [屏左+半宽+8, 屏右-半宽-8]，差值就是文字区整体平移量。
                float textShiftX = 0f;
                if (keepTextIn && target.HasValue)
                {
                    float textHalf = (width - CurPadX * 2f) * 0.5f;
                    float safeCenter = Mathf.Clamp(x,
                        root.rect.xMin + textHalf + 8f,
                        root.rect.xMax - textHalf - 8f);
                    textShiftX = safeCenter - x;
                }
                lrt.offsetMin = new Vector2(CurPadX + textShiftX, CurPadY + lift);
                lrt.offsetMax = new Vector2(-CurPadX + textShiftX, -CurPadY + lift);
            }
        }

        bool hasText = _label != null && !string.IsNullOrEmpty(_label.text);
        _bannerRt.gameObject.SetActive(hasText);

        if (!target.HasValue)
        {
            // 【2026-11-21 主人拍板】选职业介绍要把横幅上移一点，用一次性比例出口，只此一条生效；
            // 0 = 走原默认 0.32f，其余引导观感零变化。
            float yRatio = _bannerNoTargetYRatioOnce > 0f ? _bannerNoTargetYRatioOnce : 0.32f;
            _bannerRt.anchoredPosition = new Vector2(x, root.rect.height * yRatio);
            // 【2026-11-24】侧放是有目标的一次性形态；无目标一律回正，防旋转/锚点串到别的引导
            _bannerRt.localRotation = Quaternion.identity;
            if (_label != null)
            {
                var lrt = _label.rectTransform;
                lrt.localRotation = Quaternion.identity;
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.pivot = new Vector2(0.5f, 0.5f);
            }
            return;
        }

        float half = bannerH * 0.5f;
        float y;
        if (SideTip)
        {
            // 侧放：旋转后屏幕高 = 原宽度(130)，横向宽扁 → 整框可以留在屏内，尖角在侧边中央对准目标中心。
            float displayHalf = width * 0.5f;
            y = (target.Value.y + targetTop) * 0.5f;
            y = Mathf.Clamp(y, bot + displayHalf + 12f, top - displayHalf - 12f);
            float angle = SideBubbleOnRight(target.Value.x) ? -90f : 90f;
            _bannerRt.localRotation = Quaternion.Euler(0f, 0f, angle);
            if (_label != null) _label.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -angle);
        }
        else
        {
            _bannerRt.localRotation = Quaternion.identity;
            if (_label != null) _label.rectTransform.localRotation = Quaternion.identity;
            // 手在按钮上方时，横幅要让开整只手，否则字压在手背上
            // 【2026-11-16】尖角朝上：气泡摆到目标下方（target.Value.y 此刻是目标上沿），尖角指上方按钮
            if (_bubblePointUpOnce)
                y = target.Value.y - 24f - half;
            else
            {
                y = targetTop + 24f + extraTopClearance + half;
                if (y + half > top - 12f)
                    y = target.Value.y - 24f - half;
            }
            // 【2026-12-31】气泡一次性垂直偏移（正上负下）：只作用于带自定义底框的气泡，普通引导不受影响。
            if (_bannerSpriteOverride != null && _activeLayout.HasValue)
                y += _activeLayout.Value.BubbleOffsetY;
            y = Mathf.Clamp(y, bot + half + 12f, top - half - 12f);
        }
        _bannerRt.anchoredPosition = new Vector2(x, y);
    }

    /// <summary>
    /// 【2026-11-23 主人「这类都给我统一，上下要有正常空隙」】横幅上下留白唯一真源。
    /// 取「通用留白 BannerPadY」与「底框九宫格上下边框」的较大者：底框上下边框是贴图上的装饰边（引导底框 55/45），
    /// 留白小于它，字就压在金边和星角上 —— 这也是「有的框看着没空隙」的原因。
    /// 所有普通引导（三职业介绍 / 战斗提示 / 抽奖提示…）都走这一个数，行数多少都只有一个观感。
    /// 气泡模式（自定义底框）高度固定 400×192，不读这里。
    /// </summary>
    float BannerPadYByArt()
    {
        float pad = CurPadY;
        if (_bannerImage == null) return pad;
        var sp = _bannerImage.sprite;
        if (sp == null) return pad;
        float k = _bannerImage.pixelsPerUnit;   // = canvas.referencePPU / sprite.ppu，边框换成本地单位就是这个系数
        if (k <= 0.001f) return pad;
        var bd = sp.border;                     // x=左 y=下 z=右 w=上（贴图像素）
        return Mathf.Max(pad, Mathf.Max(bd.y, bd.w) / k);
    }

    /// <summary>按当前文案与横幅宽度量文字实际高度 + 上下留白（留白见 BannerPadYByArt）。</summary>
    float MeasureBannerHeight(float bannerWidth)
    {
        // 2026-10-10 主人反馈：横幅要尽量大、字不能顶出框外 ——
        // 下限 100→150（单行时框也够大，不贴着字），上限 420→460（长文案照样塞得下）。
        // 2026-11-07 主人当场「上下缩小」：下限 150→120（短文案不再空一大截），上限不动。
        const float minH = 120f;
        const float maxH = 460f;
        if (_label == null || string.IsNullOrEmpty(_label.text)) return minH;
        float textW = Mathf.Max(40f, bannerWidth - CurPadX * 2f); // 与 HintText 左右边距对应
        var settings = _label.GetGenerationSettings(new Vector2(textW, 9999f));
        float pref = _label.cachedTextGeneratorForLayout.GetPreferredHeight(_label.text, settings);
        if (pref <= 0f) return minH;
        // 【2026-11-23 主人「上下要有正常空隙 / 每个都一样」·真根因】
        // pref 是「屏幕像素」高度：动态字体下 TextGenerator 的 scaleFactor = Text.pixelsPerUnit = canvas.scaleFactor，
        // 而这里要写进 sizeDelta（逻辑单位）。不换算回来，同一条文案在 720×1280 上是 154、在 1240×2772 上算成 334，
        // 上下白出一大截；行数越多白得越多 —— 所以同一批框里每个都不一样高。
        float ppu = _label.pixelsPerUnit;
        if (ppu > 0.01f) pref /= ppu;
        // 上下各留 padY，再多给 8 抵消行距取整误差
        float padY = BannerPadYByArt();
        return Mathf.Clamp(Mathf.CeilToInt(pref) + padY * 2f + 8f, minH, maxH);
    }

    void BeginSwipeToTarget()
    {
        if (_pointerRt == null) return;
        var sprite = TutorialPointerArt.Get();
        if (sprite == null) return;

        _pointerHand.sprite = sprite;
        _pointerHand.SetNativeSize();
        var native = _pointerRt.sizeDelta;
        float scale = HandSize / Mathf.Max(native.x, native.y, 1f);
        _pointerRt.sizeDelta = native * scale;
        _pointerRt.gameObject.SetActive(true);
        _pointerActive = true;

        var root = transform as RectTransform;
        if (_joystickCircleOnce)
        {
            // 【2026-12-25】画圈演示：跳过入场缓动，直接进逐帧贴合摇杆球
            _pointerRt.anchoredPosition = _pointerTarget;
            _swipeT = 1f;
            _hasPointerPos = true;
            return;
        }
        if (_joystickSwipeOnce)
        {
            // 【2026-12-24】摇杆区滑动：从目标区域左端入场，先滑到右端，再在左右界之间往返循环。
            _swipeFrom = new Vector2(_joystickSwipeLeftX, _pointerTarget.y);
            _joystickSwipeLoopStarted = false;
            _joystickSwipePhase = 0f;
        }
        else
        {
            _swipeFrom = _hasPointerPos
                ? _pointerRt.anchoredPosition
                : new Vector2(root.rect.xMin + 80f, root.rect.center.y);
        }
        _swipeT = 0f;
        _hasPointerPos = true;
    }

    void UpdatePointerMotion()
    {
        if (!_pointerActive || _pointerRt == null) return;

        if (_joystickCircleOnce)
        {
            // 【2026-12-25】手指贴着演示摇杆球画圈：球心屏幕坐标 → 引导画布本地坐标，两处严格同源
            var hintRoot = transform as RectTransform;
            var joy = BattleJoystick.Instance;
            if (joy != null && joy.DemoActive)
            {
                var canvas = GetComponent<Canvas>();
                Camera cam = canvas != null ? canvas.worldCamera : UICanvasSetup.ResolveUiCamera();
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        hintRoot, joy.DemoFingerScreenPos, cam, out var local))
                {
                    _pointerRt.anchoredPosition = ClampPointerTarget(hintRoot, local);
                    return;
                }
            }
            // 演示已收（玩家开始自己推摇杆）就原地轻微浮动，不再乱追
            _pointerRt.anchoredPosition = ClampPointerTarget(hintRoot, _pointerTarget);
            return;
        }

        Vector2 pos;
        if (_swipeT < 1f)
        {
            _swipeT = Mathf.Clamp01(_swipeT + Time.unscaledDeltaTime / SwipeDur);
            float e = 1f - Mathf.Pow(1f - _swipeT, 3f);
            Vector2 dst = _joystickSwipeOnce
                ? new Vector2(_joystickSwipeRightX, _pointerTarget.y)
                : _pointerTarget;
            pos = Vector2.Lerp(_swipeFrom, dst, e);
        }
        else if (_joystickSwipeOnce)
        {
            // 【2026-12-24】摇杆区滑动：滑到右端后接续往返（相位从 1 起 → 先滑回左端再折返）
            if (!_joystickSwipeLoopStarted)
            {
                _joystickSwipeLoopStarted = true;
                _joystickSwipePhase = 1f;
            }
            _joystickSwipePhase += Time.unscaledDeltaTime * 0.9f;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.PingPong(_joystickSwipePhase, 1f));
            pos = new Vector2(Mathf.Lerp(_joystickSwipeLeftX, _joystickSwipeRightX, t), _pointerTarget.y);
        }
        else if (_horizontalPointerOnce)
        {
            // 【2026-11-25】横指到位后左右循环：沿 X 轴来回摆动（默认引导仍是上下浮动，零影响）
            float x = Mathf.Sin(Time.unscaledTime * 6f) * 12f;
            pos = _pointerTarget + new Vector2(x, 0f);
        }
        else
        {
            float y = Mathf.Sin(Time.unscaledTime * 6f) * 10f;
            pos = _pointerTarget + new Vector2(0f, y);
        }

        var root = transform as RectTransform;
        _pointerRt.anchoredPosition = ClampPointerTarget(root, pos);
    }

    /// <summary>引导条「打开」动画：纵向展开 + 轻微回弹，结束后恢复原始缩放。</summary>
    void UpdateOpenMotion()
    {
        if (_bannerRt == null) return;
        if (_openT >= 1f)
        {
            // 【2026-11-16】方案 b：尖角朝上时静止态 localScale.y 须保持 -1，不能被动画复位冲成 +1。
            Vector3 restScale = _bubblePointUpOnce ? new Vector3(1f, -1f, 1f) : Vector3.one;
            if (_bannerRt.localScale != restScale) _bannerRt.localScale = restScale;
            return;
        }
        _openT = Mathf.Clamp01(_openT + Time.unscaledDeltaTime / OpenDur);
        // 起点给一点高度，避免第一帧完全塌陷看不见
        float e = Mathf.Max(0.08f, EaseOutBack(_openT));
        _bannerRt.localScale = new Vector3(1f, e, 1f);
        if (_openT >= 1f) _bannerRt.localScale = Vector3.one;
    }

    /// <summary>EaseOutBack：末尾轻微过冲后回弹，让展开有「打开」的手感。</summary>
    static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float p = t - 1f;
        return 1f + c3 * p * p * p + c1 * p * p;
    }

    void HidePointer()
    {
        _pointerActive = false;
        _swipeT = 1f;
        if (_pointerRt != null) _pointerRt.gameObject.SetActive(false);
    }

    /// <summary>
    /// 量目标矩形，量不到时强制回流一次再量。
    /// 目标节点经常被整体重建（ClearChildren + 重新摆 chip），那一帧 LayoutGroup 还没回流，
    /// 直接判定「量不到」会让引导条保持旧位置甚至跳回默认值。
    /// </summary>
    bool TryGetFollowLocalRect(out float minX, out float maxX, out float minY, out float maxY)
    {
        if (MeasureFollowLocalRect(out minX, out maxX, out minY, out maxY))
            return true;
        if (_follow != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(_follow);
            return MeasureFollowLocalRect(out minX, out maxX, out minY, out maxY);
        }
        return false;
    }

    bool MeasureFollowLocalRect(out float minX, out float maxX, out float minY, out float maxY)
    {
        minX = maxX = minY = maxY = 0f;
        var root = transform as RectTransform;
        if (root == null || _follow == null) return false;

        var followCanvas = _follow.GetComponentInParent<Canvas>();
        var hintCanvas = GetComponent<Canvas>();
        Camera hintCam = hintCanvas != null ? hintCanvas.worldCamera : UICanvasSetup.ResolveUiCamera();
        Camera followCam = followCanvas != null ? followCanvas.worldCamera : hintCam;
        if (followCam == null) followCam = hintCam;

        var corners = new Vector3[4];
        _follow.GetWorldCorners(corners);
        minX = minY = float.MaxValue;
        maxX = maxY = float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(followCam, corners[i]);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, hintCam, out var local);
            minX = Mathf.Min(minX, local.x);
            maxX = Mathf.Max(maxX, local.x);
            minY = Mathf.Min(minY, local.y);
            maxY = Mathf.Max(maxY, local.y);
        }
        return maxX > minX && maxY > minY;
    }

    Vector2 ClampPointerTarget(RectTransform root, Vector2 p)
    {
        if (root == null) return p;
        float halfW = (_pointerRt != null ? _pointerRt.sizeDelta.x : HandSize) * 0.5f;
        float handH = _pointerRt != null ? _pointerRt.sizeDelta.y : HandSize;
        float minX = root.rect.xMin + halfW + 6f;
        float maxX = root.rect.xMax - halfW - 6f;
        float minY, maxY;
        if (_pointerAbove)
        {
            // 旋转 180°：指尖在锚点，手身往上伸，顶部要留出整只手
            minY = root.rect.yMin + 8f;
            maxY = root.rect.yMax - handH - 8f;
        }
        else
        {
            // pivot 在顶部：锚点往下才是手掌，底部要留出整只手的高度
            minY = root.rect.yMin + handH + 8f;
            maxY = root.rect.yMax - 16f;
        }
        return new Vector2(Mathf.Clamp(p.x, minX, maxX), Mathf.Clamp(p.y, Mathf.Min(minY, maxY), maxY));
    }

    static void PlaceStrip(RectTransform rt, float xmin, float xmax, float ymin, float ymax)
    {
        if (rt == null) return;
        float w = Mathf.Max(0f, xmax - xmin);
        float h = Mathf.Max(0f, ymax - ymin);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2((xmin + xmax) * 0.5f, (ymin + ymax) * 0.5f);
        rt.sizeDelta = new Vector2(w, h);
        rt.localScale = Vector3.one;
        rt.gameObject.SetActive(w > 0.5f && h > 0.5f);
    }
}
