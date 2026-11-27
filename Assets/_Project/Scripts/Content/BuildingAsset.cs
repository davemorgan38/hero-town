using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;

namespace HeroTown.Content
{
    [CreateAssetMenu(menuName = "Hero Town/Building", order = 3)]
    public sealed class BuildingAsset : ContentAsset
    {
        [TextArea] public string Description;
        public MapKind Placement;
        public List<ItemStack> Cost = new List<ItemStack>();
        public List<RecipeAsset> Recipes = new List<RecipeAsset>();
        [MinValue(1), Tooltip("Max of each item held in the output store.")] public int OutputCapacity = 5;
        [MinValue(0)] public int WorkerSlots;
        [AssetsOnly, Tooltip("Optional model. Placeholder shapes are used when empty.")] public GameObject Prefab;

        public BuildingDef ToSim() => new BuildingDef
        {
            Id = Id,
            Name = DisplayName,
            Description = Description,
            Placement = Placement,
            Cost = Cost.Select(c => c.ToSim()).ToArray(),
            RecipeIds = Recipes.Where(r => r != null).Select(r => r.Id).ToArray(),
            OutputCapacity = OutputCapacity,
            WorkerSlots = WorkerSlots,
        };

        public override void Validate(List<string> errors)
        {
            base.Validate(errors);
            RequireStacks(errors, Cost, nameof(Cost));
            if (Recipes.Any(r => r == null)) errors.Add($"{name}: Recipes has an empty slot");
        }
    }
}
