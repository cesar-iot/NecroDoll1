
using UnityEngine;
using System.Collections.Generic;

public class EnemyDrop : MonoBehaviour
{
    // Numeric values intentionally match the old prefab/save mapping.
    public enum DropType
    {
        AxeMaterial = 0,
        ShovelMaterial = 1,
        UmbrellaMaterial = 2
    }

    [Header("DROP")]
    [SerializeField] private DropType dropType;
    [SerializeField] private int amount = 1;
    [SerializeField, Range(0f, 1f)]
    private float dropChance = 1f;

    [Header("LOOT PREFAB")]
    [SerializeField] private GameObject lootPrefab;

    [Header("SPAWN")]
    [SerializeField] private float spawnHeight = 0.5f;
    [SerializeField] private float scatterRadius = 0.4f;

    private bool dropProcessed;
    private static readonly Dictionary<MaterialType, GameObject> lootPrefabsByMaterial = new Dictionary<MaterialType, GameObject>();

    public static void RegisterLootPrefab(GameObject enemyPrefab)
    {
        if (enemyPrefab == null) return;
        EnemyDrop drop = enemyPrefab.GetComponent<EnemyDrop>();
        if (drop == null) drop = enemyPrefab.GetComponentInChildren<EnemyDrop>(true);
        if (drop == null || drop.lootPrefab == null) return;
        lootPrefabsByMaterial[ConvertDropTypeStatic(drop.dropType)] = drop.lootPrefab;
    }

    public static GameObject GetLootPrefab(MaterialType type)
    {
        return lootPrefabsByMaterial.TryGetValue(type, out GameObject prefab) ? prefab : null;
    }

    private static MaterialType ConvertDropTypeStatic(DropType type)
    {
        switch (type)
        {
            case DropType.ShovelMaterial: return MaterialType.ShovelMaterial;
            case DropType.UmbrellaMaterial: return MaterialType.UmbrellaMaterial;
            default: return MaterialType.AxeMaterial;
        }
    }


    public void Drop()
    {
        if (dropProcessed)
            return;

        dropProcessed = true;

        if (lootPrefab == null)
        {
            Debug.LogWarning("EnemyDrop: Loot Prefab manquant sur " + gameObject.name + ". Assigne un prefab avec LootPickup ou MaterialLootPickup.", this);
            return;
        }

        if (Random.value > dropChance)
            return;

        Vector2 offset =
            Random.insideUnitCircle * scatterRadius;

        Vector3 spawnPosition = transform.position +
            new Vector3(offset.x, spawnHeight, offset.y);

        GameObject loot = Instantiate(
            lootPrefab,
            spawnPosition,
            Quaternion.identity
        );

        // Pickups should rest on the walkable surface, not fall indefinitely when an existing
        // prefab uses only trigger colliders. Their rotation animation remains purely visual.
        GroundMovementUtility.SnapToGround(loot.transform, 5f, 18f);
        Rigidbody lootBody = loot.GetComponent<Rigidbody>();
        if (lootBody != null)
        {
            lootBody.linearVelocity = Vector3.zero;
            lootBody.angularVelocity = Vector3.zero;
            lootBody.useGravity = false;
            lootBody.isKinematic = true;
        }

        LootPickup pickup = loot.GetComponent<LootPickup>();
        if (pickup == null)
            pickup = loot.GetComponentInChildren<LootPickup>(true);

        if (pickup != null)
        {
            pickup.InitializeMaterial(ConvertDropType(dropType), amount);
            return;
        }

        MaterialLootPickup legacyPickup = loot.GetComponent<MaterialLootPickup>();
        if (legacyPickup == null)
            legacyPickup = loot.GetComponentInChildren<MaterialLootPickup>(true);
        if (legacyPickup != null)
        {
            legacyPickup.Initialize(ConvertDropType(dropType), amount);
            return;
        }

        Debug.LogError("Loot Prefab needs LootPickup or MaterialLootPickup.");
        Destroy(loot);
    }

    private MaterialType ConvertDropType(DropType type)
    {
        switch (type)
        {
            case DropType.AxeMaterial:
                return MaterialType.AxeMaterial;

            case DropType.ShovelMaterial:
                return MaterialType.ShovelMaterial;

            case DropType.UmbrellaMaterial:
                return MaterialType.UmbrellaMaterial;

            default:
                return MaterialType.AxeMaterial;
        }
    }
}
