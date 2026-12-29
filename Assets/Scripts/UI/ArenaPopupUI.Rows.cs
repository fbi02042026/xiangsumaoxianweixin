using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// ArenaPopupUI 榜单行与刷新（2026-12-29 从 ArenaPopupUI.cs 纯位移拆出，内容原样未改）。
/// BuildRows / 美术绑定 / 挑战与职业 / Refresh / 换位动画 / 缓动函数。
/// </summary>
public partial class ArenaPopupUI
{
    void BuildRows()
    {
        // 行几何以预制体为准（2026-10-30 主人拍板）：行高/行宽取模板实际值，不再写死覆盖
        var tmplRt = _rowTemplate.GetComponent<RectTransform>();
        if (tmplRt != null) _rowH = tmplRt.sizeDelta.y;
        _rowStep = _rowH + 8f;
        // 2026-11-10 主人报「最下面列表显示不全」：Viewport 下移 47 压进底框装饰带，
        // content 底部原只留 12px，滚到底时第 101 名下半被切；多留 56px 把最后一行抬出装饰区（不动 prefab）。
        _contentH = RowTotal * _rowStep + 8f + 56f;
        _content.sizeDelta = new Vector2(tmplRt != null ? tmplRt.sizeDelta.x : 640f, _contentH);   // BotCount 变化时运行时同步
        if (_rowTemplate.activeSelf) _rowTemplate.SetActive(false);   // 模板恒隐藏（防手滑）

        // 行条全按路径加载（2026-11-01 主人报「玩家该有外框 其他机器人没有 现在反了」）：
        // 根因＝行条走 prefab 旧 hex32 引用（对战美术是 56 字符 guid，这两个 guid 磁盘上无 meta 拥有，
        // 引擎兼容映射不可靠导致外框条/普通条发反）；改同 ApplyArt 的 Resources.Load 口径，图定死不靠映射。
        // 普通行 = _0009_条1（无外框），玩家行 = _0009_条1选中（金色外框）；边框照 meta spriteBorder（Sliced 随框拉伸不变形）。
        _rowBarSprite = LoadArt("_0009_条1", new Vector4(68f, 38f, 79f, 36f));
        _rowSelSprite = LoadArt("_0009_条1选中", new Vector4(73f, 45f, 70f, 45f));
        if (_rowBarSprite == null || _rowSelSprite == null)
            Debug.LogError("[Arena] 行条图缺失：Resources/UI/Art/对战/_0009_条1(-选中).png（玩家行选中条切不了，报主人）");

        for (int i = 0; i < RowTotal; i++)
        {
            var row = Object.Instantiate(_rowTemplate, _content);
            row.name = "Row_" + i;
            row.SetActive(true);
            var rt = row.GetComponent<RectTransform>();
            if (rt != null)
            {
                // 只写纵向排队 y（必要介入）；锚点/宽高/x 一律跟随预制体模板，不写死（铁律 20）
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -(i * _rowStep + 4f));
                _rowBaseScale[i] = NormalizeBaseScale(rt.localScale);
            }
            _rowRoots[i] = row;

            var rankT = UiFind.Deep(row.transform, "RankText");
            _rowRank[i] = rankT != null ? rankT.GetComponent<Text>() : null;
            var headT = UiFind.Deep(row.transform, "HeadImg");
            _rowHead[i] = headT != null ? headT.GetComponent<Image>() : null;
            // 2026-10-31 主人报「图还是变形了 跟没改一样」：行头像 Image 从未设 preserveAspect，
            // 非正方形头像被硬拉满 HeadImg 框 → 变形。绑定时设一次（只动 Image 展示位，不改框尺寸）。
            if (_rowHead[i] != null) _rowHead[i].preserveAspect = true;
            var nameT = UiFind.Deep(row.transform, "NameText");
            _rowName[i] = nameT != null ? nameT.GetComponent<Text>() : null;
            var ptsT = UiFind.Deep(row.transform, "PtsText");
            _rowPts[i] = ptsT != null ? ptsT.GetComponent<Text>() : null;
            var dashT = UiFind.Deep(row.transform, "DashText");
            _rowDash[i] = dashT != null ? dashT.gameObject : null;

            // 名次徽章（2026-10-29 主人拍板）：1~3 金银铜章（数字烤图，不写字）；4~10 蓝章 _0013_数字（章上写数字）；
            // 11~100 不用底图直接写数字。Row_i 名次恒为 i+1，克隆时设一次（数字文本 Refresh 里照常填）。
            var badgeT = UiFind.Deep(row.transform, "RankBadge");
            var badgeImg = badgeT != null ? badgeT.GetComponent<Image>() : null;
            int rowRank = i + 1;
            bool writeNum = rowRank >= 4;   // 1~3 数字已烤图，字不显示（防双重数字）
            if (_rowRank[i] != null)
            {
                _rowRank[i].gameObject.SetActive(writeNum);
                if (writeNum) _rowRank[i].color = rowRank <= 10 ? Color.white : _txtSub;   // 章上白字 / 无章灰字
            }
            if (badgeImg != null)
            {
                if (rowRank <= 3)
                {
                    badgeImg.enabled = true;
                    badgeImg.sprite = rowRank == 1 ? LoadArt("_0010_1")
                                    : rowRank == 2 ? LoadArt("_0011_2")
                                    : LoadArt("_0012_3");
                }
                else if (rowRank <= 10)
                {
                    badgeImg.enabled = true;
                    badgeImg.sprite = LoadArt("_0013_数字");
                }
                else
                {
                    badgeImg.enabled = false;   // 11+ 无底图（sprite 置空白模不渲染，直接关 Image）
                }
            }

            var fight = UiFind.Deep(row.transform, "FightBtn");
            if (fight == null)
            {
                Debug.LogError("[Arena] 行模板缺节点：FightBtn");
                _bindFailed = true;
                continue;
            }
            _rowFight[i] = fight.gameObject;
            var btn = fight.GetComponent<Button>();
            if (btn == null) btn = fight.gameObject.AddComponent<Button>();
            int idx = i;
            btn.onClick.AddListener(() => OnChallengeClicked(idx));

            // 2026-10-31 主人拍板「点其他玩家那个条无反应就行」：行点击弹档案已收掉（原 rowBtn+ShowDetailForRow 整块删除）。
            // 点行不再有任何反应；进对战只走行上「对战」钮 → 选职业 → 进入挑战（OnChallengeClicked，单一出口）。
            // 同日晚「点前三名的卡也不用弹信息」→ 领奖台入口也收，机器人档案弹窗整条链已删（见字段区与档案弹窗区拍板记录）。
            // 2026-11-01 主人拍板「还原和别人一样的条 + 代码做一个选中框」→ 当日晚改口「直接用预制体里
            // 做好的九宫格选中条」：代码金框整块废弃，玩家行只换 sprite 引用（见 Refresh），别的不碰。
        }
    }

    /// <summary>名次徽章色：1 金 / 2 银 / 3 铜 / 其余灰白（取 RarityPalette 语义，别处不私抄）。</summary>
    static Color RankColor(int rank)
    {
        if (rank == 1) return RarityPalette.Legendary;
        if (rank == 2) return RarityPalette.Common;
        if (rank == 3) return new Color(0.85f, 0.55f, 0.30f, 1f);   // 铜（Palette 无铜档，此处唯一）
        return RarityPalette.Common;
    }

    // ───────────────────────── 对战美术（2026-10-29 换图批次） ─────────────────────────
    // 主人把整套排行榜美术放在 Resources/UI/Art/对战/；这些图是团结签发的 56 字符 guid，
    // 进不了 prefab 的 sprite 引用（拖图不落盘），按项目口径走 Resources.Load 路径加载设图。
    // prefab 里只摆布局（TitleImg/TriesCapsule/RankBadge 节点的位置尺寸），图全部在这里给。

    const string ArtDir = "UI/Art/对战/";
    /// <summary>弹窗背景图（Dim 层，2026-10-30 主人拍板用「梦幻浮空城堡像素舞台」）：等比缩放铺满 + 降亮度。</summary>
    const string BackdropArtFile = "梦幻浮空城堡像素舞台";
    /// <summary>背景亮度系数（1=原图；主人 2026-10-30「亮度可以降点」）。</summary>
    const float BackdropBrightness = 0.72f;
    static readonly Dictionary<string, Sprite> ArtCache = new Dictionary<string, Sprite>();

    /// <summary>整图精灵（可选 9-slice 边框，单位像素）。缺图 LogError 不兜底。</summary>
    static Sprite LoadArt(string file, float border = 0f)
    {
        if (ArtCache.TryGetValue(file, out var hit) && hit != null) return hit;
        var tex = Resources.Load<Texture2D>(ArtDir + file);
        if (tex == null)
        {
            Debug.LogError($"[Arena] 对战美术缺失：Resources/{ArtDir}{file}（确认 png 与 .meta 都在）");
            return null;
        }
        var sp = border > 0f
            ? Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border))
            : Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        ArtCache[file] = sp;
        return sp;
    }

    /// <summary>同上，但 9-slice 边框按四边给（x=左 y=下 z=右 w=上，与 meta spriteBorder 同序）。缺图 LogError 不兜底。</summary>
    static Sprite LoadArt(string file, Vector4 border)
    {
        if (ArtCache.TryGetValue(file, out var hit) && hit != null) return hit;
        var tex = Resources.Load<Texture2D>(ArtDir + file);
        if (tex == null)
        {
            Debug.LogError($"[Arena] 对战美术缺失：Resources/{ArtDir}{file}（确认 png 与 .meta 都在）");
            return null;
        }
        var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, border);
        ArtCache[file] = sp;
        return sp;
    }

    /// <summary>玩家当前头像（跟随头像选择框）；缺图 LogError 不兜底（2026-11-03 主人要求「缺图不要静默空白」）。
    /// where = 出错位置标签，三处复用同一张头像时便于定位。</summary>
    static Sprite PlayerHeadSprite(string where)
    {
        string hireId = AvatarDefs.HireIdOf(AvatarDefs.CurrentSlot());
        var sp = MercPortraitSprites.GetHead(hireId);
        if (sp == null)
            Debug.LogError($"[Arena] 玩家头像加载失败：{hireId}（{where}，检查 Resources/UI/Icons/MercHead/{hireId}.png 与 .meta；头像留空不兜底）");
        return sp;
    }

    /// <summary>图标精灵（Sprite 导入类型直取）。缺图 LogError 不兜底。</summary>
    static Sprite LoadIcon(string file)
    {
        if (ArtCache.TryGetValue(file, out var hit) && hit != null) return hit;
        var sp = Resources.Load<Sprite>(ArtDir + file);
        if (sp == null) Debug.LogError($"[Arena] 对战图标缺失：Resources/{ArtDir}{file}");
        else ArtCache[file] = sp;
        return sp;
    }

    /// <summary>
    /// 按示意图把对战美术铺到预制体节点上（Bind 时一次；只换图不改布局——布局在 prefab 里，主人可手调）。
    /// 映射：Panel=底框(9-slice)、MyBar 不设图（预制体主人摆的选中条为准，2026-11-01）、TitleImg=标题横幅（烤字，TitleText 已隐藏）、TriesCapsule=对战次数胶囊、
    /// Podium1/2/3=第1/第2/第三卡（名次已烤图，RankNum 已隐藏，运行时 tint 改白）、
    /// FightBtn=对战按钮（烤字，Label 已清空）、PtsIcon 系列=积分.png（主人 2026-10-29 新放）。
    /// </summary>
    void ApplyArt()
    {
        var panelImg = UiFind.Deep(transform, "Panel")?.GetComponent<Image>();
        if (panelImg != null) panelImg.sprite = LoadArt("_0000_底框", 40f);
        // MyBar 不再由代码设图（2026-11-01 主人拍板）：主人已在预制体里摆好「选中条」，
        // 旧版这里强设 _0000_底框 把选中条盖掉（面板大框图塞进 620×103 横条）→ 一运行就变形。
        // 预制体有值→代码不写，图全信 prefab。

        var titleImg = UiFind.Deep(transform, "TitleImg")?.GetComponent<Image>();
        if (titleImg != null) titleImg.sprite = LoadArt("_0007_标题");
        else Debug.LogError("[Arena] 预制体缺节点：TitleImg（标题横幅，换图批次新增）");
        var triesCap = UiFind.Deep(transform, "TriesCapsule")?.GetComponent<Image>();
        if (triesCap != null) triesCap.sprite = LoadArt("_0006_对战次数");
        else Debug.LogError("[Arena] 预制体缺节点：TriesCapsule（对战次数胶囊，换图批次新增）");

        var podArt = new[] { "_0003_第1", "_0001_第2", "_0002_第三" };
        for (int i = 0; i < 3; i++)
        {
            if (_podRoot[i] != null) _podRoot[i].sprite = LoadArt(podArt[i]);
            var podT = UiFind.Deep(transform, "Podium" + (i + 1));
            var icon = podT != null ? UiFind.Deep(podT, "PtsIcon")?.GetComponent<Image>() : null;
            if (icon != null) icon.sprite = LoadIcon("积分");
        }

        if (_rowTemplate != null)
        {
            var fightImg = UiFind.Deep(_rowTemplate.transform, "FightBtn")?.GetComponent<Image>();
            if (fightImg != null) fightImg.sprite = LoadArt("_0014_对战按钮");
            var tplIcon = UiFind.Deep(_rowTemplate.transform, "PtsIcon")?.GetComponent<Image>();
            if (tplIcon != null) tplIcon.sprite = LoadIcon("积分");
        }
        var myIcon = UiFind.Deep(transform, "MyPtsIcon")?.GetComponent<Image>();
        if (myIcon != null) myIcon.sprite = LoadIcon("积分");

        // 弹窗背景（Dim，层级在 Panel 后面）：prefab 引用已死链（对战美术 56 字符重签）→ 按路径加载
        var dimImg = UiFind.Deep(transform, "Dim")?.GetComponent<Image>();
        if (dimImg != null)
        {
            var bgTex = Resources.Load<Texture2D>(ArtDir + BackdropArtFile);
            if (bgTex == null)
                Debug.LogError($"[Arena] 弹窗背景图缺失：Resources/{ArtDir}{BackdropArtFile}");
            else
            {
                dimImg.sprite = Sprite.Create(bgTex, new Rect(0f, 0f, bgTex.width, bgTex.height), new Vector2(0.5f, 0.5f), 100f);
                dimImg.color = new Color(BackdropBrightness, BackdropBrightness, BackdropBrightness, 1f);   // 亮度降点
            }
        }
        else Debug.LogError("[Arena] 预制体缺节点：Dim（弹窗背景层）");

        // 两颗入口按钮 prefab 引用同样死链，素材目录里有现成图 → 路径补上（预制体已 preserveAspect，不变形）
        var recBtnImg = UiFind.Deep(transform, RecordBtnName)?.GetComponent<Image>();
        if (recBtnImg != null) recBtnImg.sprite = LoadArt("_0004_对战记录");
        var rewardBtnImg = UiFind.Deep(transform, "RewardBtn")?.GetComponent<Image>();
        if (rewardBtnImg != null) rewardBtnImg.sprite = LoadArt("_0005_排行奖励");
    }

    /// <summary>
    /// 背景等比缩放铺满（cover）：按父级实际矩形取 max 缩放系数——只等比、绝不拉伸变形，
    /// 多出屏幕的部分溢出裁掉。每次打开时重算（画布实际尺寸此时才有效，也兼容不同机型长宽比）。
    /// </summary>
    void FitBackdrop()
    {
        var dim = UiFind.Deep(transform, "Dim");
        var img = dim != null ? dim.GetComponent<Image>() : null;
        if (img == null || img.sprite == null) return;
        var parent = img.rectTransform.parent as RectTransform;
        if (parent == null) return;
        Canvas.ForceUpdateCanvases();   // 布局先算好，父级 rect 才是实际值
        float pw = parent.rect.width, ph = parent.rect.height;
        if (pw <= 0f || ph <= 0f) return;
        float k = Mathf.Max(pw / img.sprite.rect.width, ph / img.sprite.rect.height);
        var rt = img.rectTransform;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.localScale = Vector3.one;
        rt.sizeDelta = new Vector2(img.sprite.rect.width * k, img.sprite.rect.height * k);
    }

    // ───────────────────────── 交互 / 刷新 ─────────────────────────

    void OnChallengeClicked(int rowIdx)
    {
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        // 【2026-10-30 排查日志】主人报「挑战无反应」三次未定位 → 链路每一步都出声（铁律 12：错误要让我看见）
        Debug.Log($"[Arena] 点「对战」row={rowIdx} 我方位次={data?.arenaPlayerPos} 可挑战={(data != null && ArenaRules.IsChallengeable(data, rowIdx))} 剩次数={(data != null ? ArenaRules.TriesLeft(data) : -1)}");
        if (data == null) return;
        if (ArenaSeasonClock.IsFrozen())
        {
            GlobalToastUI.Show($"赛季结算中，排行榜已冻结。{ArenaSeasonClock.RuleLine}", true);
            return;
        }
        if (!ArenaRules.IsChallengeable(data, rowIdx)) return;
        if (ArenaRules.TriesLeft(data) <= 0)
        {
            GlobalToastUI.Show($"今天的挑战次数用完了（每天 {ArenaRules.DailyTries} 次）", true);
            return;
        }
        _pendingRowIdx = rowIdx;
        // 【2026-11-20 主人拍板「进战斗不用再选职业」】不再弹 PlayerJobSelectUI。
        // 职业真源 = PlayerJobDefs.GetSelected()（起名后首次定 / 角色页钻石换职业写），进战 ApplyForBattle 按它发武器。
        OnArenaJobPicked();
    }

    /// <summary>PlayerJobSelectUI「进入」回调：取回刚选的职业走竞技场挑战流程。</summary>
    void OnArenaJobPicked()
    {
        OnJobPicked(PlayerJobDefs.GetSelected());
    }

    void OnJobPicked(PlayerJobId job)
    {
        int rowIdx = _pendingRowIdx;
        _pendingRowIdx = -1;
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null || rowIdx < 0)
        {
            Debug.LogError($"[Arena] 挑战回调被拦：data={(data == null ? "空" : "有")} rowIdx={rowIdx} 职业={job}（异常，报主人）");
            return;
        }
        if (!ArenaRules.IsChallengeable(data, rowIdx))
        {
            Debug.LogError($"[Arena] 挑战回调被拦：row={rowIdx} 不可挑战（我方位次 {data.arenaPlayerPos}）——点按钮时明明可挑战，异常，报主人");
            return;
        }
        // 结算冻结期兜底（选职业期间跨进结算日也不许开打）：冻结按系统时钟实时算，关游戏重进绕不过
        if (ArenaSeasonClock.IsFrozen())
        {
            GlobalToastUI.Show($"赛季结算中，排行榜已冻结。{ArenaSeasonClock.RuleLine}", true);
            return;
        }
        if (!ArenaRules.TryConsumeChallenge()) return;   // 次数不足自带 toast，可见

        // 【2026-10-30 主人拍板「竞技场真战斗」】不再掷骰直出结果（原 ResolveChallenge/ShowResult 链已删）：
        // 快照对手上下文 → 立进本旗标 → 关弹窗（DDOL 弹窗不许带进战斗场景）→ 进战斗场景。
        // 胜负由真战斗决定，结算走战斗侧（胜利=FinishStageAfterPortalReached 统一门 / 失败=死亡链 →
        // ArenaRules.ApplyBattleOutcome），原面板 + 积分格 / 失败只有图 + 扣分 toast。
        ArenaRules.PrepareChallenge(data, rowIdx);
        // 进本标记照 AdventureUI.EnterAfterJobSelect「先全清再立标记」口径（ResetPendingFlags 在前，防被清掉）
        AdventureUI.ResetPendingFlags();
        AdventureUI.PendingArenaRowIdx = rowIdx;
        Close();
        GameSceneManager.Instance?.LoadBattleScene();
    }

    void Refresh()
    {
        if (_bindFailed) return;
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null) return;
        ArenaRules.EnsurePeriods(data);   // 幂等；保证换位链合法（老档迁移也在这里触发）

        // 结算冻结期（每月最后一天）：竞技场冻结榜单 —— 所有行只显示灰杠，不给挑战入口
        bool frozen = ArenaSeasonClock.IsFrozen();

        int pos = Mathf.Clamp(data.arenaPlayerPos, 0, RowTotal - 1);
        int left = ArenaRules.TriesLeft(data);
        // 2026-10-30 主人拍板：对战次数不要字，只显示剩余数字（「对战次数」已烤在胶囊图上）；看广告 +2 累加
        // （2026-11-11 放开：每天 5 次×+2）、跨天清零回 5 次免费（口径不变）
        string myName = StoryProgress.GetPlayerName();   // 2026-10-30 主人拍板：榜单/领奖台一律用玩家起的名字（StoryProgress.GetPlayerName 唯一出口），不再写死「我」

        if (_triesText != null) _triesText.text = left.ToString();   // 只显示剩余次数（2026-10-30 主人拍板）
        if (_adBtnText != null)
            _adBtnText.text = data.arenaAdViewsToday >= ArenaRules.AdViewCapPerDay ? "已满" : $"+{ArenaRules.AdBonusTries}";

        // 我的排名条
        if (_myRankText != null) _myRankText.text = $"我的排名 第{pos + 1}名";
        if (_myName != null) _myName.text = myName;
        if (_myPtsText != null) _myPtsText.text = data.arenaPoints.ToString();   // 显示赛季积分（原误填战力估计，2026-10-30 主人拍板）
        if (_myHead != null)
            _myHead.sprite = PlayerHeadSprite("弹窗我的头像");   // 跟随玩家当前头像（2026-11-03 主人拍板「竞技场不替换节点，头像根据玩家换的头像来换」）

        // 前三领奖台：排名 r 的实体 =（r-1 == pos ? 玩家 : 机器人[r-1]）；2026-10-30 修复：旧判断 idx<pos 把玩家刷满前三
        var cardColors = new[] { Color.white, Color.white, Color.white };   // 卡图自带金银铜（2026-10-29 换图后不再 tint）
        for (int r = 1; r <= 3; r++)
        {
            int idx = r - 1;
            bool isMe = idx == pos;   // 2026-10-30 修复：只有玩家自己那一名的卡显示玩家（旧判断 idx<pos 导致前三名全是「我」）
            var bot = !isMe && idx < data.arenaBots.Count ? data.arenaBots[idx] : null;
            int i = r - 1;
            if (_podRank[i] != null)
            {
                _podRank[i].text = r.ToString();
                _podRank[i].color = RankColor(r);
            }
            if (isMe)
            {
                if (_podName[i] != null) _podName[i].text = myName;
                if (_podPts[i] != null) _podPts[i].text = data.arenaPoints.ToString();
                if (_podHead[i] != null)
                    _podHead[i].sprite = PlayerHeadSprite("领奖台头像");   // 跟随玩家当前头像（2026-11-03 主人拍板「竞技场不替换节点，头像根据玩家换的头像来换」）
            }
            else if (bot != null)
            {
                if (_podName[i] != null) _podName[i].text = bot.name;
                if (_podPts[i] != null) _podPts[i].text = bot.points.ToString();   // 显示赛季积分（原误填战力，2026-10-30 主人拍板）
                if (_podHead[i] != null)
                {
                    var sp = MercPortraitSprites.GetHead("H" + bot.avatar.ToString("D3"));
                    _podHead[i].sprite = sp;
                    if (sp == null) Debug.LogError("[Arena] 机器人头像加载失败：H" + bot.avatar.ToString("D3"));
                }
            }
            if (_podRoot[i] != null) _podRoot[i].color = cardColors[i];
        }

        for (int i = 0; i < RowTotal; i++)
        {
            bool isPlayer = i == pos;
            int listIdx = i < pos ? i : i - 1;   // 玩家行没有对应机器人
            var bot = (!isPlayer && listIdx >= 0 && listIdx < data.arenaBots.Count) ? data.arenaBots[listIdx] : null;
            bool on = isPlayer || bot != null;
            if (_rowRoots[i] != null) _rowRoots[i].SetActive(on);
            if (!on) continue;

            // 玩家行 = 选中条（_0009_条1选中，金色外框）、其余行 = 普通条（_0009_条1）；两支按路径加载（见 BuildRows），
            // 只换 sprite 引用，Image 的 Sliced/颜色/几何一概不动，随框拉伸不变形。
            if (_rowRoots[i] != null)
            {
                var img = _rowRoots[i].GetComponent<Image>();
                if (img != null && _rowBarSprite != null && _rowSelSprite != null)
                    img.sprite = isPlayer ? _rowSelSprite : _rowBarSprite;
            }

            if (_rowRank[i] != null) _rowRank[i].text = (i + 1).ToString();
            if (isPlayer)
            {
                if (_rowName[i] != null) _rowName[i].text = myName;
                if (_rowPts[i] != null) _rowPts[i].text = data.arenaPoints.ToString();
                if (_rowHead[i] != null)
                    _rowHead[i].sprite = PlayerHeadSprite("对战行头像");   // 跟随玩家当前头像（2026-11-03 主人拍板「竞技场不替换节点，头像根据玩家换的头像来换」）
            }
            else
            {
                if (_rowName[i] != null) _rowName[i].text = bot.name;
                if (_rowPts[i] != null) _rowPts[i].text = bot.points.ToString();   // 显示赛季积分（原误填战力，2026-10-30 主人拍板）
                if (_rowHead[i] != null)
                {
                    var sp = MercPortraitSprites.GetHead("H" + bot.avatar.ToString("D3"));
                    _rowHead[i].sprite = sp;
                    if (sp == null) Debug.LogError("[Arena] 机器人头像加载失败：H" + bot.avatar.ToString("D3"));
                }
            }

            // 「对战」按钮 vs 「—」互斥（参考图口径：可挑战亮按钮，其余灰杠）；结算冻结期一律灰杠
            bool canFight = !frozen && !isPlayer && ArenaRules.IsChallengeable(data, i);
            if (_rowFight[i] != null) _rowFight[i].SetActive(canFight);
            if (_rowDash[i] != null) _rowDash[i].SetActive(!canFight);
        }

        RefreshShop();   // 商店页余额/价格随 Changed 同步（积分变化/购买后即时刷新）
    }

    /// <summary>把玩家行滚到视口中间。</summary>
    void ScrollToPlayer()
    {
        if (_scroll == null) return;
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null) return;
        int pos = Mathf.Clamp(data.arenaPlayerPos, 0, RowTotal - 1);
        float offset = pos * _rowStep + _rowH * 0.5f - ViewportH * 0.5f;   // 玩家行中心对齐视口中心
        float max = Mathf.Max(1f, _contentH - ViewportH);
        _scroll.verticalNormalizedPosition = Mathf.Clamp01(1f - offset / max);
    }

    // ───────────────────── 战斗结算名次动效（2026-10-30 主人拍板） ─────────────────────
    // 胜局升名：玩家条放大 1.5 倍 → 从旧名次位上移到新位 → 砸落归位（约 2.2s）；
    // 败局掉名（-10 分按积分重排）：条在旧位淡出隐藏 → 隐身下移到新名次位 → 出现 → 落定轻震（约 2.1s）。
    // 数据来源 ArenaRules.LastBattleAnim（结算落账时写、Open 时消费清零）；纯 RT 动画，不动 prefab/排版。

    /// <summary>胜利条放大倍数（主人拍板 1.5 倍）。</summary>
    const float ShiftScaleBig = 1.5f;

    /// <summary>
    /// 清换位动效残留（幂等，每次 Open 调）：行是 DDOL 常驻对象，换位动效（CoWinShift/CoFailShift）
    /// 若被中途关弹窗打断（SetActive(false) 停协程），半透明 CanvasGroup / 缩放 / 错位 y / 滚动锁
    /// 会原样带到下一次打开——主人 2026-11-01 报「滑动看到一条机器人的条显示有问题」即此。
    /// 在 TryPlayShiftAnim 前复位：alpha=1、scale=基准、归位 y、解锁滚动；动效自己再从旧位起步不受影响。
    /// </summary>
    void ResetRowTransient()
    {
        for (int i = 0; i < RowTotal; i++)
        {
            var row = _rowRoots[i];
            if (row == null) continue;
            var cg = row.GetComponent<CanvasGroup>();
            if (cg != null) cg.alpha = 1f;
            row.transform.localScale = RowBaseScale(i);
            var rt = row.GetComponent<RectTransform>();
            if (rt != null) rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -(i * _rowStep + 4f));   // 同 BuildRows/动效 home 公式
        }
        if (_scroll != null) _scroll.enabled = true;
    }

    /// <summary>缩放基准兜底：预制体被误设成 0 时按 1 处理，防整行缩没。</summary>
    static Vector3 NormalizeBaseScale(Vector3 s)
        => (s.x <= 0.0001f || s.y <= 0.0001f || s.z <= 0.0001f) ? Vector3.one : s;

    /// <summary>第 i 行的缩放基准（克隆时缓存的预制体模板值）。</summary>
    Vector3 RowBaseScale(int i)
        => (i >= 0 && i < _rowBaseScale.Length) ? NormalizeBaseScale(_rowBaseScale[i]) : Vector3.one;

    /// <summary>Open 时消费结算标记并启动名次动效（没打过分/名次没动直接跳过——动效是锦上添花，不报错）。</summary>
    void TryPlayShiftAnim()
    {
        int anim = ArenaRules.LastBattleAnim;
        ArenaRules.LastBattleAnim = 0;
        if (anim == 0 || _scroll == null) return;
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null) return;
        int pos = Mathf.Clamp(data.arenaPlayerPos, 0, RowTotal - 1);
        var rt = _rowRoots[pos] != null ? _rowRoots[pos].GetComponent<RectTransform>() : null;
        if (rt == null) return;
        StartCoroutine(anim > 0 ? CoWinShift(rt, pos, anim) : CoFailShift(rt, pos, -anim));
    }

    /// <summary>胜局升名：放大1.5 → 上移到新名次位 → 砸落归位。条恒 SetAsLastSibling 压列表最上层，途经/压住邻行即「飞过」，无需藏行。</summary>
    IEnumerator CoWinShift(RectTransform rt, int newPos, int upRows)
    {
        float baseY = -(newPos * _rowStep + 4f);
        float fromY = -((newPos + upRows) * _rowStep + 4f);   // 旧名次位（下方）
        float x = rt.anchoredPosition.x;
        var bs = RowBaseScale(newPos);                        // 预制体模板原始缩放（2026-11-11）

        rt.SetAsLastSibling();
        if (_scroll != null) _scroll.enabled = false;        // 动效期间锁滚动防打架
        rt.anchoredPosition = new Vector2(x, fromY);

        yield return Tween(0.35f, k => rt.localScale = bs * (1f + (ShiftScaleBig - 1f) * EaseOutCubic(k)));       // 放大 1.5
        yield return Tween(1.55f, k => rt.anchoredPosition = new Vector2(x, Mathf.Lerp(fromY, baseY, EaseInOutCubic(k)))); // 上移到新位
        yield return Tween(0.22f, k => rt.localScale = bs * Mathf.Lerp(ShiftScaleBig, 1f, EaseInCubic(k)));       // 砸落骤缩
        yield return Tween(0.12f, k => rt.localScale = new Vector3(bs.x * (1f + 0.06f * (1f - k)), bs.y * (1f - 0.08f * (1f - k)), bs.z));     // 落地震一下

        rt.localScale = bs;
        rt.anchoredPosition = new Vector2(x, baseY);
        EndShift();
    }

    /// <summary>败局掉名：旧位淡出隐藏 → 隐身下移到新名次位 → 出现 → 落定轻震（掉名幅度大时起点在屏外，隐身滑行不受影响）。</summary>
    IEnumerator CoFailShift(RectTransform rt, int newPos, int downRows)
    {
        float baseY = -(newPos * _rowStep + 4f);
        float fromY = -((newPos - downRows) * _rowStep + 4f);   // 旧名次位（上方）
        float x = rt.anchoredPosition.x;
        var bs = RowBaseScale(newPos);                          // 预制体模板原始缩放（2026-11-11）
        var cg = rt.GetComponent<CanvasGroup>();
        if (cg == null) cg = rt.gameObject.AddComponent<CanvasGroup>();

        rt.SetAsLastSibling();
        if (_scroll != null) _scroll.enabled = false;
        rt.anchoredPosition = new Vector2(x, fromY);

        yield return Tween(0.45f, k => cg.alpha = 1f - k);                                                                  // 旧位淡出隐藏
        yield return Tween(0.8f, k => rt.anchoredPosition = new Vector2(x, Mathf.Lerp(fromY, baseY, EaseInCubic(k))));      // 隐身下移到新位
        yield return Tween(0.5f, k => cg.alpha = k);                                                                        // 到位后出现
        yield return Tween(0.35f, k => { float s = 1f + 0.06f * (1f - k); rt.localScale = new Vector3(bs.x * s, bs.y * (2f - s), bs.z); });   // 落定轻震

        rt.localScale = bs;
        rt.anchoredPosition = new Vector2(x, baseY);
        cg.alpha = 1f;
        EndShift();
    }

    /// <summary>动效收尾：解锁滚动 + 玩家行重新居中（行显隐/底图由既有 Refresh 链管，动效不碰）。</summary>
    void EndShift()
    {
        if (_scroll != null) _scroll.enabled = true;
        ScrollToPlayer();
    }

    /// <summary>轻量补间：每帧回传 0~1 进度（unscaled 防暂停影响），结束必回传 1。</summary>
    static IEnumerator Tween(float dur, System.Action<float> apply)
    {
        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            apply(Mathf.Clamp01(t / dur));
            yield return null;
        }
        apply(1f);
    }

    static float EaseOutCubic(float k) => 1f - Mathf.Pow(1f - k, 3f);
    static float EaseInCubic(float k) => k * k * k;
    static float EaseInOutCubic(float k) => k < 0.5f ? 4f * k * k * k : 1f - Mathf.Pow(-2f * k + 2f, 3f) / 2f;
}
