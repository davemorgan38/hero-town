using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace HeroTown.Simulation
{
    /// <summary>
    /// Saving and loading: Capture() copies everything into a SaveData, Restore() builds a session back from one.
    /// Nothing is generated on load, so a save comes back exactly as it was. A few things that are only "in motion"
    /// are settled instead of saved: carriers start fresh, a hero walking to a shop goes back to waiting for it,
    /// and saving is refused during a battle (see SaveProblem).
    /// </summary>
    public sealed partial class GameSession
    {
        const string TownMapKey = "town", HomeMapKey = "home";

        /// <summary>Why the game can't be saved right now (null if it can).</summary>
        public string SaveProblem => InBattle ? "You can't save during a battle." : null;

        // ------------------------------------------------------------------ capture

        public SaveData Capture(string name = null)
        {
            var data = new SaveData
            {
                Name = name ?? string.Empty,
                SavedAt = DateTime.Now.ToString("s", CultureInfo.InvariantCulture),
                Seed = World?.Seed ?? 0,
                AreaCleared = AreaCleared,
                Minutes = Clock.TotalMinutes,
                GameMinutesPerRealSecond = Clock.GameMinutesPerRealSecond,
                Gold = Gold,
                NextId = nextId,
                Workers = Workers,
                UnpaidStrikes = UnpaidStrikes,
                NextPaydayMinutes = nextPaydayMinutes,
                WorkerArrivalHours = workerArrivalHours,
                HeroArrivalHours = arrivalHours,
                NextGeneratedHero = nextGeneratedHero,
                HeroArrivalsEnabled = HeroArrivalsEnabled,
                EarlyArrivals = EarlyArrivals,
                WorkersUnlocked = WorkersUnlocked,
                CampVisited = CampVisited,
                TownScore = TownScore,
                TownLevel = TownLevel,
                PriorityItemId = PriorityItemId ?? string.Empty,
                PriorityUntilMinutes = PriorityUntilMinutes,
                PlayerItems = Items(PlayerInventory),
                TownItems = Items(TownStock),
                BuildingCards = BuildingCards.Select(d => d.Id).ToList(),
                ObtainedItems = obtainedItems.OrderBy(i => i, StringComparer.Ordinal).ToList(),
                BeatenBosses = beatenBosses.OrderBy(i => i, StringComparer.Ordinal).ToList(),
                UnlockedSpecies = unlockedSpecies.OrderBy(i => i, StringComparer.Ordinal).ToList(),
                Reviews = Reviews.Select(r => new ReviewSave { HeroName = r.HeroName, Stars = r.Stars, Text = r.Text, HeroLevel = r.HeroLevel }).ToList(),
                TownPoints = TownPoints,
                OwnedCards = Content.TownCards.All.Where(c => Owned(c.Id) > 0).Select(c => new ItemSave { Id = c.Id, Amount = Owned(c.Id) }).ToList(),
                Decks = SavedDecks.Select(d => new DeckSave { Name = d.Name, Cards = d.CardIds.ToList() }).ToList(),
                ActiveDeck = ActiveDeckName ?? string.Empty,
                WorldSeed = World?.Seed ?? 0,
                WorldRadius = World?.Radius ?? 0,
                Spotlight = World?.Spotlight == null ? string.Empty : CoordKey(World.Spotlight.WorldCoord),
            };

            data.Maps.Add(SaveMap(TownMapKey, TownMap));
            data.Maps.Add(SaveMap(HomeMapKey, AreaMap));
            if (World != null)
            {
                foreach (var area in World.Areas.OrderBy(a => a.WorldCoord.Q).ThenBy(a => a.WorldCoord.R))
                {
                    string key = MapKey(area.Map);
                    if (area.Map != AreaMap) data.Maps.Add(SaveMap(key, area.Map));
                    data.Areas.Add(new AreaSave
                    {
                        Q = area.WorldCoord.Q, R = area.WorldCoord.R, Name = area.Name, Biome = (int)area.Biome, Map = key,
                        Template = area.Template ?? string.Empty, Story = area.IsStoryArea, Claimed = area.Claimed,
                        Scouting = (int)area.Scouting, ScoutTrips = area.ScoutTrips,
                    });
                }
            }

            foreach (var node in Nodes)
                data.Nodes.Add(new NodeSave { Id = node.Id, Def = node.Def.Id, Map = MapKey(node.Map), Q = node.Coord.Q, R = node.Coord.R });

            foreach (var b in Buildings)
                data.Buildings.Add(new BuildingSave
                {
                    Id = b.Id, Def = b.Def.Id, Map = MapKey(b.Map), Q = b.Coord.Q, R = b.Coord.R, Rotation = b.Rotation, Level = b.Level,
                    Workers = b.Workers, Output = Items(b.Output), Input = Items(b.Input),
                    ActiveRecipe = b.ActiveRecipe?.Id ?? string.Empty, CraftProgress = b.CraftProgress, OutputBlocked = b.OutputBlocked,
                    AutoProgress = b.AutoProgress, AutoCycleStarted = b.AutoCycleStarted,
                });

            foreach (var g in EnemyGroups)
                data.Groups.Add(new GroupSave
                {
                    Id = g.Id, Name = g.Name, Map = MapKey(g.Map), Q = g.Coord.Q, R = g.Coord.R,
                    Revealed = g.Revealed, Spotted = g.Spotted, Grown = g.Grown, GrowthProgress = g.GrowthProgress, Reward = g.Reward ?? string.Empty,
                    Members = g.Members.Select(m => new EnemySave { Def = m.Def.Id, Name = m.DisplayName, Risen = m.IsRisenHero, Level = m.Level }).ToList(),
                });

            foreach (var hero in Heroes) data.Heroes.Add(SaveHero(hero, "town"));
            foreach (var hero in DepartedHeroes) data.Heroes.Add(SaveHero(hero, "departed"));
            foreach (var hero in FallenHeroes) data.Heroes.Add(SaveHero(hero, "fallen"));

            foreach (var trip in scoutTrips)
                data.ScoutTrips.Add(new TripSave { Q = trip.Area.WorldCoord.Q, R = trip.Area.WorldCoord.R, HoursLeft = trip.HoursLeft, TotalHours = trip.TotalHours });

            return data;
        }

        static List<ItemSave> Items(Inventory inventory) =>
            inventory.Items.Select(s => new ItemSave { Id = s.ItemId, Amount = s.Amount }).ToList();

        static string CoordKey(HexCoord c) => c.Q.ToString(CultureInfo.InvariantCulture) + "," + c.R.ToString(CultureInfo.InvariantCulture);

        static bool TryParseCoord(string key, out HexCoord coord)
        {
            coord = default;
            var parts = (key ?? string.Empty).Split(',');
            if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int q)
                || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int r)) return false;
            coord = new HexCoord(q, r);
            return true;
        }

        string MapKey(HexMap map)
        {
            if (map == TownMap) return TownMapKey;
            if (map == AreaMap) return HomeMapKey;
            var area = World?.AreaOf(map);
            return area != null ? CoordKey(area.WorldCoord) : throw new InvalidOperationException($"Map {map.Name} belongs to no area.");
        }

        static MapSave SaveMap(string key, HexMap map)
        {
            var tiles = new StringBuilder();
            foreach (var c in HexCoord.Range(HexCoord.Zero, map.Radius))
            {
                var tile = map.Get(c);
                int flags = (tile.Fogged ? 1 : 0) | (tile.HasPath ? 2 : 0) | (tile.Scouted ? 4 : 0);
                tiles.Append((char)('0' + (int)tile.Terrain)).Append((char)('0' + flags));
            }
            return new MapSave { Key = key, Name = map.Name, Kind = (int)map.Kind, Radius = map.Radius, Tiles = tiles.ToString() };
        }

        static HeroSave SaveHero(Hero hero, string where)
        {
            var d = hero.Def;
            return new HeroSave
            {
                Where = where, Id = hero.Id, Gold = hero.Gold, Patience = hero.Patience, State = (int)hero.State, Phase = (int)hero.Phase,
                Q = hero.Position.Q, R = hero.Position.R, Hp = hero.Hp, Loot = Items(hero.Loot), Ratings = hero.VisitRatings.ToList(),
                WonFight = hero.WonFight, ArmourTier = hero.ArmourTier, WeaponTier = hero.WeaponTier,
                GearWants = hero.GearWants.Select(w => new GearWantSave { Slot = (int)w.Slot, Met = w.Met, Noted = w.Noted }).ToList(),
                Consumable = hero.Consumable ?? string.Empty, DepartedAt = hero.DepartedAtMinutes, Visits = hero.Visits,
                Needs = hero.Needs.Select(n => new NeedSave { Type = (int)n.Type, Met = n.Met, ItemId = n.ItemId ?? string.Empty, Disappointed = n.Disappointed }).ToList(),
                Def = new HeroDefSave
                {
                    Id = d.Id ?? string.Empty, Name = d.Name, Species = d.Species, HeroClass = d.HeroClass, Level = d.Level, MaxHp = d.MaxHp,
                    Attack = d.Attack, AttackInterval = d.AttackInterval, AttackType = (int)d.AttackType, Speed = d.Speed, Ranged = d.Ranged,
                    PreferredRow = (int)d.PreferredRow, Needs = d.Needs.Select(n => (int)n).ToList(), ArmourTier = d.ArmourTier,
                    WeaponTier = d.WeaponTier, GearWants = d.GearWants.Select(s => (int)s).ToList(), Gold = d.Gold,
                    PatienceDrainPerHour = d.PatienceDrainPerHour, WalkSpeed = d.WalkSpeed, CardIds = d.CardIds.ToList(),
                    VictoryQuote = d.VictoryQuote ?? string.Empty, LootChance = d.LootChance,
                },
            };
        }

        // ------------------------------------------------------------------ restore

        /// <summary>Why a save can't be loaded (null if it can): saves from an older version of the game are thrown away.</summary>
        public static string LoadProblem(SaveData data) =>
            data == null ? "The save file couldn't be read."
            : data.Version < SaveData.OldestLoadableVersion || data.Version > SaveData.CurrentVersion ? $"This save is from another version of the game (format {data.Version}, now {SaveData.CurrentVersion}) and can't be loaded."
            : null;

        /// <summary>
        /// Builds a session back from a save. Anything that refers to content that no longer exists (a removed item or
        /// building) is skipped and listed in <paramref name="warnings"/>.
        /// </summary>
        public static GameSession Restore(ContentDb content, SaveData data, List<string> warnings = null)
        {
            var problem = LoadProblem(data);
            if (problem != null) throw new InvalidOperationException(problem);
            warnings = warnings ?? new List<string>();

            var townSave = data.Maps.FirstOrDefault(m => m.Key == TownMapKey);
            var homeSave = data.Maps.FirstOrDefault(m => m.Key == HomeMapKey);
            if (townSave == null || homeSave == null) throw new InvalidOperationException("The save has no town.");

            // A fresh random stream: the old one can't be saved, and nothing needs it to carry on exactly.
            var session = new GameSession(content, unchecked(data.Seed * 31 + (int)data.Minutes), homeSave.Radius, townSave.Radius);
            session.Load(data, warnings);
            return session;
        }

        void Load(SaveData data, List<string> warnings)
        {
            var maps = new Dictionary<string, HexMap> { [TownMapKey] = TownMap, [HomeMapKey] = AreaMap };
            foreach (var save in data.Maps)
            {
                if (!maps.TryGetValue(save.Key, out var map))
                    maps[save.Key] = map = new HexMap(save.Name, (MapKind)save.Kind, save.Radius);
                LoadTiles(map, save.Tiles);
            }

            HexMap MapFor(string key)
            {
                if (maps.TryGetValue(key ?? string.Empty, out var map)) return map;
                warnings.Add($"Nothing was on a missing map ({key}).");
                return null;
            }

            bool Has<T>(Registry<T> registry, string id, string what) where T : class, IDef
            {
                if (registry.TryGet(id, out _)) return true;
                warnings.Add($"Skipped a {what} that's no longer in the game ({id}).");
                return false;
            }

            // The world.
            if (data.WorldRadius > 0)
            {
                World = new WorldMap(data.WorldSeed, data.WorldRadius);
                foreach (var a in data.Areas)
                {
                    var map = MapFor(a.Map);
                    if (map == null) continue;
                    World.Add(new Area(new HexCoord(a.Q, a.R), a.Name, (Biome)a.Biome, map)
                    {
                        Template = string.IsNullOrEmpty(a.Template) ? null : a.Template,
                        IsStoryArea = a.Story, Claimed = a.Claimed, Scouting = (ScoutStage)a.Scouting, ScoutTrips = a.ScoutTrips,
                    });
                }
                if (TryParseCoord(data.Spotlight, out var spot)) World.Spotlight = World.At(spot);
            }

            // The clock and the economy.
            Clock.SetTime(data.Minutes);
            Clock.GameMinutesPerRealSecond = data.GameMinutesPerRealSecond;
            AreaCleared = data.AreaCleared;
            Gold = data.Gold;
            Workers = data.Workers;
            UnpaidStrikes = data.UnpaidStrikes;
            nextPaydayMinutes = data.NextPaydayMinutes;
            workerArrivalHours = data.WorkerArrivalHours;
            arrivalHours = data.HeroArrivalHours;
            nextGeneratedHero = data.NextGeneratedHero;
            HeroArrivalsEnabled = data.HeroArrivalsEnabled;
            EarlyArrivals = data.EarlyArrivals;
            WorkersUnlocked = data.WorkersUnlocked;
            CampVisited = data.CampVisited;
            TownScore = data.TownScore;
            TownLevel = data.TownLevel;
            PriorityItemId = string.IsNullOrEmpty(data.PriorityItemId) ? null : data.PriorityItemId;
            PriorityUntilMinutes = data.PriorityUntilMinutes;

            foreach (var i in data.PlayerItems) if (Has(Content.Items, i.Id, "item")) PlayerInventory.Add(i.Id, i.Amount);
            foreach (var i in data.TownItems) if (Has(Content.Items, i.Id, "item")) TownStock.Add(i.Id, i.Amount);
            foreach (var id in data.BuildingCards) if (Has(Content.Buildings, id, "building card")) BuildingCards.Add(Content.Buildings.Get(id));
            obtainedItems.Clear(); // the inventories above noted their items; the save's list is the whole story
            obtainedItems.UnionWith(data.ObtainedItems);
            beatenBosses.UnionWith(data.BeatenBosses);
            unlockedSpecies.UnionWith(data.UnlockedSpecies);
            foreach (var r in data.Reviews) Reviews.Add(new Review(r.HeroName, r.Stars, r.Text, r.HeroLevel));

                // The town deck: the collection and decks are exactly as saved (nothing handed out again). Saves from before the
            // town deck (format 1) start with the starting collection instead.
            townDeckStarted = data.Version >= 2;
            TownPoints = data.TownPoints;
            foreach (var c in data.OwnedCards) if (Has(Content.TownCards, c.Id, "town card")) ownedCards[c.Id] = c.Amount;
            foreach (var d in data.Decks)
            {
                var deck = new SavedDeck { Name = d.Name };
                deck.CardIds.AddRange(d.Cards.Where(id => Content.TownCards.TryGet(id, out _)));
                savedDecks.Add(deck);
            }
            ActiveDeckName = string.IsNullOrEmpty(data.ActiveDeck) ? StarterDeckName : data.ActiveDeck;

            // What stands on the maps.
            foreach (var n in data.Nodes)
            {
                var map = MapFor(n.Map);
                if (map == null || !Has(Content.Nodes, n.Def, "resource")) continue;
                var node = new ResourceNode(Content.Nodes.Get(n.Def), map, new HexCoord(n.Q, n.R)) { Id = n.Id };
                map.Get(node.Coord).Node = node;
                Nodes.Add(node);
            }

            foreach (var s in data.Buildings)
            {
                var map = MapFor(s.Map);
                if (map == null || !Has(Content.Buildings, s.Def, "building")) continue;
                var b = new Building(Content.Buildings.Get(s.Def), map, new HexCoord(s.Q, s.R))
                {
                    Id = s.Id, Rotation = s.Rotation, Level = Math.Max(1, s.Level), Workers = s.Workers, CraftProgress = s.CraftProgress, OutputBlocked = s.OutputBlocked,
                    AutoProgress = s.AutoProgress, AutoCycleStarted = s.AutoCycleStarted,
                };
                if (!string.IsNullOrEmpty(s.ActiveRecipe) && Has(Content.Recipes, s.ActiveRecipe, "recipe")) b.ActiveRecipe = Content.Recipes.Get(s.ActiveRecipe);
                if (b.ActiveRecipe == null) b.CraftProgress = 0f;
                foreach (var i in s.Output) if (Has(Content.Items, i.Id, "item")) b.Output.Add(i.Id, i.Amount);
                foreach (var i in s.Input) if (Has(Content.Items, i.Id, "item")) b.Input.Add(i.Id, i.Amount);
                map.Get(b.Coord).Building = b;
                Buildings.Add(b);
            }
            topologyDirty = true; // links to nodes and building status are worked out on the next tick

            foreach (var s in data.Groups)
            {
                var map = MapFor(s.Map);
                if (map == null) continue;
                var group = new EnemyGroup(s.Name, map, new HexCoord(s.Q, s.R))
                {
                    Id = s.Id, Revealed = s.Revealed, Spotted = s.Spotted, Grown = s.Grown, GrowthProgress = s.GrowthProgress,
                    Reward = string.IsNullOrEmpty(s.Reward) ? null : s.Reward,
                };
                foreach (var m in s.Members)
                    if (Has(Content.Enemies, m.Def, "enemy"))
                        group.Members.Add(new EnemySpec(Content.Enemies.Get(m.Def), m.Name, m.Risen, m.Level));
                if (group.Members.Count == 0) continue;
                map.Get(group.Coord).Enemy = group;
                EnemyGroups.Add(group);
            }

            // Heroes: back where they were, with anything mid-step settled.
            foreach (var s in data.Heroes)
            {
                var hero = LoadHero(s);
                switch (s.Where)
                {
                    case "departed": DepartedHeroes.Add(hero); break;
                    case "fallen": FallenHeroes.Add(hero); break;
                    default:
                        Heroes.Add(hero);
                        Settle(hero);
                        break;
                }
            }

            foreach (var t in data.ScoutTrips)
            {
                var area = World?.At(new HexCoord(t.Q, t.R));
                if (area == null) continue;
                scoutTrips.Add(new ScoutTrip(area, t.TotalHours) { HoursLeft = t.HoursLeft });
            }

            // Ids carry on from where they were, so nothing new clashes with something loaded.
            nextId = Math.Max(data.NextId, 1 + Math.Max(0, new[] { Nodes.Select(n => n.Id), Buildings.Select(b => b.Id), EnemyGroups.Select(g => g.Id),
                Heroes.Concat(DepartedHeroes).Concat(FallenHeroes).Select(h => h.Id) }.SelectMany(ids => ids).DefaultIfEmpty(0).Max()));
            Touch();
        }

        static void LoadTiles(HexMap map, string tiles)
        {
            int i = 0;
            foreach (var c in HexCoord.Range(HexCoord.Zero, map.Radius))
            {
                if (tiles == null || i + 1 >= tiles.Length) break;
                var tile = map.Get(c);
                tile.Terrain = (Terrain)(tiles[i] - '0');
                int flags = tiles[i + 1] - '0';
                tile.Fogged = (flags & 1) != 0;
                tile.HasPath = (flags & 2) != 0;
                tile.Scouted = (flags & 4) != 0;
                i += 2;
            }
        }

        Hero LoadHero(HeroSave s)
        {
            // Heroes from content (like Brannoc) keep their def, so anything that looks them up by id still finds them.
            var def = !string.IsNullOrEmpty(s.Def.Id) && Content.Heroes.TryGet(s.Def.Id, out var known) ? known : new HeroDef
            {
                Id = s.Def.Id, Name = s.Def.Name, Species = s.Def.Species, HeroClass = s.Def.HeroClass, Level = s.Def.Level,
                MaxHp = s.Def.MaxHp, Attack = s.Def.Attack, AttackInterval = s.Def.AttackInterval, AttackType = (DamageType)s.Def.AttackType,
                Speed = s.Def.Speed, Ranged = s.Def.Ranged, PreferredRow = (CombatRow)s.Def.PreferredRow,
                Needs = s.Def.Needs.Select(n => (NeedType)n).ToArray(), ArmourTier = s.Def.ArmourTier, WeaponTier = s.Def.WeaponTier,
                GearWants = s.Def.GearWants.Select(g => (GearSlot)g).ToArray(), Gold = s.Def.Gold,
                PatienceDrainPerHour = s.Def.PatienceDrainPerHour, WalkSpeed = s.Def.WalkSpeed, CardIds = s.Def.CardIds.ToArray(),
                VictoryQuote = string.IsNullOrEmpty(s.Def.VictoryQuote) ? null : s.Def.VictoryQuote, LootChance = s.Def.LootChance,
            };

            var hero = new Hero(def, new HexCoord(s.Q, s.R))
            {
                Id = s.Id, Gold = s.Gold, Patience = s.Patience, State = (HeroState)s.State, Phase = (VisitPhase)s.Phase, Hp = s.Hp,
                ArmourTier = s.ArmourTier, WeaponTier = s.WeaponTier, Consumable = string.IsNullOrEmpty(s.Consumable) ? null : s.Consumable,
                DepartedAtMinutes = s.DepartedAt, Visits = s.Visits,
            };
            hero.WonFight = s.WonFight;
            hero.VisitRatings.AddRange(s.Ratings);
            foreach (var i in s.Loot) if (Content.Items.TryGet(i.Id, out _)) hero.Loot.Add(i.Id, i.Amount);
            hero.Needs.Clear();
            foreach (var n in s.Needs)
                hero.Needs.Add(new HeroNeed((NeedType)n.Type) { Met = n.Met, ItemId = string.IsNullOrEmpty(n.ItemId) ? null : n.ItemId, Disappointed = n.Disappointed });
            hero.GearWants.Clear();
            foreach (var w in s.GearWants)
                hero.GearWants.Add(new GearWant((GearSlot)w.Slot) { Met = w.Met, Noted = w.Noted });
            return hero;
        }

        /// <summary>A hero who was on the move picks up from where they stand: walking on, or looking again for a shop.</summary>
        void Settle(Hero hero)
        {
            hero.Timer = 0f;
            switch (hero.State)
            {
                case HeroState.Arriving:
                    WalkIn(hero);
                    break;
                case HeroState.Leaving:
                    if (!SetPath(hero, TownEntrance)) hero.State = HeroState.Gone;
                    break;
                case HeroState.WalkingToBuilding:
                case HeroState.Consuming:
                    hero.State = HeroState.Waiting;
                    break;
                case HeroState.InBattle:
                    hero.State = HeroState.Ready;
                    break;
            }
        }
    }
}
