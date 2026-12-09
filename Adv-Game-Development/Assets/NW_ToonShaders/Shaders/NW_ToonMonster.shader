// =====================================================================
//  NW_ToonMonster.shader
//  モンスター（敵）用セミリアル・トゥーン
//  Unity 6 (6000.0) / URP（PC_RPAsset）/ Forward・Forward+ 両対応
//
//  ・NW/ToonChar（キャラ用）がもと。プロパティ名は NW/ToonChar と同じなので、
//    キャラ用のマテリアルのシェーダーを差し替えるだけで設定がそのまま引き継がれる。
//    Painter テクスチャ割り当て・Toon シェーダー調整・NW_NoShadow もそのまま使える。
//  ・マスク：R=金属度 G=AO B=肉・皮膚（柔らかい散乱がかかる所） A=滑らかさ
//  ・モンスター用に足したもの（2026-10-20）：
//      色違い（Hue Shift / Saturation / Brightness）＝同じテクスチャで色違いの敵を作る。アウトラインも同じ色になる
//      ぬめり（Wetness）＝スライム・両生類・濡れた皮膚。色を少し濃くしてツヤを強く細かく
//      玉虫色（Iridescence）＝甲殻・うろこ・虫の殻。見る角度でツヤの色が変わる
//      内側の光（Inner Glow）＝霊体・魔物の輪郭が光る。ライトの影響を受けない（発光の脈動に合わせて明滅）
//      被弾フラッシュ（Hit Flash）＝NW_Enemy が当たった瞬間に 1 にして戻す。輪郭ほど強く光る
//      消える（Dissolve）＝NW_Enemy が倒れたときに 0 → 1 にする。ノイズで穴が広がり、縁が光る（影・アウトラインも消える）
//      高さマップ（Height、2026-10-20）＝Painter の Height。視差で凹凸に奥行きを付ける（入れると自動ON）
//      リアル調整（2026-10-20。MHW のような質感用。リアル度が高いほど効く）：
//        ツヤの遮蔽（くぼみに映り込まない）、くぼみの影（AO・高さから細かい陰影）、リアルのツヤの強さ、
//        影の深さ（環境光を減らして暗い所を締める）、仕上げのコントラスト・彩度
//  ・初期値はキャラより少しアニメ寄り（リアル度 0.6）、イラスト風の肌・うぶ毛は 0（人の肌向けのため）
//  ・Depth Rim を使う場合は URP Renderer の Depth Texture Mode を Force Prepass にし、
//    PC_RPAsset の Depth Texture をON
// =====================================================================
Shader "NW/ToonMonster"
{
    Properties
    {
        [Header(Style)]
        _Realism ("Realism (0 Anime - 1 Real)", Range(0, 1)) = 0.6

        [Header(Base)]
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clip (Hair)", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2

        [Header(Normal)]
        [Normal] _NormalMap ("Normal Map", 2D) = "bump" {}
        _NormalScale ("Normal Scale", Range(0, 2)) = 1
        [Normal] _DetailNormalMap ("Detail Normal (tiling)", 2D) = "bump" {}
        _DetailNormalScale ("Detail Normal Scale", Range(0, 2)) = 0.5
        [NoScaleOffset] _ParallaxMap ("Height Map", 2D) = "gray" {}
        _Parallax ("Height Scale", Range(0, 0.1)) = 0.02

        [Header(Mask   R Metal   G AO   B Flesh   A Smooth)]
        [NoScaleOffset] _MaskMap ("Mask Map", 2D) = "white" {}
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.5
        _OcclusionStrength ("AO Strength", Range(0, 1)) = 1
        _SkinAmount ("Skin Amount (no mask)", Range(0, 1)) = 0

        [Header(Toon Shadow)]
        _ShadowThreshold ("Shadow Threshold", Range(0, 1)) = 0.5
        _ShadowSoftness ("Shadow Softness", Range(0.001, 0.5)) = 0.08
        _ShadowColor ("Shadow Tint", Color) = (0.72, 0.62, 0.74, 1)
        _ShadowSaturation ("Shadow Saturation", Range(0, 2)) = 1.3
        _ReceiveShadow ("Receive Cast Shadow", Range(0, 1)) = 1
        [NoScaleOffset] _RampMap ("Ramp Map (optional)", 2D) = "white" {}
        _RampRow ("Ramp Row (V)", Range(0, 1)) = 0.5

        [Header(Skin)]
        _SkinShadowColor ("Skin Shadow Tint", Color) = (0.95, 0.68, 0.66, 1)
        _SSSColor ("Terminator Red", Color) = (1, 0.35, 0.25, 1)
        _SSSWidth ("Terminator Width", Range(0.01, 0.5)) = 0.15
        _SSSStrength ("Terminator Strength", Range(0, 2)) = 0.5
        _SkinScatterColor ("Scatter Color (spread per RGB)", Color) = (1, 0.4, 0.28, 1)
        _SkinScatterRadius ("Scatter Radius", Range(0, 1)) = 0.5
        _SkinCurvature ("Curvature Influence", Range(0, 1)) = 0.5
        _SkinNormalBlur ("Diffuse Normal Blur", Range(0, 1)) = 0.6
        _SkinSmoothness ("Skin Smoothness", Range(0, 1)) = 0.55
        _SkinSpecular ("Skin Specular", Range(0, 2)) = 0.7
        _SkinAOColor ("Skin AO Tint", Color) = (0.5, 0.16, 0.12, 1)
        _FuzzColor ("Peach Fuzz Color", Color) = (1, 0.86, 0.8, 1)
        _FuzzStrength ("Peach Fuzz", Range(0, 1)) = 0
        _FuzzPower ("Peach Fuzz Power", Range(1, 8)) = 3
        [NoScaleOffset] _ThicknessMap ("Thickness Map (white = thin)", 2D) = "white" {}
        _TransStrength ("Translucency", Range(0, 2)) = 0.4
        _TransDistortion ("Translucency Distortion", Range(0, 1)) = 0.3
        _TransPower ("Translucency Power", Range(1, 16)) = 4
        [Normal] _SkinDetailNormal ("Skin Detail Normal (pores)", 2D) = "bump" {}
        _SkinDetailScale ("Skin Detail Strength", Range(0, 2)) = 0.3

        [Header(Illustration Skin)]
        _SkinIllust ("Illustration Skin (0 = previous look)", Range(0, 1)) = 0
        _SkinGlossSize ("Sharp Highlight Size", Range(0, 1)) = 0.35
        _SkinGlossSharp ("Sharp Highlight Edge", Range(0, 1)) = 0.85
        _SkinGlossIntensity ("Sharp Highlight Strength", Range(0, 3)) = 1
        _SkinGlossViewLight ("Highlight From Camera (always visible)", Range(0, 1)) = 0.5
        _SkinGlossBreakup ("Highlight Breakup (wet streaks)", Range(0, 1)) = 0.5
        _SkinShadowLift ("Rosy Shadow (lift and tint)", Range(0, 1)) = 0.6
        _SkinBlushColor ("Edge Blush Color", Color) = (1, 0.6, 0.55, 1)
        _SkinEdgeBlush ("Edge Blush", Range(0, 1)) = 0.4

        [Header(Specular and Ambient)]
        _SpecularStrength ("Specular Strength", Range(0, 4)) = 1
        _EnvReflection ("Env Reflection", Range(0, 2)) = 1
        _AmbientStrength ("Ambient (SH) Strength", Range(0, 2)) = 1

        [Header(Material Feel)]
        _Fabric ("Fabric (cloth sheen instead of gloss)", Range(0, 1)) = 0
        _SheenColor ("Fabric Sheen Color", Color) = (1, 1, 1, 1)
        _SheenStrength ("Fabric Sheen", Range(0, 2)) = 0.6
        _SheenRoughness ("Fabric Sheen Softness", Range(0.1, 1)) = 0.5
        _MicroVariation ("Micro Variation (breaks plastic look)", Range(0, 1)) = 0.5
        _MicroScale ("Micro Variation Scale", Range(1, 300)) = 60

        [Header(Metal)]
        _MetalReflection ("Metal Reflection", Range(0, 3)) = 1.3
        _MetalSpecular ("Metal Highlight", Range(0, 4)) = 1.6
        _MetalContrast ("Metal Contrast (dark on shadow side)", Range(0, 1)) = 0.5
        _MetalFakeEnv ("Studio Env (when no reflection probe)", Range(0, 1)) = 0.7
        _MetalEnvSky ("Studio Sky", Color) = (0.82, 0.88, 1, 1)
        [HDR] _MetalEnvHorizon ("Studio Horizon Light", Color) = (1.6, 1.55, 1.5, 1)
        _MetalEnvGround ("Studio Ground", Color) = (0.12, 0.11, 0.1, 1)
        [NoScaleOffset] _MetalMatCap ("Metal MatCap (optional)", 2D) = "gray" {}

        [Header(Emission)]
        [NoScaleOffset] _EmissionMap ("Emission Map", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
        _EmissionPulseSpeed ("Emission Pulse Speed (0 = off)", Range(0, 10)) = 0
        _EmissionPulseMin ("Emission Pulse Min", Range(0, 1)) = 0.3

        [Header(Real Look)]
        _SpecOcclusion ("Specular Occlusion (no reflection in crevices)", Range(0, 1)) = 0.8
        _Cavity ("Cavity Shadow (from AO and Height)", Range(0, 3)) = 0.5
        _RealSpecular ("Real Specular Strength", Range(0, 3)) = 1
        _RealShadowDepth ("Real Shadow Depth", Range(0, 1)) = 0.2
        _RealContrast ("Real Contrast", Range(0.5, 2)) = 1
        _RealSaturation ("Real Saturation", Range(0, 2)) = 1
        _BumpBoost ("Bump Boost (relief in shadow and ambient light)", Range(0, 2)) = 0.6
        _MicroShadow ("Micro Shadow (AO also blocks direct light)", Range(0, 1)) = 0.7
        _EdgeHighlight ("Edge Highlight (bright ridges, dark grooves from normal map)", Range(0, 2)) = 0.6
        _EdgeWidth ("Edge Width (texels)", Range(0.5, 8)) = 1.5
        _AOPower ("Groove Depth (tightens AO, like darkening the AO png)", Range(0.5, 4)) = 1
        _GrooveDark ("Groove Darkness (from normal map)", Range(0, 3)) = 0.3
        _HardSheen ("Hard Sheen (dry scale gloss, not plastic)", Range(0, 2)) = 0.35
        _HardSheenSmooth ("Hard Sheen Sharpness", Range(0, 1)) = 0.5

        [Header(Monster Color)]
        _HueShift ("Variant Hue Shift", Range(-0.5, 0.5)) = 0
        _VariantSaturation ("Variant Saturation", Range(0, 2)) = 1
        _VariantBrightness ("Variant Brightness", Range(0, 2)) = 1

        [Header(Monster Surface)]
        _Wetness ("Wetness (slime, wet skin)", Range(0, 1)) = 0
        _Iridescence ("Iridescence (shell, scales)", Range(0, 1)) = 0
        _IridescenceShift ("Iridescence Hue Offset", Range(0, 1)) = 0
        _IridescenceScale ("Iridescence Bands", Range(0.2, 4)) = 1.2

        [Header(Inner Glow)]
        [HDR] _InnerGlowColor ("Inner Glow Color", Color) = (0.6, 0.2, 1, 1)
        _InnerGlow ("Inner Glow (ignores light)", Range(0, 4)) = 0
        _InnerGlowPower ("Inner Glow Thinness", Range(0.5, 8)) = 2.5

        [Header(Hit Flash)]
        [HDR] _HitFlashColor ("Hit Flash Color", Color) = (1.6, 0.55, 0.45, 1)
        _HitFlash ("Hit Flash (set by NW_Enemy)", Range(0, 1)) = 0

        [Header(Dissolve)]
        _Dissolve ("Dissolve (set by NW_Enemy on death)", Range(0, 1)) = 0
        _DissolveScale ("Dissolve Noise Scale", Range(1, 100)) = 18
        _DissolveEdge ("Dissolve Edge Width", Range(0, 0.3)) = 0.06
        [HDR] _DissolveEdgeColor ("Dissolve Edge Color", Color) = (3, 1.1, 0.35, 1)

        [Header(Face SDF)]
        [NoScaleOffset] _FaceSDF ("Face SDF Map", 2D) = "white" {}
        [ToggleUI] _SDFFlip ("Flip SDF Side", Float) = 0
        _FaceShadowSoftness ("Face Shadow Softness", Range(0.001, 0.2)) = 0.02
        _FaceRealism ("Face Real Shading", Range(0, 1)) = 0.25
        [HideInInspector] _FaceForward ("Face Forward", Vector) = (0, 0, 1, 0)
        [HideInInspector] _FaceRight ("Face Right", Vector) = (1, 0, 0, 0)

        [Header(Rim)]
        [Toggle(_DEPTH_RIM)] _DepthRim ("Depth Rim (needs Depth Texture)", Float) = 0
        [HDR] _RimColor ("Rim Color", Color) = (1, 1, 1, 1)
        _RimStrength ("Rim Strength", Range(0, 4)) = 0.4
        _RimWidth ("Rim Width", Range(0, 10)) = 3
        _RimThreshold ("Depth Rim Threshold", Range(0.01, 2)) = 0.15
        _RimFresnelPower ("Fresnel Rim Power", Range(0.5, 10)) = 4
        _RimLightSide ("Rim Light-Side Only", Range(0, 1)) = 0.7

        [Header(Outline)]
        [ToggleUI] _OutlineEnable ("Outline", Float) = 1
        [Toggle(_OUTLINE_VCOLOR)] _OutlineUseVColor ("Outline Use Vertex Color Normal", Float) = 0
        _OutlineColor ("Outline Tint", Color) = (0.35, 0.28, 0.32, 1)
        _OutlineAuto ("Outline Auto Color (from base color)", Range(0, 1)) = 1
        _OutlineDarken ("Auto: Darkness", Range(0, 1)) = 0.6
        _OutlineSaturation ("Auto: Saturation Boost", Range(0, 3)) = 1.6
        _OutlineTintGray ("Auto: Tint on White/Gray", Range(0, 1)) = 0.7
        _OutlineLightInfluence ("Outline Light Influence", Range(0, 1)) = 0.5
        _OutlineWidth ("Outline Width", Range(0, 5)) = 1.0
        _OutlineFadeStart ("Outline Fade Start (m)", Float) = 6
        _OutlineFadeEnd ("Outline Fade End (m)", Float) = 20
        _OutlineZOffset ("Outline Z Offset", Range(0, 1)) = 0.1

        [Header(No Shadow)]
        [ToggleUI] _CastShadows ("Cast Shadows", Float) = 1
        _NoShade ("No Shading Amount (1 = always lit)", Range(0, 1)) = 0
        [HideInInspector] _NW_NoShadowRecv ("NW_NoShadow Receive Off", Float) = 0
        [HideInInspector] _NW_NoShade ("NW_NoShadow Shade Off", Float) = 0

        [Header(Debug)]
        [Enum(Off,0,LitMask,1,Normal,2,Metallic,3,AO,4,Skin,5,Smoothness,6,Curvature,7,Thickness,8,SkinScatter,9,NormalMapRaw,10,UVChecker,11)] _DebugView ("Debug View", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseColor;
            float  _Realism;
            float  _AlphaClip;
            float  _Cutoff;
            float  _Cull;
            float  _NormalScale;
            float4 _NormalMap_ST;
            float4 _DetailNormalMap_ST;
            float  _DetailNormalScale;
            float  _Metallic;
            float  _Smoothness;
            float  _OcclusionStrength;
            float  _SkinAmount;
            float  _ShadowThreshold;
            float  _ShadowSoftness;
            float4 _ShadowColor;
            float  _ShadowSaturation;
            float  _ReceiveShadow;
            float  _RampRow;
            float4 _SkinShadowColor;
            float4 _SSSColor;
            float  _SSSWidth;
            float  _SSSStrength;
            float4 _SkinScatterColor;
            float  _SkinScatterRadius;
            float  _SkinCurvature;
            float  _SkinNormalBlur;
            float  _SkinSmoothness;
            float  _SkinSpecular;
            float4 _SkinAOColor;
            float4 _FuzzColor;
            float  _FuzzStrength;
            float  _FuzzPower;
            float  _TransStrength;
            float  _TransDistortion;
            float  _TransPower;
            float4 _SkinDetailNormal_ST;
            float  _SkinDetailScale;
            float  _SpecularStrength;
            float4 _EmissionColor;
            float  _EmissionPulseSpeed;
            float  _EmissionPulseMin;
            float  _MetalReflection;
            float  _MetalSpecular;
            float  _MetalContrast;
            float  _MetalFakeEnv;
            float4 _MetalEnvSky;
            float4 _MetalEnvHorizon;
            float4 _MetalEnvGround;
            float  _EnvReflection;
            float  _AmbientStrength;
            float  _Fabric;
            float  _SkinIllust;
            float  _SkinGlossSize;
            float  _SkinGlossSharp;
            float  _SkinGlossIntensity;
            float  _SkinGlossViewLight;
            float  _SkinGlossBreakup;
            float  _SkinShadowLift;
            float4 _SkinBlushColor;
            float  _SkinEdgeBlush;
            float4 _SheenColor;
            float  _SheenStrength;
            float  _SheenRoughness;
            float  _MicroVariation;
            float  _MicroScale;
            float  _SDFFlip;
            float  _FaceShadowSoftness;
            float  _FaceRealism;
            float4 _FaceForward;
            float4 _FaceRight;
            float  _DepthRim;
            float4 _RimColor;
            float  _RimStrength;
            float  _RimWidth;
            float  _RimThreshold;
            float  _RimFresnelPower;
            float  _RimLightSide;
            float  _OutlineEnable;
            float  _OutlineUseVColor;
            float4 _OutlineColor;
            float  _OutlineAuto;
            float  _OutlineDarken;
            float  _OutlineSaturation;
            float  _OutlineTintGray;
            float  _OutlineLightInfluence;
            float  _OutlineWidth;
            float  _OutlineFadeStart;
            float  _OutlineFadeEnd;
            float  _OutlineZOffset;
            float  _CastShadows;
            float  _NoShade;
            float  _NW_NoShadowRecv;
            float  _NW_NoShade;
            float  _DebugView;
            float  _HueShift;
            float  _VariantSaturation;
            float  _VariantBrightness;
            float  _Wetness;
            float  _Iridescence;
            float  _IridescenceShift;
            float  _IridescenceScale;
            float4 _InnerGlowColor;
            float  _InnerGlow;
            float  _InnerGlowPower;
            float4 _HitFlashColor;
            float  _HitFlash;
            float  _Dissolve;
            float  _DissolveScale;
            float  _DissolveEdge;
            float4 _DissolveEdgeColor;
            float  _Parallax;
            float  _SpecOcclusion;
            float  _Cavity;
            float  _RealSpecular;
            float  _RealShadowDepth;
            float  _RealContrast;
            float  _RealSaturation;
            float  _BumpBoost;
            float  _MicroShadow;
            float  _EdgeHighlight;
            float  _EdgeWidth;
            float  _HardSheen;
            float  _AOPower;
            float  _GrooveDark;
            float  _HardSheenSmooth;
            float4 _NormalMap_TexelSize;
        CBUFFER_END

        TEXTURE2D(_BaseMap);          SAMPLER(sampler_BaseMap);
        TEXTURE2D(_NormalMap);        SAMPLER(sampler_NormalMap);
        TEXTURE2D(_DetailNormalMap);  SAMPLER(sampler_DetailNormalMap);
        TEXTURE2D(_MaskMap);          SAMPLER(sampler_MaskMap);
        TEXTURE2D(_RampMap);
        TEXTURE2D(_FaceSDF);          SAMPLER(sampler_FaceSDF);
        TEXTURE2D(_ThicknessMap);     SAMPLER(sampler_ThicknessMap);
        TEXTURE2D(_SkinDetailNormal); SAMPLER(sampler_SkinDetailNormal);
        TEXTURE2D(_MetalMatCap);      SAMPLER(sampler_MetalMatCap);
        TEXTURE2D(_EmissionMap);      SAMPLER(sampler_EmissionMap);
        TEXTURE2D(_ParallaxMap);      SAMPLER(sampler_ParallaxMap);
        SAMPLER(nw_linear_clamp_sampler);

        // 影を入れない（マテリアルの設定 ＋ NW_NoShadow がメッシュごとに渡す値）
        float NW_ReceiveShadow (float materialValue) { return materialValue * (1.0 - _NW_NoShadowRecv); }
        float NW_NoShade () { return saturate(max(_NoShade, _NW_NoShade)); }

        // 細かいムラ用のノイズ（テクスチャなし）
        float NW_Hash (float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }
        float NW_Noise (float2 p)
        {
            float2 i = floor(p), f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = NW_Hash(i), b = NW_Hash(i + float2(1, 0)), c = NW_Hash(i + float2(0, 1)), d = NW_Hash(i + float2(1, 1));
            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
        }

        // 消える（Dissolve）用のノイズ（0〜1 に広げてある）
        float NW_DissolveNoise (float2 uv)
        {
            float2 p = uv * _DissolveScale;
            float n = NW_Noise(p) * 0.65 + NW_Noise(p * 2.37 + 11.7) * 0.35;
            return saturate((n - 0.2) / 0.6);
        }
        // この値よりノイズが小さい所が消える（1 で全部消える）
        float NW_DissolveCut () { return _Dissolve * 1.02; }

        // アルファ切り抜き（髪など）と、消える（Dissolve）。全パス共通（影・アウトラインも一緒に消える）
        void NW_AlphaClip (float2 uv)
        {
        #if defined(_ALPHATEST_ON)
            float a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a * _BaseColor.a;
            clip(a - _Cutoff);
        #endif
            if (_Dissolve > 0.0001) clip(NW_DissolveNoise(uv) - NW_DissolveCut());
        }

        float3 NW_RgbToHsv (float3 c)
        {
            float4 K = float4(0.0, -1.0 / 3.0, 2.0 / 3.0, -1.0);
            float4 p = lerp(float4(c.bg, K.wz), float4(c.gb, K.xy), step(c.b, c.g));
            float4 q = lerp(float4(p.xyw, c.r), float4(c.r, p.yzx), step(p.x, c.r));
            float d = q.x - min(q.w, q.y);
            return float3(abs(q.z + (q.w - q.y) / (6.0 * d + 1e-5)), d / (q.x + 1e-5), q.x);
        }

        float3 NW_HsvToRgb (float3 c)
        {
            float3 p = abs(frac(c.xxx + float3(1.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0);
            return c.z * lerp(float3(1, 1, 1), saturate(p - 1.0), c.y);
        }

        // 色違い：色相をずらし、鮮やかさ・明るさを変える（同じテクスチャで色違いの敵）
        float3 NW_VariantColor (float3 c)
        {
            if (abs(_HueShift) < 1e-4 && abs(_VariantSaturation - 1.0) < 1e-4 && abs(_VariantBrightness - 1.0) < 1e-4) return c;
            float3 hsv = NW_RgbToHsv(saturate(c));
            hsv.x = frac(hsv.x + _HueShift + 1.0);
            hsv.y = saturate(hsv.y * _VariantSaturation);
            hsv.z *= _VariantBrightness;
            return NW_HsvToRgb(hsv);
        }

        // 発光：テクスチャ × 色（HDR）。脈動 ON なら明るさが周期的に変わる
        float NW_EmissionPulse ()
        {
            if (_EmissionPulseSpeed <= 0.0) return 1.0;
            return lerp(_EmissionPulseMin, 1.0, sin(_Time.y * _EmissionPulseSpeed * 6.2831853) * 0.5 + 0.5);
        }

        float3 NW_Emission (float2 uv, float pulse)
        {
        #if defined(_EMISSION)
            return SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, uv).rgb * _EmissionColor.rgb * pulse;
        #else
            return 0;
        #endif
        }
        ENDHLSL

        // -----------------------------------------------------------------
        // メイン描画
        // -----------------------------------------------------------------
        Pass
        {
            Name "ForwardToon"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _MASKMAP
            #pragma shader_feature_local _RAMPMAP
            #pragma shader_feature_local _FACE_SDF
            #pragma shader_feature_local _DEPTH_RIM
            #pragma shader_feature_local_fragment _THICKNESSMAP
            #pragma shader_feature_local _SKIN_DETAIL
            #pragma shader_feature_local _DETAIL_NORMAL
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _METAL_MATCAP
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _PARALLAXMAP

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv         : TEXCOORD0;   // xy = Base, zw = 毛穴ディテール
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float4 tangentWS  : TEXCOORD3;
                float4 screenPos  : TEXCOORD4;
                float  fogFactor  : TEXCOORD5;
                float4 uvN        : TEXCOORD6;   // xy = ノーマル、zw = ディテールノーマル（それぞれのタイリング）
            };

            Varyings vert (Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                VertexNormalInputs   n = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS   = n.normalWS;
                o.tangentWS  = float4(n.tangentWS, v.tangentOS.w * GetOddNegativeScale());
                o.uv.xy      = TRANSFORM_TEX(v.uv, _BaseMap);
                o.uv.zw      = TRANSFORM_TEX(v.uv, _SkinDetailNormal);
                o.uvN.xy     = TRANSFORM_TEX(v.uv, _NormalMap);
                o.uvN.zw     = TRANSFORM_TEX(v.uv, _DetailNormalMap);
                o.screenPos  = ComputeScreenPos(p.positionCS);
                o.fogFactor  = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            // ---------------------------------------------------------
            //  共通の小関数
            // ---------------------------------------------------------
            float ToonStep (float hl)
            {
                return smoothstep(_ShadowThreshold - _ShadowSoftness, _ShadowThreshold + _ShadowSoftness, hl);
            }

            // アニメ側の拡散：影は黒ではなく彩度を上げた色で落とす
            float3 ShadeDiffuse (float3 albedo, float lit, float rampU, float skin)
            {
            #if defined(_RAMPMAP)
                float3 ramp = SAMPLE_TEXTURE2D(_RampMap, nw_linear_clamp_sampler, float2(rampU, _RampRow)).rgb;
                return albedo * ramp;
            #else
                float3 tint = lerp(_ShadowColor.rgb, _SkinShadowColor.rgb, skin);
                float3 shadowCol = albedo * tint;
                float lum = dot(shadowCol, float3(0.299, 0.587, 0.114));
                shadowCol = max(0, lerp(lum.xxx, shadowCol, _ShadowSaturation));
                return lerp(shadowCol, albedo, lit);
            #endif
            }

            // リアル側の拡散（肌）：RGB ごとに広がり幅 w が違う「回り込み」ライティング。
            // w = 0 で通常のランバート。赤ほど w が大きく、影側へ赤く回り込む（プレインテグレート SSS の近似）
            float3 ScatterDiffuse (float3 ndl, float3 w)
            {
                float3 d = saturate((ndl + w) / (1.0 + w));
                return pow(d, 1.0 + w);
            }

            // 落ち影の縁も赤くにじませる
            float3 ScatterShadow (float shadow, float3 w)
            {
                return pow(max(shadow, 1e-4), 1.0 / (1.0 + w * 3.0));
            }

            // 顔SDF：ライトの水平角度でしきい値を決める
            float FaceLit (float2 uv, float3 L, float soft)
            {
                float3 F = normalize(_FaceForward.xyz);
                float3 R = normalize(_FaceRight.xyz);
                float2 l2 = float2(dot(L, R), dot(L, F));
                float len = length(l2);
                l2 = len > 1e-4 ? l2 / len : float2(0, 1);

                float threshold = 1.0 - (l2.y * 0.5 + 0.5);   // 正面=0 / 真横=0.5 / 真後ろ=1
                bool fromRight = l2.x > 0;
                if (_SDFFlip > 0.5) fromRight = !fromRight;
                float2 sdfUV = fromRight ? float2(1.0 - uv.x, uv.y) : uv;
                float sdf = SAMPLE_TEXTURE2D(_FaceSDF, sampler_FaceSDF, sdfUV).r;
                return smoothstep(threshold - soft, threshold + soft, sdf);
            }

            // GGX（URP と同じ軽量版：D と見え方・フレネルをまとめた近似）
            float GGXSpec (float NdotH, float LdotH, float rough)
            {
                float r2 = rough * rough;
                float d  = NdotH * NdotH * (r2 - 1.0) + 1.0;
                float s  = r2 / ((d * d) * max(0.1, LdotH * LdotH) * (rough * 4.0 + 2.0));
                return min(s, 100.0);
            }

            // 環境反射の明るさ（Karis の近似）
            float3 EnvBRDFApprox (float3 F0, float perceptualRough, float NdotV)
            {
                const float4 c0 = float4(-1, -0.0275, -0.572, 0.022);
                const float4 c1 = float4( 1,  0.0425,  1.04, -0.04);
                float4 r = perceptualRough * c0 + c1;
                float a004 = min(r.x * r.x, exp2(-9.28 * NdotV)) * r.x + r.y;
                float2 AB = float2(-1.04, 1.04) * a004 + r.zw;
                return F0 * AB.x + AB.y;
            }

            // 金属用の「スタジオ環境」：反射プローブが無くても金属に映り込みを作る
            // 上 = 空色、水平線 = 明るい帯、下 = 暗い地面（ザラザラなほど帯が広くぼける）
            float3 StudioEnv (float3 R, float3 Nspec, float perceptualRough)
            {
            #if defined(_METAL_MATCAP)
                float3 nVS = TransformWorldToViewDir(Nspec, true);
                float2 mcUV = nVS.xy * 0.49 + 0.5;
                return SAMPLE_TEXTURE2D_LOD(_MetalMatCap, sampler_MetalMatCap, mcUV, perceptualRough * 6.0).rgb;
            #else
                float y = R.y;
                float w = lerp(0.03, 0.45, perceptualRough);
                float3 sky = lerp(_MetalEnvHorizon.rgb * 0.5, _MetalEnvSky.rgb, smoothstep(0.0, 0.6 + w, y));
                float3 col = y > 0 ? sky : lerp(_MetalEnvGround.rgb * 1.5, _MetalEnvGround.rgb, smoothstep(0.0, 0.5 + w, -y));
                float band = exp(-abs(y - 0.05) / w);
                return col + _MetalEnvHorizon.rgb * band * lerp(1.0, 0.4, perceptualRough);
            #endif
            }

            // ---------------------------------------------------------
            //  表面情報
            // ---------------------------------------------------------
            struct NWSurf
            {
                float3 albedo;
                float3 Ngeo;    // 頂点の法線
                float3 Ndiff;   // ノーマルマップ適用（拡散用）
                float3 Nspec;   // さらに毛穴ディテール（ツヤ用）
                float3 Nr;      // 肌の拡散・赤（大きくぼかす）
                float3 Ngb;     // 肌の拡散・緑青（少しぼかす）
                float3 V;
                float  skin;
                float3 w;       // 散乱の広がり（RGB）
                float  metal;
                float  smooth;
                float  ao;
                float  thin;
                float3 F0;
                float  fabric;  // 布の割合
                float  microK;  // 細かいムラ（ツヤの倍率 0.7〜1.3）
            };

            // ツヤ：肌は二重ローブ（柔らかい広がり＋芯）、それ以外は1ローブ
            float3 SpecularTerm (NWSurf s, float3 L, float NdotL)
            {
                float3 H = SafeNormalize(L + s.V);
                float NdotH = saturate(dot(s.Nspec, H));
                float LdotH = saturate(dot(L, H));

                float pr    = 1.0 - s.smooth;
                float rough = max(pr * pr, 0.002);
                float3 baseSpec = s.F0 * GGXSpec(NdotH, LdotH, rough) * lerp(_SpecularStrength, _MetalSpecular, s.metal);
                baseSpec *= 1.0 - s.fabric * (1.0 - s.metal);   // 布はツヤの代わりに下の光沢

                float prS = 1.0 - saturate(_SkinSmoothness * s.microK);
                float rS  = max(prS * prS, 0.002);
                float lobe = lerp(GGXSpec(NdotH, LdotH, max(rS * 0.75, 0.002)),
                                  GGXSpec(NdotH, LdotH, min(rS * 1.35, 1.0)), 0.15);
                float fres = 0.028 + 0.972 * pow(1.0 - LdotH, 5.0);
                float3 skinSpec = (fres * lobe * _SkinSpecular * s.microK).xxx;
                skinSpec *= lerp(1.0, 0.5, _SkinIllust);   // イラスト風：広いツヤは控えめ、代わりにくっきりしたツヤ（frag）

                // 布の光沢（Charlie シーン）：正面は弱く、輪郭側がふわっと光る
                float NdotV = saturate(dot(s.Nspec, s.V)) + 1e-4;
                float NL = saturate(NdotL);
                float invR = 1.0 / max(_SheenRoughness, 0.1);
                float sin2 = max(1.0 - NdotH * NdotH, 1e-4);
                float sheenD = (2.0 + invR) * pow(sin2, invR * 0.5) / (2.0 * PI);
                float sheenV = 1.0 / (4.0 * (NL + NdotV - NL * NdotV) + 1e-4);
                float3 sheen = lerp(float3(1, 1, 1), s.albedo, 0.5) * _SheenColor.rgb * _SheenStrength
                             * sheenD * sheenV * PI * s.fabric * (1.0 - s.metal) * (1.0 - s.skin);

                float3 spec = (lerp(baseSpec, skinSpec, s.skin) + sheen) * NL;

                // アニメ側：肌以外のハイライトは輪郭をはっきりさせる
                float sl = max(spec.r, max(spec.g, spec.b));
                float3 specToon = spec / max(sl, 1e-4) * smoothstep(0.25, 0.45, sl) * max(sl, 0.6);
                // くっきりした帯はツヤの強い物だけ（中くらいの滑らかさの服が「塗ったプラスチック」に見えないように）
                float anime = (1.0 - _Realism) * (1.0 - s.skin) * (1.0 - s.fabric) * smoothstep(0.55, 0.8, s.smooth);
                return lerp(spec, specToon, anime);
            }

            // 透け（耳・指・鼻先などの逆光）
            float3 Translucency (NWSurf s, float3 L, float3 lightCol)
            {
                float3 Lt = normalize(L + s.Ngeo * _TransDistortion);
                float t = pow(saturate(dot(s.V, -Lt)), _TransPower) * _TransStrength * s.thin * s.skin;
                return t * _SkinScatterColor.rgb * s.albedo * lightCol;
            }

            // 追加ライト（点光源など）：トゥーンとリアルを Realism で混ぜる
            float3 AdditionalLight (Light l, NWSurf s)
            {
                float3 L = l.direction;
                float atten = l.distanceAttenuation;
                float shadow = lerp(1.0, l.shadowAttenuation, NW_ReceiveShadow(_ReceiveShadow));
                float noShade = NW_NoShade();

                float hl = (dot(s.Ndiff, L) * 0.5 + 0.5) * s.ao;
                float3 toon = s.albedo * lerp(ToonStep(hl), 1.0, noShade) * shadow;

                float3 ndl  = float3(dot(s.Nr, L), dot(s.Ngb, L), dot(s.Ngb, L));
                float3 real = s.albedo * lerp(ScatterDiffuse(ndl, s.w), float3(1, 1, 1), noShade) * ScatterShadow(shadow, s.w);

                float3 diffuse = lerp(toon, real, _Realism) * (1.0 - s.metal);
                float3 spec = SpecularTerm(s, L, dot(s.Nspec, L)) * shadow;
                return (diffuse + spec) * l.color * atten + Translucency(s, L, l.color * atten);
            }

            half4 frag (Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float nwHeight = 0.5;   // 高さマップの値（くぼみの影に使う。なければ 0.5）
            #if defined(_PARALLAXMAP)
                // 高さマップ：見る向きに合わせて UV をずらし、凹凸に奥行きを付ける（視差）
                {
                    float3 pN = normalize(i.normalWS);
                    float3 pT = normalize(i.tangentWS.xyz);
                    float3 pB = cross(pN, pT) * i.tangentWS.w;
                    float3 pV = GetWorldSpaceNormalizeViewDir(i.positionWS);
                    float3 vTS = float3(dot(pV, pT), dot(pV, pB), dot(pV, pN));
                    float hgt = SAMPLE_TEXTURE2D(_ParallaxMap, sampler_ParallaxMap, i.uv.xy).r;
                    nwHeight = hgt;
                    float2 pOff = (hgt - 0.5) * _Parallax * vTS.xy / (abs(vTS.z) + 0.42);
                    i.uv  += pOff.xyxy;
                    i.uvN += pOff.xyxy;
                }
            #endif
                float2 uv = i.uv.xy;
                float4 baseTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor;
            #if defined(_ALPHATEST_ON)
                clip(baseTex.a - _Cutoff);
            #endif
                float dissN = NW_DissolveNoise(uv);
                if (_Dissolve > 0.0001) clip(dissN - NW_DissolveCut());

                NWSurf s;
                s.albedo = NW_VariantColor(baseTex.rgb);

                // ---- マスク ----
                s.metal  = _Metallic;
                s.ao     = 1.0;
                s.skin   = _SkinAmount;
                float maskSmooth = 1.0;
            #if defined(_MASKMAP)
                float4 m = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
                s.metal  *= m.r;
                s.ao      = lerp(1.0, m.g, _OcclusionStrength);
                s.ao      = pow(saturate(s.ao), _AOPower);   // 溝の深さ：AO の暗い所をさらに暗く（AO の PNG を暗くするのと同じ）
                s.skin    = max(m.b, _SkinAmount);
                maskSmooth = m.a;
            #endif
                s.smooth = _Smoothness * maskSmooth;

                // ---- 法線 ----
                float3 Ngeo = normalize(i.normalWS);
                Ngeo = IS_FRONT_VFACE(face, true, false) ? Ngeo : -Ngeo;
                float3 T = normalize(i.tangentWS.xyz);
                float3 B = cross(Ngeo, T) * i.tangentWS.w;
                float3 nTS = float3(0, 0, 1);
                float nwCurv = 0.0;   // ノーマルマップから求めた曲がり具合（盛り上がり = +、溝 = -）
            #if defined(_NORMALMAP)
                nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, i.uvN.xy), _NormalScale);
                if (_EdgeHighlight + _GrooveDark > 0.0001)
                {
                    float2 cd = _NormalMap_TexelSize.xy * _EdgeWidth;
                    float nxR = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, i.uvN.xy + float2(cd.x, 0))).x;
                    float nxL = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, i.uvN.xy - float2(cd.x, 0))).x;
                    float nyU = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, i.uvN.xy + float2(0, cd.y))).y;
                    float nyD = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, i.uvN.xy - float2(0, cd.y))).y;
                    nwCurv = ((nxR - nxL) + (nyU - nyD)) * 0.5 * _NormalScale;
                }
            #endif
                float3 nTSmain = nTS;   // デバッグ表示（ノーマルマップそのまま）用
            #if defined(_DETAIL_NORMAL)
                // 布目など繰り返す細かい凹凸（ノーマルマップとは別のタイリング）
                float3 dnTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_DetailNormalMap, sampler_DetailNormalMap, i.uvN.zw), _DetailNormalScale);
                nTS = normalize(float3(nTS.xy + dnTS.xy, nTS.z * dnTS.z));
            #endif
                s.Ngeo  = Ngeo;
                s.Ndiff = normalize(nTS.x * T + nTS.y * B + nTS.z * Ngeo);
                float3 nTSd = nTS;
            #if defined(_SKIN_DETAIL)
                float3 dTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_SkinDetailNormal, sampler_SkinDetailNormal, i.uv.zw), _SkinDetailScale * s.skin);
                nTSd = normalize(float3(nTS.xy + dTS.xy, nTS.z * dTS.z));
            #endif
                s.Nspec = normalize(nTSd.x * T + nTSd.y * B + nTSd.z * Ngeo);
                float blur = _SkinNormalBlur * s.skin;
                s.Nr  = normalize(lerp(s.Ndiff, Ngeo, blur));
                s.Ngb = normalize(lerp(s.Ndiff, Ngeo, blur * 0.35));
                s.V   = GetWorldSpaceNormalizeViewDir(i.positionWS);

                // ---- 曲率（鼻・耳・指など細い所ほど散乱を広く）----
                float curv = length(fwidth(Ngeo)) / max(length(fwidth(i.positionWS)), 1e-5);
                curv = saturate(curv * 0.02);
                float radius = _SkinScatterRadius * lerp(1.0, 0.5 + curv * 1.5, _SkinCurvature);
                s.w = _SkinScatterColor.rgb * radius * s.skin;

                // ---- 薄さ（透け）----
            #if defined(_THICKNESSMAP)
                s.thin = SAMPLE_TEXTURE2D(_ThicknessMap, sampler_ThicknessMap, uv).r;
            #else
                s.thin = saturate(0.25 + curv);
            #endif

                // ---- 質感：布・細かいムラ ----
                s.fabric = _Fabric;
                float mN = NW_Noise(uv * _MicroScale) * 0.65 + NW_Noise(uv * _MicroScale * 2.71 + 17.3) * 0.35;
                s.microK = lerp(1.0, 0.7 + 0.6 * mN, _MicroVariation);
                float mA = NW_Noise(uv * _MicroScale * 0.23 + 5.1);
                s.albedo *= lerp(1.0, 0.94 + 0.12 * mA, _MicroVariation * 0.5);   // 色にもごく弱いムラ
                // イラスト風の肌：輪郭（体の側面）ほど血色を足す
                float edgeK = pow(1.0 - saturate(dot(Ngeo, s.V)), 2.0) * _SkinEdgeBlush * _SkinIllust * s.skin;
                s.albedo *= lerp(float3(1, 1, 1), _SkinBlushColor.rgb, edgeK);

                s.F0 = lerp(float3(0.04, 0.04, 0.04), s.albedo, s.metal);
                // 肌はツヤを肌専用の値で
                s.smooth = lerp(s.smooth, _SkinSmoothness * maskSmooth, s.skin);
                s.smooth = saturate(s.smooth * s.microK);
                // ぬめり（濡れ・スライム）：色を少し濃く、ツヤを強く細かく
                s.albedo *= lerp(1.0, 0.72, _Wetness * (1.0 - s.metal));
                s.smooth = lerp(s.smooth, 0.93, _Wetness);

                // ---- スクリーンスペース AO ----
                float2 suv = GetNormalizedScreenSpaceUV(i.positionCS);
                AmbientOcclusionFactor aoF = GetScreenSpaceAmbientOcclusion(suv);
                float aoInd = min(s.ao, aoF.indirectAmbientOcclusion);

                // ---- メインライト ----
            #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                float4 shadowCoord = i.screenPos;
            #else
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
            #endif
                Light mainLight = GetMainLight(shadowCoord);
                float shadowAtten = lerp(1.0, mainLight.shadowAttenuation, NW_ReceiveShadow(_ReceiveShadow)) * aoF.directAmbientOcclusion;
                float3 L = mainLight.direction;
                float NdotL = dot(s.Ndiff, L);

                // アニメ側
                float3 ndl = float3(dot(s.Nr, L), dot(s.Ngb, L), dot(s.Ngb, L));
            #if defined(_FACE_SDF)
                float toonLit = FaceLit(uv, L, _FaceShadowSoftness) * shadowAtten;
                float rampU   = toonLit;
                float band    = saturate(1.0 - abs(toonLit - 0.5) * 2.0);
                // 顔のリアル側：SDF の境界を赤だけ広くぼかし、形の陰影を少し混ぜる
                float faceR = FaceLit(uv, L, _FaceShadowSoftness + s.w.r * 0.25);
                float faceG = FaceLit(uv, L, _FaceShadowSoftness + s.w.g * 0.25);
                float3 faceSDF = float3(faceR, faceG, faceG);
                float3 faceShape = ScatterDiffuse(float3(dot(Ngeo, L), dot(Ngeo, L), dot(Ngeo, L)), s.w);
                float3 realLit = lerp(faceSDF, faceShape, _FaceRealism) * ScatterShadow(shadowAtten, s.w);
            #else
                float hl      = (NdotL * 0.5 + 0.5) * s.ao;
                float toonLit = ToonStep(hl) * shadowAtten;
                float rampU   = hl * shadowAtten;
                float band    = saturate(1.0 - abs(hl - _ShadowThreshold) / _SSSWidth);
                float3 realLit = ScatterDiffuse(ndl, s.w) * ScatterShadow(shadowAtten, s.w) * lerp(1.0, s.ao, 0.5);
            #endif
                // 陰影なし：常に光が当たっている状態にする（目・口の中・眉など）
                float noShade = NW_NoShade();
                toonLit = lerp(toonLit, 1.0, noShade);
                rampU   = lerp(rampU, 1.0, noShade);
                band   *= 1.0 - noShade;
                realLit = lerp(realLit, float3(1, 1, 1), noShade);

                // イラスト風の肌：影を暗くせず、赤み（肌の影の色）に寄せて明るく
                float liftK = _SkinShadowLift * _SkinIllust * s.skin;
                float3 rosyFloor = _SkinShadowColor.rgb * 0.55;
                realLit = lerp(realLit, rosyFloor + (1.0 - rosyFloor) * realLit, liftK);

                float3 toonDiffuse = ShadeDiffuse(s.albedo, toonLit, rampU, s.skin)
                                   + s.albedo * _SSSColor.rgb * band * s.skin * _SSSStrength;   // 境界の赤み
                float3 realDiffuse = s.albedo * realLit;
                // 金属は拡散を持たない（色は映り込みとハイライトで出す）
                float3 diffuse = lerp(toonDiffuse, realDiffuse, _Realism) * mainLight.color * (1.0 - s.metal);

                float litS = lerp(toonLit, realLit.g, _Realism);   // ツヤ・リム用の明るさ

                // ---- ツヤ ----
                float3 spec = SpecularTerm(s, L, dot(s.Nspec, L)) * mainLight.color
                            * lerp(toonLit, saturate(shadowAtten), _Realism);

                // ---- イラスト風の肌：白くくっきりした濡れたツヤ ----
                float illK = _SkinIllust * s.skin * (1.0 - noShade);
                if (illK > 0.001)
                {
                    // カメラの左上手前から来る光（影側でもツヤが見える）とメインライトを混ぜる
                    float3 Lview = normalize(mul((float3x3)UNITY_MATRIX_I_V, float3(-0.35, 0.6, 1.0)));
                    float3 Lg = normalize(lerp(L, Lview, _SkinGlossViewLight));
                    float3 Hg = normalize(Lg + s.V);
                    float nh = saturate(dot(s.Nspec, Hg));
                    float th = cos(radians(lerp(2.0, 18.0, _SkinGlossSize)));
                    float span = 1.0 - th;
                    // 形を崩して濡れたような筋に
                    float glossBr = NW_Noise(uv * _MicroScale * float2(0.5, 2.2)) * 0.7 + NW_Noise(uv * _MicroScale * 1.7 + 3.3) * 0.3;
                    nh += (glossBr - 0.5) * span * 1.4 * _SkinGlossBreakup;
                    float glossW = span * lerp(0.6, 0.06, _SkinGlossSharp);
                    float glossA = smoothstep(th - glossW, th + glossW, nh);
                    float glossVis = lerp(saturate(dot(s.Ngeo, L)) * saturate(shadowAtten), 1.0, _SkinGlossViewLight);
                    float3 glossCol = lerp(mainLight.color, float3(1, 1, 1), _SkinGlossViewLight);
                    spec += glossA * glossVis * glossCol * _SkinGlossIntensity * illK;
                }

                // ---- 環境反射 ----
                float pr = 1.0 - s.smooth;
                float3 F0e = lerp(s.F0, float3(0.028, 0.028, 0.028), s.skin);
                float NdotV = saturate(dot(s.Nspec, s.V));
                float3 R = reflect(-s.V, s.Nspec);
                float3 probe = GlossyEnvironmentReflection(R, i.positionWS, pr, aoInd, suv);
                // 金属：スタジオ環境を混ぜ、影側を暗くしてメリハリを付ける
                float3 envCol = lerp(probe, lerp(probe, StudioEnv(R, s.Nspec, pr) * aoInd, _MetalFakeEnv), s.metal);
                float3 env = envCol * EnvBRDFApprox(F0e, pr, NdotV) * _EnvReflection
                           * lerp(1.0, 0.2, s.fabric * (1.0 - s.metal))
                           * lerp(1.0, _SkinSpecular, s.skin) * lerp(1.0, _MetalReflection, s.metal);
                float metalLit = saturate(dot(s.Nspec, L) * 0.5 + 0.5) * lerp(1.0, shadowAtten, 0.7);
                env *= lerp(1.0, lerp(0.3, 1.0, metalLit), _MetalContrast * s.metal);
                // アニメ側：金属の映り込みを明暗2段に寄せる
                float envL = dot(env, float3(0.299, 0.587, 0.114));
                float3 envToon = env * (0.55 + 0.9 * smoothstep(0.25, 0.4, envL / (envL + 0.35)));
                env = lerp(env, envToon, (1.0 - _Realism) * s.metal);
                env *= 1.0 + _Wetness * 0.6;   // 濡れている所は映り込みも強く

                // ---- 玉虫色（甲殻・うろこ）：見る角度でツヤの色が変わる ----
                if (_Iridescence > 0.0001)
                {
                    float ph = (1.0 - NdotV) * _IridescenceScale + _IridescenceShift;
                    float3 irid = 0.5 + 0.5 * cos(6.2831853 * (ph + float3(0.0, 0.33, 0.67)));
                    float3 iridK = lerp(float3(1, 1, 1), irid * 1.8, _Iridescence);
                    spec *= iridK;
                    env  *= iridK;
                    diffuse *= lerp(float3(1, 1, 1), irid * 0.5 + 0.75, _Iridescence * 0.3);
                }

                // ---- 環境光（肌は法線をぼかし、AO を赤く）----
                float3 Namb = normalize(lerp(s.Ndiff, Ngeo, blur));
                float3 aoCol = lerp(aoInd.xxx, lerp(_SkinAOColor.rgb, float3(1, 1, 1), aoInd), s.skin);
                float3 ambient = SampleSH(Namb) * s.albedo * aoCol * _AmbientStrength * (1.0 - s.metal);

                // ---- 凹凸の強調：影・環境光の中でも凹凸が見えるように、ノーマルマップの傾きで明暗を付ける ----
                // （環境光はノーマルマップにほとんど反応しないので、暗いシーンでは鱗などが平らに見える対策）
                if (_BumpBoost > 0.0001)
                {
                    float3 upW = float3(0, 1, 0);
                    float dl = (dot(s.Ndiff, L) - dot(Ngeo, L)) * 0.6 + (dot(s.Ndiff, upW) - dot(Ngeo, upW)) * 0.4;
                    float tilt = 1.0 - saturate(dot(s.Ndiff, Ngeo));
                    float relief = saturate(1.0 + dl * 1.5 * _BumpBoost) * (1.0 - saturate(tilt * 2.0) * 0.35 * _BumpBoost);
                    relief = max(relief, 0.15);
                    diffuse *= lerp(1.0, relief, 0.5);
                    ambient *= relief;
                }

                // ---- 鱗の縁を明るく、溝を暗く（ZBrush のキャビティのような締まり）。縁にだけ少しツヤ ----
                {
                    float ridge  = saturate(nwCurv * 2.0);
                    float groove = saturate(-nwCurv * 2.0);
                    float edgeMul = max(1.0 + _EdgeHighlight * ridge * 0.6 - (_EdgeHighlight * 0.5 + _GrooveDark) * groove, 0.0);
                    diffuse *= edgeMul;
                    ambient *= edgeMul;
                    spec    *= (1.0 + _EdgeHighlight * ridge) * saturate(1.0 - _GrooveDark * groove);   // 溝の中はツヤも消す
                    env     *= saturate(1.0 - _GrooveDark * groove);
                }
                // ---- マイクロシャドウ：AO の暗い所（溝の奥）は直接光も届かない ----
                {
                    float micro = saturate(abs(dot(s.Ndiff, L)) + 2.0 * s.ao * s.ao - 1.0);
                    diffuse *= lerp(1.0, micro, _MicroShadow);
                    spec    *= lerp(1.0, micro, _MicroShadow);
                }
                // ---- 硬いツヤ：粗さ（テクスチャ）とは別に、乾いた鱗・甲殻の控えめなツヤを足す ----
                // 粗さが高い（マット）だけだと布・ぬいぐるみのように見えるため。盛り上がりで強く、溝では消える
                if (_HardSheen > 0.0001)
                {
                    float3 Hh = normalize(L + s.V);
                    float nh = saturate(dot(s.Nspec, Hh));
                    float ar = (1.0 - _HardSheenSmooth) * 0.9 + 0.08;
                    float a2 = ar * ar * ar * ar;
                    float dd = nh * nh * (a2 - 1.0) + 1.0;
                    float D = a2 / (3.14159265 * dd * dd);
                    float ndlS = saturate(dot(s.Nspec, L));
                    float fres = 0.04 + 0.96 * pow(1.0 - saturate(dot(s.Nspec, s.V)), 5.0);
                    float mask = s.ao * s.ao * (1.0 + saturate(nwCurv * 2.0)) * (1.0 - s.metal);
                    spec += mainLight.color * shadowAtten * (D * ndlS * min(fres * 6.0, 1.0) * 0.4 * _HardSheen * mask);
                    env  += env * _HardSheen * 0.5 * mask;
                }

                // ---- リアル調整（MHW のような質感。リアル度が高いほど効く）----
                {
                    // くぼみの影：AO と高さ（低い所ほど暗い）から細かい陰影
                    float cav = s.ao * lerp(0.55, 1.0, saturate(nwHeight * 1.6));
                    float cavK = saturate(_Cavity * _Realism);
                    float3 cavMul = lerp(1.0, cav * cav, min(cavK, 1.0)) * lerp(1.0, cav, saturate(_Cavity - 1.0) * _Realism)
                                  * lerp(1.0, cav * cav, saturate(_Cavity - 2.0) * _Realism);
                    diffuse *= cavMul;
                    ambient *= cavMul;
                    // ツヤの遮蔽：くぼみには映り込み・ハイライトが入らない
                    float specOcc = saturate(cav * aoInd * 1.15);
                    spec *= lerp(1.0, specOcc, _SpecOcclusion);
                    env  *= lerp(1.0, specOcc * specOcc, _SpecOcclusion);
                    // リアルのツヤの強さ
                    float rs = lerp(1.0, _RealSpecular, _Realism);
                    spec *= rs;
                    env  *= rs;
                    // 影の深さ：環境光を減らして暗い所を締める
                    ambient *= 1.0 - _RealShadowDepth * 0.7 * _Realism;
                }

                // ---- うぶ毛（輪郭がふわっと明るい）----
                float fz = pow(1.0 - saturate(dot(Ngeo, s.V)), _FuzzPower) * _FuzzStrength * s.skin;
                float3 fuzzLight = mainLight.color * saturate(dot(Ngeo, L) * 0.5 + 0.5) * shadowAtten + SampleSH(Ngeo);
                float3 fuzz = fz * _FuzzColor.rgb * s.albedo * fuzzLight;

                // ---- 透け ----
                float3 trans = Translucency(s, L, mainLight.color * lerp(1.0, shadowAtten, 0.5));

                // ---- 追加ライト ----
                float3 addCol = 0;
            #if defined(_ADDITIONAL_LIGHTS) || defined(_FORWARD_PLUS)
                uint pixelLightCount = GetAdditionalLightsCount();
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalizedScreenSpaceUV = suv;
                #if USE_FORWARD_PLUS
                for (uint li = 0; li < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); li++)
                {
                    Light dl = GetAdditionalLight(li, i.positionWS, half4(1, 1, 1, 1));
                    addCol += AdditionalLight(dl, s);
                }
                #endif
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light al = GetAdditionalLight(lightIndex, i.positionWS, half4(1, 1, 1, 1));
                    addCol += AdditionalLight(al, s);
                LIGHT_LOOP_END
            #endif

                // ---- リム ----
                float rim;
            #if defined(_DEPTH_RIM)
                float selfDepth = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                float3 nVS = TransformWorldToViewNormal(Ngeo, true);
                float2 off = nVS.xy * (_RimWidth * 0.002) / max(selfDepth, 0.3);
                off.x *= _ScaledScreenParams.y / _ScaledScreenParams.x;
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(suv + off), _ZBufferParams);
                rim = step(_RimThreshold, sceneDepth - selfDepth);
            #else
                rim = pow(1.0 - saturate(dot(Ngeo, s.V)), _RimFresnelPower) * saturate(_RimWidth * 0.5);
            #endif
                float rimSide = lerp(1.0, saturate(dot(Ngeo, L) * 0.5 + 0.5), _RimLightSide);
                float3 rimCol = rim * rimSide * _RimColor.rgb * _RimStrength
                              * lerp(float3(1, 1, 1), s.albedo + 0.3, 0.5) * mainLight.color;

                // ---- デバッグ表示 ----
                if (_DebugView > 0.5)
                {
                    float3 dbg = 0;
                    if      (_DebugView < 1.5) dbg = litS.xxx;
                    else if (_DebugView < 2.5) dbg = s.Nspec * 0.5 + 0.5;
                    else if (_DebugView < 3.5) dbg = s.metal.xxx;
                    else if (_DebugView < 4.5) dbg = (s.ao * aoInd).xxx;
                    else if (_DebugView < 5.5) dbg = s.skin.xxx;
                    else if (_DebugView < 6.5) dbg = s.smooth.xxx;
                    else if (_DebugView < 7.5) dbg = curv.xxx;
                    else if (_DebugView < 8.5) dbg = s.thin.xxx;
                    else if (_DebugView < 9.5) dbg = realLit;
                    else if (_DebugView < 10.5)
                    {
                        // ノーマルマップの色をそのまま（Painter の Normal 表示と同じ見え方）
                        dbg = pow(saturate(nTSmain * 0.5 + 0.5), 2.2);
                    }
                    else
                    {
                        // UV チェッカー：マス目が伸びている所＝UV が潰れている所。赤＝UV が 0〜1 の外
                        float2 cuv = i.uvN.xy;
                        float c = fmod(floor(cuv.x * 16.0) + floor(cuv.y * 16.0), 2.0);
                        c = abs(c);
                        dbg = lerp(0.08, 0.7, c).xxx;
                        if (any(cuv < 0.0) || any(cuv > 1.0)) dbg *= float3(1.0, 0.25, 0.25);
                    }
                    return half4(dbg, 1);
                }

                // 布の光沢（環境光の分）：輪郭側がやわらかく明るい
                float3 fabricAmb = SampleSH(Ngeo) * lerp(float3(1, 1, 1), s.albedo, 0.5) * _SheenColor.rgb * _SheenStrength
                                 * pow(1.0 - NdotV, 4.0) * 0.5 * s.fabric * (1.0 - s.metal) * aoInd;

                float3 color = diffuse + spec + env + ambient + fabricAmb + fuzz + trans + addCol + rimCol;
                // 仕上げ（リアル側）：彩度とコントラスト（中間の明るさ 0.18 を中心に）
                {
                    float lum = dot(color, float3(0.2126, 0.7152, 0.0722));
                    float3 graded = lerp(lum.xxx, color, _RealSaturation);
                    graded = 0.18 * pow(max(graded, 0.0) / 0.18, _RealContrast);
                    color = lerp(color, graded, _Realism);
                }
                color += NW_Emission(uv, NW_EmissionPulse());   // 発光（影・ライトの影響を受けない）

                // ---- 内側の光（霊体・魔物の輪郭が光る。ライトの影響を受けない）----
                float edgeV = 1.0 - saturate(dot(Ngeo, s.V));
                color += pow(edgeV, _InnerGlowPower) * _InnerGlow * _InnerGlowColor.rgb * NW_EmissionPulse();
                // ---- 被弾フラッシュ（NW_Enemy が当たった瞬間に 1 にして戻す）。輪郭ほど強く ----
                color = lerp(color, _HitFlashColor.rgb, saturate(_HitFlash) * lerp(0.65, 1.0, edgeV));
                // ---- 消える縁の光 ----
                if (_Dissolve > 0.0001)
                    color += _DissolveEdgeColor.rgb * (1.0 - smoothstep(0.0, max(_DissolveEdge, 1e-4), dissN - NW_DissolveCut()));
                color = MixFog(color, i.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }

        // -----------------------------------------------------------------
        // アウトライン（背面法線押し出し）
        // -----------------------------------------------------------------
        Pass
        {
            Name "Outline"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vertOutline
            #pragma fragment fragOutline
            #pragma shader_feature_local_vertex _OUTLINE_VCOLOR
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_fog

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float  fogFactor  : TEXCOORD1;
            };

            Varyings vertOutline (Attributes v)
            {
                Varyings o;
            #if defined(_OUTLINE_VCOLOR)
                float3 nOS = normalize(v.color.rgb * 2.0 - 1.0);   // 焼いたスムーズ法線
            #else
                float3 nOS = v.normalOS;
            #endif
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 nWS   = normalize(TransformObjectToWorldNormal(nOS));

                float dist = max(distance(posWS, _WorldSpaceCameraPos), 0.3);
                float fade = 1.0 - smoothstep(_OutlineFadeStart, _OutlineFadeEnd, dist);
                posWS += nWS * (_OutlineWidth * 0.001 * dist * fade);

                o.positionCS = TransformWorldToHClip(posWS);
            #if UNITY_REVERSED_Z
                o.positionCS.z -= _OutlineZOffset * 0.001 * o.positionCS.w;
            #else
                o.positionCS.z += _OutlineZOffset * 0.001 * o.positionCS.w;
            #endif
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            // ベース色から線の色を作る：暗く・鮮やかに。色の無い所（白・灰・黒）は Tint の色味を足す
            float3 NW_AutoOutline (float3 baseCol)
            {
                float3 hsv = NW_RgbToHsv(saturate(baseCol));
                float sat0 = hsv.y;
                hsv.y = saturate(hsv.y * _OutlineSaturation + 0.1 * (_OutlineSaturation - 1.0) * step(0.05, hsv.y));
                hsv.z *= 1.0 - _OutlineDarken;
                float3 col = NW_HsvToRgb(hsv);
                float tmax = max(_OutlineColor.r, max(_OutlineColor.g, _OutlineColor.b));
                float3 tintHue = _OutlineColor.rgb / max(tmax, 1e-3);
                return col * lerp(float3(1, 1, 1), tintHue, (1.0 - saturate(sat0 * 4.0)) * _OutlineTintGray);
            }

            half4 fragOutline (Varyings i) : SV_Target
            {
                NW_AlphaClip(i.uv);
                // 細かい模様で線の色がちらつかないよう、少しぼかした色を使う
                float3 baseCol = NW_VariantColor(SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, i.uv, 2.0).rgb * _BaseColor.rgb);
                Light mainLight = GetMainLight();
                float3 manual = baseCol * _OutlineColor.rgb;
                float3 col = lerp(manual, NW_AutoOutline(baseCol), _OutlineAuto)
                           * lerp(float3(1, 1, 1), mainLight.color, _OutlineLightInfluence);
                col = lerp(col, _HitFlashColor.rgb, saturate(_HitFlash) * 0.8);   // 被弾フラッシュは線も光らせる
                col = MixFog(col, i.fogFactor);
                return half4(col, 1);
            }
            ENDHLSL
        }

        // -----------------------------------------------------------------
        // 影を落とす
        // -----------------------------------------------------------------
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings   { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vertShadow (Attributes v)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 nWS   = TransformObjectToWorldNormal(v.normalOS);
            #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 L = normalize(_LightPosition - posWS);
            #else
                float3 L = _LightDirection;
            #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(posWS, nWS, L));
            #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
            #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                o.positionCS = cs;
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 fragShadow (Varyings i) : SV_Target { NW_AlphaClip(i.uv); return 0; }
            ENDHLSL
        }

        // -----------------------------------------------------------------
        // 深度（Depth Rim / SSAO 用）
        // -----------------------------------------------------------------
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #pragma shader_feature_local_fragment _ALPHATEST_ON

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings   { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vertDepth (Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 fragDepth (Varyings i) : SV_Target { NW_AlphaClip(i.uv); return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vertDN
            #pragma fragment fragDN
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings   { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; };

            Varyings vertDN (Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS   = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 fragDN (Varyings i) : SV_Target
            {
                NW_AlphaClip(i.uv);
                float3 n = normalize(i.normalWS);
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = PackNormalOctQuadEncode(n);
                float2 r = saturate(oct * 0.5 + 0.5);
                return half4(PackFloat2To888(r), 0);
            #else
                return half4(n, 0);
            #endif
            }
            ENDHLSL
        }
    }

    CustomEditor "NW_ToonMonsterGUI"
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
