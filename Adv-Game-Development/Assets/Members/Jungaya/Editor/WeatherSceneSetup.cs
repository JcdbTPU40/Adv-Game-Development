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
          ・既定は Lottery（月ごとの抽選）。Play 中に 左Shift + F5〜F8 で 晴／雨／風／雪 を手で切りかえられる
    */
    public static class WeatherSceneSetup
    {
        const string MenuPath = "Toufuku/Scenery/天候オーバーレイをシーンに追加";
        const string ObjectName = "WeatherOverlay";
        const string ParticleTemplatePath = "Assets/Members/Jungaya/Scenery/Materials/Env_Kitsunebi.mat";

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
            go.AddComponent<WeatherAmbience>();
            go.AddComponent<WeatherStreamers>();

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

            EditorSceneManager.MarkSceneDirty(go.scene);
            Selection.activeGameObject = go;
            Debug.Log("[Weather] WeatherOverlay を追加しました。Play 中に 左Shift + F5 晴 / F6 雨 / F7 風 / F8 雪 で確認できます。", go);
        }

        [MenuItem(MenuPath, true)]
        static bool CanAddToScene() => !Application.isPlaying;
    }
}
