using System.Collections.Generic;
using UnityEngine;

namespace OskarMike.MapGeneration
{
    // Grid layout: rooms are placed on grid slots first (grown from the lobby slot),
    // then adjacent occupied slots are connected by straight corridors
    // (random spanning tree + optional loop edges).
    public partial class ProceduralMapGenerator
    {
        [Header("Grid Layout")]
        [Min(1)] public int gridColumns = 5;
        [Min(1)] public int gridRows = 4;
        [Tooltip("인접한 두 칸의 방 사이 복도 길이(격자 셀 단위). 칸 간격 = 풀에서 가장 큰 방 크기 + 이 값.")]
        [Min(1)] public int corridorGapCells = 2;
        [Tooltip("신장 트리에 포함되지 않은 인접 칸 쌍에 복도를 추가할 확률(순환 경로).")]
        [Range(0f, 1f)] public float extraLoopChance = 0.2f;

        // Serialized so a map generated in the editor and saved in the scene keeps them.
        [SerializeField, HideInInspector] private int lobbyRoomIndex = -1;
        [SerializeField, HideInInspector] private int serverRoomIndex = -1;

        public int LobbyRoomIndex { get => lobbyRoomIndex; private set => lobbyRoomIndex = value; }
        public int ServerRoomIndex { get => serverRoomIndex; private set => serverRoomIndex = value; }

        private struct GridEdge
        {
            public int a;
            public int b;
            public bool isLoop;
        }

        private static readonly Vector2Int[] GridNeighborDirs =
        {
            new Vector2Int(1, 0),
            new Vector2Int(-1, 0),
            new Vector2Int(0, 1),
            new Vector2Int(0, -1)
        };

        private void OnValidateGrid()
        {
            gridColumns = Mathf.Max(1, gridColumns);
            gridRows = Mathf.Max(1, gridRows);
            corridorGapCells = Mathf.Max(1, corridorGapCells);
            extraLoopChance = Mathf.Clamp01(extraLoopChance);
        }

        private bool ValidateGridSettings()
        {
            if (gridColumns * gridRows < 2)
            {
                Debug.LogError("[MapGen] Grid needs at least 2 slots (gridColumns × gridRows).");
                return false;
            }

            if (roomCount < 2)
            {
                Debug.LogError("[MapGen] Grid layout needs roomCount >= 2 (lobby + server room).");
                return false;
            }

            if (!roomPool.HasType(RoomType.Normal))
            {
                Debug.LogError("[MapGen] RoomPool has no Normal room preset.");
                return false;
            }

            if (!roomPool.HasType(RoomType.Lobby))
                Debug.LogWarning("[MapGen] RoomPool has no Lobby preset. A Normal room is used instead.");
            if (!roomPool.HasType(RoomType.ServerRoom))
                Debug.LogWarning("[MapGen] RoomPool has no ServerRoom preset. A Normal room is used instead.");

            return true;
        }

        private void GenerateGrid(Transform root)
        {
            int cols = gridColumns;
            int rows = gridRows;
            int slotCount = cols * rows;
            int targetRooms = Mathf.Clamp(roomCount, 2, slotCount);

            int maxRoomCells = 1;
            foreach (RoomConfig config in roomPool.rooms)
                maxRoomCells = Mathf.Max(maxRoomCells, Mathf.Max(config.size.x, config.size.y));
            int pitch = maxRoomCells + corridorGapCells;

            // 1) Lobby on a random outer slot.
            var edgeSlots = new List<int>();
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < cols; x++)
                {
                    if (x == 0 || y == 0 || x == cols - 1 || y == rows - 1)
                        edgeSlots.Add(y * cols + x);
                }
            }

            int lobbySlot = edgeSlots[rng.Next(edgeSlots.Count)];

            // 2) Grow occupied slots from the lobby; every growth step is a tree edge.
            var occupied = new List<int> { lobbySlot };
            var isOccupied = new bool[slotCount];
            isOccupied[lobbySlot] = true;
            var edges = new List<GridEdge>();
            var frontier = new List<Vector2Int>(); // x = from slot, y = to slot

            while (occupied.Count < targetRooms)
            {
                frontier.Clear();
                foreach (int slot in occupied)
                {
                    foreach (int neighbor in GetGridNeighbors(slot, cols, rows))
                    {
                        if (!isOccupied[neighbor])
                            frontier.Add(new Vector2Int(slot, neighbor));
                    }
                }

                if (frontier.Count == 0)
                    break;

                Vector2Int pick = frontier[rng.Next(frontier.Count)];
                isOccupied[pick.y] = true;
                occupied.Add(pick.y);
                edges.Add(new GridEdge { a = pick.x, b = pick.y, isLoop = false });
            }

            // 3) Optional loop edges between adjacent occupied slots not yet connected.
            int treeEdgeCount = edges.Count;
            foreach (int slot in occupied)
            {
                foreach (int neighbor in GetGridNeighbors(slot, cols, rows))
                {
                    if (neighbor <= slot || !isOccupied[neighbor] || HasGridEdge(edges, slot, neighbor))
                        continue;
                    if (rng.NextDouble() < extraLoopChance)
                        edges.Add(new GridEdge { a = slot, b = neighbor, isLoop = true });
                }
            }

            // 4) Server room = farthest slot from the lobby along corridors (BFS).
            int serverSlot = FindFarthestSlot(lobbySlot, occupied, edges, slotCount);

            // 5) Place rooms (lobby first so room index 0 is the lobby).
            var slotToRoom = new Dictionary<int, int>();
            foreach (int slot in occupied)
            {
                RoomType type = slot == lobbySlot ? RoomType.Lobby
                    : slot == serverSlot ? RoomType.ServerRoom
                    : RoomType.Normal;

                RoomConfig config = roomPool.PickRandom(rng, type)
                    ?? roomPool.PickRandom(rng, RoomType.Normal)
                    ?? roomPool.PickRandom(rng);

                Vector2Int gridPos = new Vector2Int(slot % cols, slot / cols) * pitch;
                int roomIndex = placedRooms.Count;
                PlacedRoomData room = PlaceRoom(config, gridPos, root, roomIndex);
                if (room.instance != null)
                    room.instance.name = $"Room_{roomIndex}_{type}_{config.name}";
                placedRooms.Add(room);
                slotToRoom[slot] = roomIndex;

                if (slot == lobbySlot) LobbyRoomIndex = roomIndex;
                if (slot == serverSlot) ServerRoomIndex = roomIndex;
            }

            // 6) Straight corridors between facing walls.
            foreach (GridEdge edge in edges)
            {
                int ia = slotToRoom[edge.a];
                int ib = slotToRoom[edge.b];
                PlacedRoomData roomA = placedRooms[ia];
                PlacedRoomData roomB = placedRooms[ib];

                Vector3 dir = roomB.worldPos - roomA.worldPos;
                dir.y = 0f;
                dir.Normalize();
                bool alongX = Mathf.Abs(dir.x) > Mathf.Abs(dir.z);

                float halfA = (alongX ? roomA.size.x : roomA.size.y) * cellSize * 0.5f;
                float halfB = (alongX ? roomB.size.x : roomB.size.y) * cellSize * 0.5f;
                Vector3 doorA = roomA.worldPos + dir * halfA;
                Vector3 doorB = roomB.worldPos - dir * halfB;
                doorA.y = 0f;
                doorB.y = 0f;
                Vector3 mid = (doorA + doorB) * 0.5f;

                corridors.Add(BuildCorridor(doorA, mid, mid, mid, doorB, ia, ib, root));
            }

            Debug.Log(
                $"[MapGen] Grid {cols}x{rows} (pitch {pitch} cells): {placedRooms.Count}/{roomCount} rooms, " +
                $"{corridors.Count} corridors (tree {treeEdgeCount}, loop {corridors.Count - treeEdgeCount}). " +
                $"Lobby=room {LobbyRoomIndex}, ServerRoom=room {ServerRoomIndex}, Seed={EffectiveSeed}.");
        }

        // Keeps the prefab link in edit mode so a map saved in the scene stays small
        // and picks up rebuilt room prefabs.
        private static GameObject InstantiateRoomPrefab(GameObject prefab, Vector3 position, Transform parent)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                var instance = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab, parent);
                instance.transform.SetPositionAndRotation(position, Quaternion.identity);
                return instance;
            }
#endif
            return Instantiate(prefab, position, Quaternion.identity, parent);
        }

        // Opens the doorway on each room side that a corridor ends at; all other sides stay walled.
        private void ApplyRoomDoorways()
        {
            var doorways = new RoomDoorways[placedRooms.Count];
            for (int i = 0; i < placedRooms.Count; i++)
            {
                GameObject instance = placedRooms[i].instance;
                if (instance == null) continue;
                doorways[i] = instance.GetComponent<RoomDoorways>();
                if (doorways[i] == null) continue;
                doorways[i].CloseAll();
                if (!Mathf.Approximately(doorways[i].builtCellSize, cellSize))
                {
                    Debug.LogWarning($"[MapGen] Room prefab '{instance.name}' was built for cellSize " +
                                     $"{doorways[i].builtCellSize}, but the generator uses {cellSize}. Walls will not line up.");
                }
            }

            foreach (CorridorData corridor in corridors)
            {
                OpenDoorway(doorways, corridor.roomAIndex, corridor.start);
                OpenDoorway(doorways, corridor.roomBIndex, corridor.end);
            }
        }

        private void OpenDoorway(RoomDoorways[] doorways, int roomIndex, Vector3 doorPosition)
        {
            if (roomIndex < 0 || roomIndex >= doorways.Length || doorways[roomIndex] == null)
                return;

            Vector3 local = doorPosition - placedRooms[roomIndex].worldPos;
            doorways[roomIndex].SetOpen(RoomDoorways.SideFromDirection(local), true);
        }

        private static IEnumerable<int> GetGridNeighbors(int slot, int cols, int rows)
        {
            int x = slot % cols;
            int y = slot / cols;
            foreach (Vector2Int d in GridNeighborDirs)
            {
                int nx = x + d.x;
                int ny = y + d.y;
                if (nx >= 0 && ny >= 0 && nx < cols && ny < rows)
                    yield return ny * cols + nx;
            }
        }

        private static bool HasGridEdge(List<GridEdge> edges, int a, int b)
        {
            foreach (GridEdge e in edges)
            {
                if ((e.a == a && e.b == b) || (e.a == b && e.b == a))
                    return true;
            }

            return false;
        }

        private int FindFarthestSlot(int start, List<int> occupied, List<GridEdge> edges, int slotCount)
        {
            var adjacency = new Dictionary<int, List<int>>();
            foreach (int slot in occupied)
                adjacency[slot] = new List<int>();
            foreach (GridEdge e in edges)
            {
                adjacency[e.a].Add(e.b);
                adjacency[e.b].Add(e.a);
            }

            var distance = new int[slotCount];
            for (int i = 0; i < slotCount; i++)
                distance[i] = -1;

            var queue = new Queue<int>();
            queue.Enqueue(start);
            distance[start] = 0;
            int maxDistance = 0;
            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                foreach (int next in adjacency[current])
                {
                    if (distance[next] >= 0) continue;
                    distance[next] = distance[current] + 1;
                    maxDistance = Mathf.Max(maxDistance, distance[next]);
                    queue.Enqueue(next);
                }
            }

            var farthest = new List<int>();
            foreach (int slot in occupied)
            {
                if (slot != start && distance[slot] == maxDistance)
                    farthest.Add(slot);
            }

            return farthest.Count > 0 ? farthest[rng.Next(farthest.Count)] : start;
        }
    }
}
