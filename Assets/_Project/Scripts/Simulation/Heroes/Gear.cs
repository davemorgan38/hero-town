using System;

namespace HeroTown.Simulation
{
    public enum GearSlot { Armour, Weapon }

    /// <summary>Weapons come in families, so each tier needs a few recipes rather than one per class.</summary>
    public enum WeaponFamily { Blade, Bow, Staff, Instrument }

    /// <summary>
    /// Hero equipment: armour and a weapon, each of a tier from I to V, plus a consumable (a potion) carried into
    /// battle. A hero's level sets the best tier they can use: I at levels 1-3, II at 4-7, III at 8-12, IV at 13-17
    /// and V at 18-20. Tier I is the basics every hero starts with.
    /// </summary>
    public static class Gear
    {
        public const int TopTier = 5;

        /// <summary>The best tier a hero of this level can use.</summary>
        public static int MaxTierFor(int level) =>
            level >= 18 ? 5 : level >= 13 ? 4 : level >= 8 ? 3 : level >= 4 ? 2 : 1;

        public static string Roman(int tier) => tier switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V", _ => tier.ToString() };

        /// <summary>The weapon family a class uses.</summary>
        public static WeaponFamily FamilyFor(string heroClass)
        {
            switch (heroClass)
            {
                case "Ranger": return WeaponFamily.Bow;
                case "Wizard":
                case "Cleric": return WeaponFamily.Staff;
                case "Bard": return WeaponFamily.Instrument;
                default: return WeaponFamily.Blade;
            }
        }

        static readonly string[] Armour = { "Rags", "Leather armour", "Chainmail", "Mithril mail", "Dragon-scale armour" };
        static readonly string[] Blade = { "Wooden sword", "Copper sword", "Iron sword", "Mithril sword", "Obsidian blade" };
        static readonly string[] Bow = { "Plain bow", "Finewood bow", "Petrified-wood bow", "Ironbark bow", "Emberwood bow" };
        static readonly string[] Staff = { "Plain staff", "Finewood staff", "Petrified-wood staff", "Ironbark staff", "Emberwood staff" };
        static readonly string[] Instrument = { "Battered lute", "Finewood lute", "Petrified-wood lute", "Ironbark harp", "Emberwood harp" };

        /// <summary>What a piece of gear is called, e.g. "Copper sword" (tier II blade).</summary>
        public static string Name(GearSlot slot, int tier, WeaponFamily family)
        {
            var names = slot == GearSlot.Armour ? Armour
                : family == WeaponFamily.Bow ? Bow
                : family == WeaponFamily.Staff ? Staff
                : family == WeaponFamily.Instrument ? Instrument
                : Blade;
            return names[Math.Max(0, Math.Min(names.Length - 1, tier - 1))];
        }
    }

    /// <summary>A hero hoping to upgrade a piece of gear. Unlike needs, it doesn't stop them fighting.</summary>
    public sealed class GearWant
    {
        public GearSlot Slot { get; }
        public bool Met { get; internal set; }
        /// <summary>Already counted against the visit (they became ready without it).</summary>
        internal bool Noted;

        public GearWant(GearSlot slot) => Slot = slot;

        public string Describe => Slot == GearSlot.Armour ? "better armour" : "a better weapon";
    }
}
