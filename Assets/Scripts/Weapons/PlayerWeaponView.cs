using OskarMike.Network.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace OskarMike.Weapons
{
    /// <summary>
    /// 활성 무장 모델 표시 (네트워크 상태 없음, <see cref="PlayerWeaponLoadout"/> 를 읽기만 한다).
    /// - 오너: 카메라 하위 1인칭 모델 + 반동 킥 + 전환(드로우) 연출
    /// - 모든 피어: 오른손 본 하위 3인칭 모델 (오너 자신의 카메라에서는 LocalPlayerVisual 레이어로 숨김)
    /// - 발사 시 짧은 머즐 플래시 라이트
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerWeaponLoadout))]
    public sealed class PlayerWeaponView : MonoBehaviour
    {
        [Tooltip("비우면 플레이어 카메라")]
        [SerializeField] private Transform viewRoot;
        [Tooltip("비우면 휴머노이드 오른손 본 (없으면 플레이어 루트)")]
        [SerializeField] private Transform worldAnchor;
        private Transform handMiddle, handIndex, handLittle;
        [SerializeField] private Vector3 fallbackWorldOffset = new Vector3(0.25f, 1.25f, 0.35f);

        [Header("연출")]
        [Tooltip("전환 시 1인칭 모델이 아래에서 올라오는 거리")]
        [SerializeField] private float drawDrop = 0.25f;
        [SerializeField] private float kickRecoverSpeed = 0.8f;
        [SerializeField] private float kickPitchDegrees = 4f;
        [Tooltip("총구에 잠깐 표시할 플래시 메시 (카메라를 향한 가산 쿼드 등)")]
        [SerializeField] private GameObject muzzleFlashPrefab;
        [SerializeField] private Vector2 muzzleFlashScale = new Vector2(0.8f, 1.2f);
        [SerializeField] private Color muzzleColor = new Color(1f, 0.78f, 0.45f);
        [SerializeField] private float muzzleIntensity = 1.5f;
        [Tooltip("너무 크면 바닥(발밑)까지 비춰서 발에서 번쩍이는 것처럼 보인다")]
        [SerializeField] private float muzzleRange = 2f;
        [SerializeField] private float muzzleDuration = 0.05f;

        [Header("총알 궤적 (트레이서)")]
        [Tooltip("가산(Additive) 파티클 머티리얼. 비우면 궤적을 그리지 않는다.")]
        [SerializeField] private Material tracerMaterial;
        [Tooltip("궤적 이동 속도 (m/s). 실제 탄속보다 느려야 눈에 보인다.")]
        [Min(10f)] [SerializeField] private float tracerSpeed = 220f;
        [Tooltip("빛줄기 길이 (m)")]
        [Min(0.1f)] [SerializeField] private float tracerLength = 3f;
        [Min(0.001f)] [SerializeField] private float tracerWidth = 0.04f;
        [SerializeField] private Color tracerColor = new Color(1f, 0.75f, 0.35f);
        [Tooltip("이보다 가까운 탄착은 궤적 생략 (m)")]
        [Min(0f)] [SerializeField] private float tracerMinDistance = 1.5f;
        [Tooltip("발사 몇 발마다 궤적을 그릴지 (1 = 매 발)")]
        [Range(1, 5)] [SerializeField] private int tracerEvery = 1;
        [Range(4, 64)] [SerializeField] private int tracerPoolSize = 16;

        [Header("탄착 효과")]
        [Tooltip("벽·바닥·더미 등: 불꽃 + 먼지 파티클")]
        [SerializeField] private GameObject impactSurfacePrefab;
        [Tooltip("적·플레이어: 피 파티클 (비우면 표면 효과 사용)")]
        [SerializeField] private GameObject impactFleshPrefab;
        [Tooltip("고정 지형에 남는 탄흔 (쿼드, 앞면이 -Z)")]
        [SerializeField] private GameObject bulletHolePrefab;
        [Range(1, 32)] [SerializeField] private int impactPoolSize = 8;
        [Range(0, 128)] [SerializeField] private int bulletHolePoolSize = 32;
        [Min(1f)] [SerializeField] private float bulletHoleLifetime = 20f;
        [Tooltip("탄흔 텍스처 아틀라스 칸 수 (가로 x 세로). 생성 시 한 칸을 무작위로 고른다.")]
        [SerializeField] private Vector2Int bulletHoleAtlas = new Vector2Int(2, 2);
        [Tooltip("생성 시 무작위 크기 배율 (최소, 최대)")]
        [SerializeField] private Vector2 bulletHoleScale = new Vector2(0.75f, 1.3f);

        private PlayerWeaponLoadout loadout;
        private PlayerNetworkController controller;
        private PlayerHealth health;
        private readonly GameObject[] viewModels = new GameObject[2];
        private readonly GameObject[] worldModels = new GameObject[2];
        // 모델을 만든 무기 정의 (정비대에서 주무장을 바꾸면 다시 만든다)
        private readonly WeaponDefinition[] viewDefs = new WeaponDefinition[2];
        private readonly WeaponDefinition[] worldDefs = new WeaponDefinition[2];
        private readonly AssembledWeapon[] viewAssemblies = new AssembledWeapon[2];
        private readonly AssembledWeapon[] worldAssemblies = new AssembledWeapon[2];
        private Transform muzzleRoot;
        private Light muzzleLight;
        private GameObject muzzleFlash;
        private Transform worldScaleRoot;
        private float muzzleUntil;
        private float kick;
        private int localLayer;
        private bool ownerLayerApplied;
        private readonly System.Collections.Generic.List<BulletTracer> tracers = new System.Collections.Generic.List<BulletTracer>();
        private int tracerCounter;
        private WeaponImpactPool surfaceImpacts;
        private WeaponImpactPool fleshImpacts;
        private WeaponImpactPool bulletHoles;
        private bool destroying;
        private MaterialPropertyBlock holeBlock;
        private static readonly int BaseMapST = Shader.PropertyToID("_BaseMap_ST");
        private Camera ownerCamera;
        private float baseFov = 60f;
        private bool aimCameraApplied;

        private void Awake()
        {
            loadout = GetComponent<PlayerWeaponLoadout>();
            controller = GetComponent<PlayerNetworkController>();
            health = GetComponent<PlayerHealth>();
            localLayer = LayerMask.NameToLayer("LocalPlayerVisual");

            if (viewRoot == null)
            {
                var cam = GetComponentInChildren<Camera>(true);
                if (cam != null) viewRoot = cam.transform;
            }
            ownerCamera = GetComponentInChildren<Camera>(true);
            if (ownerCamera != null) baseFov = ownerCamera.fieldOfView;
            var animator = GetComponentInChildren<Animator>(true);
            if (animator != null && animator.isHuman)
            {
                if (worldAnchor == null) worldAnchor = animator.GetBoneTransform(HumanBodyBones.RightHand);
                handMiddle = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                handIndex = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
                handLittle = animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);
            }
        }

        private void OnEnable() => loadout.ShotFired += OnShotFired;
        private void OnDisable()
        {
            loadout.ShotFired -= OnShotFired;
            SetAllInactive();
        }

        private void OnDestroy()
        {
            destroying = true;
            surfaceImpacts?.Dispose();
            fleshImpacts?.Dispose();
            bulletHoles?.Dispose();
            foreach (var t in tracers) if (t != null) Destroy(t.gameObject);
            tracers.Clear();
            for (int i = 0; i < 2; i++)
            {
                if (viewModels[i] != null) Destroy(viewModels[i]);
                if (worldModels[i] != null) Destroy(worldModels[i]);
            }
        }

        /// <summary>현재 보이는 3인칭 총의 조립기 (부착물 마커 조회용, 없으면 null).</summary>
        public AssembledWeapon ActiveWorldAssembly
        {
            get
            {
                var model = ActiveWorldModel;
                return model != null ? worldAssemblies[(int)loadout.ActiveSlot] : null;
            }
        }

        /// <summary>오너: 현재 보이는 1인칭 총의 조립기 (없거나 숨김이면 null).</summary>
        public AssembledWeapon ActiveViewAssembly
        {
            get
            {
                if (loadout == null || !loadout.IsSpawned || loadout.Holstered) return null;
                int active = (int)loadout.ActiveSlot;
                var model = active >= 0 && active < viewModels.Length ? viewModels[active] : null;
                return model != null && model.activeInHierarchy ? viewAssemblies[active] : null;
            }
        }

        /// <summary>오너: 1인칭 모델 루트 (렌즈 계산용, 없으면 null).</summary>
        public Transform ActiveViewModel
        {
            get
            {
                var a = ActiveViewAssembly;
                return a != null ? a.transform : null;
            }
        }

        /// <summary>현재 보이는 3인칭 총 (없거나 숨김이면 null). LateUpdate 에서 손에 맞춰 정렬된다.</summary>
        public Transform ActiveWorldModel
        {
            get
            {
                if (loadout == null || !loadout.IsSpawned) return null;
                int active = (int)loadout.ActiveSlot;
                var model = active >= 0 && active < worldModels.Length ? worldModels[active] : null;
                return model != null && model.activeInHierarchy ? model.transform : null;
            }
        }

        private void LateUpdate()
        {
            bulletHoles?.Tick();
            if (!loadout.IsSpawned || (health != null && health.Dead)) { SetAllInactive(); return; }

            bool owner = loadout.IsOwner;
            bool showView = owner && controller != null && controller.GameplayInputEnabled;
            // 아이템을 손에 들면 무기 모델을 모두 숨긴다 (-1 = 표시할 무기 없음)
            int active = loadout.Holstered ? -1 : (int)loadout.ActiveSlot;

            if (owner && !ownerLayerApplied) ApplyOwnerLayer();

            var mods = loadout.Mods;
            for (int i = 0; i < 2; i++)
            {
                var def = loadout.GetDefinition((WeaponSlot)i);
                bool isActive = i == active && def != null;

                // 정비대에서 무기 자체를 바꿨으면 모델을 다시 만든다
                if (viewModels[i] != null && viewDefs[i] != def) { Destroy(viewModels[i]); viewModels[i] = null; }
                if (worldModels[i] != null && worldDefs[i] != def) { Destroy(worldModels[i]); worldModels[i] = null; }

                if (isActive && showView && viewModels[i] == null)
                {
                    viewModels[i] = CreateViewModel(def);
                    viewDefs[i] = def;
                    viewAssemblies[i] = AssembledWeapon.Attach(viewModels[i], def, ShadowCastingMode.Off);
                }
                if (viewModels[i] != null)
                {
                    viewModels[i].SetActive(isActive && showView);
                    if (isActive && mods != null && viewAssemblies[i] != null) viewAssemblies[i].Apply(mods.GetBuild((WeaponSlot)i), mods.Catalog);
                }

                if (isActive && worldModels[i] == null)
                {
                    worldModels[i] = CreateWorldModel(def);
                    worldDefs[i] = def;
                    worldAssemblies[i] = AssembledWeapon.Attach(worldModels[i], def, ShadowCastingMode.On);
                }
                if (worldModels[i] != null)
                {
                    worldModels[i].SetActive(isActive);
                    if (isActive)
                    {
                        if (mods != null && worldAssemblies[i] != null) worldAssemblies[i].Apply(mods.GetBuild((WeaponSlot)i), mods.Catalog);
                        AlignWorldModel(worldModels[i].transform, def);
                    }
                }
            }

            kick = Mathf.MoveTowards(kick, 0f, kickRecoverSpeed * Time.deltaTime);
            var activeDef = active >= 0 ? loadout.ActiveDefinition : null;
            var view = active >= 0 && active < 2 ? viewModels[active] : null;
            if (view != null && view.activeSelf && activeDef != null)
            {
                float draw = loadout.IsDrawing ? drawDrop : 0f;
                float reloadDip = loadout.IsReloading ? Mathf.Sin(loadout.ReloadProgress * Mathf.PI) * 0.12f : 0f;
                // 조준: 허리 위치 → 가늠자 위치 (부드러운 S 곡선)
                float aim = Mathf.SmoothStep(0f, 1f, loadout.AimBlend);
                Vector3 aimPos;
                Quaternion aimRot;
                var assembly = viewAssemblies[active];
                if (assembly != null && activeDef.HasAttachmentSlots)
                {
                    // 부착물(조준경·가늠자)이 바꾼 조준선에 맞춘다
                    assembly.ResolveSightLine(out Vector3 rear, out Vector3 front);
                    activeDef.GetAimPose(rear, front, out aimPos, out aimRot);
                }
                else activeDef.GetAimPose(out aimPos, out aimRot);
                Vector3 basePos = Vector3.Lerp(activeDef.ViewOffset, aimPos, aim);
                Quaternion baseRot = Quaternion.Slerp(activeDef.ViewRotation, aimRot, aim);
                view.transform.localPosition = basePos
                    + Vector3.down * (draw + reloadDip)
                    + Vector3.back * kick;
                float kickRatio = activeDef.ViewKick > 0f ? kick / activeDef.ViewKick : 0f;
                view.transform.localRotation = baseRot
                    * Quaternion.Euler(-kickPitchDegrees * kickRatio * Mathf.Lerp(1f, activeDef.AimKickMultiplier, aim) - reloadDip * 120f, 0f, 0f);
            }

            ApplyAimCamera(showView && activeDef != null ? loadout.ActiveStats : null);

            if (muzzleRoot != null && muzzleRoot.gameObject.activeSelf && Time.time >= muzzleUntil) muzzleRoot.gameObject.SetActive(false);
        }

        /// <summary>
        /// 오너 카메라 조준 연출: 시야각 확대 + 확대 비율 × 설정 감도만큼 시점 감도 감소.
        /// def == null 이면 기본값으로 되돌린다.
        /// </summary>
        private void ApplyAimCamera(WeaponEffectiveStats stats)
        {
            float blend = stats != null && stats.Definition != null ? Mathf.SmoothStep(0f, 1f, loadout.AimBlend) : 0f;
            if (blend <= 0f)
            {
                ResetAimCamera();
                return;
            }
            float fov = Mathf.Lerp(baseFov, stats.AimFov, blend);
            if (ownerCamera != null) ownerCamera.fieldOfView = fov;
            if (controller != null)
            {
                // 화면이 확대된 만큼 같은 손 움직임에 같은 화면상 거리로 움직이도록 tan 비율로 보정.
                // 배율 조준경은 렌즈 안이 magnification 배 더 확대되어 보이므로 그만큼 더 낮춘다.
                float zoomRatio = Mathf.Tan(stats.AimFov * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(baseFov * 0.5f * Mathf.Deg2Rad)
                                  / Mathf.Max(1f, stats.Magnification);
                float aimSensitivity = zoomRatio * OskarMike.Core.GameSettings.AimSensitivity;
                controller.LookSensitivityMultiplier = Mathf.Lerp(1f, aimSensitivity, blend);
            }
            aimCameraApplied = true;
        }

        private void ResetAimCamera()
        {
            if (!aimCameraApplied) return;
            if (ownerCamera != null) ownerCamera.fieldOfView = baseFov;
            if (controller != null) controller.LookSensitivityMultiplier = 1f;
            aimCameraApplied = false;
        }

        /// <summary>
        /// 3인칭 총: 위치는 손(애니메이션)을 따라가고, 방향은 손 회전과 무관하게 몸 정면 기준으로 맞춘다.
        /// (Animator 갱신 이후인 LateUpdate 에서 호출)
        /// </summary>
        private void AlignWorldModel(Transform model, WeaponDefinition def)
        {
            if (worldAnchor == null) return;
            if (def.UseHandGrip && TryGetHandFrame(out Quaternion hand))
            {
                model.SetPositionAndRotation(worldAnchor.position + hand * def.HandGripOffset, hand * def.HandGripRotation);
                return;
            }
            Quaternion body = transform.rotation;
            model.SetPositionAndRotation(worldAnchor.position + body * def.WorldOffset, body * def.WorldRotation);
        }

        /// <summary>
        /// 리그(본 로컬 축)에 무관한 손 프레임: +Z = 손목→중지 뿌리, +Y = 손바닥 법선(검지·소지 뿌리 기준).
        /// 무기 애니메이션 FBX 에서 측정한 HandGripOffset/Rotation 을 다른 휴머노이드 모델에 그대로 쓰기 위함.
        /// </summary>
        private bool TryGetHandFrame(out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            if (handMiddle == null || handIndex == null || handLittle == null) return false;
            Vector3 along = handMiddle.position - worldAnchor.position;
            Vector3 side = handIndex.position - handLittle.position;
            if (along.sqrMagnitude < 1e-8f || side.sqrMagnitude < 1e-8f) return false;
            rotation = Quaternion.LookRotation(along, Vector3.Cross(along.normalized, side.normalized));
            return true;
        }

        private void OnShotFired(bool localPrediction, ShotImpact impact)
        {
            var def = loadout.ActiveDefinition;
            if (def == null) return;
            int active = (int)loadout.ActiveSlot;
            if (localPrediction) kick = def.ViewKick * Mathf.Lerp(1f, def.AimKickMultiplier, loadout.AimBlend);

            // 오너는 1인칭 총구, 원격은 3인칭 총구에서 플래시 + 궤적. 탄착 효과는 궤적이 도착할 때 재생.
            GameObject model = loadout.IsOwner ? viewModels[active] : worldModels[active];
            var assembly = loadout.IsOwner ? viewAssemblies[active] : worldAssemblies[active];
            bool tracerLaunched = false;
            if (model != null)
            {
                Vector3 local = loadout.IsOwner ? def.ViewMuzzle : def.WorldMuzzle;
                // 소염기·소음기 부착물이 총구 위치를 바꿀 수 있다
                if (assembly != null && assembly.TryGetMuzzle(out Vector3 attachmentMuzzle)) local = attachmentMuzzle;
                Flash(model.transform, local);
                tracerLaunched = LaunchTracer(model.transform.TransformPoint(local), impact);
            }
            if (!tracerLaunched) PlayImpact(impact);
        }

        /// <returns>궤적을 띄웠으면 true (탄착 효과는 도착 시 재생)</returns>
        private bool LaunchTracer(Vector3 from, ShotImpact impact)
        {
            if (tracerMaterial == null) return false;
            tracerCounter++;
            if (tracerEvery > 1 && tracerCounter % tracerEvery != 0) return false;
            if ((impact.Point - from).sqrMagnitude < tracerMinDistance * tracerMinDistance) return false;

            BulletTracer tracer = null;
            foreach (var t in tracers) if (t != null && !t.Busy) { tracer = t; break; }
            if (tracer == null)
            {
                if (tracers.Count >= tracerPoolSize) return false; // 풀이 가득 차면 이번 궤적은 생략
                tracer = BulletTracer.Create(tracerMaterial);
                tracers.Add(tracer);
            }
            tracer.Launch(from, impact.Point, tracerSpeed, tracerLength, tracerWidth, tracerColor, () => PlayImpact(impact));
            return true;
        }

        private void PlayImpact(ShotImpact impact)
        {
            if (destroying || this == null || impact.Kind == ImpactKind.None) return;
            Vector3 normal = impact.Normal.sqrMagnitude > 0.0001f ? impact.Normal.normalized : Vector3.up;

            // 파티클은 +Z 로 분출 → 표면 바깥(법선) 방향
            Quaternion outward = Quaternion.LookRotation(normal);
            WeaponImpactPool pool = impact.Kind == ImpactKind.Flesh ? FleshImpacts() : SurfaceImpacts();
            if (pool != null && pool.IsValid) pool.Spawn(impact.Point + normal * 0.01f, outward);

            if (impact.Kind == ImpactKind.Surface && bulletHolePrefab != null && bulletHolePoolSize > 0)
            {
                bulletHoles ??= new WeaponImpactPool(bulletHolePrefab, bulletHolePoolSize, bulletHoleLifetime);
                // 쿼드 앞면(-Z)이 법선을 향하도록 + 무작위 회전
                Quaternion face = Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                // 겹친 탄흔끼리 깜빡이지 않도록 표면에서 띄우는 거리도 조금씩 다르게
                var hole = bulletHoles.Spawn(impact.Point + normal * Random.Range(0.003f, 0.006f), face);
                if (hole != null) VaryBulletHole(hole);
            }
        }

        /// <summary>탄흔마다 아틀라스 칸(모양)과 크기를 무작위로 바꾼다.</summary>
        private void VaryBulletHole(GameObject hole)
        {
            hole.transform.localScale = Vector3.one * Random.Range(bulletHoleScale.x, bulletHoleScale.y);

            int cols = Mathf.Max(1, bulletHoleAtlas.x), rows = Mathf.Max(1, bulletHoleAtlas.y);
            if (cols * rows <= 1) return;
            int cell = Random.Range(0, cols * rows);
            var st = new Vector4(1f / cols, 1f / rows, (cell % cols) / (float)cols, (cell / cols) / (float)rows);
            holeBlock ??= new MaterialPropertyBlock();
            foreach (var r in hole.GetComponentsInChildren<Renderer>())
            {
                r.GetPropertyBlock(holeBlock);
                holeBlock.SetVector(BaseMapST, st);
                r.SetPropertyBlock(holeBlock);
            }
        }

        private WeaponImpactPool SurfaceImpacts()
        {
            if (impactSurfacePrefab == null) return null;
            return surfaceImpacts ??= new WeaponImpactPool(impactSurfacePrefab, impactPoolSize);
        }

        private WeaponImpactPool FleshImpacts()
        {
            if (impactFleshPrefab == null) return SurfaceImpacts();
            return fleshImpacts ??= new WeaponImpactPool(impactFleshPrefab, impactPoolSize);
        }

        private void Flash(Transform parent, Vector3 localPosition)
        {
            if (muzzleRoot == null)
            {
                muzzleRoot = new GameObject("머즐 플래시").transform;
                muzzleLight = muzzleRoot.gameObject.AddComponent<Light>();
                muzzleLight.type = LightType.Point;
                muzzleLight.shadows = LightShadows.None;
                if (muzzleFlashPrefab != null)
                {
                    muzzleFlash = Instantiate(muzzleFlashPrefab, muzzleRoot, false);
                    Strip(muzzleFlash, ShadowCastingMode.Off);
                }
            }
            muzzleRoot.SetParent(parent, false);
            muzzleRoot.localPosition = localPosition;
            muzzleRoot.localRotation = Quaternion.identity;
            muzzleRoot.localScale = Vector3.one;
            muzzleRoot.gameObject.layer = parent.gameObject.layer;
            if (muzzleFlash != null)
            {
                SetLayer(muzzleFlash, parent.gameObject.layer);
                muzzleFlash.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                muzzleFlash.transform.localScale = Vector3.one * Random.Range(muzzleFlashScale.x, muzzleFlashScale.y);
            }
            muzzleLight.color = muzzleColor;
            muzzleLight.intensity = muzzleIntensity;
            muzzleLight.range = muzzleRange;
            muzzleRoot.gameObject.SetActive(true);
            muzzleUntil = Time.time + muzzleDuration;
        }

        private GameObject CreateViewModel(WeaponDefinition def)
        {
            if (def.ViewModelPrefab == null || viewRoot == null) return null;
            var go = Instantiate(def.ViewModelPrefab, viewRoot, false);
            go.name = def.DisplayName + " (1인칭)";
            go.transform.localPosition = def.ViewOffset;
            go.transform.localRotation = def.ViewRotation;
            Strip(go, ShadowCastingMode.Off);
            return go;
        }

        private GameObject CreateWorldModel(WeaponDefinition def)
        {
            if (def.WorldModelPrefab == null) return null;
            Transform parent = worldAnchor != null ? WorldScaleRoot() : transform;
            var go = Instantiate(def.WorldModelPrefab, parent, false);
            go.name = def.DisplayName + " (3인칭)";
            go.transform.localPosition = worldAnchor != null ? def.WorldOffset : fallbackWorldOffset;
            go.transform.localRotation = def.WorldRotation;
            Strip(go, ShadowCastingMode.On);
            if (loadout.IsOwner && localLayer >= 0) SetLayer(go, localLayer);
            return go;
        }

        /// <summary>
        /// 리그 본에 큰 스케일(예: FBX 0.01 단위 → 손 본 lossyScale 100)이 걸려 있어도
        /// 무기가 실제 미터 크기로 보이도록 스케일을 상쇄하는 중간 노드.
        /// </summary>
        private Transform WorldScaleRoot()
        {
            if (worldScaleRoot != null) return worldScaleRoot;
            worldScaleRoot = new GameObject("무기 손 기준").transform;
            worldScaleRoot.SetParent(worldAnchor, false);
            Vector3 s = worldAnchor.lossyScale;
            worldScaleRoot.localScale = new Vector3(SafeInverse(s.x), SafeInverse(s.y), SafeInverse(s.z));
            return worldScaleRoot;
        }

        private static float SafeInverse(float v) => Mathf.Abs(v) > 0.0001f ? 1f / v : 1f;

        private void ApplyOwnerLayer()
        {
            ownerLayerApplied = true;
            if (localLayer < 0) return;
            foreach (var model in worldModels) if (model != null) SetLayer(model, localLayer);
        }

        private static void Strip(GameObject go, ShadowCastingMode shadows)
        {
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = shadows;
        }

        private static void SetLayer(GameObject go, int layer)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        private void SetAllInactive()
        {
            ResetAimCamera();
            for (int i = 0; i < 2; i++)
            {
                if (viewModels[i] != null) viewModels[i].SetActive(false);
                if (worldModels[i] != null) worldModels[i].SetActive(false);
            }
            if (muzzleRoot != null) muzzleRoot.gameObject.SetActive(false);
        }
    }
}
