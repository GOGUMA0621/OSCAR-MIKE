using UnityEngine;

namespace OskarMike.Weapons
{
    public enum WeaponPointKind : byte
    {
        /// <summary>조준선 뒤쪽 점 (가늠자 구멍 / 광학 렌즈 중심)</summary>
        SightRear = 0,
        /// <summary>조준선 앞쪽 점 (가늠쇠 끝 / 광학 조준선 앞쪽)</summary>
        SightFront = 1,
        /// <summary>총구 (소염기·소음기 끝). 회전은 쓰지 않음.</summary>
        Muzzle = 2,
        /// <summary>3인칭 왼손(LeftHand 본) 위치 + 손 프레임 회전 (+Z = 손목→중지 뿌리, +Y = 손바닥 법선 계열)</summary>
        SupportGrip = 3,
        /// <summary>배율 조준경 접안 렌즈 원판 (Renderer 가 있으면 확대 영상 머티리얼을 씌움). 로컬 -Z 가 눈 방향.</summary>
        ScopeLens = 4,
    }

    /// <summary>무기·부착물 프리팹 안의 기능 지점 표시.</summary>
    [DisallowMultipleComponent]
    public sealed class WeaponPointMarker : MonoBehaviour
    {
        public WeaponPointKind kind;
        [Tooltip("ScopeLens 전용: 렌즈 반지름 (m)")]
        [Min(0f)] public float radius = 0.012f;

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = kind == WeaponPointKind.Muzzle ? Color.red : kind == WeaponPointKind.ScopeLens ? Color.cyan : Color.yellow;
            Gizmos.DrawWireSphere(transform.position, kind == WeaponPointKind.ScopeLens ? radius : 0.004f);
        }
    }
}
