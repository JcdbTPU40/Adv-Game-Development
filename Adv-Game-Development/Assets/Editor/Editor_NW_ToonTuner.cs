// =====================================================================
//  Editor_NW_ToonTuner.cs   ※必ず「Editor」という名前のフォルダに入れること（Assets/Editor/Shader 推奨）
//  メニュー：NW → シェーダー調整
//
//  NW/ToonChar（キャラ）・NW/ToonMonster（モンスター）・NW/ToonEnv（環境）のマテリアルを1つの画面でまとめて調整する。
//  ・選択中のオブジェクト（子も含む）か、シーン全体のマテリアルを一覧にする
//  ・チェックしたマテリアルへ、スライダーの値をまとめて反映（Ctrl+Z で戻せる）
//  ・「肌だけ」「金属だけ」などで対象をすばやく絞れる
//  ・まとまりごとに「初期値に戻す」、調整した値をプリセットとして保存・読み込み
//  ・「リアル調整」タブ：Toon ⇔ リアル（MHW のような質感）をまとめて切り替え、リアルの見た目を細かく調整（2026-10-20）
//  ・確認用のライト操作（向き・高さ・強さ・色・自動で回す）と環境光の明るさ
//  再生中に変えた値もそのまま残る（マテリアルはアセットなので）。
// =====================================================================
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public class NW_ToonTuner : EditorWindow
{
    const string CharShader = "NW/ToonChar";
    const string EnvShader  = "NW/ToonEnv";
    const string MonsterShader = "NW/ToonMonster";
    const string PresetDir  = "Assets/NW_ToonPresets";

    [MenuItem("NW/シェーダー調整")]
    static void Open() => GetWindow<NW_ToonTuner>("シェーダー調整");

    // ---------------------------------------------------------------
    //  調整する項目
    // ---------------------------------------------------------------
    struct Item
    {
        public string prop, label;
        public Item(string prop, string label) { this.prop = prop; this.label = label; }
    }

    class Group
    {
        public string title;
        public Item[] items;
        public Group(string title, params Item[] items) { this.title = title; this.items = items; }
    }

    static readonly Group[] CharGroups =
    {
        new Group("全体",
            new Item("_Realism", "リアル度"),
            new Item("_ShadowThreshold", "影の位置"),
            new Item("_ShadowSoftness", "影の境界のぼかし"),
            new Item("_ShadowColor", "影の色"),
            new Item("_ShadowSaturation", "影の彩度"),
            new Item("_ReceiveShadow", "落ち影の濃さ"),
            new Item("_AmbientStrength", "環境光の強さ"),
            new Item("_SpecularStrength", "ハイライトの強さ"),
            new Item("_EnvReflection", "環境反射"),
            new Item("_NormalScale", "ノーマルの強さ"),
            new Item("_DetailNormalScale", "ディテールノーマルの強さ")),
        new Group("肌（柔らかさ）",
            new Item("_SkinScatterRadius", "光の回り込みの幅"),
            new Item("_SkinScatterColor", "散乱の色"),
            new Item("_SkinCurvature", "曲率の影響"),
            new Item("_SkinNormalBlur", "陰影用の法線ぼかし"),
            new Item("_SkinShadowColor", "肌の影の色"),
            new Item("_SSSStrength", "影の境界の赤み"),
            new Item("_SkinAOColor", "肌の AO の色"),
            new Item("_SkinSmoothness", "肌のツヤの細かさ"),
            new Item("_SkinSpecular", "肌のツヤの強さ"),
            new Item("_FuzzStrength", "うぶ毛の光"),
            new Item("_FuzzColor", "うぶ毛の光の色"),
            new Item("_TransStrength", "透け（逆光）"),
            new Item("_SkinIllust", "イラスト風の肌"),
            new Item("_SkinGlossSize", "ツヤの大きさ"),
            new Item("_SkinGlossSharp", "ツヤの縁のくっきり度"),
            new Item("_SkinGlossIntensity", "ツヤの強さ"),
            new Item("_SkinGlossViewLight", "カメラ側からのツヤ"),
            new Item("_SkinGlossBreakup", "ツヤの崩し（濡れた筋）"),
            new Item("_SkinShadowLift", "影の赤み・明るさ"),
            new Item("_SkinEdgeBlush", "輪郭の血色"),
            new Item("_SkinBlushColor", "血色の色")),
        new Group("質感（プラスチック感）",
            new Item("_MicroVariation", "細かいムラ"),
            new Item("_MicroScale", "ムラの細かさ"),
            new Item("_Fabric", "布"),
            new Item("_SheenStrength", "布の光沢の強さ"),
            new Item("_SheenColor", "布の光沢の色"),
            new Item("_SheenRoughness", "布の光沢の広がり")),
        new Group("金属",
            new Item("_MetalReflection", "映り込みの強さ"),
            new Item("_MetalSpecular", "金属のハイライト"),
            new Item("_MetalContrast", "メリハリ（影側を暗く）"),
            new Item("_MetalFakeEnv", "スタジオ環境の映り込み"),
            new Item("_MetalEnvSky", "スタジオ：空の色"),
            new Item("_MetalEnvHorizon", "スタジオ：水平線の光"),
            new Item("_MetalEnvGround", "スタジオ：地面の色")),
        new Group("発光",
            new Item("_EmissionColor", "発光色（黒 = なし）"),
            new Item("_EmissionPulseSpeed", "脈動の速さ（0 = なし）"),
            new Item("_EmissionPulseMin", "脈動の一番暗いとき")),
        new Group("顔",
            new Item("_FaceShadowSoftness", "顔の影のぼかし"),
            new Item("_FaceRealism", "顔の立体の陰影")),
        new Group("リム",
            new Item("_RimStrength", "リムの強さ"),
            new Item("_RimColor", "リムの色"),
            new Item("_RimWidth", "リムの幅"),
            new Item("_RimLightSide", "ライト側だけに出す")),
        new Group("アウトライン",
            new Item("_OutlineEnable", "アウトライン"),
            new Item("_OutlineWidth", "線の太さ"),
            new Item("_OutlineColor", "線の色"),
            new Item("_OutlineAuto", "線の色を自動で"),
            new Item("_OutlineDarken", "自動：暗さ"),
            new Item("_OutlineSaturation", "自動：鮮やかさ"),
            new Item("_OutlineTintGray", "自動：白・灰色に色味"),
            new Item("_OutlineFadeStart", "細くなり始める距離（m）"),
            new Item("_OutlineFadeEnd", "消える距離（m）")),
        new Group("影を入れない",
            new Item("_CastShadows", "影を落とす"),
            new Item("_NoShade", "陰影を消す量")),
    };

    static readonly Group[] EnvGroups =
    {
        new Group("全体",
            new Item("_Realism", "リアル度"),
            new Item("_Saturation", "全体の彩度"),
            new Item("_AmbientStrength", "環境光（GI）の強さ"),
            new Item("_SpecularStrength", "ハイライトの強さ"),
            new Item("_EnvReflection", "環境反射"),
            new Item("_ReceiveShadow", "落ち影の濃さ"),
            new Item("_NormalScale", "ノーマルの強さ"),
            new Item("_DetailNormalScale", "ディテールノーマルの強さ")),
        new Group("発光",
            new Item("_EmissionColor", "発光色（黒 = なし）"),
            new Item("_EmissionPulseSpeed", "脈動の速さ（0 = なし）"),
            new Item("_EmissionPulseMin", "脈動の一番暗いとき")),
        new Group("アニメ要素",
            new Item("_ShadowThreshold", "影の位置"),
            new Item("_ShadowSoftness", "影の境界のぼかし"),
            new Item("_ShadowColor", "影の色"),
            new Item("_ShadowSaturation", "影の彩度"),
            new Item("_CastShadowEdge", "落ち影の縁のくっきり度"),
            new Item("_GITint", "環境光を影の色に寄せる"),
            new Item("_SpecToon", "ハイライトをアニメ調に")),
        new Group("リム",
            new Item("_RimStrength", "リムの強さ"),
            new Item("_RimColor", "リムの色"),
            new Item("_RimPower", "リムの絞り")),
        new Group("影を入れない",
            new Item("_CastShadows", "影を落とす"),
            new Item("_NoShade", "陰影を消す量")),
    };

    // モンスター：モンスター用の項目 ＋ キャラと同じ項目（顔は使わないので外す）
    static readonly Group[] MonsterGroups = new[]
    {
        new Group("モンスター",
            new Item("_HueShift", "色相をずらす（色違い）"),
            new Item("_VariantSaturation", "鮮やかさ"),
            new Item("_VariantBrightness", "明るさ"),
            new Item("_Wetness", "ぬめり（濡れ・スライム）"),
            new Item("_Iridescence", "玉虫色（甲殻・うろこ）"),
            new Item("_IridescenceShift", "玉虫色の色のずれ"),
            new Item("_IridescenceScale", "玉虫色の縞の数"),
            new Item("_Parallax", "高さの強さ（Height）"),
            new Item("_InnerGlow", "内側の光の強さ"),
            new Item("_InnerGlowColor", "内側の光の色"),
            new Item("_InnerGlowPower", "内側の光の細さ"),
            new Item("_HitFlashColor", "被弾フラッシュの色"),
            new Item("_DissolveScale", "消える模様の細かさ"),
            new Item("_DissolveEdge", "消える縁の幅"),
            new Item("_DissolveEdgeColor", "消える縁の色")),
    }.Concat(CharGroups.Where(g => g.title != "顔")).ToArray();

    // リアル調整タブ：キャラ・モンスター・環境の全部（マテリアルに無い項目は出ない）
    static readonly Group[] RealGroups =
    {
        new Group("リアル調整（MHW のような質感）",
            new Item("_Realism", "リアル度"),
            new Item("_SpecOcclusion", "ツヤの遮蔽（くぼみ）"),
            new Item("_Cavity", "くぼみの影"),
            new Item("_RealSpecular", "リアルのツヤの強さ"),
            new Item("_RealShadowDepth", "影の深さ"),
            new Item("_RealContrast", "コントラスト"),
            new Item("_RealSaturation", "彩度"),
            new Item("_NormalScale", "ノーマルの強さ"),
            new Item("_BumpBoost", "凹凸の強調（影・環境光の中でも）"),
            new Item("_EdgeHighlight", "鱗の縁を明るく・溝を暗く"),
            new Item("_EdgeWidth", "縁の幅"),
            new Item("_AOPower", "溝の深さ（AO を締める）"),
            new Item("_GrooveDark", "溝の暗さ（ノーマルから）"),
            new Item("_MicroShadow", "溝の奥の影（マイクロシャドウ）"),
            new Item("_HardSheen", "硬いツヤ（ぬいぐるみ感を消す）"),
            new Item("_HardSheenSmooth", "硬いツヤの鋭さ"),
            new Item("_Parallax", "高さの強さ（Height）"),
            new Item("_OcclusionStrength", "AO の強さ"),
            new Item("_MicroVariation", "細かいムラ"),
            new Item("_EnvReflection", "環境反射")),
    };

    static readonly string[] CharDebug = { "なし", "明るさ", "法線", "金属度", "AO", "肌", "滑らかさ", "曲率", "薄さ", "肌の陰影", "ノーマルマップそのまま", "UVチェッカー" };
    static readonly string[] EnvDebug  = { "なし", "明るさ", "法線", "金属度", "AO", "アニメ度", "滑らかさ", "GI" };

    // ---------------------------------------------------------------
    //  状態
    // ---------------------------------------------------------------
    class Entry
    {
        public Material mat;
        public bool on = true;
        public string kind;
    }

    enum Tab { Char, Monster, Env, Real, Light }
    static readonly string[] TabNames = { "キャラ", "モンスター", "環境", "リアル調整", "ライト" };

    static bool IsToon(Material m) => m != null && m.shader != null
        && (m.shader.name == CharShader || m.shader.name == EnvShader || m.shader.name == MonsterShader);

    string TabShader => tab == Tab.Char ? CharShader : tab == Tab.Monster ? MonsterShader : EnvShader;
    Group[] TabGroups => tab == Tab.Real ? RealGroups : tab == Tab.Char ? CharGroups : tab == Tab.Monster ? MonsterGroups : EnvGroups;

    // このタブで扱うマテリアルか（リアル調整タブは Toon 系の全部）
    bool TabMatch(Material m) => m != null && m.shader != null && (tab == Tab.Real ? IsToon(m) : m.shader.name == TabShader);

    // プリセットの保存・読み込みはリアル調整の項目も含める
    static Group[] GroupsOf(Shader sh) => (sh.name == CharShader ? CharGroups : sh.name == MonsterShader ? MonsterGroups : EnvGroups).Concat(RealGroups).ToArray();
    static string PrefixOf(Shader sh) => sh.name == CharShader ? "Char" : sh.name == MonsterShader ? "Monster" : "Env";

    Tab tab;
    bool sceneWide;
    Vector2 listScroll, bodyScroll;
    readonly List<Entry> entries = new List<Entry>();
    readonly Dictionary<string, bool> folds = new Dictionary<string, bool>();
    string presetName = "MyPreset";
    int presetIndex;

    // ライト
    bool autoRotate;
    float rotateSpeed = 30f;
    double lastTime;

    void OnEnable()
    {
        Refresh();
        EditorApplication.update += OnEditorUpdate;
        Undo.undoRedoPerformed += Repaint;
    }

    void OnDisable()
    {
        EditorApplication.update -= OnEditorUpdate;
        Undo.undoRedoPerformed -= Repaint;
    }

    void OnSelectionChange()
    {
        if (!sceneWide) { Refresh(); Repaint(); }
    }

    void OnFocus() => Refresh();

    // ---------------------------------------------------------------
    //  一覧づくり
    // ---------------------------------------------------------------
    void Refresh()
    {
        var keep = entries.Where(e => e.mat != null).ToDictionary(e => e.mat, e => e.on);
        entries.Clear();

        IEnumerable<Renderer> renderers;
        if (sceneWide)
            renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        else
            renderers = Selection.gameObjects.SelectMany(g => g.GetComponentsInChildren<Renderer>(true));

        var mats = new HashSet<Material>();
        foreach (Renderer r in renderers)
            foreach (Material m in r.sharedMaterials)
                if (IsToon(m))
                    mats.Add(m);

        // Project ウィンドウでマテリアルを直接選んでいる場合も対象にする
        if (!sceneWide)
            foreach (Material m in Selection.objects.OfType<Material>())
                if (IsToon(m))
                    mats.Add(m);

        foreach (Material m in mats.OrderBy(m => m.name))
            entries.Add(new Entry { mat = m, on = !keep.TryGetValue(m, out bool on) || on, kind = Kind(m) });
    }

    static string KindOfShader(Material m) => m.shader.name == CharShader ? "キャラ" : m.shader.name == MonsterShader ? "モンスター" : "環境";

    static string Kind(Material m)
    {
        var tags = new List<string>();
        bool mask = m.HasProperty("_MaskMap") && m.GetTexture("_MaskMap") != null;
        if (m.HasProperty("_SkinAmount") && m.GetFloat("_SkinAmount") > 0.5f) tags.Add("肌");
        if (m.HasProperty("_FaceSDF") && m.GetTexture("_FaceSDF") != null) tags.Add("顔");
        if (!mask && m.HasProperty("_Metallic") && m.GetFloat("_Metallic") > 0.5f) tags.Add("金属");
        if (m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > 0.5f) tags.Add("切り抜き");
        if (mask) tags.Add("マスク");
        return tags.Count > 0 ? string.Join("・", tags) : "-";
    }

    Material[] Targets() =>
        entries.Where(e => e.on && TabMatch(e.mat)).Select(e => e.mat).ToArray();

    // ---------------------------------------------------------------
    //  画面
    // ---------------------------------------------------------------
    void OnGUI()
    {
        tab = (Tab)GUILayout.Toolbar((int)tab, TabNames, GUILayout.Height(24));
        EditorGUILayout.Space(4);

        if (tab == Tab.Light)
        {
            bodyScroll = EditorGUILayout.BeginScrollView(bodyScroll);
            DrawLight();
            EditorGUILayout.EndScrollView();
            return;
        }

        string shaderName = tab == Tab.Real ? "NW/ToonChar・ToonMonster・ToonEnv" : TabShader;
        DrawTargetList();

        Material[] mats = Targets();
        EditorGUILayout.Space(4);
        if (mats.Length == 0)
        {
            EditorGUILayout.HelpBox(sceneWide
                ? $"シーンに {shaderName} のマテリアルがありません。"
                : $"{shaderName} を使ったオブジェクト（またはマテリアル）を選択してください。「シーン全体」でまとめて探すこともできます。",
                MessageType.Info);
            return;
        }

        bodyScroll = EditorGUILayout.BeginScrollView(bodyScroll);
        Group[] groups = TabGroups;
        if (tab == Tab.Real)
        {
            DrawLookSwitch(mats);
            foreach (Group g in groups) DrawGroup(g, mats);
        }
        else
        {
            foreach (Group g in groups) DrawGroup(g, mats);
            DrawDebug(mats, tab == Tab.Env ? EnvDebug : CharDebug);
            EditorGUILayout.Space(6);
            DrawPresets(mats, groups);
        }
        EditorGUILayout.EndScrollView();
    }

    // Toon ⇔ リアル（MHW のような質感）の切り替え
    static readonly string[] LookNames = { "Toon", "リアル（MHW風）" };

    static void DrawLookSwitch(Material[] mats)
    {
        int real = mats.Count(NW_ToonLook.IsReal);
        int cur = real == 0 ? 0 : real == mats.Length ? 1 : -1;
        string state = cur == 0 ? "いまは Toon" : cur == 1 ? "いまは リアル（MHW風）" : $"Toon とリアルがまざっています（リアル {real} / {mats.Length}）";
        EditorGUILayout.LabelField("見た目", state, EditorStyles.boldLabel);
        int sel = GUILayout.Toolbar(cur, LookNames, GUILayout.Height(30));
        if (sel != cur && sel >= 0)
        {
            Undo.RecordObjects(mats, sel == 1 ? "NW リアルにする" : "NW Toonに戻す");
            foreach (Material m in mats)
            {
                if (sel == 1) NW_ToonLook.SetReal(m);
                else          NW_ToonLook.SetToon(m);
            }
            SceneView.RepaintAll();
        }
        EditorGUILayout.HelpBox(
            "リアル：アウトラインを消し、リアル度を上げて、くぼみの影・ツヤの遮蔽・深い影・落ち着いた色にします（モンハンワールドのような質感）。\n" +
            "Toon：リアルにする前の値に戻します。\n" +
            "下の項目でリアルの見た目を細かく詰められます（リアル度が高いほど効きます）。",
            MessageType.None);
        EditorGUILayout.Space(4);
    }

    void DrawTargetList()
    {
        EditorGUILayout.BeginHorizontal();
        bool sw = GUILayout.Toggle(sceneWide, sceneWide ? "対象：シーン全体" : "対象：選択中", EditorStyles.miniButton, GUILayout.Width(120));
        if (sw != sceneWide) { sceneWide = sw; Refresh(); }
        if (GUILayout.Button("一覧を更新", EditorStyles.miniButton, GUILayout.Width(80))) Refresh();
        GUILayout.FlexibleSpace();
        var list = entries.Where(e => TabMatch(e.mat)).ToList();
        if (GUILayout.Button("全部", EditorStyles.miniButtonLeft))  list.ForEach(e => e.on = true);
        if (tab == Tab.Char || tab == Tab.Monster || tab == Tab.Real)
        {
            if (GUILayout.Button("肌だけ", EditorStyles.miniButtonMid))   list.ForEach(e => e.on = e.kind.Contains("肌"));
            if (GUILayout.Button("金属だけ", EditorStyles.miniButtonMid)) list.ForEach(e => e.on = e.kind.Contains("金属") || e.kind.Contains("マスク"));
        }
        if (GUILayout.Button("なし", EditorStyles.miniButtonRight)) list.ForEach(e => e.on = false);
        EditorGUILayout.EndHorizontal();

        int rows = Mathf.Clamp(list.Count, 1, 6);
        listScroll = EditorGUILayout.BeginScrollView(listScroll, EditorStyles.helpBox, GUILayout.Height(rows * 20 + 8));
        foreach (Entry e in list)
        {
            EditorGUILayout.BeginHorizontal();
            e.on = EditorGUILayout.Toggle(e.on, GUILayout.Width(18));
            if (GUILayout.Button(e.mat.name, EditorStyles.label)) EditorGUIUtility.PingObject(e.mat);
            GUILayout.FlexibleSpace();
            GUILayout.Label(tab == Tab.Real ? KindOfShader(e.mat) + (NW_ToonLook.IsReal(e.mat) ? "・リアル" : "・Toon") + "　" + e.kind : e.kind, EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();
        }
        if (list.Count == 0) GUILayout.Label("（なし）", EditorStyles.miniLabel);
        EditorGUILayout.EndScrollView();
        EditorGUILayout.LabelField($"調整するマテリアル：{list.Count(e => e.on)} / {list.Count}", EditorStyles.miniLabel);
    }

    void DrawGroup(Group g, Material[] mats)
    {
        string key = tab + g.title;
        if (!folds.TryGetValue(key, out bool open)) open = g.title == "全体" || g.title.StartsWith("肌") || g.title == "アニメ要素" || g.title == "モンスター" || g.title.StartsWith("リアル調整");
        open = EditorGUILayout.BeginFoldoutHeaderGroup(open, g.title);
        folds[key] = open;
        if (open)
        {
            EditorGUI.indentLevel++;
            if (g.items[0].prop == "_Realism") DrawRatio(mats);
            foreach (Item it in g.items) DrawProp(mats, it.prop, it.label);
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("初期値に戻す", EditorStyles.miniButton, GUILayout.Width(90))) ResetGroup(g, mats);
            EditorGUILayout.EndHorizontal();
            EditorGUI.indentLevel--;
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    static void DrawRatio(Material[] mats)
    {
        float r = mats[0].GetFloat("_Realism");
        int real = Mathf.RoundToInt(r * 10f);
        bool mixed = mats.Any(m => !Mathf.Approximately(m.GetFloat("_Realism"), r));
        EditorGUILayout.LabelField(" ", mixed ? "リアル : アニメ（マテリアルごとに違う）" : $"リアル {real} : アニメ {10 - real}", EditorStyles.boldLabel);
    }

    static void DrawProp(Material[] mats, string prop, string label)
    {
        Material first = mats.FirstOrDefault(m => m.HasProperty(prop));
        if (first == null) return;
        Shader sh = first.shader;
        int idx = sh.FindPropertyIndex(prop);
        if (idx < 0) return;

        ShaderPropertyType type = sh.GetPropertyType(idx);
        Material[] has = mats.Where(m => m.HasProperty(prop)).ToArray();

        if (type == ShaderPropertyType.Color)
        {
            Color c = first.GetColor(prop);
            EditorGUI.showMixedValue = has.Any(m => m.GetColor(prop) != c);
            bool hdr = (sh.GetPropertyFlags(idx) & ShaderPropertyFlags.HDR) != 0;
            EditorGUI.BeginChangeCheck();
            c = EditorGUILayout.ColorField(new GUIContent(label), c, true, false, hdr);
            if (EditorGUI.EndChangeCheck()) SetAll(has, prop, m => m.SetColor(prop, c));
        }
        else if (type == ShaderPropertyType.Range || type == ShaderPropertyType.Float)
        {
            float v = first.GetFloat(prop);
            EditorGUI.showMixedValue = has.Any(m => !Mathf.Approximately(m.GetFloat(prop), v));
            EditorGUI.BeginChangeCheck();
            if (type == ShaderPropertyType.Range)
            {
                Vector2 lim = sh.GetPropertyRangeLimits(idx);
                v = EditorGUILayout.Slider(label, v, lim.x, lim.y);
            }
            else if (sh.GetPropertyAttributes(idx).Any(a => a.StartsWith("Toggle")))
            {
                v = EditorGUILayout.Toggle(label, v > 0.5f) ? 1f : 0f;
            }
            else
            {
                v = EditorGUILayout.FloatField(label, v);
            }
            if (EditorGUI.EndChangeCheck()) SetAll(has, prop, m => m.SetFloat(prop, v));
        }
        EditorGUI.showMixedValue = false;
    }

    static void SetAll(Material[] mats, string prop, System.Action<Material> set)
    {
        Undo.RecordObjects(mats, "NW Toon調整");
        foreach (Material m in mats)
        {
            set(m);
            AfterSet(m, prop);
            EditorUtility.SetDirty(m);
        }
        SceneView.RepaintAll();
    }

    // パスの ON/OFF が必要な項目（インスペクターと同じ処理）
    static void AfterSet(Material m, string prop)
    {
        if (prop == "_OutlineEnable") m.SetShaderPassEnabled("SRPDefaultUnlit", m.GetFloat(prop) > 0.5f);
        if (prop == "_CastShadows")   m.SetShaderPassEnabled("ShadowCaster",    m.GetFloat(prop) > 0.5f);
        if (prop == "_EmissionColor")
        {
            bool on = m.GetColor(prop).maxColorComponent > 0.0001f;
            if (on) m.EnableKeyword("_EMISSION"); else m.DisableKeyword("_EMISSION");
            if (m.shader.name == EnvShader)
                m.globalIlluminationFlags = on ? MaterialGlobalIlluminationFlags.BakedEmissive : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }
    }

    void ResetGroup(Group g, Material[] mats)
    {
        Undo.RecordObjects(mats, "NW Toon 初期値");
        foreach (Material m in mats)
        {
            var def = new Material(m.shader);
            foreach (Item it in g.items) CopyProp(def, m, it.prop);
            DestroyImmediate(def);
            EditorUtility.SetDirty(m);
        }
        SceneView.RepaintAll();
    }

    static void CopyProp(Material from, Material to, string prop)
    {
        if (!from.HasProperty(prop) || !to.HasProperty(prop)) return;
        int idx = to.shader.FindPropertyIndex(prop);
        ShaderPropertyType type = to.shader.GetPropertyType(idx);
        if (type == ShaderPropertyType.Color)       to.SetColor(prop, from.GetColor(prop));
        else if (type == ShaderPropertyType.Vector) to.SetVector(prop, from.GetVector(prop));
        else if (type == ShaderPropertyType.Range || type == ShaderPropertyType.Float) to.SetFloat(prop, from.GetFloat(prop));
        AfterSet(to, prop);
    }

    void DrawDebug(Material[] mats, string[] names)
    {
        EditorGUILayout.Space(4);
        float v = mats[0].GetFloat("_DebugView");
        EditorGUI.showMixedValue = mats.Any(m => !Mathf.Approximately(m.GetFloat("_DebugView"), v));
        EditorGUI.BeginChangeCheck();
        int sel = EditorGUILayout.Popup("デバッグ表示", Mathf.Clamp(Mathf.RoundToInt(v), 0, names.Length - 1), names);
        if (EditorGUI.EndChangeCheck()) SetAll(mats, "_DebugView", m => m.SetFloat("_DebugView", sel));
        EditorGUI.showMixedValue = false;
    }

    // ---------------------------------------------------------------
    //  プリセット（調整した値だけを .mat に保存。テクスチャは保存・上書きしない）
    // ---------------------------------------------------------------
    void DrawPresets(Material[] mats, Group[] groups)
    {
        EditorGUILayout.LabelField("プリセット", EditorStyles.boldLabel);
        Shader sh = mats[0].shader;

        EditorGUILayout.BeginHorizontal();
        presetName = EditorGUILayout.TextField("名前", presetName);
        if (GUILayout.Button("保存", GUILayout.Width(60))) SavePreset(mats[0]);
        EditorGUILayout.EndHorizontal();

        Material[] presets = LoadPresets(sh);
        if (presets.Length == 0)
        {
            EditorGUILayout.LabelField(" ", "保存したプリセットはまだありません", EditorStyles.miniLabel);
            return;
        }
        EditorGUILayout.BeginHorizontal();
        presetIndex = Mathf.Clamp(presetIndex, 0, presets.Length - 1);
        presetIndex = EditorGUILayout.Popup("読み込む", presetIndex, presets.Select(p => p.name).ToArray());
        if (GUILayout.Button("適用", GUILayout.Width(60)))
        {
            Material src = presets[presetIndex];
            Undo.RecordObjects(mats, "NW Toon プリセット");
            foreach (Material m in mats)
            {
                foreach (Group g in groups)
                    foreach (Item it in g.items) CopyProp(src, m, it.prop);
                EditorUtility.SetDirty(m);
            }
            SceneView.RepaintAll();
        }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.LabelField(" ", "保存先：" + PresetDir + "（一覧の先頭にチェックしたマテリアルの値を保存）", EditorStyles.miniLabel);
    }

    void SavePreset(Material src)
    {
        if (!AssetDatabase.IsValidFolder(PresetDir))
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(PresetDir));
        string safe = string.Join("_", presetName.Split(Path.GetInvalidFileNameChars()));
        if (string.IsNullOrEmpty(safe)) safe = "Preset";
        string path = $"{PresetDir}/{PrefixOf(src.shader)}_{safe}.mat";
        var copy = new Material(src.shader);
        foreach (Group g in GroupsOf(src.shader))
            foreach (Item it in g.items) CopyProp(src, copy, it.prop);
        copy.SetFloat("_DebugView", 0);
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
        {
            existing.CopyPropertiesFromMaterial(copy);
            EditorUtility.SetDirty(existing);
            DestroyImmediate(copy);
        }
        else
        {
            AssetDatabase.CreateAsset(copy, path);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[NW_ToonTuner] プリセットを保存しました：{path}");
    }

    static Material[] LoadPresets(Shader sh)
    {
        if (!AssetDatabase.IsValidFolder(PresetDir)) return new Material[0];
        return AssetDatabase.FindAssets("t:Material", new[] { PresetDir })
            .Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(m => m != null && m.shader == sh)
            .OrderBy(m => m.name).ToArray();
    }

    // ---------------------------------------------------------------
    //  ライト（見え方の確認用）
    // ---------------------------------------------------------------
    static Light MainLight()
    {
        if (RenderSettings.sun != null) return RenderSettings.sun;
        return Object.FindObjectsByType<Light>(FindObjectsSortMode.None)
                     .Where(l => l.type == LightType.Directional && l.isActiveAndEnabled)
                     .OrderByDescending(l => l.intensity).FirstOrDefault();
    }

    void DrawLight()
    {
        Light l = MainLight();
        if (l == null)
        {
            EditorGUILayout.HelpBox("シーンに Directional Light がありません。", MessageType.Warning);
            return;
        }

        EditorGUILayout.LabelField("メインライト", EditorStyles.boldLabel);
        EditorGUI.BeginDisabledGroup(true);
        EditorGUILayout.ObjectField("ライト", l, typeof(Light), true);
        EditorGUI.EndDisabledGroup();

        Vector3 e = l.transform.eulerAngles;
        float pitch = e.x > 180f ? e.x - 360f : e.x;
        float yaw = e.y;

        EditorGUI.BeginChangeCheck();
        yaw   = EditorGUILayout.Slider("向き（左右）", yaw, 0f, 360f);
        pitch = EditorGUILayout.Slider("高さ", pitch, -10f, 90f);
        float intensity = EditorGUILayout.Slider("強さ", l.intensity, 0f, 5f);
        Color color = EditorGUILayout.ColorField("色", l.color);
        float shadow = EditorGUILayout.Slider("影の濃さ", l.shadowStrength, 0f, 1f);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObjects(new Object[] { l, l.transform }, "NW ライト調整");
            l.transform.rotation = Quaternion.Euler(pitch, yaw, e.z);
            l.intensity = intensity;
            l.color = color;
            l.shadowStrength = shadow;
            SceneView.RepaintAll();
        }

        EditorGUILayout.BeginHorizontal();
        autoRotate = EditorGUILayout.Toggle("自動で回す", autoRotate);
        rotateSpeed = EditorGUILayout.Slider(rotateSpeed, 5f, 180f);
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.LabelField(" ", "肌の回り込み・金属の映り込みの確認に便利（回した角度はそのまま残る）", EditorStyles.miniLabel);

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("環境光", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        float amb = EditorGUILayout.Slider("環境光の明るさ", RenderSettings.ambientIntensity, 0f, 3f);
        float refl = EditorGUILayout.Slider("反射の明るさ", RenderSettings.reflectionIntensity, 0f, 2f);
        if (EditorGUI.EndChangeCheck())
        {
            RenderSettings.ambientIntensity = amb;
            RenderSettings.reflectionIntensity = refl;
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(l.gameObject.scene);
            SceneView.RepaintAll();
        }
        EditorGUILayout.LabelField(" ", "環境光の明るさは Lighting の Environment Lighting が Skybox のときに効く", EditorStyles.miniLabel);
    }

    void OnEditorUpdate()
    {
        double now = EditorApplication.timeSinceStartup;
        float dt = (float)(now - lastTime);
        lastTime = now;
        if (!autoRotate || dt <= 0f || dt > 0.5f) return;

        Light l = MainLight();
        if (l == null) return;
        l.transform.Rotate(0f, rotateSpeed * dt, 0f, Space.World);
        SceneView.RepaintAll();
        if (tab == Tab.Light) Repaint();
    }
}
