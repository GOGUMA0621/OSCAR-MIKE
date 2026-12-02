using System.Collections.Generic;
using UnityEngine;

namespace OskarMike.Weapons
{
    /// <summary>
    /// 모든 부착물·주무장 후보 목록. 네트워크에는 이 목록의 인덱스만 실리므로 모든 피어가 같은 에셋을 써야 한다.
    /// 항목을 지우거나 순서를 바꾸면 인덱스가 바뀐다 (세션 중이 아니면 문제 없음 — 빌드는 저장하지 않는다).
    /// </summary>
    [CreateAssetMenu(menuName = "OSCAR-MIKE/Weapons/Attachment Catalog", fileName = "AttachmentCatalog")]
    public sealed class WeaponAttachmentCatalog : ScriptableObject
    {
        public const ushort None = WeaponBuild.Empty;

        [SerializeField] private List<WeaponAttachmentDefinition> attachments = new List<WeaponAttachmentDefinition>();
        [Tooltip("정비대에서 고를 수 있는 주무장")]
        [SerializeField] private List<WeaponDefinition> primaryWeapons = new List<WeaponDefinition>();

        public IReadOnlyList<WeaponAttachmentDefinition> Attachments => attachments;
        public IReadOnlyList<WeaponDefinition> PrimaryWeapons => primaryWeapons;

        public WeaponAttachmentDefinition GetAttachment(ushort index) =>
            index < attachments.Count ? attachments[index] : null;

        public ushort IndexOf(WeaponAttachmentDefinition definition)
        {
            if (definition == null) return None;
            int i = attachments.IndexOf(definition);
            return i >= 0 && i < None ? (ushort)i : None;
        }

        public WeaponDefinition GetWeapon(byte index) => index < primaryWeapons.Count ? primaryWeapons[index] : null;

        public byte IndexOfWeapon(WeaponDefinition definition)
        {
            int i = definition != null ? primaryWeapons.IndexOf(definition) : -1;
            return i >= 0 && i < WeaponBuild.NoWeapon ? (byte)i : WeaponBuild.NoWeapon;
        }

        /// <summary>무기 정의의 기본 부착물로 채운 빌드.</summary>
        public WeaponBuild DefaultBuild(WeaponDefinition weapon)
        {
            var build = WeaponBuild.CreateEmpty(IndexOfWeapon(weapon));
            if (weapon == null || weapon.AttachmentSlots == null) return build;
            foreach (var config in weapon.AttachmentSlots)
            {
                if (config == null || config.defaultAttachment == null) continue;
                if (!config.defaultAttachment.FitsSlot(config)) continue;
                build[config.slot] = IndexOf(config.defaultAttachment);
            }
            return build;
        }

        /// <summary>
        /// slot 에 attachmentIndex 를 장착한 결과 빌드. 장착 불가면 false.
        /// 새 부착물이 막는 슬롯은 비우고, 이 슬롯을 막고 있던 기존 부착물도 뗀다.
        /// </summary>
        public bool TryEquip(WeaponDefinition weapon, WeaponBuild build, WeaponAttachmentSlot slot, ushort attachmentIndex, out WeaponBuild result)
        {
            result = build;
            var config = weapon != null ? weapon.FindSlot(slot) : null;
            if (config == null) return false;

            if (attachmentIndex == None)
            {
                if (!config.allowEmpty) return false;
                result[slot] = None;
                return true;
            }

            var attachment = GetAttachment(attachmentIndex);
            if (attachment == null || !attachment.FitsSlot(config)) return false;

            // 이 슬롯을 막는 기존 부착물 제거
            foreach (var other in weapon.AttachmentSlots)
            {
                if (other == null || other.slot == slot) continue;
                var equipped = GetAttachment(result[other.slot]);
                if (equipped != null && equipped.Blocks(slot))
                {
                    if (!other.allowEmpty) return false;
                    result[other.slot] = None;
                }
            }
            // 새 부착물이 막는 슬롯 비우기
            foreach (var blocked in attachment.BlocksSlots)
            {
                var blockedConfig = weapon.FindSlot(blocked);
                if (blockedConfig == null) continue;
                if (result[blocked] == None) continue;
                if (!blockedConfig.allowEmpty) return false;
                result[blocked] = None;
            }
            result[slot] = attachmentIndex;
            return true;
        }

        /// <summary>빌드가 무기 정의에 대해 유효한지 (서버 검증·로컬 정리용). 맞지 않는 슬롯은 비우거나 기본값으로.</summary>
        public WeaponBuild Sanitize(WeaponDefinition weapon, WeaponBuild build)
        {
            var result = WeaponBuild.CreateEmpty(build.WeaponIndex);
            if (weapon == null || weapon.AttachmentSlots == null) return result;
            foreach (var config in weapon.AttachmentSlots)
            {
                if (config == null) continue;
                var attachment = GetAttachment(build[config.slot]);
                if (attachment != null && attachment.FitsSlot(config)) result[config.slot] = build[config.slot];
                else if (!config.allowEmpty && config.defaultAttachment != null) result[config.slot] = IndexOf(config.defaultAttachment);
            }
            return result;
        }

#if UNITY_EDITOR
        public void EditorRegister(WeaponAttachmentDefinition definition)
        {
            if (definition != null && !attachments.Contains(definition)) attachments.Add(definition);
        }

        public void EditorRegisterWeapon(WeaponDefinition definition)
        {
            if (definition != null && !primaryWeapons.Contains(definition)) primaryWeapons.Add(definition);
        }
#endif
    }
}
