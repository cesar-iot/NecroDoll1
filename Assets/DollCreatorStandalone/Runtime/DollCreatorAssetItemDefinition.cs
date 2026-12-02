using UnityEngine;

namespace Project.DollCreatorStandalone
{
    /// <summary>
    /// Attach this component to each clothing/accessory prefab in Assets/Prefab/Armoire.
    /// The shared catalog reads these settings so Doll and DollPlayer use the same item data.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DollCreatorAssetItemDefinition : MonoBehaviour
    {
        [Header("Identification")]
        public string id;
        public string displayName;
        public DollCreatorInventoryCategory category;
        public bool isDefault;
        public Sprite preview;

        [Header("Equipment")]
        public DollCreatorRigBindingMode rigBindingMode = DollCreatorRigBindingMode.Automatic;
        public string attachBoneName;
        public string equipSlotId;
        public string colorChannelId;
        public Vector3 localPosition;
        public Vector3 localEulerAngles;
        public Vector3 localScale = Vector3.one;

        [Header("Material and colors")]
        public DollCreatorMaterialProfile materialProfile = new DollCreatorMaterialProfile();
        public DollCreatorPhysicsAssetProfile physicsProfile = new DollCreatorPhysicsAssetProfile();

        public DollCreatorInventoryItem ToInventoryItem()
        {
            return new DollCreatorInventoryItem
            {
                id = string.IsNullOrWhiteSpace(id) ? gameObject.name : id,
                displayName = string.IsNullOrWhiteSpace(displayName) ? gameObject.name : displayName,
                isDefault = isDefault,
                category = category,
                preview = preview,
                prefab = gameObject,
                rigBindingMode = rigBindingMode,
                attachBoneName = attachBoneName,
                equipSlotId = equipSlotId,
                colorChannelId = colorChannelId,
                localPosition = localPosition,
                localEulerAngles = localEulerAngles,
                localScale = localScale,
                materialProfile = materialProfile ?? new DollCreatorMaterialProfile(),
                physicsProfile = physicsProfile ?? new DollCreatorPhysicsAssetProfile()
            };
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (string.IsNullOrWhiteSpace(id)) id = gameObject.name.ToLowerInvariant().Replace(" ", "_");
            if (string.IsNullOrWhiteSpace(displayName)) displayName = gameObject.name;
            if (localScale == Vector3.zero) localScale = Vector3.one;
        }
#endif
    }
}