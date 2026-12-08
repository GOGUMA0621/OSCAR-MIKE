using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OskarMike.Weapons
{
    /// <summary>
    /// 정비대 미리보기: 조립된 무기를 화면 밖 전용 카메라로 RenderTexture 에 그린다 (로컬 전용).
    /// 기본은 총구가 왼쪽인 옆모습. 화면 구도는 부착물이 없는 본체 크기로 한 번만 정해서
    /// 부착물을 바꿔도 총이 화면에서 움직이지 않는다. 슬롯 위치를 화면 좌표로 투영해 UI 가 지시선을 그린다.
    ///
    /// 조명: 촬영장 전용 방향광 하나(게임 키 라이트와 같은 세기 1)만 쓴다. 촬영하는 동안만 씬의 다른 라이트를 잠깐 끄고
    /// 이 라이트를 켠 뒤 원래대로 돌린다. FlatKit 은 라이트마다 색을 더하므로 씬 방향광 + 점광원 여러 개가 겹치면
    /// 밝은 색(황갈색 파츠 등)이 흰색으로 날아간다 — 어느 씬에서 열어도 게임 안과 같은 밝기로 보이게 하기 위함.
    /// </summary>
    public sealed class WeaponPreviewStudio
    {
        private const float FieldOfView = 18f;
        private static readonly Vector3 StudioPosition = new Vector3(1000f, -5000f, 0f);
        public const float DefaultYaw = -90f;   // 모델 +Z(총구) → 화면 왼쪽
        public const float DefaultPitch = 0f;

        private readonly Transform studio;
        private readonly Transform pivot;
        private readonly Camera camera;
        private readonly RenderTexture texture;
        private GameObject model;
        private AssembledWeapon assembled;
        private WeaponDefinition modelDefinition;
        private Vector3 baseCenterLocal;   // 본체(부착물 제외) 경계 중심, 모델 로컬
        private float baseRadius = 0.5f;
        private readonly Dictionary<GameObject, Vector3> prefabCenters = new Dictionary<GameObject, Vector3>();
        private readonly Light keyLight;
        private readonly Light fillLight;
        private readonly List<Light> sceneLights = new List<Light>();
        private readonly List<Light> disabledForRender = new List<Light>();
        private float nextLightScan;

        public Texture Texture => texture;
        public float Yaw = DefaultYaw;
        public float Pitch = DefaultPitch;
        public AssembledWeapon Assembled => assembled;

        public WeaponPreviewStudio(int width, int height, Color background)
        {
            studio = new GameObject("무기 미리보기 촬영장").transform;
            studio.position = StudioPosition;
            pivot = new GameObject("회전축").transform;
            pivot.SetParent(studio, false);

            var cameraGo = new GameObject("미리보기 카메라");
            cameraGo.transform.SetParent(studio, false);
            camera = cameraGo.AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = background;
            camera.fieldOfView = FieldOfView;
            camera.allowHDR = false;
            camera.allowMSAA = true;
            var data = cameraGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.renderShadows = false;

            // 키 라이트: 카메라 쪽 위·왼쪽에서 비스듬히 (게임 안 키 라이트와 같은 세기)
            keyLight = AddLight("미리보기 키 라이트", LightType.Directional, Quaternion.Euler(40f, 25f, 0f), Vector3.zero, 1f);
            // 아주 약한 보조광: 그늘 쪽 실루엣만 살짝 (FlatKit 에서는 색에 그대로 더해지므로 약하게)
            fillLight = AddLight("미리보기 보조광", LightType.Directional, Quaternion.Euler(10f, 200f, 0f), Vector3.zero, 0.15f);

            texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { name = "무기 미리보기", antiAliasing = 4 };
            texture.Create();
            camera.targetTexture = texture;
            camera.aspect = width / (float)height;
        }

        private Light AddLight(string name, LightType type, Quaternion rotation, Vector3 localPosition, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(studio, false);
            go.transform.localPosition = localPosition;
            go.transform.rotation = rotation;
            var light = go.AddComponent<Light>();
            light.type = type;
            light.range = 20f;
            light.intensity = intensity;
            light.color = Color.white;
            light.shadows = LightShadows.None;
            light.enabled = false;   // 촬영할 때만 켠다 (방향광이라 켜 두면 게임 화면도 밝아짐)
            return light;
        }

        /// <summary>씬 라이트를 끄고 촬영장 라이트만 켠 채 그린 뒤 원래대로 돌린다.</summary>
        private void RenderIsolated()
        {
            if (Time.unscaledTime >= nextLightScan || sceneLights.Count == 0)
            {
                nextLightScan = Time.unscaledTime + 1f;
                sceneLights.Clear();
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (l != keyLight && l != fillLight) sceneLights.Add(l);
            }
            disabledForRender.Clear();
            foreach (var l in sceneLights)
            {
                if (l == null || !l.enabled) continue;
                l.enabled = false;
                disabledForRender.Add(l);
            }
            keyLight.enabled = fillLight.enabled = true;
            try { camera.Render(); }
            finally
            {
                keyLight.enabled = fillLight.enabled = false;
                foreach (var l in disabledForRender) if (l != null) l.enabled = true;
                disabledForRender.Clear();
            }
        }

        public void Render(WeaponDefinition definition, WeaponBuild build, WeaponAttachmentCatalog catalog)
        {
            if (definition == null) return;
            if (model == null || modelDefinition != definition)
            {
                if (model != null) { if (Application.isPlaying) Object.Destroy(model); else Object.DestroyImmediate(model); }
                modelDefinition = definition;
                assembled = null;
                var prefab = definition.WorldModelPrefab != null ? definition.WorldModelPrefab : definition.ViewModelPrefab;
                if (prefab == null) return;
                model = Object.Instantiate(prefab, pivot, false);
                model.transform.localRotation = Quaternion.identity;
                foreach (var c in model.GetComponentsInChildren<Collider>(true)) c.enabled = false;

                // 부착물을 달기 전 본체 크기로 구도를 고정
                var renderers = model.GetComponentsInChildren<Renderer>();
                if (renderers.Length > 0)
                {
                    Bounds b = renderers[0].bounds;
                    foreach (var r in renderers) b.Encapsulate(r.bounds);
                    baseCenterLocal = model.transform.InverseTransformPoint(b.center);
                    baseRadius = Mathf.Max(0.05f, b.extents.magnitude);
                }
                assembled = AssembledWeapon.Attach(model, definition, ShadowCastingMode.Off);
            }
            if (assembled != null) assembled.Apply(build, catalog);

            pivot.localRotation = Quaternion.Euler(Pitch, Yaw, 0f);
            model.transform.localPosition = -baseCenterLocal;
            model.transform.localRotation = Quaternion.identity;

            // 가로 화각 기준으로 본체 지름이 화면 폭의 약 70% 가 되게 (탄창·조준경이 위아래로 잘리지 않게)
            float vHalf = FieldOfView * 0.5f * Mathf.Deg2Rad;
            float hHalf = Mathf.Atan(Mathf.Tan(vHalf) * camera.aspect);
            float distance = baseRadius / Mathf.Tan(hHalf) * 1.4f;
            camera.transform.SetPositionAndRotation(pivot.position + Vector3.back * distance, Quaternion.identity);
            camera.nearClipPlane = Mathf.Max(0.01f, distance - baseRadius * 2f);
            camera.farClipPlane = distance + baseRadius * 2f;
            RenderIsolated();
        }

        /// <summary>월드 점 → 미리보기 이미지 안의 정규 좌표 (0~1, x 오른쪽, y 아래).</summary>
        public bool TryProject(Vector3 world, out Vector2 uv)
        {
            Vector3 v = camera.WorldToViewportPoint(world);
            uv = new Vector2(v.x, 1f - v.y);
            return v.z > 0f;
        }

        /// <summary>총열 축 높이 (화면 정규 y) — 슬롯 상자를 위/아래 줄로 나눌 때 기준.</summary>
        public float BoreY()
        {
            if (model == null) return 0.5f;
            TryProject(model.transform.position, out Vector2 uv);
            return uv.y;
        }

        /// <summary>슬롯이 가리키는 지점 (장착돼 있으면 부착물 중심, 비어 있으면 첫 후보가 달릴 자리).</summary>
        public bool TryGetSlotAnchor(WeaponAttachmentSlotConfig config, WeaponAttachmentCatalog catalog, out Vector3 world)
        {
            world = default;
            if (assembled == null || config == null) return false;
            var part = assembled.GetPart(config.slot);
            if (part != null)
            {
                var rs = part.GetComponentsInChildren<Renderer>();
                if (rs.Length > 0)
                {
                    Bounds b = rs[0].bounds;
                    foreach (var r in rs) b.Encapsulate(r.bounds);
                    world = b.center;
                    return true;
                }
            }
            var mount = assembled.FindMount(config);
            if (mount == null || catalog == null) return false;
            WeaponAttachmentDefinition candidate = config.defaultAttachment;
            if (candidate == null)
                foreach (var a in catalog.Attachments)
                    if (a != null && a.FitsSlot(config)) { candidate = a; break; }
            if (candidate == null || candidate.Prefab == null) { world = mount.position; return true; }
            world = mount.TransformPoint(candidate.MountOffset + PrefabCenter(candidate.Prefab));
            return true;
        }

        /// <summary>부착물 프리팹의 렌더러 경계 중심 (프리팹 루트 로컬). 처음 한 번 사본을 만들어 잰다.</summary>
        private Vector3 PrefabCenter(GameObject prefab)
        {
            if (prefabCenters.TryGetValue(prefab, out Vector3 c)) return c;
            var temp = Object.Instantiate(prefab, StudioPosition + Vector3.down * 50f, Quaternion.identity);
            var rs = temp.GetComponentsInChildren<Renderer>();
            c = Vector3.zero;
            if (rs.Length > 0)
            {
                Bounds b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                c = temp.transform.InverseTransformPoint(b.center);
            }
            Object.DestroyImmediate(temp);
            prefabCenters[prefab] = c;
            return c;
        }

        public void Dispose()
        {
            if (camera != null) camera.targetTexture = null;
            if (texture != null) { texture.Release(); Object.Destroy(texture); }
            if (studio != null) Object.Destroy(studio.gameObject);
        }
    }
}
