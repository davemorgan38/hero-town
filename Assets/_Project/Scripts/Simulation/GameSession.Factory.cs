using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// The factory side of the simulation: paths, workers and their upkeep, automatic production,
    /// carters moving goods along paths, and the shared town.
    /// </summary>
    public sealed partial class GameSession
    {
        const float ProblemNoticeCooldown = 30f;

        bool topologyDirty = true;
        float workerArrivalHours;
        double nextPaydayMinutes = -1;
        float realTime;
        readonly Dictionary<Building, float> lastProblemNotice = new Dictionary<Building, float>();

        GameRules Rules => Content.Rules;

        /// <summary>Goods delivered to the town; town buildings and worker upkeep draw from it.</summary>
        public Inventory TownStock { get; } = new Inventory(999);

        public int Workers { get; private set; }
        public int WorkerCapacity => Buildings.Sum(b => b.Def.Housing);
        public int AssignedWorkers => Buildings.Sum(b => b.Workers + b.Carters);
        public int FreeWorkers => Workers - AssignedWorkers;
        /// <summary>1 after a payday where some workers went unfed/unpaid; they leave on the next one.</summary>
        public int UnpaidStrikes { get; private set; }
        public double NextPaydayMinutes => nextPaydayMinutes;
        public bool HasTown => Buildings.Any(b => b.Def.IsTown);

        // ------------------------------------------------------------------ paying for things

        /// <summary>How many the player can spend: their own cards plus the town.</summary>
        public int Spendable(string itemId) => PlayerInventory.Count(itemId) + (HasTown ? TownStock.Count(itemId) : 0);

        public bool CanPay(IReadOnlyList<ItemAmount> cost) => cost.All(c => Spendable(c.ItemId) >= c.Amount);

        /// <summary>Pays from the player's own cards first, then the town. All or nothing.</summary>
        public bool Pay(IReadOnlyList<ItemAmount> cost)
        {
            if (!CanPay(cost)) return false;
            foreach (var c in cost)
            {
                int fromPlayer = Math.Min(c.Amount, PlayerInventory.Count(c.ItemId));
                PlayerInventory.Remove(c.ItemId, fromPlayer);
                if (c.Amount > fromPlayer) TownStock.Remove(c.ItemId, c.Amount - fromPlayer);
            }
            Touch();
            return true;
        }

        // ------------------------------------------------------------------ paths

        public bool CanLayPath(HexMap map, HexCoord coord) =>
            map.Kind == MapKind.Area && map.TryGet(coord, out var tile) && tile.IsBuildable
            && CanPay(new[] { Rules.PathCost });

        public bool LayPath(HexMap map, HexCoord coord)
        {
            if (!CanLayPath(map, coord)) return false;
            Pay(new[] { Rules.PathCost });
            map.Get(coord).HasPath = true;
            topologyDirty = true;
            Touch();
            return true;
        }

        /// <summary>Removes a path tile and refunds its cost.</summary>
        public bool RemovePath(HexMap map, HexCoord coord)
        {
            if (!map.TryGet(coord, out var tile) || !tile.HasPath) return false;
            tile.HasPath = false;
            PlayerInventory.Add(Rules.PathCost.ItemId, Rules.PathCost.Amount);
            topologyDirty = true;
            Touch();
            return true;
        }

        /// <summary>
        /// Shortest route from one tile to another travelling only over path tiles
        /// (neighbouring tiles connect directly). Includes both ends; null if not connected.
        /// </summary>
        public static List<HexCoord> FindRoute(HexMap map, HexCoord from, HexCoord to)
        {
            if (from == to) return new List<HexCoord> { from };
            var cameFrom = new Dictionary<HexCoord, HexCoord>();
            var queue = new Queue<HexCoord>();
            queue.Enqueue(from);
            cameFrom[from] = from;
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var next in current.Neighbors())
                {
                    if (cameFrom.ContainsKey(next) || !map.TryGet(next, out var tile)) continue;
                    if (next == to)
                    {
                        cameFrom[next] = current;
                        var route = new List<HexCoord>();
                        for (var c = to; c != from; c = cameFrom[c]) route.Add(c);
                        route.Add(from);
                        route.Reverse();
                        return route;
                    }
                    if (!tile.HasPath) continue;
                    cameFrom[next] = current;
                    queue.Enqueue(next);
                }
            }
            return null;
        }

        /// <summary>Nearest visible node of the building's required type reachable by path (or adjacent).</summary>
        ResourceNode FindLinkedNode(Building building)
        {
            var required = building.Def.RequiredNodeId;
            if (required == null) return null;
            ResourceNode best = null;
            int bestLength = int.MaxValue;
            foreach (var node in Nodes.Where(n => n.Map == building.Map && n.Def.Id == required && !n.Map.Get(n.Coord).Fogged))
            {
                var route = FindRoute(building.Map, building.Coord, node.Coord);
                if (route != null && route.Count < bestLength)
                {
                    best = node;
                    bestLength = route.Count;
                }
            }
            return best;
        }

        // ------------------------------------------------------------------ workers

        public bool AssignWorker(Building building)
        {
            if (FreeWorkers <= 0 || building.Workers >= building.Def.WorkerSlots) return false;
            building.Workers++;
            Touch();
            return true;
        }

        public bool UnassignWorker(Building building)
        {
            if (building.Workers <= 0) return false;
            building.Workers--;
            Touch();
            return true;
        }

        // ------------------------------------------------------------------ deliveries

        /// <summary>Can this destination take this item (town takes anything; producers take their inputs)?</summary>
        public bool Accepts(Building destination, string itemId)
        {
            if (destination.Def.IsTown) return true;
            if (destination.Def.AutoRecipeId == null || destination.Def.UsesTownStock) return false;
            var recipe = Content.Recipes.Get(destination.Def.AutoRecipeId);
            return recipe.Inputs.Any(i => i.ItemId == itemId);
        }

        int SpaceAt(Building destination, string itemId) =>
            destination.Def.IsTown ? TownStock.SpaceFor(itemId) : destination.Input.SpaceFor(itemId);

        void DepositAt(Building destination, string itemId, int amount)
        {
            if (destination.Def.IsTown) TownStock.Add(itemId, amount);
            else destination.Input.Add(itemId, amount);
        }

        /// <summary>Items this building can produce, for working out where it could deliver to.</summary>
        IEnumerable<string> OutputsOf(Building building)
        {
            if (building.Def.AutoRecipeId != null) yield return Content.Recipes.Get(building.Def.AutoRecipeId).Output.ItemId;
        }

        /// <summary>Buildings this one could send a carter to, with the path length.</summary>
        public List<(Building destination, int length)> DeliveryOptions(Building source)
        {
            var options = new List<(Building, int)>();
            var outputs = OutputsOf(source).ToList();
            foreach (var destination in Buildings)
            {
                if (destination == source || destination.Map != source.Map) continue;
                if (source.Deliveries.Any(d => d.Destination == destination)) continue;
                if (!outputs.Any(item => Accepts(destination, item))) continue;
                var route = FindRoute(source.Map, source.Coord, destination.Coord);
                if (route != null) options.Add((destination, route.Count - 1));
            }
            return options.OrderBy(o => o.Item2).ToList();
        }

        /// <summary>Hires a free worker as a carter taking this building's output to <paramref name="destination"/>.</summary>
        public Delivery AddDelivery(Building source, Building destination)
        {
            if (source.Carters >= source.Def.CarterSlots || FreeWorkers <= 0) return null;
            if (source.Deliveries.Any(d => d.Destination == destination)) return null;
            var route = FindRoute(source.Map, source.Coord, destination.Coord);
            if (route == null) return null;
            var delivery = new Delivery(source, destination) { Route = route };
            source.Deliveries.Add(delivery);
            Touch();
            return delivery;
        }

        public void RemoveDelivery(Delivery delivery)
        {
            if (delivery.IsCarrying) delivery.Source.Output.Add(delivery.CargoItemId, delivery.CargoAmount);
            delivery.Source.Deliveries.Remove(delivery);
            Touch();
        }

        /// <summary>Empties the player's personal inventory into the town.</summary>
        public int DepositToTown()
        {
            if (!HasTown) return 0;
            int moved = 0;
            foreach (var stack in PlayerInventory.Items.ToList())
            {
                int added = TownStock.Add(stack.ItemId, stack.Amount);
                PlayerInventory.Remove(stack.ItemId, added);
                moved += added;
            }
            return moved;
        }

        // ------------------------------------------------------------------ tick

        void UpdateFactory(float dt, float gameHours)
        {
            realTime += dt;
            if (nextPaydayMinutes < 0)
            {
                double period = Rules.PaydayHours * 60.0;
                nextPaydayMinutes = Math.Ceiling(Clock.TotalMinutes / period) * period;
                if (nextPaydayMinutes <= Clock.TotalMinutes) nextPaydayMinutes += period;
            }
            if (topologyDirty) RefreshTopology();

            foreach (var building in Buildings) UpdateProduction(building, dt);
            foreach (var building in Buildings)
                foreach (var delivery in building.Deliveries) UpdateDelivery(delivery, dt);
            UpdateWorkers(gameHours);
        }

        void RefreshTopology()
        {
            topologyDirty = false;
            foreach (var building in Buildings)
            {
                building.LinkedNode = FindLinkedNode(building);
                foreach (var delivery in building.Deliveries)
                {
                    var route = FindRoute(building.Map, building.Coord, delivery.Destination.Coord);
                    bool same = route != null && delivery.Route != null && route.SequenceEqual(delivery.Route);
                    if (same) continue;
                    // The path changed under the carter: they drop back to the source and start again.
                    if (delivery.IsCarrying) building.Output.Add(delivery.CargoItemId, delivery.CargoAmount);
                    delivery.CargoAmount = 0;
                    delivery.CargoItemId = null;
                    delivery.Progress = 0f;
                    delivery.Route = route;
                    delivery.State = route == null ? CarterState.Blocked : CarterState.Idle;
                }
            }
            Touch();
        }

        void UpdateProduction(Building building, float dt)
        {
            var previous = building.Status;
            building.Status = RunProduction(building, dt);
            if (building.Status != previous) Touch();
            // No toast for a hand-workable building (e.g. the lemonade stand) having no worker: the player can run it.
            bool handWorked = building.Status == BuildingStatus.NoWorkers && building.Def.RecipeIds.Length > 0;
            if (building.Status != previous && building.IsProblem && building.Status != BuildingStatus.NoInput && !handWorked)
            {
                if (!lastProblemNotice.TryGetValue(building, out var last) || realTime - last > ProblemNoticeCooldown)
                {
                    lastProblemNotice[building] = realTime;
                    Raise(GameEventType.Notice, building, $"{building.Def.Name}: {Describe(building.Status)}");
                }
            }
        }

        public static string Describe(BuildingStatus status)
        {
            switch (status)
            {
                case BuildingStatus.Working: return "working";
                case BuildingStatus.NoWorkers: return "needs a worker";
                case BuildingStatus.NoInput: return "waiting for ingredients";
                case BuildingStatus.OutputFull: return "stopped, output store is full";
                case BuildingStatus.Stocked: return "fully stocked, waiting for heroes";
                case BuildingStatus.NotConnected: return "not connected to a resource";
                default: return "idle";
            }
        }

        /// <summary>A full output is a problem out in the area (nobody is collecting) but just "stocked" for a town shop.</summary>
        static BuildingStatus Full(Building building) =>
            building.Def.Placement == MapKind.Town ? BuildingStatus.Stocked : BuildingStatus.OutputFull;

        BuildingStatus RunProduction(Building building, float dt)
        {
            var def = building.Def;
            if (def.AutoRecipeId == null) return BuildingStatus.Idle;
            if (building.IsCrafting) return BuildingStatus.Working; // the player is making something by hand
            if (def.WorkerSlots > 0 && building.Workers == 0) return BuildingStatus.NoWorkers;
            if (def.RequiredNodeId != null && building.LinkedNode == null) return BuildingStatus.NotConnected;

            var recipe = Content.Recipes.Get(def.AutoRecipeId);
            var output = recipe.Output;
            var source = def.UsesTownStock ? TownStock : building.Input;

            if (!building.AutoCycleStarted)
            {
                if (building.Output.SpaceFor(output.ItemId) < output.Amount) return Full(building);
                if (!source.HasAll(recipe.Inputs)) return BuildingStatus.NoInput;
                source.RemoveAll(recipe.Inputs);
                building.AutoCycleStarted = true;
                building.AutoProgress = 0f;
            }

            float staffing = def.WorkerSlots > 0 ? (float)building.Workers / def.WorkerSlots : 1f;
            building.AutoProgress = Math.Min(1f, building.AutoProgress + dt * staffing / Math.Max(0.01f, recipe.CraftSeconds));
            if (building.AutoProgress < 1f) return BuildingStatus.Working;

            if (building.Output.SpaceFor(output.ItemId) < output.Amount) return Full(building);
            building.Output.Add(output.ItemId, output.Amount);
            building.AutoProgress = 0f;
            building.AutoCycleStarted = false;
            Touch();
            return BuildingStatus.Working;
        }

        void UpdateDelivery(Delivery delivery, float dt)
        {
            if (delivery.Route == null)
            {
                delivery.State = CarterState.Blocked;
                return;
            }

            switch (delivery.State)
            {
                case CarterState.Idle:
                case CarterState.Blocked:
                    foreach (var stack in delivery.Source.Output.Items.ToList())
                    {
                        if (!Accepts(delivery.Destination, stack.ItemId)) continue;
                        int space = SpaceAt(delivery.Destination, stack.ItemId);
                        int take = Math.Min(Math.Min(Rules.CarterCapacity, stack.Amount), space);
                        if (take <= 0) continue;
                        delivery.Source.Output.Remove(stack.ItemId, take);
                        delivery.CargoItemId = stack.ItemId;
                        delivery.CargoAmount = take;
                        delivery.State = CarterState.Delivering;
                        delivery.Progress = 0f;
                        Touch();
                        return;
                    }
                    delivery.State = CarterState.Idle;
                    break;

                case CarterState.Delivering:
                    delivery.Progress += dt * Rules.CarterSpeed;
                    if (delivery.Progress < delivery.Length) break;
                    int dropped = Math.Min(delivery.CargoAmount, SpaceAt(delivery.Destination, delivery.CargoItemId));
                    DepositAt(delivery.Destination, delivery.CargoItemId, dropped);
                    delivery.CargoAmount -= dropped;
                    delivery.State = CarterState.Returning;
                    delivery.Progress = 0f;
                    Touch();
                    break;

                case CarterState.Returning:
                    delivery.Progress += dt * Rules.CarterSpeed;
                    if (delivery.Progress < delivery.Length) break;
                    if (delivery.IsCarrying) delivery.Source.Output.Add(delivery.CargoItemId, delivery.CargoAmount);
                    delivery.CargoAmount = 0;
                    delivery.CargoItemId = null;
                    delivery.State = CarterState.Idle;
                    delivery.Progress = 0f;
                    Touch();
                    break;
            }
        }

        void UpdateWorkers(float gameHours)
        {
            if (Workers < WorkerCapacity)
            {
                workerArrivalHours += gameHours;
                if (workerArrivalHours >= Rules.WorkerArrivalHours)
                {
                    workerArrivalHours = 0f;
                    Workers++;
                    Raise(GameEventType.WorkerArrived, null, $"A worker moved into town ({Workers}/{WorkerCapacity})");
                }
            }
            else
            {
                workerArrivalHours = 0f;
            }

            if (Clock.TotalMinutes >= nextPaydayMinutes)
            {
                nextPaydayMinutes += Rules.PaydayHours * 60.0;
                Payday();
            }
        }

        int FoodInTownStock() =>
            TownStock.Items.Where(s => Content.Items.TryGet(s.ItemId, out var def) && def.Category == ItemCategory.Food).Sum(s => s.Amount);

        void EatFood(int amount)
        {
            foreach (var stack in TownStock.Items.ToList())
            {
                if (amount <= 0) return;
                if (!Content.Items.TryGet(stack.ItemId, out var def) || def.Category != ItemCategory.Food) continue;
                int eaten = Math.Min(amount, stack.Amount);
                TownStock.Remove(stack.ItemId, eaten);
                amount -= eaten;
            }
        }

        /// <summary>Feeds and pays every worker it can. Unfed/unpaid workers leave on the second miss in a row.</summary>
        void Payday()
        {
            if (Workers == 0) return;
            int food = Rules.WorkerFoodPerPayday;
            int gold = Rules.WorkerGoldPerPayday;
            int canFeed = food <= 0 ? Workers : FoodInTownStock() / food;
            int canPay = gold <= 0 ? Workers : Gold / gold;
            int served = Math.Min(Workers, Math.Min(canFeed, canPay));

            EatFood(served * food);
            Gold -= served * gold;
            int unserved = Workers - served;

            if (unserved == 0)
            {
                UnpaidStrikes = 0;
                Raise(GameEventType.Payday, null, $"Payday: {served} worker(s) fed and paid");
                return;
            }

            string why = canFeed < canPay ? "food in the town" : "gold";
            if (UnpaidStrikes == 0)
            {
                UnpaidStrikes = 1;
                Notify($"Payday: not enough {why} for {unserved} worker(s). They'll leave if it happens again!");
                return;
            }

            UnpaidStrikes = 0;
            RemoveWorkers(unserved);
            Notify($"{unserved} worker(s) left town: not enough {why}.");
        }

        void RemoveWorkers(int count)
        {
            Workers = Math.Max(0, Workers - count);
            while (AssignedWorkers > Workers)
            {
                var carterHolder = Buildings.LastOrDefault(b => b.Deliveries.Count > 0);
                if (carterHolder != null)
                {
                    RemoveDelivery(carterHolder.Deliveries[carterHolder.Deliveries.Count - 1]);
                    continue;
                }
                var busiest = Buildings.OrderByDescending(b => b.Workers).First();
                busiest.Workers--;
            }
            Touch();
        }
    }
}
