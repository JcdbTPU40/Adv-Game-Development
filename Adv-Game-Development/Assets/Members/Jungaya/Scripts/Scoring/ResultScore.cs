using System;

/*
    リザルトで積み上げる最終スコア

    プレイ中の縁（ScoreManager.En。企画書 v8 7章の式）は「通常スコア」のまま変えない。
    3:00 でスコアを固定したあと、そのプレイの数字（PlayStats）から次の順に積み上げて、最後の合計を正式なスコアにする

        1. 通常スコア      = プレイ中の縁
        2. ボーナス        = ど真ん中 × 30 + 優先救済 × 40 + 笑顔の伝播 × 10 +（誤投擲なしなら 500）
        3. 倍率            = 1 + 最大の福の連なり × 0.02（+0.50 まで）+ 称号（貧 0 / 凡 0.10 / 良 0.20 / 極 0.30）
        4. プレイスタイル  = いちばん点の高い遊び方の称号と、その点
        合計 = round((通常スコア + ボーナス) × 倍率) + プレイスタイル

    ・今日のベスト（DailyBestRecorder）はこの合計で記録する
    ・MonoBehaviour を使わない。同じ PlayStats なら必ず同じ結果になる（EditMode テストで確かめている）
    ・数字を変えるときは、下の const だけを直す
*/

// 1プレイの数字（スコアを固定したときの値）
public struct PlayStats
{
    // プレイ中の縁
    public int en;
    // 救済を完了した人数
    public int rescues;
    // そのうち、ど真ん中（HitZone.Center）で救済した人数
    public int centerRescues;
    // そのうち、優先救済（二重円）だった人数
    public int priorityRescues;
    // 笑顔の伝播で縁が入った回数
    public int propagations;
    // 誤投擲（色ちがい・黒客への通常弾）の回数
    public int misses;
    // 最大の福の連なり
    public int maxCombo;
    // プレイ中の最高ランク
    public ShrineRank maxRank;
}

// 遊び方の称号
public enum PlayStyle
{
    Straight = 0, // まっすぐ参拝（どれにも当てはまらない）
    Sniper   = 1, // 百発百中（ど真ん中が多い）
    Chain    = 2, // 縁結びの達人（福の連なりが長い）
    Guardian = 3, // 人助け一番（優先救済が多い）
    Smile    = 4, // 笑顔の伝道師（伝播が多い）
    Swift    = 5, // 千客万来（救済した人数が多い）
}

public class ResultScore
{
    // ---- ボーナス ----
    public const int CenterBonusEach = 30;
    public const int PriorityBonusEach = 40;
    public const int PropagationBonusEach = 10;
    public const int NoMissBonus = 500;
    // 誤投擲なしのボーナスをもらうのに要る救済の人数（何もしなかったプレイに付けない）
    public const int NoMissMinRescues = 5;

    // ---- 倍率 ----
    public const float ChainMultiplierPerCombo = 0.02f;
    public const float ChainMultiplierMax = 0.5f;
    public const float RankMultiplierStep = 0.1f;

    // ---- プレイスタイル（条件と、1つあたりの点） ----
    public const int StraightPoints = 100;
    public const float SniperMinCenterRate = 0.5f;
    public const int SniperMinRescues = 10;
    public const int SniperPointsEach = 25;
    public const int ChainMinCombo = 10;
    public const int ChainPointsEach = 30;
    public const int GuardianMinPriority = 5;
    public const int GuardianPointsEach = 35;
    public const int SmileMinPropagations = 10;
    public const int SmilePointsEach = 15;
    public const int SwiftMinRescues = 40;
    public const int SwiftPointsEach = 10;

    public PlayStats Stats { get; private set; }

    // 1. 通常スコア
    public int BaseScore { get; private set; }

    // 2. ボーナス（内訳と合計）
    public int CenterBonus { get; private set; }
    public int PriorityBonus { get; private set; }
    public int PropagationBonus { get; private set; }
    public int NoMissBonusPoints { get; private set; }
    public int BonusScore => CenterBonus + PriorityBonus + PropagationBonus + NoMissBonusPoints;

    // 3. 倍率（上乗せぶんと合計）
    public float ChainMultiplierBonus { get; private set; }
    public float RankMultiplierBonus { get; private set; }
    public float Multiplier => 1f + ChainMultiplierBonus + RankMultiplierBonus;

    // 4. プレイスタイル
    public PlayStyle Style { get; private set; }
    public int StyleScore { get; private set; }

    // とちゅうの合計（リザルトで1段ずつ数え上げる）
    public int AfterBonus => BaseScore + BonusScore;
    public int AfterMultiplier { get; private set; }
    // 最終スコア
    public int Total => AfterMultiplier + StyleScore;

    public static readonly ResultScore Empty = Compute(default);

    public static ResultScore Compute(PlayStats s)
    {
        s.en = Math.Max(0, s.en);
        s.rescues = Math.Max(0, s.rescues);
        s.centerRescues = Math.Max(0, s.centerRescues);
        s.priorityRescues = Math.Max(0, s.priorityRescues);
        s.propagations = Math.Max(0, s.propagations);
        s.misses = Math.Max(0, s.misses);
        s.maxCombo = Math.Max(0, s.maxCombo);

        var r = new ResultScore
        {
            Stats = s,
            BaseScore = s.en,
            CenterBonus = s.centerRescues * CenterBonusEach,
            PriorityBonus = s.priorityRescues * PriorityBonusEach,
            PropagationBonus = s.propagations * PropagationBonusEach,
            NoMissBonusPoints = s.misses == 0 && s.rescues >= NoMissMinRescues ? NoMissBonus : 0,
            ChainMultiplierBonus = Math.Min(ChainMultiplierMax, s.maxCombo * ChainMultiplierPerCombo),
            RankMultiplierBonus = (int)s.maxRank * RankMultiplierStep,
        };

        // 倍率は小数2けたにそろえてから掛ける（画面に出す「×1.44」と計算を同じにする）
        double multiplier = Math.Round(r.Multiplier, 2, MidpointRounding.AwayFromZero);
        r.AfterMultiplier = (int)Math.Round(r.AfterBonus * multiplier, MidpointRounding.AwayFromZero);

        PickStyle(s, out PlayStyle style, out int styleScore);
        r.Style = style;
        r.StyleScore = styleScore;
        return r;
    }

    // 条件に合う遊び方のうち、いちばん点の高いもの。同点なら先に書いたほう
    static void PickStyle(PlayStats s, out PlayStyle style, out int score)
    {
        style = PlayStyle.Straight;
        score = StraightPoints;

        bool sniper = s.rescues >= SniperMinRescues && s.centerRescues >= s.rescues * SniperMinCenterRate;
        Consider(sniper, PlayStyle.Sniper, s.centerRescues * SniperPointsEach, ref style, ref score);
        Consider(s.maxCombo >= ChainMinCombo, PlayStyle.Chain, s.maxCombo * ChainPointsEach, ref style, ref score);
        Consider(s.priorityRescues >= GuardianMinPriority, PlayStyle.Guardian, s.priorityRescues * GuardianPointsEach, ref style, ref score);
        Consider(s.propagations >= SmileMinPropagations, PlayStyle.Smile, s.propagations * SmilePointsEach, ref style, ref score);
        Consider(s.rescues >= SwiftMinRescues, PlayStyle.Swift, s.rescues * SwiftPointsEach, ref style, ref score);
    }

    static void Consider(bool qualified, PlayStyle candidate, int points, ref PlayStyle style, ref int score)
    {
        if (!qualified || points <= score) return;
        style = candidate;
        score = points;
    }

    // 今のシーンの ScoreManager・ShrineRating から計算する（スコアを固定したあとに呼ぶ）
    public static ResultScore FromCurrent()
    {
        ScoreManager sm = ScoreManager.Instance;
        if (sm == null) return Empty;
        ShrineRating rating = ShrineRating.Instance;
        return Compute(sm.StatsOf(rating != null ? rating.MaxRank : ShrineRank.C));
    }

    // 称号の文字
    public static string StyleName(PlayStyle style)
    {
        switch (style)
        {
            case PlayStyle.Sniper:   return "百発百中";
            case PlayStyle.Chain:    return "縁結びの達人";
            case PlayStyle.Guardian: return "人助け一番";
            case PlayStyle.Smile:    return "笑顔の伝道師";
            case PlayStyle.Swift:    return "千客万来";
            default:                 return "まっすぐ参拝";
        }
    }
}
