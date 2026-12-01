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

        // 月ごとの表の上から順に、確率のはばを積んで決める（率は追加の天候を入れた仮値）
        [TestCase(1, 0f, WeatherKind.Clear)]
        [TestCase(1, 0.35f, WeatherKind.Clear)]
        [TestCase(1, 0.37f, WeatherKind.Rain)]
        [TestCase(1, 0.6f, WeatherKind.Sunshower)]
        [TestCase(1, 0.75f, WeatherKind.Thunderstorm)]
        [TestCase(1, 0.85f, WeatherKind.Fog)]
        [TestCase(1, 0.99f, WeatherKind.Fireflies)]
        [TestCase(2, 0.39f, WeatherKind.Clear)]
        [TestCase(2, 0.5f, WeatherKind.AutumnLeaves)]
        [TestCase(2, 0.8f, WeatherKind.Wind)]
        [TestCase(2, 0.95f, WeatherKind.Fog)]
        [TestCase(3, 0.39f, WeatherKind.Clear)]
        [TestCase(3, 0.5f, WeatherKind.Snow)]
        [TestCase(3, 0.9f, WeatherKind.Blizzard)]
        [TestCase(4, 0.99f, WeatherKind.Clear)]
        [TestCase(0, 0.99f, WeatherKind.Clear)]
        public void 月ごとの確率で_天候が決まる(int month, float value01, WeatherKind expected)
        {
            Assert.AreEqual(expected, WeatherLottery.Pick(month, value01));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void 月ごとの確率は_合計が1(int month)
        {
            float sum = 0f;
            foreach (WeatherLottery.Entry e in WeatherLottery.TableFor(month)) sum += e.Probability;
            Assert.AreEqual(1f, sum, 0.0005f);
        }

        // 季節に合わない天候が出ないこと（6月に雪、1月に雨など）
        [TestCase(1, WeatherKind.Snow)]
        [TestCase(1, WeatherKind.Blizzard)]
        [TestCase(1, WeatherKind.AutumnLeaves)]
        [TestCase(2, WeatherKind.Fireflies)]
        [TestCase(2, WeatherKind.Snow)]
        [TestCase(3, WeatherKind.Rain)]
        [TestCase(3, WeatherKind.Thunderstorm)]
        [TestCase(3, WeatherKind.Fireflies)]
        public void 季節に合わない天候は_出ない(int month, WeatherKind kind)
        {
            foreach (WeatherLottery.Entry e in WeatherLottery.TableFor(month)) Assert.AreNotEqual(kind, e.Kind);
        }

        [Test]
        public void 雷雨は_ふつうの雨より強い雨と風になる()
        {
            var blend = new WeatherBlend();
            blend.Snap(WeatherKind.Thunderstorm);
            Assert.AreEqual(WeatherBlend.StormRain, blend.RainChannel, Eps);
            Assert.AreEqual(WeatherBlend.StormWind, blend.WindChannel, Eps);
            Assert.AreEqual(0f, blend.SnowChannel, Eps);
            Assert.AreEqual(0f, blend.Rain, Eps);
        }

        [Test]
        public void 吹雪は_強い雪と風になる()
        {
            var blend = new WeatherBlend();
            blend.Snap(WeatherKind.Blizzard);
            Assert.AreEqual(WeatherBlend.BlizzardSnow, blend.SnowChannel, Eps);
            Assert.AreEqual(WeatherBlend.BlizzardWind, blend.WindChannel, Eps);
            Assert.AreEqual(0f, blend.RainChannel, Eps);
        }

        [Test]
        public void 天気雨は_弱い雨で_雨粒がぜんぶ光る()
        {
            var blend = new WeatherBlend();
            blend.Snap(WeatherKind.Sunshower);
            Assert.AreEqual(WeatherBlend.SunshowerRain, blend.RainChannel, Eps);
            Assert.AreEqual(1f, blend.SunshowerShare, Eps);

            blend.Snap(WeatherKind.Rain);
            Assert.AreEqual(0f, blend.SunshowerShare, Eps);
        }

        [Test]
        public void 霧と蛍は_雨も風も雪も出さない()
        {
            var blend = new WeatherBlend();
            foreach (WeatherKind kind in new[] { WeatherKind.Fog, WeatherKind.Fireflies })
            {
                blend.Snap(kind);
                Assert.AreEqual(1f, blend.Of(kind), Eps);
                Assert.AreEqual(0f, blend.RainChannel, Eps);
                Assert.AreEqual(0f, blend.WindChannel, Eps);
                Assert.AreEqual(0f, blend.SnowChannel, Eps);
                Assert.IsFalse(blend.IsClear);
            }
        }

        [Test]
        public void 風の量は_1をこえない()
        {
            var blend = new WeatherBlend();
            blend.Snap(WeatherKind.Wind);
            blend.Step(WeatherKind.Blizzard, 5f, 10f);   // 風 0.5 ＋ 吹雪 0.5
            Assert.LessOrEqual(blend.WindChannel, 1f);
        }

        [Test]
        public void 稲光は_すっと明るくなって_ゆっくり消える()
        {
            Assert.AreEqual(0f, WeatherLightning.Envelope(-1f, 0.2f, 1.2f), Eps);
            Assert.AreEqual(0f, WeatherLightning.Envelope(0f, 0.2f, 1.2f), Eps);
            Assert.AreEqual(1f, WeatherLightning.Envelope(0.2f, 0.2f, 1.2f), Eps);
            Assert.AreEqual(0.25f, WeatherLightning.Envelope(0.8f, 0.2f, 1.2f), Eps);
            Assert.AreEqual(0f, WeatherLightning.Envelope(1.4f, 0.2f, 1.2f), Eps);
        }

        [Test]
        public void 稲妻は_ちらつかずに消えていく()
        {
            // 時間がたつほど、かならずうすくなる（明るくなりなおさない）
            float previous = WeatherLightning.BoltAlpha(0f, 0.6f);
            Assert.AreEqual(1f, previous, Eps);
            for (float t = 0.05f; t <= 0.7f; t += 0.05f)
            {
                float alpha = WeatherLightning.BoltAlpha(t, 0.6f);
                Assert.LessOrEqual(alpha, previous);
                previous = alpha;
            }
            Assert.AreEqual(0f, previous, Eps);
        }

        [Test]
        public void 落雷の白い画面は_山が1つだけで_点滅しない()
        {
            const float rise = 0.04f, hold = 0.08f, fade = 0.45f;
            Assert.AreEqual(0f, WeatherLightning.ScreenFlashAlpha(-1f, rise, hold, fade), Eps);
            Assert.AreEqual(1f, WeatherLightning.ScreenFlashAlpha(rise, rise, hold, fade), Eps);
            Assert.AreEqual(1f, WeatherLightning.ScreenFlashAlpha(rise + hold * 0.5f, rise, hold, fade), Eps);
            Assert.AreEqual(0f, WeatherLightning.ScreenFlashAlpha(rise + hold + fade, rise, hold, fade), Eps);

            // いちばん白くなったあとは、下がるだけ（もう一度明るくならない）
            bool peaked = false;
            float previous = 0f;
            for (float t = 0f; t <= 1f; t += 0.005f)
            {
                float a = WeatherLightning.ScreenFlashAlpha(t, rise, hold, fade);
                if (a < previous - 1e-5f) peaked = true;
                if (peaked) Assert.LessOrEqual(a, previous + 1e-5f);
                previous = a;
            }
            // 白いのは 0.6 秒以内
            Assert.AreEqual(0f, WeatherLightning.ScreenFlashAlpha(0.6f, rise, hold, fade), Eps);
        }

        [Test]
        public void 稲光は_明るさだけを足して_色とフォグは変えない()
        {
            WeatherLook storm = WeatherLook.ThunderstormDefault;
            WeatherLook lit = storm.WithFlash(1f);
            Assert.Greater(lit.lightScale, storm.lightScale);
            Assert.Greater(lit.ambientScale, storm.ambientScale);
            Assert.AreEqual(storm.fogDensityAdd, lit.fogDensityAdd, Eps);
            Assert.AreEqual(storm.fogColorAmount, lit.fogColorAmount, Eps);
            Assert.AreEqual(storm.lightScale, storm.WithFlash(0f).lightScale, Eps);
        }

        [TestCase(0f, 1f)]      // 夜
        [TestCase(0.12f, 1f)]
        [TestCase(0.5f, 0.15f)] // 昼
        [TestCase(1f, 0.15f)]
        public void 蛍は_暗いほどよく見える(float ambient, float expected)
        {
            Assert.AreEqual(expected, WeatherParticles.FireflyVisibility(ambient, 0.15f), Eps);
        }

        [Test]
        public void 複合天候は_2つの天候がいっしょに強まる()
        {
            var blend = new WeatherBlend();
            blend.Step(WeatherKind.Rain, 5f, 10f, WeatherKind.Fog);
            Assert.AreEqual(0.5f, blend.Rain, Eps);
            Assert.AreEqual(0.5f, blend.Of(WeatherKind.Fog), Eps);

            // 2つ目がなくなると、2つ目だけが引いていく
            blend.Snap(WeatherKind.Rain, WeatherKind.Fog);
            blend.Step(WeatherKind.Rain, 5f, 10f);
            Assert.AreEqual(1f, blend.Rain, Eps);
            Assert.AreEqual(0.5f, blend.Of(WeatherKind.Fog), Eps);
        }

        [TestCase(WeatherKind.Rain, WeatherKind.Fog, true)]
        [TestCase(WeatherKind.Thunderstorm, WeatherKind.Wind, true)]
        [TestCase(WeatherKind.AutumnLeaves, WeatherKind.Wind, true)]
        [TestCase(WeatherKind.Snow, WeatherKind.Fog, true)]
        [TestCase(WeatherKind.Rain, WeatherKind.Rain, false)]
        [TestCase(WeatherKind.Rain, WeatherKind.Sunshower, false)]
        [TestCase(WeatherKind.Rain, WeatherKind.Thunderstorm, false)]
        [TestCase(WeatherKind.Snow, WeatherKind.Blizzard, false)]
        [TestCase(WeatherKind.Blizzard, WeatherKind.Wind, false)]
        [TestCase(WeatherKind.Clear, WeatherKind.Fog, false)]
        [TestCase(WeatherKind.Fog, WeatherKind.Clear, false)]
        public void 同じ仲間の天候は_重ねない(WeatherKind a, WeatherKind b, bool expected)
        {
            Assert.AreEqual(expected, WeatherLottery.CanCombine(a, b));
            Assert.AreEqual(expected, WeatherLottery.CanCombine(b, a));
        }

        [Test]
        public void 重ねる天候は_かならず重ねられる組み合わせになる()
        {
            for (int month = 0; month <= 4; month++)
            {
                for (int k = 0; k < WeatherBlend.KindCount; k++)
                {
                    var primary = (WeatherKind)k;
                    for (float v = 0f; v < 1f; v += 0.05f)
                    {
                        WeatherKind secondary = WeatherLottery.PickSecondary(month, primary, v);
                        if (secondary != WeatherKind.Clear) Assert.IsTrue(WeatherLottery.CanCombine(primary, secondary), $"{month}: {primary}+{secondary}");
                    }
                }
            }
            Assert.AreEqual(WeatherKind.Clear, WeatherLottery.PickSecondary(1, WeatherKind.Clear, 0.5f));
        }

        [Test]
        public void 一月でも_雪に風か霧を重ねられる()
        {
            Assert.AreEqual(WeatherKind.Wind, WeatherLottery.PickSecondary(3, WeatherKind.Snow, 0f));
            Assert.AreEqual(WeatherKind.Fog, WeatherLottery.PickSecondary(3, WeatherKind.Snow, 0.99f));
            // 吹雪には風がもう入っているので、重ねられるのは霧だけ
            Assert.AreEqual(WeatherKind.Fog, WeatherLottery.PickSecondary(3, WeatherKind.Blizzard, 0f));
        }

        [Test]
        public void 天候は_3つまでいっしょに強まる()
        {
            var blend = new WeatherBlend();
            blend.Step(WeatherKind.Thunderstorm, 10f, 10f, WeatherKind.Wind, WeatherKind.Fog);
            Assert.AreEqual(1f, blend.Of(WeatherKind.Thunderstorm), Eps);
            Assert.AreEqual(1f, blend.Wind, Eps);
            Assert.AreEqual(1f, blend.Of(WeatherKind.Fog), Eps);
            // 雷雨の風 ＋ 風 でも、風の量は 1 をこえない
            Assert.AreEqual(1f, blend.WindChannel, Eps);
            Assert.AreEqual(WeatherBlend.StormRain, blend.RainChannel, Eps);

            blend.Snap(WeatherKind.Rain, WeatherKind.Fog, WeatherKind.Fireflies);
            Assert.AreEqual(1f, blend.Of(WeatherKind.Fireflies), Eps);
            Assert.AreEqual(0f, blend.Of(WeatherKind.Thunderstorm), Eps);
        }

        [TestCase(WeatherKind.Thunderstorm, WeatherKind.Wind, WeatherKind.Fog, true)]
        [TestCase(WeatherKind.Rain, WeatherKind.Fog, WeatherKind.Fireflies, true)]
        [TestCase(WeatherKind.Snow, WeatherKind.Wind, WeatherKind.Fog, true)]
        [TestCase(WeatherKind.Rain, WeatherKind.Fog, WeatherKind.Clear, true)]
        [TestCase(WeatherKind.Rain, WeatherKind.Fog, WeatherKind.Thunderstorm, false)]   // 雨と雷雨は同じ仲間
        [TestCase(WeatherKind.Rain, WeatherKind.Fog, WeatherKind.Fog, false)]            // 同じものは2回重ねない
        [TestCase(WeatherKind.Blizzard, WeatherKind.Fog, WeatherKind.Wind, false)]       // 吹雪には風がもう入っている
        [TestCase(WeatherKind.Rain, WeatherKind.Sunshower, WeatherKind.Fog, false)]
        public void 三つ重ねるときは_どの二つも重ねられること(WeatherKind a, WeatherKind b, WeatherKind c, bool expected)
        {
            Assert.AreEqual(expected, WeatherLottery.CanCombine(a, b, c));
        }

        [Test]
        public void 三つ目は_かならず前の二つと重ねられる天候になる()
        {
            for (int month = 0; month <= 4; month++)
            {
                for (int a = 1; a < WeatherBlend.KindCount; a++)
                {
                    for (int b = 1; b < WeatherBlend.KindCount; b++)
                    {
                        var primary = (WeatherKind)a;
                        var secondary = (WeatherKind)b;
                        if (!WeatherLottery.CanCombine(primary, secondary)) continue;
                        for (float v = 0f; v < 1f; v += 0.1f)
                        {
                            WeatherKind third = WeatherLottery.PickTertiary(month, primary, secondary, v);
                            if (third != WeatherKind.Clear)
                                Assert.IsTrue(WeatherLottery.CanCombine(primary, secondary, third), $"{month}: {primary}+{secondary}+{third}");
                        }
                    }
                }
            }
            // 2つ目がなければ、3つ目も付かない
            Assert.AreEqual(WeatherKind.Clear, WeatherLottery.PickTertiary(1, WeatherKind.Rain, WeatherKind.Clear, 0.5f));
        }

        [Test]
        public void 一月の吹雪と霧には_もう重ねられるものがない()
        {
            Assert.AreEqual(WeatherKind.Clear, WeatherLottery.PickTertiary(3, WeatherKind.Blizzard, WeatherKind.Fog, 0.5f));
            // 雪＋風なら、霧を重ねられる
            Assert.AreEqual(WeatherKind.Fog, WeatherLottery.PickTertiary(3, WeatherKind.Snow, WeatherKind.Wind, 0.5f));
        }

        [Test]
        public void デバッグの三つ目送りは_二つ目がないと重ねない()
        {
            Assert.AreEqual(WeatherKind.Clear, WeatherController.NextTertiary(WeatherKind.Rain, WeatherKind.Clear, WeatherKind.Clear));
            // 雨＋風 に重ねられる最初のものは雪（番号の順）
            Assert.AreEqual(WeatherKind.Snow, WeatherController.NextTertiary(WeatherKind.Rain, WeatherKind.Wind, WeatherKind.Clear));
            // 雷雨・天気雨（雨の仲間）は飛ばして霧へ
            Assert.AreEqual(WeatherKind.Fog, WeatherController.NextTertiary(WeatherKind.Rain, WeatherKind.Wind, WeatherKind.Snow));
            Assert.AreEqual(WeatherKind.Clear, WeatherController.NextTertiary(WeatherKind.Rain, WeatherKind.Wind, WeatherKind.Fireflies));
        }

        [Test]
        public void 複合天候の補正は_平均して_フォグはいちばん濃いほうに合わせる()
        {
            var looks = new[] { WeatherLook.RainDefault, WeatherLook.FogDefault };
            WeatherLook both = WeatherLook.Combine(looks, new[] { 1f, 1f });
            Assert.AreEqual((WeatherLook.RainDefault.lightScale + WeatherLook.FogDefault.lightScale) * 0.5f, both.lightScale, Eps);
            Assert.AreEqual(WeatherLook.FogDefault.fogDensityAdd, both.fogDensityAdd, Eps);

            // 1つだけなら、その天候の補正そのまま。何もなければ補正なし
            WeatherLook one = WeatherLook.Combine(looks, new[] { 1f, 0f });
            Assert.AreEqual(WeatherLook.RainDefault.lightScale, one.lightScale, Eps);
            Assert.AreEqual(WeatherLook.RainDefault.fogDensityAdd, one.fogDensityAdd, Eps);
            Assert.AreEqual(1f, WeatherLook.Combine(looks, new[] { 0f, 0f }).lightScale, Eps);

            // 切り替えの途中（強さ 0.5）は、晴とのあいだ
            WeatherLook half = WeatherLook.Combine(looks, new[] { 0.5f, 0f });
            Assert.AreEqual(0.86f, half.lightScale, Eps);
        }

        [Test]
        public void デバッグの重ね送りは_重ねられないものを飛ばして_最後はなしにもどる()
        {
            // 雨に重ねられる最初のものは風（雨の次の番号）
            Assert.AreEqual(WeatherKind.Wind, WeatherController.NextSecondary(WeatherKind.Rain, WeatherKind.Clear));
            // 雷雨・天気雨は雨の仲間なので飛ばす
            Assert.AreEqual(WeatherKind.Fog, WeatherController.NextSecondary(WeatherKind.Rain, WeatherKind.Snow));
            Assert.AreEqual(WeatherKind.Clear, WeatherController.NextSecondary(WeatherKind.Rain, WeatherKind.Fireflies));
        }

        [Test]
        public void 客は_風上へ踏んばって傾く()
        {
            Assert.AreEqual(0f, WeatherCustomerEffects.BraceAngle(0f, 7f, 2f, 1f, 0f), Eps);
            // ゆれ幅 0 なら、風の強さに比例して風上（マイナス）へ
            Assert.AreEqual(-3.5f, WeatherCustomerEffects.BraceAngle(0.5f, 7f, 0f, 1f, 0f), Eps);
            Assert.AreEqual(-7f, WeatherCustomerEffects.BraceAngle(1f, 7f, 0f, 1f, 0f), Eps);
        }

        [Test]
        public void 客は_落雷で跳ねて_かならず地面にもどる()
        {
            Assert.AreEqual(0f, WeatherCustomerEffects.HopHeight(0f, 0.5f, 0.4f), Eps);
            Assert.AreEqual(0.4f, WeatherCustomerEffects.HopHeight(0.25f, 0.5f, 0.4f), Eps);
            Assert.AreEqual(0f, WeatherCustomerEffects.HopHeight(0.5f, 0.5f, 0.4f), Eps);
            Assert.AreEqual(0f, WeatherCustomerEffects.HopHeight(3f, 0.5f, 0.4f), Eps);
            Assert.AreEqual(0f, WeatherCustomerEffects.HopHeight(-1f, 0.5f, 0.4f), Eps);
        }

        [Test]
        public void 落雷に近い客ほど_高く跳ねる()
        {
            Assert.AreEqual(0.4f, WeatherCustomerEffects.StartleHeight(0f, 9f, 0.4f), Eps);
            Assert.Greater(WeatherCustomerEffects.StartleHeight(2f, 9f, 0.4f), WeatherCustomerEffects.StartleHeight(6f, 9f, 0.4f));
            Assert.AreEqual(0f, WeatherCustomerEffects.StartleHeight(9f, 9f, 0.4f), Eps);
            Assert.AreEqual(0f, WeatherCustomerEffects.StartleHeight(20f, 9f, 0.4f), Eps);
        }

        [Test]
        public void デバッグの送りは_最後の次が晴にもどる()
        {
            Assert.AreEqual(WeatherKind.Rain, WeatherController.Cycle(WeatherKind.Clear, 1));
            Assert.AreEqual(WeatherKind.Clear, WeatherController.Cycle(WeatherKind.Fireflies, 1));
            Assert.AreEqual(WeatherKind.Fireflies, WeatherController.Cycle(WeatherKind.Clear, -1));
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
            Assert.AreEqual(0f, none.practicalLightAdd, Eps);
        }

        [Test]
        public void 補正は_強さの割合で混ざる()
        {
            WeatherLook half = WeatherLook.Blend(WeatherLook.None, WeatherLook.RainDefault, 0.5f);
            Assert.AreEqual(0.86f, half.lightScale, Eps);
            Assert.AreEqual(0.4f, half.fogColorAmount, Eps);
            Assert.AreEqual(0.006f, half.fogDensityAdd, Eps);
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

        // ---- ステージごとの天候の決まり ----

        [Test]
        public void ステージの決まり_出る確率が0ならずっと晴()
        {
            for (int month = 1; month <= 3; month++)
                for (float v = 0f; v < 1f; v += 0.05f)
                    Assert.AreEqual(WeatherKind.Clear, WeatherLottery.Pick(month, v, 0f, true));
        }

        [Test]
        public void ステージの決まり_確率より大きい乱数は晴_小さければ晴でない()
        {
            Assert.AreEqual(WeatherKind.Clear, WeatherLottery.Pick(1, 0.5f, 0.4f, true));
            Assert.AreNotEqual(WeatherKind.Clear, WeatherLottery.Pick(1, 0.39f, 0.4f, true));
            Assert.AreNotEqual(WeatherKind.Clear, WeatherLottery.Pick(1, 0f, 0.4f, true));
        }

        [Test]
        public void ステージの決まり_激しい天候なしなら雷雨と吹雪は出ない()
        {
            for (int month = 1; month <= 3; month++)
            {
                for (float v = 0f; v < 1f; v += 0.01f)
                {
                    WeatherKind kind = WeatherLottery.Pick(month, v, 1f, false);
                    Assert.IsFalse(WeatherLottery.IsSevere(kind), $"{month}月 {v}: {kind}");
                    Assert.IsFalse(WeatherLottery.IsSevere(WeatherLottery.PickSecondary(month, WeatherKind.Fog, v, false)));
                }
            }
        }

        [Test]
        public void ステージの決まり_激しい天候ありなら雷雨と吹雪も出る()
        {
            bool storm = false, blizzard = false;
            for (float v = 0f; v < 1f; v += 0.01f)
            {
                storm |= WeatherLottery.Pick(1, v, 1f, true) == WeatherKind.Thunderstorm;
                blizzard |= WeatherLottery.Pick(3, v, 1f, true) == WeatherKind.Blizzard;
            }
            Assert.IsTrue(storm);
            Assert.IsTrue(blizzard);
        }

        [Test]
        public void ステージの決まり_雷雨の確率は_どの月でも効く()
        {
            var rule = new WeatherStageRule { weatherChance = 0.5f, allowSevere = true, thunderstormChance = 0.3f };
            for (int month = 1; month <= 3; month++)
            {
                Assert.AreEqual(WeatherKind.Thunderstorm, WeatherLottery.Pick(month, 0f, rule));
                Assert.AreEqual(WeatherKind.Thunderstorm, WeatherLottery.Pick(month, 0.29f, rule));
            }
            // 11月・1月の表には雷雨がないので、雷雨のはばをこえたら雷雨にはならない
            for (float v = 0.3f; v < 1f; v += 0.01f)
            {
                Assert.AreNotEqual(WeatherKind.Thunderstorm, WeatherLottery.Pick(2, v, rule));
                Assert.AreNotEqual(WeatherKind.Thunderstorm, WeatherLottery.Pick(3, v, rule));
            }
            // 残りのはばの上のほうは晴（0.3 + 0.7 × 0.5 = 0.65 から上）
            Assert.AreEqual(WeatherKind.Clear, WeatherLottery.Pick(2, 0.7f, rule));
            Assert.AreNotEqual(WeatherKind.Clear, WeatherLottery.Pick(2, 0.6f, rule));
        }

        [Test]
        public void ステージの決まり_激しい天候なしなら_雷雨の確率は効かない()
        {
            var rule = new WeatherStageRule { weatherChance = 1f, allowSevere = false, thunderstormChance = 1f };
            for (int month = 1; month <= 3; month++)
                for (float v = 0f; v < 1f; v += 0.01f)
                    Assert.AreNotEqual(WeatherKind.Thunderstorm, WeatherLottery.Pick(month, v, rule));
        }
}
}
