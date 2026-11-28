using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// What the player has discovered. A material is discovered once you've had some (in your cards or the
    /// town's stock) or can see where it comes from (a node out of the mist). Buildings stay hidden until
    /// every material they need is discovered, so late-game buildings appear as you explore.
    /// </summary>
    public sealed partial class GameSession
    {
        readonly HashSet<string> obtainedItems = new HashSet<string>();
        bool unlockTrackingHooked;

        void HookUnlockTracking()
        {
            if (unlockTrackingHooked) return;
            unlockTrackingHooked = true;
            PlayerInventory.ItemAdded += id => obtainedItems.Add(id);
            TownStock.ItemAdded += id => obtainedItems.Add(id);
        }

        public bool IsDiscovered(string itemId) => IsDiscovered(itemId, 0);

        /// <summary>
        /// Had some, can see where it comes from, or an unlocked building can make it from nothing new
        /// (a farm only needs wood, so sugar cane counts as known).
        /// </summary>
        bool IsDiscovered(string itemId, int depth)
        {
            HookUnlockTracking();
            if (itemId == null) return true;
            if (obtainedItems.Contains(itemId) || PlayerInventory.Has(itemId, 1) || TownStock.Has(itemId, 1)) return true;
            if (Nodes.Any(n => n.Def.YieldItemId == itemId && !n.Map.Get(n.Coord).Fogged)) return true;
            if (depth >= 3) return false;
            return Content.Buildings.All.Any(b => b.Buildable && RecipeOutputs(b).Contains(itemId)
                                                  && MaterialsFor(b).All(m => m != itemId && IsDiscovered(m, depth + 1)));
        }

        /// <summary>Everything a building can make, automatically or by hand.</summary>
        IEnumerable<string> RecipeOutputs(BuildingDef def) =>
            def.RecipeIds.Concat(new[] { def.AutoRecipeId }).Where(id => id != null && Content.Recipes.TryGet(id, out _))
                .Select(id => Content.Recipes.Get(id).Output.ItemId);

        /// <summary>Every material a building involves: what it costs, what it uses, and what its node gives.</summary>
        public IEnumerable<string> MaterialsFor(BuildingDef def)
        {
            foreach (var c in def.Cost) yield return c.ItemId;
            foreach (var recipeId in def.RecipeIds.Concat(new[] { def.AutoRecipeId }).Where(id => id != null))
            {
                if (!Content.Recipes.TryGet(recipeId, out var recipe)) continue;
                foreach (var input in recipe.Inputs) yield return input.ItemId;
            }
            if (def.RequiredNodeId != null && Content.Nodes.TryGet(def.RequiredNodeId, out var node)) yield return node.YieldItemId;
        }

        /// <summary>Shown in the Build menu (and buildable) once every material it involves is discovered.</summary>
        public bool IsUnlocked(BuildingDef def) => def.Buildable && (WorkersUnlocked || !NeedsWorkers(def)) && MaterialsFor(def).All(IsDiscovered);

        /// <summary>
        /// False until the townsfolk from the shanty camp come home (in the tutorial); until then you serve
        /// heroes by hand and buildings that only work with workers stay hidden.
        /// </summary>
        public bool WorkersUnlocked { get; set; } = true;

        /// <summary>The camp in the story area has been visited and its people have agreed to work for you.</summary>
        public bool CampVisited { get; private set; }

        /// <summary>Worker homes, and buildings that only run with workers (no way to work them by hand).</summary>
        public static bool NeedsWorkers(BuildingDef def) => def.Housing > 0 || (def.WorkerSlots > 0 && def.RecipeIds.Length == 0);

        /// <summary>Talking to the campers once their area is safe: they agree to come home and work.</summary>
        public bool VisitCamp()
        {
            var area = World?.StoryArea;
            if (CampVisited || area == null || !area.Claimed) return false;
            CampVisited = true;
            WorkersUnlocked = true;
            Raise(GameEventType.CampVisited, area, "The townsfolk will come home and work for you. Build them a Worker Home!");
            return true;
        }

        /// <summary>The materials still to discover before a building appears.</summary>
        public IEnumerable<string> MissingMaterials(BuildingDef def) => MaterialsFor(def).Distinct().Where(id => !IsDiscovered(id));
    }
}
