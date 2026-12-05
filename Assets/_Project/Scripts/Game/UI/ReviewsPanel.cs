using System.Linq;
using HeroTown.Simulation;
using UnityEngine.UIElements;
using static HeroTown.Game.UI.UiKit;

namespace HeroTown.Game.UI
{
    public static partial class Panels
    {
        /// <summary>The town's "social" page: overall rating, what it attracts, and every review, newest first.</summary>
        public static void OpenReviews(ModalHost modal, GameSession session)
        {
            var list = new ScrollView();
            list.style.maxHeight = 600;
            var summary = Text("", "unit__name");
            var effect = Text("", "subtle");
            int shown = -1;

            void Rebuild()
            {
                shown = session.Reviews.Count;
                summary.text = session.Reviews.Count == 0
                    ? "No reviews yet. Serve heroes what they want and they'll spread the word."
                    : $"Rating {session.Rating:0.0} / 5 from {session.Reviews.Count} review(s)";
                var (minLevel, maxLevel) = GameSession.HeroLevelRange(session.TownLevel);
                effect.text = $"Heroes arrive about every {session.ArrivalIntervalHours:0.#} game hours. More reviews, and better ones, bring them more often. " +
                              $"At town level {session.TownLevel}, heroes of level {minLevel}-{maxLevel} visit. Good reviews raise the town level, " +
                              "and reviews from stronger heroes count for more.";

                list.Clear();
                foreach (var review in Enumerable.Reverse(session.Reviews))
                {
                    var stars = Text($"{review.Stars}/5", review.Stars >= 4 ? "ok" : review.Stars <= 2 ? "missing" : "body-text");
                    stars.style.minWidth = 60;
                    var body = El(null, Text($"{review.HeroName} (Lv {review.HeroLevel})", "unit__name"), Text($"\"{review.Text}\"", "body-text"));
                    body.style.flexShrink = 1;
                    var row = El("list-item", stars, body);
                    row.style.justifyContent = Justify.FlexStart;
                    list.Add(row);
                }
            }

            Rebuild();
            modal.Open(ModalHost.Frame("Town Reviews", modal.Close, summary, effect, list),
                _ =>
                {
                    if (session.Reviews.Count != shown) Rebuild();
                });
        }
    }
}
