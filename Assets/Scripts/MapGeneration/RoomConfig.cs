using UnityEngine;
using OskarMike.Items;

namespace OskarMike.MapGeneration
{
    public enum RoomType
    {
        Normal,
        Lobby,
        ServerRoom
    }

    [CreateAssetMenu(menuName = "Map Generation/Room Config")]
    public class RoomConfig : ScriptableObject
    {
        [Tooltip("UI/미니맵에 표시할 방 이름 (한국어).")]
        public string displayName;
        public GameObject prefab;
        public Vector2Int size = Vector2Int.one;
        [Min(1)] public int weight = 1;
        [Tooltip("격자 생성에서 이 방이 쓰이는 역할입니다. 로비는 외곽 1칸, 서버실은 로비에서 가장 먼 1칸, 나머지는 일반 방입니다.")]
        public RoomType roomType = RoomType.Normal;
        [Tooltip("이 방에 적용할 폐품 지역 프로필입니다.")]
        public LootZoneProfile lootZone;
    }
}
