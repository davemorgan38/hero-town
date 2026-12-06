using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// Which species of hero can visit. A few come from the start; others hear about the town once its rating is
    /// high enough, or the first time you go into an area of their home biome. (Tech-tree ones stay locked for now.)
    /// </summary>
    public sealed partial class GameSession
    {
        /// <summary>A rating unlock needs at least this many reviews, so one lucky 5-star visit isn't enough.</summary>
        public const int ReviewsForRatingUnlock = 3;

        readonly HashSet<string> unlockedSpecies = new HashSet<string>();

        public bool IsSpeciesUnlocked(SpeciesDef species) =>
            species.Unlock == SpeciesUnlock.Start || unlockedSpecies.Contains(species.Id);

        public IEnumerable<SpeciesDef> UnlockedSpecies => Content.Species.All.Where(IsSpeciesUnlocked);

        /// <summary>How a locked species would unlock, in plain words (for the UI).</summary>
        public static string HowToUnlock(SpeciesDef species)
        {
            switch (species.Unlock)
            {
                case SpeciesUnlock.Rating: return $"Reach a {species.UnlockRating:0.#}-star town rating";
                case SpeciesUnlock.Biome: return $"Visit the {Biomes.Name(species.UnlockBiome)}";
                case SpeciesUnlock.TechTree: return "The tech tree (coming later)";
                default: return "Available from the start";
            }
        }

        /// <summary>
        /// Going into an area: the first visit to a biome brings word to the species that live there. Looking into a
        /// gated biome (the Dark Forest without lanterns) doesn't count; a scout or a party going in does.
        /// </summary>
        public void VisitArea(Area area)
        {
            if (area == null || EntryItem(area) != null) return;
            Reached(area);
        }

        /// <summary>Someone from town has really been there (a scout, or heroes fighting).</summary>
        void Reached(Area area)
        {
            if (area == null) return;
            foreach (var species in Content.Species.All.Where(s => s.Unlock == SpeciesUnlock.Biome && s.UnlockBiome == area.Biome))
                UnlockSpecies(species, $"you ventured into the {Biomes.Name(area.Biome)}");
        }

        void CheckRatingUnlocks()
        {
            if (Reviews.Count < ReviewsForRatingUnlock) return;
            float rating = Rating;
            foreach (var species in Content.Species.All.Where(s => s.Unlock == SpeciesUnlock.Rating && rating >= s.UnlockRating))
                UnlockSpecies(species, $"your town is rated {species.UnlockRating:0.#} stars");
        }

        /// <summary>Makes a species available (tests, and later the tech tree). False if it already was.</summary>
        public bool UnlockSpecies(SpeciesDef species, string why = null)
        {
            if (IsSpeciesUnlocked(species) || !unlockedSpecies.Add(species.Id)) return false;
            Raise(GameEventType.SpeciesUnlocked, species,
                $"{species.Name} heroes have heard of your town" + (why != null ? $" ({why})" : string.Empty) + $"! Their signature twist: {species.TwistName}.");
            return true;
        }
    }
}
