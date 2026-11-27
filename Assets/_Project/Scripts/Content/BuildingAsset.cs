using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Serialization;
using Terrain = HeroTown.Simulation.Terrain;

namespace HeroTown.Content
{
    [CreateAssetMenu(menuName = "Hero Town/Building", order = 3)]
    public sealed class BuildingAsset : ContentAsset
    {
        [TextArea] public string Description;
        public MapKind Placement;
        public List<ItemStack> Cost = new List<ItemStack>();
        [MinValue(0), Tooltip("How many can exist per town (0 = unlimited).")] public int MaxCount;
        [Tooltip("Shown in the Build menu. Off for things placed by the map, like the town itself.")] public bool Buildable = true;

        [BoxGroup("Production"), Tooltip("What it makes on its own while staffed. Leave empty for none.")]
        public RecipeAsset AutoRecipe;
        [BoxGroup("Production"), Tooltip("Must be connected (adjacent or by path) to this kind of node to produce.")]
        public NodeAsset RequiredNode;
        [BoxGroup("Production"), Tooltip("Restrict placement to one terrain, e.g. farms on fertile land.")]
        public bool RestrictTerrain;
        [BoxGroup("Production"), ShowIf(nameof(RestrictTerrain))]
        public Terrain RequiredTerrain = Terrain.Fertile;
        [BoxGroup("Production"), FormerlySerializedAs("UsesTownStore"), Tooltip("Takes auto-recipe ingredients from the town's stock instead of deliveries.")]
        public bool UsesTownStock;
        [BoxGroup("Production"), Tooltip("Recipes the player can make by hand from their own inventory.")]
        public List<RecipeAsset> Recipes = new List<RecipeAsset>();

        [BoxGroup("Storage"), MinValue(1), Tooltip("Max of each item held in the output store.")] public int OutputCapacity = 5;
        [BoxGroup("Storage"), MinValue(1), Tooltip("Max of each ingredient held while waiting to be processed.")] public int InputCapacity = 10;
        [BoxGroup("Storage"), FormerlySerializedAs("IsTownStore"), Tooltip("This is the town itself: deliveries here go into the town's shared stock.")] public bool IsTown;
        [BoxGroup("Storage"), Tooltip("Heroes sell battle loot here: the town pays gold and the loot goes into its stock.")] public bool BuysLoot;

        [BoxGroup("Workers"), MinValue(0), Tooltip("Production workers for full speed (0 = runs without workers).")] public int WorkerSlots;
        [BoxGroup("Workers"), MinValue(0), Tooltip("Each carter delivers output to one destination.")] public int CarterSlots;
        [BoxGroup("Workers"), MinValue(0), Tooltip("Workers who can live here.")] public int Housing;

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
            InputCapacity = InputCapacity,
            WorkerSlots = WorkerSlots,
            CarterSlots = CarterSlots,
            AutoRecipeId = AutoRecipe != null ? AutoRecipe.Id : null,
            RequiredNodeId = RequiredNode != null ? RequiredNode.Id : null,
            RequiredTerrain = RestrictTerrain ? RequiredTerrain : (Terrain?)null,
            UsesTownStock = UsesTownStock,
            IsTown = IsTown,
            Housing = Housing,
            MaxCount = MaxCount,
            Buildable = Buildable,
            BuysLoot = BuysLoot,
        };

        public override void Validate(List<string> errors)
        {
            base.Validate(errors);
            RequireStacks(errors, Cost, nameof(Cost));
            if (Recipes.Any(r => r == null)) errors.Add($"{name}: Recipes has an empty slot");
            if (AutoRecipe != null && WorkerSlots == 0 && RequiredNode != null)
                errors.Add($"{name}: gathers from a node but has no worker slots");
            if (CarterSlots > 0 && AutoRecipe == null)
                errors.Add($"{name}: has carter slots but makes nothing to carry");
            if (Placement == MapKind.Town && CarterSlots > 0)
                errors.Add($"{name}: town buildings can't have carters (no paths in town yet)");
        }
    }
}
