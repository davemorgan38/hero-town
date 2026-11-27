using System.Linq;
using HeroTown.Simulation;
using UnityEngine.UIElements;
using static HeroTown.Game.UI.UiKit;

namespace HeroTown.Game.UI
{
    public static partial class Panels
    {
        /// <summary>
        /// Everything about one building: status, production, workers, carters, stock, hand recipes,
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
                        Text($"   {session.FreeWorkers} free in town", "subtle"));
                    var section = Section("Workers");
                    section.Add(row);
                    if (session.WorkerCapacity == 0) section.Add(Text("Build a Worker Home in the Town view to get workers.", "missing"));
                    body.Add(section);
                }

                // --- Carters
                if (def.CarterSlots > 0)
                {
                    var section = Section($"Carters {building.Carters}/{def.CarterSlots}");
                    foreach (var delivery in building.Deliveries.ToList())
                    {
                        string doing = delivery.State == CarterState.Blocked ? "blocked: the path is broken!"
                            : delivery.State == CarterState.Delivering ? $"carrying {delivery.CargoAmount} {Name(delivery.CargoItemId)}"
                            : delivery.State == CarterState.Returning ? "walking back"
                            : "waiting for goods";
                        var captured = delivery;
                        section.Add(El("list-item",
                            Text($"To {delivery.Destination.Def.Name} ({delivery.Length} tiles): {doing}", delivery.State == CarterState.Blocked ? "missing" : "body-text"),
                            Btn("Stop", () => session.RemoveDelivery(captured), "btn btn--secondary")));
                    }
                    if (building.Carters < def.CarterSlots)
                    {
                        var options = session.DeliveryOptions(building);
                        if (options.Count == 0)
                        {
                            section.Add(Text("Nowhere to deliver yet. Lay paths (Paths button) to connect this to a building that uses its output, like the town.", "subtle"));
                        }
                        else
                        {
                            var row = El("row", Text("Send a carter to: ", "body-text"));
                            foreach (var (destination, length) in options)
                            {
                                var button = Btn($"{destination.Def.Name} ({length} tiles)", () => session.AddDelivery(building, destination));
                                button.SetEnabled(session.FreeWorkers > 0);
                                row.Add(button);
                            }
                            section.Add(row);
                            if (session.FreeWorkers == 0) section.Add(Text("Carters are workers too: you need a free worker.", "missing"));
                        }
                    }
                    body.Add(section);
                }

                // --- Output
                if (def.AutoRecipeId != null || def.RecipeIds.Length > 0)
                {
                    var take = Btn("Take all", () => session.TakeOutput(building), "btn btn--secondary");
                    take.SetEnabled(!building.Output.IsEmpty);
                    body.Add(El("row", Text($"Output ({def.OutputCapacity} max each): {Stock(building.Output)}   ", "body-text"), take));
                }

                // --- Hand recipes (town buildings the player can work themselves)
                foreach (var id in def.RecipeIds)
                {
                    var recipe = content.Recipes.Get(id);
                    var inputs = El("row");
                    foreach (var input in recipe.Inputs)
                    {
                        bool have = session.Spendable(input.ItemId) >= input.Amount;
                        inputs.Add(Text($"{input.Amount} {Name(input.ItemId)} ({session.Spendable(input.ItemId)})  ", have ? "ok" : "missing"));
                    }
                    var info = El(null, Text($"Make {recipe.Name} by hand", "unit__name"), inputs,
                        Text($"Takes {recipe.CraftSeconds:0} seconds. Uses ingredients from your cards first, then the town's stock.", "subtle"));
                    var make = Btn("Make", () => session.StartCraft(building, recipe));
                    make.SetEnabled(session.CanCraft(building, recipe));
                    body.Add(El("list-item", info, make));
                }
                if (def.RecipeIds.Length > 0) body.Add(craftProgress);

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
                    if (session.TownStock.IsEmpty) section.Add(Text("Empty. Send carters here, or drop off your own items.", "subtle"));
                    var deposit = Btn("Drop off all my items", () => session.DepositToTown());
                    deposit.SetEnabled(!session.PlayerInventory.IsEmpty);
                    section.Add(deposit);
                    body.Add(section);
                }

                // --- The town statue: how the town will level up
                if (def.Id == Ids.TownStatue)
                {
                    var section = Section($"Town level {session.TownLevel}");
                    section.Add(Text("Restoring this statue, and later building it grander, is how your town grows. " +
                                     "Each stage will need a lot of materials, some only found in far-off areas.", "body-text"));
                    section.Add(Text("Repairs aren't available yet.", "subtle"));
                    body.Add(section);
                }

                // --- Worker Home
                if (def.Housing > 0)
                {
                    var section = Section("Residents");
                    section.Add(Text($"Houses {def.Housing}. Town total: {session.Workers}/{session.WorkerCapacity} workers ({session.FreeWorkers} free).", "body-text"));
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
