using System;
using UnityEngine;

namespace Toufuku.Scenery
{
    /*
        雷雨の稲光・落雷・雷鳴（追加の天候）
          ・雷雨の強さがあるあいだ、数秒おきに1回光って、少し遅れて雷が鳴る
          ・光は Flash（0〜1）で出すだけ。WeatherController がライト・環境光・空の明るさに足す（ポストエフェクトは使わない）
            輪郭の明度は変わらない。客の体と境内が一瞬明るくなる
          ・落雷: 光るときに、稲妻（ぎざぎざの線）を落とす。落ちる先は、客のいる所か、鳥居より奥の森
              見た目だけ。客の動き・危険度・得点・弾には何もしない（付録B WEATHER.OVERLAY = 0 のまま）
              稲妻も粒と同じ決まり（描画キュー 2500）で輪郭より先に描くので、客の輪郭は稲妻の上に残る
          ・落ちた所には、エフェクトのプレハブ（strikeVfxPrefab。Vefects の Zap など）を出せる。入っていなければ線と火花だけ
          ・screenFlash: 落雷のたびに、画面全体が一瞬白くなる（視界の妨害）
              これだけは見た目だけではない。白いあいだは客の輪郭も見えないので、プレイに影響する（6章・9章の決まりから外れる）
              企画で外すことになったら、screenFlash を OFF にすればほかはそのまま動く
          ・展示で子どもも遊ぶので、点滅させない
              1回の光は「すっと明るくなって、ゆっくり消える」だけ（立ち上がり 0.2秒、消えるまで 1秒以上）
              稲妻も、出たら消えていくだけで、ちらつかせない
              次の光まで minInterval 秒以上あける。続けて光らない
          ・雷鳴は、素材（thunderClip）が入っていなければ実行中に作る
    */
    public class WeatherLightning : MonoBehaviour
    {
        [SerializeField] WeatherController weather;

        [Header("光り方")]
        [Tooltip("次に光るまでの秒数（いちばん短いとき）。点滅にならないように 4秒以上にしておく。")]
        [SerializeField, Min(4f)] float minInterval = 5f;
        [SerializeField, Min(4f)] float maxInterval = 11f;
        [Tooltip("明るくなりきるまでの秒数。")]
        [SerializeField, Min(0.1f)] float riseSeconds = 0.2f;
        [Tooltip("そこから消えるまでの秒数。")]
        [SerializeField, Min(0.5f)] float fallSeconds = 1.2f;
        [Tooltip("光のいちばん強いときの量（0〜1）。")]
        [SerializeField, Range(0f, 1f)] float peak = 0.85f;

        [Header("落雷（稲妻）")]
        [Tooltip("光るときに稲妻を落とす割合。0 なら空が光るだけ。")]
        [SerializeField, Range(0f, 1f)] float strikeChance = 0.8f;
        [Tooltip("稲妻のうち、客のいる所へ落とす割合（客がいないときは森へ落ちる）。見た目だけで、客には何もしない。")]
        [SerializeField, Range(0f, 1f)] float customerStrikeChance = 0.5f;
        [SerializeField] string customerTag = "Customer";
        [Tooltip("森へ落とすときの範囲の中心（XZ）と広さ（この GameObject からの相対）。鳥居より奥。")]
        [SerializeField] Vector2 forestCenter = new Vector2(0f, -6f);
        [SerializeField] Vector2 forestSize = new Vector2(50f, 20f);
        [Tooltip("森へ落とすとき、参道のまん中（|x| がこれより小さい所）は避ける。")]
        [SerializeField, Min(0f)] float forestKeepOut = 5f;
        [SerializeField, Min(5f)] float boltHeight = 30f;
        [SerializeField, Min(0.05f)] float boltWidth = 0.75f;
        [Tooltip("稲妻が消えるまでの秒数。")]
        [SerializeField, Min(0.2f)] float boltSeconds = 0.9f;
        [SerializeField] Color boltColor = new Color(0.86f, 0.92f, 1f, 1f);

        [Header("落雷のエフェクト（空なら、稲妻の線と火花だけ）")]
        [Tooltip("落ちた所に出すエフェクトのプレハブ（Vefects の Zap など）。入っていなければ使わない。")]
        [SerializeField] GameObject strikeVfxPrefab;
        [SerializeField, Min(0.1f)] float strikeVfxScale = 2.5f;
        [Tooltip("出してから片づけるまでの秒数。")]
        [SerializeField, Min(0.5f)] float strikeVfxSeconds = 4f;
        [Tooltip("ON なら、エフェクトも輪郭より先に描く（描画キュー 2500）。OFF だと、エフェクトが客の輪郭の上に重なる。")]
        [SerializeField] bool strikeVfxBeforeOutline = true;

        [Header("落雷で画面が白くなる（視界の妨害）")]
        [Tooltip("ON なら、落雷のたびに画面全体が一瞬白くなる。このあいだは客の輪郭も見えなくなる（ほかの天候の演出とちがって、プレイに影響する）。")]
        [SerializeField] bool screenFlash = true;
        [Tooltip("いちばん白いときの濃さ（0〜1）。客のいる所へ落ちたとき。")]
        [SerializeField, Range(0f, 1f)] float screenFlashAlpha = 0.9f;
        [Tooltip("森へ落ちたとき（遠い雷）の濃さにかける倍率。")]
        [SerializeField, Range(0f, 1f)] float screenFlashFarScale = 0.55f;
        [Tooltip("白くなりきるまで・白いまま・消えるまでの秒数。点滅にならないように、1回の落雷で1回だけ。")]
        [SerializeField, Min(0.01f)] float screenFlashRise = 0.04f;
        [SerializeField, Min(0f)] float screenFlashHold = 0.08f;
        [SerializeField, Min(0.05f)] float screenFlashFade = 0.45f;
        [SerializeField] Color screenFlashColor = Color.white;
        [Tooltip("白い幕の Canvas のならび順。HUD より下にしたいときは、HUD の Canvas より小さい数にする。")]
        [SerializeField] int screenFlashSortingOrder = -50;

        [Header("雷鳴")]
        [Tooltip("空なら実行中に作る。")]
        [SerializeField] AudioClip thunderClip;
        [Tooltip("遠い雷の大きさ。1 がそのままの音量。1 より大きくすると、同じ音を重ねて鳴らして大きくする（2 でおよそ2倍）。")]
        [SerializeField, Range(0f, 4f)] float thunderVolume = 2f;
        [Tooltip("客のいる所へ落ちたときの音（近い雷）。空なら thunderClip を鳴らす。")]
        [SerializeField] AudioClip strikeClip;
        [Tooltip("近い雷の大きさ。1 がそのままの音量。1 より大きくすると、同じ音を重ねて鳴らして大きくする（2 でおよそ2倍）。")]
        [SerializeField, Range(0f, 4f)] float strikeVolume = 3f;
        [Tooltip("光ってから鳴るまでの秒数（遠い雷ほど遅い）。近くに落ちたときは、すぐ鳴る。")]
        [SerializeField] Vector2 thunderDelay = new Vector2(0.5f, 2.2f);

        // 今の光の量（0〜1）
        public float Flash { get; private set; }
        // 落雷した（見た目だけ。引数: 落ちた場所、客のいる所へ落ちたか）
        public event Action<Vector3, bool> Struck;

        const int MainPoints = 14;
        const int BranchPoints = 6;
        const int BranchCount = 2;

        float _nextAt = -1f;
        float _flashAt = -1000f;
        float _flashPeak;
        float _thunderAt = -1f;
        float _thunderGain;
        bool _thunderNear;
        AudioSource _source;

        UnityEngine.UI.Image _screen;
        float _screenAt = -1000f;
        float _screenPeak;

        LineRenderer[] _lines;
        ParticleSystem _impact;
        float _boltAt = -1000f;
        readonly Vector3[] _mainBuffer = new Vector3[MainPoints];
        readonly Vector3[] _branchBuffer = new Vector3[BranchPoints];

        void Awake()
        {
            if (weather == null) weather = GetComponentInParent<WeatherController>();
        }

        void Update()
        {
            float storm = weather != null ? weather.Storm : 0f;
            float now = Time.time;

            if (storm > 0.3f)
            {
                if (_nextAt < 0f) _nextAt = now + UnityEngine.Random.Range(1.5f, 4f);
                if (now >= _nextAt)
                {
                    _flashAt = now;
                    _flashPeak = peak * UnityEngine.Random.Range(0.6f, 1f) * storm;
                    _thunderGain = _flashPeak / Mathf.Max(0.01f, peak);
                    _nextAt = now + UnityEngine.Random.Range(minInterval, Mathf.Max(minInterval, maxInterval));

                    bool near = false;
                    if (UnityEngine.Random.value < strikeChance) near = Strike(now);

                    // 近くに落ちたときは、すぐ大きく鳴る
                    _thunderAt = near
                        ? now + UnityEngine.Random.Range(0.1f, 0.3f)
                        : now + UnityEngine.Random.Range(thunderDelay.x, Mathf.Max(thunderDelay.x, thunderDelay.y));
                    if (near) _thunderGain = 1f;
                    _thunderNear = near;
                }
            }
            else
            {
                _nextAt = -1f;
            }

            Flash = Envelope(now - _flashAt, riseSeconds, fallSeconds) * _flashPeak;
            UpdateBolt(now);
            UpdateScreenFlash(now);

            if (_thunderAt >= 0f && now >= _thunderAt)
            {
                _thunderAt = -1f;
                PlayThunder(_thunderGain, _thunderNear);
            }
        }

        // 1回の光の形（0〜1）。rise 秒でなめらかに明るくなって、fall 秒でゆっくり消える
        public static float Envelope(float t, float rise, float fall)
        {
            if (t < 0f) return 0f;
            if (t < rise) return Mathf.SmoothStep(0f, 1f, t / rise);
            float k = Mathf.Clamp01(1f - (t - rise) / fall);
            return k * k;
        }

        // 稲妻の濃さ（0〜1）。出たときがいちばん濃くて、seconds 秒でなめらかに消える（ちらつかせない）
        public static float BoltAlpha(float t, float seconds)
        {
            if (t < 0f || t >= seconds) return 0f;
            float k = 1f - t / seconds;
            return k * k;
        }

        /*
            画面が白くなる濃さ（0〜1）。rise 秒で白くなって、hold 秒そのまま、fade 秒でなめらかに消える
            1回の落雷で山は1つだけ（明るくなりなおさない＝点滅しない）
        */
        public static float ScreenFlashAlpha(float t, float rise, float hold, float fade)
        {
            if (t < 0f) return 0f;
            if (t < rise) return t / rise;
            if (t < rise + hold) return 1f;
            float k = Mathf.Clamp01(1f - (t - rise - hold) / fade);
            return k * k;
        }

        void UpdateScreenFlash(float now)
        {
            if (_screen == null) return;
            float a = ScreenFlashAlpha(now - _screenAt, screenFlashRise, screenFlashHold, screenFlashFade) * _screenPeak;
            bool visible = a > 0.002f;
            if (_screen.enabled != visible) _screen.enabled = visible;
            if (!visible) return;
            Color c = screenFlashColor;
            c.a *= a;
            _screen.color = c;
        }

        void StartScreenFlash(float now, bool onCustomer)
        {
            if (!screenFlash || screenFlashAlpha <= 0f) return;
            if (_screen == null)
            {
                var canvasGo = new GameObject("Lightning_ScreenFlash");
                canvasGo.transform.SetParent(transform, false);
                var canvas = canvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = screenFlashSortingOrder;

                var imageGo = new GameObject("White");
                imageGo.transform.SetParent(canvasGo.transform, false);
                _screen = imageGo.AddComponent<UnityEngine.UI.Image>();
                _screen.raycastTarget = false;   // ボタンのじゃまをしない
                var rect = _screen.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                _screen.enabled = false;
            }
            _screenAt = now;
            _screenPeak = screenFlashAlpha * (onCustomer ? 1f : screenFlashFarScale);
        }

        void SpawnStrikeVfx(Vector3 target)
        {
            if (strikeVfxPrefab == null) return;
            GameObject vfx = Instantiate(strikeVfxPrefab, target, Quaternion.identity, transform);
            vfx.transform.localScale = strikeVfxPrefab.transform.localScale * strikeVfxScale;

            if (strikeVfxBeforeOutline)
            {
                // 輪郭より先に描く。複製したマテリアルは、エフェクトといっしょに片づける
                var holder = vfx.AddComponent<WeatherVfxMaterials>();
                foreach (Renderer r in vfx.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.sharedMaterial == null) continue;
                    Material m = r.material;
                    m.renderQueue = 2500;
                    holder.Add(m);
                }
            }
            Destroy(vfx, strikeVfxSeconds);
        }

        // ---- 落雷 ----

        // 稲妻を落とす。客のいる所へ落ちたら true
        bool Strike(float now)
        {
            if (!EnsureBolt()) return false;

            bool onCustomer = false;
            Vector3 target = Vector3.zero;

            if (UnityEngine.Random.value < customerStrikeChance && !string.IsNullOrEmpty(customerTag))
            {
                GameObject[] customers;
                try { customers = GameObject.FindGameObjectsWithTag(customerTag); }
                catch (UnityException) { customers = Array.Empty<GameObject>(); }   // タグがないシーン

                if (customers.Length > 0)
                {
                    Vector3 p = customers[UnityEngine.Random.Range(0, customers.Length)].transform.position;
                    target = new Vector3(p.x, transform.position.y, p.z);
                    onCustomer = true;
                }
            }

            if (!onCustomer)
            {
                float x = UnityEngine.Random.Range(forestKeepOut, Mathf.Max(forestKeepOut, forestSize.x * 0.5f));
                if (UnityEngine.Random.value < 0.5f) x = -x;
                float z = UnityEngine.Random.Range(-forestSize.y * 0.5f, forestSize.y * 0.5f);
                target = transform.TransformPoint(new Vector3(forestCenter.x + x, 0f, forestCenter.y + z));
            }

            BuildBolt(target);
            _boltAt = now;

            if (_impact != null)
            {
                _impact.transform.position = target + Vector3.up * 0.15f;
                _impact.Emit(18);
            }
            SpawnStrikeVfx(target);
            StartScreenFlash(now, onCustomer);

            Struck?.Invoke(target, onCustomer);
            return onCustomer;
        }

        void BuildBolt(Vector3 target)
        {
            // 空の上から、少しななめに落ちてくる
            Vector3 top = target + new Vector3(UnityEngine.Random.Range(-7f, 7f), boltHeight, UnityEngine.Random.Range(-3f, 3f));
            FillJagged(_mainBuffer, top, target, 1.5f);
            _lines[0].positionCount = MainPoints;
            _lines[0].SetPositions(_mainBuffer);

            // 枝: とちゅうから下ななめへ分かれて、短く消える
            for (int b = 0; b < BranchCount; b++)
            {
                Vector3 from = _mainBuffer[UnityEngine.Random.Range(3, MainPoints - 5)];
                float side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                Vector3 to = from + new Vector3(side * UnityEngine.Random.Range(3f, 7f), -UnityEngine.Random.Range(4f, 8f), UnityEngine.Random.Range(-2f, 2f));
                if (to.y < target.y + 1f) to.y = target.y + 1f;
                FillJagged(_branchBuffer, from, to, 0.7f);
                _lines[1 + b].positionCount = BranchPoints;
                _lines[1 + b].SetPositions(_branchBuffer);
            }
        }

        // from から to まで、とちゅうを横へずらしたぎざぎざの線。両はしはずらさない
        static void FillJagged(Vector3[] points, Vector3 from, Vector3 to, float jitter)
        {
            int n = points.Length;
            for (int i = 0; i < n; i++)
            {
                float k = (float)i / (n - 1);
                Vector3 p = Vector3.Lerp(from, to, k);
                if (i > 0 && i < n - 1)
                {
                    p.x += UnityEngine.Random.Range(-jitter, jitter);
                    p.z += UnityEngine.Random.Range(-jitter, jitter) * 0.5f;
                }
                points[i] = p;
            }
        }

        void UpdateBolt(float now)
        {
            if (_lines == null) return;
            float alpha = BoltAlpha(now - _boltAt, boltSeconds);
            bool visible = alpha > 0.001f;
            for (int i = 0; i < _lines.Length; i++)
            {
                if (_lines[i].enabled != visible) _lines[i].enabled = visible;
                if (!visible) continue;
                Color c = boltColor;
                c.a *= alpha * (i == 0 ? 1f : 0.7f);
                _lines[i].startColor = c;
                _lines[i].endColor = c;
            }
        }

        bool EnsureBolt()
        {
            if (_lines != null) return true;

            // 粒と同じ決まり（輪郭より先に描く）のマテリアルを借りる
            var particles = weather != null ? weather.GetComponentInChildren<WeatherParticles>() : null;
            if (particles == null) return false;
            Material beam = particles.CreateOverlayMaterial("Bolt", WeatherTextures.Beam());
            Material dot = particles.CreateOverlayMaterial("BoltImpact", null);
            if (beam == null) return false;

            _lines = new LineRenderer[1 + BranchCount];
            for (int i = 0; i < _lines.Length; i++)
            {
                var go = new GameObject(i == 0 ? "Lightning_Bolt" : $"Lightning_Branch_{i}");
                go.transform.SetParent(transform, false);
                var line = go.AddComponent<LineRenderer>();
                line.sharedMaterial = beam;
                line.useWorldSpace = true;
                line.alignment = LineAlignment.View;
                line.textureMode = LineTextureMode.Stretch;
                line.numCornerVertices = 2;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                float width = i == 0 ? boltWidth : boltWidth * 0.5f;
                // 空のほうが太くて、地面（枝は先）へ細くなる
                line.widthCurve = new AnimationCurve(new Keyframe(0f, width), new Keyframe(1f, width * (i == 0 ? 0.55f : 0.1f)));
                line.enabled = false;
                _lines[i] = line;
            }

            // 落ちた所で、光のかたまりと火花が一度だけ出る
            var impactGo = new GameObject("Lightning_Impact");
            impactGo.transform.SetParent(transform, false);
            _impact = impactGo.AddComponent<ParticleSystem>();
            _impact.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = _impact.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.9f);
            main.startColor = boltColor;
            main.gravityModifier = 0.6f;
            main.maxParticles = 64;

            var emission = _impact.emission;
            emission.enabled = false;

            var shape = _impact.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.3f;
            shape.rotation = new Vector3(-90f, 0f, 0f);   // 上向きの半球

            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            var fade = _impact.colorOverLifetime;
            fade.enabled = true;
            fade.color = new ParticleSystem.MinMaxGradient(g);

            var renderer = impactGo.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = dot != null ? dot : beam;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _impact.Play();   // 自分では出さない（emission は切ってある）。落ちたときに Emit で出す
            return true;
        }

        // ---- 雷鳴 ----

        void PlayThunder(float gain, bool near)
        {
            if (thunderVolume <= 0f) return;
            if (thunderClip == null) thunderClip = ThunderClip();
            if (_source == null)
            {
                var go = new GameObject("Ambience_Thunder");
                go.transform.SetParent(transform, false);
                _source = go.AddComponent<AudioSource>();
                _source.playOnAwake = false;
                _source.spatialBlend = 0f;
                _source.priority = 190;
            }
            _source.pitch = UnityEngine.Random.Range(0.85f, 1.1f);
            if (near && strikeClip != null)
            {
                PlayLayered(strikeClip, strikeVolume);
            }
            else
            {
                // 弱い光のときも、聞こえなくなるほどは小さくしない（いちばん弱くて半分）
                PlayLayered(thunderClip, thunderVolume * Mathf.Lerp(0.5f, 1f, Mathf.Clamp01(gain)));
            }
        }

        // AudioSource の音量は 1 までなので、それより大きくしたいぶんは同じ音を重ねて鳴らす
        void PlayLayered(AudioClip clip, float volume)
        {
            float remaining = volume;
            while (remaining > 0.001f)
            {
                _source.PlayOneShot(clip, Mathf.Min(1f, remaining));
                remaining -= 1f;
            }
        }

        /*
            雷鳴: はじめに短い「バリッ」、そのあと低い「ゴロゴロ」がうねりながら消える
            低い音（130Hz より下）だけだと、ノート PC や展示の小さいスピーカーではほとんど聞こえないので、
            中くらいの高さ（〜800Hz）の「ゴロゴロ」も重ねる
        */
        static AudioClip ThunderClip()
        {
            const int sampleRate = 44100;
            const float seconds = 4f;
            int n = Mathf.CeilToInt(seconds * sampleRate);
            var data = new float[n];
            var rng = new System.Random(23);
            float lp1 = 0f, lp2 = 0f, crackLp = 0f, midLp = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sampleRate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);

                lp1 += (noise - lp1) * 0.018f;
                lp2 += (lp1 - lp2) * 0.018f;
                float roll = 0.55f + 0.45f * Mathf.Sin(t * 2.6f * Mathf.PI * 2f) * Mathf.Sin(t * 0.9f * Mathf.PI * 2f);
                float rumble = lp2 * 16f * roll * Mathf.Exp(-t * 0.95f) * Mathf.Clamp01(t / 0.04f);

                // 中くらいの高さ: 低い音より早く消える（遠くの雷は、高い音から先に消える）
                midLp += (noise - midLp) * 0.11f;
                float mid = (midLp - lp1) * 1.6f * roll * Mathf.Exp(-t * 1.5f) * Mathf.Clamp01(t / 0.02f);

                crackLp += (noise - crackLp) * 0.25f;
                float crack = crackLp * 0.8f * Mathf.Exp(-t * 10f);

                float fadeOut = Mathf.Clamp01((seconds - t) / 0.4f);
                // 大きい所は、角を丸めておさえる（ぶつ切りにすると、音が割れる）
                data[i] = (float)Math.Tanh((rumble + mid + crack) * fadeOut);
            }

            var clip = AudioClip.Create("Ambience_Thunder_Generated", n, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
