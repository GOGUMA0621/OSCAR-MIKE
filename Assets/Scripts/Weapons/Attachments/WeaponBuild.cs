using System;
using Unity.Netcode;

namespace OskarMike.Weapons
{
    /// <summary>
    /// 무기 한 정의 구성 (네트워크 동기화): 주무장 선택 인덱스 + 슬롯별 부착물 인덱스(<see cref="WeaponAttachmentCatalog"/>).
    /// 고정 크기 값 타입이라 NetworkVariable 에 그대로 memcpy 된다.
    /// </summary>
    [Serializable]
    public struct WeaponBuild : INetworkSerializeByMemcpy, IEquatable<WeaponBuild>
    {
        public const int SlotCapacity = 12;
        public const ushort Empty = ushort.MaxValue;
        public const byte NoWeapon = byte.MaxValue;

        public byte WeaponIndex;
        // 슬롯 인덱스 = (int)WeaponAttachmentSlot. 값 = 카탈로그 인덱스 + 1 (0 = 비어 있음 → default 구조체가 곧 빈 빌드).
        private ushort s0, s1, s2, s3, s4, s5, s6, s7, s8, s9, s10, s11;

        public static WeaponBuild CreateEmpty(byte weaponIndex) => new WeaponBuild { WeaponIndex = weaponIndex };

        public ushort this[WeaponAttachmentSlot slot]
        {
            get => Get((int)slot);
            set => Set((int)slot, value);
        }

        public ushort Get(int slot)
        {
            ushort raw;
            switch (slot)
            {
                case 0: raw = s0; break;
                case 1: raw = s1; break;
                case 2: raw = s2; break;
                case 3: raw = s3; break;
                case 4: raw = s4; break;
                case 5: raw = s5; break;
                case 6: raw = s6; break;
                case 7: raw = s7; break;
                case 8: raw = s8; break;
                case 9: raw = s9; break;
                case 10: raw = s10; break;
                case 11: raw = s11; break;
                default: return Empty;
            }
            return raw == 0 ? Empty : (ushort)(raw - 1);
        }

        public void Set(int slot, ushort index)
        {
            ushort raw = index == Empty ? (ushort)0 : (ushort)(index + 1);
            switch (slot)
            {
                case 0: s0 = raw; break;
                case 1: s1 = raw; break;
                case 2: s2 = raw; break;
                case 3: s3 = raw; break;
                case 4: s4 = raw; break;
                case 5: s5 = raw; break;
                case 6: s6 = raw; break;
                case 7: s7 = raw; break;
                case 8: s8 = raw; break;
                case 9: s9 = raw; break;
                case 10: s10 = raw; break;
                case 11: s11 = raw; break;
            }
        }

        public bool Equals(WeaponBuild o) =>
            WeaponIndex == o.WeaponIndex && s0 == o.s0 && s1 == o.s1 && s2 == o.s2 && s3 == o.s3 && s4 == o.s4 && s5 == o.s5 &&
            s6 == o.s6 && s7 == o.s7 && s8 == o.s8 && s9 == o.s9 && s10 == o.s10 && s11 == o.s11;

        public override bool Equals(object obj) => obj is WeaponBuild other && Equals(other);

        public override int GetHashCode()
        {
            int h = WeaponIndex;
            for (int i = 0; i < SlotCapacity; i++) h = h * 31 + Get(i);
            return h;
        }
    }
}
