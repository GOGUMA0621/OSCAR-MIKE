using UnityEngine;

namespace OskarMike.Weapons
{
    /// <summary>
    /// 무기 프리팹 안의 부착물 장착점. 부착물 프리팹 루트가 이 Transform 에 로컬 0/항등(+ MountOffset)으로 붙는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WeaponMountPoint : MonoBehaviour
    {
        public WeaponAttachmentSlot slot;
    }
}
