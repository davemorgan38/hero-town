using System;
using System.Collections.Generic;

namespace HeroTown.Simulation
{
    // Static game data, authored as ScriptableObjects (HeroTown.Content) and converted
    // into these plain classes by ContentDatabase.Build(), so the simulation never touches Unity.

    public interface IDef
    {
        string Id { get; }
    }

    public enum MapKind { Factory, Town }

    public enum ItemCategory { Resource, Food, Drink, Equipment }

    public sealed class ItemDef : IDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public ItemCategory Category { get; set; }
        /// <summary>What a hero pays when consuming it in town.</summary>
        public int Price { get; set; }
    }

    public sealed class NodeDef : IDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string YieldItemId { get; set; }
        public int YieldAmount { get; set; } = 1;
        /// <summary>Real seconds between manual harvests.</summary>
        public float HarvestCooldown { get; set; } = 0.4f;
    }

    public sealed class RecipeDef : IDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public ItemAmount[] Inputs { get; set; } = Array.Empty<ItemAmount>();
        public ItemAmount Output { get; set; }
        /// <summary>Real seconds per craft.</summary>
        public float CraftSeconds { get; set; } = 3f;
    }

    public sealed class BuildingDef : IDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public MapKind Placement { get; set; }
        public ItemAmount[] Cost { get; set; } = Array.Empty<ItemAmount>();
        public string[] RecipeIds { get; set; } = Array.Empty<string>();
        public int OutputCapacity { get; set; } = 5;
        public int WorkerSlots { get; set; }
    }

    public enum CardEffect { BonusDamage, Block, Heal }

    public sealed class CardDef : IDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int Cost { get; set; } = 1;
        public CardEffect Effect { get; set; }
        public int Amount { get; set; }
        public string Text { get; set; }
    }

    public enum CombatRow { Front, Back }

    public sealed class HeroDef : IDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Species { get; set; }
        public string HeroClass { get; set; }
        public int Level { get; set; } = 1;
        public int MaxHp { get; set; } = 10;
        public int Attack { get; set; } = 2;
        /// <summary>Attacks every N rounds.</summary>
        public int AttackInterval { get; set; } = 1;
        public bool Ranged { get; set; }
        public CombatRow PreferredRow { get; set; }
        /// <summary>Item ids the hero must consume before they will fight.</summary>
        public string[] Needs { get; set; } = Array.Empty<string>();
        public int Gold { get; set; } = 10;
        /// <summary>Patience lost per game hour while waiting (1 = full meter).</summary>
        public float PatienceDrainPerHour { get; set; } = 0.25f;
        /// <summary>Tiles per real second when walking in town.</summary>
        public float WalkSpeed { get; set; } = 1.5f;
        public string[] CardIds { get; set; } = Array.Empty<string>();
        /// <summary>Review text the hero leaves after a winning fight (null = generic).</summary>
        public string VictoryQuote { get; set; }
    }

    public sealed class EnemyDef : IDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int Level { get; set; } = 1;
        public int MaxHp { get; set; } = 8;
        public int Attack { get; set; } = 2;
        public int AttackInterval { get; set; } = 1;
    }

    public sealed class Registry<T> where T : class, IDef
    {
        readonly Dictionary<string, T> byId = new Dictionary<string, T>();
        readonly List<T> all = new List<T>();

        public IReadOnlyList<T> All => all;

        public T Add(T def)
        {
            if (byId.ContainsKey(def.Id)) throw new ArgumentException($"Duplicate {typeof(T).Name} id '{def.Id}'");
            byId.Add(def.Id, def);
            all.Add(def);
            return def;
        }

        public T Get(string id)
        {
            if (id != null && byId.TryGetValue(id, out var def)) return def;
            throw new KeyNotFoundException($"Unknown {typeof(T).Name} id '{id}'");
        }

        public bool TryGet(string id, out T def) => byId.TryGetValue(id ?? string.Empty, out def);
    }

    public sealed class ContentDb
    {
        public readonly Registry<ItemDef> Items = new Registry<ItemDef>();
        public readonly Registry<NodeDef> Nodes = new Registry<NodeDef>();
        public readonly Registry<RecipeDef> Recipes = new Registry<RecipeDef>();
        public readonly Registry<BuildingDef> Buildings = new Registry<BuildingDef>();
        public readonly Registry<CardDef> Cards = new Registry<CardDef>();
        public readonly Registry<HeroDef> Heroes = new Registry<HeroDef>();
        public readonly Registry<EnemyDef> Enemies = new Registry<EnemyDef>();

        public string ItemName(string itemId) => Items.TryGet(itemId, out var def) ? def.Name : itemId;
    }
}
