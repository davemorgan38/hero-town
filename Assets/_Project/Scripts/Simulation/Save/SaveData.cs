using System;
using System.Collections.Generic;

namespace HeroTown.Simulation
{
    // Everything a saved game holds, as plain serializable fields (Unity's JsonUtility writes these to disk; the
    // simulation itself never touches files). Nothing is regenerated on load: the whole world, tile by tile, is in
    // here, so a save still loads the same after world generation changes. Content is referred to by id.
    //
    // Saves are thrown away when the format changes: bump SaveData.CurrentVersion whenever these classes (or what
    // they mean) change, and older saves are refused with a message instead of half-loading.

    [Serializable]
    public sealed class SaveData
    {
        /// <summary>Bump this whenever the save format changes: older saves will no longer load.</summary>
        public const int CurrentVersion = 3;
        /// <summary>Older formats this version can still load. Format 3 is the one continuous map: older saves can't be turned into it.</summary>
        public const int OldestLoadableVersion = 3;

        public int Version = CurrentVersion;
        /// <summary>The player's name for the save.</summary>
        public string Name;
        /// <summary>Real date and time it was saved (ISO 8601).</summary>
        public string SavedAt;

        public int Seed;
        public bool AreaCleared;
        public double Minutes;
        public float GameMinutesPerRealSecond = 1f;
        public int Gold;
        public int NextId;
        public int Workers;
        public int UnpaidStrikes;
        public double NextPaydayMinutes;
        public float WorkerArrivalHours;
        public float HeroArrivalHours;
        public int NextGeneratedHero;
        public bool HeroArrivalsEnabled;
        public bool EarlyArrivals;
        public bool WorkersUnlocked;
        public bool CampVisited;
        public int TownScore;
        public int TownLevel;
        public string PriorityItemId;
        public double PriorityUntilMinutes;

        public List<ItemSave> PlayerItems = new List<ItemSave>();
        public List<ItemSave> TownItems = new List<ItemSave>();
        public List<string> BuildingCards = new List<string>();
        public List<string> ObtainedItems = new List<string>();
        public List<string> BeatenBosses = new List<string>();
        public List<string> UnlockedSpecies = new List<string>();
        public List<ReviewSave> Reviews = new List<ReviewSave>();

        public int TownPoints;
        /// <summary>Town cards owned, as id and copies.</summary>
        public List<ItemSave> OwnedCards = new List<ItemSave>();
        public List<DeckSave> Decks = new List<DeckSave>();
        public string ActiveDeck;

        public int WorldSeed;
        public int WorldRadius;
        /// <summary>The area shown on its own during the tutorial ("q,r"), or empty.</summary>
        public string Spotlight;
        public List<MapSave> Maps = new List<MapSave>();
        public List<AreaSave> Areas = new List<AreaSave>();
        public List<NodeSave> Nodes = new List<NodeSave>();
        public List<BuildingSave> Buildings = new List<BuildingSave>();
        public List<GroupSave> Groups = new List<GroupSave>();
        public List<HeroSave> Heroes = new List<HeroSave>();
        public List<TripSave> ScoutTrips = new List<TripSave>();

        // ---- the game layer's own bits (the simulation leaves these alone) ----

        /// <summary>The tutorial step it was on, or empty once the tutorial is over (or was never played).</summary>
        public string Tutorial;
        /// <summary>Which view was showing (Town, Area or World), and which area ("q,r").</summary>
        public string View;
        public string Area;
    }

    [Serializable]
    public sealed class ItemSave
    {
        public string Id;
        public int Amount;
    }

    [Serializable]
    public sealed class DeckSave
    {
        public string Name;
        public List<string> Cards = new List<string>();
    }

    [Serializable]
    public sealed class ReviewSave
    {
        public string HeroName;
        public int Stars;
        public string Text;
        public int HeroLevel;
    }

    /// <summary>One hex map. Tiles go in HexCoord.Range order, two characters each: terrain, then flags (1 mist, 2 path, 4 scouted).</summary>
    [Serializable]
    public sealed class MapSave
    {
        public string Key;
        public string Name;
        public int Kind;
        public int Radius;
        public string Tiles;
    }

    [Serializable]
    public sealed class AreaSave
    {
        public int Q, R;
        public string Name;
        public int Biome;
        public string Map;
        public string Template;
        public bool Story;
        public bool Claimed;
        public int Scouting;
        public int ScoutTrips;
    }

    [Serializable]
    public sealed class NodeSave
    {
        public int Id;
        public string Def;
        public string Map;
        public int Q, R;
    }

    [Serializable]
    public sealed class BuildingSave
    {
        public int Id;
        public string Def;
        public string Map;
        public int Q, R;
        public int Rotation;
        public int Level = 1;
        public int Workers;
        public List<ItemSave> Output = new List<ItemSave>();
        public List<ItemSave> Input = new List<ItemSave>();
        public string ActiveRecipe;
        public float CraftProgress;
        public bool OutputBlocked;
        public float AutoProgress;
        public bool AutoCycleStarted;
    }

    [Serializable]
    public sealed class GroupSave
    {
        public int Id;
        public string Name;
        public string Map;
        public int Q, R;
        public bool Revealed;
        public bool Spotted;
        public int Grown;
        public float GrowthProgress;
        public string Reward;
        public List<EnemySave> Members = new List<EnemySave>();
    }

    [Serializable]
    public sealed class EnemySave
    {
        public string Def;
        public string Name;
        public bool Risen;
        public int Level;
    }

    [Serializable]
    public sealed class HeroSave
    {
        /// <summary>"town", "departed" or "fallen".</summary>
        public string Where;
        public int Id;
        public HeroDefSave Def;
        public int Gold;
        public float Patience;
        public int State;
        public int Phase;
        public int Q, R;
        public int Hp;
        public List<ItemSave> Loot = new List<ItemSave>();
        public List<int> Ratings = new List<int>();
        public bool WonFight;
        public int ArmourTier;
        public int WeaponTier;
        public List<GearWantSave> GearWants = new List<GearWantSave>();
        public string Consumable;
        public double DepartedAt;
        public int Visits;
        public List<NeedSave> Needs = new List<NeedSave>();
    }

    [Serializable]
    public sealed class NeedSave
    {
        public int Type;
        public bool Met;
        public string ItemId;
        public bool Disappointed;
    }

    [Serializable]
    public sealed class GearWantSave
    {
        public int Slot;
        public bool Met;
        public bool Noted;
    }

    /// <summary>A hero's own stats. Random heroes are made up as they arrive, so their whole make-up is saved.</summary>
    [Serializable]
    public sealed class HeroDefSave
    {
        public string Id;
        public string Name;
        public string Species;
        public string HeroClass;
        public int Level;
        public int MaxHp;
        public int Attack;
        public int AttackInterval;
        public int AttackType;
        public int Speed;
        public bool Ranged;
        public int PreferredRow;
        public List<int> Needs = new List<int>();
        public int ArmourTier;
        public int WeaponTier;
        public List<int> GearWants = new List<int>();
        public int Gold;
        public float PatienceDrainPerHour;
        public float WalkSpeed;
        public List<string> CardIds = new List<string>();
        public string VictoryQuote;
        public float LootChance;
    }

    [Serializable]
    public sealed class TripSave
    {
        public int Q, R;
        public float HoursLeft;
        public float TotalHours;
    }
}
