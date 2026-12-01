using System.Collections.Generic;
using UnityEngine;

namespace Toufuku.Scenery
{
    /*
        雨粒・波紋・雪・風に舞う葉・風のすじ・霧のもや・紅葉・吹雪・蛍のパーティクル（企画書 v8 9章の天候オーバーレイ）。当たり判定・得点とは無関係

        ・ParticleSystem と粒の絵（すじ・輪・葉）は実行中に作る。デザイン班の素材が来たら、この部品ごと差しかえる
        ・粒は2層に分ける（量と濃さを別々に決められる）
            奥の層: 客がいる範囲より奥（鳥居・森のほう）
            手前の層: 客がいる範囲からカメラの後ろまで。画面の手前にも降る
              9章は「参拝客と輪郭の手前には濃い雨粒を描かない」。輪郭は下の drawBeforeOutline でかならず粒の上になるけど、
              客の体には粒が重なる。T4 で見づらいと出たら、手前の層の Rate と Alpha を下げる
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
        [Tooltip("手前の層の中心（XZ）と広さ。客がいる範囲からカメラの後ろまで。")]
        [SerializeField] Vector2 frontCenter = new Vector2(0f, 33f);
        [SerializeField] Vector2 frontSize = new Vector2(34f, 30f);
        [SerializeField, Min(1f)] float spawnHeight = 13f;

        [Header("雨")]
        [SerializeField, Min(0f)] float rainBackRate = 3600f;
        [SerializeField, Min(0f)] float rainFrontRate = 1300f;
        [SerializeField, Min(1f)] float rainSpeed = 21f;
        [SerializeField] Color rainColor = new Color(0.82f, 0.88f, 0.96f, 0.75f);
        [Tooltip("手前の層の不透明度にかける倍率。")]
        [SerializeField, Range(0f, 1f)] float rainFrontAlpha = 0.8f;
        [Tooltip("雨を横へ流す速さ（m/秒）。風の向きへななめに降る。見た目だけで、弾道には使わない。")]
        [SerializeField, Min(0f)] float rainSlant = 4f;
        [Tooltip("地面の波紋（1秒あたり）。地面にはりついた輪なので、客を隠さない。")]
        [SerializeField, Min(0f)] float rippleBackRate = 520f;
        [SerializeField, Min(0f)] float rippleFrontRate = 420f;
        [SerializeField] Color rippleColor = new Color(0.85f, 0.9f, 0.96f, 0.5f);

        [Header("雪")]
        [SerializeField, Min(0f)] float snowBackRate = 1100f;
        [SerializeField, Min(0f)] float snowFrontRate = 480f;
        [SerializeField, Min(0.1f)] float snowSpeed = 2.2f;
        [SerializeField] Color snowColor = new Color(0.96f, 0.97f, 1f, 0.85f);
        [SerializeField, Range(0f, 1f)] float snowFrontAlpha = 0.9f;
        [Tooltip("雪を横へ流す速さ（m/秒）。")]
        [SerializeField, Min(0f)] float snowDrift = 1.4f;

        [Header("風（舞う葉と、風のすじ）")]
        [SerializeField, Min(0f)] float leafRate = 190f;
        [SerializeField, Min(0.1f)] float leafSpeed = 12f;
        [SerializeField] Color leafColorA = new Color(0.62f, 0.4f, 0.14f, 0.95f);
        [SerializeField] Color leafColorB = new Color(0.8f, 0.63f, 0.2f, 0.95f);
        [SerializeField, Min(0f)] float gustRate = 34f;
        [Tooltip("手前の層（客がいる範囲からカメラまで）に出す葉とすじ（1秒あたり）。")]
        [SerializeField, Min(0f)] float leafFrontRate = 85f;
        [SerializeField, Min(0f)] float gustFrontRate = 16f;
        [SerializeField, Min(0.1f)] float gustSpeed = 24f;
        [SerializeField] Color gustColor = new Color(1f, 1f, 1f, 0.5f);

        [Header("天気雨（雨粒を光らせる色）")]
        [SerializeField] Color sunshowerRainColor = new Color(1f, 0.95f, 0.7f, 1f);

        [Header("霧（ただよう白いもや）")]
        [Tooltip("同時に出ているもやの数のめやす（奥／手前）。")]
        [SerializeField, Min(0f)] float mistBackCount = 70f;
        [SerializeField, Min(0f)] float mistFrontCount = 22f;
        [SerializeField] Color mistColor = new Color(0.9f, 0.92f, 0.95f, 0.11f);
        [SerializeField, Range(0f, 1f)] float mistFrontAlpha = 0.65f;

        [Header("紅葉吹雪（舞い落ちる葉）")]
        [SerializeField, Min(0f)] float fallLeafBackRate = 260f;
        [SerializeField, Min(0f)] float fallLeafFrontRate = 110f;
        [SerializeField, Min(0.1f)] float fallLeafSpeed = 1.4f;
        [SerializeField] Color fallLeafColorA = new Color(0.8f, 0.2f, 0.1f, 0.95f);
        [SerializeField] Color fallLeafColorB = new Color(0.93f, 0.68f, 0.14f, 0.95f);

        [Header("吹雪（横なぐりの雪）")]
        [SerializeField, Min(0f)] float blizzardBackRate = 560f;
        [SerializeField, Min(0f)] float blizzardFrontRate = 260f;
        [SerializeField, Min(0.1f)] float blizzardSpeed = 15f;

        [Header("蛍")]
        [SerializeField, Min(0f)] float fireflyBackRate = 24f;
        [SerializeField, Min(0f)] float fireflyFrontRate = 8f;
        [Tooltip("輪郭の緑・金とまぎれないように、彩度を落とした黄緑にする。")]
        [SerializeField] Color fireflyColor = new Color(0.82f, 1f, 0.55f, 1f);
        [Tooltip("昼に見える割合。蛍は暗いときにいちばんよく見える。")]
        [SerializeField, Range(0f, 1f)] float fireflyDayVisibility = 0.15f;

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
            public float appliedTint = -1f;
        }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

        readonly List<Object> _owned = new List<Object>();
        Material _dotMaterial, _streakMaterial, _ringMaterial, _leafMaterial;
        Layer[] _rain, _snow, _wind, _mist, _fallLeaves, _blizzard, _fireflies;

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

            if (weather.Fog > 0f && _mist == null) _mist = BuildMist();
            if (weather.Leaves > 0f && _fallLeaves == null) _fallLeaves = BuildFallingLeaves();
            if (weather.Blizzard > 0f && _blizzard == null) _blizzard = BuildBlizzard();
            if (weather.Fireflies > 0f && _fireflies == null) _fireflies = BuildFireflies();

            float ambient = RenderSettings.ambientSkyColor.maxColorComponent;
            float brightness = BrightnessFor(ambient, nightBrightness);
            // 天気雨のぶんだけ、雨粒を金色がかった明るい色にする
            Apply(_rain, weather.Rain, brightness, sunshowerRainColor, weather.SunshowerShare);
            Apply(_snow, weather.Snow, brightness);
            Apply(_wind, weather.Wind, brightness);
            Apply(_mist, weather.Fog, brightness);
            Apply(_fallLeaves, weather.Leaves, brightness);
            Apply(_blizzard, weather.Blizzard, brightness);
            // 蛍は自分で光るので暗くしない。かわりに、明るい時間は数を減らす
            Apply(_fireflies, weather.Fireflies * FireflyVisibility(ambient, fireflyDayVisibility), 1f);
        }

        // 蛍の見え方（0〜1）。暗いほどよく見える
        public static float FireflyVisibility(float ambient, float dayVisibility)
        {
            return Mathf.Lerp(1f, dayVisibility, Mathf.InverseLerp(0.12f, 0.5f, ambient));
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

        // g の色を tint へ amount（0〜1）だけ寄せる。アルファはそのまま
        static ParticleSystem.MinMaxGradient Tint(ParticleSystem.MinMaxGradient g, Color tint, float amount)
        {
            bool two = g.mode == ParticleSystemGradientMode.TwoColors;
            Color a = two ? g.colorMin : g.color;
            Color b = two ? g.colorMax : g.color;
            a = new Color(Mathf.Lerp(a.r, tint.r, amount), Mathf.Lerp(a.g, tint.g, amount), Mathf.Lerp(a.b, tint.b, amount), a.a);
            b = new Color(Mathf.Lerp(b.r, tint.r, amount), Mathf.Lerp(b.g, tint.g, amount), Mathf.Lerp(b.b, tint.b, amount), b.a);
            return two ? new ParticleSystem.MinMaxGradient(a, b) : new ParticleSystem.MinMaxGradient(a);
        }

        static void Apply(Layer[] layers, float strength, float brightness)
        {
            Apply(layers, strength, brightness, Color.white, 0f);
        }

        static void Apply(Layer[] layers, float strength, float brightness, Color tint, float tintAmount)
        {
            if (layers == null) return;
            foreach (Layer layer in layers)
            {
                if (Mathf.Abs(brightness - layer.appliedBrightness) > 0.02f || Mathf.Abs(tintAmount - layer.appliedTint) > 0.02f)
                {
                    if (layer.appliedBrightness < 0f) layer.baseColor = layer.system.main.startColor;
                    layer.appliedBrightness = brightness;
                    layer.appliedTint = tintAmount;
                    var main = layer.system.main;
                    ParticleSystem.MinMaxGradient color = tintAmount > 0f ? Tint(layer.baseColor, tint, tintAmount) : layer.baseColor;
                    main.startColor = Dim(color, brightness);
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
                BuildFalling("Rain_Back", backCenter, backSize, rainBackRate, rainSpeed, rainColor, 0.05f, 0.08f, true),
                BuildFalling("Rain_Front", frontCenter, frontSize, rainFrontRate, rainSpeed, front, 0.04f, 0.065f, true),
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
                BuildFalling("Snow_Back", backCenter, backSize, snowBackRate, snowSpeed, snowColor, 0.1f, 0.24f, false),
                BuildFalling("Snow_Front", frontCenter, frontSize, snowFrontRate, snowSpeed, front, 0.07f, 0.16f, false),
            };
        }

        /*
            上から落ちてくる粒。streak なら細い線（雨）、そうでなければ丸い粒（雪）
            material・colorB・drift・spin は、葉のように「別の絵・2色・横流れ・回転」にしたいときだけ入れる
        */
        Layer BuildFalling(string name, Vector2 centerXZ, Vector2 sizeXZ, float rate, float speed, Color color,
            float sizeMin, float sizeMax, bool streak, Material material = null, Color? colorB = null, float drift = -1f, bool spin = false)
        {
            ParticleSystem ps = CreateSystem(name, material != null ? material : (streak ? StreakMaterial() : DotMaterial()));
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
            main.startColor = colorB.HasValue ? new ParticleSystem.MinMaxGradient(color, colorB.Value) : new ParticleSystem.MinMaxGradient(color);
            main.gravityModifier = 0f;
            // 雷雨・吹雪は強さが 1 をこえる（WeatherBlend.StormRain）ので、そのぶん多めに取っておく
            main.maxParticles = Mathf.CeilToInt(rate * lifetime * 1.7f) + 16;
            if (spin)
            {
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                var rotation = ps.rotationOverLifetime;
                rotation.enabled = true;
                rotation.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
            }

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(sizeXZ.x, sizeXZ.y, 0.1f);

            // 風の向きへ横に流す（ななめに降る）。流れるぶん、降らせる場所を風上へずらして範囲をそろえる
            if (drift < 0f) drift = streak ? rainSlant : snowDrift;
            if (drift > 0f)
            {
                Vector3 push = weather.WindDirection * drift;
                var velocity = ps.velocityOverLifetime;
                velocity.enabled = true;
                velocity.space = ParticleSystemSimulationSpace.World;
                velocity.x = push.x;
                velocity.y = 0f;
                velocity.z = push.z;
                ps.transform.localPosition -= push * (lifetime * 0.5f);
            }

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            if (streak)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = 6f;
                renderer.velocityScale = 0.03f;
            }
            else
            {
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = 1f;
                noise.frequency = 0.25f;
                noise.scrollSpeed = 0.2f;

                // 出はじめと消えぎわをぼかす（いきなり現れない）
                var fade = ps.colorOverLifetime;
                fade.enabled = true;
                fade.color = FadeInOut(0.08f, 0.9f);
            }

            return new Layer { system = ps, fullRate = rate };
        }

        // ---- 風: 風の向きへ流れる葉と、白いすじ ----

        Layer[] BuildWind()
        {
            return new[]
            {
                BuildBlown("Wind_Leaves", backCenter, backSize, LeafMaterial(), leafRate, leafSpeed, 0.14f, 0.28f, false),
                BuildBlown("Wind_Gusts", backCenter, backSize, StreakMaterial(), gustRate, gustSpeed, 0.05f, 0.08f, true),
                BuildBlown("Wind_Leaves_Front", frontCenter, frontSize, LeafMaterial(), leafFrontRate, leafSpeed, 0.12f, 0.24f, false),
                BuildBlown("Wind_Gusts_Front", frontCenter, frontSize, StreakMaterial(), gustFrontRate, gustSpeed, 0.04f, 0.07f, true),
            };
        }

        Layer BuildBlown(string name, Vector2 centerXZ, Vector2 sizeXZ, Material material, float rate, float speed, float sizeMin, float sizeMax, bool streak,
            Color? colorA = null, Color? colorB = null)
        {
            ParticleSystem ps = CreateSystem(name, material);
            Vector3 dir = weather.WindDirection;

            // 風上の端から、風の向きへ出す
            float length = sizeXZ.x;
            Vector3 center = new Vector3(centerXZ.x, 3.5f, centerXZ.y);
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
            shape.scale = new Vector3(sizeXZ.y, 6f, 0.1f);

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
                main.startColor = new ParticleSystem.MinMaxGradient(colorA ?? leafColorA, colorB ?? leafColorB);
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

        // ---- 霧: 大きくてうすい白いもやが、ゆっくり流れる ----

        Layer[] BuildMist()
        {
            Color front = mistColor;
            front.a *= mistFrontAlpha;
            return new[]
            {
                BuildMistLayer("Mist_Back", backCenter, backSize, mistBackCount, mistColor),
                BuildMistLayer("Mist_Front", frontCenter, frontSize, mistFrontCount, front),
            };
        }

        Layer BuildMistLayer(string name, Vector2 centerXZ, Vector2 sizeXZ, float count, Color color)
        {
            ParticleSystem ps = CreateSystem(name, DotMaterial());
            ps.transform.localPosition = new Vector3(centerXZ.x, 1.8f, centerXZ.y);

            const float lifetime = 14f;
            float rate = count / lifetime;
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.8f, lifetime * 1.2f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(7f, 12f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = color;
            main.gravityModifier = 0f;
            main.maxParticles = Mathf.CeilToInt(count * 1.6f) + 8;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(sizeXZ.x, 2.6f, sizeXZ.y);

            Vector3 push = weather.WindDirection * 0.5f;
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = push.x;
            velocity.y = 0f;
            velocity.z = push.z;

            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            fade.color = FadeInOut(0.3f, 0.65f);

            ps.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.Billboard;
            return new Layer { system = ps, fullRate = rate };
        }

        // ---- 紅葉吹雪: 赤や黄の葉が、くるくる回りながらゆっくり落ちる ----

        Layer[] BuildFallingLeaves()
        {
            return new[]
            {
                BuildFalling("FallLeaves_Back", backCenter, backSize, fallLeafBackRate, fallLeafSpeed, fallLeafColorA, 0.16f, 0.32f, false,
                    LeafMaterial(), fallLeafColorB, 0.9f, true),
                BuildFalling("FallLeaves_Front", frontCenter, frontSize, fallLeafFrontRate, fallLeafSpeed, fallLeafColorA, 0.13f, 0.26f, false,
                    LeafMaterial(), fallLeafColorB, 0.9f, true),
            };
        }

        // ---- 吹雪: 横なぐりに流れる雪（上から降る雪は、雪の層が強くなって受け持つ） ----

        Layer[] BuildBlizzard()
        {
            Color front = snowColor;
            front.a *= snowFrontAlpha;
            return new[]
            {
                BuildBlown("Blizzard_Back", backCenter, backSize, DotMaterial(), blizzardBackRate, blizzardSpeed, 0.08f, 0.2f, false, snowColor, snowColor),
                BuildBlown("Blizzard_Front", frontCenter, frontSize, DotMaterial(), blizzardFrontRate, blizzardSpeed, 0.06f, 0.14f, false, front, front),
            };
        }

        // ---- 蛍: 低い所をふわふわただよって、明るくなったり暗くなったりする ----

        Layer[] BuildFireflies()
        {
            return new[]
            {
                BuildFireflyLayer("Fireflies_Back", backCenter, backSize, fireflyBackRate),
                BuildFireflyLayer("Fireflies_Front", frontCenter, frontSize, fireflyFrontRate),
            };
        }

        Layer BuildFireflyLayer(string name, Vector2 centerXZ, Vector2 sizeXZ, float rate)
        {
            ParticleSystem ps = CreateSystem(name, DotMaterial());
            ps.transform.localPosition = new Vector3(centerXZ.x, 1.4f, centerXZ.y);

            const float lifetime = 6.5f;
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.75f, lifetime * 1.25f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.18f);
            main.startColor = fireflyColor;
            main.gravityModifier = 0f;
            main.maxParticles = Mathf.CeilToInt(rate * lifetime * 1.6f) + 8;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(sizeXZ.x, 2.2f, sizeXZ.y);
            shape.randomDirectionAmount = 1f;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.7f;
            noise.frequency = 0.4f;
            noise.scrollSpeed = 0.3f;

            // ゆっくり2回またたく
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.2f, 0.4f),
                    new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0.25f, 0.82f), new GradientAlphaKey(0f, 1f),
                });
            var blink = ps.colorOverLifetime;
            blink.enabled = true;
            blink.color = new ParticleSystem.MinMaxGradient(g);

            ps.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.Billboard;
            return new Layer { system = ps, fullRate = rate };
        }

        // ---- 共通 ----

        // 稲妻など、ほかの天候の部品が同じ決まり（輪郭より先に描く）のマテリアルを作るときに使う。作ったものはここが持って、最後にこわす
        public Material CreateOverlayMaterial(string label, Texture2D texture)
        {
            return MakeMaterial(label, texture != null ? Own(texture) : null);
        }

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

        // 稲妻の線: 線の向きにはどこも同じ濃さで、幅の向きだけ両はしへ消える（LineRenderer は U が線の向き、V が幅の向き）
        public static Texture2D Beam()
        {
            return Build("Weather_Beam", 4, 32, (u, v) =>
            {
                float across = Mathf.Sin(Mathf.Clamp01(v) * Mathf.PI);
                return across * across;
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
