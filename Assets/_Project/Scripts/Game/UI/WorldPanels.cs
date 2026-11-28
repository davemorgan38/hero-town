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
        /// (go there, send scouts, fight the next group).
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

                body.Add(Text(area.SizeKnown || home ? $"A {area.SizeName} {area.Biome.ToString().ToLowerInvariant()} area." : $"{area.Biome} land of unknown size. Scout it to learn more.", "body-text"));

                // Resources: everything once it's yours, otherwise only what scouts have found.
                var nodes = session.Nodes.Where(n => n.Map == area.Map && (area.Claimed || home || n.Map.Get(n.Coord).Scouted)).ToList();
                var resources = nodes.GroupBy(n => n.Def.Name).Select(g => $"{g.Count()} {g.Key}").ToList();
                int fertile = area.Map.Tiles.Count(t => t.Terrain == Terrain.Fertile);
                if (area.Claimed || home)
                    resources.Add(fertile > 0 ? $"{fertile} fertile tiles" : "no fertile land");
                body.Add(Text("Resources", "unit__name"));
                body.Add(Text(resources.Count == 0 ? "None found yet." : string.Join(", ", resources), "body-text"));

                // Undead: the next group is always visible; scouting reveals what's in them, and how many more there are.
                var groups = session.GroupsIn(area).ToList();
                body.Add(Text("Undead", "unit__name"));
                if (groups.Count == 0)
                {
                    body.Add(Text("None. The area is clear.", "ok"));
                }
                else
                {
                    var next = session.NextGroup(area);
                    foreach (var group in groups.Where(g => g == next || g.Revealed))
                    {
                        string members = group.Revealed
                            ? string.Join(", ", group.Members.GroupBy(m => $"{m.DisplayName} (Lv {m.Level})").Select(g => $"{g.Count()}x {g.Key}"))
                            : $"{group.Members.Count} undead. Scout to learn what they are.";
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
                            fightButton.SetEnabled(session.ReadyHeroes.Any());
                            row.Add(fightButton);
                        }
                        body.Add(row);
                    }
                    int unseen = groups.Count(g => g != next && !g.Revealed);
                    if (area.ScoutTrips > 0)
                        body.Add(Text(unseen > 0 ? $"Scouts saw signs of {unseen} more group(s)." : "Scouts have seen every group here.", "subtle"));
                    else if (groups.Count > 1 || !next.Revealed)
                        body.Add(Text("There may be more. Scouting will tell.", "subtle"));
                }

                var actions = El("row");
                if (enter != null)
                {
                    if (area.Claimed || home) actions.Add(Btn("Go there", () => enter(area)));
                    else actions.Add(Btn("Look closer", () => enter(area), "btn btn--secondary"));
                }
                if (scout != null && session.CanScout(area))
                {
                    var scoutButton = Btn($"Send scouts ({session.ScoutHours(area):0} game hours)", () => scout(area));
                    scoutButton.SetEnabled(session.ReadyHeroes.Any());
                    actions.Add(scoutButton);
                }
                if (!session.ReadyHeroes.Any() && groups.Count > 0)
                    body.Add(Text("Fighting needs heroes who are ready (their needs met).", "subtle"));
                body.Add(actions);
            }

            Rebuild();
            modal.Open(ModalHost.Frame(area.Name, modal.Close, body), _ =>
            {
                if (session.Version != version) Rebuild();
            });
        }

        /// <summary>Pick ready heroes to send scouting. They're away (and can't fight) until they return.</summary>
        public static void OpenScoutSelect(ModalHost modal, GameSession session, Area area, Action<Hero[]> send)
        {
            var chosen = session.ReadyHeroes.ToDictionary(h => h, _ => false);
            var list = El();
            foreach (var hero in chosen.Keys.ToList())
            {
                var toggle = new Toggle($"{hero.Name}  (Lv {hero.Level} {hero.Def.HeroClass})");
                toggle.RegisterValueChangedCallback(e => chosen[hero] = e.newValue);
                list.Add(toggle);
            }
            if (chosen.Count > 0)
            {
                chosen[chosen.Keys.First()] = true;
                ((Toggle)list[0]).value = true;
            }

            var sendButton = Btn("Send scouts", () =>
            {
                var party = chosen.Where(kv => kv.Value).Select(kv => kv.Key).ToArray();
                if (party.Length > 0) send(party);
            });

            modal.Open(ModalHost.Frame($"Scout {area.Name}", modal.Close,
                Text($"Scouts are away for about {session.ScoutHours(area):0} game hours and can't fight until they're back. " +
                     $"Each one uncovers up to {session.Content.Rules.RevealsPerScout} hidden things: resources, and what the undead groups are made of.", "subtle"),
                list, sendButton));
        }
    }
}
