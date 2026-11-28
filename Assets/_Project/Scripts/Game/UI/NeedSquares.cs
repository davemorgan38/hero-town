using HeroTown.Simulation;
using UnityEngine.UIElements;
using static HeroTown.Game.UI.UiKit;

namespace HeroTown.Game.UI
{
    public static partial class Panels
    {
        /// <summary>
        /// A hero's visit as a row of squares: what they want on arrival, the fight (highlighted), then what
        /// they might want afterwards ("?" until the fight decides it: healing if hurt, selling if they looted).
        /// </summary>
        public static VisualElement NeedSquares(GameSession session, Hero hero)
        {
            var row = El("need-row");
            bool fought = hero.Phase == VisitPhase.AfterFight;

            if (!fought)
                foreach (var need in hero.Needs) row.Add(Square(Short(need.Type), Long(need.Type), need.Met, need.Disappointed ? "need--disappointed" : null));

            var fight = Square("FIGHT", "Win a fight (or go scouting) once their needs are met", fought, "need--fight");
            if (!fought && hero.State == HeroState.Ready) fight.AddToClassList("need--now");
            row.Add(fight);

            if (fought)
                foreach (var need in hero.Needs) row.Add(Square(Short(need.Type), Long(need.Type), need.Met, null));
            else
                row.Add(Square("?", "After the fight they may want healing (if hurt) or to sell loot (if they found some)", false, "need--maybe"));
            return row;
        }

        static VisualElement Square(string icon, string tooltip, bool met, string extraClass)
        {
            var square = El("need", Text(icon, "need__icon"), Text(met ? "done" : string.Empty, "need__label"));
            square.tooltip = tooltip;
            square.EnableInClassList("need--met", met);
            if (extraClass != null) square.AddToClassList(extraClass);
            return square;
        }

        public static string ShortNeed(NeedType type) => Short(type);

        static string Short(NeedType type)
        {
            switch (type)
            {
                case NeedType.Thirst: return "DRINK";
                case NeedType.Hunger: return "FOOD";
                case NeedType.Healing: return "HEAL";
                case NeedType.Weapon: return "WEAPON";
                case NeedType.Sleep: return "SLEEP";
                case NeedType.SellLoot: return "SELL";
                default: return type.ToString().ToUpperInvariant();
            }
        }

        static string Long(NeedType type) => $"Wants {HeroNeed.Describe(type)}";
    }
}
