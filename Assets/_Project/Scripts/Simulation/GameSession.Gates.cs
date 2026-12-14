using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// Biome gates. Some biomes can only be entered carrying something made from the biome before (lanterns for the
    /// Dark Forest). Every scout on a trip there uses one up, and so does every hero in a party fighting there, so the
    /// gate stays an economic goal: mass-produce the item, then push in. Lanterns come from your own cards first,
    /// then the town's stock.
    /// </summary>
    public sealed partial class GameSession
    {
        /// <summary>What it takes to go into this area (one per scout or hero), or null if nothing.</summary>
        public string EntryItem(Area area) => area == null || area.Claimed ? null : Biomes.EntryItem(area.Biome);

        /// <summary>Entry items on hand: in your cards and the town.</summary>
        public int EntryItemsHeld(string itemId) => itemId == null ? 0 : Spendable(itemId);

        /// <summary>Why this many people can't go into the area (not enough of its entry item), or null if they can.</summary>
        public string GateProblem(Area area, int people, string who)
        {
            string item = EntryItem(area);
            if (item == null || people <= 0 || EntryItemsHeld(item) >= people) return null;
            string name = Content.ItemName(item).ToLowerInvariant();
            string why = area.Biome == Biome.DarkForest ? $"It's pitch dark under the trees of {area.Name}. " : string.Empty;
            int held = EntryItemsHeld(item);
            // None at all, and no way to make them yet: point at the boss that guards the recipe.
            var maker = Content.Buildings.All.FirstOrDefault(b => b.AutoRecipeId != null && Content.Recipes.TryGet(b.AutoRecipeId, out var r) && r.Output.ItemId == item);
            if (held == 0 && maker?.UnlockedByBoss != null && !BeatenBosses.Contains(maker.UnlockedByBoss))
            {
                string boss = Content.Enemies.TryGet(maker.UnlockedByBoss, out var b) ? b.Name : "a boss";
                return why + $"{who} won't go in without a {name}. Beat {boss} to learn how to make them.";
            }
            return why + (people == 1 ? $"{who} needs a {name} to go in" : $"{who} need a {name} each ({people})")
                   + $"; you have {held}." + (maker != null ? $" Make more at the {maker.Name}." : string.Empty);
        }

        /// <summary>Why this many heroes can't fight this group, or null if they can (the group must also be spotted: see <see cref="CanFight"/>).</summary>
        public string FightProblem(EnemyGroup group, int heroes) =>
            GateProblem(group == null ? null : AreaAt(group.Coord), heroes, heroes == 1 ? "Your hero" : "Your heroes");

        /// <summary>Uses up the entry items for this many people going into the area.</summary>
        void PayEntry(Area area, int people)
        {
            string item = EntryItem(area);
            if (item != null && people > 0) Pay(new[] { new ItemAmount(item, people) });
        }
    }
}
