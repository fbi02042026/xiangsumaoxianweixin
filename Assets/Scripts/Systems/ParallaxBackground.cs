using UnityEngine;

/// <summary>
/// 视差无限地图（v18）
/// - 前/中/后各自复制多片，奇数片左右镜像，接缝对齐不重复
/// - 步长 = rect 宽 × localScale.x（漏乘缩放是之前空一段地图的根因）
/// - 强制 pivot 居中：pivot 居中时负 scale 不改变占位，不会露缝
/// - 相邻片留 2px 交叠，吃掉亚像素缝
/// </summary>
public class ParallaxBackground : MonoBehaviour
{
    [Header("三层配置（节点名 3=远景 2=中景 1=近景）")]
    public ParallaxLayer backLayer = new ParallaxLayer { name = "Back", parallaxFactor = 0.1f, autoFindByName = "3" };
    public ParallaxLayer midLayer = new ParallaxLayer { name = "Mid", parallaxFactor = 0.3f, autoFindByName = "2" };
    public ParallaxLayer frontLayer = new ParallaxLayer { name = "Front", parallaxFactor = 0.6f, autoFindByName = "1" };

    [Header("背景注册表（2026-10-27 起仅留档，换图走路径加载，见 ChapterBackgroundPaths）")]
    public BattleBackgroundRegistry backgroundRegistry;

    // 【2026-10-27 主人拍板「改」】战斗背景改路径加载新图（56字符guid拖不进prefab/registry，按10-23口径全走Resources.Load）。
    // 路径相对任意 Resources/ 目录，不带扩展名；下标=章节号（0空占位）。
    // 8 章背景已齐（1森林/2墓园/3雨林/4草原/5海岸/6洞穴/7熔岩/8冰川）；缺图仍 LogError 可见，不兜底不静默。
    static readonly string[] ChapterBackgroundPaths = new string[]
    {
        "",                                                    // 0 占位
        "UI/Art/background/新战斗背景/1森林",                   // 第1章
        "UI/Art/background/新战斗背景/2墓园",                   // 第2章
        "UI/Art/background/新战斗背景/3雨林",                   // 第3章
        "UI/Art/background/新战斗背景/4草原",                   // 第4章
        "UI/Art/background/新战斗背景/5海岸",                   // 第5章
        "UI/Art/background/新战斗背景/6洞穴",                   // 第6章
        "UI/Art/background/新战斗背景/7熔岩",                   // 第7章
        "UI/Art/background/新战斗背景/8冰川",                   // 第8章
        "",                                                    // 9 占位（无第9章）
    };

    // 【2026-11-08】竞技场战斗专属背景：只换图；敌人/怪池仍按竞技场自身规则，跟章节背景无关。
    const string ArenaBackgroundPath = "UI/Art/background/新战斗背景/竞技场";

    // 【2026-11-18 主人「新加金币副本背景，替换一下」】金币副本战斗专属背景：只换图，场景章/怪池/数值不动。
    const string GoldDungeonBackgroundPath = "UI/Art/background/新战斗背景/金币副本";

    [Header("2026-10-26 主人拍板：中景2/远景3先隐藏，战斗背景只用近景1（拼接单元）")]
    /// <summary>true=整层不建、源节点直接关掉；要恢复中远景改回 false 即可。</summary>
    public bool hideMidBackLayers = true;

    const int TileCount = 2;
    /// <summary>相邻片交叠像素，避免浮点误差露出竖缝。</summary>
    const float SeamOverlap = 2f;

    [System.Serializable]
    public class ParallaxLayer
    {
        public string name;
        [Range(0f, 1f)] public float parallaxFactor;
        public string autoFindByName;
        [System.NonSerialized] public RectTransform[] tiles;
        [System.NonSerialized] public float width;
        [System.NonSerialized] public float initialX;
        [System.NonSerialized] public float baseScaleX = 1f;
        [System.NonSerialized] public UnityEngine.UI.Image[] images;
        /// <summary>拼接单元（本体+镜像子图）＝自带镜像，整片不许再按奇偶翻转（翻转会产生空洞）。</summary>
        [System.NonSerialized] public bool compositeUnit;
    }

    private Transform _layerRoot;
    private Camera _cam;
    private float _initialHeroX;
    private float _ppu = 100f;
    private bool _ready;
    private int _pendingChapter = -1;
    private bool _layersInited;
    Vector3 _layerRootBaseScale = Vector3.one;
    bool _baseScaleCaptured;
    // 【2026-10-27 主人拍板：map 按预制体大小显示（map 节点 scale 1.13、图 2020×768），运行时不改缩放】
    // 原视口缩放 _viewportZoomMul 已停用（ApplyViewportZoom 为 no-op），层根只保留击杀镜头的临时缩放。
    float _killCamZoomMul = 1f;

    // 【2026-12-24 恢复长屏补缝】向下延伸前景瓦片（map/1）本地高度、顶边不动；
    // 前景图被纵向拉伸时地面线等比例下移，故 map/walk（可行走地面真源）按同一比例等比跟随，保持对齐。
    // 不写 map 本身的锚点/位置/缩放（铁律：map 变换归预制体）。
    float _frontBaseHeight = -1f;          // 前景瓦片原始本地高（InitLayer 时记录）
    RectTransform _coverPanelRt;           // BackpackPanel 引用：实时量其顶边，杜绝 Awake 早期算死数值
    bool _coverRequested;
    float _coverOverlapWorld;
    float _coverAppliedH = -1f;            // 上次写回的本地高（幂等，避免每帧写 transform）
    RectTransform _walkRt;                 // map/walk 可行走地面真源，随前景图同比缩放
    float _walkBasePosY;                   // walk 原始 anchoredPosition.y
    float _walkBaseH = -1f;                // walk 原始 sizeDelta.y（<0 表示未捕获）
    float _walkAnchorLocalY;               // walk 锚点在 map 本地空间的 y（算等比缩放用）
    float _frontTopLocalY;                 // 前景图顶边在 map 本地空间的 y（等比缩放的锚定基准）
    int _coverCheckFrame;                  // LateUpdate 节流计数
    int _coverDiagCount;                   // 补缝诊断日志计数
    int _coverLastDiagFrame = -100;        // 上次打诊断的帧号

    public void SetLayerRoot(Transform root)
    {
        if (root == null) return;
        if (_layerRoot == root) return;
        _layerRoot = root;
        if (_layersInited)
        {
            _layersInited = false;
            EnsureLayers();
        }
    }

    void Start()
    {
        _cam = Camera.main;
        EnsureLayers();
        TryBindHeroOrigin();

        if (_pendingChapter > 0)
        {
            int ch = _pendingChapter;
            _pendingChapter = -1;
            SwitchBackground(ch);
        }
    }

    Transform LayerSearchRoot => _layerRoot != null ? _layerRoot : transform;

    void EnsureLayers()
    {
        if (_layersInited) return;

        _ppu = GameConfig.PIXEL_PER_UNIT;
        if (_ppu < 1f) _ppu = 100f;

        ClearOldTiles();
        InitLayer(ref backLayer);
        InitLayer(ref midLayer);
        InitLayer(ref frontLayer);
        _layersInited = true;

        Canvas.ForceUpdateCanvases();
        RefreshLayerWidth(ref backLayer);
        RefreshLayerWidth(ref midLayer);
        RefreshLayerWidth(ref frontLayer);

        // 层就绪后应用击杀镜头缩放（视口缩放已于 2026-10-27 停用，见 ApplyCombinedScale）
        ApplyCombinedScale();
        // 层建好后再补一次长屏 Y 延伸（BattleViewportFit.Apply 可能早于本 Start 执行）
        ApplyFrontVerticalCover();

        Debug.Log($"[Parallax v18] root={LayerSearchRoot.name} ppu={_ppu:F1} tiles={TileCount} " +
                  $"w={frontLayer.width:F0} scale={frontLayer.baseScaleX:F2} step={EffectiveStep(frontLayer):F0}");
    }

    void RefreshLayerWidth(ref ParallaxLayer layer)
    {
        if (layer.tiles == null || layer.tiles.Length == 0 || layer.tiles[0] == null) return;
        // 2026-10-26：map「1」节点是「本体图+镜像子图」拼接单元（子图挂在 rect 外侧），
        // 宽度必须量整个拼接单元，否则步长减半、每片叠掉半张图
        layer.width = MeasureCompositeWidth(layer.tiles[0]);
        // 只在测量彻底失败时兜底；之前 <720 就强塞 2020，窄图会被撑出一大段空白
        if (layer.width < 8f) layer.width = 2020f;
        PlaceLayerTiles(ref layer, 0f);
    }

    static float MeasureTileWidth(RectTransform rt, UnityEngine.UI.Image img)
    {
        if (rt == null) return 2020f;
        float w = rt.rect.width;
        if (w < 1f) w = Mathf.Abs(rt.sizeDelta.x);
        if (img != null && img.sprite != null)
        {
            float sw = img.sprite.rect.width;
            // UI Image 常见：sizeDelta 就是设计宽
            if (sw > 1f && (w < 1f || w < sw * 0.5f))
                w = sw;
        }
        return w > 1f ? w : 2020f;
    }

    /// <summary>
    /// 拼接单元总宽：取自身 + 全部子孙 RectTransform 四角在本节点本地空间下的 X 范围并集。
    /// 2026-10-26 主人把 map 的「1」拼成「本体图 + 镜像子图」（子图锚在本体 rect 右外侧、
    /// scale.x=-1），整单元才是完整重复片；只量本体 rect.width 会把步长算成一半。
    /// 测不出来（<1）时回退旧的单片量法。
    /// </summary>
    static float MeasureCompositeWidth(RectTransform root)
    {
        if (root == null) return 2020f;
        float minX = float.MaxValue, maxX = float.MinValue;
        var all = root.GetComponentsInChildren<RectTransform>(true);
        Vector3[] corners = new Vector3[4];
        for (int i = 0; i < all.Length; i++)
        {
            var t = all[i];
            if (t == null) continue;
            t.GetWorldCorners(corners);
            for (int k = 0; k < 4; k++)
            {
                float lx = root.InverseTransformPoint(corners[k]).x;
                if (lx < minX) minX = lx;
                if (lx > maxX) maxX = lx;
            }
        }
        float w = maxX - minX;
        if (w > 1f) return w;
        return MeasureTileWidth(root, root.GetComponent<UnityEngine.UI.Image>());
    }

    /// <summary>
    /// 拼接单元判定：自身之外还有挂 Image 的子节点（本体+镜像子图结构，2026-10-26 主人改版）。
    /// 拼接单元自带镜像，PlaceLayerTiles 不再做旧版奇偶整片翻转。
    /// </summary>
    static bool HasNestedImage(RectTransform root)
    {
        if (root == null) return false;
        var imgs = root.GetComponentsInChildren<UnityEngine.UI.Image>(true);
        for (int i = 0; i < imgs.Length; i++)
        {
            if (imgs[i] != null && imgs[i].transform != root) return true;
        }
        return false;
    }

    void ClearOldTiles()
    {
        Transform root = LayerSearchRoot;
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null) continue;
            string n = all[i].name;
            if (n.Contains("_tile"))
                Object.DestroyImmediate(all[i].gameObject);
        }
    }

    void InitLayer(ref ParallaxLayer layer)
    {
        // 2026-10-26 主人拍板：中景2/远景3先隐藏只用近景1——整层不克隆，源节点直接关掉。
        // tiles 保持 null，后面的 MoveLayer/PlaceLayerTiles/SwitchBackground 对该层全部自动跳过。
        if (hideMidBackLayers && !ReferenceEquals(layer, frontLayer))
        {
            Transform hide = FindDirectOrNested(LayerSearchRoot, layer.autoFindByName);
            if (hide != null) hide.gameObject.SetActive(false);
            return;
        }

        Transform t = FindDirectOrNested(LayerSearchRoot, layer.autoFindByName);
        if (t == null)
        {
            Debug.LogWarning($"[Parallax] 未找到层节点 '{layer.autoFindByName}' under {LayerSearchRoot.name}");
            return;
        }
        // 视差只许挪背景片；若误命中战斗单位节点则跳过，避免主角移动拖走全场
        if (t.GetComponent<UnitBase>() != null || t.GetComponentInParent<UnitBase>() != null)
        {
            Debug.LogWarning($"[Parallax] 层节点 '{layer.autoFindByName}' 命中战斗单位，跳过");
            return;
        }
        var src = t as RectTransform;
        if (src == null) return;

        // pivot 必须居中：居中时 ±scale 占位完全一致，镜像才不会错位露缝
        layer.baseScaleX = Mathf.Abs(src.localScale.x) < 0.01f ? 1f : Mathf.Abs(src.localScale.x);
        src.localScale = new Vector3(layer.baseScaleX, src.localScale.y, src.localScale.z);

        // 改 pivot / 锚点会让图跳位：必须保住「图的实际显示位置」，
        // 否则 initialX 取到的不是预制体位置（这正是被「重新设定位置」的根因）。
        // 旧写法 src.position = worldBefore 只把「旧 pivot 的世界坐标」当新 pivot 的世界坐标，
        // 对点锚点（如 '1' 节点 pivot.x=0→0.5）会把图整体平移半宽。
        Vector2 oldPivot = src.pivot;
        src.pivot = new Vector2(0.5f, src.pivot.y);
        // 拉伸锚点下 rect.width 由父级决定，测量会漂；锁成中心锚点
        if (Mathf.Abs(src.anchorMax.x - src.anchorMin.x) > 0.001f)
        {
            float mid = (src.anchorMin.x + src.anchorMax.x) * 0.5f;
            float w = src.rect.width;
            src.anchorMin = new Vector2(mid, src.anchorMin.y);
            src.anchorMax = new Vector2(mid, src.anchorMax.y);
            src.sizeDelta = new Vector2(w, src.sizeDelta.y);
        }
        // 仅点锚点（未走上面拉伸分支）时 pivot 变化才会平移图：
        // 按 (新pivot-旧pivot)×本地尺寸×缩放 补偿 anchoredPosition，让图中心回到预制体显示位置。
        // 拉伸分支已就地保形，无需补偿；固定从预制体 '1' 节点的位置开始前进。
        if (Mathf.Abs(src.anchorMax.x - src.anchorMin.x) < 0.001f)
        {
            src.anchoredPosition += new Vector2(
                (src.pivot.x - oldPivot.x) * src.rect.width * Mathf.Abs(src.localScale.x),
                (src.pivot.y - oldPivot.y) * src.rect.height * Mathf.Abs(src.localScale.y));
        }

        layer.initialX = src.anchoredPosition.x;
        if (ReferenceEquals(layer, frontLayer))
        {
            _frontBaseHeight = src.rect.height;   // 记录前景瓦片原始本地高，补缝以此为真源幂等重算
            CaptureWalkBaseline(src.parent as RectTransform, src);
        }
        // 拼接单元（本体+镜像子图）整宽；子图挂在 rect 外侧，只量 rect.width 会步长减半
        layer.width = MeasureCompositeWidth(src);
        // 是否拼接单元：决定 PlaceLayerTiles 还要不要做旧版奇偶整片翻转
        layer.compositeUnit = HasNestedImage(src);

        // 【2026-12-24 修「map 和下面面板还是有空隙」】镜像子图（map/1/1）预制体是中心锚点(0.5,0.5)+pivot.y=1，
        // 补缝时本体被拉高，父级中心随之下移，中心锚点的子图整体被带偏 → 横向留缝。
        // 这里把子图归一化为与本体一致的顶锚顶 pivot（保持顶边世界位置不变），
        // 之后 ApplyFrontVerticalCover 用 ExtendTopAnchoredHeight 改 sizeDelta.y 即可让本体+子图同步向下延伸。
        if (ReferenceEquals(layer, frontLayer))
            NormalizeFrontMirrorChildrenToTopAnchor(src);

        layer.tiles = new RectTransform[TileCount];
        layer.images = new UnityEngine.UI.Image[TileCount];
        layer.tiles[0] = src;
        layer.images[0] = src.GetComponent<UnityEngine.UI.Image>();

        for (int i = 1; i < TileCount; i++)
        {
            GameObject tile = Object.Instantiate(src.gameObject, src.parent);
            tile.name = layer.name + "_tile" + i;
            var extras = tile.GetComponents<ParallaxBackground>();
            for (int e = 0; e < extras.Length; e++) Object.Destroy(extras[e]);
            layer.tiles[i] = tile.GetComponent<RectTransform>();
            layer.images[i] = layer.tiles[i].GetComponent<UnityEngine.UI.Image>();
            if (layer.tiles[i] != null)
            {
                layer.tiles[i].pivot = new Vector2(0.5f, layer.tiles[i].pivot.y);
                layer.tiles[i].anchorMin = src.anchorMin;
                layer.tiles[i].anchorMax = src.anchorMax;
                layer.tiles[i].sizeDelta = src.sizeDelta;
                layer.tiles[i].localScale = new Vector3(layer.baseScaleX,
                    layer.tiles[i].localScale.y, 1f);
                layer.tiles[i].gameObject.SetActive(true);
            }
        }

        PlaceLayerTiles(ref layer, 0f);
    }

    /// <summary>实际占屏宽度：rect 宽必须乘上节点自身缩放，否则步长偏小会重叠、偏大会空一段。</summary>
    static float EffectiveStep(ParallaxLayer layer)
    {
        float scale = Mathf.Abs(layer.baseScaleX) < 0.01f ? 1f : Mathf.Abs(layer.baseScaleX);
        float step = layer.width * scale - SeamOverlap;
        return step > 1f ? step : 1f;
    }

    void PlaceLayerTiles(ref ParallaxLayer layer, float offset)
    {
        if (layer.tiles == null) return;
        if (layer.width < 1f) return;

        float step = EffectiveStep(layer);
        float period = step * TileCount;
        float origin = layer.initialX;
        float windowStart = origin - step * (TileCount / 2);

        for (int i = 0; i < layer.tiles.Length; i++)
        {
            var rt = layer.tiles[i];
            if (rt == null) continue;

            float x = origin + i * step - offset;
            x = Mathf.Repeat(x - windowStart, period) + windowStart;

            Vector2 ap = rt.anchoredPosition;
            ap.x = x;
            rt.anchoredPosition = ap;

            // 镜像按世界槽位奇偶；用 Floor 避免 Round 在接缝处抖动成同向。
            // 【2026-10-27 主人报「战斗地图还是丢失」】拼接单元（本体+镜像子图）绕 pivot 不对称：
            // 本体占 -1024..+1024、镜像占 +1024..+3072。旧逻辑按槽位奇偶整片翻转（单图条带时代的手法），
            // 奇数片翻完占位变 -3072..+1024，片与片之间留下 2048 宽空洞 → 屏幕上「左半有图右半全白」。
            // 拼接单元自带镜像（本体|镜像 已是完整重复片），整片不许再翻；仅无子图的单图条带保留旧翻转。
            bool mirror = !layer.compositeUnit &&
                          (Mathf.FloorToInt((x - origin) / step + 0.0001f) & 1) == 1;

            Vector3 s = rt.localScale;
            float sx = Mathf.Abs(layer.baseScaleX) < 0.01f ? 1f : Mathf.Abs(layer.baseScaleX);
            s.x = mirror ? -sx : sx;
            rt.localScale = s;

            if (!rt.gameObject.activeSelf)
                rt.gameObject.SetActive(true);
        }
    }

    /// <summary>前景层（map 的「1」节点）视差系数，供传送门等「贴层联动」演出读取。</summary>
    public float FrontParallaxFactor => frontLayer.parallaxFactor;

    /// <summary>
    /// 前景层（map 的「1」节点）当前的连续滚动偏移（像素；值越大 = 层在屏幕上越往左）。
    /// 与 MoveLayer 完全同源（同一 heroDelta / 系数 / ppu），传送门贴层联动用：
    /// 开门时记一份快照，之后每帧取差值同步挪门，即可与「1」层保持同速。
    /// </summary>
    public float FrontLayerOffsetPx
    {
        get
        {
            if (!_layersInited) EnsureLayers();
            if (!_ready) TryBindHeroOrigin();
            if (!_ready || Hero.Instance == null) return 0f;
            return (Hero.Instance.transform.position.x - _initialHeroX) * frontLayer.parallaxFactor * _ppu;
        }
    }

    public void ResetHeroOrigin()
    {
        EnsureLayers();
        if (Hero.Instance == null) return;
        _initialHeroX = Hero.Instance.transform.position.x;
        _ready = true;
        MoveLayer(ref backLayer, 0f);
        MoveLayer(ref midLayer, 0f);
        MoveLayer(ref frontLayer, 0f);
    }

    void TryBindHeroOrigin()
    {
        if (Hero.Instance != null)
        {
            _initialHeroX = Hero.Instance.transform.position.x;
            _ready = true;
        }
        else _ready = false;
    }

    public void SwitchBackground(int chapter)
    {
        EnsureLayers();
        if ((frontLayer.tiles == null || frontLayer.tiles[0] == null) &&
            (midLayer.tiles == null || midLayer.tiles[0] == null) &&
            (backLayer.tiles == null || backLayer.tiles[0] == null))
        {
            _pendingChapter = chapter;
            return;
        }

        // 【2026-10-27 主人拍板「改」】按路径加载新战斗背景；旧 registry 引用全部悬空（56字符guid），
        // 不再走注册表（backgroundRegistry 仅留档）。缺图 = LogError 可见，保留旧图不静默兜底。
        Sprite chapterSprite = LoadChapterBackgroundSprite(chapter);
        if (chapterSprite == null)
        {
            Debug.LogError($"[Parallax] 章节{chapter}新战斗背景缺失（ChapterBackgroundPaths 未配置或图不在 Resources 下），保留旧图");
            return;
        }

        SetLayerSprite(ref frontLayer, chapterSprite, "Front");
        SetLayerSprite(ref midLayer, null, "Mid");
        SetLayerSprite(ref backLayer, null, "Back");
        RefreshLayerWidth(ref frontLayer);
        RefreshLayerWidth(ref midLayer);
        RefreshLayerWidth(ref backLayer);
    }

    /// <summary>
    /// 本次战斗背景精灵（唯一出口，2026-10-27 起按路径加载）。
    /// 竞技场 / 金币副本用专属图，不跟章节走（其余规则仍按各自玩法，与章节背景无关）；
    /// 【2027-01-02 主人「执照考核战斗的场景用竞技场的背景」】执照考核同样走竞技场专属背景，
    /// 其余玩法按章节号取 ChapterBackgroundPaths。取不到返回 null（调用方 LogError 可见），不做任何兜底。
    /// </summary>
    static Sprite LoadChapterBackgroundSprite(int chapter)
    {
        bool isArena = BattleManager.Instance != null
            && (BattleManager.Instance.IsArena || BattleManager.Instance.IsLicenceExam);
        bool isGoldDungeon = BattleManager.Instance != null && BattleManager.Instance.IsGoldDungeon;
        string path = isArena
            ? ArenaBackgroundPath
            : isGoldDungeon
                ? GoldDungeonBackgroundPath
                : (chapter >= 1 && chapter < ChapterBackgroundPaths.Length ? ChapterBackgroundPaths[chapter] : "");
        if (string.IsNullOrEmpty(path)) return null;
        var sprite = Resources.Load<Sprite>(path);
        if (sprite == null)
            Debug.LogError($"[Parallax] Resources.Load<Sprite> 失败: {path}（检查图是否在 Resources 下且 textureType=Sprite）");
        return sprite;
    }

    void SetLayerSprite(ref ParallaxLayer layer, Sprite sprite, string layerName)
    {
        if (layer.tiles == null) return;
        for (int i = 0; i < layer.tiles.Length; i++)
        {
            if (layer.tiles[i] == null) continue;
            string tag = layerName + (i == 0 ? "" : "_tile" + i);
            // 2026-10-26：瓦片可能是拼接单元（「1」= 本体图 + 镜像子图），
            // 换章节图必须覆盖瓦片内全部 Image（含子孙），否则子图留旧章节的图
            var imgs = layer.tiles[i].GetComponentsInChildren<UnityEngine.UI.Image>(true);
            if (imgs != null && imgs.Length > 0)
            {
                for (int k = 0; k < imgs.Length; k++)
                    ApplySprite(imgs[k], imgs[k].gameObject, sprite, tag);
            }
            else if (layer.images == null || layer.images[i] == null)
            {
                if (layer.images == null) layer.images = new UnityEngine.UI.Image[layer.tiles.Length];
                layer.images[i] = layer.tiles[i].GetComponent<UnityEngine.UI.Image>();
                ApplySprite(layer.images[i], layer.tiles[i].gameObject, sprite, tag);
            }
            else
                ApplySprite(layer.images[i], layer.tiles[i].gameObject, sprite, tag);
        }
    }

    void ApplySprite(UnityEngine.UI.Image img, GameObject go, Sprite sprite, string tag)
    {
        if (img == null) return;
        if (sprite != null)
        {
            img.sprite = sprite;
            img.enabled = true;
            go.SetActive(true);
        }
        else
            Debug.LogWarning($"[Parallax] {tag} 精灵缺失，保留旧图");
    }

    void LateUpdate()
    {
        if (!_layersInited) EnsureLayers();
        // 【2026-12-24】补缝复量放在 Hero 判空之前，布局稳定后即使 Hero 未生成也要能补齐
        if (_coverRequested && (++_coverCheckFrame % 10 == 0))
            ApplyFrontVerticalCover();
        if (!_ready)
        {
            TryBindHeroOrigin();
            if (!_ready) return;
        }
        if (Hero.Instance == null) return;

        float heroDelta = Hero.Instance.transform.position.x - _initialHeroX;
        MoveLayer(ref backLayer, heroDelta);
        MoveLayer(ref midLayer, heroDelta);
        MoveLayer(ref frontLayer, heroDelta);
    }

    void MoveLayer(ref ParallaxLayer layer, float heroDelta)
    {
        if (layer.tiles == null || layer.tiles[0] == null || layer.width <= 0.01f) return;
        float offset = heroDelta * layer.parallaxFactor * _ppu;
        PlaceLayerTiles(ref layer, offset);
    }

    static Transform FindDirectOrNested(Transform parent, string name)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform c = parent.GetChild(i);
            if (c.gameObject.name == name) return c;
        }
        return FindChildRecursive(parent, name);
    }

    static Transform FindChildRecursive(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.gameObject.name == name) return child;
            var r = FindChildRecursive(child, name);
            if (r != null) return r;
        }
        return null;
    }

    /// <summary>击杀镜头：放大 map 视差以匹配世界 ortho zoom。</summary>
    public void ApplyKillCamZoomMul(float zoomMul)
    {
        if (_layerRoot == null)
            EnsureLayers();
        if (_layerRoot == null) return;
        _killCamZoomMul = Mathf.Clamp(zoomMul, 0.55f, 1f);
        ApplyCombinedScale();
    }

    public void ResetKillCamZoom()
    {
        if (_layerRoot == null) return;
        _killCamZoomMul = 1f;
        ApplyCombinedScale();
    }

    /// <summary>
    /// 【2026-10-27 主人拍板：map 按预制体大小，不改缩放】视口缩放停用。
    /// 保留接口避免调用方（BattleViewportFit.Apply）报错，实现置空。
    /// </summary>
    public void ApplyViewportZoom(float mul)
    {
    }

    /// <summary>
    /// 【2026-10-27 主人拍板】map 按预制体大小显示（map 节点 scale 1.13、图 2020×768），
    /// 运行时不再整体缩放：视口缩放 / 长屏 Y 补缝已停用（ApplyViewportZoom、
    /// ApplyVerticalCoverToBand 均为 no-op）。本方法只保留击杀镜头的临时缩放
    /// （ResetKillCamZoom 后层根回到预制体基准，map 日常恒为预制体大小）。
    /// </summary>
    void ApplyCombinedScale()
    {
        if (_layerRoot == null) return;
        EnsureBaseScaleCaptured();
        float inv = 1f / Mathf.Max(0.0001f, _killCamZoomMul);
        _layerRoot.localScale = new Vector3(
            _layerRootBaseScale.x * inv,
            _layerRootBaseScale.y * inv,
            _layerRootBaseScale.z);
    }

    void EnsureBaseScaleCaptured()
    {
        if (_baseScaleCaptured) return;
        _layerRootBaseScale = _layerRoot.localScale;
        _baseScaleCaptured = true;
    }

    // ===== 长屏补缝（2026-10-17）→【2026-10-27 主人拍板停用】=====

    /// <summary>
    /// 【2026-12-24 恢复长屏补缝】由 BattleViewportFit 传入 BackpackPanel 引用。
    /// 只把前景瓦片（map/1 及其镜像子图）向下延伸到面板顶边以下，盖住 map 底与面板之间的露缝；
    /// 顶边固定不动、不写 map 变换；map/walk 随前景图纵向拉伸等比缩放，保持地面真源与视觉地面对齐。
    /// 面板顶边在 LateUpdate 里实时复量（布局稳定后），
    /// 杜绝 Awake 早期 Canvas 尚未按最终屏幕布局时算出的死数值。无缝或更宽屏时还原为原始高度，幂等可逆。
    /// </summary>
    public void ApplyVerticalCoverToBand(RectTransform panelRt, float overlapWorld = 12f)
    {
        _coverPanelRt = panelRt;
        _coverOverlapWorld = overlapWorld;
        _coverRequested = panelRt != null;
        _coverAppliedH = -1f;              // 强制下一次重算
        ApplyFrontVerticalCover();
    }

    /// <summary>兼容旧签名（只传条带高，无面板引用时按无操作处理）。</summary>
    public void ApplyVerticalCoverToBand(float bandHeight) { }

    void ApplyFrontVerticalCover()
    {
        if (!_coverRequested || !_layersInited || _coverPanelRt == null) return;
        if (frontLayer.tiles == null || frontLayer.tiles.Length == 0 || frontLayer.tiles[0] == null) return;
        if (_frontBaseHeight <= 1f) return;

        var src = frontLayer.tiles[0];
        Canvas.ForceUpdateCanvases();
        var corners = new Vector3[4];
        src.GetWorldCorners(corners);
        float topWorldY = (corners[1].y + corners[2].y) * 0.5f;
        float scaleY = Mathf.Abs(src.lossyScale.y);
        if (scaleY < 0.0001f) return;

        // 面板顶边世界 Y 必须实时量，且量前先刷新 Canvas 布局
        var bpCorners = new Vector3[4];
        _coverPanelRt.GetWorldCorners(bpCorners);
        float panelTopWorldY = (bpCorners[1].y + bpCorners[2].y) * 0.5f;

        // 需要延伸到的目标底边世界 Y = 面板顶边 - 重叠量；换算成瓦片本地高度
        float wantWorldH = topWorldY - (panelTopWorldY - _coverOverlapWorld);
        float wantLocalH = wantWorldH / scaleY;
        float targetH = Mathf.Max(_frontBaseHeight, wantLocalH);

        // 诊断日志不受幂等早退影响，按帧节流打印前 12 条，覆盖 Awake 早期与稳定后的真实值
        if (_coverDiagCount < 12 && Time.frameCount - _coverLastDiagFrame >= 15)
        {
            _coverDiagCount++;
            _coverLastDiagFrame = Time.frameCount;
            var sd0 = src.sizeDelta;
            string childInfo = "";
            if (src.childCount > 0)
            {
                var c0 = src.GetChild(0) as RectTransform;
                if (c0 != null)
                {
                    var cc = new Vector3[4];
                    c0.GetWorldCorners(cc);
                    childInfo = $" child[anchor=({c0.anchorMin.y:F2},{c0.anchorMax.y:F2}) pivotY={c0.pivot.y:F2} " +
                                $"size=({c0.sizeDelta.x:F0},{c0.sizeDelta.y:F0}) topY={(cc[1].y + cc[2].y) * 0.5f:F2}]";
                }
            }
            string walkInfo = _walkRt != null
                ? $" walk[posY={_walkRt.anchoredPosition.y:F1}/{_walkBasePosY:F1} h={_walkRt.sizeDelta.y:F1}/{_walkBaseH:F1} k={(targetH / _frontBaseHeight):F3}]"
                : " walk[none]";
            Debug.Log($"[CoverFit] f={Time.frameCount} scr={Screen.width}x{Screen.height} " +
                      $"panelTopY={panelTopWorldY:F2} tileTopY={topWorldY:F2} scaleY={scaleY:F4} " +
                      $"baseH={_frontBaseHeight:F1} wantWorldH={wantWorldH:F2} wantLocalH={wantLocalH:F1} " +
                      $"targetH={targetH:F1} appliedH={_coverAppliedH:F1} " +
                      $"srcSize=({sd0.x:F0},{sd0.y:F0}) childCnt={src.childCount}{childInfo}{walkInfo}");
        }

        if (Mathf.Abs(targetH - _coverAppliedH) < 0.5f) return;
        _coverAppliedH = targetH;

        // walk（可行走地面真源）与前景图同属 map 子树：前景图被纵向拉伸 k 倍后，
        // 地面线按距顶边比例下移，walk 必须等比例缩放才能继续贴住视觉地面，否则角色悬空/陷地。
        // 全部从基准值重算、不累加，targetH 回落时天然还原。
        if (_walkRt != null && _walkBaseH > 0f)
        {
            float k = targetH / _frontBaseHeight;
            float newCenterLocalY = _frontTopLocalY + (_walkAnchorLocalY + _walkBasePosY - _frontTopLocalY) * k;
            var ap = _walkRt.anchoredPosition;
            ap.y = newCenterLocalY - _walkAnchorLocalY;
            _walkRt.anchoredPosition = ap;
            var wsd = _walkRt.sizeDelta;
            wsd.y = _walkBaseH * k;
            _walkRt.sizeDelta = new Vector2(wsd.x, wsd.y);
        }

        for (int i = 0; i < frontLayer.tiles.Length; i++)
        {
            var tile = frontLayer.tiles[i];
            if (tile == null) continue;
            ExtendTopAnchoredHeight(tile, targetH);
            // 拼接单元里的镜像子图同样是顶锚（顶边与本体齐平），一并向下延伸，避免横向留缝
            for (int k = 0; k < tile.childCount; k++)
                ExtendTopAnchoredHeight(tile.GetChild(k) as RectTransform, targetH);
        }
    }

    /// <summary>只延伸顶锚（anchor.y≈1、pivot.y≈1）节点的本地高度：顶边不动、底边下移；其余锚点形态跳过。</summary>
    static void ExtendTopAnchoredHeight(RectTransform rt, float targetH)
    {
        if (rt == null) return;
        if (Mathf.Abs(rt.anchorMin.y - 1f) > 0.02f || Mathf.Abs(rt.anchorMax.y - 1f) > 0.02f) return;
        if (Mathf.Abs(rt.pivot.y - 1f) > 0.02f) return;
        var sd = rt.sizeDelta;
        if (Mathf.Abs(sd.y - targetH) < 0.5f) return;
        rt.sizeDelta = new Vector2(sd.x, targetH);
    }

    /// <summary>
    /// 在 InitLayer 捕获 walk 与前景图顶边的原始基准（map 本地空间），供补缝时按同一比例等比缩放。
    /// map 本地坐标与屏幕分辨率/相机无关，故一次捕获即可全程幂等重算。
    /// </summary>
    void CaptureWalkBaseline(RectTransform mapRt, RectTransform front)
    {
        _walkRt = null;
        _walkBaseH = -1f;
        if (mapRt == null || front == null) return;

        // 前景图顶边在 map 本地的 y：锚点 y + anchoredPosition.y + (1 - pivot.y) * 高
        _frontTopLocalY = Mathf.Lerp(mapRt.rect.yMin, mapRt.rect.yMax, front.anchorMin.y)
                          + front.anchoredPosition.y
                          + (1f - front.pivot.y) * front.rect.height;

        var walk = mapRt.Find("walk") as RectTransform;
        if (walk == null) return;
        _walkRt = walk;
        _walkBasePosY = walk.anchoredPosition.y;
        _walkBaseH = walk.sizeDelta.y;
        _walkAnchorLocalY = Mathf.Lerp(mapRt.rect.yMin, mapRt.rect.yMax, walk.anchorMin.y);
    }

    /// <summary>
    /// 把前景瓦片（map/1）内「中心锚点 + 顶 pivot」的镜像子图归一化为顶锚顶 pivot，
    /// 保持顶边世界位置不变。这样本体被向下延伸时子图不再因父中心下移而错位，二者同步补缝。
    /// 只处理明确符合该形态的子节点，不动其它结构。
    /// </summary>
    static void NormalizeFrontMirrorChildrenToTopAnchor(RectTransform src)
    {
        if (src == null) return;
        Canvas.ForceUpdateCanvases();
        var corners = new Vector3[4];
        for (int k = 0; k < src.childCount; k++)
        {
            var child = src.GetChild(k) as RectTransform;
            if (child == null) continue;
            bool centerAnchor = Mathf.Abs(child.anchorMin.y - 0.5f) < 0.02f
                             && Mathf.Abs(child.anchorMax.y - 0.5f) < 0.02f;
            bool topPivot = Mathf.Abs(child.pivot.y - 1f) < 0.02f;
            if (!centerAnchor || !topPivot) continue;

            child.GetWorldCorners(corners);
            float topBefore = (corners[1].y + corners[2].y) * 0.5f;

            child.anchorMin = new Vector2(child.anchorMin.x, 1f);
            child.anchorMax = new Vector2(child.anchorMax.x, 1f);
            // pivot.y 已是 1，保持不变
            Canvas.ForceUpdateCanvases();
            child.GetWorldCorners(corners);
            float topAfter = (corners[1].y + corners[2].y) * 0.5f;
            float scaleY = Mathf.Abs(child.lossyScale.y);
            if (scaleY > 0.0001f)
            {
                var ap = child.anchoredPosition;
                ap.y += (topBefore - topAfter) / scaleY;
                child.anchoredPosition = ap;
            }
        }
    }
}
