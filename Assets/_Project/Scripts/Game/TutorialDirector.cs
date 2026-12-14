using System;
using System.Collections.Generic;
using System.Linq;
using HeroTown.Game.UI;
using HeroTown.Simulation;
using static HeroTown.Game.UI.ChecklistItem;

namespace HeroTown.Game
{
    /// <summary>
    /// Scripts the opening and early game. Every step shows a checklist that follows the game as it happens
    /// (with progress bars for counts), and steps check the actual game state, so doing things early or in
    /// another order never leaves a stale objective.
    ///
    /// The story: the bar-fight vision, waking in the abandoned town, Brannoc's lemonade and the first skeleton;
    /// then serving heroes by hand and clearing the area next door, where a shanty camp of former townsfolk
    /// agree to come home and work; then automating the town with them.
    /// </summary>
    public sealed class TutorialDirector
    {
        enum Step
        {
            Intro, GetLemon, GetWood, BuildStand, PlaceStand, MakeLemonade, Fight, InBattle, Failed,
            // Serving heroes by hand, and the area next door.
            ServeTwo, ClearFirst, ServeThree, ClearLast, FindCamp,
            // With workers: getting the town to run itself.
            BuildHome, StaffPicker, CartLemons, BuildFarm, StaffStand, FeedWorkers, StaffFruitStall, ScoutWorld, Done,
        }

        const string Narrator = "";
        const string You = "You";
        const string Brannoc = "Brannoc";

        readonly GameController game;
        GameSession Session => game.Session;
        Area StoryArea => Session.World.StoryArea;
        Step step = Step.Intro;
        Hero brannoc;

        // Progress within the current step.
        readonly HashSet<Hero> servedThisStep = new HashSet<Hero>();
        bool openedWorldMap;
        bool openedStoryArea;

        public TutorialDirector(GameController game)
        {
            this.game = game;
        }

        public void Begin()
        {
            // Until the townsfolk come home you serve heroes by hand, and only the area next door is shown.
            Session.WorkersUnlocked = false;
            Session.World.Spotlight = StoryArea;

            game.Dialogue.Play(new[]
            {
                new DialogueLine(Narrator, "The Rusty Flagon tavern. Some time ago."),
                new DialogueLine(You, "You there! Legendary hero! I challenge you to a duel!"),
                new DialogueLine("Legendary Hero (Lv 20)", "...Are you sure? You appear to be level zero."),
                new DialogueLine(Narrator, "Your deck contains one card. It is called Punch. It does 1 damage."),
                new DialogueLine(Narrator, "You play Punch. The Legendary Hero takes 1 damage."),
                new DialogueLine(Narrator, "The Legendary Hero plays literally anything."),
                new DialogueLine(Narrator, "GAME OVER."),
            }, WakeUp, cutsceneBackdrop: true);
        }

        void WakeUp()
        {
            game.Dialogue.Play(new[]
            {
                new DialogueLine(Narrator, "You wake up in a town. It is abandoned, overgrown, and smells faintly of skeleton."),
                new DialogueLine(Narrator, "A passing adventurer wanders in.", () => brannoc = Session.SpawnHero(Ids.Brannoc)),
                new DialogueLine(Brannoc, "Ho there, stranger! Is that a skeleton shambling about past the trees?"),
                new DialogueLine(You, "Looks like it. Could you deal with it? You look like a proper hero."),
                new DialogueLine(Brannoc, "Level 1 and proud of it! I'd love to help, but I'm parched. I couldn't fight a damp cloth like this."),
                new DialogueLine(Brannoc, "Make me a lemonade? I've got some sugar cane, and I spotted a lemon tree back there."),
                new DialogueLine(You, "There is an undead skeleton right over there, and you want... lemonade."),
                new DialogueLine(Brannoc, "Hydration is very important in the hero business."),
                new DialogueLine(Narrator, "Brannoc hands you 2 Sugar Cane.", () => Session.PlayerInventory.Add(Ids.SugarCane, 2)),
            }, () => GoTo(Step.GetLemon));
        }

        /// <summary>The step it's on, for saving.</summary>
        public string StepName => step.ToString();

        /// <summary>Carries on from a saved step (the session already holds everything the earlier steps did).</summary>
        public void Resume(string stepName)
        {
            if (!System.Enum.TryParse(stepName, out Step saved) || saved == Step.Intro || saved == Step.Failed)
            {
                Begin(); // saved before it really started: just play it from the top
                return;
            }
            if (saved == Step.InBattle) saved = Step.Fight; // a fight can't be saved half-way, so it's back to picking one
            brannoc = Session.Heroes.Concat(Session.DepartedHeroes).FirstOrDefault(h => h.Def.Id == Ids.Brannoc);
            GoTo(saved);
        }

        // ------------------------------------------------------------------ hooks from the game

        /// <summary>True while the objective lists what each waiting hero wants (so the game skips its own tips).</summary>
        public bool ListsHeroTasks => step == Step.ServeTwo || step == Step.ServeThree;

        /// <summary>
        /// Advice for Brannoc's first fight, worked out from what the skeleton is about to do and what's left in
        /// his hand: defend against an attack, go all out while it guards, heal when he's hurt.
        /// </summary>
        static string CoachFirstFight(Battle b)
        {
            var hero = b.Heroes.FirstOrDefault(h => h.Alive);
            var skeleton = b.Enemies.FirstOrDefault(e => e.Alive);
            if (hero == null || skeleton == null) return null;
            bool Has(string id) => b.Hand.Any(c => c.Def.Id == id && b.CanPlay(c));
            var intent = b.IntentOf(skeleton);
            bool attacking = intent.Kind == EnemyMoveKind.Attack && skeleton.StatusOf(StatusType.Stun) == 0;

            if (b.Energy == 0 || !b.Hand.Any(b.CanPlay))
                return attacking && hero.Block > 0
                    ? $"Brannoc will block {hero.Block} of the skeleton's hit. Press Fight! to play out the round."
                    : "Out of energy. Press Fight! to play out the round.";
            if (attacking && hero.Block == 0 && Has("shield_up"))
                return $"The red label says the skeleton will hit Brannoc for {intent.Range}. Defend first: play Shield Up to block 5 of it.";
            if (attacking && hero.Hp <= hero.MaxHp / 2 && Has("second_wind"))
                return "Brannoc is hurt. Second Wind heals him for 4.";
            if (Has("shield_bash"))
                return attacking
                    ? "Now hit back. Shield Bash is a Blunt hit, and skeletons crumble to Blunt (50% more damage). It blocks a little too."
                    : "The skeleton is raising its shield instead of attacking, so there's nothing to block this round. All-out attack! Start with Shield Bash: skeletons crumble to Blunt.";
            if (Has("power_strike"))
                return "Spend what's left on Power Strike. Blades only do half to skeletons, but it all adds up. Then press Fight!";
            return "You still have energy left: play another card, or press Fight! to play out the round.";
        }

        public void OnAreaOpened(Area area)
        {
            if (area == StoryArea) openedStoryArea = true;
        }

        public void OnGameEvent(GameEvent e)
        {
            if (e.Type == GameEventType.HeroReady && e.Subject is Hero ready && ready != brannoc) servedThisStep.Add(ready);

            switch (step)
            {
                case Step.Fight when e.Type == GameEventType.BattleStarted && e.Subject is Battle firstFight:
                    // Brannoc's fight is a lesson, not a gamble: he can be knocked down to 1 HP but never falls.
                    firstFight.HeroesCannotFall = true;
                    firstFight.UsesStamina = false; // resting and lost cards come later; this fight is about blocking and hitting back
                    break;
                case Step.InBattle when e.Type == GameEventType.AreaCleared:
                    var review = Session.Reviews.LastOrDefault();
                    game.Dialogue.Play(new[]
                    {
                        new DialogueLine(Brannoc, "Ha! Rattled its bones good and proper. Right, I'm off. I'll leave your town a nice review."),
                        new DialogueLine(Narrator, review != null ? $"Brannoc left a {review.Stars}-star review: \"{review.Text}\"" : "Brannoc wanders off."),
                        new DialogueLine(Narrator, "The mists roll back around the town. Berry bushes and more trees are revealed beyond.",
                            () => game.SwitchView(GameView.Area, instant: false)),
                        new DialogueLine(Narrator, "Word of Brannoc's review gets around. More heroes will come, and you'll have to look after them yourself for now."),
                    }, () => GoTo(Step.ServeTwo));
                    break;
                case Step.InBattle when e.Type == GameEventType.BattleLost || e.Type == GameEventType.BattleRetreated || e.Type == GameEventType.BattleExhausted:
                    game.Dialogue.Play(new[]
                    {
                        new DialogueLine(Narrator, e.Type == GameEventType.BattleLost
                            ? "Brannoc has fallen... and, rather rudely, gets back up as a skeleton."
                            : "Brannoc legs it, muttering about one-star reviews."),
                        new DialogueLine(Narrator, "This is the tutorial, so let's pretend that didn't happen."),
                    }, () => GoTo(Step.Failed));
                    break;
                case Step.FindCamp when e.Type == GameEventType.CampVisited:
                    GoTo(Step.BuildHome);
                    break;
            }
        }

        // ------------------------------------------------------------------ step checks

        public void Update()
        {
            if (game.Dialogue.IsOpen) return;
            if (game.CurrentView == GameView.World) openedWorldMap = true;

            var inv = Session.PlayerInventory;
            var stand = Stand();
            bool heroReady = brannoc != null && brannoc.State == HeroState.Ready;
            switch (step)
            {
                case Step.GetLemon:
                    if (inv.Count(Ids.Lemon) >= 1 || HasStandCardOrBuilding()) GoTo(Step.GetWood);
                    break;
                case Step.GetWood:
                    if (inv.Count(Ids.Wood) >= 3 || HasStandCardOrBuilding()) GoTo(Step.BuildStand);
                    break;
                case Step.BuildStand:
                    if (HasStandCardOrBuilding()) GoTo(Step.PlaceStand);
                    break;
                case Step.PlaceStand:
                    if (stand != null) GoTo(Step.MakeLemonade);
                    break;
                case Step.MakeLemonade:
                    // No separate "wait for Brannoc" task: he walks over by himself, then the story moves on.
                    if (!heroReady) break;
                    game.PointAt(null);
                    game.Dialogue.Play(new[]
                    {
                        new DialogueLine(Brannoc, "Ahhh. Now THAT is a lemonade. Right! Where's this skeleton?"),
                        new DialogueLine(Narrator, "Brannoc's needs are met. The hero list on the right now shows him as Ready to fight."),
                        new DialogueLine(Narrator, "Ready heroes won't wait around forever, so use them before their patience runs out."),
                    }, () => GoTo(Step.Fight));
                    break;
                case Step.Fight:
                    UI.BattleView.Coach = CoachFirstFight;
                    if (Session.ActiveBattle != null) GoTo(Step.InBattle);
                    else if (Session.AreaCleared) GoTo(Step.ServeTwo);
                    break;

                case Step.ServeTwo:
                    UI.BattleView.Coach = null;
                    if (servedThisStep.Count >= 2) GoTo(Step.ClearFirst);
                    break;
                case Step.ClearFirst:
                    PointAtStoryArea();
                    if (Session.GroupsIn(StoryArea).Count() <= 1)
                        game.Dialogue.Play(new[]
                        {
                            new DialogueLine(Narrator, "One down. There's another group of undead out there, and more heroes are on their way."),
                        }, () => GoTo(Step.ServeThree));
                    break;
                case Step.ServeThree:
                    if (servedThisStep.Count >= 3) GoTo(Step.ClearLast);
                    break;
                case Step.ClearLast:
                    PointAtStoryArea();
                    if (StoryArea.Claimed)
                        game.Dialogue.Play(new[]
                        {
                            new DialogueLine(Narrator, "The mist lifts from the fields. In the middle sits a ramshackle camp, and something is moving between the tents."),
                        }, () => GoTo(Step.FindCamp));
                    break;
                case Step.FindCamp:
                    if (Session.CampVisited) GoTo(Step.BuildHome);
                    else PointAtCamp();
                    break;

                case Step.BuildHome:
                    if (Find(Ids.WorkerHome).Any()) GoTo(Step.StaffPicker);
                    break;
                case Step.StaffPicker:
                    if (Find(Ids.LemonPicker).Any(b => b.Workers > 0 && b.LinkedNode != null)) GoTo(Step.CartLemons);
                    break;
                case Step.CartLemons:
                    if (Session.CarriedHome(Ids.Lemon) > 0) GoTo(Step.BuildFarm);
                    break;
                case Step.BuildFarm:
                    if (Find(Ids.SugarCaneFarm).Any(b => b.Workers > 0) && Session.CarriedHome(Ids.SugarCane) > 0) GoTo(Step.StaffStand);
                    break;
                case Step.StaffStand:
                    if (stand != null && stand.Workers > 0) GoTo(Step.FeedWorkers);
                    break;
                case Step.FeedWorkers:
                    if (Find(Ids.Forager).Any(b => b.Workers > 0) && Session.CarriedHome(Ids.Berries) > 0) GoTo(Step.StaffFruitStall);
                    break;
                case Step.StaffFruitStall:
                    if (Find(Ids.FruitStall).Any(b => b.Workers > 0)) GoTo(Step.ScoutWorld);
                    break;
                case Step.ScoutWorld:
                    if (Session.ScoutTrips.Any() || Session.World.Areas.Any(a => a.ScoutTrips > 0)) GoTo(Step.Done);
                    break;
            }
        }

        /// <summary>On the world map, point at the story area; inside it, at the next group to fight.</summary>
        void PointAtStoryArea()
        {
            if (game.CurrentView == GameView.World) game.PointAt(StoryArea);
            else if (game.CurrentView == GameView.Area && game.CurrentArea == StoryArea) game.PointAt(Session.NextGroup(StoryArea));
            else game.PointAt(null);
        }

        void PointAtCamp()
        {
            var camp = Find(Ids.ShantyCamp).FirstOrDefault();
            if (game.CurrentView == GameView.World) game.PointAt(StoryArea);
            else if (game.CurrentView == GameView.Area && game.CurrentArea == StoryArea) game.PointAt(camp);
            else game.PointAt(null);
        }

        // ------------------------------------------------------------------ helpers

        IEnumerable<Building> Find(string buildingId) => Session.Buildings.Where(b => b.Def.Id == buildingId);

        bool HasCard(string buildingId) => Session.BuildingCards.Any(d => d.Id == buildingId);


        bool HasStandCardOrBuilding() => HasCard(Ids.LemonadeStand) || Stand() != null;

        Building Stand() => Session.Buildings.FirstOrDefault(b => b.Def.Id == Ids.LemonadeStand);

        string Name(string itemId) => Session.Content.ItemName(itemId);

        /// <summary>
        /// A "gather" line with a progress bar. Once the step it feeds into is done (<paramref name="locked"/>),
        /// it stays ticked even though using the items brought the count back down.
        /// </summary>
        ChecklistItem Gather(string label, string itemId, int amount, bool locked, int indent = 0) =>
            locked
                ? new ChecklistItem { Label = label, Have = amount, Need = amount, Done = true, Indent = indent }
                : Count(label, Session.Spendable(itemId), amount, indent);

        /// <summary>Checklist lines for a building: gather what it costs, make the card, then place it.</summary>
        IEnumerable<ChecklistItem> BuildAndPlace(string buildingId, string where, int indent = 0)
        {
            var def = Session.Content.Buildings.Get(buildingId);
            bool placed = Find(buildingId).Any();
            bool carded = placed || HasCard(buildingId);
            foreach (var cost in def.Cost)
                yield return Gather($"Gather {Name(cost.ItemId)}", cost.ItemId, cost.Amount, carded, indent);
            yield return Task($"Build a {def.Name} (Build button)", carded, indent);
            yield return Task($"Place it {where}", placed, indent);
        }

        /// <summary>
        /// For each hero waiting in town, what they want and how to make it by hand: which building,
        /// which ingredients (with progress bars), and the final "make it" step.
        /// </summary>
        IEnumerable<ChecklistItem> HeroTasks()
        {
            var waiting = Session.Heroes
                .Where(h => h != brannoc && h.Phase == VisitPhase.Arrival && !h.IsAway && h.State != HeroState.Leaving
                            && h.State != HeroState.Ready && h.Needs.Any(n => !n.Met))
                .ToList();
            if (waiting.Count == 0)
            {
                yield return Task("Wait for a hero to arrive at the gate", false, 1);
                yield break;
            }

            var buildingsListed = new HashSet<string>(); // two hungry heroes share one Fruit Stall: list building it once
            foreach (var hero in waiting)
            {
                var unmet = hero.Needs.Where(n => !n.Met).ToList();
                yield return Heading($"{hero.Name} wants {string.Join(" and ", unmet.Select(n => HeroNeed.Describe(n.Type)))}", false, 1);
                foreach (var need in unmet)
                {
                    var plan = ServiceHints.Plan(Session, need.Type);
                    if (plan == null)
                    {
                        yield return Task("Nothing in town can provide this yet", false, 2);
                        continue;
                    }
                    var building = Find(plan.Building.Id).FirstOrDefault();
                    if (building == null && buildingsListed.Add(plan.Building.Id))
                        foreach (var line in BuildAndPlace(plan.Building.Id, "in town", 2)) yield return line;
                    bool made = building != null && (building.IsCrafting || Session.BestItemFor(building, need.Type) != null);
                    foreach (var input in plan.Recipe.Inputs)
                        foreach (var line in GatherSteps(input.ItemId, input.Amount, made, 2, buildingsListed)) yield return line;
                    yield return Task($"Right-click the {plan.Building.Name} to make {Name(plan.Recipe.Output.ItemId)}", made, 2);
                }
            }
        }

        /// <summary>
        /// A "gather" line that says where it comes from: right-click a node, or a simple building you work by
        /// hand (sugar cane from a farm). If that building isn't built yet, the steps to build it come first.
        /// </summary>
        IEnumerable<ChecklistItem> GatherSteps(string itemId, int amount, bool made, int indent, HashSet<string> buildingsListed)
        {
            var content = Session.Content;
            string hint = string.Empty;
            var node = content.Nodes.All.FirstOrDefault(n => n.YieldItemId == itemId);
            if (node != null)
            {
                hint = $" (right-click a {node.Name})";
            }
            else
            {
                var maker = content.Buildings.All.FirstOrDefault(b => b.HandWorkable && b.Placement == MapKind.Area && b.AutoRecipeId != null
                                                                      && content.Recipes.Get(b.AutoRecipeId).Output.ItemId == itemId);
                if (maker != null)
                {
                    hint = $" (right-click the {maker.Name})";
                    bool needed = !made && Session.Spendable(itemId) < amount;
                    if (needed && !Find(maker.Id).Any() && buildingsListed.Add(maker.Id))
                    {
                        string where = maker.RequiredTerrain != null ? $"on {maker.RequiredTerrain.Value.ToString().ToLowerInvariant()} land" : "out in the area";
                        foreach (var line in BuildAndPlace(maker.Id, where, indent)) yield return line;
                    }
                }
            }
            yield return Gather($"Gather {Name(itemId)}{hint}", itemId, amount, made, indent);
        }

        // ------------------------------------------------------------------ steps

        void GoTo(Step next)
        {
            step = next;
            servedThisStep.Clear();
            openedWorldMap = false;
            openedStoryArea = false;
            var hud = game.Hud;
            switch (next)
            {
                case Step.GetLemon:
                    hud.SetObjective("Pick a lemon",
                        "Press Leave Town (top right, or Tab), then right-click the Lemon Tree. You can gather any resource yourself with a right-click; it takes a moment.",
                        () => new[] { Count("Pick a lemon", Session.PlayerInventory.Count(Ids.Lemon), 1) });
                    game.PointAt(Session.Nodes.First(n => n.Def.Id == Ids.LemonTree));
                    break;
                case Step.GetWood:
                    hud.SetObjective("Gather wood", "Right-click the oak trees to collect wood for a lemonade stand.",
                        () => new[] { Count("Gather wood", Session.PlayerInventory.Count(Ids.Wood), 3) });
                    game.PointAt(Session.Nodes.First(n => n.Def.Id == Ids.OakTree && !n.Map.Get(n.Coord).Fogged));
                    break;
                case Step.BuildStand:
                    hud.SetObjective("Build a Lemonade Stand", "Town buildings show in the Build menu while you're in town. Go in, then click Build in your card tray (bottom left).",
                        () => new[]
                        {
                            Task("Go into town (Enter Town, or click the town)", game.CurrentView == GameView.Town || HasStandCardOrBuilding()),
                            Task("Click Build and make a Lemonade Stand", HasStandCardOrBuilding()),
                        });
                    game.PointAt(Session.Buildings.FirstOrDefault(b => b.Def.IsTown));
                    break;
                case Step.PlaceStand:
                    hud.SetObjective("Place the stand", "Drag the Lemonade Stand card from your tray onto an empty tile in town. It shows as a blueprint: turn it with Q / E if you like, then left-click to build it.",
                        () => new[]
                        {
                            Task("Go into town", game.CurrentView == GameView.Town || Stand() != null),
                            Task("Drag the Lemonade Stand card onto a tile, then click to build it", Stand() != null),
                        });
                    game.PointAt(null);
                    break;
                case Step.MakeLemonade:
                    hud.SetObjective("Make lemonade", "Right-click the Lemonade Stand to make a Lemonade (left-click it to manage it). Brannoc will walk over and drink it; heroes pay for what they use.",
                        () =>
                        {
                            bool made = Stand() != null && (Stand().IsCrafting || Stand().Output.Has(Ids.Lemonade, 1)) || (brannoc != null && brannoc.AllNeedsMet);
                            return new[]
                            {
                                Gather("Lemon", Ids.Lemon, 1, made),
                                Gather("Sugar Cane", Ids.SugarCane, 1, made),
                                Task("Right-click the stand to make a Lemonade", made),
                            };
                        });
                    game.PointAt(Stand());
                    break;
                case Step.Fight:
                    hud.SetObjective("Fight the skeleton", "Leave town and click the skeleton at the edge of the mist.",
                        () => new[]
                        {
                            Task("Leave town", game.CurrentView != GameView.Town || Session.ActiveBattle != null),
                            Task("Click the skeleton, choose Brannoc and fight", Session.ActiveBattle != null),
                        });
                    game.PointAt(Session.EnemyGroups.FirstOrDefault(g => g.Map == Session.AreaMap));
                    break;
                case Step.InBattle:
                    hud.SetObjective("Defeat the skeleton", "Play cards, then press Fight! to play out the round.",
                        () => new[] { Task("Win the fight", Session.AreaCleared) });
                    game.PointAt(null);
                    break;

                case Step.ServeTwo:
                    Session.HeroArrivalsEnabled = true;
                    hud.SetObjective("Meet the needs of 2 heroes",
                        "Heroes arrive at the gate wanting things. With no workers yet, you'll have to make it all yourself.",
                        () => new[] { Count("Heroes looked after", servedThisStep.Count, 2) }.Concat(HeroTasks()));
                    game.PointAt(null);
                    break;
                case Step.ClearFirst:
                    hud.SetObjective("Clear the surrounding area", "Ready heroes can fight. Take them beyond the mist.",
                        () => new[]
                        {
                            Task("Open the World Map (M)", openedWorldMap || openedStoryArea),
                            Task($"Click {StoryArea.Name}, shown on the map", openedStoryArea),
                            Task("Fight the undead there", Session.GroupsIn(StoryArea).Count() <= 1),
                        });
                    break;
                case Step.ServeThree:
                    hud.SetObjective("Meet the needs of 3 heroes", "More heroes have heard about your town. Look after them by hand again.",
                        () => new[] { Count("Heroes looked after", servedThisStep.Count, 3) }.Concat(HeroTasks()));
                    game.PointAt(null);
                    break;
                case Step.ClearLast:
                    hud.SetObjective("Clear the area", $"One group of undead is left in {StoryArea.Name}.",
                        () => new[] { Task("Fight the last group", StoryArea.Claimed) });
                    break;
                case Step.FindCamp:
                    hud.SetObjective("A mysterious camp", $"Something is moving in the middle of {StoryArea.Name}.",
                        () => new[]
                        {
                            Task($"Go to {StoryArea.Name}", game.CurrentView == GameView.Area && game.CurrentArea == StoryArea),
                            Task("Click the mysterious location (the ?)", Session.CampVisited),
                        });
                    break;

                case Step.BuildHome:
                    Session.World.Spotlight = null; // the wider world opens up
                    hud.SetObjective("Give the townsfolk a home",
                        "Worker Homes are built from stone, from the old quarry in The Shanty Fields. Each houses 8 workers, who move in one every half game hour.",
                        () => BuildAndPlace(Ids.WorkerHome, "in town")); // its wood and stone lines come from the building's cost
                    game.PointAt(Session.Nodes.FirstOrDefault(n => n.Def.Id == Ids.StoneOutcrop && !n.Map.Get(n.Coord).Fogged));
                    break;
                case Step.StaffPicker:
                    hud.SetObjective("Automate lemons", "A Lemon Picker's Hut gathers lemons on its own once it has a worker.",
                        () => BuildAndPlace(Ids.LemonPicker, "next to the Lemon Tree (or link them with a path)").Concat(new[]
                        {
                            Task("Connect it to the Lemon Tree", Find(Ids.LemonPicker).Any(b => b.LinkedNode != null)),
                            Task("Click it and give it a worker", Find(Ids.LemonPicker).Any(b => b.Workers > 0)),
                        }));
                    game.PointAt(Session.Nodes.First(n => n.Def.Id == Ids.LemonTree));
                    break;
                case Step.CartLemons:
                    hud.SetObjective("Carry the lemons home",
                        "Workers without a job carry goods: the nearest free one fetches whatever is piling up. Paths make them much quicker.",
                        () => new[]
                        {
                            Task("Keep a worker free to carry", Session.FreeWorkers > 0 || Session.CarriedHome(Ids.Lemon) > 0),
                            Task("Wait for a carrier to bring lemons home", Session.CarriedHome(Ids.Lemon) > 0),
                        });
                    game.PointAt(null);
                    break;
                case Step.BuildFarm:
                    hud.SetObjective("Grow sugar cane", "Farms only grow on fertile land: the dark, furrowed tiles.",
                        () => BuildAndPlace(Ids.SugarCaneFarm, "on fertile land").Concat(new[]
                        {
                            Task("Give it a worker", Find(Ids.SugarCaneFarm).Any(b => b.Workers > 0)),
                            Task("Wait for a carrier to bring sugar cane home", Session.CarriedHome(Ids.SugarCane) > 0),
                        }));
                    break;
                case Step.StaffStand:
                    hud.SetObjective("Lemonade on tap", "With a worker the stand makes lemonade by itself from the town's stock.",
                        () => new[] { Task("Give the Lemonade Stand a worker", Stand() != null && Stand().Workers > 0) });
                    game.PointAt(Stand());
                    break;
                case Step.FeedWorkers:
                    hud.SetObjective("Feed your workers", "Workers eat from the town every payday and leave if they go hungry twice.",
                        () => BuildAndPlace(Ids.Forager, "by the Berry Bush").Concat(new[]
                        {
                            Task("Give it a worker", Find(Ids.Forager).Any(b => b.Workers > 0)),
                            Task("Wait for a carrier to bring berries home", Session.CarriedHome(Ids.Berries) > 0),
                        }));
                    game.PointAt(Session.Nodes.FirstOrDefault(n => n.Def.Id == Ids.BerryBush));
                    break;
                case Step.StaffFruitStall:
                    hud.SetObjective("Berry bowls on tap",
                        "With a worker, the Fruit Stall serves berry bowls by itself from the berries your foragers bring home.",
                        () => (Find(Ids.FruitStall).Any() ? Enumerable.Empty<ChecklistItem>() : BuildAndPlace(Ids.FruitStall, "in town"))
                            .Concat(new[] { Task("Give the Fruit Stall a worker", Find(Ids.FruitStall).Any(b => b.Workers > 0)) }));
                    game.PointAt(Find(Ids.FruitStall).FirstOrDefault());
                    break;
                case Step.ScoutWorld:
                    hud.SetObjective("Scout the wider world",
                        "Beyond your land, heroes can only fight the undead your scouts have found. Scouts are workers at the Ranger's Lodge; each trip takes some food from the town and learns more about an area.",
                        () => (Find(Ids.RangersLodge).Any() ? Enumerable.Empty<ChecklistItem>() : BuildAndPlace(Ids.RangersLodge, "in town"))
                            .Concat(new[]
                            {
                                Task("Give the Ranger's Lodge a worker", Session.Scouts > 0),
                                Task("Open the World Map (M), click an area next to your land and send a scout", Session.ScoutTrips.Any() || Session.World.Areas.Any(a => a.ScoutTrips > 0)),
                            }));
                    game.PointAt(Find(Ids.RangersLodge).FirstOrDefault());
                    break;
                case Step.Done:
                    game.PointAt(null);
                    Session.EarlyArrivals = false; // from here on heroes come at the steady, review-driven pace
                    hud.SetObjective("Your town runs itself!",
                        "Heroes now come at their own pace: more good reviews bring more of them. Scout the areas beyond the mist, fight what your scouts find, and claim areas to reach new resources.");
                    break;
                case Step.Failed:
                    hud.SetObjective("Try again", "Restarting the opening...");
                    game.Restart();
                    break;
            }
        }
    }
}
