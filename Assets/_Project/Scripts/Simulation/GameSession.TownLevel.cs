using System;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// The town level, earned from reviews. Each review moves a hidden town score by (stars - 3) x the reviewer's
    /// level: a 5-star review from a level 10 hero is worth +20, a 3-star review nothing, a 1-star review from a
    /// level 2 hero -4. The town levels up as soon as the score reaches the next threshold, and never levels down:
    /// bad reviews only eat into progress towards the next level. The town level decides how strong the heroes
    /// who visit can be.
    /// </summary>
    public sealed partial class GameSession
    {
        /// <summary>Hidden from players, who see <see cref="TownLevelProgress"/> instead.</summary>
        public int TownScore { get; private set; }

        /// <summary>Starts at 1. Rises with the town score.</summary>
        public int TownLevel { get; private set; } = 1;

        public bool IsMaxTownLevel => TownLevel >= Rules.MaxTownLevel;

        /// <summary>The town score a level needs (level 1 needs nothing).</summary>
        public int ScoreForTownLevel(int level)
        {
            if (level <= 1) return 0;
            var thresholds = Rules.TownLevelThresholds ?? Array.Empty<int>();
            int index = level - 2;
            if (index < thresholds.Length) return thresholds[index];
            int last = thresholds.Length > 0 ? thresholds[thresholds.Length - 1] : 0;
            return last + (index - thresholds.Length + 1) * Math.Max(1, Rules.TownLevelStep);
        }

        /// <summary>0..1 of the way from this level to the next (1 at the top level).</summary>
        public float TownLevelProgress
        {
            get
            {
                if (IsMaxTownLevel) return 1f;
                int from = ScoreForTownLevel(TownLevel), to = ScoreForTownLevel(TownLevel + 1);
                return to <= from ? 1f : Math.Max(0f, Math.Min(1f, (TownScore - from) / (float)(to - from)));
            }
        }

        /// <summary>How much a review moves the town score: (stars - 3) x the reviewer's level.</summary>
        public static int ScoreFor(Review review) => (review.Stars - 3) * Math.Max(1, review.HeroLevel);

        void ScoreReview(Review review)
        {
            // Never below what this level needed: the town keeps its level whatever the reviews say.
            TownScore = Math.Max(ScoreForTownLevel(TownLevel), TownScore + ScoreFor(review));
            while (!IsMaxTownLevel && TownScore >= ScoreForTownLevel(TownLevel + 1))
            {
                TownLevel++;
                TownPoints += Rules.TownPointsPerLevel;
                var (min, max) = HeroLevelRange(TownLevel);
                Raise(GameEventType.TownLevelUp, this,
                    $"Hero Town is now level {TownLevel}! Word has spread: heroes of level {min}-{max} will start to visit, and you have {Rules.TownPointsPerLevel} more town points for cards.");
            }
            Touch();
        }

        /// <summary>The levels of hero a town of this level attracts.</summary>
        public static (int min, int max) HeroLevelRange(int townLevel)
        {
            int max = Math.Min(20, Math.Max(1, 2 * townLevel - 1));
            return (Math.Max(1, max - 3), max);
        }
    }
}
