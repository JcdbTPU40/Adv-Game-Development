using System;
using UnityEngine;

namespace Toufuku.Scenery
{
    /*
        天候の環境音（企画書 v8 9章: 雨音／風／雪の静かな環境音）
          ・素材（rainClip など）が入っていなければ、音を実行中に作る（Feedback/ProceduralSe と同じ考え方）
            ちゃんとした素材が来たら、インスペクターに入れれば差しかわる
              雨: 「サー」という雨足 ＋ 低い地鳴り ＋ ぽつぽつ落ちるしずく
              風: 音の高さがうねる「ヒュー」 ＋ 低い「ゴー」。強くなったり弱くなったりする
              雪: 遠くの風だけの、低くて小さい音
          ・ステレオで、左右は別の乱数から作る（広がって聞こえる）。つなぎ目のないループ
          ・音量 = 天候の強さ × それぞれの音量。晴のあいだは鳴らさないし、音も作らない
          ・2D の音（どこで聞いても同じ）。ゲームの効果音・振動のタイミングには関わらない
    */
    public class WeatherAmbience : MonoBehaviour
    {
        [SerializeField] WeatherController weather;

        [Header("素材（空なら実行中に作る）")]
        [SerializeField] AudioClip rainClip;
        [SerializeField] AudioClip windClip;
        [SerializeField] AudioClip snowClip;
        [Tooltip("吹雪の音。空なら鳴らさない（風と雪の音だけ）。")]
        [SerializeField] AudioClip blizzardClip;
        [Tooltip("蛍が出ているときの、夜の虫の声。空なら鳴らさない。")]
        [SerializeField] AudioClip firefliesClip;

        [Header("音量")]
        [SerializeField, Range(0f, 1f)] float rainVolume = 0.42f;
        [SerializeField, Range(0f, 1f)] float windVolume = 0.48f;
        [SerializeField, Range(0f, 1f)] float snowVolume = 0.16f;
        [SerializeField, Range(0f, 1f)] float blizzardVolume = 0.4f;
        [SerializeField, Range(0f, 1f)] float firefliesVolume = 0.3f;
        [Tooltip("上の音量ぜんぶにかける倍率。天候の音をまとめて大きく・小さくする（かけた結果は 1 で止まる）")]
        [SerializeField, Range(0f, 3f)] float volumeScale = 1.8f;

        const int SampleRate = 44100;
        const float LoopSeconds = 8f;
        const float CrossfadeSeconds = 0.75f;

        AudioSource _rain, _wind, _snow, _blizzard, _fireflies;

        void Awake()
        {
            if (weather == null) weather = GetComponentInParent<WeatherController>();
        }

        void Update()
        {
            if (weather == null) return;
            Apply(ref _rain, "Ambience_Rain", weather.Rain * rainVolume, ref rainClip, RainLoop);
            Apply(ref _wind, "Ambience_Wind", weather.Wind * windVolume, ref windClip, WindLoop);
            Apply(ref _snow, "Ambience_Snow", weather.Snow * snowVolume, ref snowClip, SnowLoop);
            // この2つは素材があるときだけ鳴らす
            Apply(ref _blizzard, "Ambience_Blizzard", weather.Blizzard * blizzardVolume, ref blizzardClip, null);
            Apply(ref _fireflies, "Ambience_Fireflies", weather.Fireflies * firefliesVolume, ref firefliesClip, null);
        }

        void Apply(ref AudioSource source, string name, float volume, ref AudioClip clip, Func<AudioClip> makeClip)
        {
            if (volume <= 0f)
            {
                if (source != null && source.isPlaying) source.Stop();
                return;
            }

            if (source == null)
            {
                if (clip == null && makeClip == null) return;
                if (clip == null) clip = makeClip();
                var go = new GameObject(name);
                go.transform.SetParent(transform, false);
                source = go.AddComponent<AudioSource>();
                source.clip = clip;
                source.loop = true;
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.priority = 200;
            }

            source.volume = Mathf.Clamp01(volume * volumeScale);
            if (!source.isPlaying) source.Play();
        }

        // ---- 音を作る ----

        // 1チャンネルぶんの波形を作る関数。seed は左右で変える。i は今のサンプル、n はループの長さ
        delegate Func<int, int, float> Voice(int seed);

        static AudioClip RainLoop()
        {
            return RenderLoop("Ambience_Rain_Generated", seed =>
            {
                var rng = new System.Random(seed);
                float lp = 0f, low1 = 0f, low2 = 0f;
                // しずく: 短く消える高い音。ときどき鳴らす
                float dripPhase = 0f, dripHz = 0f, dripEnv = 0f;
                return (i, n) =>
                {
                    float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                    lp += (noise - lp) * 0.22f;
                    float hiss = noise - lp;                     // 高いほう（雨足）
                    low1 += (noise - low1) * 0.02f;
                    low2 += (low1 - low2) * 0.02f;               // 低いほう（地面をたたく音）

                    if (rng.NextDouble() < 9.0 / SampleRate)     // 1秒に9回くらい
                    {
                        dripHz = 1400f + (float)rng.NextDouble() * 2600f;
                        dripEnv = 0.25f + (float)rng.NextDouble() * 0.35f;
                        dripPhase = 0f;
                    }
                    dripPhase += dripHz / SampleRate;
                    float drip = Mathf.Sin(dripPhase * Mathf.PI * 2f) * dripEnv;
                    dripEnv *= 0.9975f;

                    return hiss * 0.26f + lp * 0.1f + low2 * 2.2f + drip * 0.12f;
                };
            });
        }

        static AudioClip WindLoop()
        {
            return RenderLoop("Ambience_Wind_Generated", seed =>
            {
                var rng = new System.Random(seed);
                float low = 0f, band = 0f;          // うねる帯域（状態変数フィルタ）
                float rumble1 = 0f, rumble2 = 0f;
                float offset = seed * 0.7f;
                return (i, n) =>
                {
                    float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                    // ループの長さでちょうど整数回になる波だけを使う（つなぎ目で途切れない）
                    float cycle = (float)i / n * Mathf.PI * 2f;
                    float gust = 0.55f + 0.3f * Mathf.Sin(cycle * 2f + offset) + 0.15f * Mathf.Sin(cycle * 5f + offset * 2f);
                    float hz = 420f + 260f * Mathf.Sin(cycle * 3f + offset) + 120f * Mathf.Sin(cycle * 7f + 1.3f);

                    float f = 2f * Mathf.Sin(Mathf.PI * hz / SampleRate);
                    low += f * band;
                    float high = noise - low - 0.35f * band;
                    band += f * high;

                    rumble1 += (noise - rumble1) * 0.012f;
                    rumble2 += (rumble1 - rumble2) * 0.012f;

                    return Mathf.Clamp((band * 0.16f + rumble2 * 7f) * gust, -1f, 1f);
                };
            });
        }

        static AudioClip SnowLoop()
        {
            return RenderLoop("Ambience_Snow_Generated", seed =>
            {
                var rng = new System.Random(seed);
                float lp1 = 0f, lp2 = 0f, lp3 = 0f;
                float offset = seed * 1.1f;
                return (i, n) =>
                {
                    float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                    lp1 += (noise - lp1) * 0.014f;
                    lp2 += (lp1 - lp2) * 0.014f;
                    lp3 += (lp2 - lp3) * 0.014f;
                    float cycle = (float)i / n * Mathf.PI * 2f;
                    float swell = 0.7f + 0.3f * Mathf.Sin(cycle + offset);
                    return Mathf.Clamp(lp3 * 26f * swell, -1f, 1f);
                };
            });
        }

        // つなぎ目が分からないステレオのループを作る。おしまいの少し先まで作って、頭に重ねてクロスフェードする
        static AudioClip RenderLoop(string name, Voice voice)
        {
            int n = Mathf.CeilToInt(LoopSeconds * SampleRate);
            int fade = Mathf.CeilToInt(CrossfadeSeconds * SampleRate);
            var data = new float[n * 2];
            var raw = new float[n + fade];

            for (int channel = 0; channel < 2; channel++)
            {
                Func<int, int, float> sample = voice(17 + channel * 101);
                for (int i = 0; i < raw.Length; i++) raw[i] = sample(i, n);

                for (int i = 0; i < n; i++)
                {
                    float s = raw[i];
                    if (i < fade)
                    {
                        // 同じ大きさのまま入れかわるように、パワーが一定のクロスフェードにする
                        float k = (float)i / fade;
                        s = raw[i] * Mathf.Sin(k * Mathf.PI * 0.5f) + raw[n + i] * Mathf.Cos(k * Mathf.PI * 0.5f);
                    }
                    data[i * 2 + channel] = Mathf.Clamp(s, -1f, 1f);
                }
            }

            var clip = AudioClip.Create(name, n, 2, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
