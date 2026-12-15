using UnityEngine;

namespace Toufuku.Rescue
{
    /*
        足元の危険度の見せ方のしゅるい（神社らしい描き方の比べ用）

        Classic : 今までの赤い線の円と、お守り色の二重円（CustomerGroundRing がそのまま描く）
        Enso    : 筆で描いた円（円相）が D に合わせて閉じていく。足元にはこの筆の円だけを出す（二重円は出さない）

        どれを使うかは GroundRingDirector の Style.visual で決める（再生中に変えてもすぐ切りかわる）
    */
    public enum DangerRingVisualKind
    {
        Classic = 0,
        Enso = 1,
    }

    // 1フレームぶんの、描くのに必要な値。CustomerGroundRing が毎フレーム作って渡す
    public struct DangerVisualContext
    {
        // 危険度 D（0〜100）
        public float danger;
        // D を 0〜1 にしたもの（D/100）。待ちはじめから満タンまでをまるごと使う
        public float danger01;
        // D が 85 以上か（付録B UI.DANGER のドクドクの合図）
        public bool pulsing;
        // 客の当たり判定の半径（m）。円の大きさはこれを基準にする
        public float hitRadius;
        // カメラからの距離で太さを割り増す倍率（1〜）。遠くの客でも細くなりすぎないように線のはばにかける
        public float widthScale;
        // カメラの位置（ビルボードの向きなどに使う。カメラが無いときは客の真上）
        public Vector3 cameraPosition;
        // 時間（Time.time）と、前のフレームからの時間（Time.deltaTime）
        public float time;
        public float deltaTime;
        // この客のID（ひびの形などを客ごとに変えるための種）
        public int seed;
        // 客の体ぜんたいの大きさ（ワールド座標。描いている円や見せ方そのものは入らない）。足元〜頭の高さを知るのに使う
        public Bounds bodyBounds;
        // 客のいちばん上の Transform（骨をさがすなど、体にさわる見せ方が使う）
        public Transform customer;
    }

    /*
        危険度の見せ方1つぶんの土台
        CustomerGroundRing の足元（地面に水平な GroundRings の下）に、自分用の子オブジェクトを作って描く
        ・root は足元（地面より少し上）で、ローカルの XZ が地面、+Y が上。回転はしていない
        ・体の上のほうに出すもの（頭の上など）は ctx.bodyBounds（ワールド座標）を見て置く
        ・MonoBehaviour にはしない（客1人に1つ、CustomerGroundRing が持つ）
    */
    public abstract class DangerRingVisual
    {
        protected Transform Root { get; private set; }
        protected CustomerGroundRing.Style Style { get; private set; }

        // 子オブジェクトを作る。root は描く場所の親（地面に水平）
        public void Build(Transform parent, CustomerGroundRing.Style style, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Root = go.transform;
            Style = style;
            OnBuild();
            SetVisible(false);
        }

        // 見た目の設定が入れかわった（Inspector で調整したとき）
        public void SetStyle(CustomerGroundRing.Style style)
        {
            Style = style;
            OnStyleChanged();
        }

        // 出す / 消す
        public void SetVisible(bool visible)
        {
            if (Root != null && Root.gameObject.activeSelf != visible) Root.gameObject.SetActive(visible);
        }

        public bool Visible => Root != null && Root.gameObject.activeSelf;

        // 毎フレームの更新（見えているときだけ呼ばれる）
        public abstract void Tick(in DangerVisualContext ctx);

        // すてる（ほかの見せ方に切りかえたとき）
        public void Dispose()
        {
            OnDispose();
            if (Root != null) Object.Destroy(Root.gameObject);
            Root = null;
        }

        protected abstract void OnBuild();
        protected virtual void OnStyleChanged() { }
        protected virtual void OnDispose() { }

        // しゅるいから作る。Classic は CustomerGroundRing がそのまま描くので null
        public static DangerRingVisual Create(DangerRingVisualKind kind)
        {
            switch (kind)
            {
                case DangerRingVisualKind.Enso: return new EnsoRingVisual();
                default: return null;
            }
        }
    }
}
