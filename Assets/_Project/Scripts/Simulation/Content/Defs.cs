using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    // Static game data, authored as ScriptableObjects (HeroTown.Content) and converted
    // into these plain classes by ContentDatabase.Build(), so the simulation never touches Unity.

    public interface IDef
    {
        string Id { get; }
    }

    public enum MapKind { Area, Town }

    public enum ItemCategory { Resource, Food, Drink, Equipment, Potion, Loot }

    /// <summary>
    /// What a hero wants, in general terms. Any item that meets the need will do, but stronger heroes
    /// expect better quality. SellLoot is the post-fight wish to sell what they picked up.
    /// </summary>
    public enum NeedType { Thirst, Hunger, Healing, Weapon, Sleep, SellLoot }

    public sealed class ItemDef : IDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public ItemCategory Category { get; set; }
        /// <summary>What a hero pays when consuming it in town.</summary>
        public int Price { get; set; }
        /// <summary>1 = basic (a berry bowl). Higher-level heroes expect better and mark you down for less.</summary>
        public int Quality { get; set; } = 1;
        /// <summary>Equipment: which slot it fills (armour or weapon), null for anything else.</summary>
        public GearSlot? Slot { get; set; }
        /// <summary>Equipment tier, 1-5.</summary>
        public int Tier { get; set; } = 1;
        /// <summary>Weapons: the family it belongs to (blades, bows...).</summary>
        public WeaponFamily Family { get; set; }

        /// <summary>The need this item meets, if any: drinks quench thirst, food sates hunger, potions heal...</summary>
        public NeedType? Satisfies
        {
            get
            {
                switch (Category)
                {
                    case ItemCategory.Drink: return NeedType.Thirst;
                    case ItemCategory.Food: return NeedType.Hunger;
                    case ItemCategory.Potion: return NeedType.Healing;
                    case ItemCategory.Equipment: return NeedType.Weapon;
                    default: return null;
                }
            }
        }
    }

    public sealed class NodeDef : IDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string YieldItemId { get; set; }
        public int YieldAmount { get; set; } = 1;
        /// <summary>Real seconds to gather once by hand.</summary>
        public float HarvestSeconds { get; set; } = 1f;
    }

    public sealed class RecipeDef : IDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public ItemAmount[] Inputs { get; set; } = Array.Empty<ItemAmount>();
        public ItemAmount Output { get; set; }
        /// <summary>Real seconds per craft.</summary>
        public float CraftSeconds { get; set; } = 3f;
        /// <summary>Something extra that sometimes comes with the output (resin when felling trees), or null.</summary>
        public ItemAmount? Byproduct { get; set; }
        /// <summary>Chance (0..1) per batch of getting the by-product.</summary>
        public float ByproductChance { get; set; }
    }

    public sealed class BuildingDef : IDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public MapKind Placement { get; set; }
        public ItemAmount[] Cost { get; set; } = Array.Empty<ItemAmount>();
        /// <summary>Right-click to run one cycle of its recipe by hand (simple early buildings only; later ones need workers).</summary>
        public bool HandWorkable { get; set; }
        public int OutputCapacity { get; set; } = 5;
        /// <summary>Max of each input item held while waiting to be processed.</summary>
        public int InputCapacity { get; set; } = 10;
        /// <summary>Production workers needed to run at full speed (0 = runs without workers).</summary>
        public int WorkerSlots { get; set; }

        /// <summary>What it makes on its own while staffed (null = nothing automatic).</summary>
        public string AutoRecipeId { get; set; }
        /// <summary>Must be connected (adjacent or by path) to a node of this type to produce.</summary>
        public string RequiredNodeId { get; set; }
        /// <summary>Can only be placed on this terrain (e.g. farms on fertile land).</summary>
        public Terrain? RequiredTerrain { get; set; }
        /// <summary>Takes its auto-recipe inputs from the town instead of its own input store.</summary>
        public bool UsesTownStock { get; set; }
        /// <summary>Everything delivered here goes into the shared town.</summary>
        public bool IsTown { get; set; }
        /// <summary>Heroes sell their battle loot here: the town pays gold and the loot goes into the town's stock.</summary>
        public bool BuysLoot { get; set; }
        /// <summary>Workers who can live here (worker homes).</summary>
        public int Housing { get; set; }
        /// <summary>How many can exist per town (0 = unlimited).</summary>
        public int MaxCount { get; set; }
        /// <summary>Shown in the Build menu (false for things the map places, like the town).</summary>
        public bool Buildable { get; set; } = true;
        /// <summary>Stays locked until this boss (an enemy id) has been beaten, e.g. the Chandler after the Barrow Boar. Null = no boss needed.</summary>
        public string UnlockedByBoss { get; set; }
        /// <summary>The hero class (id) this building is the guild for: heroes of that class come once it's built, and upgrading it unlocks their town cards.</summary>
        public string GuildClass { get; set; }
        /// <summary>What each upgrade costs: the first takes it to level 2, and so on.</summary>
        public ItemAmount[][] UpgradeCosts { get; set; } = Array.Empty<ItemAmount[]>();
        public int MaxLevel => 1 + UpgradeCosts.Length;
    }

    /// <summary>Global tuning numbers that aren't tied to one piece of content.</summary>
    public sealed class GameRules
    {
        /// <summary>Paid per path tile laid; refunded when removed.</summary>
        public ItemAmount PathCost { get; set; } = new ItemAmount("wood", 1);
        /// <summary>Items a carrier takes per trip.</summary>
        public int CarrierCapacity { get; set; } = 5;
        /// <summary>Real seconds for a carrier to cross one tile off the paths.</summary>
        public float CarrierSecondsPerTile { get; set; } = 2f;
        /// <summary>Real seconds per tile along a path: paths make carriers quicker.</summary>
        public float CarrierSecondsPerPathTile { get; set; } = 0.6f;
        /// <summary>Game hours a prioritised resource stays first in the carriers' queue.</summary>
        public float PriorityHours { get; set; } = 2f;
        /// <summary>Game hours between paydays (workers are fed and paid each payday).</summary>
        public float PaydayHours { get; set; } = 12f;
        /// <summary>Food items each worker eats per payday, taken from the town.</summary>
        public int WorkerFoodPerPayday { get; set; } = 1;
        /// <summary>Gold each worker is paid per payday.</summary>
        public int WorkerGoldPerPayday { get; set; } = 1;
        /// <summary>Game hours for a new worker to move into an empty bed.</summary>
        public float WorkerArrivalHours { get; set; } = 1f;

        /// <summary>Town score needed for each town level from 2 up (cumulative). Past the end of the list, each level needs <see cref="TownLevelStep"/> more.</summary>
        public int[] TownLevelThresholds { get; set; } = { 20, 50, 100, 175, 275 };
        public int TownLevelStep { get; set; } = 100;
        public int MaxTownLevel { get; set; } = 11;

        /// <summary>Game hours between hero arrivals at an average (3-star) reputation.</summary>
        public float HeroArrivalHours { get; set; } = 2f;
        /// <summary>After the tutorial: the longest wait for a hero (with no reviews yet).</summary>
        public float SlowestArrivalHours { get; set; } = 6f;
        /// <summary>After the tutorial: the shortest wait, however good the reviews.</summary>
        public float FastestArrivalHours { get; set; } = 1f;
        /// <summary>No new arrivals while this many heroes are already in town.</summary>
        public int MaxHeroesInTown { get; set; } = 4;
        /// <summary>Chance (0..1) that an arrival is a returning hero rather than a new one.</summary>
        public float ReturnChance { get; set; } = 0.35f;
        /// <summary>Game days a hero stays away before they might come back.</summary>
        public float MinDaysAway { get; set; } = 1f;

        /// <summary>Rings of areas around the town on the world map (3 = 37 areas).</summary>
        public int WorldRadius { get; set; } = 3;
        /// <summary>Most enemies that fight at once; bigger groups come in waves.</summary>
        public int WaveSize { get; set; } = 3;
        /// <summary>Game hours for a visible enemy group to gain another member.</summary>
        public float EnemyGrowthHours { get; set; } = 16f;
        /// <summary>Most extra members a group can gain by being left alone.</summary>
        public int EnemyGrowthMax { get; set; } = 3;
        /// <summary>Game hours a scouting trip takes, per ring of distance from town.</summary>
        public float ScoutHoursPerRing { get; set; } = 2f;
        /// <summary>Points of interest each scout uncovers per trip.</summary>
        public int RevealsPerScout { get; set; } = 3;
        /// <summary>Chance, per slot below the best tier a hero can use, that they arrive wanting an upgrade.</summary>
        public float GearWantChance { get; set; } = 0.4f;
        /// <summary>Block each round per armour tier above I.</summary>
        public int ArmourBlockPerTier { get; set; } = 2;
        /// <summary>Extra damage on the hero's cards (and own attack) per weapon tier above I.</summary>
        public int WeaponDamagePerTier { get; set; } = 1;

        /// <summary>The camp's health in a zone battle at town level 1.</summary>
        public int CampHpBase { get; set; } = 20;
        /// <summary>Extra camp health for each town level after the first.</summary>
        public int CampHpPerTownLevel { get; set; } = 5;
        /// <summary>Town points (spent on town cards) for each town level gained.</summary>
        public int TownPointsPerLevel { get; set; } = 3;
        /// <summary>HP a healing potion gives back in battle.</summary>
        public int PotionHeal { get; set; } = 8;

        /// <summary>Food from the town each scout takes on a trip.</summary>
        public int ScoutProvisions { get; set; } = 1;
        /// <summary>Heroes below this fraction of their HP after a fight want healing.</summary>
        public float InjuredBelow { get; set; } = 0.6f;
    }

    /// <summary>What kind of hurt something does. Enemies resist or fear some kinds.</summary>
    public enum DamageType { Blunt, Slash, Pierce, Magic, Holy, Fire }

    public static class DamageTypes
    {
        /// <summary>Weapons and fists: the kinds a ghostly enemy can slip past.</summary>
        public static bool IsPhysical(this DamageType type) => type == DamageType.Blunt || type == DamageType.Slash || type == DamageType.Pierce;
    }

    /// <summary>Lasting effects on a combatant. The number is rounds left (or bleed damage for Bleed).</summary>
    public enum StatusType
    {
        None,
        /// <summary>Takes 50% more damage.</summary>
        Vulnerable,
        /// <summary>Deals 25% less damage.</summary>
        Weak,
        /// <summary>Skips its next action.</summary>
        Stun,
        /// <summary>Loses that much HP at the end of each round, one less each time.</summary>
        Bleed,
        /// <summary>Knocked off balance by a Blunt hit: the next Slash hit on it does 3 more damage, and steadies it.</summary>
        Staggered,
    }

    public enum CardTarget { Enemy, AllEnemies }

    /// <summary>When a card's combo bonus kicks in.</summary>
    public enum ComboCondition
    {
        None,
        TargetVulnerable,
        TargetStunned,
        TargetBleeding,
        TargetStaggered,
        /// <summary>Another hero has already played a card this round.</summary>
        AnotherHeroActedFirst,
    }

    /// <summary>
    /// A battle card. Each card belongs to a hero (or to you) and is made of simple parts: damage of a type,
    /// block, healing and a status. Any part left at zero is skipped.
    /// </summary>
    public sealed class CardDef : IDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int Cost { get; set; } = 1;
        public string Text { get; set; }

        public int DamageMin { get; set; }
        public int DamageMax { get; set; }
        public DamageType DamageType { get; set; }
        public CardTarget Target { get; set; }
        public int Block { get; set; }
        public int Heal { get; set; }
        /// <summary>Block and healing go to every hero instead of just the card's owner.</summary>
        public bool WholeParty { get; set; }
        /// <summary>Applied to the enemies the card targets.</summary>
        public StatusType Status { get; set; }
        public int StatusAmount { get; set; }
        /// <summary>One use: playing it loses it for the rest of the battle (it spends stamina on purpose).</summary>
        public bool Lost { get; set; }
        /// <summary>Cards put back from the discard pile into the draw pile: recovers stamina (never lost cards).</summary>
        public int Recover { get; set; }
        /// <summary>Energy gained when played (tempo: play more of the hand you already drew).</summary>
        public int GainEnergy { get; set; }
        /// <summary>Returns the last card played this round (not one-shot cards) to the hand, to play again.</summary>
        public bool Encore { get; set; }
        /// <summary>The class's one-shot signature card: the hero's species adds a twist when it's played (see <see cref="SpeciesDef"/>).</summary>
        public bool Signature { get; set; }

        /// <summary>The combo: when <see cref="Combo"/> holds, add <see cref="ComboDamage"/> (per stack of the status if
        /// <see cref="ComboPerStack"/>), double the damage if <see cref="ComboDouble"/>, and cost nothing if <see cref="ComboFree"/>.</summary>
        public ComboCondition Combo { get; set; }
        public int ComboDamage { get; set; }
        public bool ComboDouble { get; set; }
        public bool ComboPerStack { get; set; }
        public bool ComboFree { get; set; }

        /// <summary>Plain words for the combo, e.g. "+4 vs Vulnerable" (null if none).</summary>
        public string ComboText
        {
            get
            {
                if (Combo == ComboCondition.None) return null;
                if (Combo == ComboCondition.AnotherHeroActedFirst)
                    return ComboFree ? "Free if another hero acted first" : $"+{ComboDamage} if another hero acted first";
                string status = Combo == ComboCondition.TargetBleeding ? "Bleeding" : Combo.ToString().Replace("Target", string.Empty);
                if (ComboDouble) return $"Double vs {status}";
                return ComboPerStack ? $"+{ComboDamage} per Bleed on it" : $"+{ComboDamage} vs {status}";
            }
        }

        public bool DealsDamage => DamageMax > 0;
        public bool AffectsEnemies => DealsDamage || Status != StatusType.None;
        /// <summary>The player picks which enemy (when there's more than one).</summary>
        public bool NeedsTarget => AffectsEnemies && Target == CardTarget.Enemy;
    }

    public enum EnemyMoveKind { Attack, Guard, Summon, Rest }
    public enum MoveTarget { Front, Back, AllHeroes }

    /// <summary>One step of an enemy's routine. Enemies cycle through their moves, so you can read them coming.</summary>
    public sealed class EnemyMove
    {
        public string Name { get; set; }
        public EnemyMoveKind Kind { get; set; }
        /// <summary>Damage (Attack) or block (Guard), before level scaling.</summary>
        public int Amount { get; set; }
        public MoveTarget Target { get; set; }
        public StatusType Status { get; set; }
        public int StatusAmount { get; set; }
        /// <summary>Enemy raised by a Summon move.</summary>
        public string SummonId { get; set; }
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
        /// <summary>The hero's own small attack each round; cards do the heavy lifting.</summary>
        public int Attack { get; set; } = 1;
        /// <summary>Attacks every N rounds.</summary>
        public int AttackInterval { get; set; } = 1;
        public DamageType AttackType { get; set; } = DamageType.Slash;
        /// <summary>Faster units act earlier in the round.</summary>
        public int Speed { get; set; } = 2;
        public bool Ranged { get; set; }
        public CombatRow PreferredRow { get; set; }
        /// <summary>What the hero must have met before they'll fight (any item meeting the need will do).</summary>
        public NeedType[] Needs { get; set; } = Array.Empty<NeedType>();
        /// <summary>Tier (1-5) of the armour and weapon they arrive with.</summary>
        public int ArmourTier { get; set; } = 1;
        public int WeaponTier { get; set; } = 1;
        /// <summary>Upgrades they arrive hoping for (only ever below the best tier their level allows).</summary>
        public GearSlot[] GearWants { get; set; } = Array.Empty<GearSlot>();
        /// <summary>Lowest item quality the hero is happy with; less still meets the need but costs stars.</summary>
        public int ExpectedQuality => 1 + (Level - 1) / 3;
        public int Gold { get; set; } = 10;
        /// <summary>Patience lost per game hour while waiting (1 = full meter).</summary>
        public float PatienceDrainPerHour { get; set; } = 0.25f;
        /// <summary>Tiles per real second when walking in town.</summary>
        public float WalkSpeed { get; set; } = 1.5f;
        public string[] CardIds { get; set; } = Array.Empty<string>();
        /// <summary>Review text the hero leaves after a winning fight (null = generic).</summary>
        public string VictoryQuote { get; set; }
        /// <summary>Chance (0..1) per defeated enemy that this hero pockets some loot.</summary>
        public float LootChance { get; set; } = 0.15f;
    }

    /// <summary>A hero class (Fighter, Wizard...) used to generate random heroes: stats at level 1 plus growth.</summary>
    public sealed class HeroClassDef : IDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int MaxHp { get; set; } = 10;
        public int HpPerLevel { get; set; } = 2;
        public int Attack { get; set; } = 2;
        /// <summary>Extra attack gained every level after the first.</summary>
        public float AttackPerLevel { get; set; } = 0.5f;
        public int AttackInterval { get; set; } = 1;
        public DamageType AttackType { get; set; } = DamageType.Slash;
        public int Speed { get; set; } = 2;
        public bool Ranged { get; set; }
        public CombatRow PreferredRow { get; set; }
        public string[] CardIds { get; set; } = Array.Empty<string>();
        /// <summary>Base patience drain per game hour while waiting; higher levels lose patience faster.</summary>
        public float PatienceDrainPerHour { get; set; } = 0.4f;
        /// <summary>Chance (0..1) per defeated enemy that this hero pockets some loot.</summary>
        /// <summary>Zone battles: attack at level 1, and how much it grows per level after (rounded down).</summary>
        public int BattleAttack { get; set; } = 3;
        public float BattleAttackPerLevel { get; set; } = 1f;
        /// <summary>Zone battles: shield, retaliate and how many foes each attack hits.</summary>
        public int BattleShield { get; set; }
        public int BattleRetaliate { get; set; }
        public int BattleMultiTarget { get; set; } = 1;
        public float LootChance { get; set; } = 0.15f;
    }

    public sealed class EnemyDef : IDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int Level { get; set; } = 1;
        public int MaxHp { get; set; } = 8;
        public DamageType AttackType { get; set; } = DamageType.Slash;
        public int Speed { get; set; } = 2;
        /// <summary>The routine it cycles through. Empty means a plain 2-damage attack every round.</summary>
        public EnemyMove[] Moves { get; set; } = Array.Empty<EnemyMove>();
        /// <summary>Damage multipliers by type: 0.5 resists, 1.5 is a weakness, 0 is immune.</summary>
        public Dictionary<DamageType, float> DamageTaken { get; set; } = new Dictionary<DamageType, float>();
        /// <summary>Chance (0..1) to dodge physical hits. Magic, Holy and Fire always land.</summary>
        public float DodgeChance { get; set; }
        /// <summary>HP regained at the end of each round, unless it was hit by one of <see cref="RegenStoppedBy"/>.</summary>
        public int Regen { get; set; }
        public DamageType[] RegenStoppedBy { get; set; } = Array.Empty<DamageType>();
        /// <summary>Thick hide: every hit on it does this much less (never below 1).</summary>
        public int Hide { get; set; }
        /// <summary>The first time it drops to half HP it calls in <see cref="HalfHpSummonCount"/> of these (an enemy id), or null.</summary>
        public string HalfHpSummonId { get; set; }
        public int HalfHpSummonCount { get; set; }
        /// <summary>Only ever raised or called in by another enemy (piglets), never rolled into groups.</summary>
        public bool SummonOnly { get; set; }

        public float DamageMultiplier(DamageType type) => DamageTaken.TryGetValue(type, out var m) ? m : 1f;

        /// <summary>Short labels and explanations for the trait icons shown on the enemy.</summary>
        public IEnumerable<(string label, string text)> Traits()
        {
            var resists = DamageTaken.Where(kv => kv.Value > 0f && kv.Value < 1f).Select(kv => kv.Key.ToString()).ToList();
            var weak = DamageTaken.Where(kv => kv.Value > 1f).Select(kv => kv.Key.ToString()).ToList();
            var immune = DamageTaken.Where(kv => kv.Value <= 0f).Select(kv => kv.Key.ToString()).ToList();
            if (weak.Count > 0) yield return ($"Weak to {string.Join(", ", weak)}", $"Takes 50% more damage from {string.Join(" and ", weak)}.");
            if (resists.Count > 0) yield return ($"Resists {string.Join(", ", resists)}", $"Takes half damage from {string.Join(" and ", resists)}.");
            if (immune.Count > 0) yield return ($"Immune to {string.Join(", ", immune)}", $"Takes no damage from {string.Join(" and ", immune)}.");
            if (DodgeChance > 0f) yield return ("Ghostly", $"Dodges {DodgeChance:P0} of physical hits. Magic, Holy and Fire always land.");
            if (Regen > 0)
            {
                string stop = RegenStoppedBy.Length > 0 ? $" unless hit by {string.Join(" or ", RegenStoppedBy)} that round" : string.Empty;
                yield return ("Regenerates", $"Heals {Regen} at the end of each round{stop}.");
            }
            if (Hide > 0) yield return ("Thick Hide", $"Every hit on it does {Hide} less (at least 1). Save your strongest blows for it.");
            if (HalfHpSummonId != null && HalfHpSummonCount > 0) yield return ("Calls for help", "When it drops to half health, more join the fight.");
            if (Speed <= 0) yield return ("Slow", "Always acts last.");
            if (Speed >= 4) yield return ("Quick", "Acts before most heroes.");
        }
        /// <summary>Loot heroes might pocket when they defeat one.</summary>
        public string[] LootItemIds { get; set; } = Array.Empty<string>();
        /// <summary>The first biome step (1 Meadows, 2 Dark Forest, 3 Swamp...) where this enemy turns up in generated areas.</summary>
        public int FirstStep { get; set; } = 1;
        /// <summary>Boss enemies are only placed by hand (the Necromancer), never rolled into ordinary groups.</summary>
        public bool IsBoss { get; set; }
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
        public GameRules Rules = new GameRules();
        public readonly Registry<HeroClassDef> HeroClasses = new Registry<HeroClassDef>();
        /// <summary>Cards for the town's battle deck (zone battles).</summary>
        public readonly Registry<BattleCardDef> TownCards = new Registry<BattleCardDef>();
        /// <summary>Your own cards (the level 0 hero), shuffled into every battle deck.</summary>
        public string[] PlayerCardIds = Array.Empty<string>();
        /// <summary>Species heroes can be (each twists the class signature card); some unlock as you play.</summary>
        public readonly Registry<SpeciesDef> Species = new Registry<SpeciesDef>();

        /// <summary>A species by its id or display name (heroes store the name), or null.</summary>
        public SpeciesDef SpeciesNamed(string name) =>
            name == null ? null : Species.All.FirstOrDefault(s => s.Id == name || string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
        /// <summary>First names random heroes are drawn from.</summary>
        public List<string> HeroNames = new List<string> { "Hero" };

        public string ItemName(string itemId) => Items.TryGet(itemId, out var def) ? def.Name : itemId;
    }
}

namespace HeroTown.Simulation
{
    /// <summary>What a species adds when one of its heroes plays their class's signature card.</summary>
    public enum SpeciesTwist
    {
        None,
        /// <summary>Human: the first time it's played it goes to the discard pile instead of being lost.</summary>
        Adaptable,
        /// <summary>Dwarf: every hero still fighting gains Amount block.</summary>
        Stubborn,
        /// <summary>Halfling: costs 0, and its hits always crit.</summary>
        Lucky,
        /// <summary>Elf: Amount cards come back from the discard pile into the hand.</summary>
        Graceful,
        /// <summary>Gnome: a one-use copy (without the twist) goes into the discard pile.</summary>
        Tinkerer,
        /// <summary>Tiefling: every enemy is made Vulnerable and takes Amount Fire damage.</summary>
        Infernal,
        /// <summary>Catfolk: the hero acts first next round, attacking whatever their row, for Amount extra.</summary>
        Pounce,
        /// <summary>Sylvan: everyone gains Amount block and the enemies turn on this hero this round.</summary>
        Rooted,
        /// <summary>Lizardfolk: everyone heals Amount at the end of each of the next 3 rounds.</summary>
        ColdBlooded,
        /// <summary>Minotaur: stuns up to Amount enemies.</summary>
        Trample,
        /// <summary>Stoneborn: nobody in the party can drop below 1 HP for the rest of this round.</summary>
        Unyielding,
        /// <summary>Revenant: the next blow that would fell this hero this fight leaves them on 1 HP.</summary>
        Deathless,
    }

    /// <summary>How a species becomes available for random heroes.</summary>
    public enum SpeciesUnlock
    {
        /// <summary>From the start.</summary>
        Start,
        /// <summary>When the town's rating reaches <see cref="SpeciesDef.UnlockRating"/> (with a few reviews).</summary>
        Rating,
        /// <summary>The first time you go into an area of <see cref="SpeciesDef.UnlockBiome"/>.</summary>
        Biome,
        /// <summary>Through the tech tree (not built yet: these stay locked).</summary>
        TechTree,
    }

    public sealed class SpeciesDef : IDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public SpeciesTwist Twist { get; set; }
        /// <summary>Short name of the twist, e.g. "Stubborn".</summary>
        public string TwistName { get; set; }
        /// <summary>What it does, e.g. "Everyone gains 4 block." (shown on the signature card).</summary>
        public string TwistText { get; set; }
        /// <summary>The twist's number (block, cards, damage...).</summary>
        public int Amount { get; set; }
        public SpeciesUnlock Unlock { get; set; }
        public float UnlockRating { get; set; }
        public Biome UnlockBiome { get; set; }
    }
}
