using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Serialization;

namespace HeroTown.Content
{
    /// <summary>
    /// The list of every content asset in the game. The game loads this one asset and calls
    /// <see cref="Build"/> to get the simulation's <see cref="ContentDb"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Hero Town/Content Database", order = -100)]
    public sealed class ContentDatabase : ScriptableObject
    {
        [Searchable] public List<ItemAsset> Items = new List<ItemAsset>();
        [Searchable] public List<NodeAsset> Nodes = new List<NodeAsset>();
        [Searchable] public List<RecipeAsset> Recipes = new List<RecipeAsset>();
        [Searchable] public List<BuildingAsset> Buildings = new List<BuildingAsset>();
        [Searchable] public List<CardAsset> Cards = new List<CardAsset>();
        [Searchable] public List<HeroAsset> Heroes = new List<HeroAsset>();
        [Searchable] public List<EnemyAsset> Enemies = new List<EnemyAsset>();
        [Searchable] public List<HeroClassAsset> HeroClasses = new List<HeroClassAsset>();
        [Searchable] public List<SpeciesAsset> Species = new List<SpeciesAsset>();
        [Searchable, Tooltip("Cards for the town's battle deck.")] public List<TownCardAsset> TownCards = new List<TownCardAsset>();
        [Tooltip("Your own cards (the level 0 hero), shuffled into every battle deck.")]
        public List<CardAsset> PlayerDeck = new List<CardAsset>();

        [Tooltip("Models for the ground. Plain coloured hexes are used when empty.")]
        public TileArtAsset TileArt;

        [BoxGroup("Hero Generation"), Tooltip("First names random heroes are drawn from.")]
        public List<string> HeroNames = new List<string>();
        [BoxGroup("Hero Generation"), MinValue(0.1f), SuffixLabel("game hours"), Tooltip("Tutorial pace: time between arrivals at a 3-star rating (faster when rated higher).")]
        public float HeroArrivalHours = 2f;
        [BoxGroup("Hero Generation"), MinValue(0.1f), SuffixLabel("game hours"), Tooltip("After the tutorial: the longest wait for a hero (no reviews yet). There is always at least one hero this often.")]
        public float SlowestArrivalHours = 6f;
        [BoxGroup("Hero Generation"), MinValue(0.1f), SuffixLabel("game hours"), Tooltip("After the tutorial: the shortest wait, reached with many good reviews.")]
        public float FastestArrivalHours = 1f;
        [BoxGroup("Hero Generation"), MinValue(1), Tooltip("No new arrivals while this many heroes are in town.")]
        public int MaxHeroesInTown = 4;
        [BoxGroup("Hero Generation"), Range(0f, 1f), Tooltip("Chance an arrival is a returning hero.")]
        public float ReturnChance = 0.35f;
        [BoxGroup("Town level"), Tooltip("Town score needed for each level from 2 up. Each review adds (stars - 3) x the hero's level.")]
        public int[] TownLevelThresholds = { 20, 50, 100, 175, 275 };
        [BoxGroup("Town level"), MinValue(1), Tooltip("Extra score per level past the end of the list.")]
        public int TownLevelStep = 100;
        [BoxGroup("Town level"), MinValue(1)]
        public int MaxTownLevel = 11;
        [BoxGroup("World"), Range(1, 5), Tooltip("Rings of areas around the town (3 = 37 areas).")]
        public int WorldRadius = 3;
        [BoxGroup("World"), MinValue(1), Tooltip("Most enemies fighting at once; bigger groups come in waves.")]
        public int WaveSize = 3;
        [BoxGroup("World"), MinValue(1), SuffixLabel("game hours"), Tooltip("Time for a group at the edge of your land to gain a member.")]
        public float EnemyGrowthHours = 16f;
        [BoxGroup("World"), MinValue(0)] public int EnemyGrowthMax = 3;
        [BoxGroup("World"), MinValue(0.1f), SuffixLabel("game hours"), Tooltip("Scouting trip length per ring of distance.")]
        public float ScoutHoursPerRing = 2f;
        [BoxGroup("World"), MinValue(1), Tooltip("Hidden things each scout uncovers per trip.")]
        public int RevealsPerScout = 3;
        [BoxGroup("World"), MinValue(0), Tooltip("Food from the town each scout takes on a trip.")]
        public int ScoutProvisions = 1;
        [BoxGroup("World"), Range(0f, 1f), Tooltip("Heroes below this share of their HP after a fight want healing.")]
        public float InjuredBelow = 0.6f;

        [BoxGroup("Hero Generation"), MinValue(0), SuffixLabel("game days"), Tooltip("How long a hero stays away before they might return.")]
        public float MinDaysAway = 1f;

        [BoxGroup("Rules"), Tooltip("Paid per path tile; refunded when removed.")]
        public ItemStack PathCost;
        [BoxGroup("Rules"), MinValue(1), Tooltip("Items a carrier takes per trip.")]
        [FormerlySerializedAs("CarterCapacity")] public int CarrierCapacity = 5;
        [BoxGroup("Rules"), MinValue(0.05f), SuffixLabel("sec/tile"), Tooltip("Carrier walking time per tile off the paths.")]
        public float CarrierSecondsPerTile = 2f;
        [BoxGroup("Rules"), MinValue(0.05f), SuffixLabel("sec/tile"), Tooltip("Carrier walking time per tile along a path.")]
        public float CarrierSecondsPerPathTile = 0.6f;
        [BoxGroup("Rules"), MinValue(0.1f), SuffixLabel("game hours"), Tooltip("How long a prioritised resource stays first for the carriers.")]
        public float PriorityHours = 2f;
        [BoxGroup("Rules"), MinValue(1), SuffixLabel("game hours"), Tooltip("Workers are fed and paid this often.")]
        public float PaydayHours = 12f;
        [BoxGroup("Rules"), MinValue(0), Tooltip("Food each worker eats per payday, from the town.")]
        public int WorkerFoodPerPayday = 1;
        [BoxGroup("Rules"), MinValue(0), Tooltip("Gold each worker is paid per payday.")]
        public int WorkerGoldPerPayday;
        [BoxGroup("Rules"), MinValue(0.1f), SuffixLabel("game hours"), Tooltip("Time for a new worker to fill an empty bed.")]
        public float WorkerArrivalHours = 1f;

        Dictionary<string, GameObject> prefabs;

        public IEnumerable<ContentAsset> All =>
            Items.Cast<ContentAsset>().Concat(Nodes).Concat(Recipes).Concat(Buildings)
                 .Concat(Cards).Concat(Heroes).Concat(Enemies).Concat(HeroClasses).Concat(Species).Concat(TownCards);

        /// <summary>Converts the assets into the simulation's plain C# definitions.</summary>
        public ContentDb Build()
        {
            var db = new ContentDb();
            foreach (var a in Items.Where(a => a != null)) db.Items.Add(a.ToSim());
            foreach (var a in Nodes.Where(a => a != null)) db.Nodes.Add(a.ToSim());
            foreach (var a in Recipes.Where(a => a != null)) db.Recipes.Add(a.ToSim());
            foreach (var a in Buildings.Where(a => a != null)) db.Buildings.Add(a.ToSim());
            foreach (var a in Cards.Where(a => a != null)) db.Cards.Add(a.ToSim());
            foreach (var a in Heroes.Where(a => a != null)) db.Heroes.Add(a.ToSim());
            foreach (var a in Enemies.Where(a => a != null)) db.Enemies.Add(a.ToSim());
            foreach (var a in HeroClasses.Where(a => a != null)) db.HeroClasses.Add(a.ToSim());
            foreach (var a in Species.Where(a => a != null)) db.Species.Add(a.ToSim());
            foreach (var a in TownCards.Where(a => a != null)) db.TownCards.Add(a.ToSim());
            db.HeroNames = HeroNames.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
            db.PlayerCardIds = PlayerDeck.Where(c => c != null).Select(c => c.Id).ToArray();
            db.Rules = new GameRules
            {
                PathCost = PathCost.ToSim(),
                CarrierCapacity = CarrierCapacity,
                CarrierSecondsPerTile = CarrierSecondsPerTile,
                CarrierSecondsPerPathTile = CarrierSecondsPerPathTile,
                PriorityHours = PriorityHours,
                PaydayHours = PaydayHours,
                WorkerFoodPerPayday = WorkerFoodPerPayday,
                WorkerGoldPerPayday = WorkerGoldPerPayday,
                WorkerArrivalHours = WorkerArrivalHours,
                HeroArrivalHours = HeroArrivalHours,
                SlowestArrivalHours = SlowestArrivalHours,
                FastestArrivalHours = FastestArrivalHours,
                MaxHeroesInTown = MaxHeroesInTown,
                ReturnChance = ReturnChance,
                TownLevelThresholds = TownLevelThresholds,
                TownLevelStep = TownLevelStep,
                MaxTownLevel = MaxTownLevel,
                MinDaysAway = MinDaysAway,
                WorldRadius = WorldRadius,
                WaveSize = WaveSize,
                EnemyGrowthHours = EnemyGrowthHours,
                EnemyGrowthMax = EnemyGrowthMax,
                ScoutHoursPerRing = ScoutHoursPerRing,
                RevealsPerScout = RevealsPerScout,
                ScoutProvisions = ScoutProvisions,
                InjuredBelow = InjuredBelow,
            };
            return db;
        }

        /// <summary>Placeholder tunic colour for a hero of this class name (blue if unknown).</summary>
        public Color ColourForClass(string className)
        {
            var heroClass = HeroClasses.FirstOrDefault(c => c != null && c.DisplayName == className);
            return heroClass != null ? heroClass.Colour : new Color(0.25f, 0.45f, 0.85f);
        }

        /// <summary>The model to show for a node, building, hero or enemy id, or null to use a placeholder.</summary>
        /// <summary>The <see cref="PrefabFor"/> key for a hero class's model (random heroes use their class's).</summary>
        /// <summary>The <see cref="PrefabFor"/> key for a node's model in one biome.</summary>
        public static string BiomeKey(string id, Biome biome) => id + "@" + biome;

        /// <summary>The <see cref="PrefabFor"/> key for a building's model from a town level on.</summary>
        public static string LevelKey(string id, int townLevel) => id + "#L" + townLevel;

        public static string ClassKey(string className) => "class:" + className;

        public GameObject PrefabFor(string id)
        {
            if (prefabs == null)
            {
                prefabs = new Dictionary<string, GameObject>();
                void Add(string key, GameObject prefab)
                {
                    if (key != null && prefab != null) prefabs[key] = prefab;
                }
                foreach (var a in Nodes.Where(a => a != null)) Add(a.Id, a.Prefab);
                foreach (var a in Nodes.Where(a => a != null))
                    foreach (var v in a.BiomePrefabs.Where(v => v != null)) Add(BiomeKey(a.Id, v.Biome), v.Prefab);
                foreach (var a in Buildings.Where(a => a != null)) Add(a.Id, a.Prefab);
                foreach (var a in Buildings.Where(a => a != null))
                    foreach (var v in a.LevelPrefabs.Where(v => v != null)) Add(LevelKey(a.Id, v.TownLevel), v.Prefab);
                foreach (var a in Heroes.Where(a => a != null)) Add(a.Id, a.Prefab);
                foreach (var a in Enemies.Where(a => a != null)) Add(a.Id, a.Prefab);
                foreach (var a in HeroClasses.Where(a => a != null)) Add(ClassKey(a.DisplayName), a.Prefab);
            }
            return id != null && prefabs.TryGetValue(id, out var p) ? p : null;
        }

        /// <summary>Every problem with the content, in plain English. Empty means all good.</summary>
        public List<string> Validate()
        {
            var errors = new List<string>();
            void CheckNulls<T>(List<T> list, string listName) where T : Object
            {
                if (list.Any(x => x == null)) errors.Add($"Database: {listName} has an empty slot");
            }
            CheckNulls(Items, nameof(Items));
            CheckNulls(Nodes, nameof(Nodes));
            CheckNulls(Recipes, nameof(Recipes));
            CheckNulls(Buildings, nameof(Buildings));
            CheckNulls(Cards, nameof(Cards));
            CheckNulls(Heroes, nameof(Heroes));
            CheckNulls(Enemies, nameof(Enemies));
            CheckNulls(HeroClasses, nameof(HeroClasses));
            CheckNulls(TownCards, nameof(TownCards));

            var all = All.Where(a => a != null).ToList();
            foreach (var asset in all) asset.Validate(errors);

            foreach (var dupe in all.Where(a => !string.IsNullOrEmpty(a.Id)).GroupBy(a => a.Id).Where(g => g.Count() > 1))
                errors.Add($"Duplicate id '{dupe.Key}' used by: {string.Join(", ", dupe.Select(a => a.name))}");

            // Anything referenced must also be registered here, or the game can't find it at runtime.
            var registered = new HashSet<ContentAsset>(all);
            void MustBeRegistered(ContentAsset owner, ContentAsset referenced)
            {
                if (referenced != null && !registered.Contains(referenced))
                    errors.Add($"{owner.name} uses {referenced.name}, which is not in the Content Database");
            }
            foreach (var n in Nodes.Where(a => a != null)) MustBeRegistered(n, n.Yield);
            foreach (var r in Recipes.Where(a => a != null))
            {
                foreach (var i in r.Inputs) MustBeRegistered(r, i.Item);
                MustBeRegistered(r, r.Output.Item);
            }
            foreach (var b in Buildings.Where(a => a != null))
            {
                foreach (var c in b.Cost) MustBeRegistered(b, c.Item);
                MustBeRegistered(b, b.AutoRecipe);
                MustBeRegistered(b, b.RequiredNode);
            }
            if (PathCost.Item == null) errors.Add("Database: Rules > Path Cost has no item");
            else if (!registered.Contains(PathCost.Item)) errors.Add($"Database: Path Cost uses {PathCost.Item.name}, which is not in the Content Database");
            if (Buildings.Count(b => b != null && b.IsTown) > 1) errors.Add("Database: more than one building is marked as the town");
            foreach (var c in HeroClasses.Where(a => a != null))
                foreach (var card in c.Cards) MustBeRegistered(c, card);
            if (HeroClasses.Count > 0 && (!Species.Any(s => s != null && s.Unlock == SpeciesUnlock.Start) || HeroNames.Count == 0))
                errors.Add("Database: heroes need at least one starting species and one name");
            foreach (var h in Heroes.Where(a => a != null))
            {
                foreach (var c in h.Cards) MustBeRegistered(h, c);
            }

            return errors;
        }

        void OnValidate() => prefabs = null;

#if UNITY_EDITOR
        [PropertyOrder(-10), ButtonGroup("Tools"), Button("Collect all content assets")]
        void CollectAll()
        {
            List<T> Find<T>() where T : ContentAsset =>
                UnityEditor.AssetDatabase.FindAssets($"t:{typeof(T).Name}")
                    .Select(g => UnityEditor.AssetDatabase.LoadAssetAtPath<T>(UnityEditor.AssetDatabase.GUIDToAssetPath(g)))
                    .Where(a => a != null).OrderBy(a => a.name).ToList();
            Items = Find<ItemAsset>();
            Nodes = Find<NodeAsset>();
            Recipes = Find<RecipeAsset>();
            Buildings = Find<BuildingAsset>();
            Cards = Find<CardAsset>();
            Heroes = Find<HeroAsset>();
            Enemies = Find<EnemyAsset>();
            HeroClasses = Find<HeroClassAsset>();
            Species = Find<SpeciesAsset>();
            UnityEditor.EditorUtility.SetDirty(this);
        }

        [PropertyOrder(-10), ButtonGroup("Tools"), Button("Validate")]
        void ValidateAndLog()
        {
            var errors = Validate();
            if (errors.Count == 0) Debug.Log($"Content Database OK: {All.Count()} assets, no problems.", this);
            else Debug.LogError($"Content Database has {errors.Count} problem(s):\n- " + string.Join("\n- ", errors), this);
        }
#endif
    }
}
