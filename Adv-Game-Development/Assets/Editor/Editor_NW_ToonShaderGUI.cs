// =====================================================================
//  Editor_NW_ToonShaderGUI.cs   ※必ず「Editor」という名前のフォルダに入れること（Assets/Editor/Shader 推奨）
//  NW/ToonChar（キャラ）・NW/ToonMonster（モンスター）・NW/ToonEnv（環境）のマテリアル用インスペクター。
//  ・日本語の項目名で、まとまりごとに折りたたみ表示
//  ・「リアル : アニメ」の比率を表示
//  ・用途別のプリセットボタン（肌・服・髪・金属／うろこ・甲殻・スライム・毛皮・霊体／岩・建物・金属・草）
//  ・テクスチャを入れたら対応機能を自動ON、外したら自動OFF
//  ・アルファ切り抜きの ON/OFF に合わせて描画順を自動設定、アウトラインと「影を落とす」の ON/OFF も処理
//  ・半透明（_NW_Transparent、NW/ToonChar のみ。目のフィルター・目の影・ハイライト用）：ブレンド・深度書き込み・描画順を自動設定（2026-11-15）
//  ・NW_ToonLook：Toon ⇔ リアル（MHW のような質感）の切り替え（2026-10-20）。
//    リアルにする前の値をマテリアルに覚えておき、Toon に戻すとその値に戻る。「シェーダー調整」ウィンドウからも使う
// =====================================================================
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// ---------------------------------------------------------------------
//  Toon ⇔ リアル（MHW のような質感）の切り替え
// ---------------------------------------------------------------------
public static class NW_ToonLook
{
    const string ModeTag   = "NW_Look";        // "Real" のときリアル
    const string BackupTag = "NW_ToonBackup";  // リアルにする前の値（prop=値;...）

    // リアルにしたときの値。マテリアルに無い項目は飛ばす
    struct V { public string prop; public float real; public V(string p, float r) { prop = p; real = r; } }

    static V[] RealValues(Material m)
    {
        string sh = m.shader != null ? m.shader.name : "";
        bool env = sh == "NW/ToonEnv";
        bool monster = sh == "NW/ToonMonster";
        var list = new List<V>
        {
            new V("_Realism", env ? 1f : 0.95f),
            new V("_OutlineEnable", 0f),
            new V("_RimStrength", env ? 0f : 0.1f),
            new V("_MicroVariation", 0.6f),
            new V("_SpecOcclusion", 1f),
            new V("_Cavity", 0.9f),
            new V("_RealSpecular", 1.2f),
            new V("_RealShadowDepth", 0.4f),
            new V("_RealContrast", 1.15f),
            new V("_RealSaturation", 0.88f),
            new V("_NormalScale", 1.2f),
            new V("_SkinIllust", 0f),
            new V("_FuzzStrength", monster ? 0f : 0.1f),
        };
        if (monster) { list.Add(new V("_Parallax", 0.03f)); list.Add(new V("_Fabric", 0f)); }   // モンスターは布の光沢を切る（白っぽく粉をふいたように見えるため）
        return list.ToArray();
    }

    public static bool IsReal(Material m) => m != null && m.GetTag(ModeTag, false, "") == "Real";

    public static void SetReal(Material m)
    {
        if (m == null) return;
        V[] vals = RealValues(m);
        if (!IsReal(m))
        {
            var sb = new System.Text.StringBuilder();
            foreach (V v in vals)
                if (m.HasProperty(v.prop))
                    sb.Append(v.prop).Append('=').Append(m.GetFloat(v.prop).ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(';');
            m.SetOverrideTag(BackupTag, sb.ToString());
        }
        foreach (V v in vals)
        {
            if (!m.HasProperty(v.prop)) continue;
            // ノーマルは弱めない（今の値の方が強ければそのまま）
            float f = v.prop == "_NormalScale" ? Mathf.Max(m.GetFloat(v.prop), v.real) : v.real;
            m.SetFloat(v.prop, f);
        }
        m.SetOverrideTag(ModeTag, "Real");
        AfterChange(m);
    }

    public static void SetToon(Material m)
    {
        if (m == null) return;
        string backup = m.GetTag(BackupTag, false, "");
        if (!string.IsNullOrEmpty(backup))
        {
            foreach (string pair in backup.Split(';'))
            {
                int eq = pair.IndexOf('=');
                if (eq <= 0) continue;
                string prop = pair.Substring(0, eq);
                if (m.HasProperty(prop) && float.TryParse(pair.Substring(eq + 1), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float f))
                    m.SetFloat(prop, f);
            }
        }
        else
        {
            // 覚えた値が無いときはシェーダーの初期値
            var def = new Material(m.shader);
            foreach (V v in RealValues(m))
                if (m.HasProperty(v.prop) && def.HasProperty(v.prop)) m.SetFloat(v.prop, def.GetFloat(v.prop));
            Object.DestroyImmediate(def);
        }
        m.SetOverrideTag(BackupTag, "");
        m.SetOverrideTag(ModeTag, "");
        AfterChange(m);
    }

    static void AfterChange(Material m)
    {
        if (m.HasProperty("_OutlineEnable"))
            m.SetShaderPassEnabled("SRPDefaultUnlit", m.GetFloat("_OutlineEnable") > 0.5f);
        EditorUtility.SetDirty(m);
    }
}

// ---------------------------------------------------------------------
//  共通部分
// ---------------------------------------------------------------------
public abstract class NW_ToonGUIBase : ShaderGUI
{
    protected struct Item
    {
        public string prop, label, tip;
        public Item(string prop, string label, string tip = "") { this.prop = prop; this.label = label; this.tip = tip; }
    }

    protected struct Section
    {
        public string title;
        public bool open;
        public Item[] items;
        public Section(string title, bool open, params Item[] items) { this.title = title; this.open = open; this.items = items; }
    }

    protected abstract Section[] Sections { get; }
    protected abstract string HelpText { get; }
    protected abstract void DrawPresets(MaterialEditor me);
    protected abstract void ApplyExtra(Material m);

    public override void OnGUI(MaterialEditor me, MaterialProperty[] props)
    {
        EditorGUI.BeginChangeCheck();

        DrawRealism(me, props);
        EditorGUILayout.Space(4);
        DrawPresets(me);
        EditorGUILayout.Space(6);

        foreach (Section sec in Sections)
        {
            string key = "NW_ToonGUI." + GetType().Name + "." + sec.title;
            bool open = SessionState.GetBool(key, sec.open);
            open = EditorGUILayout.BeginFoldoutHeaderGroup(open, sec.title);
            SessionState.SetBool(key, open);
            if (open)
            {
                EditorGUI.indentLevel++;
                foreach (Item it in sec.items)
                {
                    MaterialProperty p = FindProperty(it.prop, props, false);
                    if (p == null) continue;
                    me.ShaderProperty(p, new GUIContent(it.label, it.tip));
                }
                EditorGUI.indentLevel--;
                EditorGUILayout.Space(2);
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        string advKey = "NW_ToonGUI." + GetType().Name + ".adv";
        bool adv = SessionState.GetBool(advKey, false);
        adv = EditorGUILayout.BeginFoldoutHeaderGroup(adv, "詳細（描画順・インスタンシング）");
        SessionState.SetBool(advKey, adv);
        if (adv)
        {
            EditorGUI.indentLevel++;
            me.RenderQueueField();
            me.EnableInstancingField();
            me.DoubleSidedGIField();
            EditorGUI.indentLevel--;
        }
        EditorGUILayout.EndFoldoutHeaderGroup();

        if (EditorGUI.EndChangeCheck())
            foreach (Object t in me.targets) Apply((Material)t);

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox(HelpText, MessageType.Info);
    }

    void DrawRealism(MaterialEditor me, MaterialProperty[] props)
    {
        MaterialProperty r = FindProperty("_Realism", props, false);
        if (r == null) return;
        me.ShaderProperty(r, new GUIContent("リアル度", "0 = アニメ（はっきりした1段影）／1 = リアル（物理寄り）"));
        int real = Mathf.RoundToInt(r.floatValue * 10f);
        EditorGUILayout.LabelField(" ", $"リアル {real} : アニメ {10 - real}", EditorStyles.boldLabel);
    }

    public override void ValidateMaterial(Material material) => Apply(material);

    public override void AssignNewShaderToMaterial(Material material, Shader oldShader, Shader newShader)
    {
        base.AssignNewShaderToMaterial(material, oldShader, newShader);
        Apply(material);
    }

    void Apply(Material m)
    {
        SetKeyword(m, "_NORMALMAP", HasTex(m, "_NormalMap"));
        SetKeyword(m, "_DETAIL_NORMAL", HasTex(m, "_DetailNormalMap"));
        SetKeyword(m, "_MASKMAP",   HasTex(m, "_MaskMap"));
        SetKeyword(m, "_PARALLAXMAP", HasTex(m, "_ParallaxMap"));

        bool clip = m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > 0.5f;
        SetKeyword(m, "_ALPHATEST_ON", clip);
        m.SetOverrideTag("RenderType", clip ? "TransparentCutout" : "Opaque");
        if (clip && m.renderQueue < (int)RenderQueue.AlphaTest) m.renderQueue = (int)RenderQueue.AlphaTest;
        if (!clip && m.renderQueue == (int)RenderQueue.AlphaTest) m.renderQueue = -1;

        if (m.HasProperty("_CastShadows"))
            m.SetShaderPassEnabled("ShadowCaster", m.GetFloat("_CastShadows") > 0.5f);

        ApplyExtra(m);
        ApplySurface(m);
    }

    // ※プロパティ名は URP Lit の _Surface / _SrcBlend / _DstBlend と重ならない名前にしてある
    //   （Lit から切り替えたマテリアルに残っている値で、全部が半透明になってしまうため）
    // 半透明（_NW_Transparent = 1）：アルファで混ぜる・深度を書かない・半透明の順番で描く・アウトラインと落ち影は出さない
    // 不透明（_NW_Transparent = 0）：今までと同じ（One Zero / ZWrite On）。_NW_Transparent の無いシェーダーは何もしない
    public static void ApplySurface(Material m)
    {
        if (!m.HasProperty("_NW_Transparent")) return;
        bool trans = m.GetFloat("_NW_Transparent") > 0.5f;
        if (m.HasProperty("_NW_SrcBlend"))   m.SetFloat("_NW_SrcBlend",   (float)(trans ? BlendMode.SrcAlpha : BlendMode.One));
        if (m.HasProperty("_NW_DstBlend"))   m.SetFloat("_NW_DstBlend",   (float)(trans ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
        if (m.HasProperty("_NW_ZWrite")) m.SetFloat("_NW_ZWrite", trans ? 0f : 1f);
        if (trans)
        {
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetOverrideTag("NW_Surface", "Transparent");
            if (m.renderQueue < (int)RenderQueue.Transparent) m.renderQueue = (int)RenderQueue.Transparent;
            m.SetShaderPassEnabled("SRPDefaultUnlit", false);   // アウトライン
            m.SetShaderPassEnabled("ShadowCaster", false);      // 半透明の影は四角く出るので落とさない
            m.SetShaderPassEnabled("DepthOnly", false);
            m.SetShaderPassEnabled("DepthNormals", false);
        }
        else
        {
            m.SetShaderPassEnabled("DepthOnly", true);
            m.SetShaderPassEnabled("DepthNormals", true);
            // 半透明から不透明に戻したときだけ描画順を戻す（手で描画順を変えた不透明マテリアルは触らない）
            if (m.GetTag("NW_Surface", false, "") == "Transparent")
            {
                m.SetOverrideTag("NW_Surface", "");
                if (m.GetTag("RenderType", false, "") == "Transparent") m.SetOverrideTag("RenderType", "Opaque");
                if (m.renderQueue >= (int)RenderQueue.Transparent) m.renderQueue = -1;
            }
        }
    }

    // ---- プリセット用の小道具 ----
    protected struct Preset
    {
        public string label;
        public System.Action<Material> act;
        public Preset(string label, System.Action<Material> act) { this.label = label; this.act = act; }
    }

    protected static void PresetButtons(MaterialEditor me, params Preset[] buttons)
    {
        EditorGUILayout.LabelField("プリセット", EditorStyles.miniBoldLabel);
        int perRow = 3;
        for (int i = 0; i < buttons.Length; i += perRow)
        {
            EditorGUILayout.BeginHorizontal();
            for (int j = i; j < Mathf.Min(i + perRow, buttons.Length); j++)
            {
                if (GUILayout.Button(buttons[j].label))
                {
                    Undo.RecordObjects(me.targets, "NW Toon Preset");
                    foreach (Object t in me.targets)
                    {
                        Material m = (Material)t;
                        buttons[j].act(m);
                        EditorUtility.SetDirty(m);
                    }
                    GUI.changed = true;
                }
            }
            EditorGUILayout.EndHorizontal();
        }
    }

    protected static void Set(Material m, string name, float v) { if (m.HasProperty(name)) m.SetFloat(name, v); }

    protected static bool HasTex(Material m, string name) => m.HasProperty(name) && m.GetTexture(name) != null;

    protected static void SetKeyword(Material m, string keyword, bool on)
    {
        if (on) m.EnableKeyword(keyword);
        else    m.DisableKeyword(keyword);
    }
}

// ---------------------------------------------------------------------
//  NW/ToonChar（キャラクター）
// ---------------------------------------------------------------------
public class NW_ToonCharGUI : NW_ToonGUIBase
{
    protected static readonly Section[] charSections =
    {
        new Section("基本", true,
            new Item("_BaseMap", "ベース色テクスチャ"),
            new Item("_BaseColor", "ベース色"),
            new Item("_AlphaClip", "アルファで切り抜く（髪の毛先など）"),
            new Item("_Cutoff", "切り抜きのしきい値"),
            new Item("_NW_Transparent", "半透明（目のフィルター・目の影・ハイライト）", "ベース色テクスチャのアルファで透ける。アウトラインと落ち影は出なくなる"),
            new Item("_Cull", "裏面の描画", "Back = 表だけ（通常）／Off = 両面（髪・薄い布）")),
        new Section("法線・マスク", false,
            new Item("_NormalMap", "ノーマルマップ"),
            new Item("_NormalScale", "ノーマルの強さ"),
            new Item("_DetailNormalMap", "ディテールノーマル（繰り返し）", "布目・石目など繰り返す細かい凹凸。Tiling で繰り返す回数を決める"),
            new Item("_DetailNormalScale", "ディテールノーマルの強さ"),
            new Item("_ParallaxMap", "高さマップ（Height）", "入れると自動ON。凹凸に奥行きが付いて見え、リアル調では低い所に細かい影が入る"),
            new Item("_Parallax", "高さの強さ", "0.01〜0.03 くらい。上げすぎると模様がずれて見える"),
            new Item("_MaskMap", "マスク（R金属 G AO B肌 A滑らかさ）"),
            new Item("_Metallic", "金属度", "マスク使用時は乗算"),
            new Item("_Smoothness", "滑らかさ", "マスク使用時は乗算"),
            new Item("_OcclusionStrength", "AO の強さ"),
            new Item("_SkinAmount", "肌の割合（マスクなしのとき）", "肌のマテリアルは 1 にする")),
        new Section("アニメ影", false,
            new Item("_ShadowThreshold", "影の位置"),
            new Item("_ShadowSoftness", "影の境界のぼかし"),
            new Item("_ShadowColor", "影の色"),
            new Item("_ShadowSaturation", "影の彩度"),
            new Item("_ReceiveShadow", "落ち影の濃さ"),
            new Item("_RampMap", "ランプテクスチャ（任意）"),
            new Item("_RampRow", "ランプの行（V）")),
        new Section("肌（柔らかさ）", true,
            new Item("_SkinScatterRadius", "光の回り込み（散乱）の幅", "大きいほど柔らかく、影側が赤く明るくなる"),
            new Item("_SkinScatterColor", "散乱の色（RGBごとの広がり）", "赤を大きく、緑青を小さく。赤ほど影へ回り込む"),
            new Item("_SkinCurvature", "曲率の影響", "鼻・耳・指など細い所ほど散乱を広くする"),
            new Item("_SkinNormalBlur", "陰影用の法線ぼかし", "ノーマルマップの凹凸を拡散では弱め、ツヤだけに残す"),
            new Item("_SkinShadowColor", "肌の影の色（アニメ側）"),
            new Item("_SSSColor", "影の境界の赤み"),
            new Item("_SSSWidth", "境界の赤みの幅"),
            new Item("_SSSStrength", "境界の赤みの強さ"),
            new Item("_SkinAOColor", "肌の AO の色", "くぼみを黒ではなく赤みのある色で落とす"),
            new Item("_SkinSmoothness", "肌のツヤの細かさ"),
            new Item("_SkinSpecular", "肌のツヤの強さ"),
            new Item("_FuzzColor", "うぶ毛の光の色"),
            new Item("_FuzzStrength", "うぶ毛の光", "輪郭がふわっと明るくなる"),
            new Item("_FuzzPower", "うぶ毛の光の細さ"),
            new Item("_ThicknessMap", "薄さマップ（白 = 薄い・透ける）", "なしでも曲率から自動で推定"),
            new Item("_TransStrength", "透け（逆光）"),
            new Item("_TransDistortion", "透けの歪み"),
            new Item("_TransPower", "透けの絞り"),
            new Item("_SkinDetailNormal", "毛穴のノーマル（タイル）", "ツヤにだけ効く細かい凹凸"),
            new Item("_SkinDetailScale", "毛穴の強さ")),
        new Section("イラスト風の肌", true,
            new Item("_SkinIllust", "イラスト風の肌", "0 = 前の見た目。1 = くっきりした白いツヤ・赤みのある明るい影・輪郭の血色"),
            new Item("_SkinGlossSize", "ツヤの大きさ"),
            new Item("_SkinGlossSharp", "ツヤの縁のくっきり度"),
            new Item("_SkinGlossIntensity", "ツヤの強さ"),
            new Item("_SkinGlossViewLight", "カメラ側からのツヤ", "0 = メインライトの位置だけ、1 = いつもカメラの左上から（影側でも見える）"),
            new Item("_SkinGlossBreakup", "ツヤの崩し（濡れた筋）", "0 = 丸いツヤ、上げるほど不規則な濡れた形"),
            new Item("_SkinShadowLift", "影の赤み・明るさ", "影を暗くせず「肌の影の色」に寄せる"),
            new Item("_SkinEdgeBlush", "輪郭の血色", "体の側面ほど赤みを足す"),
            new Item("_SkinBlushColor", "血色の色")),
        new Section("質感（プラスチック感を減らす）", true,
            new Item("_MicroVariation", "細かいムラ", "テクスチャなしでツヤと色に細かいムラを入れる。0 = 均一（つるっとしたプラスチック寄り）"),
            new Item("_MicroScale", "ムラの細かさ", "UV 1 枚あたりの数。大きいほど細かい"),
            new Item("_Fabric", "布", "1 = ツヤの代わりに布の光沢（輪郭側がふわっと光る）。服・ストッキング・マントなど"),
            new Item("_SheenStrength", "布の光沢の強さ"),
            new Item("_SheenColor", "布の光沢の色"),
            new Item("_SheenRoughness", "布の光沢の広がり", "小さいほど輪郭だけ細く光る（サテン・ストッキング）、大きいほど広い（綿・ウール）")),
        new Section("ツヤ・環境光", false,
            new Item("_SpecularStrength", "ハイライトの強さ（肌以外）"),
            new Item("_SpecGlow", "ハイライトの輝き", "強いツヤを明るくしてブルームで光らせ、光が当たった面をほんのり照らす。0 = 今までと同じ（肌のツヤにも効く）"),
            new Item("_EnvReflection", "環境反射"),
            new Item("_AmbientStrength", "環境光の強さ")),
        new Section("金属", false,
            new Item("_MetalReflection", "映り込みの強さ"),
            new Item("_MetalSpecular", "金属のハイライト"),
            new Item("_MetalContrast", "メリハリ（影側を暗く）"),
            new Item("_MetalFakeEnv", "スタジオ環境の映り込み", "反射プローブが無くても金属らしく映り込ませる"),
            new Item("_MetalEnvSky", "スタジオ：空の色"),
            new Item("_MetalEnvHorizon", "スタジオ：水平線の光"),
            new Item("_MetalEnvGround", "スタジオ：地面の色"),
            new Item("_MetalMatCap", "金属 MatCap（任意）", "入れるとスタジオ環境の代わりにこの画像を映り込みに使う")),
        new Section("発光", false,
            new Item("_EmissionMap", "発光テクスチャ", "白い所が光る。なしなら全体が発光色で光る"),
            new Item("_EmissionColor", "発光色（黒 = なし）", "Intensity を上げるほど強く光る（Bloom で光がにじむ）"),
            new Item("_EmissionPulseSpeed", "脈動の速さ（0 = なし）", "1 秒あたりの点滅回数"),
            new Item("_EmissionPulseMin", "脈動の一番暗いとき")),
        new Section("顔（SDF影）", false,
            new Item("_FaceSDF", "顔SDFマップ", "入れると自動ON。顔の向きはマテリアルの _FaceForward / _FaceRight（初期値 +Z / +X）を使う"),
            new Item("_SDFFlip", "SDFの左右を反転"),
            new Item("_FaceShadowSoftness", "顔の影のぼかし"),
            new Item("_FaceRealism", "顔の立体の陰影を混ぜる", "0 = SDF のみ（アニメ顔）")),
        new Section("リム", false,
            new Item("_DepthRim", "深度リム（Depth Texture 必須）"),
            new Item("_RimColor", "リムの色"),
            new Item("_RimStrength", "リムの強さ"),
            new Item("_RimWidth", "リムの幅"),
            new Item("_RimThreshold", "深度リムのしきい値"),
            new Item("_RimFresnelPower", "フレネルリムの絞り"),
            new Item("_RimLightSide", "ライト側だけに出す")),
        new Section("アウトライン", false,
            new Item("_OutlineEnable", "アウトライン"),
            new Item("_OutlineUseVColor", "頂点カラーのスムーズ法線を使う"),
            new Item("_OutlineAuto", "線の色を自動で決める", "1 = ベース色から自動（暗く・鮮やかに）、0 = 前と同じ「ベース色 × 線の色」"),
            new Item("_OutlineColor", "線の色（自動のときは白・灰色の所の色味）"),
            new Item("_OutlineDarken", "自動：暗さ"),
            new Item("_OutlineSaturation", "自動：鮮やかさ"),
            new Item("_OutlineTintGray", "自動：白・灰色の所に色味を足す量"),
            new Item("_OutlineLightInfluence", "ライトの色の影響"),
            new Item("_OutlineWidth", "線の太さ"),
            new Item("_OutlineFadeStart", "細くなり始める距離（m）"),
            new Item("_OutlineFadeEnd", "消える距離（m）"),
            new Item("_OutlineZOffset", "奥へずらす量")),
        new Section("リアル調整（MHW のような質感）", false,
            new Item("_SpecOcclusion", "ツヤの遮蔽", "くぼみ（AO が暗い所）に映り込み・ハイライトを入れない"),
            new Item("_Cavity", "くぼみの影", "AO から細かい陰影を足す"),
            new Item("_RealSpecular", "リアルのツヤの強さ"),
            new Item("_RealShadowDepth", "影の深さ", "環境光を減らして暗い所を締める"),
            new Item("_RealContrast", "コントラスト"),
            new Item("_RealSaturation", "彩度", "下げると落ち着いた色（MHW は少し低め）"),
            new Item("_BumpBoost", "凹凸の強調", "影や環境光の中でもノーマルマップの凹凸が見えるように明暗を付ける")),
        new Section("影を入れない", false,
            new Item("_CastShadows", "影を落とす", "OFF でこのマテリアルは他の物に影を落とさない（影の形はオンオフのみ）"),
            new Item("_ReceiveShadow", "落ち影の濃さ", "1 = ふつう、0.5 = 半分の濃さ、0 = 他の物の影がかからない"),
            new Item("_NoShade", "陰影を消す量", "0 = ふつう、0.5 = 明暗を半分に、1 = 常に明るい（目・口の中・眉など）")),
        new Section("デバッグ", false,
            new Item("_DebugView", "デバッグ表示")),
    };

    protected override Section[] Sections => charSections;

    protected override string HelpText =>
        "肌は「肌の割合」を 1（またはマスクB を白）にすると、散乱・うぶ毛・透け・二重のツヤがかかります。\n" +
        "Normal / Mask / Ramp / Face SDF / 薄さ / 毛穴 はテクスチャを入れると自動でONになります。\n" +
        "NW/CharToon からシェーダーを差し替えても設定はそのまま引き継がれます。\n" +
        "深度リムを使う場合は Renderer の Depth Texture Mode を Force Prepass にしてください。";

    protected override void DrawPresets(MaterialEditor me)
    {
        PresetButtons(me,
            new Preset("肌", m => { Set(m, "_SkinAmount", 1); Set(m, "_Metallic", 0); Set(m, "_AlphaClip", 0); Set(m, "_Cull", 2); }),
            new Preset("肌（イラスト風）", m => { Set(m, "_SkinAmount", 1); Set(m, "_Metallic", 0); Set(m, "_Fabric", 0);
                Set(m, "_SkinIllust", 1f); Set(m, "_SkinGlossSize", 0.35f); Set(m, "_SkinGlossSharp", 0.85f); Set(m, "_SkinGlossIntensity", 1f);
                Set(m, "_SkinGlossViewLight", 0.5f); Set(m, "_SkinGlossBreakup", 0.5f); Set(m, "_SkinShadowLift", 0.6f); Set(m, "_SkinEdgeBlush", 0.4f);
                if (m.HasProperty("_SkinShadowColor")) m.SetColor("_SkinShadowColor", new Color(0.97f, 0.62f, 0.6f));
                if (m.HasProperty("_SkinBlushColor")) m.SetColor("_SkinBlushColor", new Color(1f, 0.6f, 0.55f));
                Set(m, "_SkinNormalBlur", 0.5f); Set(m, "_SkinSmoothness", 0.5f); Set(m, "_SkinSpecular", 0.5f);
                Set(m, "_FuzzStrength", 0.15f); Set(m, "_SSSStrength", 0.5f); Set(m, "_MicroVariation", 0.5f); Set(m, "_MicroScale", 120f); }),
            new Preset("服・布", m => { Set(m, "_SkinAmount", 0); Set(m, "_Metallic", 0); Set(m, "_Smoothness", 0.25f);
                Set(m, "_Fabric", 1); Set(m, "_SheenStrength", 0.6f); Set(m, "_SheenRoughness", 0.6f); Set(m, "_MicroVariation", 0.6f); }),
            new Preset("ストッキング・サテン", m => { Set(m, "_SkinAmount", 0); Set(m, "_Metallic", 0); Set(m, "_Smoothness", 0.3f);
                Set(m, "_Fabric", 1); Set(m, "_SheenStrength", 0.9f); Set(m, "_SheenRoughness", 0.3f); Set(m, "_MicroVariation", 0.5f); Set(m, "_MicroScale", 150f); }),
            new Preset("革・ブーツ", m => { Set(m, "_SkinAmount", 0); Set(m, "_Metallic", 0); Set(m, "_Smoothness", 0.4f);
                Set(m, "_Fabric", 0); Set(m, "_MicroVariation", 0.8f); Set(m, "_MicroScale", 90f); }),
            new Preset("髪", m => { Set(m, "_SkinAmount", 0); Set(m, "_Metallic", 0); Set(m, "_Smoothness", 0.6f); Set(m, "_AlphaClip", 1); Set(m, "_Cull", 0); }),
            new Preset("金属パーツ", m => { Set(m, "_SkinAmount", 0); Set(m, "_Metallic", 1); Set(m, "_Smoothness", 0.75f); }),
            new Preset("リアル7:アニメ3", m => Set(m, "_Realism", 0.7f)),
            new Preset("MHW風（リアル）", NW_ToonLook.SetReal),
            new Preset("Toonに戻す", NW_ToonLook.SetToon));
    }

    protected override void ApplyExtra(Material m)
    {
        SetKeyword(m, "_RAMPMAP",      HasTex(m, "_RampMap"));
        SetKeyword(m, "_FACE_SDF",     HasTex(m, "_FaceSDF"));
        SetKeyword(m, "_THICKNESSMAP", HasTex(m, "_ThicknessMap"));
        SetKeyword(m, "_SKIN_DETAIL",  HasTex(m, "_SkinDetailNormal"));
        SetKeyword(m, "_METAL_MATCAP", HasTex(m, "_MetalMatCap"));
        if (m.HasProperty("_EmissionColor"))
            SetKeyword(m, "_EMISSION", m.GetColor("_EmissionColor").maxColorComponent > 0.0001f);
        if (m.HasProperty("_DepthRim"))         SetKeyword(m, "_DEPTH_RIM",      m.GetFloat("_DepthRim") > 0.5f);
        if (m.HasProperty("_OutlineUseVColor")) SetKeyword(m, "_OUTLINE_VCOLOR", m.GetFloat("_OutlineUseVColor") > 0.5f);
        if (m.HasProperty("_OutlineEnable"))
            m.SetShaderPassEnabled("SRPDefaultUnlit", m.GetFloat("_OutlineEnable") > 0.5f);
    }
}

// ---------------------------------------------------------------------
//  NW/ToonMonster（モンスター）。キャラの項目に、モンスター用の項目とプリセットを足したもの
// ---------------------------------------------------------------------
public class NW_ToonMonsterGUI : NW_ToonCharGUI
{
    static readonly Section[] monsterSections = BuildSections();

    static Section[] BuildSections()
    {
        var list = new List<Section>
        {
            new Section("リアル調整（MHW のような質感）", true,
                new Item("_Realism", "リアル度", "1 に近いほどリアル。下の項目はリアル度が高いほど効く"),
                new Item("_SpecOcclusion", "ツヤの遮蔽", "くぼみ（AO が暗い所）に映り込み・ハイライトを入れない"),
                new Item("_Cavity", "くぼみの影", "AO と高さマップから細かい陰影を足す。うろこ・しわの溝が締まる"),
                new Item("_RealSpecular", "リアルのツヤの強さ"),
                new Item("_RealShadowDepth", "影の深さ", "環境光を減らして暗い所を締める"),
                new Item("_RealContrast", "コントラスト"),
                new Item("_RealSaturation", "彩度", "下げると落ち着いた色（MHW は少し低め）"),
                new Item("_NormalScale", "ノーマルの強さ"),
                new Item("_BumpBoost", "凹凸の強調", "影や環境光の中でもノーマルマップの凹凸（鱗など）が見えるように明暗を付ける"),
                new Item("_EdgeHighlight", "鱗の縁を明るく・溝を暗く", "ノーマルマップから盛り上がりと溝を見つけて明暗を付ける（ZBrush のキャビティのような締まり）。縁にだけ少しツヤ"),
                new Item("_EdgeWidth", "縁の幅", "明るくする縁の太さ（テクセル）"),
                new Item("_AOPower", "溝の深さ", "AO の暗い所をさらに暗くする（AO の PNG を暗くするのと同じ）。1 = そのまま、2〜3 で深い溝"),
                new Item("_GrooveDark", "溝の暗さ", "ノーマルマップから溝を見つけて暗くし、ツヤも消す。「縁の幅」を上げると太い溝まで拾う"),
                new Item("_MicroShadow", "溝の奥の影", "AO の暗い所は直接光も届かないようにする"),
                new Item("_HardSheen", "硬いツヤ", "粗さのテクスチャとは別に、乾いた鱗・甲殻の控えめなツヤを足す。マットすぎてぬいぐるみっぽい時に上げる"),
                new Item("_HardSheenSmooth", "硬いツヤの鋭さ", "上げるとツヤが小さく鋭くなる（上げすぎるとプラスチック）"),
                new Item("_Parallax", "高さの強さ（Height）"),
                new Item("_OcclusionStrength", "AO の強さ"),
                new Item("_MicroVariation", "細かいムラ"),
                new Item("_EnvReflection", "環境反射")),
            new Section("モンスター：色違い", true,
                new Item("_HueShift", "色相をずらす", "同じテクスチャのまま色違いの敵を作る。アウトラインも同じ色になる"),
                new Item("_VariantSaturation", "鮮やかさ"),
                new Item("_VariantBrightness", "明るさ")),
            new Section("モンスター：表面", true,
                new Item("_Wetness", "ぬめり（濡れ・スライム）", "色を少し濃くして、ツヤと映り込みを強く細かくする"),
                new Item("_Iridescence", "玉虫色（甲殻・うろこ）", "見る角度でツヤの色が変わる"),
                new Item("_IridescenceShift", "玉虫色の色のずれ"),
                new Item("_IridescenceScale", "玉虫色の縞の数")),   // 高さマップは「法線・マスク」に移動（キャラと共通）
            new Section("モンスター：内側の光", false,
                new Item("_InnerGlow", "内側の光の強さ", "輪郭が光る（霊体・魔物）。ライトの影響を受けない。発光の脈動に合わせて明滅する"),
                new Item("_InnerGlowColor", "内側の光の色"),
                new Item("_InnerGlowPower", "内側の光の細さ", "大きいほど輪郭だけ細く光る")),
            new Section("モンスター：被弾・消える", false,
                new Item("_HitFlashColor", "被弾フラッシュの色"),
                new Item("_HitFlash", "被弾フラッシュ（見た目の確認用）", "ふだんは 0。NW_Enemy が当たった瞬間に自動で光らせる"),
                new Item("_Dissolve", "消える（見た目の確認用）", "ふだんは 0。NW_Enemy が倒れたときに自動で 0 → 1 にする"),
                new Item("_DissolveScale", "消える模様の細かさ"),
                new Item("_DissolveEdge", "消える縁の幅"),
                new Item("_DissolveEdgeColor", "消える縁の色")),
        };
        foreach (Section sec in charSections)
        {
            if (sec.title.StartsWith("リアル調整")) continue;   // モンスターは先頭に高さ込みのリアル調整がある
            string title = sec.title == "肌（柔らかさ）" ? "肉・皮膚（柔らかさ）" : sec.title;
            list.Add(new Section(title, sec.title == "基本", sec.items));
        }
        return list.ToArray();
    }

    protected override Section[] Sections => monsterSections;

    protected override string HelpText =>
        "キャラ用（NW/ToonChar）と同じ項目に、色違い・ぬめり・玉虫色・内側の光・被弾フラッシュ・消える を足したモンスター用です。\n" +
        "肉・皮膚の柔らかさは「肌の割合」を上げる（またはマスクB を白）とかかります。\n" +
        "被弾フラッシュと消えるは、敵に NW_Enemy が付いていれば自動で動きます（ここの値はふだん 0 のまま）。\n" +
        "キャラ用のマテリアルからシェーダーを差し替えても設定はそのまま引き継がれます。";

    static void SetColor(Material m, string name, Color c) { if (m.HasProperty(name)) m.SetColor(name, c); }

    protected override void ApplyExtra(Material m)
    {
        base.ApplyExtra(m);
        SetKeyword(m, "_PARALLAXMAP", HasTex(m, "_ParallaxMap"));
    }

    protected override void DrawPresets(MaterialEditor me)
    {
        PresetButtons(me,
            new Preset("皮膚・うろこ", m => { Set(m, "_SkinAmount", 0.6f); Set(m, "_Metallic", 0); Set(m, "_Smoothness", 0.45f);
                Set(m, "_Fabric", 0); Set(m, "_MicroVariation", 0.8f); Set(m, "_MicroScale", 140f); Set(m, "_Wetness", 0.1f); Set(m, "_Iridescence", 0.15f); }),
            new Preset("甲殻・虫", m => { Set(m, "_SkinAmount", 0); Set(m, "_Metallic", 0); Set(m, "_Smoothness", 0.75f);
                Set(m, "_Fabric", 0); Set(m, "_MicroVariation", 0.4f); Set(m, "_Wetness", 0); Set(m, "_Iridescence", 0.6f); Set(m, "_IridescenceScale", 1.5f); }),
            new Preset("スライム・ぬめり", m => { Set(m, "_SkinAmount", 1); Set(m, "_Metallic", 0); Set(m, "_Smoothness", 0.8f); Set(m, "_Fabric", 0);
                Set(m, "_Wetness", 0.8f); Set(m, "_SkinScatterRadius", 0.8f); Set(m, "_TransStrength", 1.2f); Set(m, "_InnerGlow", 0.3f); }),
            new Preset("毛皮・獣", m => { Set(m, "_SkinAmount", 0); Set(m, "_Metallic", 0); Set(m, "_Smoothness", 0.15f); Set(m, "_Wetness", 0);
                Set(m, "_Fabric", 1); Set(m, "_SheenStrength", 0.8f); Set(m, "_SheenRoughness", 0.7f); Set(m, "_MicroVariation", 0.7f); }),
            new Preset("岩・ゴーレム", m => { Set(m, "_SkinAmount", 0); Set(m, "_Metallic", 0); Set(m, "_Smoothness", 0.2f); Set(m, "_Fabric", 0);
                Set(m, "_Wetness", 0); Set(m, "_Iridescence", 0); Set(m, "_MicroVariation", 0.9f); Set(m, "_MicroScale", 40f); }),
            new Preset("霊体・ゴースト", m => { Set(m, "_SkinAmount", 0); Set(m, "_Metallic", 0); Set(m, "_Realism", 0.3f); Set(m, "_NoShade", 0.5f);
                Set(m, "_InnerGlow", 1.5f); Set(m, "_InnerGlowPower", 2f); Set(m, "_EmissionPulseSpeed", 0.5f);
                SetColor(m, "_InnerGlowColor", new Color(0.5f, 0.8f, 1.6f)); }),
            new Preset("金属・機械", m => { Set(m, "_SkinAmount", 0); Set(m, "_Metallic", 1); Set(m, "_Smoothness", 0.7f); Set(m, "_Wetness", 0); Set(m, "_Fabric", 0); }),
            new Preset("リアル6:アニメ4", m => Set(m, "_Realism", 0.6f)),
            new Preset("MHW風（リアル）", NW_ToonLook.SetReal),
            new Preset("Toonに戻す", NW_ToonLook.SetToon));
    }
}

// ---------------------------------------------------------------------
//  NW/ToonEnv（環境）
// ---------------------------------------------------------------------
public class NW_ToonEnvGUI : NW_ToonGUIBase
{
    static readonly Section[] sections =
    {
        new Section("基本", true,
            new Item("_BaseMap", "ベース色テクスチャ"),
            new Item("_BaseColor", "ベース色"),
            new Item("_AlphaClip", "アルファで切り抜く（草・葉など）"),
            new Item("_Cutoff", "切り抜きのしきい値"),
            new Item("_Cull", "裏面の描画", "Back = 表だけ（通常）／Off = 両面（草・葉）")),
        new Section("法線・マスク", true,
            new Item("_NormalMap", "ノーマルマップ"),
            new Item("_NormalScale", "ノーマルの強さ"),
            new Item("_DetailNormalMap", "ディテールノーマル（繰り返し）", "布目・石目など繰り返す細かい凹凸。Tiling で繰り返す回数を決める"),
            new Item("_DetailNormalScale", "ディテールノーマルの強さ"),
            new Item("_MaskMap", "マスク（R金属 G AO Bアニメ度 A滑らかさ）", "B が黒い所はリアルのみ"),
            new Item("_Metallic", "金属度", "マスク使用時は乗算"),
            new Item("_Smoothness", "滑らかさ", "マスク使用時は乗算"),
            new Item("_OcclusionStrength", "AO の強さ")),
        new Section("発光", false,
            new Item("_EmissionMap", "発光テクスチャ"),
            new Item("_EmissionColor", "発光色（黒 = なし）"),
            new Item("_EmissionPulseSpeed", "脈動の速さ（0 = なし）"),
            new Item("_EmissionPulseMin", "脈動の一番暗いとき")),
        new Section("アニメ要素", true,
            new Item("_ShadowThreshold", "影の位置"),
            new Item("_ShadowSoftness", "影の境界のぼかし"),
            new Item("_ShadowColor", "影の色", "影と環境光をこの色寄りにする"),
            new Item("_ShadowSaturation", "影の彩度"),
            new Item("_CastShadowEdge", "落ち影の縁のくっきり度"),
            new Item("_GITint", "環境光を影の色に寄せる"),
            new Item("_SpecToon", "ハイライトをアニメ調にする"),
            new Item("_Saturation", "全体の彩度")),
        new Section("イラスト風の肌", true,
            new Item("_SkinIllust", "イラスト風の肌", "0 = 前の見た目。1 = くっきりした白いツヤ・赤みのある明るい影・輪郭の血色"),
            new Item("_SkinGlossSize", "ツヤの大きさ"),
            new Item("_SkinGlossSharp", "ツヤの縁のくっきり度"),
            new Item("_SkinGlossIntensity", "ツヤの強さ"),
            new Item("_SkinGlossViewLight", "カメラ側からのツヤ", "0 = メインライトの位置だけ、1 = いつもカメラの左上から（影側でも見える）"),
            new Item("_SkinGlossBreakup", "ツヤの崩し（濡れた筋）", "0 = 丸いツヤ、上げるほど不規則な濡れた形"),
            new Item("_SkinShadowLift", "影の赤み・明るさ", "影を暗くせず「肌の影の色」に寄せる"),
            new Item("_SkinEdgeBlush", "輪郭の血色", "体の側面ほど赤みを足す"),
            new Item("_SkinBlushColor", "血色の色")),
        new Section("質感（プラスチック感を減らす）", true,
            new Item("_MicroVariation", "細かいムラ", "テクスチャなしでツヤと色に細かいムラを入れる。0 = 均一（つるっとしたプラスチック寄り）"),
            new Item("_MicroScale", "ムラの細かさ", "UV 1 枚あたりの数。大きいほど細かい"),
            new Item("_Fabric", "布", "1 = ツヤの代わりに布の光沢（輪郭側がふわっと光る）。服・ストッキング・マントなど"),
            new Item("_SheenStrength", "布の光沢の強さ"),
            new Item("_SheenColor", "布の光沢の色"),
            new Item("_SheenRoughness", "布の光沢の広がり", "小さいほど輪郭だけ細く光る（サテン・ストッキング）、大きいほど広い（綿・ウール）")),
        new Section("ツヤ・環境光", false,
            new Item("_SpecularStrength", "ハイライトの強さ"),
            new Item("_EnvReflection", "環境反射"),
            new Item("_AmbientStrength", "環境光（GI）の強さ")),
        new Section("リム", false,
            new Item("_RimColor", "リムの色"),
            new Item("_RimStrength", "リムの強さ（0 = なし）"),
            new Item("_RimPower", "リムの絞り")),
        new Section("影を入れない", false,
            new Item("_CastShadows", "影を落とす", "OFF でこのマテリアルは他の物に影を落とさない（影の形はオンオフのみ）"),
            new Item("_ReceiveShadow", "落ち影の濃さ", "1 = ふつう、0.5 = 半分の濃さ、0 = 他の物の影がかからない"),
            new Item("_NoShade", "陰影を消す量", "0 = ふつう、1 = 常に明るい（看板・発光物など）")),
        new Section("デバッグ", false,
            new Item("_DebugView", "デバッグ表示")),
    };

    protected override Section[] Sections => sections;

    protected override string HelpText =>
        "中身は PBR で、リアル度の残り（初期値 2 割）だけアニメの影・色・ハイライトを混ぜます。\n" +
        "ライトマップ・ライトプローブ・反射プローブ・SSAO・フォグに対応。ベイクする物は Static にしてください。\n" +
        "草や葉はプリセット「草・葉」（切り抜き＋両面）。Normal / Mask / 発光 は入れると自動でONになります。";

    protected override void DrawPresets(MaterialEditor me)
    {
        PresetButtons(me,
            new Preset("岩・地面", m => { Set(m, "_Metallic", 0); Set(m, "_Smoothness", 0.2f); Set(m, "_AlphaClip", 0); Set(m, "_Cull", 2); }),
            new Preset("建物・木材", m => { Set(m, "_Metallic", 0); Set(m, "_Smoothness", 0.35f); Set(m, "_AlphaClip", 0); Set(m, "_Cull", 2); }),
            new Preset("金属", m => { Set(m, "_Metallic", 1); Set(m, "_Smoothness", 0.7f); Set(m, "_AlphaClip", 0); Set(m, "_Cull", 2); }),
            new Preset("草・葉", m => { Set(m, "_Metallic", 0); Set(m, "_Smoothness", 0.25f); Set(m, "_AlphaClip", 1); Set(m, "_Cull", 0); }),
            new Preset("リアル8:アニメ2", m => Set(m, "_Realism", 0.8f)));
    }

    protected override void ApplyExtra(Material m)
    {
        bool emission = false;
        if (m.HasProperty("_EmissionColor"))
        {
            Color c = m.GetColor("_EmissionColor");
            emission = c.maxColorComponent > 0.0001f;
        }
        SetKeyword(m, "_EMISSION", emission);
        m.globalIlluminationFlags = emission ? MaterialGlobalIlluminationFlags.BakedEmissive
                                             : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
    }
}
