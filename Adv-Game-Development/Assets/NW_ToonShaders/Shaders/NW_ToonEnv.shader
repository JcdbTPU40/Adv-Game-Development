// =====================================================================
//  NW_ToonEnv.shader
//  環境（背景・地形・建物・小物）用セミリアル・トゥーン（リアル 8 : アニメ 2）
//  Unity 6 (6000.0) / URP（PC_RPAsset）/ Forward・Forward+ 両対応
//
//  ・中身は PBR（Lit と同じ考え方）で、そこへ「アニメ度」ぶんだけ
//    トゥーンの影の境界・色付きの影・輪郭のはっきりしたハイライトを混ぜる
//  ・Realism（リアル度）：初期値 0.8。マスクB で場所ごとにアニメ度を弱められる（黒=リアルのみ）
//  ・マスク：R=金属度 G=AO B=アニメ度 A=滑らかさ（マスク使用時 Metallic/Smoothness は乗算）
//  ・ライトマップ（ベイク）・シャドウマスク・ライトプローブ・反射プローブ・SSAO・フォグ・GPU インスタンシング対応
//  ・影を入れない：マテリアルの「Cast Shadows / Receive Cast Shadow / No Shading」、
//    またはメッシュに NW_NoShadow を付ける（同じマテリアルでもメッシュごとに切れる）
//  ・草や葉は「Alpha Clip」と「Cull = Off」（両面）にする
//  ・テクスチャを入れると自動ON：Normal / Mask / Emission（Editor_NW_ToonShaderGUI.cs が処理）
// =====================================================================
Shader "NW/ToonEnv"
{
    Properties
    {
        [Header(Style)]
        _Realism ("Realism (0 Anime - 1 Real)", Range(0, 1)) = 0.8

        [Header(Base)]
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clip (Foliage)", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2

        [Header(Normal)]
        [Normal] _NormalMap ("Normal Map", 2D) = "bump" {}
        _NormalScale ("Normal Scale", Range(0, 2)) = 1
        [Normal] _DetailNormalMap ("Detail Normal (tiling)", 2D) = "bump" {}
        _DetailNormalScale ("Detail Normal Scale", Range(0, 2)) = 0.5

        [Header(Mask   R Metal   G AO   B Anime   A Smooth)]
        [NoScaleOffset] _MaskMap ("Mask Map", 2D) = "white" {}
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.3
        _OcclusionStrength ("AO Strength", Range(0, 1)) = 1

        [Header(Emission)]
        [NoScaleOffset] _EmissionMap ("Emission Map", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
        _EmissionPulseSpeed ("Emission Pulse Speed (0 = off)", Range(0, 10)) = 0
        _EmissionPulseMin ("Emission Pulse Min", Range(0, 1)) = 0.3

        [Header(Toon)]
        _ShadowThreshold ("Shadow Threshold", Range(0, 1)) = 0.5
        _ShadowSoftness ("Shadow Softness", Range(0.001, 0.5)) = 0.12
        _ShadowColor ("Shadow Tint", Color) = (0.62, 0.66, 0.82, 1)
        _ShadowSaturation ("Shadow Saturation", Range(0, 2)) = 1.2
        _CastShadowEdge ("Cast Shadow Edge Sharpness", Range(0, 1)) = 0.5
        _GITint ("Tint Ambient with Shadow Color", Range(0, 1)) = 0.5
        _SpecToon ("Toon Highlight", Range(0, 1)) = 1
        _Saturation ("Saturation", Range(0, 2)) = 1.05

        [Header(Specular and Ambient)]
        _SpecularStrength ("Specular Strength", Range(0, 4)) = 1
        _EnvReflection ("Env Reflection", Range(0, 2)) = 1
        _AmbientStrength ("Ambient (GI) Strength", Range(0, 2)) = 1

        [Header(Rim)]
        _RimColor ("Rim Color", Color) = (1, 1, 1, 1)
        _RimStrength ("Rim Strength", Range(0, 2)) = 0
        _RimPower ("Rim Power", Range(0.5, 10)) = 4

        [Header(Shadow)]
        _ReceiveShadow ("Receive Cast Shadow", Range(0, 1)) = 1
        [ToggleUI] _CastShadows ("Cast Shadows", Float) = 1
        _NoShade ("No Shading Amount (1 = always lit)", Range(0, 1)) = 0
        [HideInInspector] _NW_NoShadowRecv ("NW_NoShadow Receive Off", Float) = 0
        [HideInInspector] _NW_NoShade ("NW_NoShadow Shade Off", Float) = 0

        [Header(Debug)]
        [Enum(Off,0,LitMask,1,Normal,2,Metallic,3,AO,4,AnimeAmount,5,Smoothness,6,GI,7)] _DebugView ("Debug View", Float) = 0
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
            float4 _EmissionColor;
            float  _EmissionPulseSpeed;
            float  _EmissionPulseMin;
            float  _ShadowThreshold;
            float  _ShadowSoftness;
            float4 _ShadowColor;
            float  _ShadowSaturation;
            float  _CastShadowEdge;
            float  _GITint;
            float  _SpecToon;
            float  _Saturation;
            float  _SpecularStrength;
            float  _EnvReflection;
            float  _AmbientStrength;
            float4 _RimColor;
            float  _RimStrength;
            float  _RimPower;
            float  _ReceiveShadow;
            float  _CastShadows;
            float  _NoShade;
            float  _NW_NoShadowRecv;
            float  _NW_NoShade;
            float  _DebugView;
        CBUFFER_END

        TEXTURE2D(_BaseMap);     SAMPLER(sampler_BaseMap);
        TEXTURE2D(_NormalMap);   SAMPLER(sampler_NormalMap);
        TEXTURE2D(_DetailNormalMap); SAMPLER(sampler_DetailNormalMap);
        TEXTURE2D(_MaskMap);     SAMPLER(sampler_MaskMap);
        TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);

        void NW_AlphaClip (float2 uv)
        {
        #if defined(_ALPHATEST_ON)
            float a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a * _BaseColor.a;
            clip(a - _Cutoff);
        #endif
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

        // 影を入れない（マテリアルの設定 ＋ NW_NoShadow がメッシュごとに渡す値）
        float NW_ReceiveShadow (float materialValue) { return materialValue * (1.0 - _NW_NoShadowRecv); }
        float NW_NoShade () { return saturate(max(_NoShade, _NW_NoShade)); }
        ENDHLSL

        // -----------------------------------------------------------------
        // メイン描画
        // -----------------------------------------------------------------
        Pass
        {
            Name "ForwardToonEnv"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _DETAIL_NORMAL
            #pragma shader_feature_local_fragment _MASKMAP
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _ALPHATEST_ON

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                float2 uvLM       : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float2 lmUV       : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                float3 normalWS   : TEXCOORD3;
                float4 tangentWS  : TEXCOORD4;
                float4 screenPos  : TEXCOORD5;
                float  fogFactor  : TEXCOORD6;
                float4 uvN        : TEXCOORD7;   // xy = ノーマル、zw = ディテールノーマル
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert (Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                VertexNormalInputs   n = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS   = n.normalWS;
                o.tangentWS  = float4(n.tangentWS, v.tangentOS.w * GetOddNegativeScale());
                o.uv         = TRANSFORM_TEX(v.uv, _BaseMap);
                o.uvN.xy     = TRANSFORM_TEX(v.uv, _NormalMap);
                o.uvN.zw     = TRANSFORM_TEX(v.uv, _DetailNormalMap);
                o.lmUV       = v.uvLM * unity_LightmapST.xy + unity_LightmapST.zw;
                o.screenPos  = ComputeScreenPos(p.positionCS);
                o.fogFactor  = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            float GGXSpec (float NdotH, float LdotH, float rough)
            {
                float r2 = rough * rough;
                float d  = NdotH * NdotH * (r2 - 1.0) + 1.0;
                float s  = r2 / ((d * d) * max(0.1, LdotH * LdotH) * (rough * 4.0 + 2.0));
                return min(s, 100.0);
            }

            float3 EnvBRDFApprox (float3 F0, float perceptualRough, float NdotV)
            {
                const float4 c0 = float4(-1, -0.0275, -0.572, 0.022);
                const float4 c1 = float4( 1,  0.0425,  1.04, -0.04);
                float4 r = perceptualRough * c0 + c1;
                float a004 = min(r.x * r.x, exp2(-9.28 * NdotV)) * r.x + r.y;
                float2 AB = float2(-1.04, 1.04) * a004 + r.zw;
                return F0 * AB.x + AB.y;
            }

            // 1 つのライトの寄与：リアル（PBR）とアニメ（段影＋色影）を anime の割合で混ぜる
            float3 LightToon (float3 albedo, float3 shadowCol, float3 F0, float3 N, float3 V, float3 L,
                              float3 lightCol, float shadow, float rough, float metal, float anime)
            {
                float NdotL = dot(N, L);
                float noShade = NW_NoShade();

                float realLit = lerp(saturate(NdotL), 1.0, noShade) * shadow;
                float hl = NdotL * 0.5 + 0.5;
                float edge = lerp(0.5, 0.02, _CastShadowEdge);
                float toonShadow = smoothstep(0.5 - edge, 0.5 + edge, shadow);
                float toonLit = lerp(smoothstep(_ShadowThreshold - _ShadowSoftness, _ShadowThreshold + _ShadowSoftness, hl), 1.0, noShade) * toonShadow;

                float3 realDiff = albedo * realLit;
                float3 toonDiff = lerp(shadowCol, albedo, toonLit);
                float3 diffuse  = lerp(realDiff, toonDiff, anime) * (1.0 - metal);

                float3 H = SafeNormalize(L + V);
                float3 spec = F0 * GGXSpec(saturate(dot(N, H)), saturate(dot(L, H)), rough) * _SpecularStrength * realLit;
                float sl = max(spec.r, max(spec.g, spec.b));
                float3 specToon = spec / max(sl, 1e-4) * smoothstep(0.25, 0.45, sl) * max(sl, 0.6);
                spec = lerp(spec, specToon, anime * _SpecToon);

                return (diffuse + spec) * lightCol;
            }

            half4 frag (Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float2 uv = i.uv;
                float4 baseTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor;
            #if defined(_ALPHATEST_ON)
                clip(baseTex.a - _Cutoff);
            #endif
                float3 albedo = baseTex.rgb;

                // ---- マスク ----
                float metal  = _Metallic;
                float ao     = 1.0;
                float animeMask = 1.0;
                float smooth = _Smoothness;
            #if defined(_MASKMAP)
                float4 m = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
                metal    *= m.r;
                ao        = lerp(1.0, m.g, _OcclusionStrength);
                animeMask = m.b;
                smooth   *= m.a;
            #endif
                float anime = (1.0 - _Realism) * animeMask;

                // ---- 法線（両面のときは裏面で反転）----
                float3 N = normalize(i.normalWS);
                N = IS_FRONT_VFACE(face, true, false) ? N : -N;
            #if defined(_NORMALMAP) || defined(_DETAIL_NORMAL)
                float3 nTS = float3(0, 0, 1);
                #if defined(_NORMALMAP)
                nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, i.uvN.xy), _NormalScale);
                #endif
                #if defined(_DETAIL_NORMAL)
                float3 dnTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_DetailNormalMap, sampler_DetailNormalMap, i.uvN.zw), _DetailNormalScale);
                nTS = normalize(float3(nTS.xy + dnTS.xy, nTS.z * dnTS.z));
                #endif
                float3 T = normalize(i.tangentWS.xyz);
                float3 B = cross(N, T) * i.tangentWS.w;
                N = normalize(nTS.x * T + nTS.y * B + nTS.z * N);
            #endif
                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);

                float pr    = 1.0 - smooth;
                float rough = max(pr * pr, 0.002);
                float3 F0   = lerp(float3(0.04, 0.04, 0.04), albedo, metal);

                // アニメ影の色（彩度を上げた色付きの影）
                float3 shadowCol = albedo * _ShadowColor.rgb;
                float lum = dot(shadowCol, float3(0.299, 0.587, 0.114));
                shadowCol = max(0, lerp(lum.xxx, shadowCol, _ShadowSaturation));

                // ---- GI（ライトマップ or ライトプローブ）とシャドウマスク ----
                float2 suv = GetNormalizedScreenSpaceUV(i.positionCS);
                AmbientOcclusionFactor aoF = GetScreenSpaceAmbientOcclusion(suv);
                float aoInd = min(ao, aoF.indirectAmbientOcclusion);

            #if defined(LIGHTMAP_ON)
                half3 bakedGI = SampleLightmap(i.lmUV, N);
            #else
                half3 bakedGI = SampleSH(N);
            #endif
                half4 shadowMask = SAMPLE_SHADOWMASK(i.lmUV);

            #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                float4 shadowCoord = i.screenPos;
            #else
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
            #endif
                Light mainLight = GetMainLight(shadowCoord, i.positionWS, shadowMask);
                MixRealtimeAndBakedGI(mainLight, N, bakedGI);

                // ---- 直接光 ----
                float recv = NW_ReceiveShadow(_ReceiveShadow);
                float mainShadow = lerp(1.0, mainLight.shadowAttenuation, recv) * mainLight.distanceAttenuation * aoF.directAmbientOcclusion;
                float3 color = LightToon(albedo, shadowCol, F0, N, V, mainLight.direction, mainLight.color,
                                         mainShadow, rough, metal, anime);

                float3 addCol = 0;
            #if defined(_ADDITIONAL_LIGHTS) || defined(_FORWARD_PLUS)
                uint pixelLightCount = GetAdditionalLightsCount();
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalizedScreenSpaceUV = suv;
                #if USE_FORWARD_PLUS
                for (uint li = 0; li < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); li++)
                {
                    Light dl = GetAdditionalLight(li, i.positionWS, shadowMask);
                    addCol += LightToon(albedo, shadowCol, F0, N, V, dl.direction, dl.color,
                                        lerp(1.0, dl.shadowAttenuation, recv) * dl.distanceAttenuation, rough, metal, anime);
                }
                #endif
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light al = GetAdditionalLight(lightIndex, i.positionWS, shadowMask);
                    // 点光源はアニメ側の「影色の持ち上げ」を距離で減衰させる
                    float att = al.distanceAttenuation;
                    addCol += LightToon(albedo, shadowCol * att, F0, N, V, al.direction, al.color,
                                        lerp(1.0, al.shadowAttenuation, recv) * att, rough, metal, anime);
                LIGHT_LOOP_END
            #endif
                color += addCol;

                // ---- 間接光 ----
                float3 tint = _ShadowColor.rgb / max(dot(_ShadowColor.rgb, float3(0.3333, 0.3333, 0.3333)), 1e-3);
                float3 giTint = lerp(float3(1, 1, 1), tint, _GITint * anime);
                float3 indirectDiffuse = bakedGI * albedo * (1.0 - metal) * aoInd * giTint * _AmbientStrength;
                float NdotV = saturate(dot(N, V));
                float3 R = reflect(-V, N);
                float3 indirectSpec = GlossyEnvironmentReflection(R, i.positionWS, pr, aoInd, suv)
                                    * EnvBRDFApprox(F0, pr, NdotV) * _EnvReflection;
                color += indirectDiffuse + indirectSpec;

                // ---- リム（初期値 0）----
                float rim = pow(1.0 - NdotV, _RimPower) * _RimStrength * saturate(dot(N, mainLight.direction) * 0.5 + 0.5);
                color += rim * _RimColor.rgb * mainLight.color * (albedo + 0.2);

                color += NW_Emission(uv, NW_EmissionPulse());

                // ---- 彩度 ----
                float cl = dot(color, float3(0.299, 0.587, 0.114));
                color = max(0, lerp(cl.xxx, color, _Saturation));

                if (_DebugView > 0.5)
                {
                    float3 dbg = 0;
                    if      (_DebugView < 1.5) dbg = (saturate(dot(N, mainLight.direction)) * mainShadow).xxx;
                    else if (_DebugView < 2.5) dbg = N * 0.5 + 0.5;
                    else if (_DebugView < 3.5) dbg = metal.xxx;
                    else if (_DebugView < 4.5) dbg = aoInd.xxx;
                    else if (_DebugView < 5.5) dbg = anime.xxx;
                    else if (_DebugView < 6.5) dbg = smooth.xxx;
                    else                       dbg = bakedGI;
                    return half4(dbg, 1);
                }

                color = MixFog(color, i.fogFactor);
                return half4(color, 1);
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
            #pragma multi_compile_instancing

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings   { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vertShadow (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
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
        // 深度（SSAO・Depth Rim 用）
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
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings   { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vertDepth (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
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
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings   { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; };

            Varyings vertDN (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS   = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 fragDN (Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                NW_AlphaClip(i.uv);
                float3 n = normalize(i.normalWS);
                n = IS_FRONT_VFACE(face, true, false) ? n : -n;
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

        // -----------------------------------------------------------------
        // ライトマップのベイク用（色と発光をベイカーに渡す）
        // -----------------------------------------------------------------
        Pass
        {
            Name "Meta"
            Tags { "LightMode"="Meta" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex UniversalVertexMeta
            #pragma fragment fragMeta
            #pragma shader_feature_local_fragment _MASKMAP
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature EDITOR_VISUALIZATION

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UniversalMetaPass.hlsl"

            half4 fragMeta (Varyings i) : SV_Target
            {
                NW_AlphaClip(i.uv);
                float3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                float metal = _Metallic;
            #if defined(_MASKMAP)
                metal *= SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, i.uv).r;
            #endif
                MetaInput meta = (MetaInput)0;
                meta.Albedo   = albedo * (1.0 - metal * 0.96);
                meta.Emission = NW_Emission(i.uv, 1.0);   // ベイクは脈動なし
                return UniversalFragmentMeta(i, meta);
            }
            ENDHLSL
        }
    }

    CustomEditor "NW_ToonEnvGUI"
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
