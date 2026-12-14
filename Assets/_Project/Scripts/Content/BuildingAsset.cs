using System;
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
        [BoxGroup("Production"), Tooltip("Right-click it to make one by hand (simple early buildings with one recipe; later ones need workers).")]
        public bool HandWorkable;

        [BoxGroup("Storage"), MinValue(1), Tooltip("Max of each item held in the output store.")] public int OutputCapacity = 5;
        [BoxGroup("Storage"), MinValue(1), Tooltip("Max of each ingredient held while waiting to be processed.")] public int InputCapacity = 10;
        [BoxGroup("Storage"), FormerlySerializedAs("IsTownStore"), Tooltip("This is the town itself: deliveries here go into the town's shared stock.")] public bool IsTown;
        [BoxGroup("Storage"), Tooltip("Heroes sell battle loot here: the town pays gold and the loot goes into its stock.")] public bool BuysLoot;

        [BoxGroup("Workers"), MinValue(0), Tooltip("Production workers for full speed (0 = runs without workers).")] public int WorkerSlots;
        [BoxGroup("Workers"), MinValue(0), Tooltip("Workers who can live here.")] public int Housing;

        [AssetsOnly, Tooltip("Optional model. Placeholder shapes are used when empty.")] public GameObject Prefab;

        [Serializable]
        public sealed class LevelModel
        {
            [MinValue(2)] public int TownLevel = 2;
            [AssetsOnly, Required] public GameObject Prefab;
        }

        [TableList, Tooltip("Models that take over as the town levels up (the town square's landmark is rebuilt this way). Below the lowest level it uses Prefab.")]
        public List<LevelModel> LevelPrefabs = new List<LevelModel>();

        [Tooltip("Stays locked until this boss has been beaten (the Chandler after the Barrow Boar). Empty = no boss needed.")]
        public EnemyAsset UnlockedByBoss;

        [Serializable]
        public sealed class Upgrade
        {
            public List<ItemStack> Cost = new List<ItemStack>();
        }

        [BoxGroup("Guild"), Tooltip("This is the guild for a hero class: heroes of the class come once it's built, and its levels unlock the class's town cards.")]
        public HeroClassAsset GuildClass;
        [BoxGroup("Guild"), Tooltip("Each upgrade's cost, in order (the first takes it to level 2).")]
        public List<Upgrade> Upgrades = new List<Upgrade>();

        public BuildingDef ToSim() => new BuildingDef
        {
            Id = Id,
            Name = DisplayName,
            Description = Description,
            Placement = Placement,
            Cost = Cost.Select(c => c.ToSim()).ToArray(),
            HandWorkable = HandWorkable,
            OutputCapacity = OutputCapacity,
            InputCapacity = InputCapacity,
            WorkerSlots = WorkerSlots,
            AutoRecipeId = AutoRecipe != null ? AutoRecipe.Id : null,
            RequiredNodeId = RequiredNode != null ? RequiredNode.Id : null,
            RequiredTerrain = RestrictTerrain ? RequiredTerrain : (Terrain?)null,
            UsesTownStock = UsesTownStock,
            IsTown = IsTown,
            Housing = Housing,
            MaxCount = MaxCount,
            Buildable = Buildable,
            BuysLoot = BuysLoot,
            UnlockedByBoss = UnlockedByBoss != null ? UnlockedByBoss.Id : null,
            GuildClass = GuildClass != null ? GuildClass.Id : null,
            UpgradeCosts = Upgrades.Where(u => u != null).Select(u => u.Cost.Select(c => c.ToSim()).ToArray()).ToArray(),
        };

        public override void Validate(List<string> errors)
        {
            base.Validate(errors);
            RequireStacks(errors, Cost, nameof(Cost));
            foreach (var u in Upgrades.Where(u => u != null)) RequireStacks(errors, u.Cost, nameof(Upgrades));
            if (HandWorkable && AutoRecipe == null) errors.Add($"{name}: hand-workable but has no recipe to make");
            if (AutoRecipe != null && WorkerSlots == 0 && RequiredNode != null)
                errors.Add($"{name}: gathers from a node but has no worker slots");
        }
    }
}
