using UnityEngine;

namespace OskarMike.MapGeneration
{
    public enum RoomSide
    {
        North, // +Z
        East,  // +X
        South, // -Z
        West   // -X
    }

    // On a room prefab: each side has a "closed" wall piece and an "open" doorway piece
    // at the side's centre. ProceduralMapGenerator opens the sides that have a corridor.
    public sealed class RoomDoorways : MonoBehaviour
    {
        [System.Serializable]
        public struct Doorway
        {
            public RoomSide side;
            public GameObject closed;
            public GameObject open;
        }

        [Tooltip("이 방 프리팹을 만들 때 쓴 격자 셀 크기(m). 생성기의 cellSize와 다르면 경고합니다.")]
        public float builtCellSize = 5f;
        public Doorway[] doorways = new Doorway[0];

        public void CloseAll()
        {
            for (int i = 0; i < doorways.Length; i++)
                Apply(doorways[i], false);
        }

        public void SetOpen(RoomSide side, bool open)
        {
            for (int i = 0; i < doorways.Length; i++)
            {
                if (doorways[i].side == side)
                    Apply(doorways[i], open);
            }
        }

        private static void Apply(Doorway doorway, bool open)
        {
            if (doorway.closed != null) doorway.closed.SetActive(!open);
            if (doorway.open != null) doorway.open.SetActive(open);
        }

        public static RoomSide SideFromDirection(Vector3 localDirection)
        {
            if (Mathf.Abs(localDirection.x) > Mathf.Abs(localDirection.z))
                return localDirection.x >= 0f ? RoomSide.East : RoomSide.West;
            return localDirection.z >= 0f ? RoomSide.North : RoomSide.South;
        }
    }
}
