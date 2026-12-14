using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>A scout out on a trip to an area, and how long until they're back.</summary>
    public sealed class ScoutTrip
    {
        public Area Area { get; }
        public float HoursLeft { get; internal set; }
        public float TotalHours { get; }
        public float Progress => TotalHours <= 0f ? 1f : 1f - HoursLeft / TotalHours;

        internal ScoutTrip(Area area, float hours)
        {
            Area = area;
            HoursLeft = TotalHours = hours;
        }
    }

    /// <summary>
    /// Scouting. Workers at the Ranger's Lodge are scouts; each trip takes a scout and some food out to an area
    /// at the edge of your land, and their report moves the area up a stage: Glimpsed (its size, and the next group
    /// to fight is spotted), Surveyed (every group and every resource) and Mapped. Heroes can only fight groups
    /// that scouts have spotted. Areas you hold, and the ones seen from the town walls, are already mapped.
    /// </summary>
    public sealed partial class GameSession
    {
        readonly List<ScoutTrip> scoutTrips = new List<ScoutTrip>();

        public IReadOnlyList<ScoutTrip> ScoutTrips => scoutTrips;

        /// <summary>Workers at the Ranger's Lodge(s).</summary>
        public int Scouts => Buildings.Where(b => b.Def.Id == Ids.RangersLodge).Sum(b => b.Workers);
        public int ScoutsHome => Math.Max(0, Scouts - scoutTrips.Count);

        /// <summary>Game hours for a trip there and back: longer the further the area is from town.</summary>
        public float ScoutHours(Area area) => Rules.ScoutHoursPerRing * Math.Max(1, area.Ring);

        /// <summary>The stage the area will reach once every scout on the way there is back.</summary>
        ScoutStage StageAfterTrips(Area area) =>
            (ScoutStage)Math.Min((int)ScoutStage.Mapped, (int)area.Scouting + scoutTrips.Count(t => t.Area == area));

        /// <summary>Why a scout can't be sent there right now, or null if one can.</summary>
        public string ScoutProblem(Area area)
        {
            if (World == null || area == null) return "There's nowhere to scout.";
            if (area.Claimed || area == World.Home) return $"{area.Name} is yours: you know it already.";
            if (!World.IsFrontier(area)) return "Claim an area next to it before scouting here.";
            if (StageAfterTrips(area) >= ScoutStage.Mapped)
                return area.Scouting >= ScoutStage.Mapped ? "Your scouts have mapped every corner of it." : "Your scouts already on the way will finish mapping it.";
            if (!Buildings.Any(b => b.Def.Id == Ids.RangersLodge)) return "Build a Ranger's Lodge in town: its workers are your scouts.";
            if (Scouts == 0) return "The Ranger's Lodge needs a worker: workers there are your scouts.";
            if (ScoutsHome == 0) return "Every scout is out on a trip.";
            if (FoodInTownStock() < Rules.ScoutProvisions) return $"A scout needs {Rules.ScoutProvisions} food from the town for the trip.";
            return GateProblem(area, 1, "Your scout");
        }

        public bool CanSendScout(Area area) => ScoutProblem(area) == null;

        /// <summary>Sends one scout from the Ranger's Lodge, with food from the town, out to an area.</summary>
        public bool SendScout(Area area)
        {
            if (!CanSendScout(area)) return false;
            EatFood(Rules.ScoutProvisions);
            PayEntry(area, 1);
            scoutTrips.Add(new ScoutTrip(area, ScoutHours(area)));
            Raise(GameEventType.ScoutsSent, area, $"A scout sets off for {area.Name}. Back in about {ScoutHours(area):0} game hours.");
            Touch();
            return true;
        }

        void UpdateScoutTrips(float gameHours)
        {
            for (int i = scoutTrips.Count - 1; i >= 0; i--)
            {
                var trip = scoutTrips[i];
                trip.HoursLeft -= gameHours;
                if (trip.HoursLeft > 0f) continue;
                scoutTrips.RemoveAt(i);
                ScoutReturned(trip.Area);
            }
        }

        void ScoutReturned(Area area)
        {
            area.ScoutTrips++;
            Reached(area);
            var before = area.Scouting;
            if (!area.Claimed && area.Scouting < ScoutStage.Mapped) SetScouting(area, area.Scouting + 1);
            Raise(GameEventType.ScoutsReturned, area, $"A scout is back from {area.Name}. {Report(area, before)}");
        }

        /// <summary>What a scout tells you about an area they've just reached a new stage in.</summary>
        string Report(Area area, ScoutStage before)
        {
            var groups = KnownGroupsIn(area).ToList();
            switch (area.Scouting)
            {
                case ScoutStage.Glimpsed when before < ScoutStage.Glimpsed:
                    var next = NextGroup(area);
                    return $"It's a {area.SizeName} {Biomes.Name(area.Biome).ToLowerInvariant()} area with " +
                           (groups.Count == 0 ? "no undead." : groups.Count == 1 ? "one group of undead" : $"about {groups.Count} groups of undead") +
                           (next != null ? $". They spotted the {next.Name}: you can fight it now." : string.Empty);
                case ScoutStage.Surveyed when before < ScoutStage.Surveyed:
                    var nodes = Nodes.Where(n => area.Contains(n.Coord)).GroupBy(n => n.Def.Name).Select(g => $"{g.Count()} {g.Key}").ToList();
                    return $"Every group of undead is spotted ({groups.Count})" +
                           (nodes.Count > 0 ? $", and they found {string.Join(", ", nodes)}." : ", and there's nothing much to gather.");
                case ScoutStage.Mapped when before < ScoutStage.Mapped:
                    var boss = GroupsIn(area).FirstOrDefault(g => g.IsBoss);
                    return boss == null ? "They've mapped every corner of it."
                        : $"They've mapped every corner of it, and found something terrible: {boss.Name}. Beat it and the way on will open.";
                default:
                    return "Nothing new to report.";
            }
        }

        /// <summary>Sets how much is known about an area (never less than it was), and shows what that stage reveals.</summary>
        public void SetScouting(Area area, ScoutStage stage)
        {
            if (stage > area.Scouting) area.Scouting = stage;
            ApplyScouting(area);
            Touch();
        }

        /// <summary>Spots and reveals what the area's scouting stage shows: the next group once glimpsed, everything once surveyed.</summary>
        void ApplyScouting(Area area)
        {
            // A boss keeps out of sight until the area is fully mapped.
            bool Seen(EnemyGroup g) => !g.IsBoss || area.Scouting >= ScoutStage.Mapped;
            if (area.Scouting >= ScoutStage.Glimpsed && NextGroup(area) is EnemyGroup next && Seen(next)) next.Spotted = true;
            if (area.Scouting < ScoutStage.Surveyed) return;
            foreach (var group in GroupsIn(area).Where(Seen))
            {
                group.Spotted = true;
                group.Revealed = true;
            }
            foreach (var tile in area.Tiles.Where(t => t.Node != null)) tile.Scouted = true;
        }

        /// <summary>
        /// The groups the player knows about in an area: everything but a boss that scouts haven't found yet
        /// (bosses only show up once an area is fully mapped).
        /// </summary>
        public IEnumerable<EnemyGroup> KnownGroupsIn(Area area) => GroupsIn(area).Where(g => !g.IsBoss || g.Spotted);

        /// <summary>Something big is still hidden here: a boss the scouts haven't found.</summary>
        public bool HidesBoss(Area area) => GroupsIn(area).Any(g => g.IsBoss && !g.Spotted);

        /// <summary>Can heroes fight this group? Only once scouts have spotted it.</summary>
        public bool CanFight(EnemyGroup group) => group != null && group.Spotted && EnemyGroups.Contains(group);
    }
}
