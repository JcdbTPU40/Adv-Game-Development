using System.Collections.Generic;
using UnityEngine;

namespace Toufuku.Scenery
{
    /*
        雨の「濡れ」と雪の「積雪」を、地面の色で見せる（企画書 v8 9章）
          ・地面のレンダラーの色を MaterialPropertyBlock で上書きする（マテリアルのアセットは書きかえない）
              雨: 色を暗くする（濡れた石・砂利）
              雪: 白へ寄せる
          ・地面は不透明なので、輪郭より先に描かれる。輪郭の明度・色は変わらない（6章・9章）
          ・客が立つ範囲（玉砂利・参道）は白くしすぎない。輪郭の5色が白い地面に埋もれないようにするため
            距離の線（Mark_7m など）は別のレンダラーなので、そのまま見える
          ・名前でさがすので、モデルを差しかえても名前を変えなければ動く
    */
    public class WeatherGroundTint : MonoBehaviour
    {
        [SerializeField] WeatherController weather;
        [Tooltip("地面をさがす親。空なら DayCycleController のいちばん上の親（ShrineEnvironment）。")]
        [SerializeField] Transform searchRoot;
        [Tooltip("客が立つ範囲の地面（名前が同じレンダラー）。")]
        [SerializeField] string[] playAreaNames = { "Gravel", "SandoPath" };
        [Tooltip("そのまわりの地面。")]
        [SerializeField] string[] outerNames = { "ForestFloor", "Ground" };

        [Header("雨（濡れ）")]
        [Tooltip("大雨のときに色にかける倍率。小さいほど暗い。")]
        [SerializeField, Range(0.3f, 1f)] float wetMultiplier = 0.72f;

        [Header("雪（積雪）")]
        [SerializeField, ColorUsage(false)] Color snowColor = new Color(0.92f, 0.95f, 1f);
        [Tooltip("客が立つ範囲を白へ寄せる割合。")]
        [SerializeField, Range(0f, 1f)] float playAreaSnow = 0.35f;
        [Tooltip("まわりの地面を白へ寄せる割合。")]
        [SerializeField, Range(0f, 1f)] float outerSnow = 0.7f;

        static readonly int[] ColorIds =
        {
            Shader.PropertyToID("_BaseColor"),
            Shader.PropertyToID("_Color"),
        };

        class Target
        {
            public Renderer renderer;
            public float snowAmount;
            public Color[] baseColors;   // ColorIds と同じならび
            public bool[] has;
        }

        readonly List<Target> _targets = new List<Target>();
        MaterialPropertyBlock _mpb;
        bool _collected;
        bool _tinted;
        float _appliedRain = -1f, _appliedSnow = -1f;

        void Awake()
        {
            if (weather == null) weather = GetComponentInParent<WeatherController>();
        }

        void OnDisable()
        {
            Restore();
        }

        void LateUpdate()
        {
            if (weather == null) return;

            float rain = weather.Rain, snow = weather.Snow;
            if (rain <= 0f && snow <= 0f)
            {
                Restore();
                return;
            }

            if (Mathf.Approximately(rain, _appliedRain) && Mathf.Approximately(snow, _appliedSnow)) return;
            _appliedRain = rain;
            _appliedSnow = snow;

            if (!_collected) Collect();
            _tinted = true;
            _mpb ??= new MaterialPropertyBlock();

            foreach (Target t in _targets)
            {
                if (t.renderer == null) continue;
                t.renderer.GetPropertyBlock(_mpb);
                for (int i = 0; i < ColorIds.Length; i++)
                {
                    if (!t.has[i]) continue;
                    _mpb.SetColor(ColorIds[i], Tint(t.baseColors[i], rain, snow, wetMultiplier, snowColor, t.snowAmount));
                }
                t.renderer.SetPropertyBlock(_mpb);
            }
        }

        // 地面の色。雨で暗くして（濡れ）、雪で白へ寄せる（積雪）。アルファはそのまま
        public static Color Tint(Color baseColor, float rain, float snow, float wetMultiplier, Color snowColor, float snowAmount)
        {
            float wet = Mathf.Lerp(1f, wetMultiplier, Mathf.Clamp01(rain));
            Color c = new Color(baseColor.r * wet, baseColor.g * wet, baseColor.b * wet, baseColor.a);
            Color white = new Color(snowColor.r, snowColor.g, snowColor.b, baseColor.a);
            return Color.Lerp(c, white, Mathf.Clamp01(snow) * snowAmount);
        }

        void Collect()
        {
            _collected = true;
            _targets.Clear();

            Transform root = searchRoot;
            if (root == null)
            {
                var dayCycle = FindAnyObjectByType<DayCycleController>();
                root = dayCycle != null ? dayCycle.transform.root : null;
            }
            if (root == null) return;

            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                float amount;
                if (System.Array.IndexOf(playAreaNames, r.name) >= 0) amount = playAreaSnow;
                else if (System.Array.IndexOf(outerNames, r.name) >= 0) amount = outerSnow;
                else continue;

                Material m = r.sharedMaterial;
                if (m == null) continue;

                var target = new Target
                {
                    renderer = r,
                    snowAmount = amount,
                    baseColors = new Color[ColorIds.Length],
                    has = new bool[ColorIds.Length],
                };
                for (int i = 0; i < ColorIds.Length; i++)
                {
                    target.has[i] = m.HasProperty(ColorIds[i]);
                    if (target.has[i]) target.baseColors[i] = m.GetColor(ColorIds[i]);
                }
                _targets.Add(target);
            }
        }

        // 晴にもどったら、マテリアルの色にもどす
        void Restore()
        {
            if (!_tinted) return;
            _tinted = false;
            _appliedRain = _appliedSnow = -1f;
            _mpb ??= new MaterialPropertyBlock();

            foreach (Target t in _targets)
            {
                if (t.renderer == null) continue;
                t.renderer.GetPropertyBlock(_mpb);
                for (int i = 0; i < ColorIds.Length; i++)
                    if (t.has[i]) _mpb.SetColor(ColorIds[i], t.baseColors[i]);
                t.renderer.SetPropertyBlock(_mpb);
            }
        }
    }
}
