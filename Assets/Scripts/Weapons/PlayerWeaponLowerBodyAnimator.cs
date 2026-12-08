using OskarMike.Network.Player;
using UnityEngine;

namespace OskarMike.Weapons
{
    /// <summary>
    /// "WeaponLower" 레이어(골반+다리에 무기 클립) 가중치를 조절한다. 모든 피어에서 로컬 실행, 네트워크 상태 없음.
    /// 가중치 = UpperBody 레이어 가중치(무기를 들고 있음, PlayerWeaponAnimator 가 설정) × 지상 이동 계수.
    /// 지상 이동 계수는 점프/낙하/볼트/다이브/슬라이드 중이거나 전력질주 속도일 때 0 으로 내려간다
    /// (무기 클립에는 이 동작들과 질주 클립이 없어서, 그대로 두면 Base 레이어의 동작을 덮어쓰거나 발이 미끄러진다).
    /// 레이어는 Tools/OSCAR-MIKE/Setup Weapon Lower Body Layer 로 만든다.
    /// </summary>
    [DefaultExecutionOrder(5)] // PlayerWeaponAnimator(0) 가 UpperBody 가중치를 정한 뒤
    [DisallowMultipleComponent]
    public sealed class PlayerWeaponLowerBodyAnimator : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [Tooltip("이 속도(m/s)부터 하체를 기본 질주 애니메이션으로 넘기기 시작한다 (무기 Run 임계값 3.3).")]
        [Min(0f)] [SerializeField] private float sprintFadeStart = 3.6f;
        [Tooltip("이 속도(m/s)에서 하체 무기 레이어가 완전히 꺼진다.")]
        [Min(0f)] [SerializeField] private float sprintFadeEnd = 4.4f;
        [Tooltip("점프·파쿠르 진입/종료 시 가중치 변화 속도 (1/s)")]
        [Min(0.1f)] [SerializeField] private float actionBlendSpeed = 10f;

        private static readonly int SpeedParam = Animator.StringToHash("Speed");

        private PlayerNetworkController controller;
        private int upperBodyLayer = -1;
        private int lowerLayer = -1;
        private float groundFactor = 1f;

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>(true);
            controller = GetComponent<PlayerNetworkController>();
            if (animator != null)
            {
                upperBodyLayer = animator.GetLayerIndex("UpperBody");
                lowerLayer = animator.GetLayerIndex("WeaponLower");
            }
        }

        private void Update()
        {
            if (lowerLayer < 0 || upperBodyLayer < 0 || animator == null || animator.runtimeAnimatorController == null) return;

            bool inAction = controller != null && controller.ActionState != PlayerActionState.None;
            float target = inAction ? 0f : 1f;
            groundFactor = Mathf.MoveTowards(groundFactor, target, actionBlendSpeed * Time.deltaTime);

            float speed = animator.GetFloat(SpeedParam);
            float sprintFactor = 1f - Mathf.InverseLerp(sprintFadeStart, Mathf.Max(sprintFadeStart + 0.01f, sprintFadeEnd), speed);

            float weight = animator.GetLayerWeight(upperBodyLayer) * groundFactor * sprintFactor;
            animator.SetLayerWeight(lowerLayer, weight);
        }
    }
}
