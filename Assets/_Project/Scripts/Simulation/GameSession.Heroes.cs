using System;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// Heroes coming to town on their own: random new heroes and returning ones, with the town's
    /// reputation (average review stars) setting how often they come and how strong they can be.
    /// </summary>
    public sealed partial class GameSession
    {
        const int ReputationWindow = 20;

        float arrivalHours;
        int nextGeneratedHero = 1;

        /// <summary>The town's level. 1 while the statue in the square is ruined; restoring it will raise it.</summary>
        public int TownLevel { get; set; } = 1;

        /// <summary>Off during the scripted opening so only Brannoc turns up.</summary>
        public bool HeroArrivalsEnabled { get; set; } = true;

        /// <summary>Average stars over the most recent reviews; 3 until anyone has reviewed the town.</summary>
        public float Rating
        {
            get
            {
                if (Reviews.Count == 0) return 3f;
                return (float)Reviews.Skip(Math.Max(0, Reviews.Count - ReputationWindow)).Average(r => r.Stars);
            }
        }

        /// <summary>Game hours between arrivals: from 1.5x the base at 1 star down to 0.5x at 5 stars.</summary>
        public float ArrivalIntervalHours => Rules.HeroArrivalHours * (1.5f - (Rating - 1f) * 0.25f);

        public void PostReview(Review review)
        {
            Reviews.Add(review);
            Raise(GameEventType.ReviewPosted, review, $"{review.HeroName} left a {review.Stars}-star review: \"{review.Text}\"");
        }

        void UpdateArrivals(float gameHours)
        {
            if (!HeroArrivalsEnabled) return;
            if (Heroes.Count(h => h.IsInTown && h.State != HeroState.Leaving) >= Rules.MaxHeroesInTown) return;

            arrivalHours += gameHours;
            if (arrivalHours < ArrivalIntervalHours) return;
            arrivalHours = 0f;

            var returning = PickReturningHero();
            if (returning != null) ReturnHero(returning);
            else SpawnHero(HeroGenerator.Generate(Content, rng, Rating, Reviews.Count, $"visitor_{nextGeneratedHero++}", IsUnlocked));
        }

        /// <summary>A hero who left alive at least MinDaysAway ago, if the dice say someone returns.</summary>
        Hero PickReturningHero()
        {
            if (rng.NextDouble() >= Rules.ReturnChance) return null;
            double minAway = Rules.MinDaysAway * GameClock.MinutesPerDay;
            var candidates = DepartedHeroes.Where(h => Clock.TotalMinutes - h.DepartedAtMinutes >= minAway).ToList();
            return candidates.Count == 0 ? null : candidates[rng.Next(candidates.Count)];
        }

        /// <summary>Brings a departed hero back with fresh needs and gold (they've been off adventuring).</summary>
        public Hero ReturnHero(Hero hero)
        {
            if (!DepartedHeroes.Remove(hero)) return null;
            int needCount = Math.Max(1, hero.Needs.Count);
            hero.ResetForVisit(HeroGenerator.RollNeeds(Content, rng, needCount, IsUnlocked), HeroGenerator.RollGold(hero.Level, rng), TownEntrance);
            hero.State = HeroState.Arriving;
            Heroes.Add(hero);
            WalkIn(hero);
            Raise(GameEventType.HeroArrived, hero, $"{hero.Name} is back in town (visit {hero.Visits}). Wants: {NeedsText(hero)}");
            return hero;
        }
    }
}
