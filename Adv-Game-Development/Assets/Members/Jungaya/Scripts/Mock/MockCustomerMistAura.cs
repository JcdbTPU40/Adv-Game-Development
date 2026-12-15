using System.Collections.Generic;
using Toufuku.Aim;
using UnityEngine;
using UnityEngine.Rendering;

namespace Toufuku.Rescue.Mock
{
    /*
        客のまわりに、お守りの色の「もや」をまとわせる（輪郭の線に重ねる。MockCustomerOutline の Mist モードで使う）

        なにを見せるか
        ・客の色（お守りの5色か、黒い客の黒）の もやが、体のうしろから ふわっと立ちのぼる
          カメラから見ると、体の左・右・頭の上に、やわらかい色のけむりがはみ出して見える
        ・もやのいちばん上のふちは、波うちながら上へ流れて、ちぎれるように消えていく
        ・小さなけむりが足元から体の横を通って、頭の上までのぼって消える
        ・危険度では変わらない（危険度は足元の筆の円で見せるので、ここでは「どのお守りか」だけを見せる）

        どう描くか（案A 穢れ の作り方をもとにした）
        ・もやは、カメラの方を向いた板を「体のうしろ」に1枚立てて描く
          体はふつうの不透明なので、板より手前にある体はそのまま全部見える（色で体がよごれない）
        ・板はうしろにあるので、上から見おろすカメラだと画面では少し上にずれて見える
          → 頭の上の「見える高さ」が体の位置とそろうように、板の上のふちの高さをなおしておく（RayYOnPlane）
        ・けむりは小さな四角をカメラに向けてならべる。ほとんどは体の横やうしろ、少しだけ体の前（うすく）

        軽くするための工夫（客は20人くらいまで出る）
        ・メッシュは客1人につき2つだけ（もやの板 / けむり）。毎フレーム中身だけ書きかえる
        ・マテリアルとテクスチャはみんなで1つずつを使いまわす（消すのは自分のメッシュだけ）
        ・毎フレーム new をしない（配列は数が変わったときだけ作りなおす）

        ※ もやの板とけむりの GameObject は客の子にしない（ほかのスクリプトが体の大きさをはかるときに、まざらないように）
          客が消えたら OnDestroy で、客がかくれたら OnDisable で、いっしょに消す
    */
    [DisallowMultipleComponent]
    public class MockCustomerMistAura : MonoBehaviour
    {
        // もやの板は5段（足元のぼかし / こいところの下 / こいところの上 / ふち / ふちの上のぼかし）
        const int VeilRows = 5;
        // ふつうの客の体の大きさ（体のレンダラーが見つからないときに使う）
        static readonly Vector3 FallbackBodySize = new Vector3(0.5f, 1.7f, 0.5f);

        [Header("もやの板（体のうしろ）")]
        [Tooltip("もやの こさ（0〜1）。色の透明度は使わず、こっちで決める。")]
        [SerializeField, Range(0f, 1f)] private float veilAlpha = 0.8f;
        [Tooltip("もやのはば（体のはばに対する倍率）。大きいほど体の横に色がはみ出す。")]
        [SerializeField, Min(1f)] private float widthScale = 1.7f;
        [Tooltip("もやのはばの下限（m）。")]
        [SerializeField, Min(0.1f)] private float minWidth = 0.6f;
        [Tooltip("もやのはばの上限（m）。となりの客のもやとくっついて、かたまりに見えないように。")]
        [SerializeField, Min(0.1f)] private float maxWidth = 1.5f;
        [Tooltip("体のうしろへ、さらにはなす距離（m）。体にめりこんで前に出てくるときは大きくする。")]
        [SerializeField, Min(0f)] private float backOffset = 0.15f;
        [Tooltip("頭のてっぺんより、どれだけ上までもやを出すか（m）。")]
        [SerializeField, Min(0f)] private float topOvershoot = 0.35f;
        [Tooltip("もやの上のふちを、両はしでどれだけ下げるか（m）。四角い板に見えず、山なりになる。")]
        [SerializeField, Min(0f)] private float archDrop = 0.18f;
        [Tooltip("上のふちの下で、こさがおちはじめるはば（m）。")]
        [SerializeField, Min(0f)] private float solidFade = 0.25f;
        [Tooltip("上のふちの上で、ぼけて消えるまでのはば（m）。")]
        [SerializeField, Min(0.01f)] private float edgeFeather = 0.22f;
        [Tooltip("足元で、もやが地面からぼけて出てくるはば（m）。")]
        [SerializeField, Min(0.01f)] private float bottomFeather = 0.15f;
        [Tooltip("もやの横の分け数。多いほど上のふちの波がなめらか。")]
        [SerializeField, Range(4, 32)] private int columns = 14;

        [Header("もやの動き")]
        [Tooltip("上のふちの波の高さ（m）。")]
        [SerializeField, Min(0f)] private float waveAmplitude = 0.07f;
        [Tooltip("上のふちの波がゆれる速さ。")]
        [SerializeField, Min(0f)] private float waveSpeed = 1.4f;
        [Tooltip("もやの もようが上へのぼる速さ（1秒あたり、もよういくつぶん）。")]
        [SerializeField, Min(0f)] private float scrollSpeed = 0.35f;
        [Tooltip("1m あたりの もようのくりかえし数。")]
        [SerializeField, Min(0.1f)] private float noiseTiling = 1.1f;

        [Header("けむり")]
        [Tooltip("けむりの数。")]
        [SerializeField, Range(0, 32)] private int wispCount = 10;
        [Tooltip("けむりの こさ（0〜1）。")]
        [SerializeField, Range(0f, 1f)] private float wispAlpha = 0.6f;
        [Tooltip("けむりの色を、どれだけ白に近づけるか（0 で客の色そのまま）。")]
        [SerializeField, Range(0f, 1f)] private float wispWhiten = 0.2f;
        [Tooltip("けむり1つの大きさ（m）。")]
        [SerializeField, Min(0.01f)] private float wispSize = 0.2f;
        [Tooltip("けむりが足元から のぼりきるまでの時間（秒）。小さいほど はやくのぼる。")]
        [SerializeField, Min(0.1f)] private float wispPeriod = 2.2f;
        [Tooltip("けむりが、頭のてっぺんより どれだけ上までのぼるか（m）。")]
        [SerializeField, Min(0f)] private float wispRiseAboveHead = 0.5f;
        [Tooltip("体の前を通るけむりの わりあい（0〜1）。ほかは体の横やうしろを通る。")]
        [SerializeField, Range(0f, 1f)] private float frontWispRatio = 0.25f;
        [Tooltip("体の前を通るけむりの こさの倍率。体がかくれないように、うすくする。")]
        [SerializeField, Range(0f, 1f)] private float frontWispAlphaScale = 0.35f;

        [Header("遠くの客")]
        [Tooltip("この距離（m）より遠い客から、もやとけむりを少しずつ大きくする。")]
        [SerializeField, Min(0.1f)] private float referenceDistance = 12f;
        [Tooltip("距離で大きくするときの上限（倍）。")]
        [SerializeField, Min(1f)] private float maxDistanceScale = 2.5f;
        [Tooltip("もやのはばと高さに、距離の大きさをどれだけきかせるか（0〜1）。大きいと遠くの客どうしがくっつく。")]
        [SerializeField, Range(0f, 1f)] private float veilDistanceInfluence = 0.4f;
        [Tooltip("けむりの大きさに、距離の大きさをどれだけきかせるか（0〜1）。")]
        [SerializeField, Range(0f, 1f)] private float wispDistanceInfluence = 0.6f;

        static Texture2D s_veilTexture;
        static Texture2D s_dotTexture;
        static Material s_veilMaterial;
        static Material s_wispMaterial;

        Transform _veilTf;
        Transform _wispTf;
        MeshRenderer _veilRenderer;
        MeshRenderer _wispRenderer;
        Mesh _veilMesh;
        Mesh _wispMesh;

        Vector3[] _veilVerts;
        Color32[] _veilColors;
        Vector2[] _veilUvs;
        Vector3[] _wispVerts;
        Color32[] _wispColors;

        float[] _wispAge;
        int[] _wispCycle;

        int _columns = -1;
        int _wispCount = -1;
        int _seed;
        float _phaseA;
        float _phaseB;

        // 体のレンダラー（1回だけさがしてとっておく。毎フレームはここから大きさだけ計算する）
        readonly List<Renderer> _bodyRenderers = new List<Renderer>();
        bool _bodyCached;

        Camera _camera;
        Color _color = Color.white;
        bool _visible = true;
        bool _built;

        // ---- 外から使うメソッド ----

        // もやの色。透明度は使わない（こさはこのクラスの設定で決めて、どの色でも同じこさにそろえる）
        public void SetColor(Color color)
        {
            _color = new Color(color.r, color.g, color.b, 1f);
        }

        // もやを出すか消すか。消している間はなにも描かない
        public void SetVisible(bool visible)
        {
            _visible = visible;
            // 出すほうは、次の LateUpdate で形を作ってから出す（古い形が1フレーム見えないように）
            if (!visible) SetRenderersEnabled(false);
        }

        // ---- Unity から呼ばれる ----

        private void Awake()
        {
            EnsureBuilt();
        }

        private void OnDisable()
        {
            // コンポーネントだけ止められたときに、止まったもやが残らないように
            SetRenderersEnabled(false);
        }

        private void OnDestroy()
        {
            // 自分のメッシュと、自分で作った板・けむりの GameObject だけをすてる（客の子ではないので、ここで消さないと残る）
            // マテリアルとテクスチャはほかの客も使っているので残す
            if (_veilMesh != null) Destroy(_veilMesh);
            if (_wispMesh != null) Destroy(_wispMesh);
            _veilMesh = null;
            _wispMesh = null;
            if (_veilTf != null) Destroy(_veilTf.gameObject);
            if (_wispTf != null) Destroy(_wispTf.gameObject);
        }

        // アニメーションのあとに体の大きさをはかりたいので LateUpdate で動かす
        private void LateUpdate()
        {
            if (!_visible) return;
            EnsureBuilt();
            if (_veilMesh == null || _wispMesh == null) return;

            if (_camera == null || !_camera.isActiveAndEnabled) _camera = Camera.main;
            Material veilMat = VeilMaterial();
            Material wispMat = WispMaterial();
            if (_camera == null || veilMat == null || wispMat == null)
            {
                SetRenderersEnabled(false);
                return;
            }

            if (_veilRenderer.sharedMaterial != veilMat) _veilRenderer.sharedMaterial = veilMat;
            if (_wispRenderer.sharedMaterial != wispMat) _wispRenderer.sharedMaterial = wispMat;
            if (Mathf.Clamp(columns, 4, 32) != _columns || Mathf.Clamp(wispCount, 0, 32) != _wispCount)
                RebuildBuffers();

            Tick(_camera.transform.position, Time.time, Mathf.Clamp(Time.deltaTime, 0f, 0.1f));
            SetRenderersEnabled(true);
        }

        // ---- 中の処理 ----


        void EnsureBuilt()
        {
            if (_built) return;
            _built = true;

            _veilTf = CreateChild("MistAura_Veil", out _veilRenderer, out _veilMesh);
            _wispTf = CreateChild("MistAura_Wisps", out _wispRenderer, out _wispMesh);

            // 客ごとに ゆれ方をずらす（みんな同じ動きだと、ならんだときに機械っぽく見える）
            _seed = GetInstanceID();
            _phaseA = Hash01(_seed, 101) * Mathf.PI * 2f;
            _phaseB = Hash01(_seed, 202) * Mathf.PI * 2f;

            RebuildBuffers();
        }

        Transform CreateChild(string childName, out MeshRenderer renderer, out Mesh mesh)
        {
            /*
                わざと客の子にしない
                足元の円（CustomerGroundRing）や天気（WeatherCustomerEffects）は、客の子のレンダラーを全部あつめて
                体の大きさをはかっている。もやの板が子にいると、体が大きいとかんちがいされて足元の円まで大きくなる
                位置は毎フレーム ワールドで決めなおすので、親がなくてもこまらない（消すのは OnDisable / OnDestroy でやる）
            */
            var go = new GameObject(childName + "_" + name);

            mesh = new Mesh { name = childName, hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            // 形を作るまでは出さない
            renderer.enabled = false;
            return go.transform;
        }

        void SetRenderersEnabled(bool on)
        {
            if (_veilRenderer != null && _veilRenderer.enabled != on) _veilRenderer.enabled = on;
            if (_wispRenderer != null && _wispRenderer.enabled != on) _wispRenderer.enabled = on;
        }

        // 分け数やけむりの数が変わったときだけ作りなおす（毎フレームは作らない）
        void RebuildBuffers()
        {
            _columns = Mathf.Clamp(columns, 4, 32);
            _wispCount = Mathf.Clamp(wispCount, 0, 32);
            int cols1 = _columns + 1;

            int veilCount = VeilRows * cols1;
            _veilVerts = new Vector3[veilCount];
            _veilColors = new Color32[veilCount];
            _veilUvs = new Vector2[veilCount];

            var veilTris = new List<int>((VeilRows - 1) * _columns * 6);
            for (int r = 0; r < VeilRows - 1; r++)
            {
                for (int c = 0; c < _columns; c++)
                {
                    int a = r * cols1 + c;
                    int b = a + 1;
                    int d = a + cols1;
                    int e = d + 1;
                    veilTris.Add(a); veilTris.Add(d); veilTris.Add(b);
                    veilTris.Add(b); veilTris.Add(d); veilTris.Add(e);
                }
            }

            int wispVerts = _wispCount * 4;
            _wispVerts = new Vector3[wispVerts];
            _wispColors = new Color32[wispVerts];
            var wispUvs = new Vector2[wispVerts];
            var wispTris = new List<int>(_wispCount * 6);
            for (int i = 0; i < _wispCount; i++)
            {
                int a = i * 4;
                wispTris.Add(a); wispTris.Add(a + 1); wispTris.Add(a + 2);
                wispTris.Add(a); wispTris.Add(a + 2); wispTris.Add(a + 3);
                // 四角のテクスチャ座標は動かないので、ここで1回だけ入れる
                wispUvs[a] = new Vector2(0f, 0f);
                wispUvs[a + 1] = new Vector2(0f, 1f);
                wispUvs[a + 2] = new Vector2(1f, 1f);
                wispUvs[a + 3] = new Vector2(1f, 0f);
            }

            _veilMesh.Clear();
            _veilMesh.SetVertices(_veilVerts);
            _veilMesh.SetColors(_veilColors);
            _veilMesh.SetUVs(0, _veilUvs);
            _veilMesh.SetTriangles(veilTris, 0);

            _wispMesh.Clear();
            _wispMesh.SetVertices(_wispVerts);
            _wispMesh.SetColors(_wispColors);
            _wispMesh.SetUVs(0, wispUvs);
            _wispMesh.SetTriangles(wispTris, 0);

            // けむりの出はじめを ばらばらにしておく（全部が足元からそろって出ないように）
            _wispAge = new float[_wispCount];
            _wispCycle = new int[_wispCount];
            for (int i = 0; i < _wispCount; i++) _wispAge[i] = Hash01(_seed, i * 13 + 7);
        }

        void Tick(Vector3 camPos, float t, float dt)
        {
            // 体の大きさ（足元・頭の高さ・はば）
            Bounds body = BodyBounds();
            float footY = body.min.y;
            float height = Mathf.Max(0.5f, body.size.y);
            float headY = footY + height;
            Vector3 center = body.center;

            // カメラの方を向く（Y軸まわりだけ回す。もやが地面とまっすぐ立つように）
            Vector3 toCam = camPos - center;
            toCam.y = 0f;
            if (toCam.sqrMagnitude < 1e-6f) toCam = Vector3.back;
            toCam.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, -toCam);

            // けむりは見おろしても平たく見えないよう、カメラにまっすぐ向ける
            Vector3 viewDir = center - camPos;
            if (viewDir.sqrMagnitude < 1e-6f) viewDir = -toCam;
            viewDir.Normalize();
            Vector3 camUp = Vector3.Cross(viewDir, right);
            if (camUp.sqrMagnitude < 1e-6f) camUp = Vector3.up;
            camUp.Normalize();

            // 遠くの客は画面で小さくなるので、少しだけ大きくする（上限つき。となりとくっつかないように）
            float dist = Vector3.Distance(camPos, center);
            float ws = Mathf.Clamp(dist / Mathf.Max(0.1f, referenceDistance), 1f, Mathf.Max(1f, maxDistanceScale));
            float veilScale = Mathf.Lerp(1f, ws, veilDistanceInfluence);

            // 箱の大きさを、カメラから見た横はばと奥行きになおす（体の向きで箱がふくらむぶんはおさえる）
            Vector3 ext = body.extents;
            float halfW = Mathf.Clamp(Mathf.Abs(right.x) * ext.x + Mathf.Abs(right.z) * ext.z, 0.12f, 0.5f);
            float halfD = Mathf.Clamp(Mathf.Abs(toCam.x) * ext.x + Mathf.Abs(toCam.z) * ext.z, 0.08f, 0.4f);

            float backDist = halfD + backOffset;
            Vector3 basePos = new Vector3(center.x, footY, center.z) - toCam * backDist;

            // 板はうしろにあるので、そのままだと画面では頭のすぐ上がずれる
            // 「体のまん中の、頭の上の点」と画面で同じ位置になる高さを、板の上でさがす
            float overshoot = topOvershoot * Mathf.Lerp(1f, ws, 0.5f);
            float topY = RayYOnPlane(camPos, new Vector3(center.x, headY + overshoot, center.z), basePos, toCam, out float persp);
            topY = Mathf.Max(topY, footY + 0.5f);

            // うしろの板は画面で少し小さく見えるので、そのぶんはばを足す
            float width = Mathf.Clamp(halfW * 2f * widthScale * veilScale, minWidth, Mathf.Max(minWidth, maxWidth));
            width *= Mathf.Clamp(persp, 1f, 1.5f);

            _veilTf.SetPositionAndRotation(basePos, Quaternion.identity);
            _wispTf.SetPositionAndRotation(basePos, Quaternion.identity);
            Matrix4x4 veilToLocal = _veilTf.worldToLocalMatrix;
            Matrix4x4 wispToLocal = _wispTf.worldToLocalMatrix;

            // ---- もやの板 ----
            float scroll = t * scrollSpeed;
            float waveT = t * waveSpeed;
            Color32 solid = ToColor32(_color, veilAlpha);
            Color32 edge = ToColor32(_color, veilAlpha * 0.55f);
            Color32 clear = ToColor32(_color, 0f);
            float arch = archDrop * veilScale;

            int cols1 = _columns + 1;
            Vector3 vmin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 vmax = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            for (int c = 0; c < cols1; c++)
            {
                float x01 = (float)c / _columns;
                float xc = x01 * 2f - 1f;
                float xw = (x01 - 0.5f) * width;

                float wave = waveAmplitude * (0.6f * Mathf.Sin(xw * 6.3f + waveT + _phaseA)
                                            + 0.4f * Mathf.Sin(xw * 11.7f - waveT * 1.6f + _phaseB));
                float edgeY = topY - arch * xc * xc + wave;

                float y0 = footY - 0.02f;
                float y1 = footY + bottomFeather;
                float y3 = Mathf.Max(y1 + 0.01f, edgeY);
                float y2 = Mathf.Clamp(edgeY - solidFade, y1, y3);
                float y4 = y3 + edgeFeather;

                Vector3 col = basePos + right * xw;
                WriteVeil(0, c, cols1, col, y0, x01, footY, scroll, clear, veilToLocal, ref vmin, ref vmax);
                WriteVeil(1, c, cols1, col, y1, x01, footY, scroll, solid, veilToLocal, ref vmin, ref vmax);
                WriteVeil(2, c, cols1, col, y2, x01, footY, scroll, solid, veilToLocal, ref vmin, ref vmax);
                WriteVeil(3, c, cols1, col, y3, x01, footY, scroll, edge, veilToLocal, ref vmin, ref vmax);
                WriteVeil(4, c, cols1, col, y4, x01, footY, scroll, clear, veilToLocal, ref vmin, ref vmax);
            }

            _veilMesh.SetVertices(_veilVerts);
            _veilMesh.SetColors(_veilColors);
            _veilMesh.SetUVs(0, _veilUvs);
            _veilMesh.bounds = MakeBounds(vmin, vmax);

            // ---- けむり ----
            vmin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            vmax = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            Color wispCol = Color.Lerp(_color, Color.white, wispWhiten);
            float riseTop = headY + wispRiseAboveHead * Mathf.Lerp(1f, ws, 0.5f);
            float riseRate = 1f / Mathf.Max(0.1f, wispPeriod);
            float sizeBase = wispSize * Mathf.Lerp(1f, ws, wispDistanceInfluence);
            Vector3 wispOrigin = new Vector3(center.x, footY, center.z);

            for (int i = 0; i < _wispCount; i++)
            {
                int key = i * 17 + _wispCycle[i] * 131;
                float speed = Mathf.Lerp(0.8f, 1.25f, Hash01(_seed, key + 1));

                float age = _wispAge[i] + dt * riseRate * speed;
                if (age >= 1f)
                {
                    // のぼりきったら足元にもどして、出る場所を入れかえる（いつも同じ所から出ないように）
                    age -= Mathf.Floor(age);
                    _wispCycle[i]++;
                    key = i * 17 + _wispCycle[i] * 131;
                }
                _wispAge[i] = age;

                float rFront = Hash01(_seed, key + 2);
                float rSide = Hash01(_seed, key + 3);
                float rX = Hash01(_seed, key + 4);
                float rDepth = Hash01(_seed, key + 5);
                float rPhase = Hash01(_seed, key + 6) * Mathf.PI * 2f;
                float rSize = Hash01(_seed, key + 7);

                float life = age;
                bool front = rFront < frontWispRatio;
                float x;
                float depth;
                float alphaScale;
                if (front)
                {
                    // 体の前を通るけむり。うすくして、体の色や顔がかくれないようにする
                    x = (rX - 0.5f) * 1.2f * halfW;
                    depth = halfD + 0.08f;
                    alphaScale = frontWispAlphaScale;
                }
                else
                {
                    // 体の横（シルエットのふち）を通って、のぼるほど少し外へひろがる
                    float side = rSide < 0.5f ? -1f : 1f;
                    x = side * (halfW * Mathf.Lerp(0.75f, 1.2f, rX) + 0.12f * life * veilScale);
                    depth = -Mathf.Lerp(0f, backDist, rDepth);
                    alphaScale = 1f;
                }
                x += Mathf.Sin(t * 1.4f + rPhase) * 0.04f * (0.4f + life);

                // はじめは はやく、上にいくほど ゆっくりのぼる
                float y = footY + 0.05f + life * (1.3f - 0.3f * life) * (riseTop - footY);
                float size = sizeBase * (0.55f + 0.9f * life) * Mathf.Lerp(0.8f, 1.2f, rSize);
                float alpha = wispAlpha * alphaScale
                            * Mathf.SmoothStep(0f, 1f, life / 0.15f)
                            * (1f - Mathf.SmoothStep(0f, 1f, (life - 0.55f) / 0.45f));

                Vector3 p = wispOrigin + right * x + toCam * depth;
                p.y = y;
                WriteQuad(i * 4, p, right * size, camUp * size, ToColor32(wispCol, alpha), wispToLocal, ref vmin, ref vmax);
            }

            if (_wispCount > 0)
            {
                _wispMesh.SetVertices(_wispVerts);
                _wispMesh.SetColors(_wispColors);
                _wispMesh.bounds = MakeBounds(vmin, vmax);
            }
        }

        void WriteVeil(int row, int c, int cols1, Vector3 col, float y, float x01, float footY, float scroll,
                       Color32 color, Matrix4x4 toLocal, ref Vector3 vmin, ref Vector3 vmax)
        {
            int i = row * cols1 + c;
            col.y = y;
            Vector3 local = toLocal.MultiplyPoint3x4(col);
            _veilVerts[i] = local;
            _veilColors[i] = color;
            // もようは高さ（m）に合わせてはり、時間で下へずらす。そうすると もようが上へのぼって見える
            _veilUvs[i] = new Vector2(x01, (y - footY) * noiseTiling - scroll);
            vmin = Vector3.Min(vmin, local);
            vmax = Vector3.Max(vmax, local);
        }

        void WriteQuad(int a, Vector3 center, Vector3 halfRight, Vector3 halfUp, Color32 color, Matrix4x4 toLocal,
                       ref Vector3 vmin, ref Vector3 vmax)
        {
            SetWisp(a, center - halfRight - halfUp, color, toLocal, ref vmin, ref vmax);
            SetWisp(a + 1, center - halfRight + halfUp, color, toLocal, ref vmin, ref vmax);
            SetWisp(a + 2, center + halfRight + halfUp, color, toLocal, ref vmin, ref vmax);
            SetWisp(a + 3, center + halfRight - halfUp, color, toLocal, ref vmin, ref vmax);
        }

        void SetWisp(int i, Vector3 world, Color32 color, Matrix4x4 toLocal, ref Vector3 vmin, ref Vector3 vmax)
        {
            Vector3 local = toLocal.MultiplyPoint3x4(world);
            _wispVerts[i] = local;
            _wispColors[i] = color;
            vmin = Vector3.Min(vmin, local);
            vmax = Vector3.Max(vmax, local);
        }

        // ---- 体の大きさ ----

        Bounds BodyBounds()
        {
            if (!_bodyCached) CacheBodyRenderers();

            bool has = false;
            Bounds b = default;
            for (int i = 0; i < _bodyRenderers.Count; i++)
            {
                Renderer r = _bodyRenderers[i];
                if (r == null)
                {
                    // モデルが入れかわったなど。次のフレームでさがしなおす
                    _bodyCached = false;
                    continue;
                }
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }

            if (!has)
            {
                Vector3 p = transform.position;
                b = new Bounds(new Vector3(p.x, p.y + FallbackBodySize.y * 0.5f, p.z), FallbackBodySize);
            }
            return b;
        }

        // 体のレンダラーを1回だけさがす。輪郭のコピー・足元の円・自分のもや・線やパーティクルは入れない
        void CacheBodyRenderers()
        {
            _bodyCached = true;
            _bodyRenderers.Clear();
            Renderer[] all = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Renderer r = all[i];
                if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;
                // 頭の上の文字（TextMesh）は体ではない
                if (r.GetComponent<TextMesh>() != null) continue;
                if (IsExcluded(r.transform)) continue;
                _bodyRenderers.Add(r);
            }
        }

        bool IsExcluded(Transform t)
        {
            while (t != null && t != transform)
            {
                if (t == _veilTf || t == _wispTf) return true;
                string n = t.name;
                if (n == "OutlineHull" || n == "MistHull" || n == "GroundRings") return true;
                t = t.parent;
            }
            return false;
        }

        // カメラから体の点を見た線が、板とまじわる高さ。n は体からカメラへの水平の向き
        // persp は「板までの距離 ÷ 体の点までの距離」（うしろの板なら 1 より大きい）
        static float RayYOnPlane(Vector3 cam, Vector3 bodyPoint, Vector3 planePoint, Vector3 n, out float persp)
        {
            persp = 1f;
            float den = Vector3.Dot(bodyPoint - cam, n);
            // カメラが真上や板のむこうにいるときは、ずらさない（へんな高さにしないため）
            if (den > -1e-3f) return bodyPoint.y;
            float k = Vector3.Dot(planePoint - cam, n) / den;
            if (k <= 0.05f || k > 4f) return bodyPoint.y;
            persp = k;
            return cam.y + k * (bodyPoint.y - cam.y);
        }

        static Bounds MakeBounds(Vector3 min, Vector3 max)
        {
            if (min.x > max.x) return new Bounds(Vector3.zero, Vector3.one);
            var b = new Bounds((min + max) * 0.5f, max - min);
            // 板がまっすぐカメラを向くと あつみが0になり、カリングで消えることがあるので少しふくらませる
            b.Expand(0.1f);
            return b;
        }

        static Color32 ToColor32(Color c, float alpha)
        {
            return new Color32(
                (byte)(Mathf.Clamp01(c.r) * 255f),
                (byte)(Mathf.Clamp01(c.g) * 255f),
                (byte)(Mathf.Clamp01(c.b) * 255f),
                (byte)(Mathf.Clamp01(alpha) * 255f));
        }

        static float Hash01(int seed, int i)
        {
            unchecked
            {
                uint h = (uint)seed * 374761393u + (uint)i * 668265263u + 0x9E3779B9u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFFu) / 16777216f;
            }
        }

        // ---- みんなで使うマテリアルとテクスチャ（1回だけ作る。消えていたら作りなおす） ----

        static Material VeilMaterial()
        {
            if (s_veilMaterial == null)
            {
                s_veilMaterial = AimRenderUtil.CreateTransparentMaterial("MistAura_Veil");
                if (s_veilMaterial == null) return null;
                s_veilMaterial.hideFlags = HideFlags.DontSave;
                // 板を先に、けむりをあとに描く（けむりが板にうもれないように）
                s_veilMaterial.renderQueue = 3000;
            }
            if (s_veilMaterial.mainTexture == null) s_veilMaterial.mainTexture = VeilTexture();
            return s_veilMaterial;
        }

        static Material WispMaterial()
        {
            if (s_wispMaterial == null)
            {
                s_wispMaterial = AimRenderUtil.CreateTransparentMaterial("MistAura_Wisp");
                if (s_wispMaterial == null) return null;
                s_wispMaterial.hideFlags = HideFlags.DontSave;
                s_wispMaterial.renderQueue = 3001;
            }
            if (s_wispMaterial.mainTexture == null) s_wispMaterial.mainTexture = DotTexture();
            return s_wispMaterial;
        }

        // もやの もよう。横は両はしをぼかし、たては上下がつながる（くりかえして のぼらせるため）
        static Texture2D VeilTexture()
        {
            if (s_veilTexture != null) return s_veilTexture;

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "MistAura_VeilTex",
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear,
                wrapModeU = TextureWrapMode.Clamp,
                wrapModeV = TextureWrapMode.Repeat,
            };

            var px = new Color32[size * size];
            const float tau = Mathf.PI * 2f;
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    // 横のはしは、なめらかに0へ（板の四角いはしが見えないように）
                    float side = Mathf.SmoothStep(0f, 1f, u / 0.28f) * Mathf.SmoothStep(0f, 1f, (1f - u) / 0.28f);
                    // たての回数を整数にしておくと、上と下がつながる
                    float n = 0.5f
                            + 0.25f * Mathf.Sin(tau * (v * 2f + u * 1.3f))
                            + 0.15f * Mathf.Sin(tau * (v * 5f - u * 2.1f) + 1.7f)
                            + 0.10f * Mathf.Sin(tau * (v * 9f + u * 4.7f) + 0.4f);
                    n = Mathf.Clamp01(n);
                    // こいところとうすいところの差を大きめにして、ちぎれたけむりっぽくする
                    float alpha = side * (0.4f + 0.6f * n);
                    byte rgb = (byte)((0.85f + 0.15f * n) * 255f);
                    px[y * size + x] = new Color32(rgb, rgb, rgb, (byte)(Mathf.Clamp01(alpha) * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            s_veilTexture = tex;
            return tex;
        }

        // ぼんやりした丸（けむり1つぶん）
        static Texture2D DotTexture()
        {
            if (s_dotTexture != null) return s_dotTexture;

            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "MistAura_DotTex",
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };

            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    // はしで必ず0になるようにして、四角の形が見えないようにする
                    float a = Mathf.Exp(-3.5f * r * r) * (1f - Mathf.SmoothStep(0f, 1f, (r - 0.8f) / 0.2f));
                    if (r >= 1f) a = 0f;
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            s_dotTexture = tex;
            return tex;
        }
    }
}
