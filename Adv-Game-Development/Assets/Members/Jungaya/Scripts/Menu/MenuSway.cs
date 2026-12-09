using UnityEngine;

namespace Toufuku.Menu
{
    /*
        つり下がっているもの（札・お守り・紙垂）を、風にゆれるように左右へ振る

        ・付けた RectTransform を、ピボットを軸にして回す。ピボットは上（つるしている所）にしておく
        ・phase を1つずつ変えると、ばらばらにゆれる
        ・kickWhenShown に「選ばれているあいだだけ出るもの」（札の Glow など）を入れると、
          選ばれた瞬間に大きくゆれて、少しずつおさまる。選ばれているあいだは selectedAmplitude でゆれる
    */
    public class MenuSway : MonoBehaviour
    {
        [Tooltip("ふだんのゆれ幅（度）")]
        public float amplitude = 2f;
        [Tooltip("1往復にかかる時間（秒）")]
        [Min(0.1f)] public float period = 3.2f;
        [Tooltip("ゆれのずれ（0〜1）。となりと変えると、ばらばらにゆれる")]
        [Range(0f, 1f)] public float phase;

        [Header("選ばれたとき（なくてもよい）")]
        [Tooltip("これが出ているあいだを「選ばれている」とみなす（札の Glow など）")]
        public GameObject kickWhenShown;
        [Tooltip("選ばれているあいだのゆれ幅（度）")]
        public float selectedAmplitude = 3.5f;
        [Tooltip("選ばれた瞬間のゆれ幅（度）")]
        public float kickAmplitude = 14f;
        [Tooltip("選ばれた瞬間のゆれが、おさまるまで（秒）")]
        [Min(0.05f)] public float kickSeconds = 0.9f;
        [Tooltip("選ばれた瞬間のゆれの、1往復にかかる時間（秒）")]
        [Min(0.05f)] public float kickPeriod = 0.45f;

        bool _wasShown;
        float _kickAt = -100f;
        float _amplitudeNow;

        void OnEnable()
        {
            // 画面を開いたときにもう選ばれている札は、はねさせない
            _wasShown = kickWhenShown != null && kickWhenShown.activeSelf;
            _amplitudeNow = _wasShown ? selectedAmplitude : amplitude;
        }

        void Update()
        {
            // メニューは止まった時間（timeScale 0）からもどってきても動かすので、実時間で
            float time = Time.unscaledTime;
            bool shown = kickWhenShown != null && kickWhenShown.activeSelf;
            if (shown && !_wasShown) _kickAt = time;
            _wasShown = shown;

            _amplitudeNow = Mathf.MoveTowards(_amplitudeNow, shown ? selectedAmplitude : amplitude, Time.unscaledDeltaTime * 8f);
            float angle = _amplitudeNow * Mathf.Sin((time / period + phase) * Mathf.PI * 2f);

            float k = (time - _kickAt) / kickSeconds;
            if (k >= 0f && k < 1f)
            {
                float fade = (1f - k) * (1f - k);
                angle += kickAmplitude * fade * Mathf.Sin((time - _kickAt) / kickPeriod * Mathf.PI * 2f);
            }
            transform.localRotation = Quaternion.Euler(0f, 0f, angle);
        }
    }
}
