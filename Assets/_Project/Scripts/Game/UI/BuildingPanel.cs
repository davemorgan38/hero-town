using System;
using System.Linq;
using HeroTown.Simulation;
using UnityEngine.UIElements;
using static HeroTown.Game.UI.UiKit;

namespace HeroTown.Game.UI
{
    public static partial class Panels
    {
        /// <summary>
        /// Everything about one building: status, production, workers, carriers, stock, working it by hand,
        /// and the town / Worker Home extras. Rebuilds when the game changes; bars update every frame.
        /// </summary>
        public static void OpenBuilding(ModalHost modal, GameSession session, Building building)
        {
            var def = building.Def;
            var content = session.Content;
            var body = new ScrollView();
            body.style.maxHeight = 760;
            var status = Text("", "unit__name");
            var autoProgress = Progress(0f);
            var craftProgress = Progress(0f);

            string Name(string itemId) => content.ItemName(itemId);
            string Stock(Inventory inv) =>
                inv.IsEmpty ? "empty" : string.Join(", ", inv.Items.Select(s => $"{s.Amount} {Name(s.ItemId)}"));
            VisualElement Section(string title) => El(null, Text(title, "unit__name"));

            void Rebuild()
            {
                body.Clear();

                // --- Automatic production
                if (def.AutoRecipeId != null)
                {
                    var recipe = content.Recipes.Get(def.AutoRecipeId);
                    var section = Section("Production");
                    string inputs = recipe.Inputs.Length == 0 ? string.Empty
                        : " from " + string.Join(" + ", recipe.Inputs.Select(i => $"{i.Amount} {Name(i.ItemId)}"));
                    section.Add(Text($"Makes {recipe.Output.Amount} {Name(recipe.Output.ItemId)}{inputs} every {recipe.CraftSeconds:0.#}s when fully staffed.", "subtle"));
                    if (def.UsesTownStock) section.Add(Text("Takes its ingredients from the town.", "subtle"));
                    if (def.RequiredNodeId != null)
                    {
                        string nodeName = content.Nodes.Get(def.RequiredNodeId).Name;
                        section.Add(building.LinkedNode != null
                            ? Text($"Gathering from a {nodeName}.", "ok")
                            : Text($"Not connected: build next to a {nodeName}, or link one with a path.", "missing"));
                    }
                    if (def.RequiredTerrain != null) section.Add(Text($"Growing on {def.RequiredTerrain} land.", "ok"));
                    if (recipe.Inputs.Length > 0 && !def.UsesTownStock)
                        section.Add(Text($"Ingredients delivered here: {Stock(building.Input)}", "body-text"));
                    section.Add(autoProgress);
                    body.Add(section);
                }

                // --- Workers
                if (def.WorkerSlots > 0)
                {
                    var minus = Btn("-", () => session.UnassignWorker(building), "btn btn--secondary");
                    var plus = Btn("+", () => session.AssignWorker(building));
                    minus.SetEnabled(building.Workers > 0);
                    plus.SetEnabled(building.Workers < def.WorkerSlots && session.FreeWorkers > 0);
                    var row = El("row", Text($"Workers {building.Workers}/{def.WorkerSlots}   ", "body-text"), minus, plus,
                        Text($"   {session.FreeWorkers} free in town (free workers carry goods)", "subtle"));
                    var section = Section("Workers");
                    section.Add(row);
                    if (session.WorkerCapacity == 0) section.Add(Text("Build a Worker Home in the Town view to get workers.", "missing"));
                    body.Add(section);
                }

                // --- Carriers (free workers fetch output from area buildings)
                if (def.AutoRecipeId != null && def.Placement == MapKind.Area && !def.IsTown)
                {
                    var recipe = content.Recipes.Get(def.AutoRecipeId);
                    string item = recipe.Output.ItemId;
                    var section = Section("Carriers");
                    var coming = session.Carriers.Where(c => c.Source == building || c.Destination == building).ToList();
                    if (session.Carriers.Count == 0)
                        section.Add(Text(session.WorkerCapacity == 0
                            ? "Free workers carry goods home. Build a Worker Home to get workers."
                            : "Every worker has a job, so nobody is free to carry goods. Take one off a job to free them up.", "missing"));
                    else
                        section.Add(Text($"Free workers carry goods home: {session.IdleCarriers} of {session.Carriers.Count} waiting for a job. " +
                                         "The biggest pile goes first; paths make them quicker.", "subtle"));
                    foreach (var c in coming)
                        section.Add(Text(c.State == CarrierState.Fetching ? $"A carrier is on the way for {c.Reserved} {Name(c.ItemId)}."
                            : $"A carrier is taking {c.Carrying} {Name(c.ItemId)} to the {c.Destination.Def.Name}.", "ok"));
                    bool first = session.PriorityItemId == item;
                    var prioritise = Btn(first ? $"{Name(item)} first ({session.PriorityMinutesLeft / 60f:0.#}h left): stop" : $"Carry {Name(item)} first",
                        () => session.Prioritise(item), first ? "btn btn--secondary" : "btn");
                    prioritise.tooltip = $"Carriers fetch {Name(item)} before anything else for {content.Rules.PriorityHours:0.#} game hours.";
                    section.Add(prioritise);
                    body.Add(section);
                }

                // --- Output
                if (def.AutoRecipeId != null)
                {
                    var take = Btn("Take all", () => session.TakeOutput(building), "btn btn--secondary");
                    take.SetEnabled(!building.Output.IsEmpty);
                    body.Add(El("row", Text($"Output ({def.OutputCapacity} max each): {Stock(building.Output)}   ", "body-text"), take));
                }

                // --- Working it yourself (simple buildings only: right-click on the map)
                var handRecipe = session.HandRecipe(building);
                if (handRecipe != null)
                {
                    string where = def.Placement == MapKind.Area ? "It goes into your cards." : "It goes on the counter for heroes.";
                    string inputs = handRecipe.Inputs.Length == 0 ? string.Empty
                        : " Uses " + string.Join(" + ", handRecipe.Inputs.Select(i => $"{i.Amount} {Name(i.ItemId)}")) + " from your cards first, then the town.";
                    body.Add(El(null, Text("By hand", "unit__name"),
                        Text($"Right-click the {def.Name} on the map to make {handRecipe.Output.Amount} {Name(handRecipe.Output.ItemId)} yourself ({handRecipe.CraftSeconds:0.#}s).{inputs} {where}", "subtle"),
                        craftProgress));
                }

                // --- The town itself (its shared stock)
                if (def.IsTown)
                {
                    var section = Section("Town stock");
                    section.Add(Text("Shared with the town: town buildings cook with it, and workers eat from it.", "subtle"));
                    foreach (var stack in session.TownStock.Items.ToList())
                    {
                        string itemId = stack.ItemId;
                        section.Add(El("list-item", Text($"{stack.Amount} {Name(itemId)}", "body-text"),
                            Btn("Take 1", () =>
                            {
                                if (session.TownStock.Remove(itemId, 1)) session.PlayerInventory.Add(itemId, 1);
                            }, "btn btn--secondary")));
                    }
                    if (session.TownStock.IsEmpty) section.Add(Text("Empty. Free workers carry goods here, or drop off your own items.", "subtle"));
                    var deposit = Btn("Drop off all my items", () => session.DepositToTown());
                    deposit.SetEnabled(!session.PlayerInventory.IsEmpty);
                    section.Add(deposit);
                    body.Add(section);
                }

                // --- The Town Landmark: shows the town level, and is rebuilt as it rises
                if (def.Id == Ids.TownLandmark)
                {
                    var (minLevel, maxLevel) = GameSession.HeroLevelRange(session.TownLevel);
                    var section = Section($"Town level {session.TownLevel}");
                    section.Add(Text("The heart of the town. As word of your town spreads it's rebuilt, grander at every level. " +
                                     "Good reviews raise the town level, and reviews from stronger heroes count for more.", "body-text"));
                    section.Add(Text($"Heroes of level {minLevel}-{maxLevel} visit a town of this level.", "subtle"));
                    var progress = Progress(session.TownLevelProgress);
                    progress.tooltip = session.IsMaxTownLevel ? "The town is as famous as it gets." : "Progress to the next town level";
                    section.Add(progress);
                    body.Add(section);
                }

                // --- Ranger's Lodge: the scouts and their trips
                if (def.Id == Ids.RangersLodge)
                {
                    var section = Section($"Scouts: {session.ScoutsHome} home, {session.ScoutTrips.Count} out");
                    section.Add(Text("Workers here are your scouts. Send one from an area's panel on the World Map, or with Send a scout while you're looking at the area. " +
                                     $"Each trip takes {session.Content.Rules.ScoutProvisions} food from the town and learns more about the area. Heroes can only fight what scouts have spotted.", "subtle"));
                    foreach (var trip in session.ScoutTrips)
                    {
                        section.Add(Text($"Scouting {trip.Area.Name}: back in about {Math.Max(0f, trip.HoursLeft):0.#} game hours", "body-text"));
                        section.Add(Progress(trip.Progress));
                    }
                    body.Add(section);
                }

                // --- Upgrades (a guild unlocks more of its class's town cards at each level)
                if (def.MaxLevel > 1 || def.GuildClass != null)
                {
                    var section = Section($"Level {building.Level} of {def.MaxLevel}");
                    if (def.GuildClass != null)
                    {
                        string cls = content.HeroClasses.TryGet(def.GuildClass, out var hc) ? hc.Name : def.GuildClass;
                        int forSale = content.TownCards.All.Count(c => c.ClassId == def.GuildClass && c.GuildLevel > 0 && c.GuildLevel <= building.Level);
                        int later = content.TownCards.All.Count(c => c.ClassId == def.GuildClass && c.GuildLevel > building.Level);
                        section.Add(Text($"{cls} heroes come to the town. {forSale} {cls} card(s) can be bought for the town deck with town points"
                                         + (later > 0 ? $"; upgrading unlocks {later} more." : "."), "body-text"));
                    }
                    var cost = session.UpgradeCost(building);
                    if (cost != null)
                    {
                        string why = session.UpgradeProblem(building);
                        var upgrade = Btn($"Upgrade to level {building.Level + 1}: " + string.Join(", ", cost.Select(c => $"{c.Amount} {Name(c.ItemId)}")),
                            () => session.UpgradeBuilding(building));
                        upgrade.SetEnabled(why == null);
                        upgrade.tooltip = why ?? "Paid from the town's stock.";
                        section.Add(upgrade);
                        if (why != null) section.Add(Text(why, "missing"));
                    }
                    if (def.GuildClass != null) section.Add(Btn("Open the town deck", () => TownDeckPanel.Open(modal, session), "btn btn--secondary"));
                    body.Add(section);
                }

                // --- Worker Home
                if (def.Housing > 0)
                {
                    var section = Section("Residents");
                    section.Add(Text($"Houses {def.Housing}. Town total: {session.Workers}/{session.WorkerCapacity} workers ({session.FreeWorkers} free to carry goods).", "body-text"));
                    var rules = content.Rules;
                    var day = (int)(session.NextPaydayMinutes / GameClock.MinutesPerDay) + 1;
                    var hour = (int)(session.NextPaydayMinutes % GameClock.MinutesPerDay) / 60;
                    string pay = rules.WorkerGoldPerPayday > 0 ? $" and {rules.WorkerGoldPerPayday} gold" : string.Empty;
                    section.Add(Text($"Each worker eats {rules.WorkerFoodPerPayday} food{pay} every {rules.PaydayHours:0} hours. Next payday: Day {day} {hour:00}:00.", "subtle"));
                    if (session.UnpaidStrikes > 0) section.Add(Text("Workers went hungry last payday. They'll leave if it happens again!", "missing"));
                    body.Add(section);
                }
            }

            Rebuild();
            int version = session.Version;
            modal.Open(ModalHost.Frame(def.Name, modal.Close, Text(def.Description, "subtle"), status, body),
                _ =>
                {
                    status.text = def.AutoRecipeId == null && !building.IsCrafting ? string.Empty
                        : "Status: " + GameSession.Describe(building.Status);
                    status.EnableInClassList("missing", building.IsProblem);
                    status.EnableInClassList("ok", building.Status == BuildingStatus.Working);
                    SetProgress(autoProgress, building.AutoProgress);
                    SetProgress(craftProgress, building.CraftProgress);
                    if (session.Version == version) return;
                    version = session.Version;
                    Rebuild();
                });
        }
    }
}
