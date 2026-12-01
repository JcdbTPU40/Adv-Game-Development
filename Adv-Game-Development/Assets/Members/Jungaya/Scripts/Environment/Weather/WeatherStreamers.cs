using System.Collections.Generic;
using UnityEngine;

namespace Toufuku.Scenery
{
    /*
        吹き流しと紙垂（企画書 v8 9章「紙垂・木々・吹き流しが同方向へ揺れる」）。飾りで、ゲームの情報は持たない
          ・吹き流し: 玉垣の外（|x| ≥ 9.5）に立てた柱の先に、紅白の布を付ける
          ・紙垂: 鳥居（名前が Torii の物）の貫の下に、白い紙をならべて下げる
          ・布は短い板をつないだ鎖で、風の強さに合わせて風下へなびく。風がないときは、たれたままわずかにゆれる
          ・客を隠さない（README「差し替えのルール」）: 柱は |x| ≥ 9.5、布は客の頭より高い所。コライダーは付けない
          ・色は輪郭5色とまぎれないように、白と、彩度を落とした朱にしている
          ・仮の見た目なので、デザイン班のモデルが来たらこの部品を外して、モデルに Shide / Fukinagashi で始まる名前を付ければ
            WeatherWindSway がゆらす
    */
    public class WeatherStreamers : MonoBehaviour
    {
        [SerializeField] WeatherController weather;
        [Tooltip("布・柱のマテリアルのもと（不透明の Lit）。空なら実行中に作る。")]
        [SerializeField] Material clothTemplate;

        [Header("吹き流し")]
        [Tooltip("柱を立てる位置（この GameObject からの相対）。|x| ≥ 9.5 にする。")]
        [SerializeField] Vector3[] polePositions = { new Vector3(-10.6f, 0f, 24f), new Vector3(10.6f, 0f, 24f) };
        [SerializeField, Min(1f)] float poleHeight = 6.2f;
        [SerializeField, Min(0.2f)] float streamerLength = 2.6f;
        [SerializeField, Min(0.02f)] float streamerWidth = 0.16f;
        [SerializeField] Color[] streamerColors =
        {
            new Color(0.95f, 0.94f, 0.9f),
            new Color(0.78f, 0.25f, 0.18f),
            new Color(0.95f, 0.94f, 0.9f),
            new Color(0.78f, 0.25f, 0.18f),
            new Color(0.95f, 0.94f, 0.9f),
        };
        [SerializeField] Color poleColor = new Color(0.33f, 0.22f, 0.14f);

        [Header("紙垂（鳥居）")]
        [Tooltip("鳥居をさがす親。空なら DayCycleController のいちばん上の親（ShrineEnvironment）。")]
        [SerializeField] Transform searchRoot;
        [SerializeField] string toriiName = "Torii";
        [SerializeField, Range(0, 12)] int shideCount = 6;
        [Tooltip("下げる高さ（鳥居の高さに対する割合）。")]
        [SerializeField, Range(0.3f, 1f)] float shideHeight01 = 0.68f;
        [Tooltip("ならべる幅（鳥居の幅に対する割合）。")]
        [SerializeField, Range(0.1f, 1f)] float shideSpan01 = 0.5f;
        [SerializeField, Min(0.1f)] float shideLength = 0.9f;
        [SerializeField, Min(0.02f)] float shideWidth = 0.22f;
        [SerializeField] Color shideColor = new Color(0.97f, 0.97f, 0.95f);

        [Header("なびき方")]
        [Tooltip("大風のときに吹き流しが上がる角度（度。0 で真下、90 で真横）。")]
        [SerializeField, Range(0f, 90f)] float streamerLift = 74f;
        [SerializeField, Range(0f, 90f)] float shideLift = 32f;
        [Tooltip("風がないときのゆれ（度）。")]
        [SerializeField, Range(0f, 10f)] float idleSway = 2.5f;

        class Chain
        {
            public Transform root;
            public Transform[] segments;
            public float lift;        // 大風のときに根元が上がる角度
            public float flutter;     // ばたつきの幅（度）
            public float speed;       // ばたつきの速さ
            public float phase;
        }

        readonly List<Chain> _chains = new List<Chain>();
        readonly List<Object> _owned = new List<Object>();
        readonly Dictionary<Color, Material> _materials = new Dictionary<Color, Material>();
        Mesh _quad;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        void Awake()
        {
            if (weather == null) weather = GetComponentInParent<WeatherController>();
        }

        void Start()
        {
            BuildStreamers();
            BuildShide();
        }

        void OnDestroy()
        {
            foreach (Object o in _owned)
                if (o != null) Destroy(o);
            _owned.Clear();
        }

        void Update()
        {
            float strength = weather != null ? weather.Wind : 0f;
            Vector3 wind = weather != null ? weather.WindDirection : Vector3.right;
            // ローカル +X が風下、ローカル Z のまわりに回すと、真下（-Y）から風下へ上がる
            Quaternion facing = Quaternion.LookRotation(Vector3.Cross(wind, Vector3.up), Vector3.up);
            float time = Time.time;

            foreach (Chain chain in _chains)
            {
                if (chain.root == null) continue;
                chain.root.rotation = facing;
                int n = chain.segments.Length;
                for (int i = 0; i < n; i++)
                    chain.segments[i].localRotation = Quaternion.Euler(0f, 0f,
                        SegmentAngle(i, n, strength, chain.lift, chain.flutter, idleSway, time * chain.speed + chain.phase));
            }
        }

        /*
            鎖の i 番目の板が、ひとつ前の板からさらに曲がる角度（度）
              ・根元（i=0）で lift × 風の強さ だけ上がる。先のほうは重さで少したれる
              ・波は根元から先へ送る（i ごとに位相をずらす）。風が強いほど大きくばたつく
        */
        public static float SegmentAngle(int index, int count, float strength, float lift, float flutter, float idleSway, float phase)
        {
            strength = Mathf.Clamp01(strength);
            float baseAngle = index == 0 ? lift * strength : -lift * strength * 0.25f / Mathf.Max(1, count - 1);
            float wave = Mathf.Sin(phase * Mathf.PI * 2f - index * 0.9f);
            float amplitude = Mathf.Lerp(idleSway, flutter, strength) * (index == 0 ? 0.5f : 1f);
            return baseAngle + wave * amplitude;
        }

        void BuildStreamers()
        {
            if (polePositions == null) return;
            for (int p = 0; p < polePositions.Length; p++)
            {
                var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pole.name = $"Fukinagashi_Pole_{p}";
                // README「コライダーを付けない」
                Destroy(pole.GetComponent<Collider>());
                pole.transform.SetParent(transform, false);
                pole.transform.localPosition = polePositions[p] + Vector3.up * (poleHeight * 0.5f);
                pole.transform.localScale = new Vector3(0.1f, poleHeight * 0.5f, 0.1f);
                pole.GetComponent<Renderer>().sharedMaterial = MaterialFor(poleColor);

                int count = streamerColors != null ? streamerColors.Length : 0;
                for (int i = 0; i < count; i++)
                {
                    // 柱の先から少しずつ下へずらして付ける
                    Vector3 top = polePositions[p] + Vector3.up * (poleHeight - 0.1f - i * streamerWidth * 1.15f);
                    float length = streamerLength * (1f - 0.06f * i);
                    AddChain($"Fukinagashi_{p}_{i}", top, 7, length, streamerWidth, streamerColors[i], 0f,
                        streamerLift, 9f, 1.1f + 0.07f * i, p * 0.37f + i * 0.21f);
                }
            }
        }

        void BuildShide()
        {
            if (shideCount <= 0) return;

            Transform root = searchRoot;
            if (root == null)
            {
                var dayCycle = FindAnyObjectByType<DayCycleController>();
                root = dayCycle != null ? dayCycle.transform.root : null;
            }
            if (root == null) return;

            Transform torii = null;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == toriiName) { torii = t; break; }
            }
            if (torii == null) return;

            var renderers = torii.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            Bounds b = renderers[0].bounds;
            foreach (Renderer r in renderers) b.Encapsulate(r.bounds);

            float y = b.min.y + b.size.y * shideHeight01;
            float span = b.size.x * shideSpan01;
            for (int i = 0; i < shideCount; i++)
            {
                float k = shideCount > 1 ? (float)i / (shideCount - 1) - 0.5f : 0f;
                Vector3 world = new Vector3(b.center.x + k * span, y, b.center.z);
                AddChain($"Shide_{i}", transform.InverseTransformPoint(world), 4, shideLength, shideWidth, shideColor, shideWidth * 0.5f,
                    shideLift, 12f, 1.5f, i * 0.31f);
            }
        }

        // zigzag > 0 なら、板を左右にずらして紙垂のぎざぎざにする
        void AddChain(string name, Vector3 localTop, int segmentCount, float length, float width, Color color, float zigzag,
            float lift, float flutter, float speed, float phase)
        {
            var rootGo = new GameObject(name);
            rootGo.transform.SetParent(transform, false);
            rootGo.transform.localPosition = localTop;

            float segmentLength = length / segmentCount;
            var segments = new Transform[segmentCount];
            Transform parent = rootGo.transform;
            Material material = MaterialFor(color);

            for (int i = 0; i < segmentCount; i++)
            {
                var seg = new GameObject($"Seg_{i}").transform;
                seg.SetParent(parent, false);
                seg.localPosition = i == 0 ? Vector3.zero : new Vector3(0f, -segmentLength, 0f);
                segments[i] = seg;

                var plate = new GameObject("Plate");
                plate.transform.SetParent(seg, false);
                float offset = zigzag > 0f ? (i % 2 == 0 ? -zigzag : zigzag) * 0.5f : 0f;
                plate.transform.localPosition = new Vector3(offset, -segmentLength * 0.5f, 0f);
                // 少し重ねて、曲がったときにすきまが出ないようにする
                plate.transform.localScale = new Vector3(width, segmentLength * 1.12f, 1f);
                plate.AddComponent<MeshFilter>().sharedMesh = Quad();
                var renderer = plate.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                parent = seg;
            }

            _chains.Add(new Chain { root = rootGo.transform, segments = segments, lift = lift, flutter = flutter, speed = speed, phase = phase });
        }

        Material MaterialFor(Color color)
        {
            if (_materials.TryGetValue(color, out Material m) && m != null) return m;

            if (clothTemplate != null)
            {
                m = new Material(clothTemplate);
            }
            else
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
                m = new Material(shader);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.05f);
            }
            m.name = "Weather_Cloth (Runtime)";
            m.SetColor(BaseColorId, color);
            m.color = color;
            _owned.Add(m);
            _materials[color] = m;
            return m;
        }

        // 両面の板（1×1、まん中が原点、XY 平面）。裏から見ても消えないように、表と裏の両方の面を持つ
        Mesh Quad()
        {
            if (_quad != null) return _quad;
            _quad = new Mesh { name = "Weather_ClothQuad" };
            _quad.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f),
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f),
            };
            _quad.normals = new[]
            {
                Vector3.back, Vector3.back, Vector3.back, Vector3.back,
                Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward,
            };
            _quad.uv = new[]
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f),
            };
            _quad.triangles = new[] { 0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7 };
            _quad.RecalculateBounds();
            _owned.Add(_quad);
            return _quad;
        }
    }
}
