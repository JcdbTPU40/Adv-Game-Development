using NUnit.Framework;
using UnityEngine;

namespace Toufuku.Scenery.Tests
{
    /// <summary>
    /// 天候オーバーレイの強さの遷移・抽選・ライティングの補正（企画書 v8 9章、付録B WEATHER.PROB）
    /// </summary>
    public class WeatherTests
    {
        const float Eps = 0.0001f;

        [Test]
        public void 切り替えは_10秒かけて遷移する()
        {
            var blend = new WeatherBlend();
            blend.Step(WeatherKind.Rain, 5f, 10f);
            Assert.AreEqual(0.5f, blend.Rain, Eps);
            blend.Step(WeatherKind.Rain, 5f, 10f);
            Assert.AreEqual(1f, blend.Rain, Eps);
            blend.Step(WeatherKind.Rain, 5f, 10f);
            Assert.AreEqual(1f, blend.Rain, Eps);
        }

        [Test]
        public void ちがう天候へは_前の天候が引きながら次が強まる()
        {
            var blend = new WeatherBlend();
            blend.Snap(WeatherKind.Rain);
            blend.Step(WeatherKind.Snow, 2.5f, 10f);
            Assert.AreEqual(0.75f, blend.Rain, Eps);
            Assert.AreEqual(0.25f, blend.Snow, Eps);
            Assert.AreEqual(0f, blend.Wind, Eps);
        }

        [Test]
        public void 晴へは_ぜんぶの強さが0にもどる()
        {
            var blend = new WeatherBlend();
            blend.Snap(WeatherKind.Wind);
            Assert.IsFalse(blend.IsClear);
            blend.Step(WeatherKind.Clear, 10f, 10f);
            Assert.IsTrue(blend.IsClear);
            Assert.AreEqual(1f, blend.Of(WeatherKind.Clear), Eps);
        }

        [Test]
        public void 時計が止まっているあいだは_遷移しない()
        {
            var blend = new WeatherBlend();
            blend.Step(WeatherKind.Snow, 0f, 10f);
            Assert.IsTrue(blend.IsClear);
        }

        [Test]
        public void 遷移の秒数が0なら_すぐ切り替わる()
        {
            var blend = new WeatherBlend();
            blend.Step(WeatherKind.Wind, 0.016f, 0f);
            Assert.AreEqual(1f, blend.Wind, Eps);
        }

        // 付録B WEATHER.PROB: 6月 晴／雨 50/50、11月 晴／風 60/40、1月 晴／雪 50/50
        [TestCase(1, 0.49f, WeatherKind.Clear)]
        [TestCase(1, 0.5f, WeatherKind.Rain)]
        [TestCase(2, 0.59f, WeatherKind.Clear)]
        [TestCase(2, 0.6f, WeatherKind.Wind)]
        [TestCase(3, 0.49f, WeatherKind.Clear)]
        [TestCase(3, 0.99f, WeatherKind.Snow)]
        [TestCase(4, 0.99f, WeatherKind.Clear)]
        [TestCase(0, 0.99f, WeatherKind.Clear)]
        public void 月ごとの確率で_天候が決まる(int month, float value01, WeatherKind expected)
        {
            Assert.AreEqual(expected, WeatherLottery.Pick(month, value01));
        }

        // 9章: 各月の開始時と30秒目に抽選（1ヶ月に2回）
        [TestCase(0f, 0)]
        [TestCase(29.99f, 0)]
        [TestCase(30f, 1)]
        [TestCase(60f, 2)]
        [TestCase(179.99f, 5)]
        public void 抽選は_30秒ごと(float elapsed, int expected)
        {
            Assert.AreEqual(expected, WeatherLottery.DrawIndex(elapsed));
        }

        // 月の長さを変えたシーン（30秒の月など）でも、1ヶ月に2回引く
        [TestCase(60f, 30f)]
        [TestCase(30f, 15f)]
        public void 抽選の間かくは_月の半分(float secondsPerMonth, float expected)
        {
            Assert.AreEqual(expected, WeatherLottery.IntervalFor(secondsPerMonth), Eps);
        }

        [TestCase(10f, 30f, 10f)]   // 9章どおり: 30秒ごとの抽選なら 10秒
        [TestCase(10f, 15f, 5f)]    // 抽選が詰まっているシーンでは縮める
        [TestCase(4f, 30f, 4f)]
        public void 切り替えの秒数は_抽選の間かくの3分の1まで(float transition, float interval, float expected)
        {
            Assert.AreEqual(expected, WeatherLottery.TransitionFor(transition, interval), Eps);
        }

        [TestCase(1f, 1f)]
        [TestCase(0.5f, 1f)]
        [TestCase(0.12f, 0.35f)]
        [TestCase(0f, 0.35f)]
        public void 粒は_夜に暗くなる(float ambient, float expected)
        {
            Assert.AreEqual(expected, WeatherParticles.BrightnessFor(ambient, 0.35f), Eps);
        }

        [Test]
        public void 吹き流しは_風の強さで根元が上がる()
        {
            // 波が 0 になる位相（phase = 0, index = 0）で、根元の角度だけを見る
            Assert.AreEqual(0f, WeatherStreamers.SegmentAngle(0, 7, 0f, 74f, 9f, 2.5f, 0f), Eps);
            Assert.AreEqual(37f, WeatherStreamers.SegmentAngle(0, 7, 0.5f, 74f, 9f, 2.5f, 0f), Eps);
            Assert.AreEqual(74f, WeatherStreamers.SegmentAngle(0, 7, 1f, 74f, 9f, 2.5f, 0f), Eps);
        }

        [Test]
        public void 補正なしは_何も変えない()
        {
            WeatherLook none = WeatherLook.None;
            Assert.AreEqual(1f, none.lightScale, Eps);
            Assert.AreEqual(1f, none.shadowScale, Eps);
            Assert.AreEqual(1f, none.ambientScale, Eps);
            Assert.AreEqual(1f, none.skyExposureScale, Eps);
            Assert.AreEqual(0f, none.skyTintAmount, Eps);
            Assert.AreEqual(0f, none.fogColorAmount, Eps);
            Assert.AreEqual(0f, none.fogDensityAdd, Eps);
        }

        [Test]
        public void 補正は_強さの割合で混ざる()
        {
            WeatherLook half = WeatherLook.Blend(WeatherLook.None, WeatherLook.RainDefault, 0.5f);
            Assert.AreEqual(0.86f, half.lightScale, Eps);
            Assert.AreEqual(0.4f, half.fogColorAmount, Eps);
            Assert.AreEqual(0.004f, half.fogDensityAdd, Eps);
        }

        [Test]
        public void 寄せる割合が0の側の色は_混ざらない()
        {
            // 晴（割合 0）の灰色が、雨のフォグの色を濁らせないこと
            WeatherLook half = WeatherLook.Blend(WeatherLook.None, WeatherLook.RainDefault, 0.5f);
            Color expected = WeatherLook.RainDefault.fogColor;
            Assert.AreEqual(expected.r, half.fogColor.r, Eps);
            Assert.AreEqual(expected.g, half.fogColor.g, Eps);
            Assert.AreEqual(expected.b, half.fogColor.b, Eps);
        }

        [Test]
        public void 木々のゆれは_風の強さに比例して_風がなければ0()
        {
            Assert.AreEqual(0f, WeatherWindSway.SwayAngle(0f, 3f, 2f, 1f, 0.3f, 0f), Eps);
            // sin が 1 になる時刻（1/4 周期）で、傾き + ゆれ幅
            Assert.AreEqual(5f, WeatherWindSway.SwayAngle(1f, 3f, 2f, 1f, 0.25f, 0f), Eps);
            Assert.AreEqual(2.5f, WeatherWindSway.SwayAngle(0.5f, 3f, 2f, 1f, 0.25f, 0f), Eps);
        }

        [Test]
        public void 地面は_雨で暗く_雪で白へ寄る()
        {
            Color baseColor = new Color(0.5f, 0.5f, 0.5f, 1f);
            Color snow = Color.white;

            Color dry = WeatherGroundTint.Tint(baseColor, 0f, 0f, 0.7f, snow, 0.5f);
            Assert.AreEqual(0.5f, dry.r, Eps);

            Color wet = WeatherGroundTint.Tint(baseColor, 1f, 0f, 0.7f, snow, 0.5f);
            Assert.AreEqual(0.35f, wet.r, Eps);

            Color snowy = WeatherGroundTint.Tint(baseColor, 0f, 1f, 0.7f, snow, 0.5f);
            Assert.AreEqual(0.75f, snowy.r, Eps);
            Assert.AreEqual(1f, snowy.a, Eps);
        }
    }
}
