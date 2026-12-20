using System;
using UnityEngine;
using UnityEngine.Rendering;
using Toufuku.Aim;

namespace Toufuku.Rescue
{
    /*
        案1 円相（えんそう）: 筆で描いた円が、危険度 D に合わせて少しずつ閉じていく

        見え方:
          ・D=0   : 筆をおいたところの、小さな「ぽてっ」とした墨だまりだけ。色は胡粉（白っぽい）で、おだやか
          ・D=50  : 円が半分まで描かれる。色は朱にちかづく
          ・D=100 : 円がぐるっと閉じて、少しだけ書きはじめを通りすぎる（本物の円相のように）。色は紅
          ・のこりの道は、うすい細い円で見せる。「あとどれだけ空いているか」= のこり時間が読める
          ・D=85 から、線の明るさがドクドクして、筆の先から朱と金の火の粉が飛ぶ（付録B UI.DANGER）

        こういう見せ方にした理由:
          ・円が「どこまで閉じたか」は、遠くからでも形だけで読める。色が見えにくい暗い道でも伝わる
          ・筆の先がだんだんかすれていくので、描いている「勢い」と「あせり」が出る
          ・色は胡粉 → 朱 → 紅。お守りの5色（ピンク赤・黄・黒白・緑・青）とまざらない系統にしてある
          ・いちばん外がわは当たり判定の半径をこえないようにする。外にある金の二重円を読みやすくするため

        作り:
          ・線は帯（リボン）のメッシュ1つ。のこりの道のうすい円も同じメッシュに入れて、描く回数を1回にする
          ・火の粉は板（4頂点）をいくつか使いまわす。ParticleSystem は使わない
          ・テクスチャとマテリアルは全員で1つを共有する。メッシュだけ客ごと
    */
    [Serializable]
    public class EnsoSettings
    {
        [Header("形（当たり判定の半径に対する倍率）")]
        [Tooltip("筆の円の半径。1 で当たり判定の外周と同じ。")]
        [Range(0.3f, 1.0f)] public float radiusRatio = 0.9f;
        [Tooltip("線の外がわがこえてはいけない半径。外の金の二重円とかさならないようにする。")]
        [Range(0.5f, 1.1f)] public float outerLimitRatio = 1.0f;
        [Tooltip("書きはじめの向き（度）。0 で奥（+Z）、90 で右（+X）。上から見て時計まわりに描いていく。")]
        public float startAngleDeg = 0f;
        [Tooltip("D=0 のときに見える、書きはじめの墨だまりの長さ（度）。")]
        [Range(0f, 60f)] public float minSweepDeg = 16f;
        [Tooltip("D=100 のとき、書きはじめを通りすぎて描く長さ（度）。本物の円相のように少しはみ出させる。")]
        [Range(0f, 60f)] public float overshootDeg = 18f;
        [Tooltip("はみ出した部分を内がわへずらす量（当たり判定の半径に対する割合）。重なりが見分けやすくなる。")]
        [Range(0f, 0.3f)] public float overshootDrift = 0.06f;
        [Tooltip("円のゆがみ（半径に対する割合）。手で描いたゆらぎ。")]
        [Range(0f, 0.1f)] public float radialWobble = 0.025f;
        [Tooltip("円の分割数。多いほどなめらかで重い。")]
        [Range(16, 128)] public int segments = 96;

        [Header("筆の太さ（m。遠くの客では距離で割り増しする）")]
        [Tooltip("線のふつうの太さ。")]
        [Min(0.005f)] public float bodyWidth = 0.15f;
        [Tooltip("書きはじめの墨だまりの太さ（ふつうの太さに対する倍率）。")]
        [Range(1f, 3f)] public float startBlobScale = 1.7f;
        [Tooltip("墨だまりが細くなっていく長さ（m）。")]
        [Min(0.01f)] public float blobLength = 0.18f;
        [Tooltip("筆の先のいちばん細いところ（ふつうの太さに対する割合）。")]
        [Range(0f, 1f)] public float tipWidthRatio = 0.2f;
        [Tooltip("筆の先が細くなっていく長さ（m）。")]
        [Min(0.01f)] public float tipLength = 0.35f;
        [Tooltip("筆の強さのゆらぎ（太さに対する割合）。客ごとに形が少しちがう。")]
        [Range(0f, 0.5f)] public float widthWobble = 0.18f;
        [Tooltip("ゆらぎの細かさ（1周で何回くらい太い・細いをくりかえすか）。")]
        [Range(1f, 12f)] public float wobbleFrequency = 3f;
        [Tooltip("D=0 のときの太さの倍率。")]
        [Min(0.1f)] public float widthAtLowD = 0.85f;
        [Tooltip("D=100 のときの太さの倍率。D が上がるほど太く強くする。")]
        [Min(0.1f)] public float widthAtHighD = 1.25f;
        [Tooltip("線の太さの上限（当たり判定の半径に対する割合）。遠くの客で太くしすぎて、円の中がうまらないようにする。")]
        [Range(0.05f, 1f)] public float maxWidthRatio = 0.45f;

        [Header("のこりの道（うすい円）")]
        [Tooltip("のこりの道の線の太さ（m）。")]
        [Min(0.002f)] public float ghostWidth = 0.035f;
        [Tooltip("のこりの道の色。足元は筆の円だけにしたいので、初期値はとうめい（α=0）。出したいときは α を上げる。")]
        public Color ghostColor = new Color(0.96f, 0.93f, 0.86f, 0f);
        [Tooltip("D=85 以上で、のこりの道がドクドクにあわせて近づく色。")]
        public Color ghostUrgentColor = new Color(0.91f, 0.27f, 0.17f, 0f);

        [Header("色（お守りの5色とまざらない系統にする）")]
        [Tooltip("D が低いとき（胡粉）。おだやかに見せる。")]
        public Color calmColor = new Color(0.97f, 0.94f, 0.87f, 0.9f);
        [Tooltip("D がまん中あたり（朱）。")]
        public Color midColor = new Color(0.91f, 0.27f, 0.17f, 0.95f);
        [Tooltip("D=100 ちかく（紅）。")]
        public Color highColor = new Color(0.85f, 0.07f, 0.13f, 1f);
        [Tooltip("この D（0〜1）までは胡粉のまま。")]
        [Range(0f, 1f)] public float calmUntil = 0.2f;
        [Tooltip("この D（0〜1）でちょうど朱になる。そこから先は紅へ。")]
        [Range(0f, 1f)] public float midAt = 0.6f;
        [Tooltip("線の場所による色のこさのむら（0 でむらなし）。")]
        [Range(0f, 0.4f)] public float colorJitter = 0.12f;

        [Header("D=85 以上（ドクドクと火の粉）")]
        [Tooltip("ドクドクの速さ（回/秒）。")]
        [Min(0f)] public float pulsePerSecond = 2.0f;
        [Tooltip("ドクドクでいちばん暗くなったときの明るさ（0〜1）。")]
        [Range(0f, 1f)] public float pulseMinAlpha = 0.4f;
        [Tooltip("ドクドクにあわせて太くなる量（太さに対する割合）。")]
        [Range(0f, 0.5f)] public float pulseWidthBoost = 0.12f;
        [Tooltip("火の粉の数（使いまわす板の数）。0 で火の粉なし。")]
        [Range(0, 32)] public int sparkCount = 12;
        [Tooltip("1秒に出す火の粉の数。")]
        [Min(0f)] public float sparkRate = 16f;
        [Tooltip("火の粉が消えるまでの時間（秒）。")]
        [Min(0.05f)] public float sparkLife = 0.7f;
        [Tooltip("火の粉の大きさ（m）。遠くの客では距離で割り増しする。")]
        [Min(0.01f)] public float sparkSize = 0.12f;
        [Tooltip("火の粉が飛び出す速さ（m/秒）。")]
        [Min(0f)] public float sparkSpeed = 1.1f;
        [Tooltip("火の粉が上へうかぶ強さ（m/秒²）。")]
        public float sparkBuoyancy = 0.8f;
        [Tooltip("火の粉がおそくなっていく強さ。")]
        [Min(0f)] public float sparkDrag = 2.0f;
        [Tooltip("火の粉の色その1（朱）。")]
        public Color sparkColorA = new Color(1f, 0.38f, 0.2f, 1f);
        [Tooltip("火の粉の色その2（金）。")]
        public Color sparkColorB = new Color(1f, 0.8f, 0.42f, 1f);
    }

    public class EnsoRingVisual : DangerRingVisual
    {
        // 地面との重なりでちらつかないように、うすい円 → 筆の線 の順に少しずつ持ち上げる
        const float GhostY = 0.012f;
        const float StrokeY = 0.022f;
        const float SparkStartY = 0.05f;
        const float TwoPi = Mathf.PI * 2f;

        // 全員で共有する（客ごとに作るとメモリと描く手間がふえるため）。消すのはしない
        static Material s_brushMaterial;
        static Material s_sparkMaterial;
        static Texture2D s_brushTexture;
        static Texture2D s_dotTexture;
        static readonly EnsoSettings s_fallback = new EnsoSettings();

        struct Spark
        {
            public Vector3 pos;
            public Vector3 vel;
            public float age;
            public float life;
            public float size;
            public float tint;
            public bool alive;
        }

        // 筆の線（のこりの道もいっしょ）
        Mesh _strokeMesh;
        MeshRenderer _strokeRenderer;
        Vector3[] _strokeVerts;
        Color32[] _strokeColors;
        int _segments = -1;

        // 火の粉
        Mesh _sparkMesh;
        MeshRenderer _sparkRenderer;
        Vector3[] _sparkVerts;
        Color32[] _sparkColors;
        Spark[] _sparks;
        int _sparkCount = -1;
        float _spawnCarry;

        // 客ごとのちがい（seed は Tick で初めてわかるので、そこで決める）
        bool _seeded;
        int _seed;
        float _phase1;
        float _phase2;
        float _phase3;
        uint _rng = 1u;

        EnsoSettings S => Style != null && Style.enso != null ? Style.enso : s_fallback;

        protected override void OnBuild()
        {
            EnsureShared();

            _strokeMesh = CreatePart("EnsoStroke", s_brushMaterial, out _strokeRenderer);
            _sparkMesh = CreatePart("EnsoSparks", s_sparkMaterial, out _sparkRenderer);
            _sparkRenderer.enabled = false;

            var s = S;
            RebuildStroke(Mathf.Clamp(s.segments, 16, 128));
            RebuildSparks(Mathf.Clamp(s.sparkCount, 0, 32));
        }

        protected override void OnStyleChanged()
        {
            // 数が変わったときだけ作りなおす。Inspector で直接いじられたときは Tick でも気づける
            SyncStructure();
        }

        protected override void OnDispose()
        {
            if (_strokeMesh != null) UnityEngine.Object.Destroy(_strokeMesh);
            if (_sparkMesh != null) UnityEngine.Object.Destroy(_sparkMesh);
            _strokeMesh = null;
            _sparkMesh = null;
        }

        public override void Tick(in DangerVisualContext ctx)
        {
            if (_strokeMesh == null) return;

            SyncStructure();
            if (!_seeded || ctx.seed != _seed) InitSeed(ctx.seed);

            var s = S;
            float d = Mathf.Clamp01(ctx.danger01);
            float hitR = Mathf.Max(0.05f, ctx.hitRadius);
            float ws = Mathf.Max(1f, ctx.widthScale);
            float dt = Mathf.Clamp(ctx.deltaTime, 0f, 0.1f);

            // D=85 からのドクドク（0〜1）。ふだんは 1 のまま
            float beat = 0f;
            float pulseAlpha = 1f;
            float pulseWidth = 1f;
            if (ctx.pulsing)
            {
                beat = 0.5f + 0.5f * Mathf.Sin(ctx.time * s.pulsePerSecond * TwoPi);
                pulseAlpha = Mathf.Lerp(s.pulseMinAlpha, 1f, beat);
                pulseWidth = 1f + s.pulseWidthBoost * beat;
            }

            float body = s.bodyWidth * Mathf.Lerp(s.widthAtLowD, s.widthAtHighD, d) * ws * pulseWidth;
            // 遠くの客で太くしすぎると、円の中がうまって形が読めなくなるので、上限をつける
            body = Mathf.Min(body, hitR * Mathf.Max(0.05f, s.maxWidthRatio));
            float maxW = body * Mathf.Max(1f, s.startBlobScale) * (1f + Mathf.Abs(s.widthWobble));

            // 外がわが二重円にかからないように、半径を内へよせる。
            // 墨だまりのような太いところは、下で「内がわへふくらませる」ので、ここではふつうの太さだけ見る
            float outerLimit = hitR * s.outerLimitRatio;
            float bodyHalfMax = body * (1f + Mathf.Abs(s.widthWobble)) * 0.5f;
            float r = hitR * s.radiusRatio;
            r = Mathf.Max(hitR * 0.5f, Mathf.Min(r, outerLimit - bodyHalfMax));
            float innerMin = hitR * 0.05f;

            int segs = _segments;
            float radialWobble = s.radialWobble;

            // ---- のこりの道（うすい円） ----
            Color ghost = ctx.pulsing ? Color.Lerp(s.ghostColor, s.ghostUrgentColor, beat) : s.ghostColor;
            Color32 ghost32 = ghost;
            float gw = s.ghostWidth * ws * 0.5f;
            for (int i = 0; i <= segs; i++)
            {
                float th = (float)i / segs * TwoPi;
                float rr = r * (1f + radialWobble * Mathf.Sin(th * 2f + _phase3));
                float sx = Mathf.Sin(th);
                float cz = Mathf.Cos(th);
                int v = i * 2;
                _strokeVerts[v] = new Vector3(sx * (rr - gw), GhostY, cz * (rr - gw));
                _strokeVerts[v + 1] = new Vector3(sx * (rr + gw), GhostY, cz * (rr + gw));
                _strokeColors[v] = ghost32;
                _strokeColors[v + 1] = ghost32;
            }

            // ---- 筆の線 ----
            Color baseColor = DangerColor(s, d);
            float startRad = s.startAngleDeg * Mathf.Deg2Rad;
            float overshootRad = Mathf.Max(0f, s.overshootDeg) * Mathf.Deg2Rad;
            float sweepRad = Mathf.Lerp(s.minSweepDeg * Mathf.Deg2Rad, TwoPi + overshootRad, d);
            float arcLen = Mathf.Max(0.001f, sweepRad * r);
            // 短いうちは、墨だまりと筆の先が線の中でぶつからないようにちぢめる
            float blobLen = Mathf.Min(s.blobLength, arcLen * 0.6f);
            float tipLen = Mathf.Min(s.tipLength, arcLen * 0.5f);
            float blobExtra = Mathf.Max(0f, s.startBlobScale - 1f);
            float drift = hitR * s.overshootDrift;

            int baseIndex = (segs + 1) * 2;
            Vector3 tipPos = Vector3.zero;
            Vector3 tipTangent = Vector3.forward;
            Vector3 tipOut = Vector3.right;

            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                float rel = t * sweepRad;
                float th = startRad + rel;
                float dist = t * arcLen;

                // 筆圧: はじめは太く押しつけ、まん中はゆらぎながら一定、先はすっと細くぬける
                float startF = 1f + blobExtra * (1f - Smooth(0f, blobLen, dist));
                float tipF = Mathf.Lerp(s.tipWidthRatio, 1f, Smooth(0f, tipLen, arcLen - dist));
                // ゆらぎは角度で決める。線がのびても、もう描いたところの形が動かないように
                float wob = 1f + s.widthWobble *
                    (0.65f * Mathf.Sin(th * s.wobbleFrequency + _phase1) +
                     0.35f * Mathf.Sin(th * s.wobbleFrequency * 2.37f + _phase2));
                float hw = Mathf.Max(0f, body * startF * tipF * wob) * 0.5f;

                float rr = r * (1f + radialWobble * Mathf.Sin(th * 2f + _phase3));
                float over = rel - TwoPi;
                if (over > 0f && overshootRad > 0.0001f) rr -= drift * (over / overshootRad);

                float sx = Mathf.Sin(th);
                float cz = Mathf.Cos(th);
                // 外がわは上限でとめて、はみ出すぶんは内がわへふくらませる（金の二重円を読みやすく保つため）
                float outerR = Mathf.Min(rr + hw, outerLimit);
                float innerR = Mathf.Max(innerMin, outerR - hw * 2f);
                int v = baseIndex + i * 2;
                _strokeVerts[v] = new Vector3(sx * innerR, StrokeY, cz * innerR);
                _strokeVerts[v + 1] = new Vector3(sx * outerR, StrokeY, cz * outerR);

                float lum = 1f - s.colorJitter * (0.5f + 0.5f * Mathf.Sin(th * 5f + _phase3 * 1.7f));
                Color c = new Color(baseColor.r * lum, baseColor.g * lum, baseColor.b * lum, baseColor.a * pulseAlpha);
                Color32 c32 = c;
                _strokeColors[v] = c32;
                _strokeColors[v + 1] = c32;

                if (i == segs)
                {
                    tipPos = new Vector3(sx * rr, StrokeY, cz * rr);
                    tipTangent = new Vector3(cz, 0f, -sx);
                    tipOut = new Vector3(sx, 0f, cz);
                }
            }

            _strokeMesh.SetVertices(_strokeVerts);
            _strokeMesh.SetColors(_strokeColors);
            float ext = hitR * Mathf.Max(1f, s.outerLimitRatio) + maxW + 0.1f;
            _strokeMesh.bounds = new Bounds(new Vector3(0f, StrokeY, 0f), new Vector3(ext * 2f, 0.1f, ext * 2f));

            UpdateSparks(in ctx, s, tipPos, tipTangent, tipOut, ws, dt, hitR);
        }

        // ---- 火の粉 ----

        void UpdateSparks(in DangerVisualContext ctx, EnsoSettings s, Vector3 tipPos, Vector3 tangent, Vector3 outward, float ws, float dt, float hitR)
        {
            int n = _sparkCount;
            if (n <= 0)
            {
                _sparkRenderer.enabled = false;
                return;
            }

            // 出す
            if (ctx.pulsing)
            {
                _spawnCarry += s.sparkRate * dt;
                int guard = n;
                while (_spawnCarry >= 1f && guard-- > 0)
                {
                    _spawnCarry -= 1f;
                    if (!Spawn(s, tipPos, tangent, outward, ws)) break;
                }
                if (_spawnCarry > 1f) _spawnCarry = 1f;
            }
            else
            {
                _spawnCarry = 0f;
            }

            // 動かす
            bool anyAlive = false;
            float damp = Mathf.Max(0f, 1f - s.sparkDrag * dt);
            for (int k = 0; k < n; k++)
            {
                if (!_sparks[k].alive) continue;
                Spark sp = _sparks[k];
                sp.age += dt;
                if (sp.age >= sp.life)
                {
                    sp.alive = false;
                }
                else
                {
                    sp.vel.y += s.sparkBuoyancy * dt;
                    sp.vel *= damp;
                    sp.pos += sp.vel * dt;
                    anyAlive = true;
                }
                _sparks[k] = sp;
            }

            if (!anyAlive)
            {
                // 何も出ていないときは、メッシュを送らずに描くのもやめる
                _sparkRenderer.enabled = false;
                return;
            }
            _sparkRenderer.enabled = true;

            // カメラのほうを向ける。火の粉どうしは近いので、向きは1回だけ計算する
            Vector3 camLocal = Root.InverseTransformPoint(ctx.cameraPosition);
            Vector3 toCam = camLocal - tipPos;
            if (toCam.sqrMagnitude < 1e-6f) toCam = Vector3.up;
            toCam.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, toCam);
            if (right.sqrMagnitude < 1e-6f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(toCam, right).normalized;

            for (int k = 0; k < n; k++)
            {
                int v = k * 4;
                Spark sp = _sparks[k];
                if (!sp.alive)
                {
                    _sparkVerts[v] = Vector3.zero;
                    _sparkVerts[v + 1] = Vector3.zero;
                    _sparkVerts[v + 2] = Vector3.zero;
                    _sparkVerts[v + 3] = Vector3.zero;
                    Color32 clear = new Color32(0, 0, 0, 0);
                    _sparkColors[v] = clear;
                    _sparkColors[v + 1] = clear;
                    _sparkColors[v + 2] = clear;
                    _sparkColors[v + 3] = clear;
                    continue;
                }

                float f = sp.age / sp.life;
                float h = sp.size * 0.5f * (1f - 0.5f * f);
                float fadeIn = Mathf.Clamp01(f * 10f);
                float fadeOut = 1f - f;
                Color c = Color.Lerp(s.sparkColorA, s.sparkColorB, sp.tint);
                c.a *= fadeIn * fadeOut * Mathf.Sqrt(fadeOut);
                Color32 c32 = c;

                Vector3 rx = right * h;
                Vector3 uy = up * h;
                _sparkVerts[v] = sp.pos - rx - uy;
                _sparkVerts[v + 1] = sp.pos + rx - uy;
                _sparkVerts[v + 2] = sp.pos + rx + uy;
                _sparkVerts[v + 3] = sp.pos - rx + uy;
                _sparkColors[v] = c32;
                _sparkColors[v + 1] = c32;
                _sparkColors[v + 2] = c32;
                _sparkColors[v + 3] = c32;
            }

            _sparkMesh.SetVertices(_sparkVerts);
            _sparkMesh.SetColors(_sparkColors);
            float ext = hitR * 1.5f + 2f;
            _sparkMesh.bounds = new Bounds(new Vector3(0f, 1f, 0f), new Vector3(ext * 2f, 3f, ext * 2f));
        }

        bool Spawn(EnsoSettings s, Vector3 tipPos, Vector3 tangent, Vector3 outward, float ws)
        {
            for (int k = 0; k < _sparkCount; k++)
            {
                if (_sparks[k].alive) continue;

                // 筆の先から、描いている向きへ押し出されるように飛ばす
                float speed = s.sparkSpeed;
                Vector3 jitter = new Vector3(NextFloat() - 0.5f, 0f, NextFloat() - 0.5f) * (s.bodyWidth * ws * 0.5f);
                Spark sp;
                sp.pos = tipPos + jitter + new Vector3(0f, SparkStartY - StrokeY, 0f);
                sp.vel = tangent * (speed * Mathf.Lerp(0.3f, 0.8f, NextFloat()))
                       + outward * (speed * Mathf.Lerp(-0.3f, 0.6f, NextFloat()))
                       + Vector3.up * (speed * Mathf.Lerp(0.6f, 1.2f, NextFloat()));
                sp.age = 0f;
                sp.life = s.sparkLife * Mathf.Lerp(0.6f, 1.2f, NextFloat());
                sp.size = s.sparkSize * Mathf.Lerp(0.6f, 1.3f, NextFloat()) * ws;
                sp.tint = NextFloat();
                sp.alive = true;
                _sparks[k] = sp;
                return true;
            }
            return false;
        }

        // ---- 色 ----

        // 胡粉 → 朱 → 紅。はじめはしばらく胡粉のままにして、おだやかに見せる
        static Color DangerColor(EnsoSettings s, float d)
        {
            float midAt = Mathf.Max(0.001f, s.midAt);
            if (d <= midAt)
            {
                float t = Smooth(Mathf.Min(s.calmUntil, midAt - 0.001f), midAt, d);
                return Color.Lerp(s.calmColor, s.midColor, t);
            }
            float t2 = Mathf.InverseLerp(midAt, 1f, d);
            return Color.Lerp(s.midColor, s.highColor, t2);
        }

        // ---- 作る ----

        void SyncStructure()
        {
            if (_strokeMesh == null) return;
            var s = S;
            int segs = Mathf.Clamp(s.segments, 16, 128);
            if (segs != _segments) RebuildStroke(segs);
            int sc = Mathf.Clamp(s.sparkCount, 0, 32);
            if (sc != _sparkCount) RebuildSparks(sc);
        }

        Mesh CreatePart(string partName, Material material, out MeshRenderer renderer)
        {
            var go = new GameObject(partName);
            go.transform.SetParent(Root, false);

            var filter = go.AddComponent<MeshFilter>();
            renderer = go.AddComponent<MeshRenderer>();

            var mesh = new Mesh { name = partName };
            mesh.hideFlags = HideFlags.DontSave;
            mesh.MarkDynamic();
            filter.sharedMesh = mesh;

            if (material != null) renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return mesh;
        }

        // のこりの道の帯と、筆の線の帯を、1つのメッシュに入れる（のこりの道を先に描いて、筆の線を上にのせる）
        void RebuildStroke(int segs)
        {
            _segments = segs;
            int strip = (segs + 1) * 2;
            int total = strip * 2;

            _strokeVerts = new Vector3[total];
            _strokeColors = new Color32[total];
            var uvs = new Vector2[total];
            var tris = new int[segs * 6 * 2];

            for (int i = 0; i <= segs; i++)
            {
                // のこりの道は、かすれのない場所の模様を使う
                uvs[i * 2] = new Vector2(0.3f, 0f);
                uvs[i * 2 + 1] = new Vector2(0.3f, 1f);

                // 筆の線は、はじめ（U=0）から先（U=1）まで。先にいくほどかすれる
                float u = (float)i / segs;
                uvs[strip + i * 2] = new Vector2(u, 0f);
                uvs[strip + i * 2 + 1] = new Vector2(u, 1f);
            }

            int ti = 0;
            for (int part = 0; part < 2; part++)
            {
                int b = part * strip;
                for (int i = 0; i < segs; i++)
                {
                    int a = b + i * 2;
                    tris[ti++] = a;
                    tris[ti++] = a + 2;
                    tris[ti++] = a + 1;
                    tris[ti++] = a + 1;
                    tris[ti++] = a + 2;
                    tris[ti++] = a + 3;
                }
            }

            _strokeMesh.Clear();
            _strokeMesh.SetVertices(_strokeVerts);
            _strokeMesh.SetUVs(0, uvs);
            _strokeMesh.SetColors(_strokeColors);
            _strokeMesh.SetTriangles(tris, 0);
        }

        void RebuildSparks(int count)
        {
            _sparkCount = count;
            _spawnCarry = 0f;
            _sparks = new Spark[count];
            _sparkVerts = new Vector3[count * 4];
            _sparkColors = new Color32[count * 4];
            var uvs = new Vector2[count * 4];
            var tris = new int[count * 6];

            for (int k = 0; k < count; k++)
            {
                int v = k * 4;
                uvs[v] = new Vector2(0f, 0f);
                uvs[v + 1] = new Vector2(1f, 0f);
                uvs[v + 2] = new Vector2(1f, 1f);
                uvs[v + 3] = new Vector2(0f, 1f);
                int t = k * 6;
                tris[t] = v;
                tris[t + 1] = v + 1;
                tris[t + 2] = v + 2;
                tris[t + 3] = v;
                tris[t + 4] = v + 2;
                tris[t + 5] = v + 3;
            }

            _sparkMesh.Clear();
            if (count > 0)
            {
                _sparkMesh.SetVertices(_sparkVerts);
                _sparkMesh.SetUVs(0, uvs);
                _sparkMesh.SetColors(_sparkColors);
                _sparkMesh.SetTriangles(tris, 0);
            }
            if (_sparkRenderer != null) _sparkRenderer.enabled = false;
        }

        void InitSeed(int seed)
        {
            _seed = seed;
            _seeded = true;
            uint h = Hash((uint)seed + 0x9e3779b9u);
            _phase1 = (h & 0xFFFF) / 65535f * TwoPi;
            h = Hash(h);
            _phase2 = (h & 0xFFFF) / 65535f * TwoPi;
            h = Hash(h);
            _phase3 = (h & 0xFFFF) / 65535f * TwoPi;
            _rng = Hash(h) | 1u;
        }

        // 毎フレーム new しないですむ、小さな乱数
        float NextFloat()
        {
            _rng ^= _rng << 13;
            _rng ^= _rng >> 17;
            _rng ^= _rng << 5;
            return (_rng & 0xFFFFFF) / 16777216f;
        }

        static uint Hash(uint x)
        {
            x ^= x >> 16;
            x *= 0x7feb352du;
            x ^= x >> 15;
            x *= 0x846ca68bu;
            x ^= x >> 16;
            return x;
        }

        // e0 → e1 で 0 → 1 になめらかに変わる（e0 > e1 なら逆向き）
        static float Smooth(float e0, float e1, float x)
        {
            if (Mathf.Abs(e1 - e0) < 1e-6f) return x >= e1 ? 1f : 0f;
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        // ---- 共有のテクスチャとマテリアル ----

        static void EnsureShared()
        {
            if (s_brushTexture == null) s_brushTexture = CreateBrushTexture();
            if (s_dotTexture == null) s_dotTexture = CreateDotTexture();

            if (s_brushMaterial == null)
            {
                s_brushMaterial = AimRenderUtil.CreateTransparentMaterial("EnsoBrush");
                if (s_brushMaterial != null)
                {
                    s_brushMaterial.mainTexture = s_brushTexture;
                    s_brushMaterial.hideFlags = HideFlags.DontSave;
                }
            }
            if (s_sparkMaterial == null)
            {
                s_sparkMaterial = AimRenderUtil.CreateTransparentMaterial("EnsoSpark");
                if (s_sparkMaterial != null)
                {
                    s_sparkMaterial.mainTexture = s_dotTexture;
                    s_sparkMaterial.hideFlags = HideFlags.DontSave;
                    // 火の粉は筆の線より手前に見せたい
                    s_sparkMaterial.renderQueue = 3001;
                }
            }
        }

        /*
            筆のテクスチャ（横 U = 線の長さの向き、縦 V = 線のはば）
            ・毛の筋（すじ）: 行ごとにこさを変えて、U の向きに筋が通るようにする
            ・かすれ: U が 1 に近い（筆の先のほう）ほど、すき間がふえる
            ・ふち: はばの両がわはぼかして、少しギザギザにする
            白で作って、色は頂点の色でつける（客ごとに色を変えても1枚ですむように）
        */
        static Texture2D CreateBrushTexture()
        {
            const int W = 256;
            const int H = 64;
            const int GapCells = 20;
            const int EdgeCells = 16;

            var rnd = new System.Random(20261215);

            var row = new float[H];
            for (int y = 0; y < H; y++) row[y] = 0.55f + 0.45f * (float)rnd.NextDouble();
            var rowSoft = new float[H];
            for (int y = 0; y < H; y++)
                rowSoft[y] = (row[Mathf.Max(y - 1, 0)] + 2f * row[y] + row[Mathf.Min(y + 1, H - 1)]) * 0.25f;

            var gap = new float[H * (GapCells + 1)];
            for (int i = 0; i < gap.Length; i++) gap[i] = (float)rnd.NextDouble();

            var edgeTop = new float[EdgeCells + 1];
            var edgeBottom = new float[EdgeCells + 1];
            for (int i = 0; i <= EdgeCells; i++)
            {
                edgeTop[i] = (float)rnd.NextDouble();
                edgeBottom[i] = (float)rnd.NextDouble();
            }

            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
            {
                float v = (y + 0.5f) / H;
                for (int x = 0; x < W; x++)
                {
                    float u = (x + 0.5f) / W;

                    // ふち（先にいくほどギザギザを大きく）
                    float rag = Mathf.Lerp(0.05f, 0.2f, u);
                    float bottom = rag * Lattice(edgeBottom, 0, EdgeCells, u);
                    float top = 1f - rag * Lattice(edgeTop, 0, EdgeCells, u);
                    float a = Smooth(bottom, bottom + 0.12f, v) * Smooth(top, top - 0.12f, v);

                    // 毛の筋（先にいくほど筋をはっきり）
                    a *= Mathf.Lerp(1f, rowSoft[y], 0.5f + 0.4f * u);

                    // かすれ（先のほうほど墨がたりなくなる）
                    float dry = 0.03f + 0.62f * Smooth(0.45f, 1f, u);
                    float n = Lattice(gap, y * (GapCells + 1), GapCells, u);
                    a *= Smooth(dry - 0.08f, dry + 0.06f, n);

                    // はじめと終わりのはしを少しぼかす
                    a *= Smooth(0f, 0.035f, u) * Smooth(1f, 0.95f, u);

                    byte ab = (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255f), 0, 255);
                    px[y * W + x] = new Color32(255, 255, 255, ab);
                }
            }

            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true)
            {
                name = "EnsoBrushTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                // 地面をななめから見るので、遠くでぼやけすぎないようにする
                anisoLevel = 4,
                hideFlags = HideFlags.DontSave,
            };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        // 火の粉用の、まん中が明るくてまわりがぼける丸
        static Texture2D CreateDotTexture()
        {
            const int N = 32;
            var px = new Color32[N * N];
            float c = (N - 1) * 0.5f;
            for (int y = 0; y < N; y++)
            {
                for (int x = 0; x < N; x++)
                {
                    float dx = (x - c) / c;
                    float dy = (y - c) / c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (0.6f + 0.4f * a) + 0.35f * Smooth(0.35f, 0f, d);
                    byte ab = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(a) * 255f), 0, 255);
                    px[y * N + x] = new Color32(255, 255, 255, ab);
                }
            }

            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false)
            {
                name = "EnsoSparkTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        // 粗い点のあいだをなめらかにつなぐ 1次元のノイズ（count+1 個の点を使う）
        static float Lattice(float[] values, int offset, int count, float u)
        {
            float f = Mathf.Clamp01(u) * count;
            int i = Mathf.Min((int)f, count - 1);
            float t = f - i;
            t = t * t * (3f - 2f * t);
            return Mathf.Lerp(values[offset + i], values[offset + i + 1], t);
        }
    }
}
