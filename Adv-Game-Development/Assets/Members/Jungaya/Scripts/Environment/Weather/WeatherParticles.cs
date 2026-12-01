using System.Collections.Generic;
using UnityEngine;

namespace Toufuku.Scenery
{
    /*
        雨粒・波紋・雪・風に舞う葉・風のすじのパーティクル（企画書 v8 9章の天候オーバーレイ）。当たり判定・得点とは無関係

        ・ParticleSystem と粒の絵（すじ・輪・葉）は実行中に作る。デザイン班の素材が来たら、この部品ごと差しかえる
        ・粒は2層に分ける
            奥の層: 客がいる範囲より奥（鳥居・森のほう）。濃く降らせる
            手前の層: カメラから客までの範囲。うすく、少なく（9章「参拝客と輪郭の手前には濃い雨粒を描かない」）
        ・drawBeforeOutline: 粒を不透明の描画キュー（2500）で描く
            輪郭は不透明の直後（AfterRenderingOpaques）に合成されるので、粒はかならず輪郭の下になる
            ＝ 天候中も輪郭の明度・色・パターンが変わらない（6章・9章、Docs/59 の引き継ぎ事項）
            かわりに、空だけが見えている所の粒はスカイボックスに上書きされて見えない（カメラが下向きなので画面の上端だけ）
        ・位置はこの GameObject からの相対。README の座標（カメラ z=39、客 z≒20.7〜36、x=±8.5）に合わせてある
    */
    public class WeatherParticles : MonoBehaviour
    {
        [SerializeField] WeatherController weather;
        [Tooltip("粒のマテリアルのもと（Particles/Unlit の半透明）。空なら実行中に作る。複製して使うのでアセットは書きかえない。")]
        [SerializeField] Material particleTemplate;
        [Tooltip("ON なら粒を輪郭より先に描く（輪郭の上に粒が乗らない）。")]
        [SerializeField] bool drawBeforeOutline = true;

        [Header("降らせる範囲（この GameObject からの相対、m）")]
        [Tooltip("奥の層の中心（XZ）と広さ。客がいる範囲（z ≒ 20.7〜36）より奥。")]
        [SerializeField] Vector2 backCenter = new Vector2(0f, -1f);
        [SerializeField] Vector2 backSize = new Vector2(56f, 40f);
        [Tooltip("手前の層の中心（XZ）と広さ。カメラから客までの範囲。")]
        [SerializeField] Vector2 frontCenter = new Vector2(0f, 30f);
        [SerializeField] Vector2 frontSize = new Vector2(26f, 22f);
        [SerializeField, Min(1f)] float spawnHeight = 13f;

        [Header("雨")]
        [SerializeField, Min(0f)] float rainBackRate = 1900f;
        [SerializeField, Min(0f)] float rainFrontRate = 110f;
        [SerializeField, Min(1f)] float rainSpeed = 17f;
        [SerializeField] Color rainColor = new Color(0.8f, 0.86f, 0.94f, 0.62f);
        [Tooltip("手前の層の不透明度にかける倍率。")]
        [SerializeField, Range(0f, 1f)] float rainFrontAlpha = 0.3f;
        [Tooltip("地面の波紋（1秒あたり）。地面にはりついた輪なので、客を隠さない。")]
        [SerializeField, Min(0f)] float rippleBackRate = 260f;
        [SerializeField, Min(0f)] float rippleFrontRate = 110f;
        [SerializeField] Color rippleColor = new Color(0.85f, 0.9f, 0.96f, 0.5f);

        [Header("雪")]
        [SerializeField, Min(0f)] float snowBackRate = 520f;
        [SerializeField, Min(0f)] float snowFrontRate = 30f;
        [SerializeField, Min(0.1f)] float snowSpeed = 1.5f;
        [SerializeField] Color snowColor = new Color(0.96f, 0.97f, 1f, 0.85f);
        [SerializeField, Range(0f, 1f)] float snowFrontAlpha = 0.35f;

        [Header("風（舞う葉と、風のすじ）")]
        [SerializeField, Min(0f)] float leafRate = 45f;
        [SerializeField, Min(0.1f)] float leafSpeed = 9f;
        [SerializeField] Color leafColorA = new Color(0.62f, 0.4f, 0.14f, 0.95f);
        [SerializeField] Color leafColorB = new Color(0.8f, 0.63f, 0.2f, 0.95f);
        [SerializeField, Min(0f)] float gustRate = 7f;
        [SerializeField, Min(0.1f)] float gustSpeed = 24f;
        [SerializeField] Color gustColor = new Color(1f, 1f, 1f, 0.22f);

        [Header("夜の明るさ")]
        [Tooltip("粒は光を受けないマテリアルなので、環境光の明るさに合わせて色を暗くする。夜でもこの割合までは残す。")]
        [SerializeField, Range(0f, 1f)] float nightBrightness = 0.35f;

        class Layer
        {
            public ParticleSystem system;
            public float fullRate;
            public float appliedRate = -1f;
            public ParticleSystem.MinMaxGradient baseColor;
            public float appliedBrightness = -1f;
        }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

        readonly List<Object> _owned = new List<Object>();
        Material _dotMaterial, _streakMaterial, _ringMaterial, _leafMaterial;
        Layer[] _rain, _snow, _wind;

        void Awake()
        {
            if (weather == null) weather = GetComponentInParent<WeatherController>();
        }

        void OnDestroy()
        {
            foreach (Object o in _owned)
                if (o != null) Destroy(o);
            _owned.Clear();
        }

        void Update()
        {
            if (weather == null) return;

            // 晴のあいだは何も作らない（晴だけのプレイには何も足さない）
            if (weather.Rain > 0f && _rain == null) _rain = BuildRain();
            if (weather.Snow > 0f && _snow == null) _snow = BuildSnow();
            if (weather.Wind > 0f && _wind == null) _wind = BuildWind();

            float brightness = BrightnessFor(RenderSettings.ambientSkyColor.maxColorComponent, nightBrightness);
            Apply(_rain, weather.Rain, brightness);
            Apply(_snow, weather.Snow, brightness);
            Apply(_wind, weather.Wind, brightness);
        }

        // 環境光（空の色のいちばん明るい成分）から、粒の色にかける明るさ。昼は 1、夜は nightBrightness
        public static float BrightnessFor(float ambient, float nightBrightness)
        {
            return Mathf.Lerp(nightBrightness, 1f, Mathf.InverseLerp(0.12f, 0.5f, ambient));
        }

        static ParticleSystem.MinMaxGradient Dim(ParticleSystem.MinMaxGradient g, float k)
        {
            bool two = g.mode == ParticleSystemGradientMode.TwoColors;
            Color a = two ? g.colorMin : g.color;
            Color b = two ? g.colorMax : g.color;
            a = new Color(a.r * k, a.g * k, a.b * k, a.a);
            b = new Color(b.r * k, b.g * k, b.b * k, b.a);
            return two ? new ParticleSystem.MinMaxGradient(a, b) : new ParticleSystem.MinMaxGradient(a);
        }

        static void Apply(Layer[] layers, float strength, float brightness)
        {
            if (layers == null) return;
            foreach (Layer layer in layers)
            {
                if (Mathf.Abs(brightness - layer.appliedBrightness) > 0.02f)
                {
                    if (layer.appliedBrightness < 0f) layer.baseColor = layer.system.main.startColor;
                    layer.appliedBrightness = brightness;
                    var main = layer.system.main;
                    main.startColor = Dim(layer.baseColor, brightness);
                }

                float rate = layer.fullRate * strength;
                if (!Mathf.Approximately(rate, layer.appliedRate))
                {
                    layer.appliedRate = rate;
                    var emission = layer.system.emission;
                    emission.rateOverTime = rate;
                }

                if (rate > 0f)
                {
                    if (!layer.system.isEmitting) layer.system.Play(true);
                }
                else if (layer.system.isEmitting)
                {
                    // 出すのだけ止めて、もう出ている粒は落ちきるまで残す
                    layer.system.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }

        // ---- 雨: 下向きの細い線と、地面の波紋 ----

        Layer[] BuildRain()
        {
            Color front = rainColor;
            front.a *= rainFrontAlpha;
            return new[]
            {
                BuildFalling("Rain_Back", backCenter, backSize, rainBackRate, rainSpeed, rainColor, 0.04f, 0.06f, true),
                BuildFalling("Rain_Front", frontCenter, frontSize, rainFrontRate, rainSpeed, front, 0.03f, 0.035f, true),
                BuildRipples("Rain_Ripples_Back", backCenter, backSize, rippleBackRate),
                BuildRipples("Rain_Ripples_Front", frontCenter, frontSize, rippleFrontRate),
            };
        }

        Layer BuildRipples(string name, Vector2 centerXZ, Vector2 sizeXZ, float rate)
        {
            ParticleSystem ps = CreateSystem(name, RingMaterial());
            ps.transform.localPosition = new Vector3(centerXZ.x, 0.04f, centerXZ.y);

            const float lifetime = 0.55f;
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.8f, lifetime * 1.2f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.65f);
            main.startColor = rippleColor;
            main.gravityModifier = 0f;
            main.maxParticles = Mathf.CeilToInt(rate * lifetime * 1.6f) + 16;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(sizeXZ.x, 0.01f, sizeXZ.y);

            // 小さい輪が広がりながら消える
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.15f, 1f, 1f));

            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = FadeOut(0.9f);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;

            return new Layer { system = ps, fullRate = rate };
        }

        // ---- 雪: ゆっくり、ゆれながら落ちる丸い粒 ----

        Layer[] BuildSnow()
        {
            Color front = snowColor;
            front.a *= snowFrontAlpha;
            return new[]
            {
                BuildFalling("Snow_Back", backCenter, backSize, snowBackRate, snowSpeed, snowColor, 0.08f, 0.18f, false),
                BuildFalling("Snow_Front", frontCenter, frontSize, snowFrontRate, snowSpeed, front, 0.05f, 0.1f, false),
            };
        }

        Layer BuildFalling(string name, Vector2 centerXZ, Vector2 sizeXZ, float rate, float speed, Color color,
            float sizeMin, float sizeMax, bool streak)
        {
            ParticleSystem ps = CreateSystem(name, streak ? StreakMaterial() : DotMaterial());
            // Box は Transform の前（+Z）へ出すので、真下を向かせる。ローカル Y がワールド Z になる
            ps.transform.localPosition = new Vector3(centerXZ.x, spawnHeight, centerXZ.y);
            ps.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            float lifetime = spawnHeight / speed;
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = lifetime;
            main.startSpeed = streak ? new ParticleSystem.MinMaxCurve(speed * 0.9f, speed * 1.1f) : new ParticleSystem.MinMaxCurve(speed * 0.7f, speed * 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = color;
            main.gravityModifier = 0f;
            main.maxParticles = Mathf.CeilToInt(rate * lifetime * 1.3f) + 16;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(sizeXZ.x, sizeXZ.y, 0.1f);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            if (streak)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = 5f;
                renderer.velocityScale = 0.028f;
            }
            else
            {
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = 0.5f;
                noise.frequency = 0.25f;
                noise.scrollSpeed = 0.2f;

                // 出はじめと消えぎわをぼかす（いきなり現れない）
                var fade = ps.colorOverLifetime;
                fade.enabled = true;
                fade.color = FadeInOut(0.08f, 0.9f);
            }

            return new Layer { system = ps, fullRate = rate };
        }

        // ---- 風: 風の向きへ流れる葉と、白いすじ。客がいる範囲より奥だけ ----

        Layer[] BuildWind()
        {
            return new[]
            {
                BuildBlown("Wind_Leaves", LeafMaterial(), leafRate, leafSpeed, 0.14f, 0.28f, false),
                BuildBlown("Wind_Gusts", StreakMaterial(), gustRate, gustSpeed, 0.05f, 0.08f, true),
            };
        }

        Layer BuildBlown(string name, Material material, float rate, float speed, float sizeMin, float sizeMax, bool streak)
        {
            ParticleSystem ps = CreateSystem(name, material);
            Vector3 dir = weather.WindDirection;

            // 風上の端から、風の向きへ出す
            float length = backSize.x;
            Vector3 center = new Vector3(backCenter.x, 3.5f, backCenter.y);
            ps.transform.localPosition = center - dir * (length * 0.5f);
            ps.transform.localRotation = Quaternion.LookRotation(dir, Vector3.up);

            float lifetime = length / speed;
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = lifetime;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.7f, speed * 1.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.gravityModifier = 0f;
            main.maxParticles = Mathf.CeilToInt(rate * lifetime * 1.5f) + 16;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(backSize.y, 6f, 0.1f);

            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            fade.color = FadeInOut(0.1f, 0.85f);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            if (streak)
            {
                main.startColor = gustColor;
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = 6f;
                renderer.velocityScale = 0.12f;
            }
            else
            {
                main.startColor = new ParticleSystem.MinMaxGradient(leafColorA, leafColorB);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                renderer.renderMode = ParticleSystemRenderMode.Billboard;

                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = 1.4f;
                noise.frequency = 0.35f;
                noise.scrollSpeed = 0.5f;

                var rotation = ps.rotationOverLifetime;
                rotation.enabled = true;
                rotation.z = new ParticleSystem.MinMaxCurve(-7f, 7f);
            }

            return new Layer { system = ps, fullRate = rate };
        }

        // ---- 共通 ----

        ParticleSystem CreateSystem(string name, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }

        // 最後に消える（alpha 1 → 0）
        static ParticleSystem.MinMaxGradient FadeOut(float holdUntil)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, Mathf.Clamp01(1f - holdUntil)), new GradientAlphaKey(0f, 1f) });
            return new ParticleSystem.MinMaxGradient(g);
        }

        // 出はじめと消えぎわをぼかす
        static ParticleSystem.MinMaxGradient FadeInOut(float inUntil, float outFrom)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, inUntil),
                    new GradientAlphaKey(1f, outFrom), new GradientAlphaKey(0f, 1f),
                });
            return new ParticleSystem.MinMaxGradient(g);
        }

        Material DotMaterial() => _dotMaterial != null ? _dotMaterial : _dotMaterial = MakeMaterial("Dot", null);
        Material StreakMaterial() => _streakMaterial != null ? _streakMaterial : _streakMaterial = MakeMaterial("Streak", Own(WeatherTextures.Streak()));
        Material RingMaterial() => _ringMaterial != null ? _ringMaterial : _ringMaterial = MakeMaterial("Ring", Own(WeatherTextures.Ring()));
        Material LeafMaterial() => _leafMaterial != null ? _leafMaterial : _leafMaterial = MakeMaterial("Leaf", Own(WeatherTextures.Leaf()));

        T Own<T>(T obj) where T : Object
        {
            _owned.Add(obj);
            return obj;
        }

        // texture が null なら、もとのマテリアルの絵（ふちがぼけた丸）のまま
        Material MakeMaterial(string label, Texture2D texture)
        {
            Material m;
            if (particleTemplate != null)
            {
                m = new Material(particleTemplate);
            }
            else
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader == null)
                {
                    Debug.LogWarning("[Weather] Particles/Unlit シェーダーが見つかりません。WeatherParticles の particleTemplate にマテリアルを入れてください。", this);
                    return null;
                }

                m = new Material(shader);
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetShaderPassEnabled("DepthOnly", false);
                m.SetShaderPassEnabled("SHADOWCASTER", false);

                var dot = Resources.GetBuiltinResource<Texture2D>("Default-Particle.psd");
                if (dot != null) m.SetTexture(BaseMapId, dot);
            }

            Own(m);
            m.name = $"Weather_{label} (Runtime)";
            if (texture != null) m.SetTexture(BaseMapId, texture);
            // 色は粒ごとの色（頂点カラー）で決めるので、マテリアルは白にする
            m.SetColor(BaseColorId, Color.white);
            m.SetColor(ColorId, Color.white);
            // 2500 は不透明の最後。輪郭の合成より前に描かれる
            m.renderQueue = drawBeforeOutline ? 2500 : 3000;
            return m;
        }
    }

    /*
        粒の絵を実行中に作る（白＋アルファ。色は粒の色で付ける）
        ちゃんとした素材が来たら、WeatherParticles ごと差しかえる
    */
    public static class WeatherTextures
    {
        // 雨粒・風のすじ: まん中が濃くて、両はしへ細く消える線
        public static Texture2D Streak()
        {
            return Build("Weather_Streak", 16, 64, (u, v) =>
            {
                float across = Mathf.Clamp01(1f - Mathf.Abs(u * 2f - 1f));
                float along = Mathf.Sin(v * Mathf.PI);
                return across * across * Mathf.Sqrt(along);
            });
        }

        // 波紋: 細い輪
        public static Texture2D Ring()
        {
            return Build("Weather_Ring", 64, 64, (u, v) =>
            {
                float r = new Vector2(u * 2f - 1f, v * 2f - 1f).magnitude;
                float d = (r - 0.82f) / 0.07f;
                return Mathf.Exp(-d * d);
            });
        }

        // 葉: 先のとがった木の葉の形
        public static Texture2D Leaf()
        {
            return Build("Weather_Leaf", 32, 32, (u, v) =>
            {
                float x = Mathf.Abs(u * 2f - 1f);
                float half = 0.5f * Mathf.Pow(Mathf.Sin(Mathf.Clamp01(v) * Mathf.PI), 0.75f);
                float edge = Mathf.Clamp01((half - x) / 0.08f);
                // 葉脈（まん中のすじ）を少しうすくする
                float rib = x < 0.05f ? 0.8f : 1f;
                return edge * rib;
            });
        }

        static Texture2D Build(string name, int width, int height, System.Func<float, float, float> alpha)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float a = Mathf.Clamp01(alpha((x + 0.5f) / width, (y + 0.5f) / height));
                    pixels[y * width + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(true, true);
            return tex;
        }
    }
}
