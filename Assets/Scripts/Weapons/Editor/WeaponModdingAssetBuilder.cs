using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace OskarMike.Weapons.EditorTools
{
    /// <summary>
    /// 무기 모딩 에셋 일괄 생성 (다시 실행하면 덮어씀). 메뉴: Tools/OSCAR-MIKE/Build Weapon Modding Assets
    ///
    /// 좌표 규약 — "리시버 프레임": AR-15 계열 하부 리시버 원점, +Z 총구, +Y 위, 단위 m.
    ///   두 FBX(Colt m4a1, calimator set)는 같은 제작자라 하부 리시버 원점·스케일(0.104601)이 같다 (방아쇠·멈치 위치 차 &lt; 1 mm).
    ///   - 부착물 프리팹 루트 = 리시버 프레임. 자식 Model(회전 0,90,0, 스케일 0.104601) 아래에 FBX 파츠가 리시버 기준 로컬 포즈로 들어간다.
    ///   - 소총 프리팹의 Mount_* = 그 소총의 리시버 원점(= 자식 Model 위치), 항등 회전.
    ///   → 어느 AR-15 소총의 Mount 에든 로컬 0/항등으로 붙이면 제자리에 놓인다 (개머리판·손잡이·탄창·조준경 교차 장착).
    ///   Primary_URGI 의 Model 위치를 Primary_M4A1 과 같게 두어 두 소총의 루트 좌표가 같다 → 손 그립·조준 값 공유.
    ///
    /// 만드는 것:
    ///   - Primary_URGI.prefab (개머리판·손잡이 제외, Mount_* 포함), Primary_M4A1.prefab 수정(개머리판·손잡이·캐리핸들·탄창 노드 비활성 + Mount_*)
    ///   - Attachments/*.prefab (URG-I 세트 8종 + 개머리판·손잡이 2종 + M4A1 파츠 4종) + 조준 마커·렌즈·레드닷
    ///   - Attachments/Definitions/Att_*.asset, AttachmentCatalog.asset, Weapon_URGI.asset, 두 소총의 슬롯 설정
    ///   - Player.prefab 에 PlayerWeaponMods(카탈로그)·ScopeLensView 추가
    /// </summary>
    public static class WeaponModdingAssetBuilder
    {
        private const string SetFbx = "Assets/Models/Weapons/calimator set.fbx";
        private const string M4Fbx = "Assets/Models/Weapons/Colt m4a1.fbx";
        private const string SetMaterialFolder = "Assets/Models/Weapons/calimator materilal";
        private const string PrimaryFolder = "Assets/Prefabs/Weapons/Primary";
        private const string UrgiPath = PrimaryFolder + "/Primary_URGI.prefab";
        private const string M4Path = PrimaryFolder + "/Primary_M4A1.prefab";
        private const string M4DefPath = PrimaryFolder + "/Weapon_M4A1.asset";
        private const string UrgiDefPath = PrimaryFolder + "/Weapon_URGI.asset";
        private const string AttFolder = "Assets/Prefabs/Weapons/Attachments";
        private const string DefFolder = AttFolder + "/Definitions";
        private const string MatFolder = AttFolder + "/Materials";
        private const string CatalogPath = AttFolder + "/AttachmentCatalog.asset";
        private const string PlayerPath = "Assets/Prefabs/Player.prefab";
        private const string SoftDotPath = "Assets/Prefabs/Weapons/FX/T_SoftDot.png";

        private const float ModelScale = 0.104601f;
        private static readonly Vector3 ModelEuler = new Vector3(0f, 90f, 0f);
        // Primary_M4A1 의 Model(리시버 원점) 위치 = 두 소총 공통 리시버 프레임 원점 (루트 기준)
        private static readonly Vector3 ReceiverOrigin = new Vector3(-0.00293f, 0.03648f, 0.01096f);

        private const string LowerA = "urgi_lower_receiver";
        private const string LowerB = "urgi_lower_receiver_001";

        private static readonly string[] UrgiBody =
        {
            "urgi_lower_receiver", "urgi_upper_receiver", "urgi_14_5in_barrel", "urgi_handguard", "urgi_flash_hider",
            "urgi_selector", "urgi_trigga", "urgi_bolt_carrier", "urgi_charging_handle", "urgi_dust_cover",
            "urgi_mag_release", "urgi_bolt_release",
        };

        // M4A1 에서 떼어 부착물로 만드는 노드
        private const string M4Stock = "m4a1 stock", M4Grip = "m4a1 grip", M4Carry = "m4a1 carry handle", M4Mag = "ar15 30rnd mag empty (steel)";

        private enum Extra { None, IronRear, IronFront, RedDot, Scope, CarryHandle }

        private sealed class PartSpec
        {
            public string Prefab, Id, Name, Desc;
            public string Fbx, Node, Lower;     // Lower: 리시버 원점 노드 (null = FBX 원점)
            public WeaponAttachmentSlot Slot;
            public string[] Tags;
            public WeaponAttachmentSlot[] Blocks = Array.Empty<WeaponAttachmentSlot>();
            public WeaponStatModifiers Mods = WeaponStatModifiers.Identity;
            public Extra Extra;
        }

        private static readonly Regex DupSuffix = new Regex(@"\.\d{3}$");

        [MenuItem("Tools/OSCAR-MIKE/Build Weapon Modding Assets")]
        public static void BuildMenu() => Debug.Log(Build());

        public static string Build()
        {
            var log = new StringBuilder("[WeaponModding] ");
            var set = AssetDatabase.LoadAssetAtPath<GameObject>(SetFbx);
            var m4 = AssetDatabase.LoadAssetAtPath<GameObject>(M4Fbx);
            if (set == null || m4 == null) return log.Append("FBX 없음").ToString();
            EnsureFolder(DefFolder);
            EnsureFolder(MatFolder);

            var setNodes = Children(set);
            var m4Nodes = Children(m4);
            var canonical = LoadCanonicalMaterials();
            var glass = EnsureOpticMaterial(MatFolder + "/M_OpticGlass.mat", null, new Color(0.55f, 0.75f, 0.85f, 0.12f), 5, 10);
            var redDot = EnsureOpticMaterial(MatFolder + "/M_RedDot.mat", AssetDatabase.LoadAssetAtPath<Texture2D>(SoftDotPath), new Color(4f, 0.15f, 0.1f, 1f), 1, 1);
            var lens = EnsureLensMaterial();

            var specs = Specs();
            var defs = new Dictionary<string, WeaponAttachmentDefinition>();

            // ---- 부착물 프리팹 + 정의 ----
            foreach (var spec in specs)
            {
                var nodes = spec.Fbx == SetFbx ? setNodes : m4Nodes;
                if (!nodes.TryGetValue(spec.Node, out var src)) { log.Append("누락 ").Append(spec.Node).Append(", "); continue; }
                Vector3 origin = spec.Lower != null && nodes.TryGetValue(spec.Lower, out var lower) ? lower.localPosition : Vector3.zero;

                var root = new GameObject(spec.Prefab);
                try
                {
                    var model = CreateModel(root.transform, Vector3.zero);
                    var part = CopyPart(src, model, origin, spec.Fbx == SetFbx ? canonical : null, glass);
                    AddExtras(spec, root.transform, part, redDot, lens, log);
                    var prefab = PrefabUtility.SaveAsPrefabAsset(root, AttFolder + "/" + spec.Prefab + ".prefab");
                    defs[spec.Prefab] = SaveDefinition(spec, prefab);
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            log.Append("부착물 ").Append(defs.Count).Append("개 | ");

            // ---- 소총 ----
            BuildUrgi(setNodes, canonical, glass, log);
            ModifyM4(log);

            // ---- 카탈로그 + 무기 정의 ----
            var catalog = AssetDatabase.LoadAssetAtPath<WeaponAttachmentCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<WeaponAttachmentCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            foreach (var spec in specs) if (defs.TryGetValue(spec.Prefab, out var d)) catalog.EditorRegister(d);

            var m4Def = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(M4DefPath);
            var urgiDef = EnsureUrgiDefinition(m4Def);
            ConfigureSlots(m4Def, new[]
            {
                Slot(WeaponAttachmentSlot.Optic, "Mount_Optic", new[] { "AR15_Optic" }, null, true),
                Slot(WeaponAttachmentSlot.RearSight, "Mount_RearSight", new[] { "M4A1_CarryHandle" }, defs.Get("CarryHandle_M4A1"), true),
                Slot(WeaponAttachmentSlot.Stock, "Mount_Stock", new[] { "AR15_Stock" }, defs.Get("Stock_M4A1"), true),
                Slot(WeaponAttachmentSlot.PistolGrip, "Mount_PistolGrip", new[] { "AR15_Grip" }, defs.Get("Grip_M4A1"), false),
                Slot(WeaponAttachmentSlot.Magazine, "Mount_Magazine", new[] { "STANAG_Mag" }, defs.Get("Mag_M4A1Steel"), false),
            });
            ConfigureSlots(urgiDef, new[]
            {
                Slot(WeaponAttachmentSlot.Optic, "Mount_Optic", new[] { "AR15_Optic" }, defs.Get("Optic_Holosun510C"), false),
                Slot(WeaponAttachmentSlot.RearSight, "Mount_RearSight", new[] { "URGI_RearSight" }, defs.Get("Sight_URGI_Rear"), true),
                Slot(WeaponAttachmentSlot.FrontSight, "Mount_FrontSight", new[] { "URGI_FrontSight" }, defs.Get("Sight_URGI_Front"), true),
                Slot(WeaponAttachmentSlot.Foregrip, "Mount_Foregrip", new[] { "URGI_RailSide" }, null, true),
                Slot(WeaponAttachmentSlot.TacticalTop, "Mount_TacticalTop", new[] { "URGI_RailTop" }, null, true),
                Slot(WeaponAttachmentSlot.TacticalSide, "Mount_TacticalSide", new[] { "URGI_RailSide" }, null, true),
                Slot(WeaponAttachmentSlot.Stock, "Mount_Stock", new[] { "AR15_Stock" }, defs.Get("Stock_URGI"), true),
                Slot(WeaponAttachmentSlot.PistolGrip, "Mount_PistolGrip", new[] { "AR15_Grip" }, defs.Get("Grip_URGI"), false),
                Slot(WeaponAttachmentSlot.Magazine, "Mount_Magazine", new[] { "STANAG_Mag" }, defs.Get("Mag_PMAG30"), false),
            });
            catalog.EditorRegisterWeapon(m4Def);
            catalog.EditorRegisterWeapon(urgiDef);
            EditorUtility.SetDirty(catalog);

            WirePlayer(catalog, log);
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        private static WeaponAttachmentDefinition Get(this Dictionary<string, WeaponAttachmentDefinition> defs, string key) =>
            defs.TryGetValue(key, out var d) ? d : null;

        // ══════════════════════════════════════════════════
        // 부착물 목록 (새 FBX 부착물은 여기에 한 줄 추가)
        // ══════════════════════════════════════════════════

        private static List<PartSpec> Specs()
        {
            var list = new List<PartSpec>();
            PartSpec Add(string prefab, string id, string name, string fbx, string node, string lower, WeaponAttachmentSlot slot, string[] tags, string desc)
            {
                var s = new PartSpec { Prefab = prefab, Id = id, Name = name, Fbx = fbx, Node = node, Lower = lower, Slot = slot, Tags = tags, Desc = desc };
                list.Add(s);
                return s;
            }
            WeaponStatModifiers M(Func<WeaponStatModifiers, WeaponStatModifiers> f) => f(WeaponStatModifiers.Identity);

            // 조준경 (상부 레일, 두 소총 공용)
            var holo = Add("Optic_Holosun510C", "optic_holosun510c", "Holosun 510C", SetFbx, "holosun_510c", LowerA, WeaponAttachmentSlot.Optic, new[] { "AR15_Optic" },
                "오픈형 레드닷. 시야가 넓고 조준이 빠르다.");
            holo.Extra = Extra.RedDot;
            holo.Mods = M(m => { m.aimTime = 0.95f; m.aimSpread = 0.9f; return m; });

            var elcan = Add("Optic_ElcanSpecterDR", "optic_elcan_specterdr", "ELCAN Specter DR (4x)", SetFbx, "elcan_specter_dr_001", LowerB, WeaponAttachmentSlot.Optic, new[] { "AR15_Optic" },
                "4배율 조준경. 원거리에 강하지만 조준이 느리고 무겁다. 가늠자와 함께 쓸 수 없다.");
            elcan.Extra = Extra.Scope;
            elcan.Blocks = new[] { WeaponAttachmentSlot.RearSight };
            elcan.Mods = M(m => { m.aimTime = 1.35f; m.aimMoveSpeed = 0.9f; m.drawTime = 1.1f; m.aimSpread = 0.75f; m.magnification = 4f; m.aimFov = 55f; return m; });

            // URG-I 접이식 예비 가늠자/가늠쇠 — 세트 모델이 접힌 상태라 조준선으로 쓰지 않는다 (조준은 조준경 필수).
            // 펼친 모델을 구하면 Extra.IronRear/IronFront 로 바꾸면 마커가 생기고 URG-I 조준경 슬롯을 비울 수 있게 하면 된다.
            Add("Sight_URGI_Rear", "sight_urgi_rear", "URG-I 예비 가늠자 (접힘)", SetFbx, "urgi_rear_sight", LowerA, WeaponAttachmentSlot.RearSight, new[] { "URGI_RearSight" },
                "접어 둔 예비 가늠자. 외형용.");
            Add("Sight_URGI_Front", "sight_urgi_front", "URG-I 예비 가늠쇠 (접힘)", SetFbx, "urgi_front_sight", LowerA, WeaponAttachmentSlot.FrontSight, new[] { "URGI_FrontSight" },
                "접어 둔 예비 가늠쇠. 외형용.");

            // 전술 장비 (URG-I 레일)
            Add("Laser_PEQ15", "laser_peq15", "AN/PEQ-15", SetFbx, "anpeq15", LowerA, WeaponAttachmentSlot.TacticalTop, new[] { "URGI_RailTop" },
                "조준 레이저. 지향 사격 퍼짐 감소.").Mods = M(m => { m.hipSpread = 0.8f; return m; });
            Add("Light_X400U", "light_x400u", "SureFire X400U", SetFbx, "Surefire_X400u_008", LowerA, WeaponAttachmentSlot.TacticalSide, new[] { "URGI_RailSide" },
                "라이트 + 레이저. 지향 사격 퍼짐 약간 감소, 조금 무겁다.").Mods = M(m => { m.hipSpread = 0.88f; m.aimTime = 1.04f; return m; });
            Add("Rail_MagpulRVG", "foregrip_magpul_rvg", "Magpul RVG", SetFbx, "magpul_rvg_001", LowerA, WeaponAttachmentSlot.Foregrip, new[] { "URGI_RailSide" },
                "짧은 레일 손잡이. 좌우 반동 감소.").Mods = M(m => { m.recoilYaw = 0.88f; m.recoilRecovery = 1.05f; return m; });

            // 리시버 파츠 (AR-15 공용)
            Add("Stock_URGI", "stock_urgi", "URG-I 개머리판", SetFbx, "urgi_stock", LowerA, WeaponAttachmentSlot.Stock, new[] { "AR15_Stock" },
                "고정형에 가까운 견착. 상하 반동 감소.").Mods = M(m => { m.recoilPitch = 0.9f; m.recoilRecovery = 1.1f; m.aimTime = 1.03f; return m; });
            Add("Stock_M4A1", "stock_m4a1", "M4A1 신축 개머리판", M4Fbx, M4Stock, null, WeaponAttachmentSlot.Stock, new[] { "AR15_Stock" },
                "표준 신축형 개머리판.");
            Add("Grip_URGI", "grip_urgi", "URG-I 손잡이", SetFbx, "urgi_pistol_grip", LowerA, WeaponAttachmentSlot.PistolGrip, new[] { "AR15_Grip" },
                "각도가 선 손잡이. 조준이 조금 빠르다.").Mods = M(m => { m.aimTime = 0.95f; m.drawTime = 0.95f; return m; });
            Add("Grip_M4A1", "grip_m4a1", "M4A1 손잡이", M4Fbx, M4Grip, null, WeaponAttachmentSlot.PistolGrip, new[] { "AR15_Grip" },
                "표준 A2 손잡이.");
            Add("Mag_PMAG30", "mag_pmag30", "PMAG 30발", SetFbx, "_55645_ar15_30rnd_mag_empty__pmag_", LowerA, WeaponAttachmentSlot.Magazine, new[] { "STANAG_Mag" },
                "폴리머 탄창. 가벼워 재장전이 조금 빠르다.").Mods = M(m => { m.reloadTime = 0.93f; return m; });
            Add("Mag_M4A1Steel", "mag_steel30", "강철 탄창 30발", M4Fbx, M4Mag, null, WeaponAttachmentSlot.Magazine, new[] { "STANAG_Mag" },
                "표준 강철 탄창.");
            var carry = Add("CarryHandle_M4A1", "carryhandle_m4a1", "M4A1 캐리핸들", M4Fbx, M4Carry, null, WeaponAttachmentSlot.RearSight, new[] { "M4A1_CarryHandle" },
                "가늠자 일체형 손잡이. 장착 중에는 조준경을 달 수 없다.");
            carry.Extra = Extra.CarryHandle;
            carry.Blocks = new[] { WeaponAttachmentSlot.Optic };
            return list;
        }

        // ══════════════════════════════════════════════════
        // 조준 마커 등
        // ══════════════════════════════════════════════════

        private static void AddExtras(PartSpec spec, Transform root, Transform part, Material redDot, Material lensMat, StringBuilder log)
        {
            switch (spec.Extra)
            {
                case Extra.IronRear:
                {
                    // AR-15 접이식 가늠자 구멍 높이 = 캐리핸들 가늠자와 같은 A2 높이 (M4A1 측정값: 꼭대기 5.5 mm 아래)
                    Bounds b = part.GetComponent<Renderer>().bounds;
                    // 가로는 총열 중심선(리시버 프레임 x = 0): 가늠자 메시는 조절 노브 때문에 좌우 비대칭이다
                    Marker(root, WeaponPointKind.SightRear, new Vector3(0f, b.max.y - 0.0055f, b.center.z));
                    break;
                }
                case Extra.IronFront:
                {
                    Bounds b = part.GetComponent<Renderer>().bounds;
                    Marker(root, WeaponPointKind.SightFront, new Vector3(0f, b.max.y - 0.004f, b.center.z));
                    break;
                }
                case Extra.CarryHandle:
                {
                    // Weapon_M4A1 sightRear(루트 기준)를 리시버 프레임으로
                    var def = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(M4DefPath);
                    if (def != null) Marker(root, WeaponPointKind.SightRear, def.SightRear - ReceiverOrigin);
                    break;
                }
                case Extra.RedDot:
                {
                    if (!TryGlassBounds(part, out Bounds g)) { log.Append("유리 없음 ").Append(spec.Prefab).Append(", "); break; }
                    Marker(root, WeaponPointKind.SightRear, g.center);
                    Marker(root, WeaponPointKind.SightFront, g.center + Vector3.forward * 0.05f);
                    var dot = Quad(root, "레드닷", redDot);
                    dot.localPosition = g.center + Vector3.forward * 0.001f;
                    dot.localScale = Vector3.one * 0.0035f;
                    break;
                }
                case Extra.Scope:
                {
                    if (!TryGlassBounds(part, out Bounds g)) { log.Append("유리 없음 ").Append(spec.Prefab).Append(", "); break; }
                    Vector3 axis = new Vector3(g.center.x, g.center.y, 0f);
                    Marker(root, WeaponPointKind.SightRear, new Vector3(axis.x, axis.y, g.min.z));
                    Marker(root, WeaponPointKind.SightFront, new Vector3(axis.x, axis.y, g.max.z));

                    // 접안 렌즈: ScopeLensShape 로 모양을 인스펙터에서 편집 (기본 = 팔각형, 크기 = 모델 유리 뒤쪽 면 크기).
                    // 모델 유리에서 잘라 낸 형상도 "모델 형상" 모드용으로 저장해 둔다. 이전에 편집한 값은 다시 빌드해도 유지.
                    var modelShape = OcularLensMesh(part, g, spec.Prefab, out float modelHalf);
                    var lensGo = new GameObject("접안 렌즈");
                    lensGo.transform.SetParent(root, false);
                    lensGo.transform.localPosition = new Vector3(axis.x, axis.y, g.min.z - 0.0015f);
                    lensGo.AddComponent<MeshFilter>();
                    var lensRenderer = lensGo.AddComponent<MeshRenderer>();
                    lensRenderer.sharedMaterial = lensMat;
                    lensRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    lensRenderer.receiveShadows = false;
                    lensGo.AddComponent<WeaponPointMarker>().kind = WeaponPointKind.ScopeLens;
                    var shape = lensGo.AddComponent<ScopeLensShape>();
                    shape.modelShape = modelShape;
                    shape.lensMesh = LensMeshAsset(spec.Prefab);
                    if (!RestoreLensShape(spec.Prefab, shape))
                    {
                        shape.mode = ScopeLensShape.ShapeMode.Polygon;
                        shape.sides = 8;
                        shape.rotation = 0f;   // 꼭짓점이 상하좌우 (ELCAN 접안부와 같은 방향)
                        shape.radius = modelShape != null ? modelHalf : Mathf.Min(g.size.x, g.size.y) * 0.35f;
                    }
                    shape.Rebuild();
                    EditorUtility.SetDirty(shape.lensMesh);
                    log.Append(spec.Prefab).Append(" 접안 렌즈 ").Append(shape.mode == ScopeLensShape.ShapeMode.Polygon ? shape.sides + "각형 " : "모델 형상 ")
                       .Append((shape.HalfSize * 2000f).ToString("F1")).Append("mm, ");
                    break;
                }
            }
        }

        private static void Marker(Transform root, WeaponPointKind kind, Vector3 local)
        {
            var go = new GameObject(kind.ToString());
            go.transform.SetParent(root, false);
            go.transform.localPosition = local;
            go.AddComponent<WeaponPointMarker>().kind = kind;
        }

        private static Transform Quad(Transform root, string name, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(root, false);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        /// <summary>파츠의 유리 서브메시 경계 (루트 = 월드 원점 기준이므로 월드 = 리시버 프레임).</summary>
        private static bool TryGlassBounds(Transform part, out Bounds bounds)
        {
            bounds = default;
            var mf = part.GetComponent<MeshFilter>();
            var mr = part.GetComponent<MeshRenderer>();
            if (mf == null || mf.sharedMesh == null) return false;
            var mesh = mf.sharedMesh;
            var mats = mr.sharedMaterials;
            for (int i = 0; i < mesh.subMeshCount && i < mats.Length; i++)
            {
                if (mats[i] == null || !Normalize(mats[i].name).StartsWith("glass") && !mats[i].name.StartsWith("M_OpticGlass")) continue;
                Bounds local = mesh.GetSubMesh(i).bounds;
                bounds = TransformBounds(part, local);
                return true;
            }
            return false;
        }

        /// <summary>
        /// 유리 서브메시에서 가장 뒤쪽 면들(시선 방향을 향한 삼각형, 맨 뒤 6 mm 안)만 골라 렌즈 메시 에셋을 만든다.
        /// 꼭짓점은 렌즈 오브젝트 로컬(축 중심, z 평탄화), 앞면은 -Z(눈 쪽). 읽기 불가 메시도 AcquireReadOnlyMeshData 로 읽는다.
        /// </summary>
        private static Mesh OcularLensMesh(Transform part, Bounds glass, string prefabName, out float halfSize)
        {
            halfSize = 0f;
            var mf = part.GetComponent<MeshFilter>();
            var mats = part.GetComponent<MeshRenderer>().sharedMaterials;
            var source = mf.sharedMesh;
            int sub = -1;
            for (int i = 0; i < source.subMeshCount && i < mats.Length; i++)
                if (mats[i] != null && mats[i].name.StartsWith("M_OpticGlass")) { sub = i; break; }
            if (sub < 0) return null;

            var verts = new List<Vector3>();
            var tris = new List<int>();
            var center = new Vector2(glass.center.x, glass.center.y);
            float extent = 0f;
            using (var data = Mesh.AcquireReadOnlyMeshData(source))
            {
                var md = data[0];
                var positions = new Unity.Collections.NativeArray<Vector3>(md.vertexCount, Unity.Collections.Allocator.Temp);
                var indices = new Unity.Collections.NativeArray<int>(md.GetSubMesh(sub).indexCount, Unity.Collections.Allocator.Temp);
                md.GetVertices(positions);
                md.GetIndices(indices, sub);
                var map = new Dictionary<int, int>();
                for (int t = 0; t + 2 < indices.Length; t += 3)
                {
                    Vector3 a = part.TransformPoint(positions[indices[t]]);
                    Vector3 b = part.TransformPoint(positions[indices[t + 1]]);
                    Vector3 c = part.TransformPoint(positions[indices[t + 2]]);
                    Vector3 n = Vector3.Cross(b - a, c - a);
                    if (n.sqrMagnitude < 1e-14f || Mathf.Abs(n.normalized.z) < 0.7f) continue;
                    // 맨 뒤 6 mm: 볼록한 접안면(0~2 mm) + 그 둘레 유리 테(5 mm, 더 넓음)까지 — 평면으로 눌러 하나의 렌즈로
                    if ((a.z + b.z + c.z) / 3f > glass.min.z + 0.006f) continue;
                    int ia = Add(indices[t], a), ib = Add(indices[t + 1], b), ic = Add(indices[t + 2], c);
                    // 앞면이 -Z(눈 쪽)를 향하게
                    if (n.z > 0f) { tris.Add(ia); tris.Add(ic); tris.Add(ib); }
                    else { tris.Add(ia); tris.Add(ib); tris.Add(ic); }

                    int Add(int key, Vector3 p)
                    {
                        if (map.TryGetValue(key, out int existing)) return existing;
                        var local = new Vector3(p.x - center.x, p.y - center.y, 0f);
                        extent = Mathf.Max(extent, Mathf.Abs(local.x), Mathf.Abs(local.y));
                        map[key] = verts.Count;
                        verts.Add(local);
                        return verts.Count - 1;
                    }
                }
                positions.Dispose();
                indices.Dispose();
            }
            if (tris.Count < 3 || extent < 0.002f) return null;

            halfSize = extent;
            var uvs = new List<Vector2>(verts.Count);
            foreach (var v in verts) uvs.Add(new Vector2(v.x / (2f * extent) + 0.5f, v.y / (2f * extent) + 0.5f));

            string path = MatFolder + "/Mesh_" + prefabName + "_OcularLens_Model.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool create = mesh == null;
            if (create) mesh = new Mesh();
            mesh.Clear();
            mesh.name = prefabName + " 접안 렌즈";
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            var normals = new Vector3[verts.Count];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.back;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            if (create) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        /// <summary>조준경별 렌즈 메시 에셋 (ScopeLensShape 가 내용을 채움). 없으면 만든다.</summary>
        private static Mesh LensMeshAsset(string prefabName)
        {
            string path = MatFolder + "/Mesh_" + prefabName + "_OcularLens.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null) return mesh;
            mesh = new Mesh { name = prefabName + " 접안 렌즈" };
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>기존 프리팹에서 사용자가 편집한 렌즈 모양 값을 가져온다 (없으면 false).</summary>
        private static bool RestoreLensShape(string prefabName, ScopeLensShape target)
        {
            var old = AssetDatabase.LoadAssetAtPath<GameObject>(AttFolder + "/" + prefabName + ".prefab");
            var src = old != null ? old.GetComponentInChildren<ScopeLensShape>(true) : null;
            if (src == null) return false;
            target.mode = src.mode;
            target.sides = src.sides;
            target.radius = src.radius;
            target.rotation = src.rotation;
            target.scale = src.scale;
            target.offset = src.offset;
            target.vignetteStart = src.vignetteStart;
            return true;
        }

        private static Bounds TransformBounds(Transform t, Bounds local)
        {
            Vector3 c = local.center, e = local.extents;
            var b = new Bounds(t.TransformPoint(c), Vector3.zero);
            for (int i = 0; i < 8; i++)
                b.Encapsulate(t.TransformPoint(c + Vector3.Scale(e, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            return b;
        }

        // ══════════════════════════════════════════════════
        // 소총
        // ══════════════════════════════════════════════════

        private static readonly (WeaponAttachmentSlot slot, string name)[] UrgiMounts =
        {
            (WeaponAttachmentSlot.Optic, "Mount_Optic"), (WeaponAttachmentSlot.RearSight, "Mount_RearSight"),
            (WeaponAttachmentSlot.FrontSight, "Mount_FrontSight"), (WeaponAttachmentSlot.Foregrip, "Mount_Foregrip"),
            (WeaponAttachmentSlot.TacticalTop, "Mount_TacticalTop"), (WeaponAttachmentSlot.TacticalSide, "Mount_TacticalSide"),
            (WeaponAttachmentSlot.Stock, "Mount_Stock"), (WeaponAttachmentSlot.PistolGrip, "Mount_PistolGrip"),
            (WeaponAttachmentSlot.Magazine, "Mount_Magazine"),
        };

        private static readonly (WeaponAttachmentSlot slot, string name)[] M4Mounts =
        {
            (WeaponAttachmentSlot.Optic, "Mount_Optic"), (WeaponAttachmentSlot.RearSight, "Mount_RearSight"),
            (WeaponAttachmentSlot.Stock, "Mount_Stock"), (WeaponAttachmentSlot.PistolGrip, "Mount_PistolGrip"),
            (WeaponAttachmentSlot.Magazine, "Mount_Magazine"),
        };

        private static void BuildUrgi(Dictionary<string, Transform> nodes, Dictionary<string, Material> canonical, Material glass, StringBuilder log)
        {
            var rifle = new GameObject("Primary_URGI");
            try
            {
                var model = CreateModel(rifle.transform, ReceiverOrigin);
                Vector3 lower = nodes[LowerA].localPosition;
                foreach (var name in UrgiBody)
                {
                    if (!nodes.TryGetValue(name, out var src)) { log.Append("누락 ").Append(name).Append(' '); continue; }
                    CopyPart(src, model, lower, canonical, glass);
                }
                Bounds b = WorldBounds(rifle);
                var col = rifle.AddComponent<BoxCollider>();
                col.center = b.center;
                col.size = b.size;

                Bounds hider = model.Find("urgi_flash_hider").GetComponent<Renderer>().bounds;
                Bounds barrel = model.Find("urgi_14_5in_barrel").GetComponent<Renderer>().bounds;
                var muzzle = new GameObject("Muzzle").transform;
                muzzle.SetParent(rifle.transform, false);
                muzzle.localPosition = new Vector3(barrel.center.x, barrel.center.y, hider.max.z);

                AddMounts(rifle.transform, UrgiMounts);
                PrefabUtility.SaveAsPrefabAsset(rifle, UrgiPath);
                log.Append("URG-I 총구 ").Append(muzzle.localPosition.ToString("F4")).Append(" | ");
            }
            finally { UnityEngine.Object.DestroyImmediate(rifle); }
        }

        private static void ModifyM4(StringBuilder log)
        {
            var root = PrefabUtility.LoadPrefabContents(M4Path);
            try
            {
                var model = root.transform.Find("Model");
                if (model == null) { log.Append("M4A1 Model 없음 | "); return; }
                foreach (var name in new[] { M4Stock, M4Grip, M4Carry, M4Mag })
                {
                    var t = model.Find(name);
                    if (t != null) t.gameObject.SetActive(false);
                    else log.Append("M4A1 노드 없음 ").Append(name).Append(' ');
                }
                foreach (var existing in root.GetComponentsInChildren<WeaponMountPoint>(true))
                    UnityEngine.Object.DestroyImmediate(existing.gameObject);
                AddMounts(root.transform, M4Mounts, model.localPosition);
                PrefabUtility.SaveAsPrefabAsset(root, M4Path);
                log.Append("M4A1 분해 | ");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static void AddMounts(Transform rifle, (WeaponAttachmentSlot slot, string name)[] mounts, Vector3? origin = null)
        {
            foreach (var (slot, name) in mounts)
            {
                var go = new GameObject(name);
                go.transform.SetParent(rifle, false);
                go.transform.localPosition = origin ?? ReceiverOrigin;
                go.AddComponent<WeaponMountPoint>().slot = slot;
            }
        }

        // ══════════════════════════════════════════════════
        // 정의·카탈로그·플레이어
        // ══════════════════════════════════════════════════

        private static WeaponAttachmentDefinition SaveDefinition(PartSpec spec, GameObject prefab)
        {
            string path = DefFolder + "/Att_" + spec.Prefab + ".asset";
            var def = AssetDatabase.LoadAssetAtPath<WeaponAttachmentDefinition>(path);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<WeaponAttachmentDefinition>();
                AssetDatabase.CreateAsset(def, path);
            }
            def.EditorSetup(spec.Id, spec.Name, spec.Slot, prefab, spec.Tags, spec.Blocks, spec.Mods, spec.Desc);
            EditorUtility.SetDirty(def);
            return def;
        }

        private static WeaponAttachmentSlotConfig Slot(WeaponAttachmentSlot slot, string mount, string[] tags, WeaponAttachmentDefinition def, bool allowEmpty) =>
            new WeaponAttachmentSlotConfig { slot = slot, mountName = mount, acceptTags = tags, defaultAttachment = def, allowEmpty = allowEmpty };

        private static void ConfigureSlots(WeaponDefinition weapon, WeaponAttachmentSlotConfig[] slots)
        {
            if (weapon == null) return;
            var so = new SerializedObject(weapon);
            var prop = so.FindProperty("attachmentSlots");
            prop.arraySize = slots.Length;
            for (int i = 0; i < slots.Length; i++)
            {
                var e = prop.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("slot").enumValueIndex = (int)slots[i].slot;
                e.FindPropertyRelative("mountName").stringValue = slots[i].mountName;
                var tags = e.FindPropertyRelative("acceptTags");
                tags.arraySize = slots[i].acceptTags.Length;
                for (int t = 0; t < slots[i].acceptTags.Length; t++) tags.GetArrayElementAtIndex(t).stringValue = slots[i].acceptTags[t];
                e.FindPropertyRelative("defaultAttachment").objectReferenceValue = slots[i].defaultAttachment;
                e.FindPropertyRelative("allowEmpty").boolValue = slots[i].allowEmpty;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Weapon_M4A1 을 복사해 URG-I 정의를 만든다 (루트 좌표가 같아 손 그립·조준 값 공유). 이미 있으면 모델·총구만 갱신.</summary>
        private static WeaponDefinition EnsureUrgiDefinition(WeaponDefinition m4)
        {
            var def = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(UrgiDefPath);
            bool created = false;
            if (def == null && m4 != null)
            {
                AssetDatabase.CopyAsset(M4DefPath, UrgiDefPath);
                def = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(UrgiDefPath);
                created = true;
            }
            if (def == null) return null;

            var rifle = AssetDatabase.LoadAssetAtPath<GameObject>(UrgiPath);
            var so = new SerializedObject(def);
            so.FindProperty("viewModelPrefab").objectReferenceValue = rifle;
            so.FindProperty("worldModelPrefab").objectReferenceValue = rifle;
            var muzzle = rifle != null ? rifle.transform.Find("Muzzle") : null;
            if (muzzle != null)
            {
                so.FindProperty("viewMuzzle").vector3Value = muzzle.localPosition;
                so.FindProperty("worldMuzzle").vector3Value = muzzle.localPosition;
            }
            if (created)
            {
                so.FindProperty("weaponId").stringValue = "urgi";
                so.FindProperty("displayName").stringValue = "URG-I";
                so.FindProperty("recoilCurveScale").floatValue = 0.92f;
                so.FindProperty("drawTime").floatValue = 0.5f;
            }
            // 조준선 기본값 (조준경 마커가 없을 때만 사용): Holosun 높이, 앞뒤 위치는 M4A1 가늠자/가늠쇠와 같게 →
            // 뺨 위치(가늠자 z - aimEyeRelief)가 M4A1 과 같아 조준경을 바꿔도 눈 위치가 그대로다.
            var holo = FindMarker(AttFolder + "/Optic_Holosun510C.prefab", WeaponPointKind.SightRear);
            if (holo.HasValue && m4 != null)
            {
                float y = holo.Value.y + ReceiverOrigin.y, x = ReceiverOrigin.x;
                so.FindProperty("sightRear").vector3Value = new Vector3(x, y, m4.SightRear.z);
                so.FindProperty("sightFront").vector3Value = new Vector3(x, y, m4.SightFront.z);
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            return def;
        }

        private static Vector3? FindMarker(string prefabPath, WeaponPointKind kind)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return null;
            foreach (var m in prefab.GetComponentsInChildren<WeaponPointMarker>(true))
                if (m.kind == kind) return m.transform.localPosition;
            return null;
        }

        private static void WirePlayer(WeaponAttachmentCatalog catalog, StringBuilder log)
        {
            var root = PrefabUtility.LoadPrefabContents(PlayerPath);
            try
            {
                if (root.GetComponent<PlayerWeaponLoadout>() == null) { log.Append("Player 에 로드아웃 없음"); return; }
                var mods = root.GetComponent<PlayerWeaponMods>() ?? root.AddComponent<PlayerWeaponMods>();
                var so = new SerializedObject(mods);
                so.FindProperty("catalog").objectReferenceValue = catalog;
                so.ApplyModifiedPropertiesWithoutUndo();
                if (root.GetComponent<ScopeLensView>() == null) root.AddComponent<ScopeLensView>();
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPath);
                log.Append("Player 연결");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // ══════════════════════════════════════════════════
        // 유틸
        // ══════════════════════════════════════════════════

        private static Dictionary<string, Transform> Children(GameObject fbx)
        {
            var d = new Dictionary<string, Transform>();
            foreach (Transform t in fbx.transform) d[t.name] = t;
            return d;
        }

        private static Transform CreateModel(Transform root, Vector3 localPosition)
        {
            var model = new GameObject("Model").transform;
            model.SetParent(root, false);
            model.localPosition = localPosition;
            model.localRotation = Quaternion.Euler(ModelEuler);
            model.localScale = Vector3.one * ModelScale;
            return model;
        }

        /// <param name="canonical">null 이면 원본 머티리얼 그대로</param>
        private static Transform CopyPart(Transform src, Transform model, Vector3 origin, Dictionary<string, Material> canonical, Material glass)
        {
            var go = new GameObject(src.name);
            var t = go.transform;
            t.SetParent(model, false);
            t.localPosition = src.localPosition - origin;
            t.localRotation = src.localRotation;
            t.localScale = src.localScale;

            go.AddComponent<MeshFilter>().sharedMesh = src.GetComponent<MeshFilter>().sharedMesh;
            var mr = go.AddComponent<MeshRenderer>();
            var mats = src.GetComponent<MeshRenderer>().sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                string key = Normalize(mats[i].name);
                if (key.StartsWith("glass")) { mats[i] = glass; continue; }   // 불투명 유리 → 투명 광학 유리
                if (canonical != null && canonical.TryGetValue(key, out var canon)) mats[i] = canon;
            }
            mr.sharedMaterials = mats;
            return t;
        }

        /// <summary>
        /// FBX 내장 머티리얼 이름(h_190_002, glass__no_)과 폴더 머티리얼 파일명(h-190.002, glass (no))을 같은 키로:
        /// 영숫자만 남기고 소문자. 폴더 쪽은 같은 이름의 .00N 중복본 대신 대표(접미사 가장 작은 것)로 묶는다.
        /// </summary>
        private static string Normalize(string name)
        {
            var sb = new StringBuilder(name.Length);
            foreach (char c in name.ToLowerInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
            return sb.ToString();
        }

        private static Dictionary<string, Material> LoadCanonicalMaterials()
        {
            var byBase = new Dictionary<string, Material>();
            var all = new List<Material>();
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { SetMaterialFolder }))
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (mat == null) continue;
                all.Add(mat);
                string baseKey = Normalize(DupSuffix.Replace(mat.name, ""));
                if (!byBase.TryGetValue(baseKey, out var cur) || string.CompareOrdinal(mat.name, cur.name) < 0) byBase[baseKey] = mat;
            }
            var result = new Dictionary<string, Material>();
            foreach (var mat in all)
                result[Normalize(mat.name)] = byBase[Normalize(DupSuffix.Replace(mat.name, ""))];
            return result;
        }

        private static Material EnsureOpticMaterial(string path, Texture texture, Color color, int src, int dst)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("OSCAR-MIKE/OpticUnlit");
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetTexture("_BaseMap", texture);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_SrcBlend", src);
            mat.SetFloat("_DstBlend", dst);
            mat.renderQueue = 3000;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material EnsureLensMaterial()
        {
            string texPath = MatFolder + "/T_ElcanReticle.png";
            File.WriteAllBytes(texPath, ReticlePng(512));
            AssetDatabase.ImportAsset(texPath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(texPath);
            importer.textureType = TextureImporterType.Default;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();

            string path = MatFolder + "/M_ScopeLens.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("OSCAR-MIKE/ScopeLens");
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetTexture("_Reticle", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>ELCAN 풍 레티클: 굵은 기둥 3개(좌·우·아래) + 가는 십자 + 아래쪽 탄도 눈금 + 중앙 점.</summary>
        private static byte[] ReticlePng(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                float a = 0f;
                a = Mathf.Max(a, Line(Mathf.Abs(v), 0.004f, size));                                   // 가로선
                a = Mathf.Max(a, Mathf.Abs(u) < 0.0001f ? 0f : Line(Mathf.Abs(u), 0.004f, size) * (v < 0.25f ? 1f : 0f)); // 세로선 (위쪽 짧게)
                if (Mathf.Abs(u) > 0.42f) a = Mathf.Max(a, Line(Mathf.Abs(v), 0.022f, size));        // 좌우 굵은 기둥
                if (v < -0.42f) a = Mathf.Max(a, Line(Mathf.Abs(u), 0.022f, size));                   // 아래 굵은 기둥
                foreach (float mark in new[] { -0.1f, -0.18f, -0.26f, -0.34f })                       // 탄도 눈금
                    if (Mathf.Abs(u) < 0.05f + mark * 0.05f) a = Mathf.Max(a, Line(Mathf.Abs(v - mark), 0.004f, size));
                a = Mathf.Max(a, Line(new Vector2(u, v).magnitude, 0.012f, size));                    // 중앙 점
                px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            return png;
        }

        /// <summary>거리 d 가 반폭 half 안이면 1 (1 픽셀 안티앨리어싱).</summary>
        private static float Line(float d, float half, int size)
        {
            float px = 2f / size;
            return Mathf.Clamp01((half - d) / px + 0.5f);
        }

        private static Bounds WorldBounds(GameObject root)
        {
            var rs = root.GetComponentsInChildren<Renderer>();
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
