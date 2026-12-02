using OskarMike.Network.Player;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace OskarMike.Weapons
{
    /// <summary>
    /// 배율 조준경 렌즈 영상 (오너 전용, 로컬). 1인칭 총의 부착물에 <see cref="WeaponPointKind.ScopeLens"/> 마커가 있고
    /// 유효 배율이 1 을 넘으면, 메인 카메라 하위 보조 카메라가 렌즈가 보이는 각도 / 배율 의 시야각으로 RenderTexture 에 그리고
    /// 그 영상을 렌즈 Renderer(<c>OSCAR-MIKE/ScopeLens</c>)에 씌운다. 조준하지 않을 때는 카메라를 끈다.
    /// 메인 카메라·반동 적용 이후 값을 쓰도록 늦게 실행한다.
    /// </summary>
    [DefaultExecutionOrder(70)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerWeaponView))]
    public sealed class ScopeLensView : MonoBehaviour
    {
        [Range(128, 2048)] [SerializeField] private int resolution = 512;
        [Tooltip("이 조준 정도(AimBlend)부터 렌즈 영상을 켠다")]
        [Range(0f, 1f)] [SerializeField] private float enableBlend = 0.35f;
        [Tooltip("보조 카메라 근평면 = 렌즈까지 거리 + 이 값 (조준경 몸체·총열이 찍히지 않게)")]
        [Min(0.05f)] [SerializeField] private float nearPastLens = 0.3f;

        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int VisibilityId = Shader.PropertyToID("_Visibility");

        private PlayerWeaponView view;
        private PlayerWeaponLoadout loadout;
        private PlayerNetworkController controller;
        private Camera ownerCamera;
        private Camera scopeCamera;
        private RenderTexture texture;
        private MaterialPropertyBlock block;
        private Renderer lastLens;
        private int localLayer;

        private void Awake()
        {
            view = GetComponent<PlayerWeaponView>();
            loadout = GetComponent<PlayerWeaponLoadout>();
            controller = GetComponent<PlayerNetworkController>();
            ownerCamera = GetComponentInChildren<Camera>(true);
            localLayer = LayerMask.NameToLayer("LocalPlayerVisual");
        }

        private void LateUpdate()
        {
            if (loadout == null || !loadout.IsSpawned || !loadout.IsOwner || ownerCamera == null) { SetScope(false); return; }

            var assembly = view.ActiveViewAssembly;
            var lens = assembly != null ? assembly.FindLens() : null;
            float magnification = loadout.ActiveStats.Magnification;
            var lensRenderer = lens != null ? lens.GetComponent<Renderer>() : null;

            if (lastLens != null && lastLens != lensRenderer) SetVisibility(lastLens, 0f, null);
            lastLens = lensRenderer;

            if (lens == null || magnification <= 1.01f)
            {
                SetScope(false);
                return;
            }

            float blend = controller != null && controller.GameplayInputEnabled ? loadout.AimBlend : 0f;
            float visibility = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(enableBlend, 1f, blend));
            bool active = visibility > 0f;
            SetScope(active);
            if (!active)
            {
                if (lensRenderer != null) SetVisibility(lensRenderer, 0f, null);
                return;
            }

            // 렌즈가 눈에 보이는 각도를 배율로 나눈 시야각 → 렌즈 안이 맨눈보다 magnification 배 크게 보인다.
            Transform eye = ownerCamera.transform;
            Vector3 toLens = lens.transform.position - eye.position;
            float distance = Mathf.Max(0.01f, Vector3.Dot(toLens, eye.forward));
            float radius = lens.radius * Mathf.Max(0.0001f, lens.transform.lossyScale.x);
            float apparent = 2f * Mathf.Atan(radius / distance) * Mathf.Rad2Deg;
            scopeCamera.fieldOfView = Mathf.Clamp(apparent / magnification, 0.5f, 60f);
            scopeCamera.nearClipPlane = distance + nearPastLens;
            scopeCamera.farClipPlane = ownerCamera.farClipPlane;
            scopeCamera.cullingMask = ownerCamera.cullingMask & ~(localLayer >= 0 ? 1 << localLayer : 0);

            if (lensRenderer != null) SetVisibility(lensRenderer, visibility, texture);
        }

        private void SetVisibility(Renderer lensRenderer, float visibility, Texture source)
        {
            if (lensRenderer == null) return;
            block ??= new MaterialPropertyBlock();
            lensRenderer.GetPropertyBlock(block);
            block.SetFloat(VisibilityId, visibility);
            if (source != null) block.SetTexture(MainTexId, source);
            lensRenderer.SetPropertyBlock(block);
        }

        private void SetScope(bool on)
        {
            if (!on)
            {
                if (scopeCamera != null && scopeCamera.enabled) scopeCamera.enabled = false;
                return;
            }
            if (scopeCamera == null)
            {
                var go = new GameObject("조준경 카메라");
                go.transform.SetParent(ownerCamera.transform, false);
                scopeCamera = go.AddComponent<Camera>();
                scopeCamera.allowHDR = ownerCamera.allowHDR;
                scopeCamera.allowMSAA = false;
                scopeCamera.depth = ownerCamera.depth - 1f;   // 메인 카메라보다 먼저 그려 한 프레임 지연 없게
                var data = go.AddComponent<UniversalAdditionalCameraData>();
                data.renderPostProcessing = true;
                data.renderShadows = true;
                texture = new RenderTexture(resolution, resolution, 24, RenderTextureFormat.DefaultHDR) { name = "조준경 영상" };
                texture.Create();
                scopeCamera.targetTexture = texture;
            }
            scopeCamera.transform.localPosition = Vector3.zero;
            scopeCamera.transform.localRotation = Quaternion.identity;
            if (!scopeCamera.enabled) scopeCamera.enabled = true;
        }

        private void OnDisable() => SetScope(false);

        private void OnDestroy()
        {
            if (scopeCamera != null) Destroy(scopeCamera.gameObject);
            if (texture != null) { texture.Release(); Destroy(texture); }
        }
    }
}
