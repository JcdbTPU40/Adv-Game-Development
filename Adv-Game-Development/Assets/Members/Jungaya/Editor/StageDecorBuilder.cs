using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Toufuku.Menu;
using Toufuku.Scenery;

/*
    ステージごとの飾りセット（仮モデル）を作るエディタ用のクラス

    メニュー Toufuku/Scenery/ステージの飾り（仮モデル）を作りなおす
      ・Scenery/Prefabs/Stages/StageDecor_1-2 / 1-3 / 1-honden を Unity のプリミティブで作りなおす
      ・足りない色のマテリアル（Scenery/Materials/Env_Decor_〜）を作る
      ・StageCatalog の同じ id のステージに、作ったプレハブを入れる（1-1 は飾りなし）

    置き方は Scenery/README.md の「客を隠さない」と同じ
      背の高い物は |x| ≥ 9.5 か、鳥居より奥（z < 7）か、カメラより高い所（y > 5.3）だけ。コライダーは付けない
    色は、客の輪郭の5色とまぎれないように、朱・生成り・濃い藍・わら色・木の色だけを使う
    デザイン班のモデルができたら、プレハブの中身を差し替える（このメニューをもう一度使うと仮モデルにもどるので注意）
*/
public static class StageDecorBuilder
{
    const string MaterialDir = "Assets/Members/Jungaya/Scenery/Materials";
    const string PrefabDir = "Assets/Members/Jungaya/Scenery/Prefabs/Stages";
    const string CatalogPath = "Assets/Members/Jungaya/Resources/StageCatalog.asset";

    // 背の高い物を置いてよい |x| の下限（README）
    const float SideX = 9.5f;

    static Material _wood, _woodDark, _roof, _stone, _vermilion, _black, _cream, _indigo, _straw, _glowCream, _glowRed;

    [MenuItem("Toufuku/Scenery/ステージの飾り（仮モデル）を作りなおす")]
    public static void Build()
    {
        LoadMaterials();
        if (!AssetDatabase.IsValidFolder(PrefabDir))
            AssetDatabase.CreateFolder("Assets/Members/Jungaya/Scenery/Prefabs", "Stages");

        var prefabs = new Dictionary<string, GameObject>
        {
            { "1-2", Save(BuildNoon(), "StageDecor_1-2") },
            { "1-3", Save(BuildFestival(), "StageDecor_1-3") },
            { "1-honden", Save(BuildHonden(), "StageDecor_1-honden") },
        };

        AssignToCatalog(prefabs);
        AssetDatabase.SaveAssets();
        Debug.Log("[StageDecor] 飾りセット（仮モデル）を作りなおしました: " + string.Join(", ", prefabs.Keys));
    }

    // ---------- 1-2 昼の境内: のぼり旗・絵馬掛け・おみくじ掛け ----------

    static GameObject BuildNoon()
    {
        GameObject root = NewRoot("StageDecor_1-2");
        Transform t = root.transform;

        Material[] cloth = { _vermilion, _cream, _indigo };
        int n = 0;
        for (float z = 15f; z <= 35.01f; z += 4f)
        {
            Nobori(t, new Vector3(-11.9f, 0f, z), cloth[n % cloth.Length], false);
            Nobori(t, new Vector3(11.9f, 0f, z), cloth[(n + 1) % cloth.Length], true);
            n++;
        }

        EmaRack(t, new Vector3(11f, 0f, 23.7f), -45f, 11);
        EmaRack(t, new Vector3(11f, 0f, 34.3f), -45f, 12);
        EmaRack(t, new Vector3(-11f, 0f, 15.5f), 45f, 13);
        OmikujiRack(t, new Vector3(-11f, 0f, 33.8f), 45f, 21);
        OmikujiRack(t, new Vector3(11f, 0f, 16f), -45f, 22);
        return root;
    }

    // ---------- 1-3 夕暮れの縁日: 屋台・提灯の列 ----------

    static GameObject BuildFestival()
    {
        GameObject root = NewRoot("StageDecor_1-3");
        Transform t = root.transform;

        Material[][] cloths =
        {
            new[] { _vermilion, _cream },
            new[] { _indigo, _cream },
            new[] { _woodDark, _cream },
            new[] { _vermilion, _cream },
        };
        float[] zs = { 14f, 20f, 26f, 32f };
        for (int i = 0; i < zs.Length; i++)
        {
            // 屋台は玉垣のかわりに置く（玉垣は clearZones で消す）。正面を参道のほうへ向ける
            Yatai(t, new Vector3(-13.2f, 0f, zs[i]), 90f, cloths[i][0], cloths[i][1], 31 + i);
            Yatai(t, new Vector3(13.2f, 0f, zs[i]), -90f, cloths[(i + 1) % cloths.Length][0], cloths[(i + 1) % cloths.Length][1], 41 + i);
        }

        // 参道の上をわたる提灯の列。客への視線（カメラの高さ 5.3m より下）にかからない高さにする
        ChochinString(t, 8.5f, 12.5f, 7.4f, 1.0f, 11, _glowRed);
        ChochinString(t, 14f, 12.5f, 7.4f, 1.0f, 11, _glowCream);
        ChochinString(t, 19.5f, 12.5f, 7.6f, 1.0f, 11, _glowRed);

        root.GetComponent<StageDecorSet>().ClearZones = new[]
        {
            new Bounds(new Vector3(-14.2f, 5f, 23f), new Vector3(3.6f, 20f, 24f)),
            new Bounds(new Vector3(14.2f, 5f, 23f), new Vector3(3.6f, 20f, 24f)),
        };
        return root;
    }

    // ---------- 本殿の大祭: 本殿・しめ縄・紅白幕・高張提灯 ----------

    static GameObject BuildHonden()
    {
        GameObject root = NewRoot("StageDecor_1-honden");
        Transform t = root.transform;

        Honden(t, new Vector3(0f, 0f, -12f));

        // 鳥居のしめ縄（鳥居は z = 5。客は下をくぐる）
        Shimenawa(t, new Vector3(0f, 4.0f, 5.5f), 5.4f, 0.22f, 4);

        // 玉垣ぞいの紅白幕と、高張提灯
        for (int side = -1; side <= 1; side += 2)
        {
            Transform maku = Group(t, side < 0 ? "Kohaku_L" : "Kohaku_R");
            float x = side * 12.25f;
            int stripe = 0;
            for (float z = 9.5f; z < 37f; z += 1f)
            {
                Box(maku, "Stripe", new Vector3(x, 1.9f, z), new Vector3(0.04f, 1.2f, 1f), stripe % 2 == 0 ? _vermilion : _cream);
                stripe++;
            }
            Box(maku, "Rail", new Vector3(x, 2.53f, 23f), new Vector3(0.07f, 0.07f, 28.2f), _woodDark);
            for (float z = 9f; z <= 37.01f; z += 4f)
            {
                Cyl(maku, "Pole", new Vector3(x, 1.3f, z), 0.09f, 2.6f, _woodDark);
                if (z > 9f && z < 37f) TakahariChochin(t, new Vector3(side * 11.75f, 0f, z + 2f));
            }
        }

        ChochinString(t, 8.5f, 12.5f, 7.4f, 1.0f, 11, _glowRed);
        ChochinString(t, 14f, 12.5f, 7.4f, 1.0f, 11, _glowRed);

        // 本殿を建てる場所の杉を消す
        root.GetComponent<StageDecorSet>().ClearZones = new[]
        {
            new Bounds(new Vector3(0f, 5f, -11f), new Vector3(24f, 20f, 15f)),
        };
        return root;
    }

    // ---------- 部品 ----------

    // のぼり旗。flip で旗をさおの反対がわに出す
    static void Nobori(Transform parent, Vector3 pos, Material cloth, bool flip)
    {
        Transform g = Group(parent, "Nobori", pos);
        float dir = flip ? -1f : 1f;
        Cyl(g, "Pole", new Vector3(0f, 1.75f, 0f), 0.06f, 3.5f, _woodDark);
        Box(g, "Arm", new Vector3(dir * 0.34f, 3.35f, 0f), new Vector3(0.72f, 0.04f, 0.04f), _woodDark);
        Box(g, "Cloth", new Vector3(dir * 0.36f, 2.2f, 0f), new Vector3(0.6f, 2.2f, 0.02f), cloth);
        Box(g, "ClothBand", new Vector3(dir * 0.36f, 3.05f, 0.012f), new Vector3(0.6f, 0.3f, 0.02f), cloth == _cream ? _vermilion : _cream);
    }

    // 絵馬掛け。+Z が正面
    static void EmaRack(Transform parent, Vector3 pos, float rotY, int seed)
    {
        Transform g = Group(parent, "EmaRack", pos, rotY);
        var rng = new System.Random(seed);
        Box(g, "Post_L", new Vector3(-1.2f, 1f, 0f), new Vector3(0.14f, 2f, 0.14f), _wood);
        Box(g, "Post_R", new Vector3(1.2f, 1f, 0f), new Vector3(0.14f, 2f, 0.14f), _wood);
        Box(g, "Roof", new Vector3(0f, 2.1f, 0f), new Vector3(2.8f, 0.12f, 0.7f), _roof);
        Box(g, "Board", new Vector3(0f, 1.25f, 0f), new Vector3(2.3f, 1.2f, 0.06f), _woodDark);
        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < 8; col++)
            {
                Vector3 p = new Vector3(-0.98f + col * 0.28f, 1.62f - row * 0.36f, 0.05f + (float)rng.NextDouble() * 0.03f);
                GameObject ema = Box(g, "Ema", p, new Vector3(0.22f, 0.18f, 0.025f), _cream);
                ema.transform.localRotation = Quaternion.Euler(0f, 0f, (float)(rng.NextDouble() * 16.0 - 8.0));
            }
        }
    }

    // おみくじ掛け。+Z が正面
    static void OmikujiRack(Transform parent, Vector3 pos, float rotY, int seed)
    {
        Transform g = Group(parent, "OmikujiRack", pos, rotY);
        var rng = new System.Random(seed);
        Box(g, "Post_L", new Vector3(-1.25f, 0.85f, 0f), new Vector3(0.12f, 1.7f, 0.12f), _vermilion);
        Box(g, "Post_R", new Vector3(1.25f, 0.85f, 0f), new Vector3(0.12f, 1.7f, 0.12f), _vermilion);
        for (int row = 0; row < 4; row++)
        {
            float y = 0.55f + row * 0.32f;
            Box(g, "Rope", new Vector3(0f, y, 0f), new Vector3(2.5f, 0.03f, 0.03f), _straw);
            for (int col = 0; col < 14; col++)
            {
                if (rng.NextDouble() < 0.2) continue;
                Box(g, "Knot", new Vector3(-1.1f + col * 0.17f, y - 0.03f, 0f), new Vector3(0.1f, 0.09f, 0.06f), _cream);
            }
        }
    }

    // 屋台。+Z が正面（客がわ）
    static void Yatai(Transform parent, Vector3 pos, float rotY, Material clothA, Material clothB, int seed)
    {
        Transform g = Group(parent, "Yatai", pos, rotY);
        var rng = new System.Random(seed);

        Box(g, "Counter", new Vector3(0f, 0.5f, 0.7f), new Vector3(2.6f, 1f, 0.7f), _wood);
        Box(g, "CounterTop", new Vector3(0f, 1.03f, 0.7f), new Vector3(2.75f, 0.07f, 0.85f), _woodDark);
        Box(g, "Back", new Vector3(0f, 1.2f, -0.95f), new Vector3(2.6f, 2.4f, 0.06f), clothB);
        float[] px = { -1.28f, 1.28f };
        float[] pz = { -0.95f, 1.05f };
        foreach (float x in px)
            foreach (float z in pz)
                Box(g, "Post", new Vector3(x, 1.3f, z), new Vector3(0.1f, 2.6f, 0.1f), _woodDark);

        // しまの屋根（正面が低い）
        Transform roof = Group(g, "Roof", new Vector3(0f, 2.75f, 0.05f));
        roof.localRotation = Quaternion.Euler(12f, 0f, 0f);
        const int strips = 6;
        float w = 3f / strips;
        for (int i = 0; i < strips; i++)
            Box(roof, "Strip", new Vector3(-1.5f + w * (i + 0.5f), 0f, 0f), new Vector3(w, 0.06f, 2.7f), i % 2 == 0 ? clothA : clothB);

        // のれんと、軒の提灯
        Box(g, "Noren", new Vector3(0f, 2.15f, 1.12f), new Vector3(2.6f, 0.5f, 0.03f), clothA);
        Chochin(g, new Vector3(-1.05f, 1.75f, 1.2f), 0.3f, 0.42f, _glowRed);
        Chochin(g, new Vector3(1.05f, 1.75f, 1.2f), 0.3f, 0.42f, _glowRed);

        // 台の上の品物
        Material[] goods = { _cream, _vermilion, _straw };
        for (int i = 0; i < 6; i++)
        {
            float x = -1.05f + i * 0.42f;
            Material m = goods[rng.Next(goods.Length)];
            if (rng.NextDouble() < 0.5) Box(g, "Goods", new Vector3(x, 1.18f, 0.72f), new Vector3(0.26f, 0.22f, 0.3f), m);
            else Sphere(g, "Goods", new Vector3(x, 1.2f, 0.72f), 0.26f, m);
        }
    }

    // 提灯1つ（筒と、上下の黒いふた）
    static void Chochin(Transform parent, Vector3 pos, float diameter, float height, Material glow)
    {
        Transform g = Group(parent, "Chochin", pos);
        Cyl(g, "Body", Vector3.zero, diameter, height, glow);
        Cyl(g, "Top", new Vector3(0f, height * 0.5f + 0.025f, 0f), diameter * 0.6f, 0.05f, _black);
        Cyl(g, "Bottom", new Vector3(0f, -height * 0.5f - 0.025f, 0f), diameter * 0.6f, 0.05f, _black);
    }

    // 竹ざおの先に付けた高張提灯
    static void TakahariChochin(Transform parent, Vector3 pos)
    {
        Transform g = Group(parent, "TakahariChochin", pos);
        Cyl(g, "Pole", new Vector3(0f, 1.9f, 0f), 0.07f, 3.8f, _woodDark);
        Chochin(g, new Vector3(0f, 3.6f, 0f), 0.5f, 0.8f, _glowCream);
    }

    /*
        参道の上を左右にわたる提灯の列。両はしの柱（x = ±halfWidth）のあいだに、たるんだ縄と提灯をならべる
        いちばん低い所でも endHeight - sag。客への視線（カメラの高さ 5.3m より下）より上にあること
    */
    static void ChochinString(Transform parent, float z, float halfWidth, float endHeight, float sag, int count, Material glow)
    {
        Transform g = Group(parent, "ChochinString", new Vector3(0f, 0f, z));
        Cyl(g, "Pole_L", new Vector3(-halfWidth, endHeight * 0.5f, 0f), 0.14f, endHeight, _woodDark);
        Cyl(g, "Pole_R", new Vector3(halfWidth, endHeight * 0.5f, 0f), 0.14f, endHeight, _woodDark);

        int segments = count + 1;
        Vector3 prev = PointOnString(0f, halfWidth, endHeight, sag);
        for (int i = 1; i <= segments; i++)
        {
            float u = (float)i / segments;
            Vector3 next = PointOnString(u, halfWidth, endHeight, sag);
            Rope(g, prev, next, 0.035f, _black);
            if (i < segments) Chochin(g, next + new Vector3(0f, -0.3f, 0f), 0.36f, 0.46f, glow);
            prev = next;
        }
    }

    static Vector3 PointOnString(float u, float halfWidth, float endHeight, float sag)
    {
        float x = Mathf.Lerp(-halfWidth, halfWidth, u);
        float y = endHeight - sag * 4f * u * (1f - u);
        return new Vector3(x, y, 0f);
    }

    // しめ縄（x の向きにわたす）と紙垂
    static void Shimenawa(Transform parent, Vector3 center, float length, float thickness, int shideCount)
    {
        Transform g = Group(parent, "Shimenawa", center);
        GameObject rope = Cyl(g, "Rope", Vector3.zero, thickness, length, _straw);
        rope.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        for (int i = 0; i < shideCount; i++)
        {
            float x = Mathf.Lerp(-length * 0.5f, length * 0.5f, (i + 0.5f) / shideCount);
            Box(g, "Shide", new Vector3(x, -thickness * 0.5f - 0.28f, 0.02f), new Vector3(0.22f, 0.5f, 0.02f), _cream);
            if (i < shideCount - 1)
            {
                float tx = Mathf.Lerp(-length * 0.5f, length * 0.5f, (i + 1f) / shideCount);
                Cyl(g, "Tassel", new Vector3(tx, -thickness * 0.5f - 0.22f, 0f), thickness * 0.5f, 0.44f, _straw);
            }
        }
    }

    // 本殿。pos は建物の中心の足もと。正面は +Z（鳥居・カメラのほう）
    static void Honden(Transform parent, Vector3 pos)
    {
        Transform g = Group(parent, "Honden", pos);

        // 基壇と階段
        Box(g, "Base", new Vector3(0f, 0.5f, 0f), new Vector3(19f, 1f, 10f), _stone);
        Box(g, "Step_1", new Vector3(0f, 0.17f, 6.1f), new Vector3(7f, 0.34f, 2.2f), _stone);
        Box(g, "Step_2", new Vector3(0f, 0.5f, 5.6f), new Vector3(7f, 0.34f, 1.2f), _stone);

        // 身舎（しらかべ）と、朱の柱・長押
        Box(g, "Body", new Vector3(0f, 3.1f, -0.8f), new Vector3(14f, 4.2f, 6.4f), _cream);
        Box(g, "Door", new Vector3(0f, 2.6f, 2.45f), new Vector3(3.2f, 3.2f, 0.1f), _woodDark);
        Box(g, "DoorFrame", new Vector3(0f, 4.3f, 2.47f), new Vector3(3.8f, 0.25f, 0.12f), _vermilion);
        float[] pillars = { -7.2f, -4.3f, -1.9f, 1.9f, 4.3f, 7.2f };
        foreach (float x in pillars)
            Cyl(g, "Pillar", new Vector3(x, 3.1f, 3.4f), 0.5f, 4.2f, _vermilion);
        Box(g, "Beam", new Vector3(0f, 5.05f, 3.4f), new Vector3(15.6f, 0.5f, 0.55f), _vermilion);
        Box(g, "BeamLow", new Vector3(0f, 1.25f, 3.4f), new Vector3(15f, 0.2f, 0.3f), _vermilion);
        Box(g, "FloorEdge", new Vector3(0f, 1.05f, 0f), new Vector3(17f, 0.12f, 8.6f), _wood);

        // 屋根（棟は x の向き。正面と後ろへ流れる）
        const float ridgeY = 9.1f;
        const float slope = 28f;
        const float slab = 7.6f;
        float dz = Mathf.Cos(slope * Mathf.Deg2Rad) * slab * 0.5f;
        float dy = Mathf.Sin(slope * Mathf.Deg2Rad) * slab * 0.5f;
        GameObject front = Box(g, "Roof_Front", new Vector3(0f, ridgeY - dy, dz), new Vector3(19.6f, 0.45f, slab), _roof);
        front.transform.localRotation = Quaternion.Euler(slope, 0f, 0f);
        GameObject back = Box(g, "Roof_Back", new Vector3(0f, ridgeY - dy, -dz), new Vector3(19.6f, 0.45f, slab), _roof);
        back.transform.localRotation = Quaternion.Euler(-slope, 0f, 0f);
        Box(g, "Ridge", new Vector3(0f, ridgeY + 0.15f, 0f), new Vector3(20f, 0.5f, 0.9f), _roof);
        // 妻（屋根の下の三角）は、身舎の上の箱でふさぐ
        Box(g, "Gable", new Vector3(0f, 6.5f, -0.4f), new Vector3(14f, 2.6f, 4.2f), _cream);

        // 鰹木と千木
        for (int i = 0; i < 5; i++)
        {
            GameObject k = Cyl(g, "Katsuogi", new Vector3(-6f + i * 3f, ridgeY + 0.62f, 0f), 0.38f, 1.5f, _woodDark);
            k.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }
        for (int side = -1; side <= 1; side += 2)
        {
            GameObject a = Box(g, "Chigi", new Vector3(side * 9.6f, ridgeY + 1.0f, 0f), new Vector3(0.22f, 3.2f, 0.26f), _woodDark);
            a.transform.localRotation = Quaternion.Euler(35f, 0f, 0f);
            GameObject b = Box(g, "Chigi", new Vector3(side * 9.6f, ridgeY + 1.0f, 0f), new Vector3(0.22f, 3.2f, 0.26f), _woodDark);
            b.transform.localRotation = Quaternion.Euler(-35f, 0f, 0f);
        }

        // 正面のしめ縄と、大きい提灯
        Shimenawa(g, new Vector3(0f, 4.45f, 3.75f), 9f, 0.4f, 5);
        Chochin(g, new Vector3(-5.6f, 3.4f, 3.95f), 0.95f, 1.4f, _glowRed);
        Chochin(g, new Vector3(5.6f, 3.4f, 3.95f), 0.95f, 1.4f, _glowRed);
    }

    // ---------- 形を作る小さな道具 ----------

    static GameObject NewRoot(string name)
    {
        var root = new GameObject(name);
        root.AddComponent<StageDecorSet>();
        return root;
    }

    static Transform Group(Transform parent, string name, Vector3 localPosition = default, float rotY = 0f)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
        return go.transform;
    }

    static GameObject Primitive(PrimitiveType type, Transform parent, string name, Vector3 localPosition, Vector3 scale, Material material)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        // コライダーは付けない（地面の当たり判定は GameScene の Plane。README）
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = material;
        return go;
    }

    static GameObject Box(Transform parent, string name, Vector3 localPosition, Vector3 size, Material material)
    {
        return Primitive(PrimitiveType.Cube, parent, name, localPosition, size, material);
    }

    // たての円柱（Unity の Cylinder は高さ 2 なので、高さの半分をスケールに入れる）
    static GameObject Cyl(Transform parent, string name, Vector3 localPosition, float diameter, float height, Material material)
    {
        return Primitive(PrimitiveType.Cylinder, parent, name, localPosition, new Vector3(diameter, height * 0.5f, diameter), material);
    }

    static GameObject Sphere(Transform parent, string name, Vector3 localPosition, float diameter, Material material)
    {
        return Primitive(PrimitiveType.Sphere, parent, name, localPosition, Vector3.one * diameter, material);
    }

    // 2点をむすぶ細い棒
    static void Rope(Transform parent, Vector3 from, Vector3 to, float thickness, Material material)
    {
        Vector3 dir = to - from;
        GameObject go = Box(parent, "Rope", (from + to) * 0.5f, new Vector3(thickness, thickness, dir.magnitude), material);
        go.transform.localRotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
    }

    static GameObject Save(GameObject root, string name)
    {
        CheckPlacement(root);
        string path = $"{PrefabDir}/{name}.prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    /*
        「客を隠さない」の確認。客のいる範囲（|x| < 9.5 かつ z > 7）の上にかかる物は、
        下のはしがカメラの高さ（5.3m）より上になければいけない。やぶっていたら警告を出す
    */
    static void CheckPlacement(GameObject root)
    {
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
        {
            Bounds b = r.bounds;
            bool overPlayArea = b.min.x < SideX && b.max.x > -SideX && b.max.z > 7f;
            if (overPlayArea && b.max.y > 0.15f && b.min.y < 5.3f)
                Debug.LogWarning($"[StageDecor] {root.name}/{r.transform.parent.name}/{r.name} が客のいる範囲にかかっています（{b.min} 〜 {b.max}）", r);
        }
    }

    static void AssignToCatalog(Dictionary<string, GameObject> prefabs)
    {
        StageCatalog catalog = AssetDatabase.LoadAssetAtPath<StageCatalog>(CatalogPath);
        if (catalog == null)
        {
            Debug.LogWarning($"[StageDecor] {CatalogPath} がないので、ステージには入れていません");
            return;
        }

        var so = new SerializedObject(catalog);
        SerializedProperty stages = so.FindProperty("stages");
        for (int i = 0; i < stages.arraySize; i++)
        {
            SerializedProperty stage = stages.GetArrayElementAtIndex(i);
            string id = stage.FindPropertyRelative("info").FindPropertyRelative("id").stringValue;
            if (prefabs.TryGetValue(id, out GameObject prefab))
                stage.FindPropertyRelative("decorPrefab").objectReferenceValue = prefab;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(catalog);
    }

    // ---------- マテリアル ----------

    static void LoadMaterials()
    {
        _wood = Load("Env_ShrineWood");
        _woodDark = Load("Env_Wood");
        _roof = Load("Env_ShrineRoof");
        _stone = Load("Env_ShrineStone");
        _vermilion = Load("Env_ToriiVermilion");
        _black = Load("Env_ToriiBlack");
        _glowCream = Load("Env_LanternGlow");

        // トゥーンの色ちがいは、鳥居の朱を写して色だけ変える
        _cream = ToonVariant("Env_Decor_Cream", new Color32(0xF2, 0xE8, 0xD0, 0xFF));
        _indigo = ToonVariant("Env_Decor_Indigo", new Color32(0x27, 0x30, 0x4A, 0xFF));
        _straw = ToonVariant("Env_Decor_Straw", new Color32(0xC9, 0xA8, 0x6A, 0xFF));
        _glowRed = GlowVariant("Env_Decor_ChochinRed", new Color32(0xE0, 0x45, 0x2B, 0xFF), new Color(0.55f, 0.13f, 0.05f));
    }

    static Material Load(string name)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialDir}/{name}.mat");
        if (m == null) Debug.LogError($"[StageDecor] マテリアル {name} がありません");
        return m;
    }

    static Material ToonVariant(string name, Color color)
    {
        Material m = CopyOf("Env_ToriiVermilion", name);
        Set(m, "_BaseColor", color);
        Set(m, "_Color", color);
        Set(m, "_1st_ShadeColor", Shade(color, 0.66f));
        Set(m, "_2nd_ShadeColor", Shade(color, 0.44f));
        Set(m, "_Outline_Color", Shade(color, 0.2f));
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material GlowVariant(string name, Color color, Color emission)
    {
        Material m = CopyOf("Env_LanternGlow", name);
        Set(m, "_BaseColor", color);
        Set(m, "_Color", color);
        Set(m, "_EmissionColor", emission);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material CopyOf(string source, string name)
    {
        string path = $"{MaterialDir}/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        AssetDatabase.CopyAsset($"{MaterialDir}/{source}.mat", path);
        return AssetDatabase.LoadAssetAtPath<Material>(path);
    }

    static void Set(Material m, string property, Color color)
    {
        if (m.HasProperty(property)) m.SetColor(property, color);
    }

    static Color Shade(Color c, float k) => new Color(c.r * k, c.g * k * 0.95f, c.b * k * 1.02f, 1f);
}
