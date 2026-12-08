using System.Collections.Generic;
using UnityEngine;

namespace OskarMike.MapGeneration
{
    [CreateAssetMenu(menuName = "Map Generation/Room Pool")]
    public class RoomPool : ScriptableObject
    {
        public List<RoomConfig> rooms = new List<RoomConfig>();

        public RoomConfig PickRandom(System.Random rng)
        {
            if (rooms.Count == 0) return null;

            int totalWeight = 0;
            foreach (var r in rooms) totalWeight += r.weight;

            int roll = rng.Next(totalWeight);
            int cumulative = 0;
            foreach (var r in rooms)
            {
                cumulative += r.weight;
                if (roll < cumulative) return r;
            }

            return rooms[^1];
        }

        public bool HasType(RoomType type)
        {
            foreach (var r in rooms)
            {
                if (r != null && r.roomType == type)
                    return true;
            }

            return false;
        }

        // Weighted pick among rooms of the given type. Returns null if none exist.
        public RoomConfig PickRandom(System.Random rng, RoomType type)
        {
            int totalWeight = 0;
            foreach (var r in rooms)
            {
                if (r != null && r.roomType == type)
                    totalWeight += Mathf.Max(1, r.weight);
            }

            if (totalWeight <= 0) return null;

            int roll = rng.Next(totalWeight);
            int cumulative = 0;
            RoomConfig last = null;
            foreach (var r in rooms)
            {
                if (r == null || r.roomType != type) continue;
                last = r;
                cumulative += Mathf.Max(1, r.weight);
                if (roll < cumulative) return r;
            }

            return last;
        }
    }
}
