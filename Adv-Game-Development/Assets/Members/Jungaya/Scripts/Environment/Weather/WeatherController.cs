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
          ・secondaryWeather: いっしょに重ねる2つ目の天候（複合天候。雨＋霧、紅葉吹雪＋風 など。抽選で comboChance の確率で付く）
          ・tertiaryWeather: さらに重ねる3つ目の天候（雷雨＋風＋霧 など。2つ目が付いたとき、tripleChance の確率で付く）
          ・visualWeather: 見た目の天候。ご加護タイム中だけ晴になる（9章「ご加護タイム中は visualWeather だけ晴へ遷移」）
          ・天候それぞれの強さ（0〜1）を 10秒かけて動かして、見た目の部品に配る
              天候は 晴／雨／風／雪（企画書 9章）と、追加の 雷雨／天気雨／霧／紅葉吹雪／吹雪／蛍
              WeatherParticles（雨粒・波紋・雪・葉・霧・蛍）／WeatherWindSway（木々のゆれ）／WeatherStreamers（吹き流し・紙垂）／WeatherGroundTint（濡れ・積雪）／
              WeatherLightning（稲光・落雷・雷鳴）／WeatherCustomerEffects（客のしぐさと足もとのエフェクト）／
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
        [Tooltip("Manual のとき、いっしょに重ねる2つ目の天候（複合天候）。なければ Clear。")]
        [SerializeField] WeatherKind manualSecondary = WeatherKind.Clear;
        [Tooltip("Manual のとき、さらに重ねる3つ目の天候。なければ Clear。")]
        [SerializeField] WeatherKind manualTertiary = WeatherKind.Clear;
        [Tooltip("抽選で晴でない天候が出たとき、2つ目の天候を重ねる確率（複合天候。雨＋霧、紅葉吹雪＋風 など）。0 なら重ねない。")]
        [SerializeField, Range(0f, 1f)] float comboChance = 0.4f;
        [Tooltip("2つ目が重なったとき、さらに3つ目を重ねる確率（雷雨＋風＋霧 など）。0 なら2つまで。")]
        [SerializeField, Range(0f, 1f)] float tripleChance = 0.4f;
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
        [SerializeField] WeatherLook thunderstormLook = WeatherLook.ThunderstormDefault;
        [SerializeField] WeatherLook sunshowerLook = WeatherLook.SunshowerDefault;
        [SerializeField] WeatherLook fogLook = WeatherLook.FogDefault;
        [SerializeField] WeatherLook autumnLeavesLook = WeatherLook.AutumnLeavesDefault;
        [SerializeField] WeatherLook blizzardLook = WeatherLook.BlizzardDefault;
        [SerializeField] WeatherLook firefliesLook = WeatherLook.FirefliesDefault;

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
        [Tooltip("次の天候へ（晴 → 雨 → 風 → 雪 → 雷雨 → 天気雨 → 霧 → 紅葉吹雪 → 吹雪 → 蛍 → 晴）。")]
        [SerializeField] KeyCode nextKey = KeyCode.F6;
        [Tooltip("前の天候へ。")]
        [SerializeField] KeyCode previousKey = KeyCode.F7;
        [Tooltip("重ねる2つ目の天候を、次へ送る（重ねられないものは飛ばす。ひとまわりすると「なし」にもどる）。")]
        [SerializeField] KeyCode secondaryKey = KeyCode.F8;
        [Tooltip("重ねる3つ目の天候を、次へ送る（2つ目があるときだけ）。")]
        [SerializeField] KeyCode tertiaryKey = KeyCode.F10;

        readonly WeatherBlend _blend = new WeatherBlend();
        GameSession _session;
        GokagoTime _hookedGokago;
        bool _blessing;
        int _lastDraw = -1;
        bool _drawPending;
        WeatherLightning _lightning;

        // 今の天候（抽選・手動で決まったもの）
        public WeatherKind BaseWeather { get; private set; }
        // いっしょに重ねている2つ目の天候（複合天候）。なければ Clear
        public WeatherKind SecondaryWeather { get; private set; }
        // 見た目の天候。ご加護タイム中は晴
        public WeatherKind VisualWeather => _blessing ? WeatherKind.Clear : BaseWeather;
        public WeatherKind VisualSecondary => _blessing ? WeatherKind.Clear : SecondaryWeather;
        // さらに重ねている3つ目の天候。なければ Clear
        public WeatherKind TertiaryWeather { get; private set; }
        public WeatherKind VisualTertiary => _blessing ? WeatherKind.Clear : TertiaryWeather;
        /*
            見た目の部品が読む量
              Rain / Wind / Snow は、雨粒・ゆれ・雪を動かす量（チャンネル）。雷雨や吹雪のぶんも入っている（WeatherBlend）
              雷雨と吹雪では Rain / Snow が 1 をこえる（ふつうの雨・雪より強い）
              そのほかは、その天候だけの強さ（0〜1）
        */
        public float Rain => _blend.RainChannel;
        public float Wind => _blend.WindChannel;
        public float Snow => _blend.SnowChannel;
        public float Storm => _blend.Of(WeatherKind.Thunderstorm);
        public float Sunshower => _blend.Of(WeatherKind.Sunshower);
        public float SunshowerShare => _blend.SunshowerShare;
        public float Fog => _blend.Of(WeatherKind.Fog);
        public float Leaves => _blend.Of(WeatherKind.AutumnLeaves);
        public float Blizzard => _blend.Of(WeatherKind.Blizzard);
        public float Fireflies => _blend.Of(WeatherKind.Fireflies);
        // その天候の強さ（0〜1）
        public float StrengthOf(WeatherKind kind) => _blend.Of(kind);
        // 風が吹いていく向き（長さ1、水平）
        public Vector3 WindDirection
        {
            get
            {
                Vector3 d = new Vector3(windDirection.x, 0f, windDirection.z);
                return d.sqrMagnitude > 0.0001f ? d.normalized : Vector3.right;
            }
        }

        // baseWeather が変わった（予告アイコン・ログ用）。2つ目の天候だけが変わったときも呼ぶ（SecondaryWeather を見る）
        public event Action<WeatherKind> BaseWeatherChanged;

        readonly WeatherLook[] _looks = new WeatherLook[WeatherBlend.KindCount];
        readonly float[] _weights = new float[WeatherBlend.KindCount];

        void Awake()
        {
            if (Instance == null) Instance = this;
            BaseWeather = mode == Mode.Manual ? manualWeather : WeatherKind.Clear;
            SecondaryWeather = WeatherKind.Clear;
            TertiaryWeather = WeatherKind.Clear;
            if (mode == Mode.Manual) SetBase(manualWeather, manualSecondary, manualTertiary);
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

            _blend.Step(VisualWeather, WeatherDeltaTime(), _blessing ? Mathf.Min(blessingClearSeconds, TransitionSeconds()) : TransitionSeconds(), VisualSecondary, VisualTertiary);

            // 輪郭の見た目には使わない目じるし（計測 HUD と CSV 用。OutlineWeather のコメント）
            OutlineWeather.RainAmount = Mathf.Clamp01(_blend.RainChannel);
            if (dayCycle != null) dayCycle.Weather = ComposeLook();
        }

        // ステージの天候の決まり（StageRuntime が入れる）。null なら、Inspector の comboChance・tripleChance と月の表のまま
        public WeatherStageRule StageRule { get; private set; }

        // ステージの天候の決まりを入れる。抽選（Lottery）のときだけ効く。null でもとにもどす
        public void ApplyStageRule(WeatherStageRule rule)
        {
            StageRule = rule;
        }

        // 天候を手で決める（Lottery のときは次の抽選で上書きされる）。instant なら遷移なしで切り替える
        // secondary・tertiary は、いっしょに重ねる2つ目・3つ目の天候（複合天候）。重ねられない組み合わせなら、そのぶんは重ねない
        public void SetWeather(WeatherKind kind, bool instant = false, WeatherKind secondary = WeatherKind.Clear,
            WeatherKind tertiary = WeatherKind.Clear)
        {
            manualWeather = kind;
            manualSecondary = secondary;
            manualTertiary = tertiary;
            SetBase(kind, secondary, tertiary);
            if (instant) _blend.Snap(VisualWeather, VisualSecondary, VisualTertiary);
        }

        void BuildOverlays()
        {
            Ensure<WeatherParticles>();
            Ensure<WeatherWindSway>();
            Ensure<WeatherGroundTint>();
            Ensure<WeatherAmbience>();
            Ensure<WeatherStreamers>();
            Ensure<WeatherLightning>();
            Ensure<WeatherCustomerEffects>();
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
                SetBase(manualWeather, manualSecondary, manualTertiary);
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
            // 同じ乱数から順に引く: 天候 → 2つ目を重ねるか → 2つ目 → 3つ目を重ねるか → 3つ目（計測プレイでは、同じシードなら同じ結果になる）
            DeterministicRandom rng = PlaytestRandom.TryFor(PlaytestStreams.Weather, draw);
            int month = _session.CurrentMonth;
            // ステージの決まりがあれば、出やすさ・激しさ・重なりやすさはそちらで決める
            WeatherStageRule rule = StageRule;
            bool severe = rule == null || rule.allowSevere;
            float combo = rule != null ? rule.comboChance : comboChance;
            float triple = rule != null ? rule.tripleChance : tripleChance;

            WeatherKind kind = rule != null
                ? WeatherLottery.Pick(month, PlaytestRandom.Value(rng), rule)
                : WeatherLottery.Pick(month, PlaytestRandom.Value(rng));
            WeatherKind secondary = WeatherKind.Clear;
            if (kind != WeatherKind.Clear && PlaytestRandom.Value(rng) < combo)
                secondary = WeatherLottery.PickSecondary(month, kind, PlaytestRandom.Value(rng), severe);
            WeatherKind tertiary = WeatherKind.Clear;
            if (secondary != WeatherKind.Clear && PlaytestRandom.Value(rng) < triple)
                tertiary = WeatherLottery.PickTertiary(month, kind, secondary, PlaytestRandom.Value(rng), severe);
            SetBase(kind, secondary, tertiary);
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

        void SetBase(WeatherKind kind, WeatherKind secondary = WeatherKind.Clear, WeatherKind tertiary = WeatherKind.Clear)
        {
            if (!WeatherLottery.CanCombine(kind, secondary)) secondary = WeatherKind.Clear;
            // 3つ目は、2つ目があって、3つのどの2つも重ねられるときだけ
            if (secondary == WeatherKind.Clear || !WeatherLottery.CanCombine(kind, secondary, tertiary)) tertiary = WeatherKind.Clear;
            if (kind == BaseWeather && secondary == SecondaryWeather && tertiary == TertiaryWeather) return;
            BaseWeather = kind;
            SecondaryWeather = secondary;
            TertiaryWeather = tertiary;

            string label = kind.ToString();
            if (secondary != WeatherKind.Clear) label += "+" + secondary;
            if (tertiary != WeatherKind.Clear) label += "+" + tertiary;
            double? at = _session != null ? _session.ElapsedTime : (double?)null;
            Debug.Log($"[Weather] 天候 → {label}" + (at.HasValue ? $"（{at.Value:0.000}秒）" : ""));
            PlaytestLog.Marker("weather", label, at);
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
            // 複合天候や切り替えの途中では、いくつかの天候の補正を強さの重みで混ぜる
            _weights[0] = 0f;
            for (int i = 1; i < WeatherBlend.KindCount; i++)
            {
                var kind = (WeatherKind)i;
                _weights[i] = _blend.Of(kind);
                if (_weights[i] > 0f) _looks[i] = LookFor(kind);
            }
            WeatherLook look = WeatherLook.Combine(_looks, _weights);

            // 稲光は、色やフォグは変えずに、明るさだけを一瞬足す
            if (_lightning == null) _lightning = GetComponentInChildren<WeatherLightning>();
            return _lightning != null ? look.WithFlash(_lightning.Flash) : look;
        }

        WeatherLook LookFor(WeatherKind kind)
        {
            switch (kind)
            {
                case WeatherKind.Rain: return rainLook;
                case WeatherKind.Wind: return windLook;
                case WeatherKind.Snow: return snowLook;
                case WeatherKind.Thunderstorm: return thunderstormLook;
                case WeatherKind.Sunshower: return sunshowerLook;
                case WeatherKind.Fog: return fogLook;
                case WeatherKind.AutumnLeaves: return autumnLeavesLook;
                case WeatherKind.Blizzard: return blizzardLook;
                case WeatherKind.Fireflies: return firefliesLook;
                default: return WeatherLook.None;
            }
        }

        void HandleDebugKeys()
        {
            if (!debugKeys || !(Application.isEditor || Debug.isDebugBuild)) return;
            if (debugModifier != KeyCode.None && !Input.GetKey(debugModifier)) return;
            if (Input.GetKeyDown(clearKey)) SetWeather(WeatherKind.Clear);
            else if (Input.GetKeyDown(nextKey)) SetWeather(Cycle(BaseWeather, 1));
            else if (Input.GetKeyDown(previousKey)) SetWeather(Cycle(BaseWeather, -1));
            else if (Input.GetKeyDown(secondaryKey)) SetWeather(BaseWeather, false, NextSecondary(BaseWeather, SecondaryWeather));
            else if (Input.GetKeyDown(tertiaryKey))
                SetWeather(BaseWeather, false, SecondaryWeather, NextTertiary(BaseWeather, SecondaryWeather, TertiaryWeather));
        }

        // 重ねる3つ目の天候を次へ送る。2つ目がなければ重ねない。ひとまわりしたら Clear
        public static WeatherKind NextTertiary(WeatherKind primary, WeatherKind secondary, WeatherKind current)
        {
            if (secondary == WeatherKind.Clear) return WeatherKind.Clear;
            for (int i = (int)current + 1; i < WeatherBlend.KindCount; i++)
            {
                var kind = (WeatherKind)i;
                if (WeatherLottery.CanCombine(primary, kind) && WeatherLottery.CanCombine(secondary, kind)) return kind;
            }
            return WeatherKind.Clear;
        }

        // 重ねる2つ目の天候を次へ送る。primary に重ねられないものは飛ばす。ひとまわりしたら Clear（重ねない）
        public static WeatherKind NextSecondary(WeatherKind primary, WeatherKind current)
        {
            for (int i = (int)current + 1; i < WeatherBlend.KindCount; i++)
                if (WeatherLottery.CanCombine(primary, (WeatherKind)i)) return (WeatherKind)i;
            return WeatherKind.Clear;
        }

        // 天候を step だけ先へ（マイナスなら前へ）送る。最後の次は晴にもどる
        public static WeatherKind Cycle(WeatherKind kind, int step)
        {
            int n = WeatherBlend.KindCount;
            return (WeatherKind)((((int)kind + step) % n + n) % n);
        }
    }
}
