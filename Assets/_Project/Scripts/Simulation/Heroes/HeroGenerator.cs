using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// Rolls up random heroes from the content's classes, species and names. A higher town level allows
    /// higher-level heroes, who carry more gold, want more things and have less patience.
    /// </summary>
    public static class HeroGenerator
    {
        /// <summary>The highest level of hero a town of this level attracts.</summary>
        public static int MaxLevel(int townLevel) => GameSession.HeroLevelRange(townLevel).max;

        /// <summary>
        /// Needs a hero can arrive with: thirst and hunger that some unlocked town building can meet (by hand or
        /// on its own). Needs are only drawn from these, so every request can be met in principle.
        /// </summary>
        public static List<NeedType> NeedPool(ContentDb content, Func<BuildingDef, bool> available = null)
        {
            var pool = new List<NeedType>();
            foreach (var building in content.Buildings.All.Where(b => b.Placement == MapKind.Town && (available == null || available(b))))
            {
                var recipeIds = Enumerable.Empty<string>();
                if (building.AutoRecipeId != null) recipeIds = recipeIds.Append(building.AutoRecipeId);
                foreach (var recipeId in recipeIds)
                {
                    if (!content.Recipes.TryGet(recipeId, out var recipe)) continue;
                    if (!content.Items.TryGet(recipe.Output.ItemId, out var item) || item.Price <= 0) continue;
                    var need = item.Satisfies;
                    if (need != NeedType.Thirst && need != NeedType.Hunger) continue; // healing etc. only come after a fight
                    if (!pool.Contains(need.Value)) pool.Add(need.Value);
                }
            }
            return pool;
        }

        /// <param name="speciesAvailable">Which species can turn up (unlocked ones); null allows the starting species.</param>
        public static HeroDef Generate(ContentDb content, Random rng, int townLevel, string id, Func<BuildingDef, bool> available = null,
            Func<SpeciesDef, bool> speciesAvailable = null, Func<HeroClassDef, bool> classAvailable = null)
        {
            var classes = content.HeroClasses.All.Where(c => classAvailable == null || classAvailable(c)).ToList();
            if (classes.Count == 0) classes = content.HeroClasses.All.ToList(); // nothing on offer: anyone will do rather than nobody
            if (classes.Count == 0) throw new InvalidOperationException("No hero classes in the content");
            var heroClass = classes[rng.Next(classes.Count)];

            // Within the town level's range, lower levels are more common.
            var (minLevel, maxLevel) = GameSession.HeroLevelRange(townLevel);
            int level = minLevel;
            while (level < maxLevel && rng.NextDouble() < 0.5) level++;

            var pool = NeedPool(content, available);
            int needCount = Math.Min(pool.Count, level >= 2 ? 2 : 1);
            var needs = pool.OrderBy(_ => rng.Next()).Take(needCount).ToArray();

            // Gear: level 1s have the basics; stronger heroes have the best their level allows, or one tier below.
            int maxTier = Gear.MaxTierFor(level);
            int armourTier = Math.Max(1, maxTier - rng.Next(2));
            int weaponTier = Math.Max(1, maxTier - rng.Next(2));

            float patienceJitter = 0.7f + (float)rng.NextDouble() * 0.6f; // some level 1s are grumpier than some level 3s
            return new HeroDef
            {
                Id = id,
                Name = Pick(content.HeroNames, rng),
                Species = PickSpecies(content, rng, speciesAvailable),
                HeroClass = heroClass.Name,
                Level = level,
                MaxHp = heroClass.MaxHp + heroClass.HpPerLevel * (level - 1),
                Attack = heroClass.Attack + (int)Math.Floor(heroClass.AttackPerLevel * (level - 1)),
                AttackInterval = heroClass.AttackInterval,
                AttackType = heroClass.AttackType,
                Speed = heroClass.Speed,
                Ranged = heroClass.Ranged,
                PreferredRow = heroClass.PreferredRow,
                CardIds = heroClass.CardIds,
                Needs = needs,
                Gold = RollGold(level, rng),
                PatienceDrainPerHour = heroClass.PatienceDrainPerHour * (1f + 0.25f * (level - 1)) * patienceJitter,
                WalkSpeed = 1.2f + (float)rng.NextDouble() * 0.6f,
                LootChance = heroClass.LootChance,
                ArmourTier = armourTier,
                WeaponTier = weaponTier,
                GearWants = RollGearWants(content, rng, level, armourTier, weaponTier),
            };
        }

        /// <summary>Gold a hero brings on a visit; returning heroes roll again.</summary>
        public static int RollGold(int level, Random rng) => level * 10 + rng.Next(0, 11);

        /// <summary>Upgrades a hero hopes for: a chance for each slot below the best tier their level allows.</summary>
        public static GearSlot[] RollGearWants(ContentDb content, Random rng, int level, int armourTier, int weaponTier)
        {
            int max = Gear.MaxTierFor(level);
            var wants = new List<GearSlot>();
            if (armourTier < max && rng.NextDouble() < content.Rules.GearWantChance) wants.Add(GearSlot.Armour);
            if (weaponTier < max && rng.NextDouble() < content.Rules.GearWantChance) wants.Add(GearSlot.Weapon);
            return wants.ToArray();
        }

        /// <summary>Fresh needs for a returning hero: the same number they had before, drawn again.</summary>
        public static NeedType[] RollNeeds(ContentDb content, Random rng, int count, Func<BuildingDef, bool> available = null)
        {
            var pool = NeedPool(content, available);
            return pool.OrderBy(_ => rng.Next()).Take(Math.Min(count, pool.Count)).ToArray();
        }

        static string Pick(List<string> list, Random rng) => list.Count == 0 ? "Hero" : list[rng.Next(list.Count)];

        static string PickSpecies(ContentDb content, Random rng, Func<SpeciesDef, bool> available)
        {
            var pool = content.Species.All.Where(s => available?.Invoke(s) ?? s.Unlock == SpeciesUnlock.Start).ToList();
            return pool.Count == 0 ? "Human" : pool[rng.Next(pool.Count)].Name;
        }

        static readonly string[] FiveStar =
        {
            "Exactly what I needed. I'd walk here through a horde for this.",
            "Clean town, cold drinks, only mildly haunted. Five stars.",
            "Fast service. The skeletons nearby are a fun touch.",
        };

        static readonly string[] FourStar =
        {
            "Good stuff, bit of a wait. I've queued for worse dungeons.",
            "Solid. Would visit again between quests.",
        };

        static readonly string[] ThreeStar =
        {
            "Got what I came for eventually. My patience is not a renewable resource.",
            "Fine. Just fine. The waiting was a side quest of its own.",
        };

        static readonly string[] TwoStar =
        {
            "Meh. The fight went sideways and so did my mood.",
            "Could be better. Could be a lot more undead-free, too.",
        };

        /// <summary>
        /// The review a hero leaves on their way out, averaging every part of the visit: how quickly each need
        /// was met and how the fight went. Null if nothing happened worth reviewing.
        /// </summary>
        public static Review VisitReview(Hero hero, Random rng)
        {
            if (hero.VisitRatings.Count == 0) return null;
            int stars = Math.Max(1, Math.Min(5, (int)Math.Round(hero.VisitRatings.Average(), MidpointRounding.AwayFromZero)));
            if (hero.WonFight && stars >= 4 && !string.IsNullOrEmpty(hero.Def.VictoryQuote))
                return new Review(hero.Name, stars, hero.Def.VictoryQuote, hero.Level);
            var lines = stars >= 5 ? FiveStar : stars == 4 ? FourStar : stars == 3 ? ThreeStar : TwoStar;
            return new Review(hero.Name, stars, lines[rng.Next(lines.Length)], hero.Level);
        }
    }
}
