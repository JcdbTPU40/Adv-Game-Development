using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Toufuku.Scenery.EditorTools
{
    /*
        人型（Humanoid）のクリップを、本番の客のモデル（Generic）で再生できるクリップに焼きこむ道具
          ・淡路さんの Man_PRAY（祈る）・Man_SICK（具合が悪い）は Humanoid で作られていて、
            Generic の客（Man01・Woman02・MobC）の Animator ではそのままでは動かない
          ・同じ骨組みの Humanoid の Avatar を一時的に付けてクリップを1コマずつ再生し、
            骨ごとの回転（と腰の位置）を Generic のクリップに書き写す
          ・できたクリップは Avatar がなくても動くので、モデルの設定（Generic）は変えなくてよい
    */
    public static class CustomerHumanoidMotionBaker
    {
        const float FramesPerSecond = 30f;

        /*
            modelPrefab: Animator が付いた見た目のモデル（例: Customer_MobCModel）
            avatar     : modelPrefab と同じ骨組みの Humanoid の Avatar
            source     : 焼きこむ Humanoid のクリップ
            hipsPath   : Animator から見た腰のボーンのパス（腰だけは位置も書く）
            hipsYaw    : 腰を上から見て回す角度（度）。Avatar の前とモデルの前が逆のときに 180 を入れて、モデルの向きにもどす
            groundReference: 足の高さの基準にする、モデル自身のクリップ（歩きなど）。null なら Prefab の姿勢を基準にする
                             （Prefab の姿勢で足が地面の下にあるモデルがあるので、ふだん動いているクリップに合わせる方が確か）
        */
        public static AnimationClip Bake(GameObject modelPrefab, Avatar avatar, AnimationClip source, string hipsPath, string outPath, bool loop, float hipsYaw = 0f, AnimationClip groundReference = null)
        {
            Quaternion yaw = Quaternion.Euler(0f, hipsYaw, 0f);
            GameObject model = (GameObject)Object.Instantiate(modelPrefab);
            try
            {
                model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Animator animator = model.GetComponent<Animator>();
                if (animator == null) animator = model.GetComponentInChildren<Animator>();
                animator.runtimeAnimatorController = null;
                animator.avatar = avatar;
                animator.applyRootMotion = false;
                Transform root = animator.transform;
                Transform hips = root.Find(hipsPath);
                if (hips == null) throw new System.ArgumentException($"腰のボーンが見つかりません: {hipsPath}");

                var bones = new List<Transform>(hips.GetComponentsInChildren<Transform>(true));
                var paths = new List<string>();
                foreach (Transform b in bones) paths.Add(AnimationUtility.CalculateTransformPath(b, root));

                int frames = Mathf.Max(2, Mathf.RoundToInt(source.length * FramesPerSecond) + 1);
                var rx = new Keyframe[bones.Count][];
                var ry = new Keyframe[bones.Count][];
                var rz = new Keyframe[bones.Count][];
                var rw = new Keyframe[bones.Count][];
                for (int i = 0; i < bones.Count; i++)
                {
                    rx[i] = new Keyframe[frames]; ry[i] = new Keyframe[frames];
                    rz[i] = new Keyframe[frames]; rw[i] = new Keyframe[frames];
                }
                // 足のボーン（足首・つま先）。焼きこんだあとで、足がもとの姿勢と同じ高さの地面に立つように腰の高さを合わせる
                var feet = new List<Transform>();
                foreach (Transform b in bones)
                    if (b.name.EndsWith("Foot") || b.name.EndsWith("ToeBase")) feet.Add(b);
                float restFeetY = groundReference != null ? LowestFeetInClip(animator.gameObject, root, groundReference, feet) : LowestY(feet);
                float animFeetY = float.MaxValue;

                var px = new Keyframe[frames];
                var py = new Keyframe[frames];
                var pz = new Keyframe[frames];

                AnimationMode.StartAnimationMode();
                try
                {
                    for (int f = 0; f < frames; f++)
                    {
                        float t = source.length * f / (frames - 1);
                        AnimationMode.BeginSampling();
                        AnimationMode.SampleAnimationClip(animator.gameObject, source, t);
                        AnimationMode.EndSampling();
                        root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                        for (int i = 0; i < bones.Count; i++)
                        {
                            Quaternion q = bones[i] == hips ? yaw * bones[i].localRotation : bones[i].localRotation;
                            // となりのコマと符号をそろえて、補間で1回転しないようにする
                            if (f > 0 && Quaternion.Dot(q, new Quaternion(rx[i][f - 1].value, ry[i][f - 1].value, rz[i][f - 1].value, rw[i][f - 1].value)) < 0f)
                                q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                            rx[i][f] = new Keyframe(t, q.x); ry[i][f] = new Keyframe(t, q.y);
                            rz[i][f] = new Keyframe(t, q.z); rw[i][f] = new Keyframe(t, q.w);
                        }
                        Vector3 p = yaw * hips.localPosition;
                        px[f] = new Keyframe(t, p.x); py[f] = new Keyframe(t, p.y); pz[f] = new Keyframe(t, p.z);
                        animFeetY = Mathf.Min(animFeetY, LowestY(feet));
                    }
                }
                finally
                {
                    AnimationMode.StopAnimationMode();
                }

                /*
                    Avatar の骨組みとモデルの骨組みで腰の高さがちがうと、焼きこんだクリップで体がうまったりういたりする
                    クリップの中でいちばん低くなった足が、もとの姿勢の足と同じ高さになるように、腰の位置を全部のコマで同じだけずらす
                    （かがむ・しゃがむなどの上下の動きはそのまま残る）
                */
                if (feet.Count > 0 && animFeetY < float.MaxValue)
                {
                    Vector3 shift = hips.parent != null
                        ? hips.parent.InverseTransformVector(Vector3.up * (restFeetY - animFeetY))
                        : Vector3.up * (restFeetY - animFeetY);
                    for (int f = 0; f < frames; f++)
                    {
                        px[f].value += shift.x; py[f].value += shift.y; pz[f].value += shift.z;
                    }
                }

                AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(outPath);
                if (clip == null)
                {
                    clip = new AnimationClip();
                    AssetDatabase.CreateAsset(clip, outPath);
                }
                clip.ClearCurves();
                clip.frameRate = FramesPerSecond;
                for (int i = 0; i < bones.Count; i++)
                {
                    clip.SetCurve(paths[i], typeof(Transform), "m_LocalRotation.x", new AnimationCurve(rx[i]));
                    clip.SetCurve(paths[i], typeof(Transform), "m_LocalRotation.y", new AnimationCurve(ry[i]));
                    clip.SetCurve(paths[i], typeof(Transform), "m_LocalRotation.z", new AnimationCurve(rz[i]));
                    clip.SetCurve(paths[i], typeof(Transform), "m_LocalRotation.w", new AnimationCurve(rw[i]));
                }
                clip.SetCurve(hipsPath, typeof(Transform), "m_LocalPosition.x", new AnimationCurve(px));
                clip.SetCurve(hipsPath, typeof(Transform), "m_LocalPosition.y", new AnimationCurve(py));
                clip.SetCurve(hipsPath, typeof(Transform), "m_LocalPosition.z", new AnimationCurve(pz));
                clip.EnsureQuaternionContinuity();

                AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = loop;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                EditorUtility.SetDirty(clip);
                return clip;
            }
            finally
            {
                Object.DestroyImmediate(model);
            }
        }

        // モデル自身のクリップを再生して、いちばん低くなった足の高さ（Avatar を付ける前に呼ぶ）
        static float LowestFeetInClip(GameObject target, Transform root, AnimationClip clip, List<Transform> feet)
        {
            Animator animator = target.GetComponent<Animator>();
            Avatar avatar = animator.avatar;
            animator.avatar = null;
            float y = float.MaxValue;
            AnimationMode.StartAnimationMode();
            try
            {
                const int steps = 24;
                for (int i = 0; i < steps; i++)
                {
                    AnimationMode.BeginSampling();
                    AnimationMode.SampleAnimationClip(target, clip, clip.length * i / steps);
                    AnimationMode.EndSampling();
                    root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    y = Mathf.Min(y, LowestY(feet));
                }
            }
            finally
            {
                AnimationMode.StopAnimationMode();
                animator.avatar = avatar;
            }
            return y;
        }

        static float LowestY(List<Transform> bones)
        {
            float y = float.MaxValue;
            foreach (Transform b in bones) y = Mathf.Min(y, b.position.y);
            return y;
        }

        // FBX の中から、名前の合うクリップか Avatar を探す
        public static T LoadFromFbx<T>(string fbxPath, string name) where T : Object
        {
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
            {
                if (o is T typed && (name == null || o.name == name)) return typed;
            }
            throw new System.IO.FileNotFoundException($"{fbxPath} に {typeof(T).Name} {name} がありません");
        }
    }
}
