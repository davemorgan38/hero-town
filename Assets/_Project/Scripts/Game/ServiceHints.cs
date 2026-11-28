using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;

namespace HeroTown.Game
{
    /// <summary>How the player could meet a hero's need by hand: which building, which recipe, which ingredients.</summary>
    public sealed class ServicePlan
    {
        public NeedType Need;
        public BuildingDef Building;
        public RecipeDef Recipe;
        /// <summary>True if one of these buildings already stands in town.</summary>
        public bool Built;
    }

    /// <summary>
    /// Works out how to meet a need by hand, and suggests it when a hero wants something nobody is making.
    /// Also used by the tutorial to build its checklists.
    /// </summary>
    public static class ServiceHints
    {
        /// <summary>The easiest way to make something that meets the need, preferring buildings you already have.</summary>
        public static ServicePlan Plan(GameSession session, NeedType need)
        {
            var content = session.Content;
            ServicePlan best = null;
            foreach (var def in content.Buildings.All.Where(d => d.Placement == MapKind.Town))
            {
                bool built = session.Buildings.Any(b => b.Def == def);
                if (!built && !session.IsUnlocked(def)) continue;
                foreach (var recipe in def.RecipeIds.Concat(new[] { def.AutoRecipeId }).Where(id => id != null)
                             .Select(id => content.Recipes.Get(id)))
                {
                    if (!content.Items.TryGet(recipe.Output.ItemId, out var item) || item.Satisfies != need) continue;
                    var plan = new ServicePlan { Need = need, Building = def, Recipe = recipe, Built = built };
                    if (best == null || (built && !best.Built)) best = plan;
                }
            }
            return best;
        }

        /// <summary>True if a staffed building is already making something for this need, or has it ready.</summary>
        public static bool AlreadyCovered(GameSession session, NeedType need) =>
            session.Buildings.Any(b => b.Map == session.TownMap && (session.BestItemFor(b, need) != null || RunningOnItsOwn(session, b, need)));

        public static IEnumerable<string> For(GameSession session, Hero hero)
        {
            var content = session.Content;
            foreach (var need in hero.Needs.Where(n => !n.Met && !n.IsSellLoot))
            {
                if (AlreadyCovered(session, need.Type)) continue;
                var plan = Plan(session, need.Type);
                if (plan == null) continue;
                string item = content.ItemName(plan.Recipe.Output.ItemId);
                string inputs = string.Join(" + ", plan.Recipe.Inputs.Select(i =>
                {
                    int mine = session.PlayerInventory.Count(i.ItemId);
                    int inTown = session.TownStock.Count(i.ItemId);
                    string where = inTown > 0 ? $" + {inTown} in town" : string.Empty;
                    return $"{i.Amount} {content.ItemName(i.ItemId)} (you have {mine}{where})";
                }));

                if (!plan.Built)
                    yield return $"{hero.Name} wants {HeroNeed.Describe(need.Type)}. Build a {plan.Building.Name} (Build button), then make {item} by hand from {inputs}.";
                else
                    yield return $"{hero.Name} wants {HeroNeed.Describe(need.Type)}. Click the {plan.Building.Name} and make {item} by hand from {inputs}. Ingredients come from your cards, then the town's stock; gather anything missing yourself.";
            }
        }

        /// <summary>Staffed and able to cook something for this need from the town's stock.</summary>
        static bool RunningOnItsOwn(GameSession session, Building building, NeedType need)
        {
            var def = building.Def;
            if (def.AutoRecipeId == null || (def.WorkerSlots > 0 && building.Workers == 0)) return false;
            var recipe = session.Content.Recipes.Get(def.AutoRecipeId);
            if (session.Content.Items.Get(recipe.Output.ItemId).Satisfies != need) return false;
            var source = def.UsesTownStock ? session.TownStock : building.Input;
            return building.IsCrafting || building.AutoProgress > 0f || source.HasAll(recipe.Inputs);
        }
    }
}
