using System;
using System.Collections.Generic;
using UnityEngine;

namespace Toufuku.Scenery
{
    /*
        天候に合わせた、客のエフェクトとしぐさ（追加の演出）
          風・雷雨・吹雪 : 風上へ踏んばって、体が少し傾く
          雪・吹雪       : 小刻みに震えて、ときどき白い息を吐く
          雨・雷雨・天気雨: 足もとに水しぶきが上がる
          蛍             : 客のまわりに蛍が寄ってくる
          落雷           : 近くに落ちると、驚いて跳ねる（近いほど高い）

        どれも見た目だけ。ゲームの数値には何もしない（付録B WEATHER.OVERLAY = 0 のまま）
          ・動かすのは見た目のモデル（Animator の付いた子）だけ。CustomerAnimatorBridge と同じで、
            当たり判定・輪郭の帯の計算・歩く道すじに使う本体（客の GameObject）の位置と向きは変えない
          ・危険度 D・得点・歩く速さ・出てくる数にはさわらない
          ・客には部品を付けない。客（タグ Customer）をこちらでさがして、まとめて面倒を見る
          ・CustomerAnimatorBridge が Update で決めた向きに、LateUpdate で上から足す。足したぶんは次のフレームで取りのぞく
          ・粒は WeatherParticles と同じ決まり（輪郭より先に描く）のマテリアルで出すので、客の輪郭の上には乗らない
    */
    public class WeatherCustomerEffects : MonoBehaviour
    {
        [SerializeField] WeatherController weather;
        [SerializeField] string customerTag = "Customer";

        [Header("風: 踏んばって傾く")]
        [Tooltip("大風のときに傾く角度（度）。風上へ傾く。")]
        [SerializeField, Range(0f, 20f)] float braceAngle = 7f;
        [Tooltip("風にあおられてゆれる角度（度）。")]
        [SerializeField, Range(0f, 10f)] float braceFlutter = 2f;

        [Header("雪: 震えと白い息")]
        [Tooltip("震えの角度（度）。")]
        [SerializeField, Range(0f, 6f)] float shiverAngle = 1.6f;
        [SerializeField, Min(0f)] float shiverPerSecond = 9f;
        [Tooltip("白い息を吐く間かく（秒。この中でばらつく）。")]
        [SerializeField] Vector2 breathInterval = new Vector2(2.2f, 3.8f);
        [SerializeField] Color breathColor = new Color(1f, 1f, 1f, 0.38f);

        [Header("雨: 足もとの水しぶき")]
        [Tooltip("大雨のときに、客1人の足もとに出るしぶきの数（1秒あたり）。")]
        [SerializeField, Min(0f)] float splashPerSecond = 22f;
        [SerializeField] Color splashColor = new Color(0.85f, 0.92f, 1f, 0.75f);

        [Header("蛍: まわりに寄ってくる")]
        [SerializeField, Min(0f)] float fireflyPerSecond = 1.2f;
        [SerializeField] Color fireflyColor = new Color(0.82f, 1f, 0.55f, 1f);

        [Header("落雷: 驚いて跳ねる")]
        [Tooltip("この距離（m）より近くに落ちると驚く。")]
        [SerializeField, Min(0f)] float startleRadius = 9f;
        [Tooltip("すぐそばに落ちたときに跳ねる高さ（m）。")]
        [SerializeField, Min(0f)] float startleHeight = 0.4f;
        [SerializeField, Min(0.1f)] float startleSeconds = 0.5f;

        class Entry
        {
            public GameObject customer;
            public Transform model;        // 見た目のモデル。なければ姿勢は変えない
            public float height;           // 足もとから頭までの高さ（m）
            public float phase;            // 客ごとのずれ
            public Quaternion appliedRotation = Quaternion.identity;
            public Quaternion expectedRotation;
            public Vector3 appliedOffset;
            public Vector3 expectedLocalPosition;
            public bool posed;
            public float hopAt = -1000f;
            public float hopHeight;
            public float nextBreathAt;
            public float splashDebt;
            public float fireflyDebt;
        }

        readonly Dictionary<GameObject, Entry> _entries = new Dictionary<GameObject, Entry>();
        readonly List<GameObject> _gone = new List<GameObject>();
        float _nextScanAt;
        WeatherLightning _lightning;
        ParticleSystem _splash, _breath, _glow;
        bool _builtParticles;

        void Awake()
        {
            if (weather == null) weather = GetComponentInParent<WeatherController>();
        }

        void OnDisable()
        {
            if (_lightning != null) _lightning.Struck -= HandleStruck;
            _lightning = null;
            foreach (Entry e in _entries.Values) Unpose(e);
            _entries.Clear();
        }

        void LateUpdate()
        {
            if (weather == null) return;

            if (_lightning == null)
            {
                _lightning = weather.GetComponentInChildren<WeatherLightning>();
                if (_lightning != null) _lightning.Struck += HandleStruck;
            }

            float wind = weather.Wind;
            float cold = Mathf.Clamp01(weather.Snow);
            float rain = Mathf.Clamp01(weather.Rain);
            float fireflies = weather.Fireflies
                * WeatherParticles.FireflyVisibility(RenderSettings.ambientSkyColor.maxColorComponent, 0.15f);
            float now = Time.time;

            bool anything = wind > 0f || cold > 0f || rain > 0f || fireflies > 0f || AnyHopping(now);
            if (!anything && _entries.Count == 0) return;

            if (now >= _nextScanAt)
            {
                _nextScanAt = now + 0.5f;
                Scan();
            }

            if ((rain > 0f || cold > 0f || fireflies > 0f) && !_builtParticles) BuildParticles();

            float brightness = WeatherParticles.BrightnessFor(RenderSettings.ambientSkyColor.maxColorComponent, 0.35f);
            Vector3 windDir = weather.WindDirection;
            Vector3 windAxis = Vector3.Cross(Vector3.up, windDir);
            float dt = Time.deltaTime;

            foreach (Entry e in _entries.Values)
            {
                if (e.customer == null) continue;

                // ---- しぐさ（見た目のモデルだけ）----
                if (e.model != null)
                {
                    float lean = BraceAngle(wind, braceAngle, braceFlutter, now, e.phase);
                    float shiver = cold > 0f ? Mathf.Sin(now * shiverPerSecond * Mathf.PI * 2f + e.phase) * shiverAngle * cold : 0f;
                    Quaternion rotation = Quaternion.AngleAxis(lean, windAxis) * Quaternion.AngleAxis(shiver, Vector3.up);
                    float hop = HopHeight(now - e.hopAt, startleSeconds, e.hopHeight);
                    Pose(e, rotation, Vector3.up * hop);
                }

                Vector3 feet = e.customer.transform.position;

                // ---- 雨: 足もとの水しぶき ----
                if (rain > 0f && _splash != null)
                {
                    e.splashDebt += splashPerSecond * rain * dt;
                    while (e.splashDebt >= 1f)
                    {
                        e.splashDebt -= 1f;
                        Vector2 r = UnityEngine.Random.insideUnitCircle * 0.5f;
                        var p = new ParticleSystem.EmitParams
                        {
                            position = feet + new Vector3(r.x, 0.05f, r.y),
                            velocity = new Vector3(r.x * 1.2f, UnityEngine.Random.Range(1.2f, 2.2f), r.y * 1.2f),
                            startSize = UnityEngine.Random.Range(0.04f, 0.08f),
                            startLifetime = UnityEngine.Random.Range(0.25f, 0.4f),
                            startColor = Dim(splashColor, brightness),
                        };
                        _splash.Emit(p, 1);
                    }
                }

                // ---- 雪: 白い息 ----
                if (cold > 0.25f && _breath != null && now >= e.nextBreathAt)
                {
                    e.nextBreathAt = now + UnityEngine.Random.Range(breathInterval.x, Mathf.Max(breathInterval.x, breathInterval.y));
                    Vector3 forward = e.model != null ? e.model.forward : e.customer.transform.forward;
                    Vector3 mouth = feet + Vector3.up * (e.height * 0.86f) + forward * 0.18f;
                    for (int i = 0; i < 3; i++)
                    {
                        var p = new ParticleSystem.EmitParams
                        {
                            position = mouth + forward * (0.06f * i),
                            velocity = forward * UnityEngine.Random.Range(0.25f, 0.5f) + Vector3.up * 0.15f + windDir * (wind * 0.8f),
                            startSize = UnityEngine.Random.Range(0.16f, 0.24f),
                            startLifetime = UnityEngine.Random.Range(0.9f, 1.3f),
                            startColor = Dim(breathColor, brightness),
                        };
                        _breath.Emit(p, 1);
                    }
                }

                // ---- 蛍: まわりに寄ってくる ----
                if (fireflies > 0f && _glow != null)
                {
                    e.fireflyDebt += fireflyPerSecond * fireflies * dt;
                    while (e.fireflyDebt >= 1f)
                    {
                        e.fireflyDebt -= 1f;
                        Vector2 r = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(0.6f, 1.3f);
                        var p = new ParticleSystem.EmitParams
                        {
                            position = feet + new Vector3(r.x, UnityEngine.Random.Range(0.3f, e.height + 0.3f), r.y),
                            // 客のまわりを回るように、横向きに動かす
                            velocity = new Vector3(-r.y, UnityEngine.Random.Range(-0.1f, 0.2f), r.x) * 0.35f,
                            startSize = UnityEngine.Random.Range(0.09f, 0.15f),
                            startLifetime = UnityEngine.Random.Range(2.5f, 4f),
                            startColor = fireflyColor,
                        };
                        _glow.Emit(p, 1);
                    }
                }
            }
        }

        // 風に踏んばる角度（度）。マイナスが風上（WeatherWindSway と同じ軸で、木は風下へ・客は風上へ傾く）
        public static float BraceAngle(float wind, float angle, float flutter, float time, float phase)
        {
            if (wind <= 0f) return 0f;
            return -Mathf.Clamp01(wind) * (angle + flutter * Mathf.Sin(time * 2.3f + phase));
        }

        // 跳ねている高さ（m）。t 秒たったとき。0 と seconds でちょうど地面（放物線）
        public static float HopHeight(float t, float seconds, float height)
        {
            if (t <= 0f || t >= seconds || seconds <= 0f) return 0f;
            float k = t / seconds;
            return height * 4f * k * (1f - k);
        }

        // 落雷からの距離で、驚いて跳ねる高さを決める。遠いほど低く、radius より遠ければ 0
        public static float StartleHeight(float distance, float radius, float maxHeight)
        {
            if (radius <= 0f || distance >= radius) return 0f;
            return Mathf.Lerp(maxHeight, maxHeight * 0.2f, distance / radius);
        }

        void HandleStruck(Vector3 point, bool onCustomer)
        {
            // 落ちたときに居た客をのがさないように、すぐさがしなおす
            Scan();
            float now = Time.time;
            foreach (Entry e in _entries.Values)
            {
                if (e.customer == null) continue;
                Vector3 d = e.customer.transform.position - point;
                d.y = 0f;
                float distance = d.magnitude;
                float height = StartleHeight(distance, startleRadius, startleHeight);
                if (height <= 0f) continue;
                // 近い客から順に、少しずつ遅れて跳ねる
                e.hopAt = now + distance * 0.025f;
                e.hopHeight = height;
            }
        }

        bool AnyHopping(float now)
        {
            foreach (Entry e in _entries.Values)
                if (now - e.hopAt < startleSeconds) return true;
            return false;
        }

        // ---- 客をさがす ----

        void Scan()
        {
            GameObject[] customers;
            try { customers = GameObject.FindGameObjectsWithTag(customerTag); }
            catch (UnityException) { customers = Array.Empty<GameObject>(); }   // タグがないシーン

            foreach (GameObject c in customers)
            {
                if (_entries.ContainsKey(c)) continue;

                var animator = c.GetComponentInChildren<Animator>();
                float height = 1.6f;
                var renderers = c.GetComponentsInChildren<Renderer>();
                if (renderers.Length > 0)
                {
                    float top = float.MinValue;
                    foreach (Renderer r in renderers)
                        if (!(r is ParticleSystemRenderer)) top = Mathf.Max(top, r.bounds.max.y);
                    if (top > float.MinValue) height = Mathf.Clamp(top - c.transform.position.y, 0.5f, 2.5f);
                }

                _entries.Add(c, new Entry
                {
                    customer = c,
                    // モデルが客の本体そのものなら、動かさない（当たり判定がいっしょに動いてしまう）
                    model = animator != null && animator.transform != c.transform ? animator.transform : null,
                    height = height,
                    phase = UnityEngine.Random.Range(0f, 100f),
                    nextBreathAt = Time.time + UnityEngine.Random.Range(0f, 2.5f),
                });
            }

            _gone.Clear();
            foreach (KeyValuePair<GameObject, Entry> pair in _entries)
                if (pair.Key == null) _gone.Add(pair.Key);
            // こわされた客は、キーが null と等しくなる。Dictionary からは作りなおして取りのぞく
            if (_gone.Count > 0)
            {
                var alive = new List<Entry>();
                foreach (Entry e in _entries.Values)
                    if (e.customer != null) alive.Add(e);
                _entries.Clear();
                foreach (Entry e in alive) _entries.Add(e.customer, e);
            }
        }

        // ---- 姿勢を足す・取りのぞく ----

        /*
            見た目のモデルに、向き rotation（ワールド）と位置 offset（ワールド）を足す
            前のフレームに足したぶんがそのまま残っていたら、先に取りのぞく（積み重ならないように）
            ほかの部品（CustomerAnimatorBridge）が書きなおしていたら、それが新しい土台
        */
        void Pose(Entry e, Quaternion rotation, Vector3 offset)
        {
            Transform m = e.model;

            Quaternion baseRotation = m.rotation;
            if (e.posed && Quaternion.Angle(baseRotation, e.expectedRotation) < 0.01f)
                baseRotation = Quaternion.Inverse(e.appliedRotation) * baseRotation;

            Vector3 basePosition = m.localPosition;
            if (e.posed && (basePosition - e.expectedLocalPosition).sqrMagnitude < 1e-10f)
                basePosition -= e.appliedOffset;

            Vector3 localOffset = m.parent != null ? m.parent.InverseTransformVector(offset) : offset;

            m.rotation = rotation * baseRotation;
            m.localPosition = basePosition + localOffset;

            e.appliedRotation = rotation;
            e.expectedRotation = m.rotation;
            e.appliedOffset = localOffset;
            e.expectedLocalPosition = m.localPosition;
            e.posed = true;
        }

        void Unpose(Entry e)
        {
            if (!e.posed || e.model == null) return;
            Pose(e, Quaternion.identity, Vector3.zero);
            e.posed = false;
        }

        // ---- 粒 ----

        void BuildParticles()
        {
            _builtParticles = true;
            var particles = weather.GetComponentInChildren<WeatherParticles>();
            if (particles == null) return;
            Material dot = particles.CreateOverlayMaterial("CustomerEffect", null);
            if (dot == null) return;

            _splash = CreateSystem("Customer_Splash", dot, 1f, 512);

            _breath = CreateSystem("Customer_Breath", dot, 0f, 256);
            var grow = _breath.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 1.8f));

            _glow = CreateSystem("Customer_Fireflies", dot, 0f, 256);
            var noise = _glow.noise;
            noise.enabled = true;
            noise.strength = 0.4f;
            noise.frequency = 0.5f;
        }

        ParticleSystem CreateSystem(string name, Material material, float gravity, int maxParticles)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            main.maxParticles = maxParticles;

            // 自分では出さない。Emit で1つずつ出す
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            fade.color = new ParticleSystem.MinMaxGradient(g);

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ps.Play();
            return ps;
        }

        static Color32 Dim(Color c, float k)
        {
            return new Color(c.r * k, c.g * k, c.b * k, c.a);
        }
    }
}
