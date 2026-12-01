using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Toufuku.Hud
{
    /*
        リザルト画面（#61 / 企画書 v8 7章「称号は最高ランクで出す」、13章「観戦体験の設計」）

        ・GameSession がスコアを固定した（IsFinished）ら出す。3:00 のあと受理済みの弾を待っている間はまだ出さない
        ・出すもの
            縁: 固定した値（3:00 をまたいだ弾の救済得点まで入った値）に、ボーナス・倍率・プレイスタイルを積み上げた合計（ResultScore）
                 通常の縁 → ボーナス → 倍率 → プレイスタイル の順に1行ずつ出して、合計を数え上げる。今日のベストもこの合計
            神社の称号: プレイ中の最高ランク（最終ランクではない。終盤の負荷ウェーブで評価が下がっても達成の記録を消さない）
            今日のベスト: 今回で更新したら大きく祝う
            最大の福の連なり
        ・見た目は ResultScreenView プレハブ（Canvas とオブジェクト）と AnimationClip。位置・文字・色・動きは、プレハブを開いて変える。
          このスクリプトは、出す・消すと、値をわたすだけ
            画面は、子に ResultScreenView が置いてあればそれを使う。なければ viewPrefab、それも空なら Resources の ResultScreenView を出す
            （だから、シーンの空の GameObject にこのスクリプトを付けるだけで動く）
            出した画面の名前は ResultScreenCanvas にする（小林さんのスクリプトが、この名前で中の部品を探している）
        ・ボタンは2つ
            「次のステージへ」: ステージの一覧（StageCatalog）で、今遊んだステージの次を始める（StageRuntime にたのんで、プレイのシーンを開く）
                次がない（最後のステージ・一覧がない）ときは「もう一度」になって、同じステージを遊びなおす
        ・ボタン「タイトルへ」でタイトルのシーンへもどる（ゲームショウで次の人に交代するため）
            もどる先は、シーンに ExhibitAutoReturn があればそちらの titleSceneName（自動復帰と同じ所）。なければ titleSceneName
            どちらも開けないとき（テスト用のシーンなど）は、前と同じ「もう一度」になる
        ・showLastResult を ON にすると、リザルト専用のシーン（ResultScene）用になる
            開いたらすぐ LastSessionResult（GameScene で ResultSceneTransition が写した値）を出す
    */
    public class ResultScreen : MonoBehaviour
    {
        // 今リザルトを出しているか（テスト用の SessionHud が、かんたんなリザルトを重ねないために見る）
        public static bool IsShowing { get; private set; }

        const string ViewName = "ResultScreenCanvas";
        const string ViewResource = "ResultScreenView";

        [Header("画面（未設定なら Resources の ResultScreenView。子に置いてあれば、それを使う）")]
        [SerializeField] ResultScreenView viewPrefab;
        [Tooltip("入れてあれば、画面の文字をぜんぶこのフォントにする（未設定なら、プレハブのフォントのまま）")]
        [SerializeField] Font font;

        [Header("リザルト専用のシーン（ResultScene）で使うとき")]
        [Tooltip("ON なら開いたらすぐ LastSessionResult を出す（GameSession を見ない）")]
        [SerializeField] bool showLastResult;
        [Tooltip("タイトルへもどれないときに「もう一度」で開くシーン名（showLastResult が ON のとき）")]
        [SerializeField] string retrySceneName = "GameScene";

        [Header("ボタン「タイトルへ」")]
        [Tooltip("もどる先のシーン名。シーンに ExhibitAutoReturn があれば、そちらの titleSceneName を使う")]
        [SerializeField] string titleSceneName = "Start";

        [Header("ボタン「次のステージへ」（次のステージは StageCatalog の順番）")]
        [SerializeField] string nextStageLabel = "次のステージへ";
        [SerializeField] string retryLabel = "もう一度";

        ResultScreenView _view;
        bool _shown;

        // 確認用: 表示した値
        // 大きい数字に出す最終スコア（積み上げた合計）
        public int ShownEn { get; private set; }
        public ResultScore ShownScore { get; private set; }
        public ShrineRank ShownTitle { get; private set; }
        public bool ShownNewRecord { get; private set; }
        public string BestText => _view != null ? _view.BestText : null;

        void Awake()
        {
            DailyBestRecorder.Ensure();
            CreateView();
        }

        void CreateView()
        {
            _view = GetComponentInChildren<ResultScreenView>(true);
            if (_view == null)
            {
                ResultScreenView prefab = viewPrefab != null ? viewPrefab : Resources.Load<ResultScreenView>(ViewResource);
                if (prefab == null)
                {
                    Debug.LogError($"[ResultScreen] 画面のプレハブがありません（Resources/{ViewResource}）", this);
                    return;
                }
                _view = Instantiate(prefab, transform);
            }
            _view.name = ViewName;
            if (font != null)
                foreach (Text text in _view.GetComponentsInChildren<Text>(true)) text.font = font;
            _view.NextPressed += OnNext;
            _view.StagePressed += OnStage;
            _view.gameObject.SetActive(false);
        }

        void OnDisable()
        {
            Hide();
        }

        void Update()
        {
            if (_view == null) return;

            if (showLastResult)
            {
                if (!_shown) Show();
                return;
            }

            GameSession session = GameSession.Instance;
            bool show = session != null && session.IsFinished;
            if (show && !_shown) Show();
            else if (!show && _shown) Hide();
        }

        void Show()
        {
            EnsureEventSystem();
            // 先に出してから値を入れる（出したときに Animator が頭から始まる）
            _view.gameObject.SetActive(true);
            Populate();
            _shown = true;
            IsShowing = true;
        }

        void Hide()
        {
            if (_view != null) _view.gameObject.SetActive(false);
            _shown = false;
            IsShowing = false;
        }

        void Populate()
        {
            if (showLastResult)
            {
                Fill(LastSessionResult.Score, LastSessionResult.NewRecord, LastSessionResult.TodayBest);
                return;
            }

            DailyBestRecorder best = DailyBestRecorder.Instance;
            ResultScore score = best != null && best.LastResult != null ? best.LastResult : ResultScore.FromCurrent();
            Fill(score, best != null && best.LastPlayWasNewRecord, best != null ? best.TodayBest : 0);
        }

        void Fill(ResultScore score, bool newRecord, int todayBest)
        {
            ShownScore = score;
            ShownEn = score.Total;
            ShownTitle = score.Stats.maxRank;
            ShownNewRecord = newRecord;
            _view.Fill(score, newRecord, todayBest, StageRuntime.HasNext ? nextStageLabel : retryLabel);
        }

        // 今遊んだシーンの名前（ResultScene では GameScene で写した名前、同じシーンに重ねて出すときは今のシーン）
        string PlayedSceneName()
        {
            if (showLastResult && LastSessionResult.HasValue) return LastSessionResult.SceneName;
            return showLastResult ? "" : SceneManager.GetActiveScene().name;
        }

        // さっき遊んだシーンをもう一度開くときのシーン名。わからなければ retrySceneName
        string ReplaySceneName()
        {
            string played = PlayedSceneName();
            return !string.IsNullOrEmpty(played) && Application.CanStreamedLevelBeLoaded(played) ? played : retrySceneName;
        }

        // ボタン: 次のステージへ。次がなければ、もう一度
        void OnStage()
        {
            if (!StageRuntime.HasNext)
            {
                Retry();
                return;
            }

            int next = StageRuntime.Index + 1;
            LoadStage(next, StageRuntime.SceneOf(next, ReplaySceneName()), "次のステージへ");
        }

        // index 番のステージをたのんで、プレイのシーンを開く
        void LoadStage(int index, string scene, string reason)
        {
            if (string.IsNullOrEmpty(scene) || !Application.CanStreamedLevelBeLoaded(scene))
            {
                Debug.LogWarning($"[ResultScreen] {reason}: シーン「{scene}」が Build Settings にありません", this);
                return;
            }

            Debug.Log($"[ResultScreen] {reason} → {scene}（ステージ {index + 1}番目）", this);
            StageRuntime.Request(index);
            Time.timeScale = 1f;
            SceneManager.LoadScene(scene, LoadSceneMode.Single);
        }

        // ボタン: タイトルへ。もどれなければ、もう一度
        void OnNext()
        {
            ExhibitAutoReturn autoReturn = FindAnyObjectByType<ExhibitAutoReturn>();
            if (autoReturn != null && autoReturn.ReturnToTitle("リザルトのボタン")) return;

            if (!string.IsNullOrEmpty(titleSceneName) && Application.CanStreamedLevelBeLoaded(titleSceneName))
            {
                Time.timeScale = 1f;
                SceneManager.LoadScene(titleSceneName, LoadSceneMode.Single);
                return;
            }

            Debug.LogWarning($"[ResultScreen] タイトルのシーン「{titleSceneName}」が Build Settings にないので、もう一度にします", this);
            Retry();
        }

        void Retry()
        {
            if (showLastResult)
            {
                // さっき遊んだステージをもう一度
                LoadStage(StageRuntime.Index, ReplaySceneName(), "もう一度");
                return;
            }

            if (GameSession.Instance != null) GameSession.Instance.Retry();
        }

        static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            if (FindAnyObjectByType<EventSystem>() != null) return;
            new GameObject("EventSystem (ResultScreen)", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }
    }
}
