using System;
using System.Collections.Generic;
using OskarMike.Items;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace OskarMike.MapGeneration.Editor
{
    // Builds the Goldcrest Hotel room prefabs (Assets/Prefabs/Rooms) from the Synty kits and links
    // them into the RoomConfigs of DefaultRoomPool. Layouts live in HotelRoomPrefabBuilder.Layouts.cs.
    //
    // Shell: floor/ceiling tiles, walls stacked from 4.5 m rows (kit module stretched ×1.5),
    // corner pillars, one doorway per side (RoomDoorways: closed wall / open 2.5 m gap + header).
    // Per-room RoomSpec: ceiling height (4.5 or 9 m), window modules, collapsed-ceiling holes.
    //
    // Combat rules used by the layouts (room-local metres, +Z = North):
    // - The doorway "+" lanes (|x| < 1.8 near N/S walls, |z| < 1.8 near E/W walls) stay clear.
    // - Low cover ≈ 1.0–1.4 m (sandbag rows, tipped tables, fallen slots); full cover ≥ 1.8 m.
    // - Colliders: Synty colliders are stripped from props; decor and anything under 0.3 m gets
    //   none, every other prop gets one axis-aligned BoxCollider (smooth to move and slide along).
    // - Loot tiers: HighValue spots get a glowing crate + coloured light; Supply in corners.
    public static partial class HotelRoomPrefabBuilder
    {
        public const float CellSize = 5f;          // 2 kit modules per grid cell
        private const float Module = 2.5f;         // Synty base wall / floor tile size
        private const float RowHeight = 4.5f;       // one stacked wall row (= standard ceiling)
        private const float DoorHeight = 2.5f;      // = corridor wall height
        private const float KitWallMeshHeight = 3.01f;
        private const float WallInset = 0.13f;      // wall half thickness + margin
        private const float MezzanineHeight = 4.5f;
        private const float MezzanineDepth = 7.5f;
        private const float StairRise = 1.5f;       // SM_Bld_Base_Stairs_01: 1.5 m up over 2.5 m, climbs toward local -Z
        private const float DecorMaxHeight = 0.3f;

        private const string OutputFolder = "Assets/Prefabs/Rooms";
        private const string MaterialFolder = "Assets/Prefabs/Rooms/Materials";
        private const string PoolPath = "Assets/Resources/DefaultRoomPool.asset";
        private const string FixturePath = "Assets/Prefabs/Lighting/CeilingLightFixture.prefab";

        private static readonly Dictionary<string, GameObject> PrefabCache = new();
        private static readonly Dictionary<string, Material> MaterialCache = new();

        // Names (substrings) of props that are decoration only: no collider, walk over them.
        private static readonly string[] DecorNames =
        {
            "DebrisPile", "BloodPool", "Bullet_Cases", "Rug_", "Chip_Pile", "Money_Note", "Wire_Ground",
            "Cable_", "Sign_Danger", "Sign_KeepOut", "Pallet", "Mattress", "Plank", "Clipboard", "Chandelier"
        };

        private sealed class RoomSpec
        {
            public float Height = RowHeight;
            public string WallPrefab = "SM_Bld_Casino_Wall_01";
            public string WindowPrefab = "SM_Bld_Casino_Window_01";
            public readonly List<(RoomSide side, int row, int module)> Windows = new();
            public readonly List<Rect> CeilingHoles = new();
            public float LightIntensity = 0.8f;      // multiplier on the fixture lights (ruined, dim)

            // Window on every other module of a wall row (doorway modules are skipped anyway).
            public RoomSpec WindowRow(RoomSide side, int row, int modules)
            {
                for (int i = 1; i < modules; i += 2) Windows.Add((side, row, i));
                return this;
            }
        }

        [MenuItem("Tools/OSCAR-MIKE/Build Hotel Room Prefabs")]
        public static void BuildAll()
        {
            var pool = AssetDatabase.LoadAssetAtPath<RoomPool>(PoolPath);
            if (pool == null)
            {
                Debug.LogError($"[RoomBuilder] RoomPool not found at {PoolPath}.");
                return;
            }

            PrefabCache.Clear();
            MaterialCache.Clear();
            if (!AssetDatabase.IsValidFolder(OutputFolder))
                AssetDatabase.CreateFolder("Assets/Prefabs", "Rooms");
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder(OutputFolder, "Materials");

            int built = 0;
            foreach (RoomConfig config in pool.rooms)
            {
                if (config == null) continue;
                if (!Layouts.TryGetValue(config.name, out Action<RoomBuild> layout))
                {
                    Debug.LogWarning($"[RoomBuilder] No layout for '{config.name}'. Skipped.");
                    continue;
                }

                GameObject prefab = BuildRoom(config, layout);
                if (prefab == null) continue;
                config.prefab = prefab;
                EditorUtility.SetDirty(config);
                built++;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[RoomBuilder] Built {built} room prefabs in {OutputFolder} (cellSize {CellSize} m). " +
                      "Set ProceduralMapGenerator.cellSize to the same value and regenerate the map.");
        }

        private static GameObject BuildRoom(RoomConfig config, Action<RoomBuild> layout)
        {
            var root = new GameObject(config.name);
            try
            {
                RoomSpec spec = Specs.TryGetValue(config.name, out Func<RoomSpec> make) ? make() : new RoomSpec();
                var room = new RoomBuild(root.transform, config.size.x * CellSize, config.size.y * CellSize, spec);
                room.BuildShell();
                layout(room);
                room.Finish();

                string path = $"{OutputFolder}/{config.name}.prefab";
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject FindPrefab(string name)
        {
            if (PrefabCache.TryGetValue(name, out GameObject cached))
                return cached;

            GameObject found = null;
            foreach (string guid in AssetDatabase.FindAssets($"{name} t:Prefab", new[] { "Assets/Synty" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) == name)
                {
                    found = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    break;
                }
            }

            if (found == null)
                Debug.LogWarning($"[RoomBuilder] Synty prefab '{name}' not found.");
            PrefabCache[name] = found;
            return found;
        }

        // URP/Unlit material saved as an asset. additive: transparent additive glow shell.
        private static Material GetUnlitMaterial(string name, Color hdrColor, bool additive)
        {
            if (MaterialCache.TryGetValue(name, out Material cached)) return cached;
            string path = $"{MaterialFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.SetColor("_BaseColor", hdrColor);
            if (additive)
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 2f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.One);
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                mat.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent;
            }
            else
            {
                mat.SetFloat("_Surface", 0f);
                mat.SetFloat("_ZWrite", 1f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = -1;
            }

            EditorUtility.SetDirty(mat);
            MaterialCache[name] = mat;
            return mat;
        }

        // ───────────────────────────── room build context ─────────────────────────────

        private sealed class RoomBuild
        {
            public readonly float W;
            public readonly float D;
            public readonly float H;
            public float HalfW => W * 0.5f;
            public float HalfD => D * 0.5f;

            private readonly RoomSpec spec;
            private readonly Transform root;
            private readonly Transform shell;
            private readonly Transform props;
            private readonly Transform loot;
            private readonly Transform lights;
            private readonly Transform colliders;
            private readonly List<RoomDoorways.Doorway> doorways = new();
            private readonly HashSet<GameObject> decor = new();
            private readonly List<Vector3> extraFixtures = new();
            private Material slabMaterial;

            public RoomBuild(Transform root, float w, float d, RoomSpec spec)
            {
                this.root = root;
                this.spec = spec;
                W = w;
                D = d;
                H = spec.Height;
                shell = Group("Shell");
                props = Group("Props");
                loot = Group("LootPoints");
                lights = Group("Lights");
                colliders = Group("Colliders");
            }

            private Transform Group(string name, Transform parent = null)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent != null ? parent : root, false);
                return go.transform;
            }

            // ── shell ──

            public void BuildShell()
            {
                Transform floor = Group("Floor", shell);
                Transform ceiling = Group("Ceiling", shell);
                int nx = Mathf.RoundToInt(W / Module);
                int nz = Mathf.RoundToInt(D / Module);
                for (int ix = 0; ix < nx; ix++)
                {
                    for (int iz = 0; iz < nz; iz++)
                    {
                        float x0 = -HalfW + ix * Module;
                        float z0 = -HalfD + iz * Module;
                        // Kit tiles span local x [-2.5, 0], z [0, 2.5].
                        GameObject tile = Spawn("SM_Bld_Base_Floor_01", floor, new Vector3(x0 + Module, 0f, z0), Quaternion.identity);
                        if (slabMaterial == null && tile != null)
                            slabMaterial = tile.GetComponentInChildren<Renderer>()?.sharedMaterial;
                        if (InCeilingHole(x0 + Module * 0.5f, z0 + Module * 0.5f)) continue;
                        // The kit ceiling tile already faces down.
                        Spawn("SM_Bld_Base_Ceiling_01", ceiling, new Vector3(x0 + Module, H, z0), Quaternion.identity);
                    }
                }

                Transform walls = Group("Walls", shell);
                foreach (RoomSide side in (RoomSide[])Enum.GetValues(typeof(RoomSide)))
                    BuildSide(side, walls);

                Transform pillars = Group("Pillars", shell);
                foreach (var corner in new[] { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, -1), new Vector2(1, 1) })
                {
                    GameObject pillar = Spawn("SM_Bld_Base_Pillar_01", pillars, new Vector3(corner.x * HalfW, 0f, corner.y * HalfD), Quaternion.identity);
                    if (pillar != null) pillar.transform.localScale = new Vector3(1f, H / KitWallMeshHeight, 1f);
                }
            }

            public bool InCeilingHole(float x, float z)
            {
                foreach (Rect r in spec.CeilingHoles)
                {
                    if (r.Contains(new Vector2(x, z))) return true;
                }

                return false;
            }

            private void SideFrame(RoomSide side, out Vector3 start, out Vector3 dir, out float length)
            {
                switch (side)
                {
                    case RoomSide.North: start = new Vector3(-HalfW, 0f, HalfD); dir = Vector3.right; length = W; break;
                    case RoomSide.East: start = new Vector3(HalfW, 0f, HalfD); dir = Vector3.back; length = D; break;
                    case RoomSide.South: start = new Vector3(HalfW, 0f, -HalfD); dir = Vector3.left; length = W; break;
                    default: start = new Vector3(-HalfW, 0f, -HalfD); dir = Vector3.forward; length = D; break;
                }
            }

            private void BuildSide(RoomSide side, Transform walls)
            {
                SideFrame(side, out Vector3 start, out Vector3 dir, out float length);
                int modules = Mathf.RoundToInt(length / Module);
                int doorLeft = modules / 2 - 1; // the two centre modules form the doorway
                Transform sideGroup = Group(side.ToString(), walls);
                Transform closed = Group($"Door_{side}_Closed", sideGroup);
                Transform open = Group($"Door_{side}_Open", sideGroup);

                for (int i = 0; i < modules; i++)
                {
                    Vector3 a = start + dir * (i * Module);
                    Vector3 b = start + dir * ((i + 1) * Module);
                    bool isDoorModule = i == doorLeft || i == doorLeft + 1;
                    Transform parent = isDoorModule ? closed : sideGroup;
                    int row = 0;
                    for (float y = 0f; y < H - 0.01f; y += RowHeight, row++)
                    {
                        float h = Mathf.Min(RowHeight, H - y);
                        bool window = !isDoorModule && h > 2.9f && spec.Windows.Contains((side, row, i));
                        Panel(window ? spec.WindowPrefab : spec.WallPrefab, parent, a, b, Module, y, h / KitWallMeshHeight);
                    }
                }

                Vector3 centre = start + dir * (length * 0.5f);
                float halfDoor = Module * 0.5f;
                WallColumn(open, centre - dir * Module, centre - dir * halfDoor, 0f, H);
                WallColumn(open, centre + dir * halfDoor, centre + dir * Module, 0f, H);
                WallColumn(open, centre - dir * halfDoor, centre + dir * halfDoor, DoorHeight, H);

                open.gameObject.SetActive(false);
                doorways.Add(new RoomDoorways.Doorway { side = side, closed = closed.gameObject, open = open.gameObject });
            }

            // Wall from y0 to y1, stacked in 4.5 m rows.
            private void WallColumn(Transform parent, Vector3 a, Vector3 b, float y0, float y1)
            {
                for (float y = y0; y < y1 - 0.01f; y += RowHeight)
                {
                    float h = Mathf.Min(RowHeight, y1 - y);
                    Panel(spec.WallPrefab, parent, a, b, Module, y, h / KitWallMeshHeight);
                }
            }

            // Kit wall-like panel spanning local x [-moduleLength, 0], interior face local +Z.
            // Facing +Z = Cross(up, a→b) puts local -X along a→b, so the pivot goes at a.
            private GameObject Panel(string prefab, Transform parent, Vector3 a, Vector3 b, float moduleLength, float y, float scaleY)
            {
                Vector3 dir = (b - a).normalized;
                var rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.up, dir), Vector3.up);
                GameObject wall = Spawn(prefab, parent, a + Vector3.up * y, rotation);
                if (wall != null)
                    wall.transform.localScale = new Vector3(Vector3.Distance(a, b) / moduleLength, scaleY, 1f);
                return wall;
            }

            // Free-standing full-height wall a→b with both faces finished (two back-to-back panels).
            // gaps: (from, to) distances along a→b left open (breach / doorway).
            public void InnerWall(Vector3 a, Vector3 b, params Vector2[] gaps)
            {
                Transform group = Group("InnerWall", shell);
                Vector3 dir = (b - a).normalized;
                Vector3 normal = Vector3.Cross(Vector3.up, dir) * 0.12f;
                float length = Vector3.Distance(a, b);
                for (float s = 0f; s < length - 0.01f; s += Module)
                {
                    float e = Mathf.Min(length, s + Module);
                    bool open = false;
                    foreach (Vector2 g in gaps)
                    {
                        if (s < g.y - 0.01f && e > g.x + 0.01f) open = true;
                    }

                    if (open) continue;
                    Vector3 pa = a + dir * s;
                    Vector3 pb = a + dir * e;
                    WallColumn(group, pa - normal, pb - normal, 0f, H);
                    WallColumn(group, pb + normal, pa + normal, 0f, H);
                }
            }

            // Wall-module props (deposit boxes) lining the inside of a wall from..to metres along
            // the side's frame (same frame as the walls), `inset` in front of the wall.
            public void Lining(string prefab, RoomSide side, float from, float to, float inset)
            {
                SideFrame(side, out Vector3 start, out Vector3 dir, out _);
                Vector3 inward = Vector3.Cross(Vector3.up, dir) * inset;
                for (float s = from; s < to - 0.01f; s += Module)
                {
                    float e = Mathf.Min(to, s + Module);
                    Panel(prefab, props, start + dir * s + inward, start + dir * e + inward, Module, 0f, 1f);
                }
            }

            // ── props ──

            // Places a prop so its renderer bounds centre sits at (x, z), bottom at `y`.
            public GameObject Prop(string name, float x, float z, float yaw = 0f, float scale = 1f, float y = 0f)
                => PropEuler(name, x, z, new Vector3(0f, yaw, 0f), scale, y);

            public GameObject PropEuler(string name, float x, float z, Vector3 euler, float scale = 1f, float y = 0f)
            {
                GameObject go = Spawn(name, props, new Vector3(x, y, z), Quaternion.Euler(euler));
                if (go == null) return null;
                go.transform.localScale *= scale;
                if (TryGetBounds(go, out Bounds b))
                    go.transform.position += new Vector3(x - b.center.x, y - b.min.y, z - b.center.z);
                return go;
            }

            public GameObject Decor(string name, float x, float z, float yaw = 0f, float scale = 1f, float y = 0f)
            {
                GameObject go = Prop(name, x, z, yaw, scale, y);
                if (go != null) decor.Add(go);
                return go;
            }

            // Places a prop with its back against a wall, front (+Z) facing into the room.
            // `along` = bounds centre along the wall (x for North/South, z for East/West).
            public GameObject Wall(string name, RoomSide side, float along, float extraGap = 0f, float scale = 1f, float yawOffset = 0f, float y = 0f)
            {
                float yaw = side switch
                {
                    RoomSide.North => 180f,
                    RoomSide.East => -90f,
                    RoomSide.South => 0f,
                    _ => 90f
                } + yawOffset;

                bool alongX = side == RoomSide.North || side == RoomSide.South;
                GameObject go = Prop(name, alongX ? along : 0f, alongX ? 0f : along, yaw, scale, y);
                if (go == null || !TryGetBounds(go, out Bounds b)) return go;

                float gap = WallInset + extraGap;
                Vector3 shift = side switch
                {
                    RoomSide.North => new Vector3(0f, 0f, HalfD - gap - b.max.z),
                    RoomSide.South => new Vector3(0f, 0f, -HalfD + gap - b.min.z),
                    RoomSide.East => new Vector3(HalfW - gap - b.max.x, 0f, 0f),
                    _ => new Vector3(-HalfW + gap - b.min.x, 0f, 0f)
                };
                go.transform.position += shift;
                return go;
            }

            // Places a prop on top of another one's bounds (small items: no collider of their own).
            public GameObject OnTop(string name, GameObject support, float dx = 0f, float dz = 0f, float yaw = 0f, float scale = 1f)
            {
                if (support == null || !TryGetBounds(support, out Bounds s)) return null;
                GameObject go = Prop(name, s.center.x + dx, s.center.z + dz, yaw, scale, s.max.y);
                if (go != null) decor.Add(go);
                return go;
            }

            // ── cover ──

            // Low (crouch) cover: sandbag row ~1.05 m high, 3.4 m long along its local X.
            public GameObject Sandbags(float x, float z, float yaw = 0f) => Prop("SM_Prop_Barrier_Base_Row_01", x, z, yaw);

            // Table knocked on its side: crouch cover.
            public GameObject TippedTable(string name, float x, float z, float yaw = 0f, float scale = 0.85f)
                => PropEuler(name, x, z, new Vector3(-90f, yaw, 0f), scale);

            // Slot machine lying on its back: ~1.1 m crouch cover.
            public GameObject FallenSlot(float x, float z, float yaw = 0f)
                => PropEuler("SM_Prop_Slot_Machine_03", x, z, new Vector3(-90f, yaw, 0f));

            // Full cover: steel barrier wall (3.3 m high, 5.2 m long along local Z).
            public GameObject SteelBarrier(float x, float z, float yaw = 0f) => Prop("SM_Prop_Barrier_Tall_Group_01", x, z, yaw);

            // Full cover: thick floor-to-ceiling column.
            public GameObject BigPillar(float x, float z, float height = -1f)
            {
                if (height <= 0f) height = H;
                GameObject go = Prop("SM_Bld_Base_Pillar_03", x, z);
                if (go == null) return null;
                go.transform.localScale = new Vector3(2.6f, height / KitWallMeshHeight, 2.6f);
                if (TryGetBounds(go, out Bounds b))
                    go.transform.position += new Vector3(x - b.center.x, -b.min.y, z - b.center.z);
                return go;
            }

            // Full cover: back-to-back block of slot machines, `count` per side along local X.
            public void SlotBlock(float x, float z, int count, float yaw = 0f)
            {
                var rotation = Quaternion.Euler(0f, yaw, 0f);
                for (int i = 0; i < count; i++)
                {
                    float along = (i - (count - 1) * 0.5f) * 0.92f;
                    Vector3 front = rotation * new Vector3(along, 0f, 0.56f);
                    Vector3 back = rotation * new Vector3(along, 0f, -0.56f);
                    Prop(i % 2 == 0 ? "SM_Prop_Slot_Machine_01" : "SM_Prop_Slot_Machine_02", x + front.x, z + front.z, yaw);
                    Prop(i % 2 == 0 ? "SM_Prop_Slot_Machine_02" : "SM_Prop_Slot_Machine_01", x + back.x, z + back.z, yaw + 180f);
                }
            }

            // Row of wall props (slot machines, lockers) every `step` metres from..to along a wall.
            public void WallRow(string name, RoomSide side, float from, float to, float step, float extraGap = 0f)
            {
                for (float a = from; a <= to + 0.01f; a += step)
                    Wall(name, side, a, extraGap);
            }

            // Floor clutter (walk-through decor): debris, wires, casings, blood. "name@scale" allowed.
            public void ScatterDecor(int count, int seed, params string[] names)
            {
                var rng = new System.Random(seed * 7919 + Mathf.RoundToInt(W * 31f + D));
                for (int i = 0; i < count; i++)
                {
                    string entry = names[rng.Next(names.Length)];
                    float scale = 1f;
                    int at = entry.IndexOf('@');
                    if (at >= 0)
                    {
                        scale = float.Parse(entry.Substring(at + 1), System.Globalization.CultureInfo.InvariantCulture);
                        entry = entry.Substring(0, at);
                    }

                    float x = (float)(rng.NextDouble() * 2 - 1) * (HalfW - 1f);
                    float z = (float)(rng.NextDouble() * 2 - 1) * (HalfD - 1f);
                    Decor(entry, x, z, (float)rng.NextDouble() * 360f, scale);
                }
            }

            // ── cues & mood lighting ──

            private Light AddLight(LightType type, Vector3 position, Quaternion rotation, Color color, float intensity, float range, float spotAngle = 60f)
            {
                var go = new GameObject(type == LightType.Spot ? "SpotLight" : "PointLight");
                go.transform.SetParent(lights, false);
                go.transform.SetLocalPositionAndRotation(position, rotation);
                var light = go.AddComponent<Light>();
                light.type = type;
                light.color = color;
                light.intensity = intensity;
                light.range = range;
                light.spotAngle = spotAngle;
                light.shadows = LightShadows.None;
                return light;
            }

            // HighValue loot spot: crate wrapped in an additive glow shell + coloured light, loot on top.
            public GameObject GlowCrate(float x, float z, float yaw = 0f, string crate = "SM_Prop_Crate_Plastic_01",
                bool orange = false, int weight = 2, float y = 0f)
            {
                GameObject go = Prop(crate, x, z, yaw, 1f, y);
                if (go == null) return null;
                if (y > 0.01f) decor.Add(go);

                Color glow = orange ? new Color(3f, 1.1f, 0.2f, 0.22f) : new Color(0.3f, 3f, 1.4f, 0.22f);
                Material shell = GetUnlitMaterial(orange ? "M_LootGlow_Orange" : "M_LootGlow_Green", glow, true);
                foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>())
                {
                    var g = new GameObject("GlowShell");
                    g.transform.SetParent(mf.transform, false);
                    g.transform.localScale = Vector3.one * 1.05f;
                    g.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                    var r = g.AddComponent<MeshRenderer>();
                    r.sharedMaterial = shell;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }

                if (TryGetBounds(go, out Bounds b))
                {
                    AddLight(LightType.Point, root.InverseTransformPoint(b.center) + Vector3.up * 0.7f, Quaternion.identity,
                        orange ? new Color(1f, 0.55f, 0.15f) : new Color(0.3f, 1f, 0.6f), 1.5f, 3.5f);
                }

                Loot(go, LootPointTier.HighValue, weight);
                return go;
            }

            public GameObject GlowOnTop(GameObject support, float dx = 0f, float dz = 0f, float yaw = 0f,
                string crate = "SM_Prop_WeaponCase_01", bool orange = false)
            {
                if (support == null || !TryGetBounds(support, out Bounds s)) return null;
                return GlowCrate(s.center.x + dx, s.center.z + dz, yaw, crate, orange, 2, s.max.y);
            }

            // Red emergency beacon (emissive bulb + small red light), usually on a wall.
            public void RedBeacon(float x, float y, float z)
            {
                GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                bulb.name = "RedBeacon";
                UnityEngine.Object.DestroyImmediate(bulb.GetComponent<Collider>());
                bulb.transform.SetParent(lights, false);
                bulb.transform.localPosition = new Vector3(x, y, z);
                bulb.transform.localScale = Vector3.one * 0.18f;
                var r = bulb.GetComponent<MeshRenderer>();
                r.sharedMaterial = GetUnlitMaterial("M_BeaconRed", new Color(6f, 0.35f, 0.2f, 1f), false);
                r.shadowCastingMode = ShadowCastingMode.Off;
                AddLight(LightType.Point, new Vector3(x, y, z), Quaternion.identity, new Color(1f, 0.15f, 0.1f), 1.6f, 7f);
            }

            // Beacon on the inside face of a wall at `along` (frame as Wall()).
            public void WallBeacon(RoomSide side, float along, float y = 3.2f)
            {
                float inset = 0.3f;
                switch (side)
                {
                    case RoomSide.North: RedBeacon(along, y, HalfD - inset); break;
                    case RoomSide.South: RedBeacon(along, y, -HalfD + inset); break;
                    case RoomSide.East: RedBeacon(HalfW - inset, y, along); break;
                    default: RedBeacon(-HalfW + inset, y, along); break;
                }
            }

            // Tripod work light aimed at a target point (spot, no shadow).
            public GameObject WorkLight(float x, float z, Vector3 target, Color color, float intensity = 2.2f, float y = 0f)
            {
                float yaw = Mathf.Atan2(target.x - x, target.z - z) * Mathf.Rad2Deg;
                GameObject lamp = Prop("SM_Prop_Light_Portable_01", x, z, yaw, 1f, y);
                var from = new Vector3(x, y + 2.0f, z);
                AddLight(LightType.Spot, from, Quaternion.LookRotation(target - from), color, intensity, 14f, 80f);
                return lamp;
            }

            // Narrow warm spot from outside a window or roof hole into the room (light shaft).
            public void SunShaft(Vector3 from, Vector3 to, float intensity = 3f)
                => AddLight(LightType.Spot, from, Quaternion.LookRotation(to - from), new Color(1f, 0.93f, 0.8f), intensity,
                    Vector3.Distance(from, to) + 6f, 35f);

            // Glass partition (3 m modules) a→b, standing at height y.
            public void GlassWall(Vector3 a, Vector3 b, float y = 0f)
            {
                Vector3 dir = (b - a).normalized;
                float length = Vector3.Distance(a, b);
                for (float s = 0f; s < length - 0.01f; s += 3f)
                {
                    float e = Mathf.Min(length, s + 3f);
                    Panel("SM_Bld_Interior_Wall_Window_01", props, a + dir * s, a + dir * e, 3f, y, 1f);
                }
            }

            // Soft coloured fill (monitor walls, neon).
            public void Glow(Vector3 position, Color color, float intensity = 1.2f, float range = 6f)
                => AddLight(LightType.Point, position, Quaternion.identity, color, intensity, range);

            // ── mezzanine ──

            // 2nd-floor gallery along the North wall: slab at 4.5 m, 7.5 m deep, railing on the
            // open edge, and a double stair (two straight flights at x ∈ ±[stairX, stairX+2.5],
            // climbing north) with invisible ramp colliders (31°; the player CharacterController
            // cannot climb 0.3 m+ steps).
            public float MezzanineFront => HalfD - MezzanineDepth;

            public void Mezzanine(float stairX)
            {
                Transform group = Group("Mezzanine", shell);
                float zFront = MezzanineFront;
                int nx = Mathf.RoundToInt(W / Module);
                for (int ix = 0; ix < nx; ix++)
                {
                    float x0 = -HalfW + ix * Module;
                    for (float z0 = zFront; z0 < HalfD - 0.01f; z0 += Module)
                    {
                        Spawn("SM_Bld_Base_Floor_01", group, new Vector3(x0 + Module, MezzanineHeight, z0), Quaternion.identity);
                        Spawn("SM_Bld_Base_Ceiling_01", group, new Vector3(x0 + Module, MezzanineHeight - 0.02f, z0), Quaternion.identity);
                    }
                }

                // Slab edge (visible thickness) and the slab collider.
                Slab(group, new Bounds(new Vector3(0f, MezzanineHeight - 0.2f, zFront + 0.1f), new Vector3(W, 0.4f, 0.2f)));
                AddBox(new Bounds(new Vector3(0f, MezzanineHeight - 0.1f, (zFront + HalfD) * 0.5f), new Vector3(W, 0.2f, MezzanineDepth)));

                // Support columns along the front edge.
                for (float x = -HalfW + 7.5f; x < HalfW - 1f; x += 7.5f)
                {
                    if (Mathf.Abs(x) > stairX - 0.5f && Mathf.Abs(x) < stairX + Module + 0.5f) continue;
                    GameObject column = Spawn("SM_Bld_Base_Pillar_02", group, new Vector3(x, 0f, zFront + 0.3f), Quaternion.identity);
                    if (column != null) column.transform.localScale = new Vector3(1.6f, MezzanineHeight / 3.007f, 1.6f);
                    AddBox(new Bounds(new Vector3(x, MezzanineHeight * 0.5f, zFront + 0.3f), new Vector3(0.7f, MezzanineHeight, 0.7f)));
                }

                // Railing on the open edge, except where the stairs arrive.
                // SM_Bld_Flat_Railing_01 spans local +Z 2.5 m; yaw 90 lays it along +X from x0.
                for (float x0 = -HalfW; x0 < HalfW - 0.01f; x0 += Module)
                {
                    bool stairModule = (x0 >= stairX - 0.01f && x0 < stairX + Module - 0.01f) ||
                                       (x0 >= -stairX - Module - 0.01f && x0 < -stairX - 0.01f);
                    if (stairModule) continue;
                    Spawn("SM_Bld_Flat_Railing_01", group, new Vector3(x0, MezzanineHeight, zFront + 0.1f), Quaternion.Euler(0f, 90f, 0f));
                }

                AddBox(new Bounds(new Vector3(0f, MezzanineHeight + 0.6f, zFront + 0.1f), new Vector3(W, 1.2f, 0.15f)),
                    new[] { new Vector2(-stairX - Module, -stairX), new Vector2(stairX, stairX + Module) });

                foreach (float x0 in new[] { -stairX - Module, stairX })
                    Stair(group, x0, zFront);

                // Fixtures under the gallery.
                for (float x = -HalfW + 5f; x < HalfW - 1f; x += 10f)
                    extraFixtures.Add(new Vector3(x, MezzanineHeight - 0.05f, (zFront + HalfD) * 0.5f));
            }

            // One straight flight from the floor up to the gallery: x0..x0+2.5, ending at zTop.
            private void Stair(Transform parent, float x0, float zTop)
            {
                int pieces = Mathf.RoundToInt(MezzanineHeight / StairRise);
                float run = pieces * Module;
                float zStart = zTop - run;
                for (int k = 0; k < pieces; k++)
                {
                    // Yaw 180: tile spans x [x0, x0+2.5], z [zk, zk+2.5], high side at +Z.
                    float zk = zStart + k * Module;
                    GameObject piece = Spawn("SM_Bld_Base_Stairs_01", parent, new Vector3(x0, k * StairRise, zk), Quaternion.Euler(0f, 180f, 0f));
                    if (piece != null) StripColliders(piece);
                    if (k > 0)
                    {
                        float fill = k * StairRise - 0.3f;
                        Slab(parent, new Bounds(new Vector3(x0 + Module * 0.5f, fill * 0.5f, zk + Module * 0.5f),
                            new Vector3(Module - 0.02f, fill, Module - 0.02f)));
                    }

                    foreach (float rx in new[] { x0 + 0.08f, x0 + Module - 0.08f })
                    {
                        GameObject rail = Spawn("SM_Bld_Stairs_Railing_01", parent, new Vector3(rx, k * StairRise, zk), Quaternion.Euler(0f, 180f, 0f));
                        if (rail != null) StripColliders(rail);
                    }
                }

                float angle = Mathf.Atan2(MezzanineHeight, run) * Mathf.Rad2Deg;
                float length = Mathf.Sqrt(run * run + MezzanineHeight * MezzanineHeight) + 0.6f;
                var ramp = new GameObject("StairRamp");
                ramp.transform.SetParent(colliders, false);
                Quaternion rot = Quaternion.Euler(-angle, 0f, 0f);
                Vector3 mid = new Vector3(x0 + Module * 0.5f, MezzanineHeight * 0.5f, zStart + run * 0.5f);
                ramp.transform.SetLocalPositionAndRotation(mid - rot * Vector3.up * 0.1f, rot);
                ramp.AddComponent<BoxCollider>().size = new Vector3(Module, 0.2f, length);
                // Side rails as colliders (keep players on the flight).
                foreach (float rx in new[] { x0 + 0.05f, x0 + Module - 0.05f })
                {
                    var side = new GameObject("StairRail");
                    side.transform.SetParent(colliders, false);
                    side.transform.SetLocalPositionAndRotation(new Vector3(rx, MezzanineHeight * 0.5f + 0.6f, zStart + run * 0.5f), rot);
                    side.AddComponent<BoxCollider>().size = new Vector3(0.1f, 1.2f, length);
                }
            }

            // Solid box mesh using the floor material (stair fill, slab edges, booth platform).
            private void Slab(Transform parent, Bounds bounds)
            {
                GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = "Slab";
                UnityEngine.Object.DestroyImmediate(cube.GetComponent<Collider>());
                cube.transform.SetParent(parent, false);
                cube.transform.localPosition = bounds.center;
                cube.transform.localScale = bounds.size;
                if (slabMaterial != null) cube.GetComponent<MeshRenderer>().sharedMaterial = slabMaterial;
            }

            // Raised floor area (security booth): solid block with a 15° ramp on its -X side at the
            // area's south end.
            public void Platform(Rect area, float height)
            {
                Transform group = Group("Platform", shell);
                var block = new Bounds(new Vector3(area.center.x, height * 0.5f, area.center.y), new Vector3(area.width, height, area.height));
                Slab(group, block);
                AddBox(block);

                const float angle = 15f;
                float run = height / Mathf.Tan(angle * Mathf.Deg2Rad);
                float length = run / Mathf.Cos(angle * Mathf.Deg2Rad);
                Quaternion rot = Quaternion.Euler(0f, 0f, angle);
                Vector3 mid = new Vector3(area.xMin - run * 0.5f, height * 0.5f, area.yMin + Module * 0.5f);
                Vector3 pos = mid - rot * Vector3.up * 0.1f;

                var ramp = new GameObject("PlatformRamp");
                ramp.transform.SetParent(colliders, false);
                ramp.transform.SetLocalPositionAndRotation(pos, rot);
                ramp.AddComponent<BoxCollider>().size = new Vector3(length + 0.3f, 0.2f, Module);

                GameObject wedge = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wedge.name = "RampVisual";
                UnityEngine.Object.DestroyImmediate(wedge.GetComponent<Collider>());
                wedge.transform.SetParent(group, false);
                wedge.transform.SetLocalPositionAndRotation(pos, rot);
                wedge.transform.localScale = new Vector3(length, 0.2f, Module);
                if (slabMaterial != null) wedge.GetComponent<MeshRenderer>().sharedMaterial = slabMaterial;
            }

            // ── colliders ──

            private static void StripColliders(GameObject go)
            {
                foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(c);
            }

            // Axis-aligned box in room space (room root is never rotated). excludeX cuts it along X.
            private void AddBox(Bounds world, Vector2[] excludeX = null)
            {
                Vector3 c = root.InverseTransformPoint(world.center);
                if (excludeX == null || excludeX.Length == 0)
                {
                    CreateBox(c, world.size);
                    return;
                }

                float x = c.x - world.extents.x;
                float end = c.x + world.extents.x;
                var cuts = new List<Vector2>(excludeX);
                cuts.Sort((p, q) => p.x.CompareTo(q.x));
                foreach (Vector2 cut in cuts)
                {
                    if (cut.x > x) CreateBox(new Vector3((x + cut.x) * 0.5f, c.y, c.z), new Vector3(cut.x - x, world.size.y, world.size.z));
                    x = Mathf.Max(x, cut.y);
                }

                if (end > x) CreateBox(new Vector3((x + end) * 0.5f, c.y, c.z), new Vector3(end - x, world.size.y, world.size.z));
            }

            private void CreateBox(Vector3 localCenter, Vector3 size)
            {
                var go = new GameObject("Box");
                go.transform.SetParent(colliders, false);
                go.transform.localPosition = localCenter;
                go.AddComponent<BoxCollider>().size = size;
            }

            private bool IsDecor(GameObject go)
            {
                if (decor.Contains(go)) return true;
                foreach (string n in DecorNames)
                {
                    if (go.name.Contains(n)) return true;
                }

                return false;
            }

            // Every prop: Synty colliders off; decor / low clutter none; the rest one box.
            private void FinalizeColliders()
            {
                foreach (Transform child in props)
                {
                    GameObject go = child.gameObject;
                    StripColliders(go);
                    if (IsDecor(go) || !TryGetBounds(go, out Bounds b) || b.size.y < DecorMaxHeight) continue;
                    AddBox(b);
                }
            }

            // ── loot ──

            public void Loot(GameObject support, LootPointTier tier = LootPointTier.Standard, int weight = 1, float dx = 0f, float dz = 0f)
            {
                if (support == null || !TryGetBounds(support, out Bounds s)) return;
                AddLootPoint(new Vector3(s.center.x + dx, s.max.y + 0.05f, s.center.z + dz), tier, weight);
            }

            public void LootFloor(float x, float z, LootPointTier tier = LootPointTier.Standard, int weight = 1, float y = 0f)
                => AddLootPoint(new Vector3(x, y + 0.05f, z), tier, weight);

            private void AddLootPoint(Vector3 position, LootPointTier tier, int weight)
            {
                var go = new GameObject($"LootPoint_{loot.childCount:00}_{tier}");
                go.transform.SetParent(loot, false);
                go.transform.localPosition = position;
                var point = go.AddComponent<LootSpawnPoint>();
                var serialized = new SerializedObject(point);
                serialized.FindProperty("selectionWeight").intValue = Mathf.Max(1, weight);
                serialized.FindProperty("tier").enumValueIndex = (int)tier;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            // ── shared helpers ──

            private GameObject Spawn(string name, Transform parent, Vector3 localPosition, Quaternion localRotation)
            {
                GameObject prefab = FindPrefab(name);
                if (prefab == null) return null;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                go.transform.localPosition = localPosition;
                go.transform.localRotation = localRotation;
                return go;
            }

            private static bool TryGetBounds(GameObject go, out Bounds bounds)
            {
                bounds = default;
                bool any = false;
                foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
                {
                    if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                    if (!any) { bounds = r.bounds; any = true; }
                    else bounds.Encapsulate(r.bounds);
                }

                return any;
            }

            public void Finish()
            {
                FinalizeColliders();
                PlaceFixtures();

                var component = root.gameObject.AddComponent<RoomDoorways>();
                component.builtCellSize = CellSize;
                component.doorways = doorways.ToArray();
            }

            // Ceiling fixture grid (every 3rd one "broken" = missing), plus gallery fixtures.
            private void PlaceFixtures()
            {
                var fixture = AssetDatabase.LoadAssetAtPath<GameObject>(FixturePath);
                if (fixture == null) return;

                int nx = Mathf.Max(1, Mathf.RoundToInt(W / 7.5f));
                int nz = Mathf.Max(1, Mathf.RoundToInt(D / 7.5f));
                var positions = new List<Vector3>();
                for (int ix = 0; ix < nx; ix++)
                {
                    for (int iz = 0; iz < nz; iz++)
                    {
                        if ((ix * 2 + iz) % 3 == 2) continue; // broken fixture
                        float x = -HalfW + (ix + 0.5f) * W / nx;
                        float z = -HalfD + (iz + 0.5f) * D / nz;
                        if (InCeilingHole(x, z)) continue;
                        positions.Add(new Vector3(x, H - 0.02f, z));
                    }
                }

                positions.AddRange(extraFixtures);
                foreach (Vector3 p in positions)
                {
                    var fixtureInstance = (GameObject)PrefabUtility.InstantiatePrefab(fixture, lights);
                    fixtureInstance.transform.localPosition = p;
                    foreach (Light l in fixtureInstance.GetComponentsInChildren<Light>(true))
                    {
                        l.intensity *= spec.LightIntensity;
                        if (p.y > RowHeight) l.range = Mathf.Max(l.range, H + 6f);
                    }
                }
            }
        }
    }
}
