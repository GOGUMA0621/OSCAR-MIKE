using UnityEngine;

namespace OskarMike.Items
{
    // Risk/reward class of a loot spot. NetworkLootSpawner rolls HighValue spots twice and keeps
    // the more valuable result; Supply spots roll from the spawner's supply zone (ammo/meds).
    public enum LootPointTier : byte
    {
        Supply,
        Standard,
        HighValue
    }

    public sealed class LootSpawnPoint : MonoBehaviour
    {
        [Min(1)] [SerializeField] private int selectionWeight = 1;
        [SerializeField] private LootPointTier tier = LootPointTier.Standard;

        public int SelectionWeight => selectionWeight;
        public LootPointTier Tier => tier;

        private void OnValidate() => selectionWeight = Mathf.Max(1, selectionWeight);

        private void OnDrawGizmos()
        {
            Gizmos.color = tier switch
            {
                LootPointTier.Supply => new Color(0.3f, 0.9f, 0.3f, 0.8f),
                LootPointTier.HighValue => new Color(1f, 0.2f, 0.2f, 0.9f),
                _ => new Color(1f, 0.75f, 0.1f, 0.8f)
            };
            Gizmos.DrawWireSphere(transform.position, tier == LootPointTier.HighValue ? 0.3f : 0.2f);
            Gizmos.DrawLine(transform.position, transform.position + transform.up * 0.5f);
        }
    }
}
