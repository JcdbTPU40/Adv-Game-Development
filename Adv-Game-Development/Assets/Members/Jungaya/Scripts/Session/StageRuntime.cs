using UnityEngine;
using UnityEngine.SceneManagement;
using Toufuku.Menu;
using Toufuku.Rescue.Mock;
using Toufuku.Scenery;

/*
    今遊んでいるステージ（StageCatalog の何番目か）を持っておいて、プレイのシーンを開いたときにその設定を入れるクラス

    ・プレイのシーン（GameSession があるシーン）を開くたびに、次の順でステージを決める
        1. 参道マップ（MainMenu）で選んだステージ（SaveSlots.SelectedStage）
        2. リザルトの「次のステージへ」「もう一度」でたのんだステージ（Request）
        3. どちらもなければ、いちばん前のステージ（タイトルから始めたとき。次の人は 1-1 から）
    ・決めたステージの時間割を MockCrowdDirector に、始まりの時刻を DayCycleController に、天候の決まりを WeatherController に入れる
      飾りセット（StageDecorSet のプレハブ）があればシーンに出す。ステージを変えるときはシーンを開きなおすので、前の飾りは残らない
      シーンの Awake のあと・Start の前（sceneLoaded）に入れるので、プレイが始まる前に間に合う
    ・シーンには何も置かなくていい（アプリの起動時に自分で sceneLoaded を受け取る）
    ・Resources に StageCatalog がなければ何もしない（シーンに書いてある設定のまま遊ぶ）
*/
public static class StageRuntime
{
    // 今のステージの番号（StageCatalog の順番）
    public static int Index { get; private set; }

    static int _requested = -1;

    public static StageDefinition Current
    {
        get
        {
            StageCatalog catalog = StageCatalog.Load();
            return catalog != null ? catalog.Get(Index) : null;
        }
    }

    // 次のステージがあるか
    public static bool HasNext
    {
        get
        {
            StageCatalog catalog = StageCatalog.Load();
            return catalog != null && Index + 1 < catalog.Count;
        }
    }

    // index 番のステージのシーン名。書いていない・Build Settings にないときは fallbackScene
    public static string SceneOf(int index, string fallbackScene)
    {
        StageCatalog catalog = StageCatalog.Load();
        StageDefinition stage = catalog != null ? catalog.Get(index) : null;
        string scene = stage != null && stage.info != null ? stage.info.sceneName : null;
        return !string.IsNullOrEmpty(scene) && Application.CanStreamedLevelBeLoaded(scene) ? scene : fallbackScene;
    }

    // 次にプレイのシーンを開いたときのステージをたのむ（リザルトのボタンが、シーンを開く直前に呼ぶ）
    public static void Request(int index)
    {
        _requested = index;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Init()
    {
        Index = 0;
        _requested = -1;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        // プレイのシーンだけ（タイトル・リザルトでは、今のステージを変えない）
        if (Object.FindAnyObjectByType<GameSession>() == null) return;

        StageCatalog catalog = StageCatalog.Load();
        if (catalog == null || catalog.Count == 0) return;

        int index = 0;
        if (SaveSlots.SelectedStage != null)
        {
            index = Mathf.Max(0, catalog.IndexOf(SaveSlots.SelectedStage.id));
            SaveSlots.SelectedStage = null;
        }
        else if (_requested >= 0)
        {
            index = _requested;
        }
        _requested = -1;
        Index = Mathf.Clamp(index, 0, catalog.Count - 1);

        Apply(catalog.Get(Index));
    }

    static void Apply(StageDefinition stage)
    {
        if (stage == null) return;

        MockCrowdDirector crowd = Object.FindAnyObjectByType<MockCrowdDirector>();
        if (crowd != null) crowd.ApplyTimetable(stage.timetable);

        DayCycleController dayCycle = Object.FindAnyObjectByType<DayCycleController>();
        if (dayCycle != null) dayCycle.SessionOffset01 = stage.dayStartOffset01;

        WeatherController weather = Object.FindAnyObjectByType<WeatherController>();
        if (weather != null) weather.ApplyStageRule(stage.weather);

        // 飾りセットを出して、重なるもとの境内の物（杉・玉垣）を消す
        int hidden = 0;
        if (stage.decorPrefab != null)
        {
            GameObject decor = Object.Instantiate(stage.decorPrefab);
            decor.name = stage.decorPrefab.name;
            StageDecorSet set = decor.GetComponent<StageDecorSet>();
            if (set != null) hidden = set.ClearOverlaps();
        }

        Debug.Log($"[Stage] {stage.info.label}「{stage.info.title}」を始めます（基準の上限 {stage.timetable.BaseCap}人 / 総上限 {stage.timetable.MaxTotalCap}人" +
                  $" / 天候 {stage.weather.weatherChance:P0}・重なり {stage.weather.comboChance:P0}・{(stage.weather.allowSevere ? $"雷雨 {stage.weather.thunderstormChance:P0}" : "激しい天候なし")}" +
                  $" / 飾り {(stage.decorPrefab != null ? stage.decorPrefab.name : "なし")}{(hidden > 0 ? $"・もとの物を {hidden}こ非表示" : "")}）" +
                  (crowd == null ? " ※ このシーンに MockCrowdDirector がないので、時間割は入れていません" : ""));
    }
}
