using Unity.Netcode;
using UnityEngine;

namespace OskarMike.Network.Player
{
    // Companion to PlayerAnimatorParameters: sends the server-side horizontal velocity in the
    // player's local frame (MoveX = right, MoveZ = forward, m/s) to the Animator so the rifle
    // stand blend trees can pick Walk / Walk_Back / Walk_Side_Left / Walk_Side_Right.
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerNetworkController))]
    public sealed class PlayerMoveDirectionAnimator : NetworkBehaviour
    {
        private const float Step = 0.05f;   // m/s per sbyte unit -> ±6.35 m/s range
        private static readonly int MoveX = Animator.StringToHash("MoveX");
        private static readonly int MoveZ = Animator.StringToHash("MoveZ");

        [SerializeField] private Animator animator;
        [SerializeField, Min(0)] private float damping = 0.1f;

        // x/y = local right/forward velocity quantized by Step.
        private readonly NetworkVariable<Vector2Int8> localVelocity = new(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private PlayerNetworkController controller;
        private PlayerHealth health;
        private double lastMovement;
        private bool hasParameters;

        private void Awake()
        {
            controller = GetComponent<PlayerNetworkController>();
            health = GetComponent<PlayerHealth>();
            if (animator == null) animator = GetComponentInChildren<Animator>(true);
            hasParameters = animator != null && HasParameter(animator, MoveX) && HasParameter(animator, MoveZ);
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) controller.ServerMovementCompleted += OnMovement;
            Write(0f);
        }

        public override void OnNetworkDespawn()
        {
            controller.ServerMovementCompleted -= OnMovement;
        }

        private void OnMovement(PlayerMoveState state, PlayerPosture posture, Vector3 delta, bool grounded)
        {
            lastMovement = Time.timeAsDouble;
            delta.y = 0;
            Vector3 local = transform.InverseTransformDirection(delta) / Mathf.Max(Time.deltaTime, .0001f);
            localVelocity.Value = Vector2Int8.From(local.x, local.z, Step);
        }

        private void Update()
        {
            if (!IsSpawned) return;
            if (IsServer && ((health != null && health.Dead) ||
                controller.ActionState != PlayerActionState.None || Time.timeAsDouble - lastMovement > .15))
                localVelocity.Value = default;
            Write(Time.deltaTime);
        }

        private void Write(float dt)
        {
            if (!hasParameters) return;
            bool dead = health != null && health.Dead;
            Vector2 v = dead ? Vector2.zero : localVelocity.Value.ToVector2(Step);
            if (dt > 0)
            {
                animator.SetFloat(MoveX, v.x, damping, dt);
                animator.SetFloat(MoveZ, v.y, damping, dt);
            }
            else
            {
                animator.SetFloat(MoveX, v.x);
                animator.SetFloat(MoveZ, v.y);
            }
        }

        private static bool HasParameter(Animator a, int hash)
        {
            if (a.runtimeAnimatorController == null) return false;
            foreach (var p in a.parameters) if (p.nameHash == hash) return true;
            return false;
        }

        public struct Vector2Int8 : INetworkSerializeByMemcpy, System.IEquatable<Vector2Int8>
        {
            public sbyte X, Z;

            public static Vector2Int8 From(float x, float z, float step) => new()
            {
                X = (sbyte)Mathf.Clamp(Mathf.RoundToInt(x / step), -127, 127),
                Z = (sbyte)Mathf.Clamp(Mathf.RoundToInt(z / step), -127, 127)
            };

            public Vector2 ToVector2(float step) => new(X * step, Z * step);
            public bool Equals(Vector2Int8 o) => X == o.X && Z == o.Z;
            public override bool Equals(object obj) => obj is Vector2Int8 o && Equals(o);
            public override int GetHashCode() => (X << 8) ^ Z;
        }
    }
}
