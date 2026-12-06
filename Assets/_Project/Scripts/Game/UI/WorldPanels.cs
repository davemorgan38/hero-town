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
        /// An area on the world map: what you know about it, and what you can do there
        /// (go there, send a scout, fight the next group once it's spotted).
        /// </summary>
        public static void OpenArea(ModalHost modal, GameSession session, Area area,
            Action<Area> enter, Action<Area> scout, Action<EnemyGroup> fight) // enter or scout may be null to leave them out
        {
            var body = new ScrollView();
            body.style.maxHeight = 640;
            int version = -1;

            void Rebuild()
            {
                version = session.Version;
                body.Clear();
                var world = session.World;
                bool home = area == world.Home;
                bool frontier = world.IsFrontier(area);

                string status = home ? "Your town's area" : area.Claimed ? "Yours" : frontier ? "At the edge of your land" : "Unknown, beyond your reach";
                body.Add(Text($"{status}. {(area.Ring == 0 ? "The centre of the world." : $"{area.Ring} ring(s) from town.")}", "body-text"));
                if (!home && !session.CanView(area))
                {
                    body.Add(Text("Claim an area next to it before you can scout or fight here.", "subtle"));
                    return;
                }

                // How much scouts know, and who's on the way.
                var trips = session.ScoutTrips.Where(t => t.Area == area).ToList();
                if (!home && !area.Claimed)
                {
                    body.Add(Text($"Scouting: {StageName(area.Scouting)}", "unit__name"));
                    body.Add(Text(StageHint(area.Scouting), "subtle"));
                    foreach (var trip in trips)
                        body.Add(Text($"A scout is on the way: back in about {Math.Max(0f, trip.HoursLeft):0.#} game hours.", "ok"));
                }

                body.Add(Text(area.SizeKnown || home ? $"A {area.SizeName} {Biomes.Name(area.Biome).ToLowerInvariant()} area." : $"{Biomes.Name(area.Biome)} land of unknown size.", "body-text"));

                // Resources: everything once it's yours, otherwise only what scouts have found.
                var nodes = session.Nodes.Where(n => n.Map == area.Map && (area.Claimed || home || n.Map.Get(n.Coord).Scouted)).ToList();
                var resources = nodes.GroupBy(n => n.Def.Name).Select(g => $"{g.Count()} {g.Key}").ToList();
                int fertile = area.Map.Tiles.Count(t => t.Terrain == Terrain.Fertile);
                if (area.Claimed || home)
                    resources.Add(fertile > 0 ? $"{fertile} fertile tiles" : "no fertile land");
                body.Add(Text("Resources", "unit__name"));
                body.Add(Text(resources.Count == 0 ? (area.Scouting >= ScoutStage.Surveyed || area.Claimed ? "Nothing to gather." : "Unknown until scouts survey it.") : string.Join(", ", resources), "body-text"));

                // Undead: only what scouts have spotted can be fought.
                var groups = session.KnownGroupsIn(area).ToList();
                body.Add(Text("Undead", "unit__name"));
                if (groups.Count == 0 && session.HidesBoss(area))
                {
                    body.Add(Text("Something big still stirs here. Scout until the area is fully mapped to find it.", "subtle"));
                }
                else if (groups.Count == 0)
                {
                    body.Add(Text(area.Scouting >= ScoutStage.Glimpsed || area.Claimed || home ? "None. The area is clear." : "Unknown. Send a scout to find out.", groups.Count == 0 && (area.Claimed || home) ? "ok" : "subtle"));
                }
                else
                {
                    var next = session.NextGroup(area);
                    foreach (var group in groups.Where(g => g.Spotted))
                    {
                        string members = group.Revealed
                            ? string.Join(", ", group.Members.GroupBy(m => $"{m.DisplayName} (Lv {m.Level})").Select(g => $"{g.Count()}x {g.Key}"))
                            : $"{group.Members.Count} undead. Survey the area to learn what they are.";
                        string growth = !group.IsBoss && frontier && group.Grown < session.Content.Rules.EnemyGrowthMax
                            ? $" Gains another member in about {session.Content.Rules.EnemyGrowthHours - group.GrowthProgress:0} game hours."
                            : string.Empty;
                        var info = El(null, Text(group == next ? $"{group.Name} (next)" : group.Name, "body-text"),
                            Text(members + growth, "subtle"));
                        info.style.flexShrink = 1;
                        var row = El("list-item", info);
                        if (group == next)
                        {
                            var fightButton = Btn("Fight", () => fight(group));
                            fightButton.SetEnabled(session.ReadyHeroes.Any() && session.CanFight(group) && session.FightProblem(group, 1) == null);
                            fightButton.tooltip = session.FightProblem(group, 1);
                            row.Add(fightButton);
                        }
                        body.Add(row);
                    }
                    int unseen = groups.Count(g => !g.Spotted);
                    if (unseen > 0)
                        body.Add(Text(area.Scouting == ScoutStage.Unknown ? "Unknown. Send a scout to find the undead before you can fight them."
                            : next != null && !next.Spotted ? $"About {groups.Count} group(s) here. Scout again to spot the next one."
                            : $"About {unseen} more group(s) the scouts haven't spotted yet.", "subtle"));
                }

                // A gated biome: say what it takes to go in, and whether you have it.
                string entry = session.EntryItem(area);
                if (entry != null)
                {
                    string name = session.Content.ItemName(entry).ToLowerInvariant();
                    string gate = session.GateProblem(area, 1, "A scout");
                    body.Add(Text(gate ?? $"Every scout and every hero going in uses up a {name}. You have {session.EntryItemsHeld(entry)}.",
                        gate != null ? "warning" : "subtle"));
                }

                var actions = El("row");
                if (enter != null)
                {
                    if (area.Claimed || home) actions.Add(Btn("Go there", () => enter(area)));
                    else actions.Add(Btn("Look closer", () => enter(area), "btn btn--secondary"));
                }
                if (scout != null && !home && !area.Claimed && frontier)
                {
                    var problem = session.ScoutProblem(area);
                    var scoutButton = Btn($"Send a scout ({session.ScoutHours(area):0} game hours, {session.Content.Rules.ScoutProvisions} food)", () => scout(area));
                    scoutButton.SetEnabled(problem == null);
                    actions.Add(scoutButton);
                    if (problem != null) body.Add(Text(problem, "missing"));
                }
                if (!session.ReadyHeroes.Any() && groups.Any(g => g.Spotted))
                    body.Add(Text("Fighting needs heroes who are ready (their needs met).", "subtle"));
                body.Add(actions);
            }

            Rebuild();
            modal.Open(ModalHost.Frame(area.Name, modal.Close, body), _ =>
            {
                if (session.Version != version) Rebuild();
            });
        }

        public static string StageName(ScoutStage stage)
        {
            switch (stage)
            {
                case ScoutStage.Glimpsed: return "glimpsed";
                case ScoutStage.Surveyed: return "surveyed";
                case ScoutStage.Mapped: return "mapped";
                default: return "unknown";
            }
        }

        static string StageHint(ScoutStage stage)
        {
            switch (stage)
            {
                case ScoutStage.Unknown: return "Nobody's been. A scout's first trip finds its size, roughly how many undead, and the next group to fight.";
                case ScoutStage.Glimpsed: return "Another trip surveys it: every group of undead and every resource.";
                case ScoutStage.Surveyed: return "One more trip maps it completely.";
                default: return "Your scouts know every corner of it.";
            }
        }
    }
}
