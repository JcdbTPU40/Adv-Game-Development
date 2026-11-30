using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// =====================================================================
//  Editor_NW_PainterTexImport.cs   ※「Editor」という名前のフォルダに入れること
//  NW/Painterテクスチャ割り当て ウィンドウ（配布版・このファイル1つで動く）
//   Substance Painter で書き出したテクスチャを、マテリアルにまとめて自動で入れる。
//
//   対応シェーダー（プロジェクトにある物だけ選べる）
//     ・URP の Lit（Universal Render Pipeline/Lit）
//     ・Built-in の Standard
//     ・HDRP の Lit（HDRP/Lit）
//     ・NW/ToonChar・NW/ToonMonster・NW/ToonEnv（入っていれば）
//     ・変えない（今のシェーダーのまま、入れられる所にだけ入れる）
//
//   Painter の書き出し名（$mesh_$textureSet_○○）の $textureSet = マテリアル名 で対応づける。
//     ○○_Base_color（BaseMap / BaseColor / Albedo / Diffuse） → ベース色
//     ○○_Normal_OpenGL（Normal / NormalMap / Normal_DirectX）  → ノーマル（Normal_OpenGL を優先）
//     ○○_Metallic（Base_metalness / Metalness）
//     ○○_Roughness（Specular_roughness）
//     ○○_Mixed_AO（AO / Occlusion / AmbientOcclusion）
//        → 3枚をまとめて「○○_MaskMap.png」（R 金属 / G AO / B 0 / A 滑らかさ＝1−粗さ）を作って入れる
//          URP・Standard：Metallic マップ（R 金属 / A 滑らかさ）と Occlusion マップ（G）に入れる
//          HDRP・NW：Mask Map に入れる（同じ並び）
//          元の画像のほうが新しい（Painter で書き出し直した）ときは作り直す
//     ○○_MaskMap（Mask） → 自分で作った Mask Map をそのまま使う（R 金属 / G AO / B 自由 / A 滑らかさ）
//     ○○_Opacity（Alpha / Transparency）
//        → ベース色と合わせて「○○_BaseAlpha.png」（RGB ベース色 / A 不透明度）を作ってベース色に入れる
//          全部 1 → 使わない／0 と 1 だけ → 切り抜き／途中の値がある → 半透明
//     ○○_Height（Displacement） → 視差（URP・Standard・NW/ToonMonster）。HDRP は Height Map。平らなら入れない
//     ○○_Emission（Emissive / Emission_color） → 発光
//     ○○_Thickness → 厚み（HDRP・NW）
//
//   1. メニュー NW → Painterテクスチャ割り当て
//   2. モデル（シーンのキャラ／FBX／プレハブ）を入れる
//      → テクスチャのフォルダはモデルの近くから自動で選び、そろったら自動で「探す」
//   3. シェーダーを選んで「割り当てる」
//      ・FBX の中のマテリアル（編集できない）は .mat として取り出してから入れる。
//        取り出し先に同じ名前の .mat がもうあれば、新しく作らずにそれを FBX につなぎ直す
//      ・テクスチャのインポート設定も直す（Normal = Normal map、数値の画像 = sRGB OFF、元画像の大きさまで使う）
//   ※ Ctrl+Z でマテリアルの変更は戻せる（マテリアルの取り出しとインポート設定・作った画像は戻らない）
//
//   名前の末尾で種類がわかるテクスチャは、初めて Unity に入れたときにインポート設定が自動で直る
//   （下の NW_PainterTexPostprocessor。ウィンドウの「自動でインポート設定」で OFF にできる）
// =====================================================================
public class NW_PainterTexImport : EditorWindow
{
    [MenuItem("NW/Painterテクスチャ割り当て")]
    static void Open() => GetWindow<NW_PainterTexImport>("Painterテクスチャ");

    // ---- テクスチャの種類 ----
    public enum Slot { BaseMap, Normal, Mask, Thickness, Emission, Metal, Rough, AO, Height, Opacity }
    const int SlotCount = 10;

    static readonly string[] SlotLabels = { "Base", "Normal", "Mask", "Thickness", "Emission", "金属度", "粗さ", "AO", "Height", "Opacity" };

    // 名前の末尾（長い物から判定する）。同じ種類が2枚あるときは前に書いた物を優先（Normal_OpenGL > Normal）
    static readonly string[][] SlotSuffixes =
    {
        new[] { "BaseMap", "BaseColor", "Base_Color", "Albedo", "Diffuse" },
        new[] { "Normal_OpenGL", "NormalMap", "Normal", "Normal_DirectX" },
        new[] { "MaskMap", "Mask" },
        new[] { "Thickness" },
        new[] { "Emission_Color", "Emission", "Emissive" },
        new[] { "Base_Metalness", "Metalness", "Metallic" },
        new[] { "Specular_Roughness", "Roughness" },
        new[] { "Mixed_AO", "AmbientOcclusion", "Occlusion", "AO" },
        new[] { "Height", "Displacement" },
        new[] { "Opacity", "Alpha", "Transparency" },
    };

    // ベース色＋不透明度から作る画像の末尾（どの種類の末尾にも当たらない名前にしてある＝探すときは元の画像を使う）
    const string BaseAlphaSuffix = "_BaseAlpha";

    // =====================================================================
    // シェーダーの種類（入れ先のプロパティ名・半透明の作り方が違う）
    // =====================================================================
    enum Kind { URP, Standard, HDRP, NWToon, Other }

    const string URPLit      = "Universal Render Pipeline/Lit";
    const string StandardSh  = "Standard";
    const string HDRPLit     = "HDRP/Lit";
    const string CharShader  = "NW/ToonChar";
    const string EnvShader   = "NW/ToonEnv";
    const string MonsterShader = "NW/ToonMonster";

    struct ShaderChoice { public string label, shader; public ShaderChoice(string l, string s) { label = l; shader = s; } }
    static readonly ShaderChoice[] AllChoices =
    {
        new ShaderChoice("URP Lit", URPLit),
        new ShaderChoice("Built-in Standard", StandardSh),
        new ShaderChoice("HDRP Lit", HDRPLit),
        new ShaderChoice("NW キャラ（NW/ToonChar）", CharShader),
        new ShaderChoice("NW モンスター（NW/ToonMonster）", MonsterShader),
        new ShaderChoice("NW 環境（NW/ToonEnv）", EnvShader),
    };
    const string KeepLabel = "変えない（今のシェーダーのまま）";

    static Kind KindOf(Shader sh)
    {
        if (sh == null) return Kind.Other;
        string n = sh.name;
        if (n == URPLit || n == "Universal Render Pipeline/Complex Lit" || n == "Universal Render Pipeline/Simple Lit") return Kind.URP;
        if (n == StandardSh || n == "Standard (Specular setup)") return Kind.Standard;
        if (n == HDRPLit || n == "HDRP/LitTessellation") return Kind.HDRP;
        if (n.StartsWith("NW/Toon")) return Kind.NWToon;
        return Kind.Other;
    }

    // 種類ごとの入れ先
    static string BaseProp(Kind k)     => k == Kind.Standard ? "_MainTex" : k == Kind.HDRP ? "_BaseColorMap" : "_BaseMap";
    static string NormalProp(Kind k)   => k == Kind.URP || k == Kind.Standard ? "_BumpMap" : "_NormalMap";
    static string EmissionProp(Kind k) => k == Kind.HDRP ? "_EmissiveColorMap" : "_EmissionMap";
    static string HeightProp(Kind k)   => k == Kind.HDRP ? "_HeightMap" : "_ParallaxMap";

    // ---- 画面の状態 ----
    DefaultAsset _texFolder;
    GameObject _model;
    int _shaderIndex = -1;            // _choices の番号（最後が「変えない」）
    List<ShaderChoice> _choices;
    bool _maskToOne = true;
    bool _skinFromMask = true;
    bool _skinByName = true;
    bool _fixImport = true;
    bool _autoScan = true;
    bool _showOptions;
    DefaultAsset _extractFolder;

    Object _lastModel, _lastFolder;   // 変わったら自動で探す

    // 不透明度の使い方
    enum AlphaMode { None, Clip, Transparent }

    class Row
    {
        public Material mat;
        public bool on = true;
        public bool inModel;               // FBX の中のマテリアル（取り出しが必要）
        public Material reuse;             // 取り出し先にもうある同じ名前の .mat（あればそれをつなぎ直す）
        public readonly Texture2D[] tex = new Texture2D[SlotCount];
    }
    readonly List<Row> _rows = new List<Row>();
    readonly List<string> _log = new List<string>();
    Vector2 _scroll;

    // プロジェクトにあるシェーダーだけを選べるようにする
    void BuildChoices()
    {
        _choices = AllChoices.Where(c => FindShader(c.shader) != null).ToList();
        _choices.Add(new ShaderChoice(KeepLabel, null));
        if (_shaderIndex < 0 || _shaderIndex >= _choices.Count)
        {
            // 初めは NW/ToonChar があればそれ、無ければ今のレンダーパイプラインの Lit
            string want = FindShader(CharShader) != null ? CharShader : DefaultLitShader();
            _shaderIndex = Mathf.Max(0, _choices.FindIndex(c => c.shader == want));
            if (_choices[_shaderIndex].shader == null && _choices.Count > 1) _shaderIndex = 0;
        }
    }

    static string DefaultLitShader()
    {
        RenderPipelineAsset rp = GraphicsSettings.currentRenderPipeline;
        if (rp == null) return StandardSh;
        string t = rp.GetType().Name;
        if (t.Contains("HDRenderPipeline")) return HDRPLit;
        return URPLit;
    }

    string SelectedShaderName => _choices != null && _shaderIndex >= 0 && _shaderIndex < _choices.Count ? _choices[_shaderIndex].shader : null;
    Kind SelectedKind
    {
        get
        {
            string n = SelectedShaderName;
            if (n == null) return Kind.Other;
            return KindOf(FindShader(n));
        }
    }

    void OnEnable() => BuildChoices();
    void OnFocus() => BuildChoices();

    // =====================================================================
    // 画面
    // =====================================================================
    void OnGUI()
    {
        if (_choices == null) BuildChoices();

        EditorGUILayout.HelpBox(
            "Painter の書き出し名「メッシュ_マテリアル名_○○」をマテリアル名で探して入れます。\n" +
            "Base / Normal / Metallic / Roughness / AO / Height / Opacity / Emission / Thickness / MaskMap に対応。\n" +
            "金属度・粗さ・AO は MaskMap に、Opacity はベース色のアルファにまとめます。",
            MessageType.Info);

        _model = (GameObject)EditorGUILayout.ObjectField(
            new GUIContent("モデル", "シーンのキャラ・FBX・プレハブ。子の Renderer のマテリアルが対象"),
            _model, typeof(GameObject), true);
        _texFolder = (DefaultAsset)EditorGUILayout.ObjectField(
            new GUIContent("テクスチャのフォルダ", "Painter から書き出したテクスチャを入れたフォルダ（中のフォルダも探す）。空ならモデルの近くから探す"),
            _texFolder, typeof(DefaultAsset), false);

        // モデルを入れたらテクスチャのフォルダを推測、そろったら自動で探す
        if (_model != _lastModel || _texFolder != _lastFolder)
        {
            bool modelChanged = _model != _lastModel;
            _lastModel = _model;
            if (_model != null && (_texFolder == null || modelChanged && _texFolder == _lastFolder))
            {
                DefaultAsset guess = GuessTexFolder(_model);
                if (guess != null && guess != _texFolder) { _texFolder = guess; _log.Clear(); _log.Add($"テクスチャのフォルダを自動で選びました：{AssetDatabase.GetAssetPath(guess)}"); }
            }
            _lastFolder = _texFolder;
            if (_autoScan && _model != null && _texFolder != null) Scan(keepLog: true);
        }

        EditorGUILayout.BeginHorizontal();
        GUI.enabled = _texFolder != null && _model != null;
        if (GUILayout.Button("探す", GUILayout.Height(24))) Scan();
        GUI.enabled = _texFolder != null;
        if (GUILayout.Button(new GUIContent("選択中のマテリアルで探す", "Project で選んだマテリアルを対象にする"), GUILayout.Height(24)))
            ScanSelection();
        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("設定", EditorStyles.boldLabel);
        _shaderIndex = EditorGUILayout.Popup(new GUIContent("シェーダー", "プロジェクトに入っているシェーダーだけが出ます"),
            _shaderIndex, _choices.Select(c => new GUIContent(c.label)).ToArray());
        Kind kind = SelectedKind;
        s_bigMode = SelectedShaderName == MonsterShader;

        _maskToOne = EditorGUILayout.ToggleLeft(
            new GUIContent("マスクを入れたら Metallic と Smoothness を 1 にする",
                "シェーダーは「スライダー × マスク」なので、1 にしないと金属・ツヤが弱くなる"), _maskToOne);
        if (kind == Kind.NWToon && SelectedShaderName != EnvShader)
        {
            _skinFromMask = EditorGUILayout.ToggleLeft(
                new GUIContent("マスクを入れたら Skin Amount を 0 にする（肌はマスク B で決める）",
                    "金属度・粗さから作ったマスク（B=0）のときは触らない"), _skinFromMask);
            _skinByName = EditorGUILayout.ToggleLeft(
                new GUIContent("名前に Skin / Face / Body が入るマテリアルは肌にする（Skin Amount 1）"), _skinByName);
        }

        _showOptions = EditorGUILayout.Foldout(_showOptions, "そのほかの設定", true);
        if (_showOptions)
        {
            EditorGUI.indentLevel++;
            _autoScan = EditorGUILayout.ToggleLeft(new GUIContent("モデルとフォルダがそろったら自動で探す"), _autoScan);
            _fixImport = EditorGUILayout.ToggleLeft(
                new GUIContent("テクスチャのインポート設定を直す", "Normal = Normal map、数値の画像（金属度・粗さ・AO・Height・Opacity・Mask・Thickness）= sRGB OFF"), _fixImport);
            _extractFolder = (DefaultAsset)EditorGUILayout.ObjectField(
                new GUIContent("マテリアルの取り出し先", "FBX の中のマテリアルを .mat として置くフォルダ。空ならテクスチャのフォルダ"),
                _extractFolder, typeof(DefaultAsset), false);
            AutoImport = EditorGUILayout.ToggleLeft(
                new GUIContent("自動でインポート設定（初めて入れたテクスチャを名前の末尾で設定）",
                    "_Normal・_Roughness などの名前のテクスチャを、プロジェクトに入れたときに自動で設定する"), AutoImport);
            BigFolderKeyword = EditorGUILayout.TextField(
                new GUIContent("4096 で読み込むフォルダ名", "この文字がパスに入るテクスチャは最大サイズを 4096 にする（大きいモンスターなど）。空なら使わない"),
                BigFolderKeyword);
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space(6);
        DrawRows();

        EditorGUILayout.Space(4);
        GUI.enabled = _rows.Any(r => r.on);
        if (GUILayout.Button("割り当てる", GUILayout.Height(30))) Apply();
        GUI.enabled = true;

        if (_log.Count > 0)
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.HelpBox(string.Join("\n", _log), MessageType.None);
        }
    }

    void DrawRows()
    {
        if (_rows.Count == 0)
        {
            EditorGUILayout.LabelField("（「探す」を押すとマテリアルが並びます）", EditorStyles.miniLabel);
            return;
        }

        EditorGUILayout.LabelField($"マテリアル {_rows.Count} 個", EditorStyles.boldLabel);
        _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.MinHeight(160));
        foreach (Row r in _rows)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            r.on = EditorGUILayout.Toggle(r.on, GUILayout.Width(16));
            GUI.enabled = false;
            EditorGUILayout.ObjectField(r.mat, typeof(Material), false);
            GUI.enabled = true;
            int found = r.tex.Count(t => t != null);
            string note = !r.inModel ? "" : r.reuse != null ? "  FBX内 → 既存の .mat" : "  FBX内 → 取り出す";
            EditorGUILayout.LabelField($"{found} 枚{note}", GUILayout.Width(150));
            EditorGUILayout.EndHorizontal();

            if (r.on)
            {
                EditorGUI.indentLevel++;
                for (int s = 0; s < SlotCount; s++)
                {
                    if (!SlotUsed((Slot)s) && r.tex[s] == null) continue;
                    r.tex[s] = (Texture2D)EditorGUILayout.ObjectField(SlotLabels[s], r.tex[s], typeof(Texture2D), false);
                }
                EditorGUI.indentLevel--;
            }
            EditorGUILayout.EndVertical();
        }
        EditorGUILayout.EndScrollView();
    }

    // 空でも欄を出す種類（見つかった物はいつも出す）
    bool SlotUsed(Slot s)
    {
        switch (s)
        {
            case Slot.BaseMap: case Slot.Normal: case Slot.Mask: return true;
            case Slot.Metal: case Slot.Rough: case Slot.AO: return SelectedShaderName != EnvShader;
            case Slot.Emission: return SelectedShaderName != CharShader;
            default: return false;   // Thickness・Height・Opacity は見つかったときだけ
        }
    }

    // =====================================================================
    // 探す
    // =====================================================================
    void Scan(bool keepLog = false)
    {
        var mats = new List<Material>();
        foreach (Renderer rd in _model.GetComponentsInChildren<Renderer>(true))
            foreach (Material m in rd.sharedMaterials)
                if (m != null && !mats.Contains(m)) mats.Add(m);
        BuildRows(mats, keepLog);
    }

    void ScanSelection()
    {
        BuildRows(Selection.GetFiltered<Material>(SelectionMode.Assets).Distinct().ToList(), false);
    }

    // フォルダ内のテクスチャを「テクスチャセット名」（末尾を除いた名前・小文字）ごとにまとめる
    static Dictionary<string, Texture2D[]> CollectSets(string folder)
    {
        var sets = new Dictionary<string, Texture2D[]>();
        var ranks = new Dictionary<string, int[]>();
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!TrySplit(Path.GetFileNameWithoutExtension(path), out string prefix, out Slot slot, out int rank)) continue;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null) continue;
            if (!sets.TryGetValue(prefix, out Texture2D[] arr))
            {
                sets[prefix] = arr = new Texture2D[SlotCount];
                ranks[prefix] = Enumerable.Repeat(int.MaxValue, SlotCount).ToArray();
            }
            int[] rk = ranks[prefix];
            if (arr[(int)slot] == null || rank < rk[(int)slot]) { arr[(int)slot] = tex; rk[(int)slot] = rank; }
        }
        return sets;
    }

    void BuildRows(List<Material> mats, bool keepLog)
    {
        _rows.Clear();
        if (!keepLog) _log.Clear();
        if (mats.Count == 0) { _log.Add("マテリアルが見つかりません。"); return; }

        var sets = CollectSets(AssetDatabase.GetAssetPath(_texFolder));
        var used = new HashSet<Texture2D[]>();
        string extractDir = ExtractDir();

        foreach (Material m in mats)
        {
            var row = new Row { mat = m, inModel = IsInModel(m) };
            if (row.inModel) row.reuse = FindExtracted(extractDir, m.name);
            Texture2D[] best = FindSet(sets, m.name);
            // マテリアル1つ・セット1つなら名前が違っても対応づける
            if (best == null && mats.Count == 1 && sets.Count == 1) best = sets.Values.First();
            if (best != null) { for (int s = 0; s < SlotCount; s++) row.tex[s] = best[s]; used.Add(best); }
            row.on = best != null;
            _rows.Add(row);
        }

        int hit = _rows.Count(r => r.on);
        _log.Add($"テクスチャセット {sets.Count} 個／マテリアル {mats.Count} 個中 {hit} 個が見つかりました。");
        foreach (Row r in _rows.Where(r => !r.on))
            _log.Add($"・{r.mat.name}：テクスチャが見つからない（Painter の Texture Set 名とマテリアル名を同じにする／手で入れる）");
        foreach (var kv in sets.Where(kv => !used.Contains(kv.Value)))
            _log.Add($"・テクスチャ「{kv.Key}」：同じ名前のマテリアルがモデルに無いので使いません");
    }

    // 名前の末尾から種類を判定（例：04_Body_MaskMap → prefix "04_body", Mask）
    static bool TrySplit(string name, out string prefix, out Slot slot) => TrySplit(name, out prefix, out slot, out _);

    static bool TrySplit(string name, out string prefix, out Slot slot, out int rank)
    {
        string lower = name.ToLowerInvariant();
        string bestSuffix = null;
        slot = Slot.BaseMap;
        rank = 0;
        for (int s = 0; s < SlotCount; s++)
            for (int k = 0; k < SlotSuffixes[s].Length; k++)
            {
                string key = "_" + SlotSuffixes[s][k].ToLowerInvariant();
                if (lower.EndsWith(key) && (bestSuffix == null || key.Length > bestSuffix.Length))
                {
                    bestSuffix = key;
                    slot = (Slot)s;
                    rank = k;
                }
            }
        prefix = bestSuffix == null ? null : lower.Substring(0, lower.Length - bestSuffix.Length);
        return bestSuffix != null && prefix.Length > 0;
    }

    // マテリアル名と同じ、または「○○_マテリアル名」のセットを探す（一番近いもの）
    static Texture2D[] FindSet(Dictionary<string, Texture2D[]> sets, string matName)
    {
        string key = Normalize(matName);
        if (sets.TryGetValue(key, out Texture2D[] exact)) return exact;

        Texture2D[] best = null;
        int bestLen = int.MaxValue;
        foreach (var kv in sets)
        {
            string p = Normalize(kv.Key);
            bool hit = p == key || p.EndsWith("_" + key) || key.EndsWith("_" + p);
            if (hit && p.Length < bestLen) { best = kv.Value; bestLen = p.Length; }
        }
        return best;
    }

    // 「○○ 1」「○○ 4」（同じ名前の .mat を何度も取り出したときに Unity が付ける番号）も同じ名前として扱う
    static string Normalize(string s)
    {
        s = s.Replace(" (Instance)", "").Trim();
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+\d+$", "");
        return s.Replace(' ', '_').Replace('.', '_').Replace(':', '_').ToLowerInvariant();
    }

    static bool IsInModel(Material m)
    {
        string path = AssetDatabase.GetAssetPath(m);
        return !string.IsNullOrEmpty(path) && !path.EndsWith(".mat", System.StringComparison.OrdinalIgnoreCase);
    }

    string ExtractDir() => AssetDatabase.GetAssetPath(_extractFolder != null ? _extractFolder : _texFolder);

    // 取り出し先にある同じ名前の .mat（前に取り出した物）
    static Material FindExtracted(string dir, string matName)
    {
        if (string.IsNullOrEmpty(dir)) return null;
        return AssetDatabase.LoadAssetAtPath<Material>($"{dir}/{SafeName(matName)}.mat");
    }

    // モデルの近く（同じフォルダ→中のフォルダ→1つ上のフォルダの中）で、マテリアル名のテクスチャが一番多いフォルダ
    static DefaultAsset GuessTexFolder(GameObject model)
    {
        string modelPath = AssetDatabase.GetAssetPath(model);
        if (string.IsNullOrEmpty(modelPath))
        {
            Object src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(model);
            if (src != null) modelPath = AssetDatabase.GetAssetPath(src);
        }
        if (string.IsNullOrEmpty(modelPath)) return null;

        var names = new HashSet<string>();
        foreach (Renderer rd in model.GetComponentsInChildren<Renderer>(true))
            foreach (Material m in rd.sharedMaterials)
                if (m != null) names.Add(Normalize(m.name));
        if (names.Count == 0) return null;

        string dir = Path.GetDirectoryName(modelPath).Replace('\\', '/');
        string parent = Path.GetDirectoryName(dir)?.Replace('\\', '/');
        var counts = new Dictionary<string, int>();
        foreach (string root in new[] { dir, parent })
        {
            if (string.IsNullOrEmpty(root) || !AssetDatabase.IsValidFolder(root)) continue;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { root }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (!TrySplit(Path.GetFileNameWithoutExtension(p), out string prefix, out _)) continue;
                string n = Normalize(prefix);
                if (!names.Any(k => n == k || n.EndsWith("_" + k) || k.EndsWith("_" + n))) continue;
                string folder = Path.GetDirectoryName(p).Replace('\\', '/');
                counts[folder] = counts.TryGetValue(folder, out int c) ? c + 1 : 1;
            }
            if (counts.Count > 0) break;   // 近い所で見つかったらそれ
        }
        if (counts.Count == 0) return null;
        string bestFolder = counts.OrderByDescending(kv => kv.Value).First().Key;
        return AssetDatabase.LoadAssetAtPath<DefaultAsset>(bestFolder);
    }

    // =====================================================================
    // 割り当てる
    // =====================================================================
    void Apply()
    {
        _log.Clear();
        string shaderName = SelectedShaderName;
        Shader shader = null;
        if (shaderName != null)
        {
            shader = FindShader(shaderName);
            if (shader == null)
            {
                _log.Add($"シェーダー {shaderName} がプロジェクトにありません。何も変更していません。");
                _log.Add("・シェーダーを変えずにテクスチャだけ入れるなら、シェーダーを「変えない」にしてください。");
                return;
            }
        }

        // 1) インポート設定
        if (_fixImport)
        {
            int fixedCount = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (Row r in _rows.Where(r => r.on))
                    for (int s = 0; s < SlotCount; s++)
                        if (r.tex[s] != null && FixImporter(AssetDatabase.GetAssetPath(r.tex[s]), (Slot)s))
                            fixedCount++;
            }
            finally { AssetDatabase.StopAssetEditing(); }
            if (fixedCount > 0) _log.Add($"インポート設定を {fixedCount} 枚直しました。");
        }

        // 1b) 金属度・粗さ・AO が別々の画像なら、まとめて Mask Map を作る（数値の画像なので sRGB OFF にしてから読む）
        //     前に作った Mask Map が元の画像より小さい／古いときは作り直す
        var packed = new HashSet<Row>();
        foreach (Row r in _rows.Where(r => r.on && (r.tex[(int)Slot.Mask] == null || IsStalePackedMask(r))))
        {
            if (r.tex[(int)Slot.Metal] == null && r.tex[(int)Slot.Rough] == null && r.tex[(int)Slot.AO] == null) continue;
            foreach (Slot s in new[] { Slot.Metal, Slot.Rough, Slot.AO })
                if (r.tex[(int)s] != null) FixImporter(AssetDatabase.GetAssetPath(r.tex[(int)s]), s);
            Texture2D mask = PackMask(r.tex[(int)Slot.Metal], r.tex[(int)Slot.AO], r.tex[(int)Slot.Rough], out string maskPath);
            if (mask == null) { _log.Add($"・{r.mat.name}：Mask Map を作れませんでした"); continue; }
            r.tex[(int)Slot.Mask] = mask;
            packed.Add(r);
            _log.Add($"・{r.mat.name}：金属度・粗さ・AO から Mask Map を作りました → {maskPath}");
        }
        // 自分で作った Mask Map（B=0）は、作り直さなかったときも「作った物」として扱う
        foreach (Row r in _rows.Where(r => r.on && IsPackedMask(r))) packed.Add(r);

        // 1c) 不透明度 → ベース色のアルファにまとめる。値を見て「切り抜き」か「半透明」かを決める
        var alphaModes = new Dictionary<Row, AlphaMode>();
        foreach (Row r in _rows.Where(r => r.on && r.tex[(int)Slot.Opacity] != null))
        {
            FixImporter(AssetDatabase.GetAssetPath(r.tex[(int)Slot.Opacity]), Slot.Opacity);
            AlphaMode mode = AnalyzeOpacity(r.tex[(int)Slot.Opacity], out float minA, out float maxA);
            if (mode == AlphaMode.None) { _log.Add($"・{r.mat.name}：Opacity が全部 1（不透明）なので使いません"); continue; }
            Texture2D packedBase = PackBaseAlpha(r.tex[(int)Slot.BaseMap], r.tex[(int)Slot.Opacity], out string path);
            if (packedBase == null) { _log.Add($"・{r.mat.name}：ベース色と Opacity をまとめられませんでした"); continue; }
            r.tex[(int)Slot.BaseMap] = packedBase;
            alphaModes[r] = mode;
            string how = mode == AlphaMode.Clip ? "切り抜き" : $"半透明（{minA:0.00}〜{maxA:0.00}）";
            _log.Add($"・{r.mat.name}：ベース色に Opacity を入れました（{how}） → {path}");
        }

        // 1d) Height：平らなら入れない
        var heightSkip = new HashSet<Row>();
        foreach (Row r in _rows.Where(r => r.on && r.tex[(int)Slot.Height] != null))
        {
            FixImporter(AssetDatabase.GetAssetPath(r.tex[(int)Slot.Height]), Slot.Height);
            if (IsFlat(r.tex[(int)Slot.Height])) { heightSkip.Add(r); _log.Add($"・{r.mat.name}：Height が平ら（全面同じ値）なので入れません"); }
        }

        // 2) FBX の中のマテリアルを取り出す（同じ名前の .mat がもうあれば、それを FBX につなぎ直す）
        string extractDir = ExtractDir();
        var reimport = new HashSet<string>();
        foreach (Row r in _rows.Where(r => r.on && r.inModel))
        {
            string modelPath = AssetDatabase.GetAssetPath(r.mat);
            string srcName = r.mat.name;
            Material existing = r.reuse != null ? r.reuse : FindExtracted(extractDir, srcName);
            if (existing != null)
            {
                var mi = AssetImporter.GetAtPath(modelPath) as ModelImporter;
                if (mi != null)
                {
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), srcName), existing);
                    reimport.Add(modelPath);
                }
                r.mat = existing;
                r.inModel = false;
                _log.Add($"・{srcName}：前に取り出した .mat を FBX につなぎ直しました → {AssetDatabase.GetAssetPath(existing)}");
                continue;
            }
            string matPath = AssetDatabase.GenerateUniqueAssetPath($"{extractDir}/{SafeName(srcName)}.mat");
            string err = AssetDatabase.ExtractAsset(r.mat, matPath);
            if (!string.IsNullOrEmpty(err)) { _log.Add($"・{srcName}：取り出せませんでした（{err}）"); r.on = false; continue; }
            AssetDatabase.WriteImportSettingsIfDirty(modelPath);
            reimport.Add(modelPath);
            r.mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            r.inModel = false;
            _log.Add($"・{srcName}：FBX から取り出しました → {matPath}");
        }
        foreach (string p in reimport)
        {
            AssetDatabase.WriteImportSettingsIfDirty(p);
            AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
        }

        // 3) マテリアルに入れる
        var targets = _rows.Where(r => r.on && r.mat != null).ToList();
        Undo.RecordObjects(targets.Select(r => (Object)r.mat).ToArray(), "NW Painterテクスチャ割り当て");
        foreach (Row r in targets)
        {
            Material m = r.mat;
            // モンスター用のマテリアルを「NW キャラ」でうっかりキャラ用に戻さない
            bool keepMonster = shaderName == CharShader && m.shader != null && m.shader.name == MonsterShader;
            if (keepMonster) _log.Add($"・{m.name}：モンスター用シェーダーのままにしました（キャラ用に戻すときはマテリアルで直接変えてください）");
            if (shader != null && m.shader != shader && !keepMonster) m.shader = shader;

            Kind kind = KindOf(m.shader);
            var put = new List<string>();
            var notPut = new List<string>();

            void Put(Slot s, string prop)
            {
                Texture2D t = r.tex[(int)s];
                if (t == null) return;
                if (prop == null || !m.HasProperty(prop)) { notPut.Add(SlotLabels[(int)s]); return; }
                m.SetTexture(prop, t);
                if (!put.Contains(SlotLabels[(int)s])) put.Add(SlotLabels[(int)s]);
            }

            Put(Slot.BaseMap, BaseProp(kind));
            if (kind == Kind.URP && m.HasProperty("_MainTex") && r.tex[(int)Slot.BaseMap] != null) m.SetTexture("_MainTex", r.tex[(int)Slot.BaseMap]);   // 古い参照用
            Put(Slot.Normal, NormalProp(kind));
            if (kind == Kind.URP || kind == Kind.Standard)
            {
                // R 金属 / A 滑らかさ → Metallic マップ、G AO → Occlusion マップ（同じ画像を2か所に入れる）
                Put(Slot.Mask, "_MetallicGlossMap");
                if (r.tex[(int)Slot.AO] != null || !packed.Contains(r)) Put(Slot.Mask, "_OcclusionMap");
            }
            else Put(Slot.Mask, "_MaskMap");
            Put(Slot.Emission, EmissionProp(kind));
            if (!heightSkip.Contains(r)) Put(Slot.Height, HeightProp(kind));
            Put(Slot.Thickness, "_ThicknessMap");
            if (packed.Contains(r)) put.Add("（金属度・粗さ・AO → Mask）");
            if (alphaModes.ContainsKey(r)) put.Add("（Opacity → Base のアルファ）");

            bool hasMask = r.tex[(int)Slot.Mask] != null && !notPut.Contains(SlotLabels[(int)Slot.Mask]);
            switch (kind)
            {
                case Kind.URP:      SetupURP(m, hasMask); break;
                case Kind.Standard: SetupStandard(m, hasMask); break;
                case Kind.HDRP:     SetupHDRP(m, hasMask); break;
                case Kind.NWToon:   SetupToon(m, hasMask, packed.Contains(r)); break;
                default:
                    if (hasMask && _maskToOne) { SetFloat(m, "_Metallic", 1f); SetFloat(m, "_Smoothness", 1f); }
                    break;
            }

            // 発光：色が黒のままだと光らないので白に
            string emColor = kind == Kind.HDRP ? "_EmissiveColor" : "_EmissionColor";
            if (r.tex[(int)Slot.Emission] != null && m.HasProperty(emColor) && m.GetColor(emColor).maxColorComponent <= 0f)
                m.SetColor(emColor, Color.white);
            if (r.tex[(int)Slot.Emission] != null && kind != Kind.HDRP)
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;

            // 不透明度（Opacity が無いマテリアルは、前にこのツールで半透明にした物だけ不透明に戻す）
            if (alphaModes.TryGetValue(r, out AlphaMode am)) ApplyAlphaMode(m, kind, am);
            else ResetOpaque(m, kind);

            // テクスチャに合わせた機能の ON/OFF
            SetKeywords(m, kind);
            // シェーダー自身のインスペクターの整え直し（URP・HDRP はこれでキーワードと描画設定がそろう）
            if (!RunValidate(m) && kind == Kind.HDRP)
                _log.Add($"・{m.name}：HDRP の設定を整え直せませんでした。マテリアルを一度インスペクターで開いてください");

            EditorUtility.SetDirty(m);
            string line = $"・{m.name}：{(put.Count > 0 ? string.Join(" / ", put) : "テクスチャなし")}";
            if (notPut.Count > 0) line += $"　※このシェーダーに入れ先が無い：{string.Join(" / ", notPut.Distinct())}";
            _log.Add(line);
        }
        AssetDatabase.SaveAssets();
        _log.Insert(0, $"{targets.Count} 個のマテリアルに割り当てました。");
    }

    // ---------------------------------------------------------------------
    // シェーダーの種類ごとの下準備
    // ---------------------------------------------------------------------
    void SetupURP(Material m, bool hasMask)
    {
        SetColorIfWhiteMissing(m, "_BaseColor");
        if (hasMask)
        {
            SetFloat(m, "_WorkflowMode", 1f);               // Metallic
            SetFloat(m, "_SmoothnessTextureChannel", 0f);   // 滑らかさは Metallic マップの A
            if (_maskToOne) { SetFloat(m, "_Metallic", 1f); SetFloat(m, "_Smoothness", 1f); }
            SetFloat(m, "_OcclusionStrength", 1f);
        }
    }

    void SetupStandard(Material m, bool hasMask)
    {
        if (hasMask)
        {
            SetFloat(m, "_SmoothnessTextureChannel", 0f);
            if (_maskToOne) { SetFloat(m, "_GlossMapScale", 1f); SetFloat(m, "_Metallic", 1f); SetFloat(m, "_Glossiness", 1f); }
            SetFloat(m, "_OcclusionStrength", 1f);
        }
    }

    void SetupHDRP(Material m, bool hasMask)
    {
        if (hasMask && _maskToOne)
        {
            // HDRP の Mask Map は「リマップの範囲」で効くので 0〜1 そのまま出るように
            SetFloat(m, "_MetallicRemapMin", 0f);   SetFloat(m, "_MetallicRemapMax", 1f);
            SetFloat(m, "_SmoothnessRemapMin", 0f); SetFloat(m, "_SmoothnessRemapMax", 1f);
            SetFloat(m, "_AORemapMin", 0f);         SetFloat(m, "_AORemapMax", 1f);
        }
    }

    void SetupToon(Material m, bool hasMask, bool packedMask)
    {
        if (hasMask && _maskToOne) { SetFloat(m, "_Metallic", 1f); SetFloat(m, "_Smoothness", 1f); }
        bool charLike = m.shader.name == CharShader || m.shader.name == MonsterShader;
        // 作った Mask Map は B（肉・肌）が 0 なので、肌の割合はプリセットの値を残す
        if (hasMask && _skinFromMask && !packedMask && charLike) SetFloat(m, "_SkinAmount", 0f);
        // 名前が肌っぽいマテリアルは肌にする（作ったマスクでは B から肌がわからないため）
        if (_skinByName && charLike && (!hasMask || packedMask) && LooksLikeSkin(m.name)) SetFloat(m, "_SkinAmount", 1f);
    }

    static void SetColorIfWhiteMissing(Material m, string prop)
    {
        if (m.HasProperty(prop) && m.GetColor(prop).maxColorComponent <= 0f) m.SetColor(prop, Color.white);
    }

    static void SetKeywords(Material m, Kind k)
    {
        switch (k)
        {
            case Kind.URP:
                SetKeyword(m, "_NORMALMAP", HasTex(m, "_BumpMap"));
                SetKeyword(m, "_METALLICSPECGLOSSMAP", HasTex(m, "_MetallicGlossMap"));
                SetKeyword(m, "_OCCLUSIONMAP", HasTex(m, "_OcclusionMap"));
                SetKeyword(m, "_PARALLAXMAP", HasTex(m, "_ParallaxMap"));
                if (HasTex(m, "_EmissionMap")) m.EnableKeyword("_EMISSION");
                break;
            case Kind.Standard:
                SetKeyword(m, "_NORMALMAP", HasTex(m, "_BumpMap"));
                SetKeyword(m, "_METALLICGLOSSMAP", HasTex(m, "_MetallicGlossMap"));
                SetKeyword(m, "_PARALLAXMAP", HasTex(m, "_ParallaxMap"));
                if (HasTex(m, "_EmissionMap")) m.EnableKeyword("_EMISSION");
                break;
            case Kind.HDRP:
                SetKeyword(m, "_NORMALMAP", HasTex(m, "_NormalMap"));
                SetKeyword(m, "_MASKMAP", HasTex(m, "_MaskMap"));
                SetKeyword(m, "_EMISSIVE_COLOR_MAP", HasTex(m, "_EmissiveColorMap"));
                SetKeyword(m, "_HEIGHTMAP", HasTex(m, "_HeightMap"));
                SetKeyword(m, "_THICKNESSMAP", HasTex(m, "_ThicknessMap"));
                break;
            case Kind.NWToon:
                SetKeyword(m, "_NORMALMAP", HasTex(m, "_NormalMap"));
                SetKeyword(m, "_MASKMAP", HasTex(m, "_MaskMap"));
                if (m.HasProperty("_ThicknessMap")) SetKeyword(m, "_THICKNESSMAP", HasTex(m, "_ThicknessMap"));
                if (m.HasProperty("_EmissionMap"))  SetKeyword(m, "_EMISSION",     HasTex(m, "_EmissionMap"));
                if (m.HasProperty("_ParallaxMap"))  SetKeyword(m, "_PARALLAXMAP",  HasTex(m, "_ParallaxMap"));
                break;
        }
    }

    // シェーダーのインスペクター（ShaderGUI）の ValidateMaterial を呼ぶ。URP Lit・HDRP Lit・NW Toon はこれでキーワードがそろう
    static bool RunValidate(Material m)
    {
        MaterialEditor ed = null;
        try
        {
            ed = Editor.CreateEditor(m) as MaterialEditor;
            ShaderGUI gui = ed != null ? ed.customShaderGUI : null;
            if (gui == null) return false;
            gui.ValidateMaterial(m);
            return true;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"[NW_PainterTexImport] {m.name} の ValidateMaterial に失敗：{e.Message}");
            return false;
        }
        finally
        {
            if (ed != null) Object.DestroyImmediate(ed);
        }
    }

    static bool LooksLikeSkin(string name)
    {
        string n = name.ToLowerInvariant();
        return n.Contains("skin") || n.StartsWith("face") || n.Contains("_face") || n.StartsWith("body");
    }

    // 目の重なり順（下から）：影 → フィルター（真ん中 → 上）→ ハイライト。それ以外は 0
    static int LayerOffset(string name)
    {
        string n = name.ToLowerInvariant();
        if (n.Contains("highlight")) return 3;
        if (n.Contains("filter")) return n.Contains("top") ? 2 : 1;
        return 0;
    }

    // このツールで半透明にしたしるし。不透明に戻すときに、手で決めた設定を壊さないための判定に使う
    const string SurfaceTag = "NW_Surface";

    // ---------------------------------------------------------------------
    // 半透明・切り抜き
    // ---------------------------------------------------------------------
    void ApplyAlphaMode(Material m, Kind kind, AlphaMode mode)
    {
        bool canTransparent = kind == Kind.URP || kind == Kind.Standard || kind == Kind.HDRP || m.HasProperty("_NW_Transparent");
        if (mode == AlphaMode.Transparent && !canTransparent)
        {
            mode = AlphaMode.Clip;
            _log.Add($"・{m.name}：このシェーダーは半透明にできないので切り抜きにしました");
        }
        int queue = mode == AlphaMode.Transparent ? (int)RenderQueue.Transparent + LayerOffset(m.name) : (int)RenderQueue.AlphaTest;

        switch (kind)
        {
            case Kind.URP:
                SetFloat(m, "_Surface", mode == AlphaMode.Transparent ? 1f : 0f);
                SetFloat(m, "_Blend", 0f);   // Alpha
                SetFloat(m, "_AlphaClip", mode == AlphaMode.Clip ? 1f : 0f);
                SetFloat(m, "_Cutoff", 0.5f);
                SetFloat(m, "_SrcBlend", (float)(mode == AlphaMode.Transparent ? BlendMode.SrcAlpha : BlendMode.One));
                SetFloat(m, "_DstBlend", (float)(mode == AlphaMode.Transparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
                SetFloat(m, "_SrcBlendAlpha", (float)BlendMode.One);
                SetFloat(m, "_DstBlendAlpha", (float)(mode == AlphaMode.Transparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
                SetFloat(m, "_ZWrite", mode == AlphaMode.Transparent ? 0f : 1f);
                SetKeyword(m, "_SURFACE_TYPE_TRANSPARENT", mode == AlphaMode.Transparent);
                SetKeyword(m, "_ALPHATEST_ON", mode == AlphaMode.Clip);
                m.SetOverrideTag("RenderType", mode == AlphaMode.Transparent ? "Transparent" : "TransparentCutout");
                m.SetShaderPassEnabled("ShadowCaster", mode != AlphaMode.Transparent);
                SetFloat(m, "_QueueOffset", mode == AlphaMode.Transparent ? LayerOffset(m.name) : 0f);   // URP は描画順をこれで決め直す
                break;

            case Kind.Standard:
                SetFloat(m, "_Mode", mode == AlphaMode.Transparent ? 2f : 1f);   // 2 = Fade, 1 = Cutout
                SetFloat(m, "_Cutoff", 0.5f);
                SetFloat(m, "_SrcBlend", (float)(mode == AlphaMode.Transparent ? BlendMode.SrcAlpha : BlendMode.One));
                SetFloat(m, "_DstBlend", (float)(mode == AlphaMode.Transparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
                SetFloat(m, "_ZWrite", mode == AlphaMode.Transparent ? 0f : 1f);
                SetKeyword(m, "_ALPHABLEND_ON", mode == AlphaMode.Transparent);
                SetKeyword(m, "_ALPHATEST_ON", mode == AlphaMode.Clip);
                m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                m.SetOverrideTag("RenderType", mode == AlphaMode.Transparent ? "Transparent" : "TransparentCutout");
                break;

            case Kind.HDRP:
                SetFloat(m, "_SurfaceType", mode == AlphaMode.Transparent ? 1f : 0f);
                SetFloat(m, "_BlendMode", 0f);   // Alpha
                SetFloat(m, "_AlphaCutoffEnable", mode == AlphaMode.Clip ? 1f : 0f);
                SetFloat(m, "_AlphaCutoff", 0.5f);
                SetFloat(m, "_TransparentSortPriority", mode == AlphaMode.Transparent ? LayerOffset(m.name) : 0f);   // HDRP の重なり順
                break;

            default: // NW Toon など
                if (mode == AlphaMode.Transparent)
                {
                    SetFloat(m, "_AlphaClip", 0f);
                    m.DisableKeyword("_ALPHATEST_ON");
                    SetFloat(m, "_NW_Transparent", 1f);
                    SetFloat(m, "_NW_SrcBlend", (float)BlendMode.SrcAlpha);
                    SetFloat(m, "_NW_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    SetFloat(m, "_NW_ZWrite", 0f);
                    SetFloat(m, "_OutlineEnable", 0f);
                    SetFloat(m, "_CastShadows", 0f);
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.SetShaderPassEnabled("SRPDefaultUnlit", false);
                    m.SetShaderPassEnabled("ShadowCaster", false);
                    m.SetShaderPassEnabled("DepthOnly", false);
                    m.SetShaderPassEnabled("DepthNormals", false);
                }
                else
                {
                    if (m.HasProperty("_NW_Transparent") && m.GetFloat("_NW_Transparent") > 0.5f)
                    {
                        SetFloat(m, "_NW_Transparent", 0f);
                        SetFloat(m, "_NW_SrcBlend", (float)BlendMode.One);
                        SetFloat(m, "_NW_DstBlend", (float)BlendMode.Zero);
                        SetFloat(m, "_NW_ZWrite", 1f);
                        m.SetShaderPassEnabled("DepthOnly", true);
                        m.SetShaderPassEnabled("DepthNormals", true);
                    }
                    SetFloat(m, "_AlphaClip", 1f);
                    m.EnableKeyword("_ALPHATEST_ON");
                    m.SetOverrideTag("RenderType", "TransparentCutout");
                }
                break;
        }

        // まだその順番より前なら、描画順を合わせる（手でもっと後ろにしてあればそのまま）
        if (mode == AlphaMode.Transparent)
        {
            m.SetOverrideTag(SurfaceTag, "Transparent");
            if (m.renderQueue < (int)RenderQueue.Transparent) m.renderQueue = queue;
        }
        else
        {
            if (m.GetTag(SurfaceTag, false, "") == "Transparent") { m.SetOverrideTag(SurfaceTag, ""); m.renderQueue = -1; }
            if (m.renderQueue < (int)RenderQueue.AlphaTest) m.renderQueue = queue;
        }
    }

    // 前にこのツールで半透明にしたマテリアルを不透明に戻す（手で半透明にした物は触らない）
    static void ResetOpaque(Material m, Kind kind)
    {
        // NW Toon の半透明は Lit の値と混ざらない専用のプロパティなので、いつも不透明にそろえる
        if (m.HasProperty("_NW_Transparent"))
        {
            SetFloat(m, "_NW_Transparent", 0f);
            SetFloat(m, "_NW_SrcBlend", (float)BlendMode.One);
            SetFloat(m, "_NW_DstBlend", (float)BlendMode.Zero);
            SetFloat(m, "_NW_ZWrite", 1f);
            m.SetShaderPassEnabled("DepthOnly", true);
            m.SetShaderPassEnabled("DepthNormals", true);
        }
        if (m.GetTag(SurfaceTag, false, "") != "Transparent") return;

        m.SetOverrideTag(SurfaceTag, "");
        switch (kind)
        {
            case Kind.URP:
                SetFloat(m, "_Surface", 0f);
                SetFloat(m, "_SrcBlend", (float)BlendMode.One);
                SetFloat(m, "_DstBlend", (float)BlendMode.Zero);
                SetFloat(m, "_SrcBlendAlpha", (float)BlendMode.One);
                SetFloat(m, "_DstBlendAlpha", (float)BlendMode.Zero);
                SetFloat(m, "_ZWrite", 1f);
                m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetShaderPassEnabled("ShadowCaster", true);
                break;
            case Kind.Standard:
                SetFloat(m, "_Mode", 0f);
                SetFloat(m, "_SrcBlend", (float)BlendMode.One);
                SetFloat(m, "_DstBlend", (float)BlendMode.Zero);
                SetFloat(m, "_ZWrite", 1f);
                m.DisableKeyword("_ALPHABLEND_ON");
                break;
            case Kind.HDRP:
                SetFloat(m, "_SurfaceType", 0f);
                break;
            default:
                if (m.HasProperty("_OutlineEnable")) { m.SetFloat("_OutlineEnable", 1f); m.SetShaderPassEnabled("SRPDefaultUnlit", true); }
                if (m.HasProperty("_CastShadows"))   { m.SetFloat("_CastShadows", 1f);   m.SetShaderPassEnabled("ShadowCaster", true); }
                break;
        }
        if (m.GetTag("RenderType", false, "") == "Transparent") m.SetOverrideTag("RenderType", "Opaque");
        if (m.renderQueue >= (int)RenderQueue.Transparent) m.renderQueue = -1;
    }

    // Shader.Find で見つからないとき（まだ一度も使われていない等）はプロジェクト内のシェーダーを名前で探す
    static Shader FindShader(string name)
    {
        Shader sh = Shader.Find(name);
        if (sh != null) return sh;
        foreach (string guid in AssetDatabase.FindAssets("t:Shader"))
        {
            sh = AssetDatabase.LoadAssetAtPath<Shader>(AssetDatabase.GUIDToAssetPath(guid));
            if (sh != null && sh.name == name) return sh;
        }
        return null;
    }

    // ---------------------------------------------------------------------
    // 金属度・AO・粗さ → Mask Map（R 金属 / G AO / B 0 / A 滑らかさ＝1−粗さ）。無い画像は 金属 0・AO 1・滑らかさ 0.5
    // ---------------------------------------------------------------------
    // 元画像の大きさ（インポートで縮められる前。上限 4096）
    static Vector2Int SourceSize(Texture2D t)
    {
        int w = t.width, h = t.height;
        var ti = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) as TextureImporter;
        if (ti != null)
        {
            try { ti.GetSourceTextureWidthAndHeight(out int sw, out int sh); if (sw > 0 && sh > 0) { w = sw; h = sh; } } catch { }
        }
        return new Vector2Int(Mathf.Min(w, 4096), Mathf.Min(h, 4096));
    }

    static System.DateTime FileTime(Texture2D t)
    {
        string p = AssetDatabase.GetAssetPath(t);
        return string.IsNullOrEmpty(p) || !File.Exists(p) ? System.DateTime.MinValue : File.GetLastWriteTimeUtc(p);
    }

    // 自分で作った Mask Map（名前が _MaskMap で、金属度・粗さ・AO の元画像がある）
    static bool IsPackedMask(Row r)
    {
        Texture2D mask = r.tex[(int)Slot.Mask];
        if (mask == null || !mask.name.EndsWith("_MaskMap")) return false;
        return r.tex[(int)Slot.Metal] != null || r.tex[(int)Slot.Rough] != null || r.tex[(int)Slot.AO] != null;
    }

    // 作った Mask Map が、元画像より小さい、または元画像のほうが新しい（Painter で書き出し直した）
    static bool IsStalePackedMask(Row r)
    {
        if (!IsPackedMask(r)) return false;
        Texture2D mask = r.tex[(int)Slot.Mask];
        int size = 0;
        System.DateTime newest = System.DateTime.MinValue;
        foreach (Slot s in new[] { Slot.Metal, Slot.Rough, Slot.AO })
        {
            Texture2D t = r.tex[(int)s];
            if (t == null) continue;
            Vector2Int v = SourceSize(t);
            size = Mathf.Max(size, Mathf.Max(v.x, v.y));
            System.DateTime ft = FileTime(t);
            if (ft > newest) newest = ft;
        }
        Vector2Int ms = SourceSize(mask);
        return (size > 0 && Mathf.Max(ms.x, ms.y) < size) || newest > FileTime(mask);
    }

    static Vector2Int MaxSize(params Texture2D[] texs)
    {
        int w = 0, h = 0;
        foreach (var t in texs)
            if (t != null) { Vector2Int v = SourceSize(t); w = Mathf.Max(w, v.x); h = Mathf.Max(h, v.y); }
        return new Vector2Int(w, h);
    }

    // 元の画像の名前から末尾（_Base_metalness など）を取った名前＋newSuffix のパス
    static string SiblingPath(Texture2D src, string newSuffix)
    {
        string srcPath = AssetDatabase.GetAssetPath(src);
        string baseName = Path.GetFileNameWithoutExtension(srcPath);
        if (TrySplit(baseName, out string prefix, out _)) baseName = baseName.Substring(0, prefix.Length);   // 小文字にしたのは比べるときだけ
        return $"{Path.GetDirectoryName(srcPath).Replace('\\', '/')}/{baseName}{newSuffix}.png";
    }

    static Texture2D PackMask(Texture2D metal, Texture2D ao, Texture2D rough, out string maskPath)
    {
        maskPath = null;
        Texture2D any = metal != null ? metal : rough != null ? rough : ao;
        if (any == null) return null;
        Vector2Int size = MaxSize(metal, ao, rough);
        int w = size.x, h = size.y;

        Color32[] pm = metal != null ? ReadLinear(metal, w, h) : null;
        Color32[] pa = ao != null ? ReadLinear(ao, w, h) : null;
        Color32[] pr = rough != null ? ReadLinear(rough, w, h) : null;
        var outPx = new Color32[w * h];
        for (int i = 0; i < outPx.Length; i++)
        {
            byte r = pm != null ? pm[i].r : (byte)0;
            byte g = pa != null ? pa[i].r : (byte)255;
            byte a = pr != null ? (byte)(255 - pr[i].r) : (byte)128;
            outPx[i] = new Color32(r, g, 0, a);
        }
        maskPath = SiblingPath(any, "_MaskMap");
        WritePng(outPx, w, h, maskPath);
        FixImporter(maskPath, Slot.Mask);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);
    }

    // ---------------------------------------------------------------------
    // ベース色＋不透明度 → ○○_BaseAlpha.png（RGB ベース色 / A 不透明度）
    //   ベース色が無いときは白。毎回作り直す（ベース色か Opacity を書き出し直しても追従する）
    // ---------------------------------------------------------------------
    static Texture2D PackBaseAlpha(Texture2D baseTex, Texture2D opacity, out string path)
    {
        path = null;
        if (opacity == null) return null;
        // 前に作った _BaseAlpha が入っていたら、元のベース色を探し直す
        if (baseTex != null && baseTex.name.EndsWith(BaseAlphaSuffix)) baseTex = null;
        Vector2Int size = MaxSize(baseTex, opacity);
        int w = size.x, h = size.y;

        Color32[] pb = baseTex != null ? ReadSRGB(baseTex, w, h) : null;
        Color32[] po = ReadLinear(opacity, w, h);
        var outPx = new Color32[w * h];
        for (int i = 0; i < outPx.Length; i++)
        {
            Color32 c = pb != null ? pb[i] : new Color32(255, 255, 255, 255);
            c.a = po[i].r;
            outPx[i] = c;
        }
        path = SiblingPath(opacity, BaseAlphaSuffix);
        WritePng(outPx, w, h, path);
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti != null)
        {
            ConfigureImporter(ti, Slot.BaseMap, s_bigMode || IsBigPath(path));
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = true;   // 透けた所のふちに黒がにじまないように
            ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // 不透明度の画像を見て使い方を決める（全部 1 → なし／0 と 1 だけ → 切り抜き／途中の値がある → 半透明）
    static AlphaMode AnalyzeOpacity(Texture2D opacity, out float minA, out float maxA)
    {
        Vector2Int s = SourceSize(opacity);
        int w = Mathf.Min(s.x, 512), h = Mathf.Min(s.y, 512);   // 判定だけなので縮めて読む
        Color32[] px = ReadLinear(opacity, w, h);
        int mid = 0;
        byte lo = 255, hi = 0;
        foreach (Color32 c in px)
        {
            if (c.r < lo) lo = c.r;
            if (c.r > hi) hi = c.r;
            if (c.r > 13 && c.r < 242) mid++;
        }
        minA = lo / 255f; maxA = hi / 255f;
        if (lo >= 250) return AlphaMode.None;
        return mid > px.Length * 0.02f ? AlphaMode.Transparent : AlphaMode.Clip;
    }

    // 全面ほぼ同じ値（Painter で何も描いていない Height など）
    static bool IsFlat(Texture2D t)
    {
        Vector2Int s = SourceSize(t);
        Color32[] px = ReadLinear(t, Mathf.Min(s.x, 256), Mathf.Min(s.y, 256));
        byte lo = 255, hi = 0;
        foreach (Color32 c in px) { if (c.r < lo) lo = c.r; if (c.r > hi) hi = c.r; }
        return hi - lo <= 1;
    }

    static void WritePng(Color32[] px, int w, int h, string path)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
        tex.SetPixels32(px);
        tex.Apply(false);
        byte[] png = tex.EncodeToPNG();
        Object.DestroyImmediate(tex);
        File.WriteAllBytes(path, png);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
    }

    // テクスチャを数値のまま（リニアで）読む。大きさは w×h にそろえる
    static Color32[] ReadLinear(Texture2D src, int w, int h) => Read(src, w, h, RenderTextureReadWrite.Linear);

    // 色の画像（sRGB）を、画像に書かれている色のまま読む
    static Color32[] ReadSRGB(Texture2D src, int w, int h) => Read(src, w, h, RenderTextureReadWrite.sRGB);

    static Color32[] Read(Texture2D src, int w, int h, RenderTextureReadWrite rw)
    {
        var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, rw);
        var prev = RenderTexture.active;
        Graphics.Blit(src, rt);
        RenderTexture.active = rt;
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false, rw == RenderTextureReadWrite.Linear);
        t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        t.Apply(false);
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        Color32[] px = t.GetPixels32();
        Object.DestroyImmediate(t);
        return px;
    }

    static string SafeName(string s)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s;
    }

    static bool HasTex(Material m, string name) => m.HasProperty(name) && m.GetTexture(name) != null;

    static void SetFloat(Material m, string name, float v) { if (m.HasProperty(name)) m.SetFloat(name, v); }

    static void SetKeyword(Material m, string keyword, bool on)
    {
        if (on) m.EnableKeyword(keyword);
        else    m.DisableKeyword(keyword);
    }

    // =====================================================================
    // インポート設定（ウィンドウと自動の両方で使う）
    // =====================================================================
    // 大きく描いたテクスチャ（モンスターなど）は 4096 で読み込む
    public const int BigTexSize = 4096;
    static bool s_bigMode;   // ウィンドウでシェーダーを NW/ToonMonster にしているとき

    // 設定（このパソコンの Unity に保存。プロジェクトごとではない）
    const string PrefBigKeyword = "NW_PainterTex.BigFolderKeyword";
    const string PrefAutoImport = "NW_PainterTex.AutoImport";
    public static string BigFolderKeyword
    {
        get => EditorPrefs.GetString(PrefBigKeyword, "monster");
        set => EditorPrefs.SetString(PrefBigKeyword, value ?? "");
    }
    public static bool AutoImport
    {
        get => EditorPrefs.GetBool(PrefAutoImport, true);
        set => EditorPrefs.SetBool(PrefAutoImport, value);
    }

    // パスに「4096 で読み込むフォルダ名」（初期 monster）が入っていれば大きいテクスチャ（大文字小文字は区別しない）
    public static bool IsBigPath(string path)
    {
        string key = BigFolderKeyword;
        return !string.IsNullOrEmpty(path) && !string.IsNullOrWhiteSpace(key)
            && path.Replace('\\', '/').ToLowerInvariant().Contains(key.Trim().ToLowerInvariant());
    }

    static bool FixImporter(string path, Slot slot)
    {
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null || !ConfigureImporter(ti, slot, s_bigMode || IsBigPath(path))) return false;
        ti.SaveAndReimport();
        return true;
    }

    // 変更があったら true
    public static bool ConfigureImporter(TextureImporter ti, Slot slot, bool monster = false)
    {
        bool changed = false;
        switch (slot)
        {
            case Slot.Normal:
                if (ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; changed = true; }
                // ノーマルは圧縮で凹凸が潰れやすいので高品質で
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; changed = true; }
                break;

            case Slot.Mask:
            case Slot.Thickness:
            case Slot.Metal:
            case Slot.Rough:
            case Slot.AO:
            case Slot.Height:
            case Slot.Opacity:
                if (ti.textureType != TextureImporterType.Default) { ti.textureType = TextureImporterType.Default; changed = true; }
                if (ti.sRGBTexture) { ti.sRGBTexture = false; changed = true; }
                if (ti.alphaIsTransparency) { ti.alphaIsTransparency = false; changed = true; }
                break;

            case Slot.BaseMap:
            case Slot.Emission:
                if (ti.textureType != TextureImporterType.Default) { ti.textureType = TextureImporterType.Default; changed = true; }
                if (!ti.sRGBTexture) { ti.sRGBTexture = true; changed = true; }
                break;
        }

        // 元画像の大きさまで使う（初期の 2048 だと 4K で描いた鱗などの細かい凹凸が半分に潰れる）。上限 4096
        if (slot != Slot.Thickness || monster)
        {
            int w = 0, h = 0;
            try { ti.GetSourceTextureWidthAndHeight(out w, out h); } catch { }
            int want = Mathf.Min(4096, Mathf.NextPowerOfTwo(Mathf.Max(w, h)));
            if (monster) want = BigTexSize;
            if (want > ti.maxTextureSize) { ti.maxTextureSize = want; changed = true; }
        }
        // 斜めから見たときにぼやけないように
        if (ti.anisoLevel < 8) { ti.anisoLevel = 8; changed = true; }
        return changed;
    }

    public static bool TrySlotFromName(string fileName, out Slot slot) => TrySplit(fileName, out _, out slot);
}

// ---------------------------------------------------------------------
//  初めて入れたテクスチャのインポート設定を名前の末尾で自動設定
//  （_Base_color / _Normal / _Normal_OpenGL / _Metallic / _Roughness / _Height / _Opacity / _MaskMap など）
//  「4096 で読み込むフォルダ名」（初期 monster）がパスに入るテクスチャは、名前に関係なく 4096 で読み込む
//  ウィンドウの「そのほかの設定」で OFF にできる
//  （一度入れた物は触らないので、あとで手で変えた設定は保たれる）
// ---------------------------------------------------------------------
public class NW_PainterTexPostprocessor : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetImporter.importSettingsMissing || !NW_PainterTexImport.AutoImport) return;
        var ti = (TextureImporter)assetImporter;
        bool monster = NW_PainterTexImport.IsBigPath(assetPath);
        if (NW_PainterTexImport.TrySlotFromName(Path.GetFileNameWithoutExtension(assetPath), out NW_PainterTexImport.Slot slot))
        {
            NW_PainterTexImport.ConfigureImporter(ti, slot, monster);
        }
        else if (monster)
        {
            ti.maxTextureSize = NW_PainterTexImport.BigTexSize;
            if (ti.anisoLevel < 8) ti.anisoLevel = 8;
        }
    }
}
