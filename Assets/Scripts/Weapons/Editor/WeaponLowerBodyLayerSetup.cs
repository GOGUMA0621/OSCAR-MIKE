using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace OskarMike.Weapons.EditorTools
{
    /// <summary>
    /// PlayerLocomotion.controller 에 "WeaponLower" 레이어를 만든다 (Base 바로 위, UpperBody 아래).
    /// UpperBody 의 무기 클립(M4A1_/Glock_ Idle/Walk/Run, Sit, Prone)을 골반(Body)+다리에 적용해서
    /// 무기를 든 동안 하체가 기본 Idle 대신 사격 자세를 취하게 한다.
    /// 상태·블렌드 트리·전이는 UpperBody 와 똑같이 복제하므로, UpperBody 를 바꾼 뒤 다시 실행하면 된다 (기존 레이어는 지우고 새로 만듦).
    /// 가중치는 런타임에 PlayerWeaponLowerBodyAnimator 가 조절한다 (점프/낙하/파쿠르/전력질주 중에는 0).
    /// 메뉴: Tools/OSCAR-MIKE/Setup Weapon Lower Body Layer
    /// </summary>
    public static class WeaponLowerBodyLayerSetup
    {
        private const string ControllerPath = "Assets/Animations/Player/PlayerLocomotion.controller";
        private const string MaskPath = "Assets/Animations/Player/WeaponLowerBodyMask.mask";
        private const string LayerName = "WeaponLower";
        private const string SourceLayerName = "UpperBody";

        [MenuItem("Tools/OSCAR-MIKE/Setup Weapon Lower Body Layer")]
        public static void SetupMenu()
        {
            Debug.Log(Setup());
        }

        public static string Setup()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null) return "[WeaponLower] 컨트롤러가 없습니다: " + ControllerPath;

            var layers = new List<AnimatorControllerLayer>(controller.layers);
            int sourceIndex = layers.FindIndex(l => l.name == SourceLayerName);
            if (sourceIndex < 0) return "[WeaponLower] '" + SourceLayerName + "' 레이어가 없습니다.";
            AnimatorControllerLayer source = layers[sourceIndex];

            // 기존 레이어 제거 (재실행 가능)
            int existing = layers.FindIndex(l => l.name == LayerName);
            if (existing >= 0)
            {
                controller.RemoveLayer(existing);
                layers = new List<AnimatorControllerLayer>(controller.layers);
                sourceIndex = layers.FindIndex(l => l.name == SourceLayerName);
                source = layers[sourceIndex];
            }

            AvatarMask mask = GetOrCreateMask();

            var sm = new AnimatorStateMachine
            {
                name = LayerName,
                hideFlags = HideFlags.HideInHierarchy,
            };
            AssetDatabase.AddObjectToAsset(sm, controller);

            // 상태 복제
            var map = new Dictionary<AnimatorState, AnimatorState>();
            foreach (ChildAnimatorState child in source.stateMachine.states)
            {
                AnimatorState src = child.state;
                AnimatorState dst = sm.AddState(src.name, child.position);
                dst.motion = src.motion; // 블렌드 트리는 UpperBody 와 공유 (같은 클립·임계값)
                dst.speed = src.speed;
                dst.speedParameter = src.speedParameter;
                dst.speedParameterActive = src.speedParameterActive;
                dst.mirror = src.mirror;
                dst.cycleOffset = src.cycleOffset;
                dst.writeDefaultValues = src.writeDefaultValues;
                dst.iKOnFeet = true; // 클립의 발 위치를 그대로 지켜 발이 바닥에 붙게 한다
                map[src] = dst;
            }
            if (source.stateMachine.defaultState != null && map.TryGetValue(source.stateMachine.defaultState, out var def))
                sm.defaultState = def;

            // 전이 복제 (AnyState + 상태 간)
            foreach (AnimatorStateTransition t in source.stateMachine.anyStateTransitions)
            {
                if (t.destinationState == null || !map.ContainsKey(t.destinationState)) continue;
                CopyTransition(t, sm.AddAnyStateTransition(map[t.destinationState]));
            }
            foreach (var kv in map)
            {
                foreach (AnimatorStateTransition t in kv.Key.transitions)
                {
                    if (t.isExit) { CopyTransition(t, kv.Value.AddExitTransition()); continue; }
                    if (t.destinationState == null || !map.ContainsKey(t.destinationState)) continue;
                    CopyTransition(t, kv.Value.AddTransition(map[t.destinationState]));
                }
            }

            var layer = new AnimatorControllerLayer
            {
                name = LayerName,
                avatarMask = mask,
                blendingMode = AnimatorLayerBlendingMode.Override,
                defaultWeight = 0f,
                iKPass = false,
                stateMachine = sm,
            };

            // Base 바로 위(인덱스 1)에 넣는다 → UpperBody/WeaponAim 이 팔·조준을 덮어쓴다.
            layers = new List<AnimatorControllerLayer>(controller.layers);
            layers.Insert(1, layer);
            controller.layers = layers.ToArray();

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return "[WeaponLower] 레이어 생성 완료: 상태 " + map.Count + "개, 레이어 순서 = " + string.Join(" → ", System.Array.ConvertAll(controller.layers, l => l.name));
        }

        private static AvatarMask GetOrCreateMask()
        {
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, MaskPath);
            }
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
            // 골반·척추(Body) + 다리 + 발 IK 목표.
            // Root 도 켠다: 휴머노이드에서 골반(바디) 높이·회전은 Root 항목에 들어 있다 (끄면 골반이 Base 자세 그대로).
            // Animator.applyRootMotion 이 꺼져 있으므로 캐릭터가 움직이지는 않는다 (이동은 CharacterController).
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Root, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFootIK, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFootIK, true);
            EditorUtility.SetDirty(mask);
            return mask;
        }

        private static void CopyTransition(AnimatorStateTransition src, AnimatorStateTransition dst)
        {
            dst.name = src.name;
            dst.hasExitTime = src.hasExitTime;
            dst.exitTime = src.exitTime;
            dst.hasFixedDuration = src.hasFixedDuration;
            dst.duration = src.duration;
            dst.offset = src.offset;
            dst.interruptionSource = src.interruptionSource;
            dst.orderedInterruption = src.orderedInterruption;
            dst.canTransitionToSelf = src.canTransitionToSelf;
            dst.mute = src.mute;
            dst.solo = src.solo;
            foreach (AnimatorCondition c in src.conditions)
                dst.AddCondition(c.mode, c.threshold, c.parameter);
        }
    }
}
