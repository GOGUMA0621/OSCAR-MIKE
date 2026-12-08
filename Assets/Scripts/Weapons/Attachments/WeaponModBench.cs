using System.Collections.Generic;
using OskarMike.Network.Player;
using Unity.Netcode;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace OskarMike.Weapons
{
    /// <summary>
    /// 무기 정비대 (씬 배치, NetworkObject 없음 — 모든 피어에 같은 위치로 존재).
    ///
    /// [로컬] 로컬 플레이어가 바라보고 상호작용 거리 안이면 "[F] 무기 정비" 프롬프트, F 로 <see cref="WeaponModBenchUI"/> 를 연다.
    /// [서버] <see cref="PlayerWeaponMods"/> 가 요청을 받을 때 <see cref="IsNear"/> 로 거리만 검증한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WeaponModBench : MonoBehaviour
    {
        private static readonly List<WeaponModBench> registry = new List<WeaponModBench>();

        [Min(0.5f)] [SerializeField] private float interactRange = 2.5f;
        [SerializeField] private string interactActionName = "Interact";
        [Tooltip("한글 표시용 폰트 (Pretendard)")]
        [SerializeField] private Font font;

        private readonly RaycastHit[] hitBuffer = new RaycastHit[8];
        private NetworkObject cachedPlayer;
        private PlayerNetworkController localController;
        private PlayerHealth localHealth;
        private Camera localCamera;
        private WeaponModBenchUI localUI;
#if ENABLE_INPUT_SYSTEM
        private InputAction interactAction;
#endif
        private bool showPrompt;
        private GUIStyle promptStyle;

        public Font Font => font;

        private void OnEnable() => registry.Add(this);
        private void OnDisable() => registry.Remove(this);

        /// <summary>서버 검증: 위치가 어느 정비대에서든 range 안인지.</summary>
        public static bool IsNear(Vector3 position, float range)
        {
            float sq = range * range;
            foreach (var bench in registry)
                if (bench != null && (bench.transform.position - position).sqrMagnitude <= sq) return true;
            return false;
        }

        private void Update()
        {
            showPrompt = false;
            if (!ResolveLocalPlayer()) return;
            if (localUI != null && localUI.IsOpen) return;
            if (localController == null || !localController.GameplayInputEnabled) return;
            if (localHealth != null && localHealth.Dead) return;
            if (!IsLookedAt()) return;

            showPrompt = true;
#if ENABLE_INPUT_SYSTEM
            if (interactAction != null && interactAction.WasPressedThisFrame() && localUI != null)
                localUI.Open(this);
#endif
        }

        private bool ResolveLocalPlayer()
        {
            var manager = NetworkManager.Singleton;
            NetworkObject player = manager != null && manager.IsListening && manager.LocalClient != null ? manager.LocalClient.PlayerObject : null;
            if (player == null) { cachedPlayer = null; return false; }
            if (player == cachedPlayer) return true;

            cachedPlayer = player;
            localController = player.GetComponent<PlayerNetworkController>();
            localHealth = player.GetComponent<PlayerHealth>();
            localCamera = player.GetComponentInChildren<Camera>(true);
            localUI = player.GetComponent<WeaponModBenchUI>();
            if (localUI == null) localUI = player.gameObject.AddComponent<WeaponModBenchUI>();
#if ENABLE_INPUT_SYSTEM
            var input = player.GetComponent<PlayerInput>();
            interactAction = input != null && input.actions != null
                ? input.actions.FindAction(interactActionName, throwIfNotFound: false)
                : null;
#endif
            return true;
        }

        private bool IsLookedAt()
        {
            if (localCamera == null) return false;
            Ray ray = new Ray(localCamera.transform.position, localCamera.transform.forward);
            int count = Physics.RaycastNonAlloc(ray, hitBuffer, interactRange, ~0, QueryTriggerInteraction.Collide);
            float best = float.MaxValue;
            bool onBench = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hitBuffer[i];
                if (hit.collider == null || hit.collider.transform.IsChildOf(cachedPlayer.transform)) continue;
                if (hit.collider.isTrigger && !hit.collider.transform.IsChildOf(transform)) continue;
                if (hit.distance >= best) continue;
                best = hit.distance;
                onBench = hit.collider.transform.IsChildOf(transform);
            }
            return onBench;
        }

        private void OnGUI()
        {
            if (!showPrompt) return;
            promptStyle ??= new GUIStyle(GUI.skin.label)
            {
                font = font,
                fontSize = 22,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };
            var rect = new Rect(Screen.width * 0.5f - 200f, Screen.height * 0.5f + 40f, 400f, 36f);
            GUI.Label(new Rect(rect.x + 2, rect.y + 2, rect.width, rect.height), "[F] 무기 정비",
                new GUIStyle(promptStyle) { normal = { textColor = new Color(0f, 0f, 0f, 0.7f) } });
            GUI.Label(rect, "[F] 무기 정비", promptStyle);
        }
    }
}
