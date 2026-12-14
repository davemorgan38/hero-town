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

        /// <summary>
        /// The one map everything is on (Docs/REWORK.md): the town's area round the centre, and every other area of the
        /// world added round it by <see cref="GenerateWorld"/>.
        /// </summary>
        public HexMap Map { get; }
        /// <summary>The gate: heroes come and go here.</summary>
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

        public GameSession(ContentDb content, int seed, int homeRadius = AreaLayout.Radius)
        {
            Content = content;
            rng = new Random(seed);
            Map = new HexMap("World", homeRadius);
            TownEntrance = new HexCoord(0, homeRadius);
            TownGatheringSpot = HexCoord.Zero;
            PlayerInventory.Changed += Touch;
            HookUnlockTracking();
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
            // Groups can only be fought once spotted: in an area scouts have already surveyed (or one without a world map, in tests) that's now.
            var groupArea = World?.AreaAt(coord);
            group.Spotted = groupArea == null || groupArea.Claimed || groupArea.Scouting >= ScoutStage.Surveyed;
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
        public Building AddBuilding(string buildingDefId, HexMap map, HexCoord coord, int rotation = 0)
        {
            var def = Content.Buildings.Get(buildingDefId);
            var building = new Building(def, map, coord) { Id = nextId++, Rotation = ((rotation % 6) + 6) % 6 };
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
            if (!IsUnlocked(def)) return false;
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
            map.TryGet(coord, out var tile) && tile.IsBuildable && !HeroStandsOn(map, coord)
            && (def.RequiredTerrain == null || tile.Terrain == def.RequiredTerrain);

        /// <summary>Why a building can't go on a tile, in words for the player (null if it can).</summary>
        public string PlacementProblem(BuildingDef def, HexMap map, HexCoord coord)
        {
            if (!map.TryGet(coord, out var tile) || !tile.IsBuildable || HeroStandsOn(map, coord)) return "You can't build there.";
            if (def.RequiredTerrain != null && tile.Terrain != def.RequiredTerrain)
                return $"A {def.Name} must be built on {def.RequiredTerrain} land.";
            return null;
        }

        bool HeroStandsOn(HexMap map, HexCoord coord) =>
            Heroes.Any(h => h.Position == coord || h.NextStep == coord);

        public Building PlaceBuildingCard(BuildingDef def, HexMap map, HexCoord coord, int rotation = 0)
        {
            if (!BuildingCards.Contains(def) || !CanPlace(def, map, coord)) return null;
            BuildingCards.Remove(def);
            var building = new Building(def, map, coord) { Id = nextId++, Rotation = ((rotation % 6) + 6) % 6 };
            map.Get(coord).Building = building;
            Buildings.Add(building);
            topologyDirty = true;
            Raise(GameEventType.BuildingPlaced, building, $"{def.Name} built");
            return building;
        }

        /// <summary>The recipe a simple building makes when you right-click it, or null if it needs workers.</summary>
        public RecipeDef HandRecipe(Building building) =>
            building.Def.HandWorkable && building.Def.AutoRecipeId != null ? Content.Recipes.Get(building.Def.AutoRecipeId) : null;

        /// <summary>Out in the area, hand-made goods go straight into your cards; town shops put them on their counter.</summary>
        static bool HandWorkGoesToYou(Building building) => building.Def.Placement == MapKind.Area;

        /// <summary>Why the building can't be worked by hand right now (null when it can).</summary>
        public string HandWorkProblem(Building building)
        {
            var recipe = HandRecipe(building);
            if (recipe == null) return $"The {building.Def.Name} needs workers to run.";
            if (building.IsCrafting) return $"The {building.Def.Name} is already busy.";
            if (building.Def.RequiredNodeId != null && building.LinkedNode == null)
                return $"The {building.Def.Name} isn't connected to a {Content.Nodes.Get(building.Def.RequiredNodeId).Name}.";
            var missing = recipe.Inputs.Where(i => Spendable(i.ItemId) < i.Amount).ToList();
            if (missing.Count > 0)
                return "You need " + string.Join(" and ", missing.Select(i => $"{i.Amount} {Content.ItemName(i.ItemId)}")) + ".";
            if (!HandWorkGoesToYou(building) && building.Output.SpaceFor(recipe.Output.ItemId) < recipe.Output.Amount)
                return $"The {building.Def.Name}'s counter is full.";
            return null;
        }

        public bool CanWorkByHand(Building building) => HandWorkProblem(building) == null;

        /// <summary>
        /// Right-click: make one batch yourself. Ingredients come from your cards first, then the town's stock.
        /// Town shops put it on their counter for heroes; out in the area it goes into your cards.
        /// </summary>
        public bool WorkByHand(Building building)
        {
            if (!CanWorkByHand(building)) return false;
            var recipe = HandRecipe(building);
            Pay(recipe.Inputs);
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

        string NeedsText(Hero hero) => string.Join(", ", hero.Needs.Select(n => n.IsSellLoot ? $"to sell {LootText(hero)}" : HeroNeed.Describe(n.Type)));

        /// <summary>Walks to a free-ish spot near the town centre so visitors don't all stand on one tile.</summary>
        void WalkIn(Hero hero)
        {
            var spots = HexCoord.Range(TownGatheringSpot, 1)
                .Where(c => Map.TryGet(c, out var t) && Walkable(t))
                .OrderBy(c => Heroes.Count(h => h != hero && h.Position == c) * 10 + rng.Next(10))
                .ToList();
            if (!SetPath(hero, spots.Count > 0 ? spots[0] : TownGatheringSpot)) hero.Path.Clear();
        }

        public Battle StartBattle(EnemyGroup group, IEnumerable<Hero> heroes)
        {
            if (InBattle) return null;
            var team = heroes.Where(h => h.State == HeroState.Ready).ToList();
            if (team.Count == 0 || !CanFight(group) || FightProblem(group, team.Count) != null) return null;
            PayEntry(AreaAt(group.Coord), team.Count); // a lantern each into the Dark Forest
            Reached(AreaAt(group.Coord));

            foreach (var hero in team)
            {
                hero.State = HeroState.InBattle;
                hero.Path.Clear();
            }
            ActiveBattle = new Battle(group, team, Content, rng, Rules.WaveSize);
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
            bool victory = battle.Outcome == BattleOutcome.Victory;
            group.Revealed = true; // you've seen exactly what's in it now
            // Undead destroyed in a lost or abandoned fight stay destroyed: partial progress counts.
            if (!victory) foreach (var spec in battle.DefeatedEnemies) group.Members.Remove(spec);

            bool anyDied = false;
            foreach (var unit in battle.Heroes.Where(u => !u.Alive))
            {
                anyDied = true;
                KillHero(unit.Hero, group, victory);
            }

            var survivors = battle.Heroes.Where(u => u.Alive).ToList();
            foreach (var unit in survivors) unit.Hero.Hp = unit.Hp;
            // Potions drunk in the fight are gone.
            foreach (var unit in battle.PotionsUsed) unit.Hero.Consumable = null;

            switch (battle.Outcome)
            {
                case BattleOutcome.Victory:
                    RemoveEnemyGroup(group);
                    Raise(GameEventType.BattleWon, group, $"{group.Name} defeated!");
                    foreach (var boss in battle.DefeatedEnemies.Where(e => e.Def.IsBoss).Select(e => e.Def.Id).Distinct().ToList()) BeatBoss(boss);
                    foreach (var unit in survivors)
                    {
                        unit.Hero.WonFight = true;
                        unit.Hero.VisitRatings.Add(anyDied ? 4 : 5);
                        RollLoot(unit.Hero, battle.DefeatedEnemies);
                        BeginAfterFight(unit.Hero);
                    }
                    if (!EnemyGroups.Any(g => SameArea(g.Coord, group.Coord))) ClearAreaAt(group.Coord);
                    break;
                case BattleOutcome.Retreated:
                    Raise(GameEventType.BattleRetreated, group, "Your heroes retreated");
                    foreach (var unit in survivors)
                    {
                        unit.Hero.VisitRatings.Add(2);
                        RollLoot(unit.Hero, battle.DefeatedEnemies);
                        BeginAfterFight(unit.Hero);
                    }
                    break;
                case BattleOutcome.Exhausted:
                    // A soft loss: alive but spent. No loot, a poor review, and they can still pay for healing on the way out.
                    Raise(GameEventType.BattleExhausted, group, "Your heroes ran out of steam and came home");
                    foreach (var unit in survivors)
                    {
                        unit.Hero.VisitRatings.Add(2);
                        BeginAfterFight(unit.Hero);
                    }
                    break;
                case BattleOutcome.Defeat:
                    Raise(GameEventType.BattleLost, group, $"{group.Name} was too strong");
                    break;
            }
        }

        /// <summary>Each defeated enemy gives each surviving hero a chance (by class) to pocket some loot.</summary>
        void RollLoot(Hero hero, IEnumerable<EnemySpec> defeated)
        {
            foreach (var spec in defeated)
            {
                var table = spec.Def.LootItemIds;
                if (table.Length == 0 || rng.NextDouble() >= hero.Def.LootChance) continue;
                hero.Loot.Add(table[rng.Next(table.Length)], 1);
            }
        }

        /// <summary>True if a building in town makes something that meets this need (e.g. an Apothecary for healing).</summary>
        public bool TownCanMeet(NeedType need) =>
            Buildings
                .Select(b => b.Def.AutoRecipeId)
                .Where(id => id != null && Content.Recipes.TryGet(id, out _))
                .Select(id => Content.Recipes.Get(id).Output.ItemId)
                .Any(item => Content.Items.TryGet(item, out var def) && def.Satisfies == need);

        string LootText(Hero hero) => string.Join(", ", hero.Loot.Items.Select(s => $"{s.Amount} {Content.ItemName(s.ItemId)}"));

        /// <summary>
        /// After a fight a hero may want healing (if hurt) or to sell their loot. Needs the town can't serve
        /// yet are skipped with a tip; with nothing left to do they leave and review the whole visit.
        /// </summary>
        void BeginAfterFight(Hero hero)
        {
            hero.Phase = VisitPhase.AfterFight;
            hero.Needs.Clear();

            if (hero.Hp < hero.Def.MaxHp * Rules.InjuredBelow)
            {
                bool healingInTown = TownCanMeet(NeedType.Healing);
                if (healingInTown) hero.Needs.Add(new HeroNeed(NeedType.Healing));
                else Notify($"{hero.Name} is hurt. An Apothecary in town could have sold them a healing potion.");
            }
            if (!hero.Loot.IsEmpty)
            {
                if (Buildings.Any(b => b.Def.BuysLoot)) hero.Needs.Add(new HeroNeed(NeedType.SellLoot));
                else Notify($"{hero.Name} found {LootText(hero)}, but there's no Trading Post to sell it to.");
            }

            if (hero.Needs.Count == 0)
            {
                LeaveTown(hero);
                return;
            }
            hero.State = HeroState.Waiting;
            hero.Timer = 0f;
            hero.Patience = 1f;
            Raise(GameEventType.HeroArrived, hero, $"{hero.Name} is back from the fight and wants: {NeedsText(hero)}");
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
            UpdateWorld(gameHours);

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
            if (HandWorkGoesToYou(building))
            {
                PlayerInventory.Add(output.ItemId, output.Amount);
                building.ActiveRecipe = null;
                building.CraftProgress = 0f;
                Raise(GameEventType.Harvested, building, $"+{output.Amount} {Content.ItemName(output.ItemId)}");
            }
            else if (building.Output.SpaceFor(output.ItemId) >= output.Amount)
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
                    // Now and then, check whether a potion has come on sale.
                    if (hero.Consumable == null && hero.State == HeroState.Ready)
                    {
                        hero.Timer -= dt;
                        if (hero.Timer <= 0f)
                        {
                            hero.Timer = ServiceSearchInterval;
                            TryBuyPotion(hero);
                        }
                    }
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
                LeaveTown(hero); // got bored waiting for a fight: reviews the visit so far, no penalty
            else
                LeaveTown(hero, 1, "Waited forever and nobody served me. Avoid.");
        }

        /// <summary>The best item in a building's output that meets a need, or null.</summary>
        public string BestItemFor(Building building, NeedType need) =>
            building.Output.Items
                .Select(s => Content.Items.Get(s.ItemId))
                .Where(i => i.Satisfies == need)
                .OrderByDescending(i => i.Quality)
                .Select(i => i.Id)
                .FirstOrDefault();

        void TryFindService(Hero hero)
        {
            foreach (var need in hero.Needs.Where(n => !n.Met))
            {
                var building = need.IsSellLoot
                    ? NearestTo(hero.Position, Buildings.Where(b => b.Def.BuysLoot))
                    : Buildings.Where(b => BestItemFor(b, need.Type) != null)
                        .OrderByDescending(b => Content.Items.Get(BestItemFor(b, need.Type)).Quality)
                        .ThenBy(b => b.Coord.DistanceTo(hero.Position))
                        .FirstOrDefault();
                if (building == null) continue;
                if (WalkTo(hero, building)) return;
            }

            // Then any upgrade they're hoping for, if a shop has one.
            var (shop, _) = GearShopFor(hero);
            if (shop != null) WalkTo(hero, shop);
        }

        bool WalkTo(Hero hero, Building building)
        {
            var path = HexPathfinder.FindPath(Map, hero.Position, building.Coord, Walkable);
            if (path == null) return false;
            path.RemoveAt(path.Count - 1); // stand next to the building, not in it
            hero.Path.Clear();
            hero.Path.AddRange(path);
            hero.StepProgress = 0f;
            hero.TargetBuilding = building;
            hero.State = HeroState.WalkingToBuilding;
            Touch();
            return true;
        }

        void FinishConsuming(Hero hero)
        {
            var building = hero.TargetBuilding;
            hero.TargetBuilding = null;
            if (building != null && building.Def.BuysLoot)
            {
                var sell = hero.Needs.FirstOrDefault(n => !n.Met && n.IsSellLoot);
                if (sell != null)
                {
                    SellLoot(hero, sell);
                    AfterNeedMet(hero);
                    return;
                }
            }

            var need = building == null ? null : hero.Needs.FirstOrDefault(n => !n.Met && !n.IsSellLoot && BestItemFor(building, n.Type) != null);
            if (need == null && building != null && BuyGear(hero, building))
            {
                AfterNeedMet(hero);
                return;
            }
            if (need == null)
            {
                hero.State = HeroState.Waiting; // someone else got there first
                Touch();
                return;
            }

            var item = Content.Items.Get(BestItemFor(building, need.Type));
            if (hero.Gold < item.Price)
            {
                LeaveTown(hero, 1, "Daylight robbery! I can't afford a thing in this town.");
                return;
            }

            building.Output.Remove(item.Id, 1);
            hero.Gold -= item.Price;
            Gold += item.Price;
            need.Met = true;
            need.ItemId = item.Id;
            // Any suitable item meets the need, but a strong hero served something basic marks you down.
            int shortfall = Math.Max(0, hero.Def.ExpectedQuality - item.Quality);
            need.Disappointed = shortfall > 0;
            hero.VisitRatings.Add(Math.Max(1, RatingFor(hero.Patience) - shortfall));
            hero.Patience = Math.Min(1f, hero.Patience + 0.25f);
            if (need.Type == NeedType.Healing) hero.Hp = hero.Def.MaxHp;
            string verdict = need.Disappointed ? $"made do with the {item.Name}; they hoped for better" : $"enjoyed the {item.Name}";
            Raise(GameEventType.HeroNeedMet, hero, $"{hero.Name} {verdict} (+{item.Price} gold)");
            AfterNeedMet(hero);
        }

        /// <summary>Served quickly is 5 stars, a long wait is 3.</summary>
        static int RatingFor(float patience) => patience > 0.66f ? 5 : patience > 0.33f ? 4 : 3;

        /// <summary>The town pays the hero for their loot and the loot goes into the town's stock.</summary>
        void SellLoot(Hero hero, HeroNeed need)
        {
            need.Met = true;
            int value = hero.Loot.Items.Sum(s => Content.Items.Get(s.ItemId).Price * s.Amount);
            string loot = LootText(hero);
            if (Gold < value)
            {
                hero.VisitRatings.Add(2);
                Notify($"{hero.Name} wanted to sell {loot} for {value} gold, but the town couldn't afford it.");
                return;
            }
            Gold -= value;
            hero.Gold += value;
            foreach (var stack in hero.Loot.Items.ToList())
            {
                TownStock.Add(stack.ItemId, stack.Amount);
                hero.Loot.Remove(stack.ItemId, stack.Amount);
            }
            hero.VisitRatings.Add(RatingFor(hero.Patience));
            Raise(GameEventType.HeroNeedMet, hero, $"{hero.Name} sold {loot} to the town for {value} gold");
        }

        /// <summary>Arrival needs all met: ready to fight. After-fight needs all met: off home, with a review.</summary>
        void AfterNeedMet(Hero hero)
        {
            if (!hero.AllNeedsMet)
            {
                hero.State = HeroState.Waiting;
                hero.Timer = 0f;
                Touch();
                return;
            }
            if (hero.Phase == VisitPhase.AfterFight)
            {
                LeaveTown(hero);
                return;
            }
            // An upgrade they hope for is on sale: go and get it before the fight.
            if (GearShopFor(hero).building != null)
            {
                hero.State = HeroState.Waiting;
                hero.Timer = 0f;
                Touch();
                return;
            }
            NoteMissingGear(hero);
            hero.State = HeroState.Ready;
            hero.Patience = 1f;
            Raise(GameEventType.HeroReady, hero, $"{hero.Name} is ready to fight!");
            TryBuyPotion(hero);
        }

        /// <summary>Leaves and reviews the whole visit (if anything happened worth reviewing).</summary>
        void LeaveTown(Hero hero)
        {
            var review = HeroGenerator.VisitReview(hero, rng);
            LeaveTown(hero, review?.Stars ?? 0, review?.Text);
        }

        void LeaveTown(Hero hero, int stars, string reviewText)
        {
            if (stars > 0 && reviewText != null) PostReview(new Review(hero.Name, stars, reviewText, hero.Level));
            hero.TargetBuilding = null;
            hero.State = HeroState.Leaving;
            if (!SetPath(hero, TownEntrance)) hero.State = HeroState.Gone;
            Touch();
        }

        bool SetPath(Hero hero, HexCoord destination)
        {
            hero.Path.Clear();
            hero.StepProgress = 0f;
            var path = HexPathfinder.FindPath(Map, hero.Position, destination, Walkable);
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
            var template = group.Members.FirstOrDefault(m => !m.Def.IsBoss && !m.IsRisenHero) ?? group.Members.FirstOrDefault(m => !m.Def.IsBoss);
            if (!groupDefeated && template != null)
                group.Members.Add(new EnemySpec(template.Def, $"Risen {hero.Name}", isRisenHero: true, level: template.Level));
            Raise(GameEventType.HeroDied, hero, groupDefeated
                ? $"{hero.Name} has fallen."
                : $"{hero.Name} has fallen... and rises to join {group.Name}.");
        }

        /// <summary>Heroes walk on open ground they can see (not through the mist).</summary>
        static bool Walkable(HexTile tile) => tile.IsWalkable && !tile.Fogged;

        /// <summary>The closest of some buildings to a spot (as the crow flies), or null.</summary>
        static Building NearestTo(HexCoord from, IEnumerable<Building> buildings) =>
            buildings.OrderBy(b => b.Coord.DistanceTo(from)).FirstOrDefault();

        void RemoveEnemyGroup(EnemyGroup group)
        {
            EnemyGroups.Remove(group);
            if (group.Map.TryGet(group.Coord, out var tile) && tile.Enemy == group) tile.Enemy = null;
        }

        /// <summary>Every group in an area is beaten: the mist lifts and the area is yours to build in.</summary>
        void ClearAreaAt(HexCoord coord)
        {
            var area = AreaAt(coord);
            if (area != null) area.Claimed = true;
            if (area != null) area.Scouting = ScoutStage.Mapped;
            if (area == null || area == World.Home) AreaCleared = true;
            foreach (var tile in area?.Tiles ?? Map.Tiles) tile.Fogged = false;
            Raise(GameEventType.AreaCleared, area, $"The mists clear. {area?.Name ?? "This area"} is yours!");
        }
    }
}
