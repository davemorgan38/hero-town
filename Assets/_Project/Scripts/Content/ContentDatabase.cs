using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;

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

        Dictionary<string, GameObject> prefabs;

        public IEnumerable<ContentAsset> All =>
            Items.Cast<ContentAsset>().Concat(Nodes).Concat(Recipes).Concat(Buildings)
                 .Concat(Cards).Concat(Heroes).Concat(Enemies);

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
            return db;
        }

        /// <summary>The model to show for a node, building, hero or enemy id, or null to use a placeholder.</summary>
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
                foreach (var a in Buildings.Where(a => a != null)) Add(a.Id, a.Prefab);
                foreach (var a in Heroes.Where(a => a != null)) Add(a.Id, a.Prefab);
                foreach (var a in Enemies.Where(a => a != null)) Add(a.Id, a.Prefab);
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
                foreach (var r in b.Recipes) MustBeRegistered(b, r);
            }
            foreach (var h in Heroes.Where(a => a != null))
            {
                foreach (var c in h.Cards) MustBeRegistered(h, c);
                foreach (var n in h.Needs) MustBeRegistered(h, n);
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
