using UnityEngine;
using UnityEngine.Rendering;

namespace OskarMike.Weapons
{
    /// <summary>
    /// 런타임에 만든 무기 모델 사본(1인칭·3인칭·등·미리보기)에 붙어 부착물 모델을 장착점에 달고,
    /// 부착물이 바꾼 조준선·총구·왼손 위치를 알려 준다. 로컬 전용 (네트워크 무관).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AssembledWeapon : MonoBehaviour
    {
        private WeaponDefinition definition;
        private WeaponMountPoint[] mounts;
        private readonly GameObject[] parts = new GameObject[WeaponBuild.SlotCapacity];
        private readonly WeaponAttachmentDefinition[] partDefs = new WeaponAttachmentDefinition[WeaponBuild.SlotCapacity];
        private bool hasBuild;
        private WeaponBuild applied;
        private ShadowCastingMode shadows = ShadowCastingMode.On;

        public WeaponBuild AppliedBuild => applied;

        /// <summary>모델 사본에 조립기를 붙인다 (이미 있으면 그것을 반환).</summary>
        public static AssembledWeapon Attach(GameObject model, WeaponDefinition definition, ShadowCastingMode shadows)
        {
            if (model == null) return null;
            var assembled = model.GetComponent<AssembledWeapon>();
            if (assembled == null) assembled = model.AddComponent<AssembledWeapon>();
            assembled.definition = definition;
            assembled.shadows = shadows;
            assembled.mounts = model.GetComponentsInChildren<WeaponMountPoint>(true);
            return assembled;
        }

        /// <summary>빌드대로 부착물을 단다. 바뀐 슬롯만 다시 만든다.</summary>
        public void Apply(WeaponBuild build, WeaponAttachmentCatalog catalog)
        {
            if (definition == null || !definition.HasAttachmentSlots || catalog == null) return;
            if (hasBuild && applied.Equals(build)) return;
            hasBuild = true;
            applied = build;

            for (int i = 0; i < WeaponBuild.SlotCapacity; i++)
            {
                var slot = (WeaponAttachmentSlot)i;
                var config = definition.FindSlot(slot);
                var wanted = config != null ? catalog.GetAttachment(build[slot]) : null;
                if (wanted != null && !wanted.FitsSlot(config)) wanted = null;
                if (wanted == partDefs[i] && (wanted == null || parts[i] != null)) continue;

                if (parts[i] != null) Destroy(parts[i]);
                parts[i] = null;
                partDefs[i] = wanted;
                if (wanted == null || wanted.Prefab == null) continue;

                Transform mount = FindMount(config);
                if (mount == null) continue;
                var go = Instantiate(wanted.Prefab, mount, false);
                go.name = wanted.DisplayName;
                go.transform.localPosition = wanted.MountOffset;
                go.transform.localRotation = Quaternion.identity;
                foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = shadows;
                SetLayer(go, gameObject.layer);
                parts[i] = go;
            }
        }

        /// <summary>슬롯 설정의 장착점 Transform (없으면 null).</summary>
        public Transform FindMount(WeaponAttachmentSlotConfig config)
        {
            if (config == null) return null;
            if (mounts == null) return transform;
            if (!string.IsNullOrEmpty(config.mountName))
                foreach (var m in mounts) if (m != null && m.name == config.mountName) return m.transform;
            foreach (var m in mounts) if (m != null && m.slot == config.slot) return m.transform;
            return null;
        }

        /// <summary>장착된 부착물 인스턴스 (없으면 null).</summary>
        public GameObject GetPart(WeaponAttachmentSlot slot) => parts[(int)slot];

        // ── 기능 지점 (모두 이 모델 루트 로컬 좌표) ─────────────

        /// <summary>조준선: 조준경(둘 다 있을 때) → 가늠자/가늠쇠 부착물 → 무기 정의 값 순.</summary>
        public void ResolveSightLine(out Vector3 rear, out Vector3 front)
        {
            rear = definition != null ? definition.SightRear : Vector3.zero;
            front = definition != null ? definition.SightFront : Vector3.forward;

            var optic = parts[(int)WeaponAttachmentSlot.Optic];
            if (optic != null && TryMarker(optic, WeaponPointKind.SightRear, out Vector3 r, out _) &&
                TryMarker(optic, WeaponPointKind.SightFront, out Vector3 f, out _))
            {
                rear = r;
                front = f;
                return;
            }
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == null || i == (int)WeaponAttachmentSlot.Optic) continue;
                if (TryMarker(parts[i], WeaponPointKind.SightRear, out Vector3 pr, out _)) rear = pr;
                if (TryMarker(parts[i], WeaponPointKind.SightFront, out Vector3 pf, out _)) front = pf;
            }
        }

        /// <summary>부착물 총구 마커 (없으면 false → 정의 값 사용).</summary>
        public bool TryGetMuzzle(out Vector3 local)
        {
            local = default;
            for (int i = 0; i < parts.Length; i++)
                if (parts[i] != null && TryMarker(parts[i], WeaponPointKind.Muzzle, out local, out _)) return true;
            return false;
        }

        /// <summary>부착물 앞손 마커 (없으면 false → 정의 값 사용).</summary>
        public bool TryGetSupportGrip(out Vector3 local, out Quaternion rotation)
        {
            local = default;
            rotation = Quaternion.identity;
            for (int i = 0; i < parts.Length; i++)
                if (parts[i] != null && TryMarker(parts[i], WeaponPointKind.SupportGrip, out local, out rotation)) return true;
            return false;
        }

        /// <summary>배율 렌즈 마커 (조준경 슬롯 우선).</summary>
        public WeaponPointMarker FindLens()
        {
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == null) continue;
                foreach (var m in parts[i].GetComponentsInChildren<WeaponPointMarker>(true))
                    if (m.kind == WeaponPointKind.ScopeLens) return m;
            }
            return null;
        }

        private bool TryMarker(GameObject part, WeaponPointKind kind, out Vector3 local, out Quaternion rotation)
        {
            foreach (var m in part.GetComponentsInChildren<WeaponPointMarker>(true))
            {
                if (m.kind != kind) continue;
                local = transform.InverseTransformPoint(m.transform.position);
                rotation = Quaternion.Inverse(transform.rotation) * m.transform.rotation;
                return true;
            }
            local = default;
            rotation = Quaternion.identity;
            return false;
        }

        private static void SetLayer(GameObject go, int layer)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }
    }
}
