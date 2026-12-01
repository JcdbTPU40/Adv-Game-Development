using UnityEngine;
using UnityEngine.UI;

namespace Toufuku.Hud
{
    /*
        リザルトの積み上げの1行（通常の縁・ボーナス・倍率・プレイスタイル）

        ・ResultScreenView プレハブの Panel/Stack の下に置く。位置・文字の大きさ・色はプレハブで変える
        ・ResultScreenView が Set で文字を入れて、Reveal を 0 → 1 に動かして出す
          出るときは、右から少しすべりこんで、数字がぽんと大きくなってからもどる
    */
    [RequireComponent(typeof(CanvasGroup))]
    public class ResultStackRow : MonoBehaviour
    {
        [SerializeField] Text label;
        [SerializeField] Text detail;
        [SerializeField] Text value;

        [Header("出るときの動き")]
        [Tooltip("すべりこむ距離（右から）")]
        [SerializeField] float slideDistance = 60f;
        [Tooltip("数字がいちばん大きくなるときの倍率")]
        [SerializeField] float valuePunchScale = 1.35f;

        CanvasGroup _group;
        RectTransform _rect;
        Vector2 _home;
        bool _homeKnown;

        void Init()
        {
            if (_group != null) return;
            _group = GetComponent<CanvasGroup>();
            _rect = (RectTransform)transform;
            if (!_homeKnown)
            {
                _home = _rect.anchoredPosition;
                _homeKnown = true;
            }
        }

        public void Set(string detailText, string valueText)
        {
            if (detail != null) detail.text = detailText;
            if (value != null) value.text = valueText;
        }

        // 0 で見えない、1 で出きった
        public void Reveal(float progress)
        {
            Init();
            float t = Mathf.Clamp01(progress);
            float eased = 1f - (1f - t) * (1f - t);
            _group.alpha = eased;
            _rect.anchoredPosition = _home + new Vector2(slideDistance * (1f - eased), 0f);
            if (value != null)
            {
                // 出きる手前でいちばん大きくなって、1 にもどる
                float punch = 1f + (valuePunchScale - 1f) * Mathf.Sin(t * Mathf.PI);
                value.rectTransform.localScale = new Vector3(punch, punch, 1f);
            }
        }
    }
}
