using NUnit.Framework;

namespace Toufuku.Scoring.Tests
{
    /// <summary>
    /// リザルトで積み上げる最終スコア（通常の縁 → ボーナス → 倍率 → プレイスタイル）
    /// </summary>
    public class ResultScoreTests
    {
        [Test]
        public void 何もしなかったプレイは_まっすぐ参拝の点だけ()
        {
            ResultScore r = ResultScore.Compute(default);

            Assert.AreEqual(0, r.BaseScore);
            Assert.AreEqual(0, r.BonusScore);
            Assert.AreEqual(1f, r.Multiplier, 0.0001f);
            Assert.AreEqual(PlayStyle.Straight, r.Style);
            Assert.AreEqual(ResultScore.StraightPoints, r.Total);
        }

        [Test]
        public void 通常の縁にボーナスを足して_倍率を掛けて_スタイルを足す()
        {
            var stats = new PlayStats
            {
                en = 10000,
                rescues = 30,
                centerRescues = 10,   // +300
                priorityRescues = 4,  // +160
                propagations = 8,     // +80
                misses = 2,           // 誤投擲なしは付かない
                maxCombo = 12,        // +0.24
                maxRank = ShrineRank.A, // +0.20
            };
            ResultScore r = ResultScore.Compute(stats);

            Assert.AreEqual(10000, r.BaseScore);
            Assert.AreEqual(540, r.BonusScore);
            Assert.AreEqual(10540, r.AfterBonus);
            Assert.AreEqual(1.44f, r.Multiplier, 0.0001f);
            Assert.AreEqual(15178, r.AfterMultiplier); // 10540 × 1.44 = 15177.6
            Assert.AreEqual(PlayStyle.Chain, r.Style);  // 12 × 30 = 360
            Assert.AreEqual(360, r.StyleScore);
            Assert.AreEqual(15538, r.Total);
        }

        [Test]
        public void 誤投擲なしは_救済が足りているときだけ付く()
        {
            var few = new PlayStats { rescues = ResultScore.NoMissMinRescues - 1 };
            var enough = new PlayStats { rescues = ResultScore.NoMissMinRescues };
            var missed = new PlayStats { rescues = 20, misses = 1 };

            Assert.AreEqual(0, ResultScore.Compute(few).NoMissBonusPoints);
            Assert.AreEqual(ResultScore.NoMissBonus, ResultScore.Compute(enough).NoMissBonusPoints);
            Assert.AreEqual(0, ResultScore.Compute(missed).NoMissBonusPoints);
        }

        [Test]
        public void 福の連なりの倍率は上限で止まる()
        {
            ResultScore r = ResultScore.Compute(new PlayStats { maxCombo = 999, maxRank = ShrineRank.S });

            Assert.AreEqual(ResultScore.ChainMultiplierMax, r.ChainMultiplierBonus, 0.0001f);
            Assert.AreEqual(1.8f, r.Multiplier, 0.0001f);
        }

        [Test]
        public void スタイルは_条件に合ういちばん点の高いものになる()
        {
            // ど真ん中 20/30（+500）と 伝播 40（+600）→ 笑顔の伝道師
            var stats = new PlayStats { rescues = 30, centerRescues = 20, propagations = 40, maxCombo = 5 };
            ResultScore r = ResultScore.Compute(stats);

            Assert.AreEqual(PlayStyle.Smile, r.Style);
            Assert.AreEqual(600, r.StyleScore);

            // ど真ん中の割合が半分に足りなければ、百発百中にはならない
            var loose = new PlayStats { rescues = 30, centerRescues = 14 };
            Assert.AreEqual(PlayStyle.Straight, ResultScore.Compute(loose).Style);
        }

        [Test]
        public void 合計は通常の縁より小さくならない()
        {
            ResultScore r = ResultScore.Compute(new PlayStats { en = 4321, misses = 30 });
            Assert.GreaterOrEqual(r.Total, 4321);
        }
    }
}
