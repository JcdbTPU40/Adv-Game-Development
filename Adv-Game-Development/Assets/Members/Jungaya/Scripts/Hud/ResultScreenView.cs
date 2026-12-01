using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Toufuku.Hud
{
    /*
        リザルト画面の見た目（Resources/ResultScreenView プレハブのいちばん上に付ける）

        ・位置・文字・色・画像は、プレハブを開いてふだんどおり変える。ここは、数字と称号を書き入れるだけ
        ・出てくる順番と動きは AnimationClip（Animations/Result）
            Result_Show: 板が出る → 縁が積み上がる → 称号が判子のように押される → 今日のベスト → 福の連なり → ボタン
            Result_NewRecord: 今日のベストを更新したときの札が、光ってゆっくり息をする
            Result_Button: ボタンの光
        ・縁の積み上げ（Panel/Stack の4行）は、ここで動かす
            通常の縁 → ボーナス → 倍率 → プレイスタイル の順に1行ずつ出て、そのたびに大きい数字（EnValue）が次の合計まで数え上がる
            始まるのは Result_Show が enProgress を動かしはじめたとき。enProgress が 1 になっても積み上げが終わっていなければ、
            終わるまで Result_Show を止めて待つ（称号・今日のベスト・ボタンは、合計が出きってから出る）
            行をプレハブに置いていないときは、前と同じで enProgress に合わせて 0 → 合計を数え上げる
        ・ボタンは2つ。RetryButton（タイトルへ）と StageButton（次のステージへ / もう一度）
            StageButton の出かた（透明度・大きさ）は、Result_Show が動かす RetryButton をそのまま写す
        ・効果音もここで鳴らす（どれも、入れていなければ鳴らないだけ）
            画面が出る → 積み上げの1行ごと（行が進むほど音が高くなる）→ 合計が出きる → 称号の判子が押される
            → 今日のベストを更新していれば祝いの音 → ボタンを押す
            判子とベストの音は、Result_Show が動かす Panel/TitleValue・Panel/BestRow を見て合わせる（クリップの時間を変えても、ずれない）
        ・小林さんの ReturnToStartAfterSession / ShrineTitleSdfFont が名前で探しているので、
          Panel/RetryButton・Panel/TitleLabel/Text・Panel/TitleValue/Text の名前と親子は変えない
    */
    public class ResultScreenView : MonoBehaviour
    {
        [Header("値を書く所")]
        [SerializeField] Text enValue;
        [SerializeField] Text titleValue;
        [Tooltip("今日のベストを更新しなかったときに出すもの")]
        [SerializeField] GameObject bestNormal;
        [SerializeField] Text bestNormalText;
        [Tooltip("今日のベストを更新したときに出すもの")]
        [SerializeField] GameObject bestNew;
        [SerializeField] Text bestNewText;
        [SerializeField] Text chainText;

        [Header("積み上げ（上から順に出る。空なら前と同じ数え上げ）")]
        [SerializeField] ResultStackRow baseRow;
        [SerializeField] ResultStackRow bonusRow;
        [SerializeField] ResultStackRow multiplierRow;
        [SerializeField] ResultStackRow styleRow;
        [Tooltip("1行が出てから、次の行が出るまでの秒")]
        [SerializeField, Min(0.05f)] float stackStepSeconds = 0.85f;
        [Tooltip("1行が出きるまでの秒")]
        [SerializeField, Min(0.05f)] float stackRevealSeconds = 0.3f;
        [Tooltip("大きい数字が次の合計まで数え上がる秒")]
        [SerializeField, Min(0.05f)] float stackCountSeconds = 0.55f;
        [Tooltip("合計が増えたとき、大きい数字がいちばん大きくなるときの倍率")]
        [SerializeField, Min(1f)] float totalPunchScale = 1.12f;

        [Header("文言（{0} に数字が入る）")]
        [SerializeField] string bestNormalFormat = "今日のベスト  {0}";
        [SerializeField] string bestNewFormat = "★ 今日のベスト更新！ {0} ★";
        [SerializeField] string chainFormat = "最大の福の連なり  {0}";

        [Header("ボタン")]
        [SerializeField] Button nextButton;
        [Tooltip("ボタンが出きる（alpha がほぼ 1）までは、押しても受けない")]
        [SerializeField] CanvasGroup nextButtonGroup;
        [Tooltip("次のステージへ / もう一度")]
        [SerializeField] Button stageButton;
        [SerializeField] CanvasGroup stageButtonGroup;
        [SerializeField] Text stageButtonLabel;

        [Header("効果音（なくてもよい）")]
        [Tooltip("画面が出るとき")]
        [SerializeField] AudioClip openClip;
        [Tooltip("積み上げの1行が出るとき")]
        [SerializeField] AudioClip rowClip;
        [Tooltip("行が1つ進むごとに、rowClip の高さへ足す量")]
        [SerializeField, Range(0f, 0.3f)] float rowPitchStep = 0.12f;
        [Tooltip("合計が出きったとき")]
        [SerializeField] AudioClip totalClip;
        [Tooltip("称号の判子が押されたとき")]
        [SerializeField] AudioClip stampClip;
        [Tooltip("今日のベストを更新したとき")]
        [SerializeField] AudioClip newRecordClip;
        [Tooltip("ボタンを押したとき。シーンが変わっても最後まで鳴る")]
        [SerializeField] AudioClip buttonClip;
        [SerializeField, Range(0f, 1f)] float seVolume = 0.9f;

        [Header("演出（Result_Show が動かす）")]
        [Tooltip("縁の数え上がり。0 で 0、1 で本当の値")]
        [Range(0f, 1f)] public float enProgress = 1f;

        // ボタン「タイトルへ」が押された
        public event Action NextPressed;
        // ボタン「次のステージへ / もう一度」が押された
        public event Action StagePressed;

        const int StackSteps = 4;
        const float StackStartTimeout = 2f;

        int _en;
        int _shownEn = -1;
        bool _filled;
        // 積み上げ: 行と、その行が出たあとの合計
        readonly ResultStackRow[] _rows = new ResultStackRow[StackSteps];
        readonly int[] _subtotals = new int[StackSteps];
        bool _stackStarted;
        float _stackTime;
        // Result_Show が enProgress を 0 にもどしたのを見たか（出した直後は、前の値の 1 が残っている）
        bool _stackArmed;
        float _waitTime;
        Animator _animator;

        // 効果音
        AudioSource _se;
        // 行の音だけ別にする（高さを変えるので、ほかの音まで高くならないように）
        AudioSource _rowSe;
        CanvasGroup _titleGroup;
        CanvasGroup _bestGroup;
        int _rowsSounded;
        bool _totalSounded;
        bool _stampSounded;
        bool _bestSounded;
        bool _newRecord;

        bool HasStack => baseRow != null;
        // 積み上げが終わったか（行がなければ、いつも終わっている）
        public bool StackFinished => !HasStack || (_stackStarted && _stackTime >= StackDuration);
        float StackDuration => (StackSteps - 1) * stackStepSeconds + Mathf.Max(stackRevealSeconds, stackCountSeconds);
        TextMeshProUGUI _titleSdfText;

        // 確認用
        public string BestText { get; private set; }

        void Awake()
        {
            if (nextButton != null) nextButton.onClick.AddListener(OnNextClicked);
            if (stageButton != null) stageButton.onClick.AddListener(OnStageClicked);
            _animator = GetComponent<Animator>();

            _se = NewSource();
            _rowSe = NewSource();
            Transform title = transform.Find("Panel/TitleValue");
            if (title != null) _titleGroup = title.GetComponent<CanvasGroup>();
            Transform best = transform.Find("Panel/BestRow");
            if (best != null) _bestGroup = best.GetComponent<CanvasGroup>();
        }

        AudioSource NewSource()
        {
            AudioSource source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            // ポーズ（AudioListener.pause）の上に出ても鳴るようにする
            source.ignoreListenerPause = true;
            return source;
        }

        /*
            score: 積み上げた最終スコア。大きい数字は score.Total まで上がる
            stageButtonText: 2つ目のボタンの文字（次のステージへ / もう一度）。null か空なら、2つ目のボタンを出さない
        */
        public void Fill(ResultScore score, bool newRecord, int todayBest, string stageButtonText)
        {
            if (score == null) score = ResultScore.Empty;
            ShrineRank title = score.Stats.maxRank;
            int maxCombo = score.Stats.maxCombo;

            _en = score.Total;
            _shownEn = -1;
            _filled = true;
            FillStack(score);

            _newRecord = newRecord;
            _rowsSounded = 0;
            _totalSounded = false;
            _stampSounded = false;
            _bestSounded = false;
            Play(openClip);

            bool showStage = !string.IsNullOrEmpty(stageButtonText);
            if (stageButton != null) stageButton.gameObject.SetActive(showStage);
            if (stageButtonLabel != null && showStage) stageButtonLabel.text = stageButtonText;

            if (titleValue != null)
            {
                SetTitleRank(RankLabel(title), HudUi.RankColor(title));
            }

            BestText = string.Format(newRecord ? bestNewFormat : bestNormalFormat, HudUi.FormatScore(todayBest));
            if (bestNormal != null) bestNormal.SetActive(!newRecord);
            if (bestNew != null) bestNew.SetActive(newRecord);
            Text best = newRecord ? bestNewText : bestNormalText;
            if (best != null) best.text = BestText;

            if (chainText != null) chainText.text = string.Format(chainFormat, maxCombo);
            WriteEn();
        }

        void SetTitleRank(string label, Color color)
        {
            TMP_FontAsset font = FindTitleSdfFont();
            if (font == null)
            {
                titleValue.enabled = true;
                titleValue.text = label;
                titleValue.color = color;
                return;
            }

            if (_titleSdfText == null)
            {
                RectTransform source = titleValue.rectTransform;
                GameObject textObject = new GameObject("TitleValueSDF", typeof(RectTransform), typeof(TextMeshProUGUI));
                textObject.transform.SetParent(source.parent, false);

                RectTransform target = textObject.GetComponent<RectTransform>();
                target.anchorMin = source.anchorMin;
                target.anchorMax = source.anchorMax;
                target.pivot = source.pivot;
                target.anchoredPosition3D = source.anchoredPosition3D;
                target.sizeDelta = source.sizeDelta;
                target.localRotation = source.localRotation;
                target.localScale = source.localScale;

                _titleSdfText = textObject.GetComponent<TextMeshProUGUI>();
                _titleSdfText.font = font;
                _titleSdfText.fontSize = titleValue.fontSize;
                _titleSdfText.alignment = TextAlignmentOptions.Center;
                _titleSdfText.textWrappingMode = TextWrappingModes.NoWrap;
                _titleSdfText.overflowMode = TextOverflowModes.Overflow;
                _titleSdfText.raycastTarget = false;
                titleValue.enabled = false;
            }

            _titleSdfText.text = label;
            _titleSdfText.color = color;
        }

        static TMP_FontAsset FindTitleSdfFont()
        {
            TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            for (int i = 0; i < fonts.Length; i++)
            {
                if (fonts[i] != null && fonts[i].name == "玉ねぎ楷書激無料版v7改 SDF")
                    return fonts[i];
            }
            return null;
        }

        static string RankLabel(ShrineRank rank)
        {
            switch (rank)
            {
                case ShrineRank.C: return "貧";
                case ShrineRank.B: return "凡";
                case ShrineRank.A: return "良";
                case ShrineRank.S: return "極";
                default: return rank.ToString();
            }
        }

        // 4行に文字を入れて、見えない所から始める
        void FillStack(ResultScore score)
        {
            _stackStarted = false;
            _stackTime = 0f;
            _stackArmed = false;
            _waitTime = 0f;
            if (_animator != null) _animator.speed = 1f;
            if (enValue != null) enValue.rectTransform.localScale = Vector3.one;
            if (!HasStack) return;

            PlayStats s = score.Stats;
            _rows[0] = baseRow;
            _rows[1] = bonusRow;
            _rows[2] = multiplierRow;
            _rows[3] = styleRow;
            _subtotals[0] = score.BaseScore;
            _subtotals[1] = score.AfterBonus;
            _subtotals[2] = score.AfterMultiplier;
            _subtotals[3] = score.Total;

            baseRow.Set($"救済 {s.rescues}人", HudUi.FormatScore(score.BaseScore));
            if (bonusRow != null) bonusRow.Set(BonusDetail(score), "+" + HudUi.FormatScore(score.BonusScore));
            if (multiplierRow != null)
                multiplierRow.Set($"福の連なり {s.maxCombo}・称号「{RankLabel(s.maxRank)}」", "×" + score.Multiplier.ToString("0.00"));
            if (styleRow != null)
                styleRow.Set($"「{ResultScore.StyleName(score.Style)}」", "+" + HudUi.FormatScore(score.StyleScore));

            foreach (ResultStackRow row in _rows)
                if (row != null) row.Reveal(0f);
        }

        static string BonusDetail(ResultScore score)
        {
            PlayStats s = score.Stats;
            var parts = new System.Collections.Generic.List<string>();
            if (score.CenterBonus > 0) parts.Add($"ど真ん中 {s.centerRescues}");
            if (score.PriorityBonus > 0) parts.Add($"優先救済 {s.priorityRescues}");
            if (score.PropagationBonus > 0) parts.Add($"伝播 {s.propagations}");
            if (score.NoMissBonusPoints > 0) parts.Add("誤投擲なし");
            return parts.Count > 0 ? string.Join("・", parts) : "なし";
        }

        void LateUpdate()
        {
            if (!_filled) return;
            if (HasStack) TickStack();
            WriteEn();
            MirrorStageButton();
            TickSounds();
        }

        // 演出の進み具合を見て、まだ鳴らしていない音を鳴らす
        void TickSounds()
        {
            if (HasStack && _stackStarted)
            {
                int rows = Mathf.Clamp(Mathf.FloorToInt(_stackTime / stackStepSeconds) + 1, 0, StackSteps);
                while (_rowsSounded < rows)
                {
                    if (rowClip != null && _rows[_rowsSounded] != null)
                    {
                        _rowSe.pitch = 1f + rowPitchStep * _rowsSounded;
                        _rowSe.PlayOneShot(rowClip, seVolume);
                    }
                    _rowsSounded++;
                }
            }

            // 行がないときは、数え上がり（enProgress）が終わったときを合計とする
            bool totalDone = HasStack ? StackFinished : enProgress >= 1f;
            if (!_totalSounded && totalDone)
            {
                _totalSounded = true;
                Play(totalClip);
            }

            // 判子: 見えはじめてから、大きさが元（1）まで落ちてきたときが、押された瞬間
            if (!_stampSounded && _totalSounded && _titleGroup != null
                && _titleGroup.alpha > 0.01f && _titleGroup.transform.localScale.x <= 1f)
            {
                _stampSounded = true;
                Play(stampClip);
            }

            if (!_bestSounded && _stampSounded && _bestGroup != null && _bestGroup.alpha > 0.5f)
            {
                _bestSounded = true;
                if (_newRecord) Play(newRecordClip);
            }
        }

        void Play(AudioClip clip)
        {
            if (clip != null && _se != null) _se.PlayOneShot(clip, seVolume);
        }

        // シーンが変わっても最後まで鳴らす（ボタンを押すとすぐ次のシーンへ行くため）
        void PlayAcrossScenes(AudioClip clip)
        {
            if (clip == null) return;
            GameObject go = new GameObject("ResultSe (" + clip.name + ")");
            DontDestroyOnLoad(go);
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.ignoreListenerPause = true;
            source.PlayOneShot(clip, seVolume);
            Destroy(go, clip.length + 0.1f);
        }

        // 積み上げを進める。時間は Time.unscaledDeltaTime（ポーズで timeScale が 0 でも進む）
        void TickStack()
        {
            if (!_stackStarted)
            {
                /*
                    Result_Show が enProgress を 0 にしてから、動かしはじめるのを待つ
                    Animator がない・クリップが enProgress を動かさないときは、StackStartTimeout 秒で始める
                */
                _waitTime += Time.unscaledDeltaTime;
                bool timedOut = _animator == null || _waitTime >= StackStartTimeout;
                if (enProgress < 0.999f) _stackArmed = true;
                if (!timedOut && (!_stackArmed || enProgress <= 0f)) return;
                _stackStarted = true;
                _stackTime = 0f;
            }
            else
            {
                _stackTime += Time.unscaledDeltaTime;
            }

            for (int i = 0; i < StackSteps; i++)
            {
                if (_rows[i] != null) _rows[i].Reveal((_stackTime - i * stackStepSeconds) / stackRevealSeconds);
            }

            // Result_Show の数え上がりが終わっても、積み上げが終わるまでは先（称号・ベスト・ボタン）へ進めない
            if (_animator != null) _animator.speed = enProgress >= 1f && !StackFinished ? 0f : 1f;
        }

        // 大きい数字に今出す値。積み上げがあれば、出た行までの合計へ数え上がる
        int CurrentEn()
        {
            if (!HasStack) return Mathf.RoundToInt(_en * Mathf.Clamp01(enProgress));
            if (!_stackStarted) return 0;

            int step = Mathf.Clamp(Mathf.FloorToInt(_stackTime / stackStepSeconds), 0, StackSteps - 1);
            float t = Mathf.Clamp01((_stackTime - step * stackStepSeconds) / stackCountSeconds);
            int from = step > 0 ? _subtotals[step - 1] : 0;
            float eased = 1f - (1f - t) * (1f - t);

            if (enValue != null)
            {
                // 2行目からは、合計が増えるたびに大きい数字をぽんと大きくする
                float punch = step > 0 ? 1f + (totalPunchScale - 1f) * Mathf.Sin(t * Mathf.PI) : 1f;
                enValue.rectTransform.localScale = new Vector3(punch, punch, 1f);
            }
            return Mathf.RoundToInt(Mathf.Lerp(from, _subtotals[step], eased));
        }

        void WriteEn()
        {
            if (enValue == null) return;
            int value = CurrentEn();
            if (value == _shownEn) return;
            _shownEn = value;
            enValue.text = HudUi.FormatScore(value);
        }

        // 2つ目のボタンは、Result_Show が動かす1つ目のボタンと同じ出かたにする
        void MirrorStageButton()
        {
            if (stageButtonGroup == null || nextButtonGroup == null) return;
            stageButtonGroup.alpha = nextButtonGroup.alpha;
            stageButtonGroup.transform.localScale = nextButtonGroup.transform.localScale;
        }

        void OnNextClicked()
        {
            if (nextButtonGroup != null && nextButtonGroup.alpha < 0.99f) return;
            PlayAcrossScenes(buttonClip);
            NextPressed?.Invoke();
        }

        void OnStageClicked()
        {
            if (stageButtonGroup != null && stageButtonGroup.alpha < 0.99f) return;
            PlayAcrossScenes(buttonClip);
            StagePressed?.Invoke();
        }
    }
}
