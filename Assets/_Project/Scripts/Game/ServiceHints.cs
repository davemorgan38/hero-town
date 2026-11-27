using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;

namespace HeroTown.Game
{
    /// <summary>
    /// When a hero turns up wanting something the town isn't currently making, suggests serving them by hand:
    /// which building makes it, and what you need to gather to make one yourself.
    /// </summary>
    public static class ServiceHints
    {
        public static IEnumerable<string> For(GameSession session, Hero hero)
        {
            var content = session.Content;
            foreach (var need in hero.Needs.Where(n => !n.Met && n.Kind == NeedKind.Buy))
            {
                string item = content.ItemName(need.ItemId);
                var producers = session.Buildings.Where(b => Makes(content, b.Def, need.ItemId)).ToList();
                if (producers.Any(b => b.Output.Has(need.ItemId, 1) || RunningOnItsOwn(session, b))) continue;

                var def = content.Buildings.All.FirstOrDefault(d => d.Buildable && Makes(content, d, need.ItemId));
                if (def == null) continue;
                var recipe = def.RecipeIds.Concat(new[] { def.AutoRecipeId }).Where(id => id != null)
                    .Select(id => content.Recipes.Get(id)).First(r => r.Output.ItemId == need.ItemId);
                string inputs = string.Join(" + ", recipe.Inputs.Select(i =>
                {
                    int mine = session.PlayerInventory.Count(i.ItemId);
                    int inTown = session.TownStock.Count(i.ItemId);
                    string where = inTown > 0 ? $" + {inTown} in town" : string.Empty;
                    return $"{i.Amount} {content.ItemName(i.ItemId)} (you have {mine}{where})";
                }));

                if (producers.Count == 0)
                    yield return $"{hero.Name} wants {item}. Build a {def.Name} (Build button), then make one by hand from {inputs}.";
                else
                    yield return $"{hero.Name} wants {item}, but nobody is making it right now. Click the {def.Name} and make one by hand from {inputs}. Ingredients come from your cards, then the town's stock; gather anything missing yourself.";
            }
        }

        static bool Makes(ContentDb content, BuildingDef def, string itemId) =>
            def.RecipeIds.Concat(new[] { def.AutoRecipeId }).Where(id => id != null)
                .Any(id => content.Recipes.TryGet(id, out var r) && r.Output.ItemId == itemId);

        /// <summary>Staffed and able to cook from the town's stock, so it will sort itself out.</summary>
        static bool RunningOnItsOwn(GameSession session, Building building)
        {
            var def = building.Def;
            if (def.AutoRecipeId == null || (def.WorkerSlots > 0 && building.Workers == 0)) return false;
            var recipe = session.Content.Recipes.Get(def.AutoRecipeId);
            var source = def.UsesTownStock ? session.TownStock : building.Input;
            return building.IsCrafting || building.AutoProgress > 0f || source.HasAll(recipe.Inputs);
        }
    }
}
