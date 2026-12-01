using System;
using UnityEngine;

namespace Toufuku.Scenery
{
    // 天候の種類（企画書 v8 9章）。晴が基準で、雨・風・雪は上から重ねるオーバーレイ
    public enum WeatherKind
    {
        Clear,
        Rain,
        Wind,
        Snow,
    }

    /*
        雨・風・雪それぞれの強さ（0〜1）
          ・目標の天候の強さだけを 1 へ、ほかを 0 へ、同じ速さで動かす（雨→雪なら、雨が引きながら雪が強まる）
          ・seconds 秒で 0 から 1 まで動く（9章「切り替えは10秒かけて遷移させる」）
    */
    public class WeatherBlend
    {
        public float Rain { get; private set; }
        public float Wind { get; private set; }
        public float Snow { get; private set; }

        public bool IsClear => Rain <= 0f && Wind <= 0f && Snow <= 0f;

        public float Of(WeatherKind kind)
        {
            switch (kind)
            {
                case WeatherKind.Rain: return Rain;
                case WeatherKind.Wind: return Wind;
                case WeatherKind.Snow: return Snow;
                default: return IsClear ? 1f : 0f;
            }
        }

        public void Step(WeatherKind target, float deltaSeconds, float seconds)
        {
            if (deltaSeconds <= 0f) return;
            float step = seconds > 0f ? deltaSeconds / seconds : 1f;
            Rain = Mathf.MoveTowards(Rain, target == WeatherKind.Rain ? 1f : 0f, step);
            Wind = Mathf.MoveTowards(Wind, target == WeatherKind.Wind ? 1f : 0f, step);
            Snow = Mathf.MoveTowards(Snow, target == WeatherKind.Snow ? 1f : 0f, step);
        }

        // すぐにその天候にする（リトライ・エディタの確認用）
        public void Snap(WeatherKind target)
        {
            Rain = target == WeatherKind.Rain ? 1f : 0f;
            Wind = target == WeatherKind.Wind ? 1f : 0f;
            Snow = target == WeatherKind.Snow ? 1f : 0f;
        }
    }

    /*
        天候の抽選（企画書 v8 9章「追加時の抽選ルール」／付録B WEATHER.PROB。抽選率は仮値で承認待ち）
          ・各月の開始時と30秒目に引く（1ヶ月に2回）
          ・1ヶ月目=6月（晴／雨 50/50）、2ヶ月目=11月（晴／風 60/40）、3ヶ月目=1月（晴／雪 50/50）
    */
    public static class WeatherLottery
    {
        public const float DrawIntervalSeconds = 30f;
        public const float TransitionSeconds = 10f;

        // その月に出る（晴でないほうの）天候
        public static WeatherKind KindForMonth(int month)
        {
            switch (month)
            {
                case 1: return WeatherKind.Rain;
                case 2: return WeatherKind.Wind;
                case 3: return WeatherKind.Snow;
                default: return WeatherKind.Clear;
            }
        }

        // その月に晴が出る確率
        public static float ClearProbability(int month)
        {
            switch (month)
            {
                case 1: return 0.5f;
                case 2: return 0.6f;
                case 3: return 0.5f;
                default: return 1f;
            }
        }

        // value01（0 以上 1 未満の乱数）から天候を決める
        public static WeatherKind Pick(int month, float value01)
        {
            return value01 < ClearProbability(month) ? WeatherKind.Clear : KindForMonth(month);
        }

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
        [Range(0f, 2f)] public float lightScale;
        [Tooltip("影の濃さにかける倍率。")]
        [Range(0f, 2f)] public float shadowScale;
        [Tooltip("環境光にかける倍率。")]
        [Range(0f, 2f)] public float ambientScale;
        [Tooltip("空の明るさにかける倍率。")]
        [Range(0f, 2f)] public float skyExposureScale;
        [ColorUsage(false)] public Color skyTint;
        [Tooltip("空の色を skyTint へ寄せる割合。")]
        [Range(0f, 1f)] public float skyTintAmount;
        [ColorUsage(false)] public Color fogColor;
        [Tooltip("フォグの色を fogColor へ寄せる割合。")]
        [Range(0f, 1f)] public float fogColorAmount;
        [Tooltip("フォグの濃さに足す量。")]
        [Range(0f, 0.05f)] public float fogDensityAdd;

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
            fogDensityAdd = 0.008f,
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
            fogColorAmount = 0.25f,
            fogDensityAdd = 0.001f,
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
            fogDensityAdd = 0.01f,
        };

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
            };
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
