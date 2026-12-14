using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// Carriers: every worker without a production job carries goods. They wait wherever they last dropped
    /// something off. When a building has output that's wanted somewhere (the town takes anything; producers
    /// take their ingredients), the nearest idle carrier walks over, picks up a load and takes it there.
    /// The biggest pile goes first, unless the player has prioritised a resource for a while.
    /// Carriers can walk over any open land; paths just make them much quicker.
    /// </summary>
    public sealed partial class GameSession
    {
        readonly List<Carrier> carriers = new List<Carrier>();
        readonly Dictionary<string, int> carriedHome = new Dictionary<string, int>();

        public IReadOnlyList<Carrier> Carriers => carriers;
        public int IdleCarriers => carriers.Count(c => !c.IsBusy);

        /// <summary>Carriers fetch this before anything else until <see cref="PriorityUntilMinutes"/> (null = biggest pile first).</summary>
        public string PriorityItemId { get; private set; }
        public double PriorityUntilMinutes { get; private set; }
        public float PriorityMinutesLeft => PriorityItemId == null ? 0f : (float)Math.Max(0, PriorityUntilMinutes - Clock.TotalMinutes);

        /// <summary>How many of an item carriers have brought into the town's stock, ever.</summary>
        public int CarriedHome(string itemId) => carriedHome.TryGetValue(itemId, out var n) ? n : 0;

        /// <summary>Carriers fetch this resource first for a while (the rules' PriorityHours). Again to cancel.</summary>
        public void Prioritise(string itemId)
        {
            if (itemId == null || PriorityItemId == itemId)
            {
                PriorityItemId = null;
            }
            else
            {
                PriorityItemId = itemId;
                PriorityUntilMinutes = Clock.TotalMinutes + Rules.PriorityHours * 60.0;
            }
            Touch();
        }

        Building TownBuilding => Buildings.FirstOrDefault(b => b.Def.IsTown);

        // ------------------------------------------------------------------ tick

        void UpdateCarriers(float dt)
        {
            if (PriorityItemId != null && Clock.TotalMinutes >= PriorityUntilMinutes)
            {
                PriorityItemId = null;
                Touch();
            }
            SyncCarriers();
            foreach (var carrier in carriers) Walk(carrier, dt);
            Dispatch();
        }

        /// <summary>One carrier per free worker. They start at the town; extra ones (taken for a job) go idle ones first.</summary>
        void SyncCarriers()
        {
            var town = TownBuilding;
            int wanted = town == null ? 0 : Math.Max(0, FreeWorkers);
            while (carriers.Count < wanted)
            {
                carriers.Add(new Carrier(town.Map, town.Coord) { Id = nextId++ });
                Touch();
            }
            while (carriers.Count > wanted)
            {
                var leaving = carriers.LastOrDefault(c => !c.IsBusy) ?? carriers[carriers.Count - 1];
                DropJob(leaving);
                carriers.Remove(leaving);
                Touch();
            }
        }

        /// <summary>Gives back anything they were holding (to where it came from, or the town) and stands them down.</summary>
        void DropJob(Carrier carrier)
        {
            if (carrier.Carrying > 0)
            {
                int back = carrier.Source != null && Buildings.Contains(carrier.Source)
                    ? carrier.Source.Output.Add(carrier.ItemId, carrier.Carrying) : 0;
                if (back < carrier.Carrying) TownStock.Add(carrier.ItemId, carrier.Carrying - back);
            }
            carrier.Reset();
        }

        void Walk(Carrier carrier, float dt)
        {
            if (!carrier.IsBusy) return;
            if (!Buildings.Contains(carrier.Source) || !Buildings.Contains(carrier.Destination))
            {
                DropJob(carrier);
                Touch();
                return;
            }
            while (dt > 0f && carrier.Route.Count > 0)
            {
                float step = StepSeconds(carrier.Map, carrier.Position, carrier.Route[0]);
                float needed = (1f - carrier.StepProgress) * step;
                if (dt < needed)
                {
                    carrier.StepProgress += dt / step;
                    return;
                }
                dt -= needed;
                carrier.Position = carrier.Route[0];
                carrier.Route.RemoveAt(0);
                carrier.StepProgress = 0f;
            }
            if (carrier.Route.Count == 0) Arrive(carrier);
        }

        void Arrive(Carrier carrier)
        {
            if (carrier.State == CarrierState.Fetching)
            {
                var source = carrier.Source;
                int take = Math.Min(carrier.Reserved, source.Output.Count(carrier.ItemId));
                take = Math.Min(take, SpaceAt(carrier.Destination, carrier.ItemId));
                carrier.Reserved = 0;
                if (take <= 0)
                {
                    carrier.Reset(); // someone else got there first, or there's no room any more
                    Touch();
                    return;
                }
                source.Output.Remove(carrier.ItemId, take);
                carrier.Carrying = take;
                carrier.State = CarrierState.Delivering;
                if (!SetCarrierRoute(carrier, carrier.Destination.Coord)) Redirect(carrier);
                Touch();
                return;
            }

            // Delivering.
            var destination = carrier.Destination;
            int dropped = Math.Min(carrier.Carrying, SpaceAt(destination, carrier.ItemId));
            if (dropped > 0)
            {
                DepositAt(destination, carrier.ItemId, dropped);
                carrier.Carrying -= dropped;
                if (destination.Def.IsTown)
                    carriedHome[carrier.ItemId] = CarriedHome(carrier.ItemId) + dropped;
            }
            if (carrier.Carrying > 0 && !destination.Def.IsTown)
            {
                Redirect(carrier); // it filled up while they walked: take the rest to the town
            }
            else
            {
                // The town never really fills (999 of each), so anything left over here is simply let go.
                carrier.Reset();
            }
            Touch();
        }

        /// <summary>Sends a loaded carrier to the town instead; with no way there, the goods go back where they came from.</summary>
        void Redirect(Carrier carrier)
        {
            var town = TownBuilding;
            if (town != null && town != carrier.Destination && SetCarrierRoute(carrier, town.Coord))
            {
                carrier.Destination = town;
                return;
            }
            DropJob(carrier);
        }

        // ------------------------------------------------------------------ choosing jobs

        void Dispatch()
        {
            var idle = carriers.Where(c => !c.IsBusy).ToList();
            if (idle.Count == 0) return;
            var map = idle[0].Map;

            var jobs = new List<(Building source, string itemId, int available)>();
            foreach (var building in Buildings)
            {
                if (building.Map != map || building.Def.IsTown || building.Def.Placement == MapKind.Town || building.Output.IsEmpty) continue; // shops keep their goods for heroes
                foreach (var stack in building.Output.Items)
                {
                    int promised = carriers.Where(c => c.State == CarrierState.Fetching && c.Source == building && c.ItemId == stack.ItemId)
                        .Sum(c => c.Reserved);
                    int available = stack.Amount - promised;
                    if (available > 0) jobs.Add((building, stack.ItemId, available));
                }
            }
            if (jobs.Count == 0) return;

            // The player's priority first, then the biggest pile.
            foreach (var job in jobs.OrderByDescending(j => j.itemId == PriorityItemId).ThenByDescending(j => j.available).ToList())
            {
                int available = job.available;
                while (available > 0 && idle.Count > 0)
                {
                    var destination = BestDestination(job.source, job.itemId);
                    if (destination == null) break;
                    int room = SpaceAt(destination, job.itemId) - Incoming(destination, job.itemId);
                    int amount = Math.Min(Math.Min(Rules.CarrierCapacity, available), room);
                    if (amount <= 0) break;

                    var times = TravelTimes(map, job.source.Coord, out _);
                    var nearest = idle.Where(c => times.ContainsKey(c.Position)).OrderBy(c => times[c.Position]).FirstOrDefault();
                    if (nearest == null) break;

                    idle.Remove(nearest);
                    nearest.State = CarrierState.Fetching;
                    nearest.Source = job.source;
                    nearest.Destination = destination;
                    nearest.ItemId = job.itemId;
                    nearest.Reserved = amount;
                    SetCarrierRoute(nearest, job.source.Coord);
                    available -= amount;
                    Touch();
                }
                if (idle.Count == 0) return;
            }
        }

        /// <summary>A producer that uses it (closest first), otherwise the town; only places with room left.</summary>
        Building BestDestination(Building source, string itemId) =>
            Buildings
                .Where(b => b != source && Accepts(b, itemId)
                            && SpaceAt(b, itemId) - Incoming(b, itemId) > 0)
                .OrderBy(b => b.Def.IsTown)
                .ThenBy(b => b.Coord.DistanceTo(source.Coord))
                .FirstOrDefault();

        /// <summary>Goods of this kind already promised to or on their way to a building.</summary>
        int Incoming(Building destination, string itemId) =>
            carriers.Where(c => c.Destination == destination && c.ItemId == itemId).Sum(c => c.Reserved + c.Carrying);

        // ------------------------------------------------------------------ walking

        static bool Paved(HexMap map, HexCoord coord) =>
            map.TryGet(coord, out var tile) && (tile.HasPath || tile.Building != null);

        /// <summary>Real seconds to walk between two neighbouring tiles: quick from path to path, slow across open land.</summary>
        public float StepSeconds(HexMap map, HexCoord from, HexCoord to) =>
            Paved(map, from) && Paved(map, to) ? Rules.CarrierSecondsPerPathTile : Rules.CarrierSecondsPerTile;

        /// <summary>Carriers cross any open land: not water, mist or undead.</summary>
        static bool CarrierCanEnter(HexMap map, HexCoord coord) =>
            map.TryGet(coord, out var tile) && tile.Terrain != Terrain.Water && !tile.Fogged && tile.Enemy == null;

        /// <summary>Walking time from one tile to every tile a carrier can reach (Dijkstra, with a heap: the world is one big map).</summary>
        public Dictionary<HexCoord, float> TravelTimes(HexMap map, HexCoord from, out Dictionary<HexCoord, HexCoord> cameFrom)
        {
            var times = new Dictionary<HexCoord, float> { [from] = 0f };
            cameFrom = new Dictionary<HexCoord, HexCoord>();
            var done = new HashSet<HexCoord>();
            int order = 0;
            var open = new SortedSet<(float t, int order, HexCoord c)>(Comparer<(float t, int order, HexCoord c)>.Create((a, b) =>
                a.t != b.t ? a.t.CompareTo(b.t) : a.order.CompareTo(b.order)));
            open.Add((0f, order++, from));
            while (open.Count > 0)
            {
                var (best, _, current) = open.Min;
                open.Remove(open.Min);
                if (!done.Add(current)) continue;
                foreach (var next in current.Neighbors())
                {
                    if (done.Contains(next) || !CarrierCanEnter(map, next)) continue;
                    float time = best + StepSeconds(map, current, next);
                    if (times.TryGetValue(next, out var known) && known <= time) continue;
                    times[next] = time;
                    cameFrom[next] = current;
                    open.Add((time, order++, next));
                }
            }
            return times;
        }

        /// <summary>Total walking time between two tiles, or null if a carrier can't get there.</summary>
        public float? TravelTime(HexMap map, HexCoord from, HexCoord to) =>
            TravelTimes(map, from, out _).TryGetValue(to, out var t) ? t : (float?)null;

        /// <summary>Points the carrier at a tile. Mid-step, they finish the step first. False if there's no way.</summary>
        bool SetCarrierRoute(Carrier carrier, HexCoord target)
        {
            var start = carrier.StepProgress > 0f && carrier.Route.Count > 0 ? carrier.Route[0] : carrier.Position;
            TravelTimes(carrier.Map, start, out var cameFrom);
            if (start != target && !cameFrom.ContainsKey(target)) return false;
            var route = new List<HexCoord>();
            for (var c = target; c != start; c = cameFrom[c]) route.Add(c);
            if (start != carrier.Position) route.Add(start);
            route.Reverse();
            carrier.Route.Clear();
            carrier.Route.AddRange(route);
            return true;
        }
    }
}
