using UnityEngine;

namespace Toufuku.Scenery
{
    /*
        ステージごとの飾りセット（Prefabs/Stages/StageDecor_〜 のいちばん上に付ける）

        ・StageRuntime が、ステージを始めるときにこのプレハブをシーンに出す（位置はワールドの原点。中の物は GameScene の座標で置いてある）
        ・clearZones: 飾りと重なる、もとの境内の物（杉・玉垣）を消す範囲。clearContainers の名前の GameObject の子のうち、
          位置がこの範囲に入っているものを非表示にする（本殿を建てる場所の杉、屋台を置く場所の玉垣など）
        ・置き方のルールは Scenery/README.md の「客を隠さない」と同じ
            背の高い物は |x| ≥ 9.5 か、鳥居より奥（z < 7）か、カメラより高い所（y > 5.3）だけ
            コライダーは付けない
        ・中身は仮モデル（Unity のプリミティブ）。メニュー Toufuku/Scenery/ステージの飾り（仮モデル）を作りなおす で作りなおせる
          デザイン班のモデルができたら、プレハブの中身を差し替える
    */
    public class StageDecorSet : MonoBehaviour
    {
        [Tooltip("この範囲（ワールド座標）に入っている、もとの境内の物を消す")]
        [SerializeField] Bounds[] clearZones = new Bounds[0];
        [Tooltip("消す物をさがす親の名前（ShrineEnvironment の子）")]
        [SerializeField] string[] clearContainers = { "Forest", "Tamagaki" };

        public Bounds[] ClearZones
        {
            get => clearZones;
            set => clearZones = value ?? new Bounds[0];
        }

        // 飾りと重なる、もとの境内の物を消す。消した数を返す
        public int ClearOverlaps()
        {
            if (clearZones.Length == 0) return 0;

            int hidden = 0;
            foreach (string containerName in clearContainers)
            {
                GameObject container = GameObject.Find(containerName);
                if (container == null) continue;

                foreach (Transform child in container.transform)
                {
                    if (!child.gameObject.activeSelf || !IsInZone(child.position)) continue;
                    child.gameObject.SetActive(false);
                    hidden++;
                }
            }
            return hidden;
        }

        bool IsInZone(Vector3 position)
        {
            foreach (Bounds zone in clearZones)
                if (zone.Contains(position)) return true;
            return false;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.25f);
            foreach (Bounds zone in clearZones) Gizmos.DrawCube(zone.center, zone.size);
        }
    }
}
