using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Toufuku.Scenery.EditorTools
{
    /*
        全部の客に「祈る（PRAY）」と「具合が悪い（SICK）」のモーションを付ける
          ・元のクリップは淡路さんの Man_Motion (5).fbx の Man_PRAY・Man_SICK（Humanoid）
          ・いつ出すか
              PRAY: 定位置で立っているあいだ（本番の客は定位置、淡路さんの客は拝む場所 PraySpot）
              SICK: 危険度 D が 50 以上（Danger が 0.5 以上）のあいだ。CustomerAnimatorBridge の焦りと同じ境め
          ・本番の客（Man01・Woman02・MobC）は Generic なので、CustomerHumanoidMotionBaker で焼きこんだクリップを使う
            Animator Controller は CustomerAnimationKit.BuildController が作ったものに、Stand を PRAY にして Sick を足す
          ・淡路さんの客（Awaji フォルダの Prefab Variant）は、歩く・待つ・PRAY・SICK の Controller をここで作って差しかえる
            Human3 は Avatar が骨組みに合っていないので、骨組みから Avatar を作りなおして焼きこむ
          ・何回実行しても同じ結果になる（CustomerModelBuilder で作りなおしたあとにも実行される）
    */
    public static class CustomerPraySickSetup
    {
        const string SourceFbx = "Assets/Members/Awaji/Animations/Man_Motion (5).fbx";
        const string CustomerRoot = "Assets/Members/Jungaya/Scenery/Customer";
        const string AwajiDir = CustomerRoot + "/Awaji";
        const float SickFrom = 0.5f;
        const float Human3HipsYaw = 180f;

        class Production
        {
            public string Id;
            public string AvatarFbx;
            public string AvatarName;
            public string Hips;
            // 本番の客の骨組みは -Z を向いているので、焼きこむときに腰を 180 度回して、モデルの歩きと同じ向きにする
            public float HipsYaw = 180f;
        }

        static readonly Production[] ProductionCustomers =
        {
            new Production { Id = "Man01", AvatarFbx = "Assets/Members/Awaji/3DObject/FBX/man.fbx", AvatarName = "manAvatar", Hips = "Face:Body_Group/Hips" },
            new Production { Id = "Woman02", AvatarFbx = "Assets/Members/Awaji/3DObject/FBX/Woman_Anim_02.fbx", AvatarName = "Woman_Anim_02Avatar", Hips = "Body_Group/Hips" },
            new Production { Id = "MobC", AvatarFbx = "Assets/Members/Awaji/3DObject/FBX/Mob_C_Characterise.fbx", AvatarName = "Mob_C_CharacteriseAvatar", Hips = "Hips" },
        };

        [MenuItem("Toufuku/Scenery/Add Pray & Sick to Customers")]
        public static void Run()
        {
            ApplyToProductionCustomers();
            ApplyToAwajiCustomers();
            AssetDatabase.SaveAssets();
            Debug.Log("[CustomerPraySick] 全部の客に PRAY と SICK を付けました");
        }

        public static void ApplyToProductionCustomers()
        {
            var pray = CustomerHumanoidMotionBaker.LoadFromFbx<AnimationClip>(SourceFbx, "Man_PRAY");
            var sick = CustomerHumanoidMotionBaker.LoadFromFbx<AnimationClip>(SourceFbx, "Man_SICK");
            foreach (Production p in ProductionCustomers)
            {
                string dir = $"{CustomerRoot}/{p.Id}";
                var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{dir}/Customer_{p.Id}Model.prefab");
                var avatar = CustomerHumanoidMotionBaker.LoadFromFbx<Avatar>(p.AvatarFbx, p.AvatarName);
                // 足の高さは、そのモデルの歩きのクリップに合わせる
                AnimationClip walkClip = (AnimationClip)Find(AssetDatabase.LoadAssetAtPath<AnimatorController>($"{dir}/Customer_{p.Id}.controller").layers[0].stateMachine, "Walk").motion;
                AnimationClip prayClip = CustomerHumanoidMotionBaker.Bake(model, avatar, pray, p.Hips, $"{dir}/Animations/{p.Id}_Pray.anim", true, p.HipsYaw, walkClip);
                AnimationClip sickClip = CustomerHumanoidMotionBaker.Bake(model, avatar, sick, p.Hips, $"{dir}/Animations/{p.Id}_Sick.anim", true, p.HipsYaw, walkClip);
                PatchProductionController(AssetDatabase.LoadAssetAtPath<AnimatorController>($"{dir}/Customer_{p.Id}.controller"), prayClip, sickClip);
            }
        }

        /*
            CustomerAnimationKit.BuildController の Controller を書きかえる
              Stand（もとは Danger で待機→そわそわのブレンド）→ PRAY
              Sick を足す: Stand・Walk から Danger ≥ 0.5 で入り、0.5 より下で Stand にもどる。歩きだしたら Walk
        */
        static void PatchProductionController(AnimatorController controller, AnimationClip pray, AnimationClip sick)
        {
            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState stand = Find(sm, "Stand");
            AnimatorState walk = Find(sm, "Walk");
            if (stand.motion is BlendTree oldTree) AssetDatabase.RemoveObjectFromAsset(oldTree);
            stand.motion = pray;

            AnimatorState sickState = Find(sm, "Sick", false) ?? sm.AddState("Sick");
            sickState.motion = sick;
            foreach (var t in sickState.transitions) sickState.RemoveTransition(t);
            RemoveTransitionsTo(stand, sickState);
            RemoveTransitionsTo(walk, sickState);

            Transition(stand, sickState, ("Danger", AnimatorConditionMode.Greater, SickFrom));
            Transition(walk, sickState, ("IsWalking", AnimatorConditionMode.IfNot, 0f), ("Danger", AnimatorConditionMode.Greater, SickFrom));
            Transition(sickState, stand, ("Danger", AnimatorConditionMode.Less, SickFrom));
            Transition(sickState, walk, ("IsWalking", AnimatorConditionMode.If, 0f));
            EditorUtility.SetDirty(controller);
        }

        public static void ApplyToAwajiCustomers()
        {
            var pray = CustomerHumanoidMotionBaker.LoadFromFbx<AnimationClip>(SourceFbx, "Man_PRAY");
            var sick = CustomerHumanoidMotionBaker.LoadFromFbx<AnimationClip>(SourceFbx, "Man_SICK");
            var manWalk = CustomerHumanoidMotionBaker.LoadFromFbx<AnimationClip>(SourceFbx, "Man_Walk");
            AnimationClip womanWalk = ClipFrom("Assets/Members/Awaji/Animations/Woman_2.controller", "Woman_Walk");
            AnimationClip womanIdle = ClipFrom("Assets/Members/Awaji/Animations/Woman_2.controller", "Woman_Idle");
            AnimationClip human3Walk = ClipFrom("Assets/Members/Awaji/Animations/Woman_1.controller", "Take 004");
            AnimationClip human3Idle = ClipFrom("Assets/Members/Awaji/Animations/Woman_1.controller", "Idling 1");

            // 男の客（man・man_B）は Humanoid がそのまま動く。待つあいだの専用のモーションがないので、女の客の待機を使う
            AnimatorController man = BuildRouteController($"{AwajiDir}/Customer_AwajiMan.controller", manWalk, womanIdle, pray, sick);
            AnimatorController womanA = BuildRouteController($"{AwajiDir}/Customer_AwajiWomanA.controller", womanWalk, womanIdle, pray, sick);

            // Human3 は Avatar が骨組みに合っていないので、骨組みから作った Avatar で Generic に焼きこむ
            EnsureFolder($"{AwajiDir}/Animations");
            var human3Prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Members/Awaji/Prefabs/Human3 1.prefab");
            // Human3 の骨組みは -Z を向いているので、Avatar は 180 度回して作り、焼きこむときに腰をもとの向きへもどす
            Avatar human3Avatar = BuildAvatarFromSkeleton(human3Prefab, 180f);
            // Human3 は Prefab の姿勢で足が地面の下にあるので、足の高さは自分の歩き（Take 004）に合わせる
            AnimationClip human3Pray = CustomerHumanoidMotionBaker.Bake(human3Prefab, human3Avatar, pray, "Hips", $"{AwajiDir}/Animations/Human3_Pray.anim", true, Human3HipsYaw, human3Walk);
            AnimationClip human3Sick = CustomerHumanoidMotionBaker.Bake(human3Prefab, human3Avatar, sick, "Hips", $"{AwajiDir}/Animations/Human3_Sick.anim", true, Human3HipsYaw, human3Walk);
            Object.DestroyImmediate(human3Avatar);
            AnimatorController human3 = BuildRouteController($"{AwajiDir}/Customer_AwajiHuman3.controller", human3Walk, human3Idle, human3Pray, human3Sick);

            SetController($"{AwajiDir}/Customer_AwajiMan.prefab", man);
            SetController($"{AwajiDir}/Customer_AwajiManB.prefab", man);
            SetController($"{AwajiDir}/Customer_AwajiWomanA.prefab", womanA);
            SetController($"{AwajiDir}/Customer_AwajiHuman3.prefab", human3);
        }

        /*
            巡回ルートの客の Controller
              パラメータ: IsWalking・Danger（RouteCustomerAnimSync が入れる）、Wait（PraySpot で待っているあいだ。MockCustomerAnimationController が入れる）
              Danger ≥ 0.5 → Sick（歩いていても立っていても）
              それ以外で歩いている → Walk、PraySpot で待っている → Pray、ほかで立ち止まっている → Idle
        */
        static AnimatorController BuildRouteController(string path, Motion walk, Motion idle, Motion pray, Motion sick)
        {
            // 消して作りなおすと GUID が変わって Prefab からの参照が切れるので、同じアセットの中身を作りなおす
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            }
            else
            {
                foreach (AnimatorControllerParameter p in controller.parameters) controller.RemoveParameter(p);
                AnimatorStateMachine old = controller.layers[0].stateMachine;
                foreach (ChildAnimatorState c in old.states) old.RemoveState(c.state);
                foreach (AnimatorStateTransition t in old.anyStateTransitions) old.RemoveAnyStateTransition(t);
            }
            controller.AddParameter("IsWalking", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Danger", AnimatorControllerParameterType.Float);
            controller.AddParameter("Wait", AnimatorControllerParameterType.Bool);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState walkState = sm.AddState("Walk", new Vector3(300f, 0f, 0f));
            walkState.motion = walk;
            AnimatorState idleState = sm.AddState("Idle", new Vector3(300f, 100f, 0f));
            idleState.motion = idle;
            AnimatorState prayState = sm.AddState("Pray", new Vector3(550f, 100f, 0f));
            prayState.motion = pray;
            AnimatorState sickState = sm.AddState("Sick", new Vector3(550f, 0f, 0f));
            sickState.motion = sick;
            sm.defaultState = walkState;

            var calm = ("Danger", AnimatorConditionMode.Less, SickFrom);
            var walking = ("IsWalking", AnimatorConditionMode.If, 0f);
            var standing = ("IsWalking", AnimatorConditionMode.IfNot, 0f);
            var atPraySpot = ("Wait", AnimatorConditionMode.If, 0f);
            var notAtPraySpot = ("Wait", AnimatorConditionMode.IfNot, 0f);

            foreach (AnimatorState s in new[] { walkState, idleState, prayState })
                Transition(s, sickState, ("Danger", AnimatorConditionMode.Greater, SickFrom));
            Transition(sickState, walkState, calm, walking);
            Transition(sickState, prayState, calm, standing, atPraySpot);
            Transition(sickState, idleState, calm, standing, notAtPraySpot);

            Transition(walkState, prayState, standing, atPraySpot);
            Transition(walkState, idleState, standing, notAtPraySpot);
            Transition(idleState, walkState, walking);
            Transition(idleState, prayState, atPraySpot);
            Transition(prayState, walkState, walking);
            Transition(prayState, idleState, standing, notAtPraySpot);

            // Man_PRAY は FBX の設定でループしないので、終わったら頭から祈りなおす
            var again = prayState.AddTransition(prayState);
            again.hasExitTime = true;
            again.exitTime = 1f;
            again.duration = 0.3f;

            EditorUtility.SetDirty(controller);
            return controller;
        }

        // Avatar の骨の対応（名前）はそのままで、骨組み（基準の姿勢）を Prefab の今の姿勢から作りなおす
        static Avatar BuildAvatarFromSkeleton(GameObject prefab, float rootYaw)
        {
            GameObject go = (GameObject)Object.Instantiate(prefab);
            try
            {
                Animator animator = go.GetComponent<Animator>();
                HumanDescription description = animator.avatar.humanDescription;
                var skeleton = new List<SkeletonBone>();
                foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                {
                    skeleton.Add(new SkeletonBone
                    {
                        name = t == go.transform ? go.name : t.name,
                        position = t.localPosition,
                        rotation = t == go.transform ? Quaternion.Euler(0f, rootYaw, 0f) * t.localRotation : t.localRotation,
                        scale = t.localScale,
                    });
                }
                description.skeleton = skeleton.ToArray();
                Avatar avatar = AvatarBuilder.BuildHumanAvatar(go, description);
                if (!avatar.isValid || !avatar.isHuman) throw new System.InvalidOperationException($"{prefab.name} の Avatar を作れませんでした");
                avatar.name = prefab.name + "_BakeAvatar";
                return avatar;
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        static void SetController(string prefabPath, RuntimeAnimatorController controller)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                root.GetComponentInChildren<Animator>().runtimeAnimatorController = controller;
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static AnimationClip ClipFrom(string controllerPath, string clipName)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            foreach (AnimationClip c in controller.animationClips)
                if (c.name == clipName) return c;
            throw new System.IO.FileNotFoundException($"{controllerPath} に {clipName} がありません");
        }

        static AnimatorState Find(AnimatorStateMachine sm, string name, bool required = true)
        {
            foreach (ChildAnimatorState c in sm.states)
                if (c.state.name == name) return c.state;
            if (required) throw new System.ArgumentException($"ステート {name} がありません");
            return null;
        }

        static void RemoveTransitionsTo(AnimatorState from, AnimatorState to)
        {
            foreach (AnimatorStateTransition t in from.transitions)
                if (t.destinationState == to) from.RemoveTransition(t);
        }

        static void Transition(AnimatorState from, AnimatorState to, params (string param, AnimatorConditionMode mode, float threshold)[] conditions)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = 0.25f;
            foreach (var c in conditions) t.AddCondition(c.mode, c.threshold, c.param);
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
