using System.Collections.Generic;
using UnityEngine;

namespace Toufuku.Scenery
{
    // 落雷のエフェクト用に複製したマテリアルを、エフェクトが消えるときにいっしょにこわす（WeatherLightning が付ける）
    public class WeatherVfxMaterials : MonoBehaviour
    {
        readonly List<Material> _materials = new List<Material>();

        public void Add(Material material) => _materials.Add(material);

        void OnDestroy()
        {
            foreach (Material m in _materials)
                if (m != null) Destroy(m);
            _materials.Clear();
        }
    }
}
