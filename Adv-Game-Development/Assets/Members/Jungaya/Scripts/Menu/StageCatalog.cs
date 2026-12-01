using System;
using System.Collections.Generic;
using UnityEngine;
using Toufuku.Rescue;
using Toufuku.Scenery;

namespace Toufuku.Menu
{
    // 1つのステージの中身（名前と、プレイのシーンに当てはめる設定）
    [Serializable]
    public class StageDefinition
    {
        public StageInfo info = new StageInfo();

        [Tooltip("プレイを始めるときの時刻（1日の中の位置。0 日の出 / 0.25 昼 / 0.5 夕方 / 0.75 夜）。DayCycleController の sessionOffset01 に入れる")]
        [Range(0f, 1f)] public float dayStartOffset01;

        [Tooltip("このステージの時間割（同時にいる人数・客の種類の解禁・負荷ウェーブ・くじのわりあい）。客を出す MockCrowdDirector に入れる")]
        public SpawnTimetable timetable = new SpawnTimetable();

        [Tooltip("このステージの天候（出やすさ・激しさ・重なりやすさ）。WeatherController に入れる")]
        public WeatherStageRule weather = new WeatherStageRule();

        [Tooltip("このステージの飾りセット（StageDecorSet の付いたプレハブ）。空なら、もとの境内のまま")]
        public GameObject decorPrefab;
    }

    /*
        ステージの一覧（Resources/StageCatalog。遊ぶ順にならべる）

        ・プレイのシーンは1つ（GameScene）のまま、ステージごとに「時間割」「始まりの時刻」「天候」「飾りセット」だけを入れかえる
          シーンを開いたときに StageRuntime が、今のステージの設定をシーンの MockCrowdDirector・DayCycleController・WeatherController に入れて、
          飾りセット（Scenery/Prefabs/Stages）を出す
        ・ステージを足すとき: stages に1つ足して、id・名前・時間割を書く（参道マップに出すなら、MainMenu の MenuStageNode にも同じ id で足す）
        ・数字を変えるとき: このアセットを開いて、ステージの timetable を直す
    */
    [CreateAssetMenu(fileName = "StageCatalog", menuName = "Toufuku/Stage Catalog")]
    public class StageCatalog : ScriptableObject
    {
        public const string ResourceName = "StageCatalog";

        [SerializeField] List<StageDefinition> stages = new List<StageDefinition>();

        public int Count => stages.Count;

        public StageDefinition Get(int index) => index >= 0 && index < stages.Count ? stages[index] : null;

        // id のステージの番号。なければ -1
        public int IndexOf(string stageId)
        {
            if (string.IsNullOrEmpty(stageId)) return -1;
            for (int i = 0; i < stages.Count; i++)
                if (stages[i] != null && stages[i].info != null && stages[i].info.id == stageId) return i;
            return -1;
        }

        static StageCatalog _loaded;

        // Resources の一覧。なければ null（ステージの入れかえをしない。シーンに書いてある設定のまま遊ぶ）
        public static StageCatalog Load()
        {
            if (_loaded == null) _loaded = Resources.Load<StageCatalog>(ResourceName);
            return _loaded;
        }
    }
}
