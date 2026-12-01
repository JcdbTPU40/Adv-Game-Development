using System;
using UnityEngine;
using Toufuku.Playtest;
using Toufuku.Rescue.Outline;

namespace Toufuku.Scenery
{
    /*
        天候オーバーレイの本体（企画書 v8 9章）。シーンに1つ置く（メニュー Toufuku/Scenery/天候オーバーレイをシーンに追加）

        ゲームの数値には何もしない（付録B WEATHER.OVERLAY = 輪郭明度／弾道／弾速／入力閾値すべて 0）
          ・baseWeather: 今の天候。手動（Manual）か抽選（Lottery）で決まる
          ・visualWeather: 見た目の天候。ご加護タイム中だけ晴になる（9章「ご加護タイム中は visualWeather だけ晴へ遷移」）
          ・雨・風・雪の強さ（0〜1）を 10秒かけて動かして、見た目の部品に配る
              WeatherParticles（雨粒・波紋・雪・舞う葉）／WeatherWindSway（木々のゆれ）／WeatherStreamers（吹き流し・紙垂）／WeatherGroundTint（濡れ・積雪）／
              WeatherAmbience（環境音）／DayCycleController.Weather（ライト・環境光・空・フォグ）
          ・時計はセッションの時計（GameSession.PlayDeltaSeconds）。ポーズ中と 3:00 以後は進まない（7章「3:00で天候・ご加護の時計を停止」）

        既定は Lottery（月ごとの抽選）。抽選率は企画書の仮値。晴だけにもどすには mode を Manual（manualWeather = Clear）にする
        戦術効果（雨の占有率・風のスポーン寄せ・雪の D 秒数）は T4 を通ってからなので、ここには入れていない
    */
    [DefaultExecutionOrder(-50)]   // GameSession（-300）のあと、DayCycleController（0）の前
    public class WeatherController : MonoBehaviour
    {
        public enum Mode
        {
            Manual,    // manualWeather のまま
            Lottery,   // 各月の開始時と30秒目に抽選する（9章「追加時の抽選ルール」）
        }

        public static WeatherController Instance { get; private set; }

        [Header("天候の決め方")]
        [SerializeField] Mode mode = Mode.Lottery;
        [SerializeField] WeatherKind manualWeather = WeatherKind.Clear;
        [Tooltip("抽選のとき、学習の時間（0:00〜0:30）は晴にしておく。")]
        [SerializeField] bool clearWhileLearning = true;

        [Header("遷移")]
        [Tooltip("天候が切り替わるのにかける秒数（9章: 10秒）。")]
        [SerializeField, Min(0f)] float transitionSeconds = WeatherLottery.TransitionSeconds;
        [Tooltip("ご加護タイムが始まったときに、見た目が晴になるまでの秒数。")]
        [SerializeField, Min(0f)] float blessingClearSeconds = 2f;
        [Tooltip("風が吹いていく向き（XZ）。木々・葉がこの向きへ流れる。弾道には使わない。")]
        [SerializeField] Vector3 windDirection = new Vector3(1f, 0f, -0.15f);

        [Header("ライティングの補正（時刻のプロファイルに掛ける）")]
        [SerializeField] WeatherLook rainLook = WeatherLook.RainDefault;
        [SerializeField] WeatherLook windLook = WeatherLook.WindDefault;
        [SerializeField] WeatherLook snowLook = WeatherLook.SnowDefault;

        [Header("参照（空なら自動でさがす）")]
        [SerializeField] DayCycleController dayCycle;
        [SerializeField] GokagoTime gokago;
        [Tooltip("ON なら、雨粒・ゆれ・地面・環境音の部品が付いていないときに自分で付ける。")]
        [SerializeField] bool autoBuildOverlays = true;

        [Header("デバッグ（エディタと開発ビルドだけ。debugModifier を押しながら）")]
        [SerializeField] bool debugKeys = true;
        [Tooltip("このキーを押しながら下のキーを押す（ほかの確認用のキーとぶつからないように）。None ならそのまま効く。")]
        [SerializeField] KeyCode debugModifier = KeyCode.LeftShift;
        [SerializeField] KeyCode clearKey = KeyCode.F5;
        [SerializeField] KeyCode rainKey = KeyCode.F6;
        [SerializeField] KeyCode windKey = KeyCode.F7;
        [SerializeField] KeyCode snowKey = KeyCode.F8;

        readonly WeatherBlend _blend = new WeatherBlend();
        GameSession _session;
        GokagoTime _hookedGokago;
        bool _blessing;
        int _lastDraw = -1;
        bool _drawPending;

        // 今の天候（抽選・手動で決まったもの）
        public WeatherKind BaseWeather { get; private set; }
        // 見た目の天候。ご加護タイム中は晴
        public WeatherKind VisualWeather => _blessing ? WeatherKind.Clear : BaseWeather;
        // 見た目の強さ（0〜1）
        public float Rain => _blend.Rain;
        public float Wind => _blend.Wind;
        public float Snow => _blend.Snow;
        // 風が吹いていく向き（長さ1、水平）
        public Vector3 WindDirection
        {
            get
            {
                Vector3 d = new Vector3(windDirection.x, 0f, windDirection.z);
                return d.sqrMagnitude > 0.0001f ? d.normalized : Vector3.right;
            }
        }

        // baseWeather が変わった（予告アイコン・ログ用）
        public event Action<WeatherKind> BaseWeatherChanged;

        void Awake()
        {
            if (Instance == null) Instance = this;
            BaseWeather = mode == Mode.Manual ? manualWeather : WeatherKind.Clear;
            if (autoBuildOverlays) BuildOverlays();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnDisable()
        {
            UnhookSession();
            UnhookGokago();
            OutlineWeather.RainAmount = 0f;
            if (dayCycle != null) dayCycle.Weather = WeatherLook.None;
        }

        void Update()
        {
            ResolveReferences();
            HandleDebugKeys();
            UpdateBaseWeather();

            _blend.Step(VisualWeather, WeatherDeltaTime(), _blessing ? Mathf.Min(blessingClearSeconds, TransitionSeconds()) : TransitionSeconds());

            // 輪郭の見た目には使わない目じるし（計測 HUD と CSV 用。OutlineWeather のコメント）
            OutlineWeather.RainAmount = _blend.Rain;
            if (dayCycle != null) dayCycle.Weather = ComposeLook();
        }

        // 天候を手で決める（Lottery のときは次の抽選で上書きされる）。instant なら遷移なしで切り替える
        public void SetWeather(WeatherKind kind, bool instant = false)
        {
            manualWeather = kind;
            SetBase(kind);
            if (instant) _blend.Snap(VisualWeather);
        }

        void BuildOverlays()
        {
            Ensure<WeatherParticles>();
            Ensure<WeatherWindSway>();
            Ensure<WeatherGroundTint>();
            Ensure<WeatherAmbience>();
            Ensure<WeatherStreamers>();
        }

        void Ensure<T>() where T : Component
        {
            if (GetComponentInChildren<T>(true) == null) gameObject.AddComponent<T>();
        }

        void ResolveReferences()
        {
            if (dayCycle == null && Time.frameCount % 30 == 0) dayCycle = FindAnyObjectByType<DayCycleController>();

            var session = GameSession.Instance;
            if (session != _session)
            {
                UnhookSession();
                _session = session;
                if (_session != null) _session.onSessionStart.AddListener(HandleSessionStart);
            }

            if (gokago == null && Time.frameCount % 30 == 0) gokago = FindAnyObjectByType<GokagoTime>();
            if (gokago != _hookedGokago)
            {
                UnhookGokago();
                _hookedGokago = gokago;
                if (_hookedGokago != null)
                {
                    _hookedGokago.onWeatherClearRequest.AddListener(HandleBlessingStart);
                    _hookedGokago.onGokagoEnd.AddListener(HandleBlessingEnd);
                    _blessing = _hookedGokago.IsActive;
                }
            }
        }

        void UnhookSession()
        {
            if (_session != null) _session.onSessionStart.RemoveListener(HandleSessionStart);
            _session = null;
        }

        void UnhookGokago()
        {
            if (_hookedGokago != null)
            {
                _hookedGokago.onWeatherClearRequest.RemoveListener(HandleBlessingStart);
                _hookedGokago.onGokagoEnd.RemoveListener(HandleBlessingEnd);
            }
            _hookedGokago = null;
            _blessing = false;
        }

        void HandleBlessingStart() => _blessing = true;
        void HandleBlessingEnd() => _blessing = false;

        // リトライ: 抽選を最初からやりなおして、見た目もすぐ晴にもどす
        void HandleSessionStart()
        {
            _lastDraw = -1;
            _drawPending = false;
            if (mode != Mode.Lottery) return;
            SetBase(WeatherKind.Clear);
            _blend.Snap(WeatherKind.Clear);
        }

        void UpdateBaseWeather()
        {
            if (mode == Mode.Manual)
            {
                if (BaseWeather != manualWeather) SetBase(manualWeather);
                return;
            }

            if (_session == null || !_session.IsPlaying) return;

            int draw = WeatherLottery.DrawIndex(_session.ElapsedSeconds, DrawIntervalSeconds());
            bool learning = clearWhileLearning && _session.IsLearning;

            if (draw != _lastDraw)
            {
                _lastDraw = draw;
                // 学習中の抽選は引かずにとっておいて、競技が始まったときに引く
                _drawPending = learning;
                if (learning) SetBase(WeatherKind.Clear);
                else Draw(draw);
            }
            else if (_drawPending && !learning)
            {
                _drawPending = false;
                Draw(draw);
            }
        }

        void Draw(int draw)
        {
            float value = PlaytestRandom.Value(PlaytestRandom.TryFor(PlaytestStreams.Weather, draw));
            SetBase(WeatherLottery.Pick(_session.CurrentMonth, value));
        }

        // 抽選は1ヶ月に2回（9章: 60秒の月なら開始時と30秒目）。月の長さを変えたシーンでも、月の半分ごとに引く
        float DrawIntervalSeconds()
        {
            if (_session == null) return WeatherLottery.DrawIntervalSeconds;
            return WeatherLottery.IntervalFor(_session.TotalSeconds / Mathf.Max(1, _session.TotalMonths));
        }

        // 切り替えにかける秒数。抽選の間かくが短いシーンでは、その 1/3 までに縮める（9章の 60秒の月なら 10秒のまま）
        float TransitionSeconds()
        {
            if (mode != Mode.Lottery) return transitionSeconds;
            return WeatherLottery.TransitionFor(transitionSeconds, DrawIntervalSeconds());
        }

        void SetBase(WeatherKind kind)
        {
            if (kind == BaseWeather) return;
            BaseWeather = kind;

            double? at = _session != null ? _session.ElapsedTime : (double?)null;
            Debug.Log($"[Weather] 天候 → {kind}" + (at.HasValue ? $"（{at.Value:0.000}秒）" : ""));
            PlaytestLog.Marker("weather", kind.ToString(), at);
            BaseWeatherChanged?.Invoke(kind);
        }

        // セッションが始まったあとはセッションの時計で進める（ポーズ中・3:00 以後は 0）。セッションがない・始まる前はふつうの時間
        float WeatherDeltaTime()
        {
            if (_session != null && (_session.IsPlaying || _session.IsResolving || _session.IsFinished))
                return _session.PlayDeltaSeconds;
            return Time.deltaTime;
        }

        WeatherLook ComposeLook()
        {
            WeatherLook look = WeatherLook.None;
            if (_blend.Rain > 0f) look = WeatherLook.Blend(look, rainLook, _blend.Rain);
            if (_blend.Wind > 0f) look = WeatherLook.Blend(look, windLook, _blend.Wind);
            if (_blend.Snow > 0f) look = WeatherLook.Blend(look, snowLook, _blend.Snow);
            return look;
        }

        void HandleDebugKeys()
        {
            if (!debugKeys || !(Application.isEditor || Debug.isDebugBuild)) return;
            if (debugModifier != KeyCode.None && !Input.GetKey(debugModifier)) return;
            if (Input.GetKeyDown(clearKey)) SetWeather(WeatherKind.Clear);
            else if (Input.GetKeyDown(rainKey)) SetWeather(WeatherKind.Rain);
            else if (Input.GetKeyDown(windKey)) SetWeather(WeatherKind.Wind);
            else if (Input.GetKeyDown(snowKey)) SetWeather(WeatherKind.Snow);
        }
    }
}
