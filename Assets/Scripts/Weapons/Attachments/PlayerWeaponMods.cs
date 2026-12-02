using System;
using OskarMike.Network.Player;
using Unity.Netcode;
using UnityEngine;

namespace OskarMike.Weapons
{
    /// <summary>
    /// 플레이어 무기 구성(모딩) 상태. Player.prefab 에서 <see cref="PlayerWeaponLoadout"/> 옆에 둔다.
    ///
    /// [서버] 스폰 시 무기 정의의 기본 부착물로 빌드를 채운다. 오너 요청(정비대 근처에서만)을 검증해 빌드를 바꾸고
    ///        탄창 용량이 달라지면 <see cref="PlayerWeaponLoadout.ServerOnBuildChanged"/> 로 탄약을 맞춘다.
    /// [모든 피어] 빌드 NetworkVariable 로 3인칭 모델·스탯을 같게 계산한다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerWeaponLoadout))]
    public sealed class PlayerWeaponMods : NetworkBehaviour
    {
        [SerializeField] private WeaponAttachmentCatalog catalog;
        [Tooltip("서버가 허용하는 정비대까지 거리 (m)")]
        [Min(0.5f)] [SerializeField] private float benchRange = 4f;

        private readonly NetworkVariable<WeaponBuild> primaryBuild = new NetworkVariable<WeaponBuild>(
            WeaponBuild.CreateEmpty(WeaponBuild.NoWeapon), NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<WeaponBuild> secondaryBuild = new NetworkVariable<WeaponBuild>(
            WeaponBuild.CreateEmpty(WeaponBuild.NoWeapon), NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private PlayerWeaponLoadout loadout;
        private PlayerHealth health;
        private WeaponDefinition primaryFallback, secondaryFallback;
        private readonly WeaponEffectiveStats[] stats = new WeaponEffectiveStats[2];

        /// <summary>빌드가 바뀜 (모든 피어). 인자 = 무장 슬롯.</summary>
        public event Action<WeaponSlot> BuildChanged;

        public WeaponAttachmentCatalog Catalog => catalog;
        public float BenchRange => benchRange;

        private void Awake()
        {
            loadout = GetComponent<PlayerWeaponLoadout>();
            health = GetComponent<PlayerHealth>();
        }

        public override void OnNetworkSpawn()
        {
            primaryBuild.OnValueChanged += OnPrimaryChanged;
            secondaryBuild.OnValueChanged += OnSecondaryChanged;
        }

        public override void OnNetworkDespawn()
        {
            primaryBuild.OnValueChanged -= OnPrimaryChanged;
            secondaryBuild.OnValueChanged -= OnSecondaryChanged;
        }

        private void OnPrimaryChanged(WeaponBuild previous, WeaponBuild current) => Changed(WeaponSlot.Primary);
        private void OnSecondaryChanged(WeaponBuild previous, WeaponBuild current) => Changed(WeaponSlot.Secondary);

        private void Changed(WeaponSlot slot)
        {
            stats[(int)slot] = null;
            BuildChanged?.Invoke(slot);
        }

        /// <summary>로드아웃이 기본 지급 무장을 알려 준다 (Awake 이후, 스폰 전에도 호출 가능).</summary>
        public void SetFallbacks(WeaponDefinition primary, WeaponDefinition secondary)
        {
            primaryFallback = primary;
            secondaryFallback = secondary;
        }

        /// <summary>서버: 스폰 시 기본 빌드 (로드아웃이 탄약을 채우기 전에 호출).</summary>
        public void ServerInitialize()
        {
            if (!IsServer) return;
            primaryBuild.Value = DefaultBuild(primaryFallback);
            secondaryBuild.Value = DefaultBuild(secondaryFallback);
            stats[0] = stats[1] = null;
        }

        private WeaponBuild DefaultBuild(WeaponDefinition weapon) =>
            catalog != null ? catalog.DefaultBuild(weapon) : WeaponBuild.CreateEmpty(WeaponBuild.NoWeapon);

        public WeaponBuild GetBuild(WeaponSlot slot) => slot == WeaponSlot.Primary ? primaryBuild.Value : secondaryBuild.Value;

        /// <summary>슬롯의 실제 무기 정의 (주무장은 빌드의 무기 선택이 우선).</summary>
        public WeaponDefinition ResolveDefinition(WeaponSlot slot)
        {
            if (slot == WeaponSlot.Primary)
            {
                byte index = primaryBuild.Value.WeaponIndex;
                var chosen = catalog != null && index != WeaponBuild.NoWeapon ? catalog.GetWeapon(index) : null;
                return chosen != null ? chosen : primaryFallback;
            }
            return secondaryFallback;
        }

        public WeaponEffectiveStats GetStats(WeaponSlot slot)
        {
            int i = (int)slot;
            var def = ResolveDefinition(slot);
            var build = GetBuild(slot);
            var cached = stats[i];
            if (cached == null || cached.Definition != def || !cached.Build.Equals(build))
                stats[i] = cached = new WeaponEffectiveStats(def, build, catalog);
            return cached;
        }

        // ══════════════════════════════════════════════════
        // 오너 요청
        // ══════════════════════════════════════════════════

        public void RequestAttachment(WeaponSlot weaponSlot, WeaponAttachmentSlot slot, ushort attachmentIndex)
        {
            if (!IsSpawned || !IsOwner) return;
            SetAttachmentServerRpc(weaponSlot, slot, attachmentIndex);
        }

        public void RequestPrimaryWeapon(byte weaponIndex)
        {
            if (!IsSpawned || !IsOwner) return;
            SetPrimaryWeaponServerRpc(weaponIndex);
        }

        /// <summary>로컬 미리보기·UI 용: 장착 결과 빌드 (불가면 false).</summary>
        public bool PreviewEquip(WeaponSlot weaponSlot, WeaponAttachmentSlot slot, ushort attachmentIndex, out WeaponBuild result)
        {
            result = GetBuild(weaponSlot);
            return catalog != null && catalog.TryEquip(ResolveDefinition(weaponSlot), result, slot, attachmentIndex, out result);
        }

        [ServerRpc]
        private void SetAttachmentServerRpc(WeaponSlot weaponSlot, WeaponAttachmentSlot slot, ushort attachmentIndex)
        {
            if (!ServerCanModify() || catalog == null) return;
            if (weaponSlot != WeaponSlot.Primary && weaponSlot != WeaponSlot.Secondary) return;
            var variable = weaponSlot == WeaponSlot.Primary ? primaryBuild : secondaryBuild;
            var def = ResolveDefinition(weaponSlot);
            if (!catalog.TryEquip(def, variable.Value, slot, attachmentIndex, out WeaponBuild result)) return;
            if (result.Equals(variable.Value)) return;

            var before = GetStats(weaponSlot);
            int previousMagazine = before.MagazineSize;
            variable.Value = result;
            stats[(int)weaponSlot] = null;
            loadout.ServerOnBuildChanged(weaponSlot, false, previousMagazine);
        }

        [ServerRpc]
        private void SetPrimaryWeaponServerRpc(byte weaponIndex)
        {
            if (!ServerCanModify() || catalog == null) return;
            var weapon = catalog.GetWeapon(weaponIndex);
            if (weapon == null || weapon == ResolveDefinition(WeaponSlot.Primary)) return;

            primaryBuild.Value = catalog.DefaultBuild(weapon);
            stats[0] = null;
            loadout.ServerOnBuildChanged(WeaponSlot.Primary, true, 0);
        }

        private bool ServerCanModify()
        {
            if (!IsSpawned || (health != null && health.Dead)) return false;
            return WeaponModBench.IsNear(transform.position, benchRange);
        }
    }
}
