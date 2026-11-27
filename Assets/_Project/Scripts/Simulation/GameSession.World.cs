using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// The world map: areas around the town, scouting parties, and undead groups that grow
    /// the longer they're left alone at the edge of your land.
    /// </summary>
    public sealed partial class GameSession
    {
        /// <summary>The world around the town (null in sessions built without one, e.g. some tests).</summary>
        public WorldMap World { get; private set; }

        /// <summary>Builds the world map around this session's town area from a seed.</summary>
        public void GenerateWorld(int seed)
        {
            World = WorldGenerator.Generate(this, seed, Rules.WorldRadius);
            Touch();
        }

        public Area AreaOf(HexMap map) => World?.AreaOf(map);

        /// <summary>Claims an area outright (lifts the mist). Normally done by beating its last group; also handy for testing.</summary>
        public void ClaimArea(Area area) => ClearArea(area.Map);

        /// <summary>The home area is always open; others must be claimed to enter, or on the frontier to look at.</summary>
        public bool CanView(Area area) => area != null && (area == World?.Home || World?.IsVisible(area) == true);

        public bool CanScout(Area area) => World != null && World.IsFrontier(area);

        /// <summary>The next group to fight in an area: the one players can always see, even without scouting.</summary>
        public EnemyGroup NextGroup(Area area) =>
            EnemyGroups.Where(g => g.Map == area.Map).OrderBy(g => g.IsBoss).ThenBy(g => g.Id).FirstOrDefault();

        public IEnumerable<EnemyGroup> GroupsIn(Area area) => EnemyGroups.Where(g => g.Map == area.Map);

        public float ScoutHours(Area area) => Rules.ScoutHoursPerRing * Math.Max(1, area.Ring);

        /// <summary>
        /// Sends ready heroes off to scout an area. They're away (and can't fight) until they return,
        /// and each one uncovers a few hidden things: resources and what the undead groups are made of.
        /// </summary>
        public bool SendScouts(Area area, IEnumerable<Hero> heroes)
        {
            if (!CanScout(area)) return false;
            var party = heroes.Where(h => h.State == HeroState.Ready).ToList();
            if (party.Count == 0) return false;
            foreach (var hero in party)
            {
                hero.State = HeroState.Scouting;
                hero.ScoutingArea = area;
                hero.ScoutHoursLeft = ScoutHours(area);
                hero.Path.Clear();
            }
            Raise(GameEventType.ScoutsSent, area, $"{string.Join(", ", party.Select(h => h.Name))} set off to scout {area.Name}");
            return true;
        }

        void UpdateWorld(float gameHours)
        {
            if (World == null || gameHours <= 0f) return;

            foreach (var hero in Heroes.Where(h => h.State == HeroState.Scouting).ToList())
            {
                hero.ScoutHoursLeft -= gameHours;
                if (hero.ScoutHoursLeft > 0f) continue;
                var area = hero.ScoutingArea;
                hero.ScoutingArea = null;
                hero.State = HeroState.Ready; // back in town, still up for a fight
                PlaceInTown(hero);
                var found = Reveal(area, Rules.RevealsPerScout);
                area.ScoutTrips++;
                Raise(GameEventType.ScoutsReturned, area,
                    $"{hero.Name} is back from {area.Name} ({area.SizeName} {area.Biome}). " +
                    (found.Count > 0 ? "Found: " + string.Join(", ", found) : "Nothing new to report."));
            }

            // Undead at the edge of your land gather strength the longer they're left alone.
            foreach (var group in EnemyGroups.ToList())
            {
                var area = World.AreaOf(group.Map);
                if (area == null || area == World.Home || !World.IsFrontier(area) || group.IsBoss) continue;
                if (group.Grown >= Rules.EnemyGrowthMax || group.Members.Count == 0) continue;
                group.GrowthProgress += gameHours;
                if (group.GrowthProgress < Rules.EnemyGrowthHours) continue;
                group.GrowthProgress = 0f;
                group.Grown++;
                var template = group.Members.FirstOrDefault(m => !m.IsRisenHero) ?? group.Members[0];
                group.Members.Add(new EnemySpec(template.Def, level: template.Level));
                Raise(GameEventType.EnemyGrew, group, $"The {group.Name} in {area.Name} has grown to {group.Members.Count}.");
            }
        }

        /// <summary>Back from an adventure: stand somewhere near the middle of town again.</summary>
        void PlaceInTown(Hero hero)
        {
            var spot = HexCoord.Range(TownGatheringSpot, 1)
                .Where(c => TownMap.TryGet(c, out var t) && t.IsWalkable)
                .OrderBy(_ => rng.Next()).FirstOrDefault();
            hero.Position = TownMap.Contains(spot) ? spot : TownEntrance;
            hero.Path.Clear();
            hero.StepProgress = 0f;
            Touch();
        }

        /// <summary>Uncovers up to <paramref name="count"/> hidden things in an area; returns what was found.</summary>
        List<string> Reveal(Area area, int count)
        {
            var hidden = area.Map.Tiles
                .Where(t => !t.Scouted && (t.Node != null || (t.Enemy != null && !t.Enemy.Revealed)))
                .OrderBy(_ => rng.Next()).Take(count).ToList();
            var found = new List<string>();
            foreach (var tile in hidden)
            {
                tile.Scouted = true;
                if (tile.Enemy != null)
                {
                    tile.Enemy.Revealed = true;
                    found.Add($"{tile.Enemy.Name} ({tile.Enemy.Members.Count})");
                }
                else if (tile.Node != null)
                {
                    found.Add(tile.Node.Def.Name);
                }
            }
            Touch();
            return found;
        }
    }
}
