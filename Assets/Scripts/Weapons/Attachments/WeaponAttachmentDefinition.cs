using System;
using UnityEngine;

namespace OskarMike.Weapons
{
    /// <summary>
    /// 부착물 한 종류의 데이터.
    ///
    /// 새 부착물 추가 절차 (코드 수정 없음):
    /// 1) 프리팹: 루트 = 장착 기준점(AR-15 계열은 하부 리시버 원점, 무기 축: +Z 총구, +Y 위). 무기의 Mount_* 에 로컬 0/항등으로 붙는다.
    ///    조준선·총구·앞손 위치·렌즈가 있으면 <see cref="WeaponPointMarker"/> 자식으로 표시.
    /// 2) 이 에셋 생성 (OSCAR-MIKE/Weapons/Attachment) — 슬롯·호환 태그·스탯.
    /// 3) <see cref="WeaponAttachmentCatalog"/> 에 등록. 무기 정의의 슬롯 acceptTags 와 태그가 맞으면 정비대에 나타난다.
    /// </summary>
    [CreateAssetMenu(menuName = "OSCAR-MIKE/Weapons/Attachment", fileName = "Att_")]
    public sealed class WeaponAttachmentDefinition : ScriptableObject
    {
        [SerializeField] private string attachmentId = "attachment";
        [SerializeField] private string displayName = "부착물";
        [SerializeField] private WeaponAttachmentSlot slot = WeaponAttachmentSlot.Optic;
        [SerializeField] private GameObject prefab;
        [Tooltip("호환 태그 (예: AR15_Stock, Picatinny_Top). 무기 슬롯의 acceptTags 와 하나라도 겹치면 장착 가능.")]
        [SerializeField] private string[] compatTags = Array.Empty<string>();
        [Tooltip("장착점 기준 추가 위치 (레일 위 위치 조정 등, 무기 축 m)")]
        [SerializeField] private Vector3 mountOffset;
        [Tooltip("장착하면 비워지는 슬롯 (예: ELCAN → 가늠자, 캐리핸들 → 조준경)")]
        [SerializeField] private WeaponAttachmentSlot[] blocksSlots = Array.Empty<WeaponAttachmentSlot>();
        [SerializeField] private WeaponStatModifiers modifiers = WeaponStatModifiers.Identity;
        [TextArea] [SerializeField] private string description;

        public string AttachmentId => attachmentId;
        public string DisplayName => displayName;
        public WeaponAttachmentSlot Slot => slot;
        public GameObject Prefab => prefab;
        public string[] CompatTags => compatTags;
        public Vector3 MountOffset => mountOffset;
        public WeaponAttachmentSlot[] BlocksSlots => blocksSlots;
        public WeaponStatModifiers Modifiers => modifiers;
        public string Description => description;

        public bool Blocks(WeaponAttachmentSlot other)
        {
            if (blocksSlots == null) return false;
            foreach (var s in blocksSlots) if (s == other) return true;
            return false;
        }

        /// <summary>슬롯 설정에 장착 가능한지 (슬롯 종류 + 태그).</summary>
        public bool FitsSlot(WeaponAttachmentSlotConfig config)
        {
            if (config == null || config.slot != slot) return false;
            if (config.acceptTags == null || config.acceptTags.Length == 0) return true;
            if (compatTags == null) return false;
            foreach (var accept in config.acceptTags)
            foreach (var tag in compatTags)
                if (string.Equals(accept, tag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

#if UNITY_EDITOR
        /// <summary>에디터 빌더 전용: 생성한 에셋 값을 채운다.</summary>
        public void EditorSetup(string id, string name, WeaponAttachmentSlot slotType, GameObject model, string[] tags,
            WeaponAttachmentSlot[] blocks, WeaponStatModifiers mods, string desc)
        {
            attachmentId = id;
            displayName = name;
            slot = slotType;
            prefab = model;
            compatTags = tags ?? Array.Empty<string>();
            blocksSlots = blocks ?? Array.Empty<WeaponAttachmentSlot>();
            modifiers = mods;
            description = desc;
        }
#endif
    }
}
