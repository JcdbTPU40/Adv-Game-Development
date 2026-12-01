using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Toufuku.Scenery.EditorTools
{
    /*
        開いているシーンに天候オーバーレイ（WeatherController）を1つ足すメニュー
          ・DayCycleController がいる環境（ShrineEnvironment）のいちばん上の親の子に置く
          ・雨粒・ゆれ・地面・環境音の部品もいっしょに付けて、粒のマテリアルのもと（Env_Kitsunebi）を入れる
            （実行中に Shader.Find でも作れるけど、ビルドでシェーダーが外されないようにアセットを参照しておく）
          ・既定は Lottery（月ごとの抽選）。Play 中に 左Shift + F5 で晴、F6 で次の天候、F7 で前の天候、F8 で重ねる2つ目、F10 で重ねる3つ目の天候
    */
    public static class WeatherSceneSetup
    {
        const string MenuPath = "Toufuku/Scenery/天候オーバーレイをシーンに追加";
        const string ObjectName = "WeatherOverlay";
        const string ParticleTemplatePath = "Assets/Members/Jungaya/Scenery/Materials/Env_Kitsunebi.mat";
        // 効果音ラボの素材（再配布できないので、リポジトリには入れていない。README の「天候の素材」）
        const string AudioFolder = "Assets/Members/Jungaya/Audio/Weather/";
        // アセットストアの Vefects「Zap VFX URP」（これもリポジトリには入れていない）
        const string StrikeVfxPath = "Assets/Vefects/Zap VFX URP/VFX/Zap/Particles/VFX_Zap_06_White.prefab";

        [MenuItem(MenuPath)]
        static void AddToScene()
        {
            var existing = Object.FindAnyObjectByType<WeatherController>(FindObjectsInactive.Include);
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                EditorGUIUtility.PingObject(existing.gameObject);
                Debug.Log("[Weather] このシーンにはもう WeatherController があります。", existing);
                return;
            }

            var dayCycle = Object.FindAnyObjectByType<DayCycleController>(FindObjectsInactive.Include);
            if (dayCycle == null)
            {
                EditorUtility.DisplayDialog("天候オーバーレイ",
                    "このシーンに DayCycleController（ShrineEnvironment）がありません。先に ShrineEnvironment.prefab を置いてください。", "OK");
                return;
            }

            var go = new GameObject(ObjectName);
            Undo.RegisterCreatedObjectUndo(go, "Add Weather Overlay");
            go.transform.SetParent(dayCycle.transform.root, false);

            var controller = go.AddComponent<WeatherController>();
            var particles = go.AddComponent<WeatherParticles>();
            go.AddComponent<WeatherWindSway>();
            go.AddComponent<WeatherGroundTint>();
            var ambience = go.AddComponent<WeatherAmbience>();
            go.AddComponent<WeatherStreamers>();
            var lightning = go.AddComponent<WeatherLightning>();
            go.AddComponent<WeatherCustomerEffects>();

            var controllerSo = new SerializedObject(controller);
            controllerSo.FindProperty("dayCycle").objectReferenceValue = dayCycle;
            controllerSo.ApplyModifiedPropertiesWithoutUndo();

            var template = AssetDatabase.LoadAssetAtPath<Material>(ParticleTemplatePath);
            if (template != null)
            {
                var particlesSo = new SerializedObject(particles);
                particlesSo.FindProperty("particleTemplate").objectReferenceValue = template;
                particlesSo.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                Debug.LogWarning($"[Weather] {ParticleTemplatePath} が見つかりません。粒のマテリアルは実行中に作ります。");
            }

            // 素材があれば入れる。なければ空のまま（実行中に作った音・線だけの稲妻で動く）
            AssignAsset<AudioClip>(ambience, "rainClip", AudioFolder + "Weather_Rain.mp3", true);
            AssignAsset<AudioClip>(ambience, "windClip", AudioFolder + "Weather_Wind.mp3", true);
            AssignAsset<AudioClip>(ambience, "blizzardClip", AudioFolder + "Weather_Blizzard.mp3", true);
            AssignAsset<AudioClip>(ambience, "firefliesClip", AudioFolder + "Weather_NightInsects.mp3", true);
            AssignAsset<AudioClip>(lightning, "strikeClip", AudioFolder + "Weather_ThunderStrike.mp3", false);
            AssignAsset<GameObject>(lightning, "strikeVfxPrefab", StrikeVfxPath, false);

            EditorSceneManager.MarkSceneDirty(go.scene);
            Selection.activeGameObject = go;
            Debug.Log("[Weather] WeatherOverlay を追加しました。Play 中に 左Shift + F5 晴 / F6 次の天候 / F7 前の天候 / F8 重ねる2つ目 / F10 重ねる3つ目 で確認できます。", go);
        }

        // path のアセットがあれば、target の field に入れる。longLoop なら、長いループ用の読みこみ方（圧縮したままメモリに置く）にする
        static void AssignAsset<T>(Object target, string field, string path, bool longLoop) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) return;

            if (longLoop && AssetImporter.GetAtPath(path) is AudioImporter importer)
            {
                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                if (settings.loadType != AudioClipLoadType.CompressedInMemory)
                {
                    settings.loadType = AudioClipLoadType.CompressedInMemory;
                    importer.defaultSampleSettings = settings;
                    importer.SaveAndReimport();
                    asset = AssetDatabase.LoadAssetAtPath<T>(path);
                }
            }

            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = asset;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        [MenuItem(MenuPath, true)]
        static bool CanAddToScene() => !Application.isPlaying;
    }
}
