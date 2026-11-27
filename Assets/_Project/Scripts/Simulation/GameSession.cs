using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// Root of the game simulation. Pure C#: no Unity types, so it can be unit tested, saved and ticked headlessly.
    /// The Unity layer reads this state to draw the world and calls the player-action methods.
    /// </summary>
    public sealed partial class GameSession
    {
        const float ConsumeSeconds = 1.5f;
        const float ServiceSearchInterval = 0.5f;

        readonly Random rng;
        int nextId = 1;

        public ContentDb Content { get; }
        public GameClock Clock { get; } = new GameClock();
        /// <summary>The player's personal inventory (shown in the card tray).</summary>
        public Inventory PlayerInventory { get; } = new Inventory();
        public int Gold { get; private set; }

        /// <summary>The town tile's factory side.</summary>
        public HexMap AreaMap { get; }
        public HexMap TownMap { get; }
        public HexCoord TownEntrance { get; set; }
        public HexCoord TownGatheringSpot { get; set; }

        public List<ResourceNode> Nodes { get; } = new List<ResourceNode>();
        public List<Building> Buildings { get; } = new List<Building>();
        public List<EnemyGroup> EnemyGroups { get; } = new List<EnemyGroup>();
        /// <summary>Heroes currently in town.</summary>
        public List<Hero> Heroes { get; } = new List<Hero>();
        /// <summary>Heroes who left alive; kept so they can return later.</summary>
        public List<Hero> DepartedHeroes { get; } = new List<Hero>();
        public List<Hero> FallenHeroes { get; } = new List<Hero>();
        /// <summary>Buildings made in the build menu and waiting in the card tray to be placed.</summary>
        public List<BuildingDef> BuildingCards { get; } = new List<BuildingDef>();
        public List<Review> Reviews { get; } = new List<Review>();

        public Battle ActiveBattle { get; private set; }
        public bool AreaCleared { get; private set; }

        /// <summary>Increments whenever visible state changes, so views know when to refresh.</summary>
        public int Version { get; private set; }

        public event Action<GameEvent> EventRaised;

        public GameSession(ContentDb content, int seed, int areaRadius = 4, int townRadius = 3)
        {
            Content = content;
            rng = new Random(seed);
            AreaMap = new HexMap("Area", MapKind.Area, areaRadius);
            TownMap = new HexMap("Town", MapKind.Town, townRadius);
            TownEntrance = new HexCoord(0, townRadius);
            TownGatheringSpot = HexCoord.Zero;
            PlayerInventory.Changed += Touch;
        }

        public IEnumerable<Hero> ReadyHeroes => Heroes.Where(h => h.State == HeroState.Ready);

        public void Touch() => Version++;

        void Raise(GameEventType type, object subject = null, string message = null)
        {
            Version++;
            EventRaised?.Invoke(new GameEvent(type, subject, message));
        }

        public void Notify(string message) => Raise(GameEventType.Notice, null, message);

        // ------------------------------------------------------------------ world setup

        public ResourceNode AddNode(string nodeDefId, HexMap map, HexCoord coord)
        {
            var tile = map.Get(coord);
            var node = new ResourceNode(Content.Nodes.Get(nodeDefId), map, coord) { Id = nextId++ };
            tile.Node = node;
            Nodes.Add(node);
            Touch();
            return node;
        }

        public EnemyGroup AddEnemyGroup(string name, HexMap map, HexCoord coord, params string[] enemyIds)
        {
            var group = new EnemyGroup(name, map, coord) { Id = nextId++ };
            foreach (var id in enemyIds) group.Members.Add(new EnemySpec(Content.Enemies.Get(id)));
            map.Get(coord).Enemy = group;
            EnemyGroups.Add(group);
            Touch();
            return group;
        }

        public void AddGold(int amount)
        {
            Gold += amount;
            Touch();
        }

        // ------------------------------------------------------------------ player actions

        /// <summary>The node the player is gathering from by hand (one at a time), or null.</summary>
        public ResourceNode HarvestingNode { get; private set; }
        /// <summary>0..1 progress of the current hand-gather.</summary>
        public float HarvestProgress { get; private set; }

        /// <summary>
        /// Starts gathering from a node by hand. It takes the node's HarvestSeconds; clicking another node
        /// switches to that one. Returns false if the node is hidden or already being gathered.
        /// </summary>
        public bool Harvest(ResourceNode node)
        {
            var tile = node.Map.Get(node.Coord);
            if (tile.Fogged || HarvestingNode == node) return false;
            HarvestingNode = node;
            HarvestProgress = 0f;
            Touch();
            return true;
        }

        public void CancelHarvest()
        {
            HarvestingNode = null;
            HarvestProgress = 0f;
            Touch();
        }

        void UpdateHarvest(float dt)
        {
            var node = HarvestingNode;
            if (node == null) return;
            HarvestProgress += dt / Math.Max(0.05f, node.Def.HarvestSeconds);
            if (HarvestProgress < 1f) return;
            HarvestingNode = null;
            HarvestProgress = 0f;
            PlayerInventory.Add(node.Def.YieldItemId, node.Def.YieldAmount);
            Raise(GameEventType.Harvested, node, $"+{node.Def.YieldAmount} {Content.ItemName(node.Def.YieldItemId)}");
        }

        /// <summary>Places a building that comes with the map (like the town itself), without a card or cost.</summary>
        public Building AddBuilding(string buildingDefId, HexMap map, HexCoord coord)
        {
            var def = Content.Buildings.Get(buildingDefId);
            var building = new Building(def, map, coord) { Id = nextId++ };
            map.Get(coord).Building = building;
            Buildings.Add(building);
            topologyDirty = true;
            Touch();
            return building;
        }

        public bool CanAfford(BuildingDef def) => CanPay(def.Cost);

        /// <summary>Pays for a building and puts it in the card tray, ready to be dragged onto a tile.</summary>
        public bool CreateBuildingCard(string buildingDefId)
        {
            var def = Content.Buildings.Get(buildingDefId);
            if (!def.Buildable) return false;
            if (AtMaxCount(def))
            {
                Notify($"You can only have {def.MaxCount} {def.Name}.");
                return false;
            }
            if (!Pay(def.Cost))
            {
                Notify($"Not enough resources to build a {def.Name}.");
                return false;
            }
            BuildingCards.Add(def);
            Raise(GameEventType.BuildingCardCreated, def, $"{def.Name} added to your cards");
            return true;
        }

        public bool AtMaxCount(BuildingDef def) =>
            def.MaxCount > 0 && Buildings.Count(b => b.Def == def) + BuildingCards.Count(d => d == def) >= def.MaxCount;

        public bool CanPlace(BuildingDef def, HexMap map, HexCoord coord) =>
            def.Placement == map.Kind && map.TryGet(coord, out var tile) && tile.IsBuildable && !HeroStandsOn(map, coord)
            && (def.RequiredTerrain == null || tile.Terrain == def.RequiredTerrain);

        /// <summary>Why a building can't go on a tile, in words for the player (null if it can).</summary>
        public string PlacementProblem(BuildingDef def, HexMap map, HexCoord coord)
        {
            if (def.Placement != map.Kind) return def.Placement == MapKind.Town ? $"A {def.Name} is built in town." : $"A {def.Name} is built out in the area, not in town.";
            if (!map.TryGet(coord, out var tile) || !tile.IsBuildable || HeroStandsOn(map, coord)) return "You can't build there.";
            if (def.RequiredTerrain != null && tile.Terrain != def.RequiredTerrain)
                return $"A {def.Name} must be built on {def.RequiredTerrain} land.";
            return null;
        }

        bool HeroStandsOn(HexMap map, HexCoord coord) =>
            map == TownMap && Heroes.Any(h => h.Position == coord || h.NextStep == coord);

        public Building PlaceBuildingCard(BuildingDef def, HexMap map, HexCoord coord)
        {
            if (!BuildingCards.Contains(def) || !CanPlace(def, map, coord)) return null;
            BuildingCards.Remove(def);
            var building = new Building(def, map, coord) { Id = nextId++ };
            map.Get(coord).Building = building;
            Buildings.Add(building);
            topologyDirty = true;
            Raise(GameEventType.BuildingPlaced, building, $"{def.Name} built");
            return building;
        }

        public bool CanCraft(Building building, RecipeDef recipe) =>
            !building.IsCrafting
            && building.Def.RecipeIds.Contains(recipe.Id)
            && PlayerInventory.HasAll(recipe.Inputs)
            && building.Output.SpaceFor(recipe.Output.ItemId) >= recipe.Output.Amount;

        /// <summary>Town buildings are worked by the player: inputs come from the personal inventory.</summary>
        public bool StartCraft(Building building, RecipeDef recipe)
        {
            if (!CanCraft(building, recipe)) return false;
            PlayerInventory.RemoveAll(recipe.Inputs);
            building.ActiveRecipe = recipe;
            building.CraftProgress = 0f;
            building.OutputBlocked = false;
            Raise(GameEventType.CraftStarted, building, $"{building.Def.Name} is making {recipe.Name}");
            return true;
        }

        /// <summary>The player can always empty a building's output into their own inventory.</summary>
        public int TakeOutput(Building building)
        {
            int moved = 0;
            foreach (var stack in building.Output.Items.ToList())
            {
                building.Output.Remove(stack.ItemId, stack.Amount);
                PlayerInventory.Add(stack.ItemId, stack.Amount);
                moved += stack.Amount;
            }
            return moved;
        }

        public Hero SpawnHero(string heroDefId) => SpawnHero(Content.Heroes.Get(heroDefId));

        /// <summary>A hero walks in from the town entrance to somewhere near the middle of town.</summary>
        public Hero SpawnHero(HeroDef def)
        {
            var hero = new Hero(def, TownEntrance) { Id = nextId++ };
            Heroes.Add(hero);
            hero.State = HeroState.Arriving;
            WalkIn(hero);
            Raise(GameEventType.HeroArrived, hero, $"{hero.Name} the {def.Species} {def.HeroClass} (Lv {def.Level}) has arrived. Wants: {NeedsText(hero)}");
            return hero;
        }

        string NeedsText(Hero hero) => string.Join(", ", hero.Needs.Select(n => Content.ItemName(n.ItemId)));

        /// <summary>Walks to a free-ish spot near the town centre so visitors don't all stand on one tile.</summary>
        void WalkIn(Hero hero)
        {
            var spots = HexCoord.Range(TownGatheringSpot, 1)
                .Where(c => TownMap.TryGet(c, out var t) && t.IsWalkable)
                .OrderBy(c => Heroes.Count(h => h != hero && h.Position == c) * 10 + rng.Next(10))
                .ToList();
            if (!SetPath(hero, spots.Count > 0 ? spots[0] : TownGatheringSpot)) hero.Path.Clear();
        }

        public Battle StartBattle(EnemyGroup group, IEnumerable<Hero> heroes)
        {
            if (ActiveBattle != null) return null;
            var team = heroes.Where(h => h.State == HeroState.Ready).ToList();
            if (team.Count == 0 || !EnemyGroups.Contains(group)) return null;

            foreach (var hero in team)
            {
                hero.State = HeroState.InBattle;
                hero.Path.Clear();
            }
            ActiveBattle = new Battle(group, team, Content, rng);
            Raise(GameEventType.BattleStarted, ActiveBattle, $"Battle against {group.Name}");
            return ActiveBattle;
        }

        /// <summary>Applies a finished battle's result to the world.</summary>
        public void FinishBattle()
        {
            var battle = ActiveBattle;
            if (battle == null || battle.Outcome == BattleOutcome.Ongoing) return;
            ActiveBattle = null;

            var group = battle.Group;
            bool anyDied = false;
            foreach (var unit in battle.Heroes.Where(u => !u.Alive))
            {
                anyDied = true;
                KillHero(unit.Hero, group, battle.Outcome == BattleOutcome.Victory);
            }

            var survivors = battle.Heroes.Where(u => u.Alive).Select(u => u.Hero).ToList();
            switch (battle.Outcome)
            {
                case BattleOutcome.Victory:
                    RemoveEnemyGroup(group);
                    foreach (var hero in survivors)
                        LeaveTown(hero, anyDied ? 4 : 5, hero.Def.VictoryQuote ?? "Decent town. Undead were adequately dead.");
                    Raise(GameEventType.BattleWon, group, $"{group.Name} defeated!");
                    if (!EnemyGroups.Any(g => g.Map == AreaMap)) ClearArea();
                    break;
                case BattleOutcome.Retreated:
                    foreach (var hero in survivors)
                        LeaveTown(hero, 2, "Ran away. Would not recommend.");
                    Raise(GameEventType.BattleRetreated, group, "Your heroes retreated");
                    break;
                case BattleOutcome.Defeat:
                    Raise(GameEventType.BattleLost, group, $"{group.Name} was too strong");
                    break;
            }
        }

        // ------------------------------------------------------------------ simulation

        public void Tick(float realSeconds)
        {
            float gameHours = Clock.Advance(realSeconds);
            if (Clock.Paused || realSeconds <= 0f) return;

            UpdateHarvest(realSeconds);

            foreach (var building in Buildings) UpdateBuilding(building, realSeconds);
            UpdateFactory(realSeconds, gameHours);
            UpdateArrivals(gameHours);

            foreach (var hero in Heroes.ToList()) UpdateHero(hero, realSeconds, gameHours);
            for (int i = Heroes.Count - 1; i >= 0; i--)
            {
                if (Heroes[i].State != HeroState.Gone) continue;
                Heroes[i].DepartedAtMinutes = Clock.TotalMinutes;
                DepartedHeroes.Add(Heroes[i]);
                Heroes.RemoveAt(i);
                Touch();
            }
        }

        void UpdateBuilding(Building building, float dt)
        {
            if (!building.IsCrafting) return;
            var recipe = building.ActiveRecipe;
            if (!building.OutputBlocked)
                building.CraftProgress = Math.Min(1f, building.CraftProgress + dt / Math.Max(0.01f, recipe.CraftSeconds));
            if (building.CraftProgress < 1f) return;

            var output = recipe.Output;
            if (building.Output.SpaceFor(output.ItemId) >= output.Amount)
            {
                building.Output.Add(output.ItemId, output.Amount);
                building.ActiveRecipe = null;
                building.CraftProgress = 0f;
                building.OutputBlocked = false;
                Raise(GameEventType.CraftCompleted, building, $"{building.Def.Name} made {Content.ItemName(output.ItemId)}");
            }
            else if (!building.OutputBlocked)
            {
                building.OutputBlocked = true;
                Raise(GameEventType.Notice, building, $"{building.Def.Name} has stopped: its output store is full.");
            }
        }

        void UpdateHero(Hero hero, float dt, float gameHours)
        {
            switch (hero.State)
            {
                case HeroState.Arriving:
                case HeroState.WalkingToBuilding:
                case HeroState.Leaving:
                    Walk(hero, dt);
                    if (hero.State != HeroState.Leaving) DrainPatience(hero, gameHours * 0.5f);
                    if (!hero.IsWalking && hero.IsInTown) OnArrived(hero);
                    break;

                case HeroState.Waiting:
                    hero.Timer -= dt;
                    if (hero.Timer <= 0f)
                    {
                        hero.Timer = ServiceSearchInterval;
                        TryFindService(hero);
                    }
                    if (hero.State == HeroState.Waiting) DrainPatience(hero, gameHours);
                    break;

                case HeroState.Consuming:
                    hero.Timer -= dt;
                    if (hero.Timer <= 0f) FinishConsuming(hero);
                    break;

                case HeroState.Ready:
                    DrainPatience(hero, gameHours * 0.5f);
                    break;
            }
        }

        void Walk(Hero hero, float dt)
        {
            if (hero.Path.Count == 0) return;
            hero.StepProgress += dt * hero.Def.WalkSpeed;
            while (hero.StepProgress >= 1f && hero.Path.Count > 0)
            {
                hero.Position = hero.Path[0];
                hero.Path.RemoveAt(0);
                hero.StepProgress -= 1f;
                Touch();
            }
            if (hero.Path.Count == 0) hero.StepProgress = 0f;
        }

        void OnArrived(Hero hero)
        {
            switch (hero.State)
            {
                case HeroState.Arriving:
                    hero.State = HeroState.Waiting;
                    hero.Timer = 0f;
                    Touch();
                    break;
                case HeroState.WalkingToBuilding:
                    hero.State = HeroState.Consuming;
                    hero.Timer = ConsumeSeconds;
                    Touch();
                    break;
                case HeroState.Leaving:
                    hero.State = HeroState.Gone;
                    Raise(GameEventType.HeroLeft, hero, $"{hero.Name} has left town");
                    break;
            }
        }

        void DrainPatience(Hero hero, float amount)
        {
            if (amount <= 0f || hero.Def.PatienceDrainPerHour <= 0f) return;
            hero.Patience = Math.Max(0f, hero.Patience - amount * hero.Def.PatienceDrainPerHour);
            if (hero.Patience > 0f) return;

            if (hero.State == HeroState.Ready)
                LeaveTown(hero, 0, null); // got bored waiting for a fight: no review penalty
            else
                LeaveTown(hero, 1, "Waited forever and nobody served me. Avoid.");
        }

        void TryFindService(Hero hero)
        {
            foreach (var need in hero.Needs.Where(n => !n.Met))
            {
                var building = Buildings.FirstOrDefault(b => b.Map == TownMap && b.Output.Has(need.ItemId, 1));
                if (building == null) continue;

                var path = HexPathfinder.FindPath(TownMap, hero.Position, building.Coord, t => t.IsWalkable);
                if (path == null) continue;
                path.RemoveAt(path.Count - 1); // stand next to the building, not in it
                hero.Path.Clear();
                hero.Path.AddRange(path);
                hero.StepProgress = 0f;
                hero.TargetBuilding = building;
                hero.State = HeroState.WalkingToBuilding;
                Touch();
                return;
            }
        }

        void FinishConsuming(Hero hero)
        {
            var building = hero.TargetBuilding;
            hero.TargetBuilding = null;
            var need = building == null ? null : hero.Needs.FirstOrDefault(n => !n.Met && building.Output.Has(n.ItemId, 1));
            if (need == null)
            {
                hero.State = HeroState.Waiting; // someone else got there first
                Touch();
                return;
            }

            int price = Content.Items.Get(need.ItemId).Price;
            if (hero.Gold < price)
            {
                LeaveTown(hero, 1, "Daylight robbery! I can't afford a thing in this town.");
                return;
            }

            building.Output.Remove(need.ItemId, 1);
            hero.Gold -= price;
            Gold += price;
            need.Met = true;
            hero.Patience = Math.Min(1f, hero.Patience + 0.25f);
            Raise(GameEventType.HeroNeedMet, hero, $"{hero.Name} enjoyed the {Content.ItemName(need.ItemId)} (+{price} gold)");

            if (hero.AllNeedsMet)
            {
                PostReview(HeroGenerator.HappyReview(hero, rng));
                hero.State = HeroState.Ready;
                hero.Patience = 1f;
                Raise(GameEventType.HeroReady, hero, $"{hero.Name} is ready to fight!");
            }
            else
            {
                hero.State = HeroState.Waiting;
                hero.Timer = 0f;
            }
        }

        void LeaveTown(Hero hero, int stars, string reviewText)
        {
            if (stars > 0 && reviewText != null) PostReview(new Review(hero.Name, stars, reviewText));
            hero.TargetBuilding = null;
            hero.State = HeroState.Leaving;
            if (!SetPath(hero, TownEntrance)) hero.State = HeroState.Gone;
            Touch();
        }

        bool SetPath(Hero hero, HexCoord destination)
        {
            hero.Path.Clear();
            hero.StepProgress = 0f;
            var path = HexPathfinder.FindPath(TownMap, hero.Position, destination, t => t.IsWalkable);
            if (path == null) return false;
            hero.Path.AddRange(path);
            return true;
        }

        void KillHero(Hero hero, EnemyGroup group, bool groupDefeated)
        {
            hero.State = HeroState.Dead;
            hero.Path.Clear();
            Heroes.Remove(hero);
            FallenHeroes.Add(hero);
            // The fallen rise again and join the group that killed them (same stats as the group's base enemy).
            if (!groupDefeated && group.Members.Count > 0)
                group.Members.Add(new EnemySpec(group.Members[0].Def, $"Risen {hero.Name}", isRisenHero: true));
            Raise(GameEventType.HeroDied, hero, groupDefeated
                ? $"{hero.Name} has fallen."
                : $"{hero.Name} has fallen... and rises to join {group.Name}.");
        }

        void RemoveEnemyGroup(EnemyGroup group)
        {
            EnemyGroups.Remove(group);
            if (group.Map.TryGet(group.Coord, out var tile) && tile.Enemy == group) tile.Enemy = null;
        }

        void ClearArea()
        {
            AreaCleared = true;
            foreach (var tile in AreaMap.Tiles) tile.Fogged = false;
            Raise(GameEventType.AreaCleared, AreaMap, "The mists clear. This area is yours!");
        }
    }
}
