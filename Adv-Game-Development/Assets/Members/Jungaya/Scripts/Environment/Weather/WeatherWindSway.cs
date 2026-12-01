using System;
using System.Collections.Generic;
using UnityEngine;

namespace Toufuku.Scenery
{
    /*
        風のとき、木々・低木・草を同じ向きへゆらす（企画書 v8 9章「紙垂・木々・吹き流しが同方向へ揺れる」）
          ・名前の先頭が rules の namePrefix と合う物を searchRoot の下から集めて、足もと（ピボット）を軸に風下へ傾ける
            README「ピボットは足もとの中心」の決まりどおりのプレハブなら、そのまま根元からゆれる
          ・紙垂（Shide）・吹き流し（Fukinagashi）は、その名前で置けばいっしょにゆれる（今の仮モデルにはまだない）
          ・客・弾・照準は動かさない（9章「弾道は曲げない」）。動かすのは飾りだけ
          ・風がないあいだは何もしない（集めるのも最初に風が吹いたとき）
    */
    public class WeatherWindSway : MonoBehaviour
    {
        [Serializable]
        public class Rule
        {
            [Tooltip("この文字で始まる名前の物をゆらす。")]
            public string namePrefix;
            [Tooltip("風下へ傾いたままになる角度（度）。")]
            public float leanDegrees;
            [Tooltip("そこから前後にゆれる角度（度）。")]
            public float swayDegrees;
            [Tooltip("1秒に何回ゆれるか。")]
            public float swaysPerSecond;
        }

        [SerializeField] WeatherController weather;
        [Tooltip("ゆらす物をさがす親。空なら DayCycleController のいちばん上の親（ShrineEnvironment）。")]
        [SerializeField] Transform searchRoot;
        [SerializeField] List<Rule> rules = new List<Rule>
        {
            new Rule { namePrefix = "CedarTree", leanDegrees = 2.2f, swayDegrees = 1.8f, swaysPerSecond = 0.35f },
            new Rule { namePrefix = "Shrub", leanDegrees = 5f, swayDegrees = 4.5f, swaysPerSecond = 0.8f },
            new Rule { namePrefix = "GrassTuft", leanDegrees = 12f, swayDegrees = 9f, swaysPerSecond = 1.3f },
            new Rule { namePrefix = "Shide", leanDegrees = 22f, swayDegrees = 14f, swaysPerSecond = 1.6f },
            new Rule { namePrefix = "Fukinagashi", leanDegrees = 35f, swayDegrees = 10f, swaysPerSecond = 1.2f },
        };

        struct Target
        {
            public Transform transform;
            public Quaternion baseRotation;
            public Rule rule;
            public float phase;
        }

        readonly List<Target> _targets = new List<Target>();
        bool _collected;
        bool _swaying;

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

            float strength = weather.Wind;
            if (strength <= 0f)
            {
                Restore();
                return;
            }

            if (!_collected) Collect();
            _swaying = true;

            Vector3 dir = weather.WindDirection;
            Vector3 axis = Vector3.Cross(Vector3.up, dir);
            float time = Time.time;

            for (int i = 0; i < _targets.Count; i++)
            {
                Target t = _targets[i];
                if (t.transform == null) continue;
                float angle = SwayAngle(strength, t.rule.leanDegrees, t.rule.swayDegrees, t.rule.swaysPerSecond, time, t.phase);
                t.transform.rotation = Quaternion.AngleAxis(angle, axis) * t.baseRotation;
            }
        }

        // 傾きの角度（度）。風の強さ 0 なら 0。風下へ lean だけ傾いて、そのまわりを sway の幅でゆれる
        public static float SwayAngle(float strength, float leanDegrees, float swayDegrees, float swaysPerSecond, float time, float phase)
        {
            return strength * (leanDegrees + swayDegrees * Mathf.Sin(time * swaysPerSecond * Mathf.PI * 2f + phase));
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

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                Rule rule = FindRule(t.name);
                if (rule == null) continue;
                Vector3 p = t.position;
                _targets.Add(new Target
                {
                    transform = t,
                    baseRotation = t.rotation,
                    rule = rule,
                    // 場所で位相をずらして、風が境内を渡っていくように見せる
                    phase = p.x * 0.35f + p.z * 0.21f,
                });
            }
        }

        Rule FindRule(string objectName)
        {
            foreach (Rule rule in rules)
            {
                if (rule == null || string.IsNullOrEmpty(rule.namePrefix)) continue;
                if (objectName.StartsWith(rule.namePrefix, StringComparison.Ordinal)) return rule;
            }
            return null;
        }

        // 風がやんだら、もとの向きにもどす
        void Restore()
        {
            if (!_swaying) return;
            _swaying = false;
            foreach (Target t in _targets)
                if (t.transform != null) t.transform.rotation = t.baseRotation;
        }
    }
}
