using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// The world map: areas around the town, and undead groups that grow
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
            // Nothing out there is spotted until scouts go (groups were made before the world existed to say so)...
            foreach (var area in World.Areas.Where(a => a != World.Home))
                foreach (var group in GroupsIn(area)) group.Spotted = false;
            // ...except the town's own area and The Shanty Fields, which can be seen from the town walls.
            SetScouting(World.Home, ScoutStage.Mapped);
            if (World.StoryArea != null) SetScouting(World.StoryArea, ScoutStage.Mapped);
            Touch();
        }

        public Area AreaOf(HexMap map) => World?.AreaOf(map);

        /// <summary>Claims an area outright (lifts the mist). Normally done by beating its last group; also handy for testing.</summary>
        public void ClaimArea(Area area) => ClearArea(area.Map);

        /// <summary>The home area is always open; others must be claimed to enter, or on the frontier to look at.</summary>
        public bool CanView(Area area) => area != null && (area == World?.Home || World?.IsVisible(area) == true);

        /// <summary>The next group to fight in an area (it can only be fought once scouts have spotted it).</summary>
        public EnemyGroup NextGroup(Area area) =>
            EnemyGroups.Where(g => g.Map == area.Map).OrderBy(g => g.IsBoss).ThenBy(g => g.Id).FirstOrDefault();

        public IEnumerable<EnemyGroup> GroupsIn(Area area) => EnemyGroups.Where(g => g.Map == area.Map);

        void UpdateWorld(float gameHours)
        {
            if (World == null || gameHours <= 0f) return;
            UpdateScoutTrips(gameHours);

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

    }
}
