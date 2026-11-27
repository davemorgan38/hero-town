using System;
using System.Collections.Generic;
using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;

namespace HeroTown.Content
{
    // ScriptableObject versions of the simulation's definitions. Designers edit these in the Inspector
    // (with Odin); ContentDatabase.Build() turns them into the plain C# defs the simulation runs on.
    // Unity needs each ScriptableObject class in its own file named after the class.

    /// <summary>Base for every piece of game content: a stable id plus a display name.</summary>
    public abstract class ContentAsset : ScriptableObject
    {
        [BoxGroup("Identity"), SerializeField, Required]
        [Tooltip("Stable id used by code and save files. Don't change it once players have saves.")]
        string id;

        [BoxGroup("Identity"), SerializeField]
        [Tooltip("Shown to players. Leave empty to use the asset's file name.")]
        string displayName;

        public string Id => id;
        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;

        protected virtual void OnValidate()
        {
            if (string.IsNullOrEmpty(id)) id = name.Trim().ToLowerInvariant().Replace(' ', '_');
        }

#if UNITY_EDITOR
        /// <summary>Editor-only: lets tools set the identity fields directly.</summary>
        public void EditorSetIdentity(string newId, string newDisplayName)
        {
            id = newId;
            displayName = newDisplayName;
        }
#endif

        /// <summary>Adds human-readable problems with this asset to <paramref name="errors"/>.</summary>
        public virtual void Validate(List<string> errors)
        {
            if (string.IsNullOrWhiteSpace(id)) errors.Add($"{name}: id is empty");
        }

        protected void Require(List<string> errors, UnityEngine.Object reference, string field)
        {
            if (reference == null) errors.Add($"{name}: {field} is not set");
        }

        protected void RequireStacks(List<string> errors, IEnumerable<ItemStack> stacks, string field)
        {
            foreach (var stack in stacks)
            {
                if (stack.Item == null) errors.Add($"{name}: {field} has an empty item slot");
                if (stack.Amount < 1) errors.Add($"{name}: {field} has an amount below 1");
            }
        }
    }

    /// <summary>An item and an amount, e.g. 3 Wood.</summary>
    [Serializable]
    public struct ItemStack
    {
        [HorizontalGroup, HideLabel, Required] public ItemAsset Item;
        [HorizontalGroup(80), HideLabel, MinValue(1)] public int Amount;

        public ItemStack(ItemAsset item, int amount)
        {
            Item = item;
            Amount = amount;
        }

        public ItemAmount ToSim() => new ItemAmount(Item != null ? Item.Id : null, Amount);
    }
}
