using System;
using UnityEngine;

namespace OskarMike.Weapons
{
    /// <summary>
    /// 부착물 슬롯 종류. 값은 <see cref="WeaponBuild"/> 배열 인덱스로 네트워크에 실리므로
    /// 기존 값을 바꾸지 말고 뒤에만 추가할 것 (최대 <see cref="WeaponBuild.SlotCapacity"/> 개).
    /// </summary>
    public enum WeaponAttachmentSlot : byte
    {
        Optic = 0,
        RearSight = 1,
        FrontSight = 2,
        Muzzle = 3,
        Foregrip = 4,
        TacticalTop = 5,
        TacticalSide = 6,
        Stock = 7,
        PistolGrip = 8,
        Magazine = 9,
    }

    public static class WeaponAttachmentSlotNames
    {
        public static string Korean(WeaponAttachmentSlot slot)
        {
            switch (slot)
            {
                case WeaponAttachmentSlot.Optic: return "조준경";
                case WeaponAttachmentSlot.RearSight: return "가늠자";
                case WeaponAttachmentSlot.FrontSight: return "가늠쇠";
                case WeaponAttachmentSlot.Muzzle: return "총구";
                case WeaponAttachmentSlot.Foregrip: return "앞손잡이";
                case WeaponAttachmentSlot.TacticalTop: return "전술 (상단)";
                case WeaponAttachmentSlot.TacticalSide: return "전술 (측면)";
                case WeaponAttachmentSlot.Stock: return "개머리판";
                case WeaponAttachmentSlot.PistolGrip: return "손잡이";
                case WeaponAttachmentSlot.Magazine: return "탄창";
                default: return slot.ToString();
            }
        }
    }

    /// <summary>
    /// 부착물이 무기 스탯에 주는 영향. 배율은 곱연산(1 = 변화 없음), override 는 0 이면 무시.
    /// </summary>
    [Serializable]
    public struct WeaponStatModifiers
    {
        [Tooltip("반동 곡선(위쪽) 배율")]
        [Min(0f)] public float recoilPitch;
        [Tooltip("반동 곡선(좌우)·무작위 좌우 반동 배율")]
        [Min(0f)] public float recoilYaw;
        [Tooltip("반동 회복 속도 배율")]
        [Min(0f)] public float recoilRecovery;
        [Tooltip("지향 사격 탄 퍼짐 배율")]
        [Min(0f)] public float hipSpread;
        [Tooltip("조준 중 탄 퍼짐 배율")]
        [Min(0f)] public float aimSpread;
        [Tooltip("조준 전환 시간 배율 (작을수록 빠름)")]
        [Min(0f)] public float aimTime;
        [Tooltip("조준 중 이동 속도 배율")]
        [Min(0f)] public float aimMoveSpeed;
        [Tooltip("꺼내기 시간 배율")]
        [Min(0f)] public float drawTime;
        [Tooltip("재장전 시간 배율")]
        [Min(0f)] public float reloadTime;
        [Tooltip("탄창 용량 (0 = 무기 기본값)")]
        [Min(0)] public int magazineSize;
        [Tooltip("조준 시 카메라 시야각 (0 = 무기 기본값)")]
        [Range(0f, 90f)] public float aimFov;
        [Tooltip("배율 (1 이하 = 배율 없음, 1 초과면 ScopeLens 마커에 확대 영상을 그림)")]
        [Min(0f)] public float magnification;

        public static WeaponStatModifiers Identity => new WeaponStatModifiers
        {
            recoilPitch = 1f, recoilYaw = 1f, recoilRecovery = 1f, hipSpread = 1f, aimSpread = 1f,
            aimTime = 1f, aimMoveSpeed = 1f, drawTime = 1f, reloadTime = 1f,
        };
    }

    /// <summary>무기 정의에 붙는 슬롯 설정 (어느 Mount 에 무엇을 달 수 있는지).</summary>
    [Serializable]
    public sealed class WeaponAttachmentSlotConfig
    {
        public WeaponAttachmentSlot slot;
        [Tooltip("무기 프리팹 안 장착점 이름 (WeaponMountPoint 가 있는 자식). 비우면 슬롯 종류로 찾는다.")]
        public string mountName;
        [Tooltip("이 태그 중 하나를 가진 부착물만 허용. 비우면 같은 슬롯 종류는 모두 허용.")]
        public string[] acceptTags = Array.Empty<string>();
        [Tooltip("스폰 시 기본 장착")]
        public WeaponAttachmentDefinition defaultAttachment;
        [Tooltip("비워 둘 수 있는지 (예: 손잡이·탄창은 false)")]
        public bool allowEmpty = true;
    }
}
