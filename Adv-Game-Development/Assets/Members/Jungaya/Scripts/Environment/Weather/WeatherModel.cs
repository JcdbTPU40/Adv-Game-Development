using System;
using System.Collections.Generic;
using UnityEngine;

namespace Toufuku.Scenery
{
    /*
        天候の種類。晴が基準で、ほかは上から重ねるオーバーレイ
          ・雨・風・雪は企画書 v8 9章にある天候。そのあとの6つは、企画書にない追加の天候
          ・シーンに番号で保存されるので、ならべかえないこと（足すときは最後に足す）
    */
    public enum WeatherKind
    {
        Clear,
        Rain,
        Wind,
        Snow,
        Thunderstorm,   // 雷雨: 強い雨 ＋ 風 ＋ 稲光と遠雷
        Sunshower,      // 天気雨（狐の嫁入り）: 晴れたまま光る雨。狐火が昼でも灯る
        Fog,            // 霧: 奥から白くかすむ
        AutumnLeaves,   // 紅葉吹雪: 赤や黄の葉がゆっくり舞い落ちる
        Blizzard,       // 吹雪: 横なぐりの雪 ＋ 強い風
        Fireflies,      // 蛍: 暗いときだけ、光がただよう
    }

    /*
        天候それぞれの強さ（0〜1）
          ・目標の天候の強さだけを 1 へ、ほかを 0 へ、同じ速さで動かす（雨→雪なら、雨が引きながら雪が強まる）
          ・seconds 秒で 0 から 1 まで動く（9章「切り替えは10秒かけて遷移させる」）
          ・雨粒・ゆれ・雪などの部品は「雨」「風」「雪」の3つの量（チャンネル）で動く。雷雨や吹雪は、その組み合わせで作る
    */
    public class WeatherBlend
    {
        public const int KindCount = 10;

        // 雷雨の雨は、ふつうの雨より強い。吹雪の雪も同じ
        public const float StormRain = 1.3f;
        public const float StormWind = 0.45f;
        public const float SunshowerRain = 0.6f;
        public const float BlizzardSnow = 1.3f;
        public const float BlizzardWind = 0.9f;
        public const float LeavesWind = 0.2f;

        readonly float[] _strength = new float[KindCount];

        public float Rain => _strength[(int)WeatherKind.Rain];
        public float Wind => _strength[(int)WeatherKind.Wind];
        public float Snow => _strength[(int)WeatherKind.Snow];

        public bool IsClear
        {
            get
            {
                for (int i = 1; i < KindCount; i++)
                    if (_strength[i] > 0f) return false;
                return true;
            }
        }

        // その天候の強さ。晴は、ほかがぜんぶ 0 のときだけ 1
        public float Of(WeatherKind kind)
        {
            if (kind == WeatherKind.Clear) return IsClear ? 1f : 0f;
            return _strength[(int)kind];
        }

        // 雨粒・濡れ・雨音の量。雨 ＋ 雷雨（強め）＋ 天気雨（弱め）
        public float RainChannel => Rain + Of(WeatherKind.Thunderstorm) * StormRain + Of(WeatherKind.Sunshower) * SunshowerRain;

        // 木々のゆれ・吹き流し・風音の量（1 まで）。風 ＋ 雷雨 ＋ 吹雪 ＋ 紅葉吹雪（そよ風）
        public float WindChannel => Mathf.Min(1f, Wind + Of(WeatherKind.Thunderstorm) * StormWind
            + Of(WeatherKind.Blizzard) * BlizzardWind + Of(WeatherKind.AutumnLeaves) * LeavesWind);

        // 雪・積雪の量。雪 ＋ 吹雪（強め）
        public float SnowChannel => Snow + Of(WeatherKind.Blizzard) * BlizzardSnow;

        // 雨のうち、天気雨のぶんの割合（0〜1）。雨粒を光らせる色に使う
        public float SunshowerShare
        {
            get
            {
                float rain = RainChannel;
                return rain > 0.0001f ? Mathf.Clamp01(Of(WeatherKind.Sunshower) * SunshowerRain / rain) : 0f;
            }
        }

        // secondary・tertiary は、いっしょに重ねる2つ目・3つ目の天候（複合天候）。なければ Clear
        public void Step(WeatherKind target, float deltaSeconds, float seconds,
            WeatherKind secondary = WeatherKind.Clear, WeatherKind tertiary = WeatherKind.Clear)
        {
            if (deltaSeconds <= 0f) return;
            float step = seconds > 0f ? deltaSeconds / seconds : 1f;
            for (int i = 1; i < KindCount; i++)
            {
                bool on = i == (int)target || i == (int)secondary || i == (int)tertiary;
                _strength[i] = Mathf.MoveTowards(_strength[i], on ? 1f : 0f, step);
            }
        }

        // すぐにその天候にする（リトライ・エディタの確認用）
        public void Snap(WeatherKind target, WeatherKind secondary = WeatherKind.Clear, WeatherKind tertiary = WeatherKind.Clear)
        {
            for (int i = 1; i < KindCount; i++)
                _strength[i] = i == (int)target || i == (int)secondary || i == (int)tertiary ? 1f : 0f;
        }
    }

    /*
        ステージごとの天候の決まり（StageCatalog に書いて、StageRuntime が WeatherController に入れる）
        ステージが上がるほど、天候が出やすく・重なりやすく・激しくなるようにする
          ・weatherChance: 1回の抽選で、晴でない天候が出る確率。0 ならずっと晴
          ・allowSevere: 激しい天候（雷雨・吹雪）を出すか
          ・thunderstormChance: 1回の抽選で、月に関係なく雷雨（落雷）にする確率。allowSevere が ON のときだけ効く
              月ごとの表では雷雨は6月にしかなく、6月（1ヶ月目）は開始の段階学習で晴にしているので、これがないと雷雨はほとんど出ない
          ・comboChance / tripleChance: 2つ目・3つ目の天候を重ねる確率（複合天候）
        どの天候が出るかは、今までどおり月ごとの表（WeatherLottery）のわりあいで決まる
    */
    [Serializable]
    public class WeatherStageRule
    {
        [Tooltip("1回の抽選で、晴でない天候が出る確率。0 ならずっと晴")]
        [Range(0f, 1f)] public float weatherChance = 0.6f;
        [Tooltip("激しい天候（雷雨・吹雪）を出すか")]
        public bool allowSevere = true;
        [Tooltip("1回の抽選で、月に関係なく雷雨（落雷）にする確率。激しい天候が ON のときだけ効く")]
        [Range(0f, 1f)] public float thunderstormChance;
        [Tooltip("晴でない天候が出たとき、2つ目の天候を重ねる確率")]
        [Range(0f, 1f)] public float comboChance = 0.4f;
        [Tooltip("2つ目が重なったとき、さらに3つ目を重ねる確率")]
        [Range(0f, 1f)] public float tripleChance = 0.4f;
    }

    /*
        天候の抽選（企画書 v8 9章「追加時の抽選ルール」）
          ・1ヶ月に2回引く（60秒の月なら、開始時と30秒目）
          ・1ヶ月目=6月、2ヶ月目=11月、3ヶ月目=1月
          ・企画書（付録B WEATHER.PROB）にあるのは 晴／雨、晴／風、晴／雪 の率だけ（それも仮値で承認待ち）
            ここの率は、追加の天候を入れるために置きなおした仮値。企画で決まったら、下の表を書きかえる
    */
    public static class WeatherLottery
    {
        public const float DrawIntervalSeconds = 30f;
        public const float TransitionSeconds = 10f;

        public readonly struct Entry
        {
            public readonly WeatherKind Kind;
            public readonly float Probability;

            public Entry(WeatherKind kind, float probability)
            {
                Kind = kind;
                Probability = probability;
            }
        }

        // 6月: 梅雨。雨の仲間が多い
        static readonly Entry[] June =
        {
            new Entry(WeatherKind.Clear, 0.36f),
            new Entry(WeatherKind.Rain, 0.2f),
            new Entry(WeatherKind.Sunshower, 0.14f),
            new Entry(WeatherKind.Thunderstorm, 0.12f),
            new Entry(WeatherKind.Fog, 0.09f),
            new Entry(WeatherKind.Fireflies, 0.09f),
        };

        // 11月: 風と紅葉
        static readonly Entry[] November =
        {
            new Entry(WeatherKind.Clear, 0.4f),
            new Entry(WeatherKind.AutumnLeaves, 0.25f),
            new Entry(WeatherKind.Wind, 0.22f),
            new Entry(WeatherKind.Fog, 0.13f),
        };

        // 1月: 雪
        static readonly Entry[] January =
        {
            new Entry(WeatherKind.Clear, 0.4f),
            new Entry(WeatherKind.Snow, 0.36f),
            new Entry(WeatherKind.Blizzard, 0.24f),
        };

        static readonly Entry[] ClearOnly = { new Entry(WeatherKind.Clear, 1f) };

        // その月の天候と確率（合計 1）
        public static IReadOnlyList<Entry> TableFor(int month)
        {
            switch (month)
            {
                case 1: return June;
                case 2: return November;
                case 3: return January;
                default: return ClearOnly;
            }
        }

        // value01（0 以上 1 未満の乱数）から天候を決める。表の上から順に、確率のはばを積んでいく
        public static WeatherKind Pick(int month, float value01)
        {
            IReadOnlyList<Entry> table = TableFor(month);
            float edge = 0f;
            for (int i = 0; i < table.Count; i++)
            {
                edge += table[i].Probability;
                if (value01 < edge) return table[i].Kind;
            }
            return table[table.Count - 1].Kind;
        }

        // 激しい天候（ステージの決まりで出さないことがある）
        public static bool IsSevere(WeatherKind kind) => kind == WeatherKind.Thunderstorm || kind == WeatherKind.Blizzard;

        /*
            ステージの決まりつきの抽選
              ・value01 が weatherChance 以上なら晴
              ・それより小さければ、その月の表の晴でない天候から、表のわりあいのまま選ぶ（allowSevere が OFF なら雷雨・吹雪をのぞく）
              ・選べる天候がなければ晴
        */
        public static WeatherKind Pick(int month, float value01, float weatherChance, bool allowSevere)
        {
            weatherChance = Mathf.Clamp01(weatherChance);
            if (weatherChance <= 0f || value01 >= weatherChance) return WeatherKind.Clear;

            IReadOnlyList<Entry> table = TableFor(month);
            float total = 0f;
            for (int i = 0; i < table.Count; i++)
                if (IsAllowed(table[i].Kind, allowSevere)) total += table[i].Probability;
            if (total <= 0f) return WeatherKind.Clear;

            // 0〜weatherChance の乱数を、選べる天候の確率のはばに引きのばす
            float target = value01 / weatherChance * total;
            float edge = 0f;
            WeatherKind last = WeatherKind.Clear;
            for (int i = 0; i < table.Count; i++)
            {
                if (!IsAllowed(table[i].Kind, allowSevere)) continue;
                last = table[i].Kind;
                edge += table[i].Probability;
                if (target < edge) return last;
            }
            return last;
        }

        /*
            ステージの決まりで引く
              ・value01 が thunderstormChance より小さければ、月に関係なく雷雨（allowSevere が ON のとき）
              ・それ以外は、残りの乱数のはばで、上の Pick（weatherChance と月ごとの表）と同じに引く
        */
        public static WeatherKind Pick(int month, float value01, WeatherStageRule rule)
        {
            if (rule == null) return Pick(month, value01);

            float thunder = rule.allowSevere ? Mathf.Clamp01(rule.thunderstormChance) : 0f;
            if (value01 < thunder) return WeatherKind.Thunderstorm;
            if (thunder >= 1f) return WeatherKind.Thunderstorm;
            return Pick(month, (value01 - thunder) / (1f - thunder), rule.weatherChance, rule.allowSevere);
        }

        static bool IsAllowed(WeatherKind kind, bool allowSevere)
        {
            return kind != WeatherKind.Clear && (allowSevere || !IsSevere(kind));
        }

        /*
            複合天候: primary に重ねる2つ目の天候を決める。重ねられるものがなければ Clear
              （天候は3つまで重なる。3つ目は PickTertiary）
              ・候補は、その月の表にある天候 ＋ どの月でも重ねられる 風・霧
              ・同じ仲間どうしは重ねない（雨・雷雨・天気雨／雪・吹雪／風・吹雪）。晴にも重ねない
              ・候補の中からは同じ確率で選ぶ
        */
        public static WeatherKind PickSecondary(int month, WeatherKind primary, float value01, bool allowSevere = true)
        {
            return PickExtra(month, primary, WeatherKind.Clear, value01, allowSevere);
        }

        // 3つ目の天候を決める。primary と secondary のどちらとも重ねられるものから選ぶ。なければ Clear
        public static WeatherKind PickTertiary(int month, WeatherKind primary, WeatherKind secondary, float value01, bool allowSevere = true)
        {
            if (secondary == WeatherKind.Clear) return WeatherKind.Clear;
            return PickExtra(month, primary, secondary, value01, allowSevere);
        }

        static WeatherKind PickExtra(int month, WeatherKind primary, WeatherKind secondary, float value01, bool allowSevere)
        {
            if (primary == WeatherKind.Clear) return WeatherKind.Clear;

            var candidates = new List<WeatherKind>();
            IReadOnlyList<Entry> table = TableFor(month);
            for (int i = 0; i < table.Count; i++)
            {
                if (!allowSevere && IsSevere(table[i].Kind)) continue;
                AddCandidate(candidates, table[i].Kind, primary, secondary);
            }
            AddCandidate(candidates, WeatherKind.Wind, primary, secondary);
            AddCandidate(candidates, WeatherKind.Fog, primary, secondary);
            if (candidates.Count == 0) return WeatherKind.Clear;

            int index = Mathf.Clamp(Mathf.FloorToInt(value01 * candidates.Count), 0, candidates.Count - 1);
            return candidates[index];
        }

        static void AddCandidate(List<WeatherKind> list, WeatherKind kind, WeatherKind primary, WeatherKind secondary)
        {
            if (kind == WeatherKind.Clear || !CanCombine(primary, kind) || list.Contains(kind)) return;
            if (secondary != WeatherKind.Clear && !CanCombine(secondary, kind)) return;
            list.Add(kind);
        }

        // 3つを重ねてよいか。どの2つを取っても重ねられること（c が Clear なら、a と b だけを見る）
        public static bool CanCombine(WeatherKind a, WeatherKind b, WeatherKind c)
        {
            if (c == WeatherKind.Clear) return CanCombine(a, b);
            return CanCombine(a, b) && CanCombine(a, c) && CanCombine(b, c);
        }

        // その2つを重ねてよいか。同じ天候・同じ仲間どうしは重ねない
        public static bool CanCombine(WeatherKind a, WeatherKind b)
        {
            if (a == b || a == WeatherKind.Clear || b == WeatherKind.Clear) return false;
            if (IsRainFamily(a) && IsRainFamily(b)) return false;
            if (IsSnowFamily(a) && IsSnowFamily(b)) return false;
            // 吹雪には風がもう入っている
            if ((a == WeatherKind.Wind && b == WeatherKind.Blizzard) || (a == WeatherKind.Blizzard && b == WeatherKind.Wind)) return false;
            return true;
        }

        static bool IsRainFamily(WeatherKind k) => k == WeatherKind.Rain || k == WeatherKind.Thunderstorm || k == WeatherKind.Sunshower;
        static bool IsSnowFamily(WeatherKind k) => k == WeatherKind.Snow || k == WeatherKind.Blizzard;

        // 抽選の間かく。1ヶ月に2回なので、月の長さの半分（60秒の月なら 30秒）
        public static float IntervalFor(float secondsPerMonth)
        {
            return Mathf.Max(1f, secondsPerMonth * 0.5f);
        }

        // 切り替えにかける秒数。抽選の間かくの 1/3 をこえない（30秒の間かくなら 10秒のまま）
        public static float TransitionFor(float transitionSeconds, float intervalSeconds)
        {
            return Mathf.Min(transitionSeconds, intervalSeconds / 3f);
        }

        // セッションの秒から、何回目の抽選か（0 始まり）
        public static int DrawIndex(float elapsedSeconds, float intervalSeconds = DrawIntervalSeconds)
        {
            return Mathf.FloorToInt(Mathf.Max(0f, elapsedSeconds) / Mathf.Max(0.01f, intervalSeconds));
        }
    }

    /*
        天候がライティングにかける補正（9章「雨・風・雪は別ライティングを焼かず…オーバーレイとして合成する」）
          ・DayCycleController が時刻のプロファイルを補間したあとに掛ける。時刻4プロファイルはそのまま
          ・変えるのはライト・環境光・空・フォグだけ。ポストエフェクト（露出・彩度）は使わない
            輪郭は不透明の直後に合成されるので、ポストで暗くすると輪郭の明度まで落ちる（6章・9章、Docs/59）
    */
    [Serializable]
    public struct WeatherLook
    {
        [Tooltip("主光源（太陽・月）の明るさにかける倍率。")]
        [Range(0f, 3f)] public float lightScale;
        [Tooltip("影の濃さにかける倍率。")]
        [Range(0f, 2f)] public float shadowScale;
        [Tooltip("環境光にかける倍率。")]
        [Range(0f, 3f)] public float ambientScale;
        [Tooltip("空の明るさにかける倍率。")]
        [Range(0f, 3f)] public float skyExposureScale;
        [ColorUsage(false)] public Color skyTint;
        [Tooltip("空の色を skyTint へ寄せる割合。")]
        [Range(0f, 1f)] public float skyTintAmount;
        [ColorUsage(false)] public Color fogColor;
        [Tooltip("フォグの色を fogColor へ寄せる割合。")]
        [Range(0f, 1f)] public float fogColorAmount;
        [Tooltip("フォグの濃さに足す量。")]
        [Range(0f, 0.05f)] public float fogDensityAdd;
        [Tooltip("灯籠・篝火・狐火の明るさ（DayCycleController.PracticalLightScale）に足す量。暗い天候や天気雨で灯りを目立たせる。")]
        [Range(0f, 3f)] public float practicalLightAdd;

        // 補正なし（晴）
        public static WeatherLook None => new WeatherLook
        {
            lightScale = 1f,
            shadowScale = 1f,
            ambientScale = 1f,
            skyExposureScale = 1f,
            skyTint = Color.gray,
            skyTintAmount = 0f,
            fogColor = Color.gray,
            fogColorAmount = 0f,
            fogDensityAdd = 0f,
            practicalLightAdd = 0f,
        };

        public static WeatherLook RainDefault => new WeatherLook
        {
            lightScale = 0.72f,
            shadowScale = 0.5f,
            ambientScale = 0.9f,
            skyExposureScale = 0.6f,
            skyTint = new Color(0.45f, 0.48f, 0.52f),
            skyTintAmount = 0.8f,
            fogColor = new Color(0.55f, 0.6f, 0.66f),
            fogColorAmount = 0.8f,
            fogDensityAdd = 0.012f,
            practicalLightAdd = 0.3f,
        };

        public static WeatherLook WindDefault => new WeatherLook
        {
            lightScale = 0.95f,
            shadowScale = 1f,
            ambientScale = 1f,
            skyExposureScale = 0.95f,
            skyTint = Color.gray,
            skyTintAmount = 0f,
            fogColor = new Color(0.72f, 0.68f, 0.6f),
            fogColorAmount = 0.4f,
            fogDensityAdd = 0.003f,
            practicalLightAdd = 0f,
        };

        public static WeatherLook SnowDefault => new WeatherLook
        {
            lightScale = 0.75f,
            shadowScale = 0.4f,
            ambientScale = 1.1f,
            skyExposureScale = 0.8f,
            skyTint = new Color(0.7f, 0.72f, 0.76f),
            skyTintAmount = 0.7f,
            fogColor = new Color(0.85f, 0.88f, 0.92f),
            fogColorAmount = 0.85f,
            fogDensityAdd = 0.014f,
            practicalLightAdd = 0.2f,
        };

        // 雷雨: 雨より暗い。稲光は WeatherLightning が、この上から一瞬だけ明るくする
        public static WeatherLook ThunderstormDefault => new WeatherLook
        {
            lightScale = 0.55f,
            shadowScale = 0.4f,
            ambientScale = 0.78f,
            skyExposureScale = 0.4f,
            skyTint = new Color(0.3f, 0.32f, 0.38f),
            skyTintAmount = 0.9f,
            fogColor = new Color(0.4f, 0.44f, 0.5f),
            fogColorAmount = 0.85f,
            fogDensityAdd = 0.015f,
            practicalLightAdd = 0.6f,
        };

        // 天気雨: 晴れたまま。少し金色がかって、狐火・灯籠が昼でも灯る
        public static WeatherLook SunshowerDefault => new WeatherLook
        {
            lightScale = 1.08f,
            shadowScale = 1f,
            ambientScale = 1.05f,
            skyExposureScale = 1.05f,
            skyTint = new Color(0.95f, 0.85f, 0.6f),
            skyTintAmount = 0.25f,
            fogColor = new Color(1f, 0.93f, 0.75f),
            fogColorAmount = 0.35f,
            fogDensityAdd = 0.002f,
            practicalLightAdd = 1.3f,
        };

        // 霧: 影がうすくなって、奥が白くかすむ
        public static WeatherLook FogDefault => new WeatherLook
        {
            lightScale = 0.7f,
            shadowScale = 0.25f,
            ambientScale = 1f,
            skyExposureScale = 0.85f,
            skyTint = new Color(0.8f, 0.82f, 0.84f),
            skyTintAmount = 0.85f,
            fogColor = new Color(0.86f, 0.88f, 0.9f),
            fogColorAmount = 0.95f,
            fogDensityAdd = 0.022f,
            practicalLightAdd = 0.5f,
        };

        // 紅葉吹雪: 少しあたたかい色
        public static WeatherLook AutumnLeavesDefault => new WeatherLook
        {
            lightScale = 1f,
            shadowScale = 1f,
            ambientScale = 1f,
            skyExposureScale = 1f,
            skyTint = new Color(0.95f, 0.7f, 0.45f),
            skyTintAmount = 0.2f,
            fogColor = new Color(0.92f, 0.72f, 0.5f),
            fogColorAmount = 0.3f,
            fogDensityAdd = 0.001f,
            practicalLightAdd = 0f,
        };

        // 吹雪: 雪より白く、遠くが見えない
        public static WeatherLook BlizzardDefault => new WeatherLook
        {
            lightScale = 0.65f,
            shadowScale = 0.25f,
            ambientScale = 1.12f,
            skyExposureScale = 0.75f,
            skyTint = new Color(0.8f, 0.82f, 0.86f),
            skyTintAmount = 0.9f,
            fogColor = new Color(0.9f, 0.92f, 0.95f),
            fogColorAmount = 0.95f,
            fogDensityAdd = 0.02f,
            practicalLightAdd = 0.4f,
        };

        // 蛍: ライティングは変えない（光るのは蛍だけ）
        public static WeatherLook FirefliesDefault => None;

        // a から b へ t（0〜1）だけ寄せる。色は「寄せる割合」で重みをつけて混ぜる（割合 0 の側の色が混ざらないように）
        public static WeatherLook Blend(WeatherLook a, WeatherLook b, float t)
        {
            t = Mathf.Clamp01(t);
            return new WeatherLook
            {
                lightScale = Mathf.Lerp(a.lightScale, b.lightScale, t),
                shadowScale = Mathf.Lerp(a.shadowScale, b.shadowScale, t),
                ambientScale = Mathf.Lerp(a.ambientScale, b.ambientScale, t),
                skyExposureScale = Mathf.Lerp(a.skyExposureScale, b.skyExposureScale, t),
                skyTint = WeightedColor(a.skyTint, a.skyTintAmount, b.skyTint, b.skyTintAmount, t),
                skyTintAmount = Mathf.Lerp(a.skyTintAmount, b.skyTintAmount, t),
                fogColor = WeightedColor(a.fogColor, a.fogColorAmount, b.fogColor, b.fogColorAmount, t),
                fogColorAmount = Mathf.Lerp(a.fogColorAmount, b.fogColorAmount, t),
                fogDensityAdd = Mathf.Lerp(a.fogDensityAdd, b.fogDensityAdd, t),
                practicalLightAdd = Mathf.Lerp(a.practicalLightAdd, b.practicalLightAdd, t),
            };
        }

        /*
            複合天候: いくつかの補正を、強さの重みで平均する
              ・色や明るさは平均（雨＋霧なら、そのあいだの見た目）
              ・フォグの濃さと灯りは、いちばん強いものに合わせる（重ねたのに晴れて見えないように）
              ・強さの合計が 1 より小さいあいだは、そのぶん晴へ寄せる（切り替えの途中）
        */
        public static WeatherLook Combine(IReadOnlyList<WeatherLook> looks, IReadOnlyList<float> weights)
        {
            float sum = 0f, fog = 0f, practical = 0f;
            WeatherLook average = None;
            for (int i = 0; i < looks.Count; i++)
            {
                float w = weights[i];
                if (w <= 0f) continue;
                sum += w;
                average = Blend(average, looks[i], w / sum);
                fog = Mathf.Max(fog, looks[i].fogDensityAdd * Mathf.Min(1f, w));
                practical = Mathf.Max(practical, looks[i].practicalLightAdd * Mathf.Min(1f, w));
            }
            if (sum <= 0f) return None;

            WeatherLook result = Blend(None, average, Mathf.Min(1f, sum));
            result.fogDensityAdd = fog;
            result.practicalLightAdd = practical;
            return result;
        }

        // 稲光: flash（0〜1）のぶんだけ、ライト・環境光・空を明るくする。色やフォグは変えない
        public WeatherLook WithFlash(float flash)
        {
            if (flash <= 0f) return this;
            WeatherLook look = this;
            look.lightScale += flash * 1.4f;
            look.ambientScale += flash * 0.8f;
            look.skyExposureScale += flash * 1.8f;
            return look;
        }

        static Color WeightedColor(Color a, float amountA, Color b, float amountB, float t)
        {
            float wa = amountA * (1f - t);
            float wb = amountB * t;
            float sum = wa + wb;
            return sum > 0.0001f ? (a * wa + b * wb) / sum : b;
        }
    }
}
