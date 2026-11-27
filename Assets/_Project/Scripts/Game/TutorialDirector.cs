using System.Linq;
using HeroTown.Game.UI;
using HeroTown.Simulation;

namespace HeroTown.Game
{
    /// <summary>
    /// Scripts the opening: the bar fight vision, waking in the abandoned town, Brannoc's lemonade,
    /// and the first skeleton. Watches game events and inventory to move between steps.
    /// </summary>
    public sealed class TutorialDirector
    {
        enum Step
        {
            Intro, GetLemon, GetWood, BuildStand, PlaceStand, MakeLemonade, WaitForHero, Fight, InBattle, Failed,
            // Part two: getting the town to run itself.
            BuildHome, StaffPicker, CartLemons, BuildFarm, StaffStand, FeedWorkers, Done,
        }

        const string Narrator = "";
        const string You = "You";
        const string Brannoc = "Brannoc";

        readonly GameController game;
        GameSession Session => game.Session;
        Step step = Step.Intro;
        Hero brannoc;

        public TutorialDirector(GameController game)
        {
            this.game = game;
        }

        public void Begin()
        {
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

        /// <summary>
        /// Steps check the actual game state rather than single events, so players who do things
        /// out of order (or early) never get stuck on a stale objective.
        /// </summary>
        public void Update()
        {
            if (game.Dialogue.IsOpen) return;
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
                    if (stand.IsCrafting || stand.Output.Has(Ids.Lemonade, 1) || heroReady) GoTo(Step.WaitForHero);
                    break;
                case Step.WaitForHero:
                    if (!heroReady) break;
                    game.PointAt(null);
                    game.Dialogue.Play(new[]
                    {
                        new DialogueLine(Brannoc, "Ahhh. Now THAT is a lemonade. Right! Where's this skeleton?"),
                        new DialogueLine(Narrator, "Brannoc's needs are met, so he has joined your cards and is ready to fight."),
                        new DialogueLine(Narrator, "Ready heroes won't wait around forever, so use them before their patience runs out."),
                    }, () => GoTo(Step.Fight));
                    break;
                case Step.Fight:
                    if (Session.ActiveBattle != null) GoTo(Step.InBattle);
                    else if (Session.AreaCleared) GoTo(Step.BuildHome);
                    break;

                // Part two: each step checks the world, so doing things early or in another order is fine.
                case Step.BuildHome:
                    if (Has(Ids.WorkerHome)) GoTo(Step.StaffPicker);
                    break;
                case Step.StaffPicker:
                    if (Find(Ids.LemonPicker).Any(b => b.Workers > 0 && b.LinkedNode != null)) GoTo(Step.CartLemons);
                    break;
                case Step.CartLemons:
                    if (DeliversToTown(Ids.LemonPicker)) GoTo(Step.BuildFarm);
                    break;
                case Step.BuildFarm:
                    if (Find(Ids.SugarCaneFarm).Any(b => b.Workers > 0) && DeliversToTown(Ids.SugarCaneFarm)) GoTo(Step.StaffStand);
                    break;
                case Step.StaffStand:
                    if (stand != null && stand.Workers > 0) GoTo(Step.FeedWorkers);
                    break;
                case Step.FeedWorkers:
                    if (Find(Ids.Forager).Any(b => b.Workers > 0) && DeliversToTown(Ids.Forager)) GoTo(Step.Done);
                    break;
            }
        }

        System.Collections.Generic.IEnumerable<Building> Find(string buildingId) => Session.Buildings.Where(b => b.Def.Id == buildingId);

        bool Has(string buildingId) => Find(buildingId).Any() || Session.BuildingCards.Any(d => d.Id == buildingId);

        bool DeliversToTown(string buildingId) =>
            Find(buildingId).Any(b => b.Deliveries.Any(d => d.Destination.Def.IsTown));

        public void OnGameEvent(GameEvent e)
        {
            switch (step)
            {
                case Step.InBattle when e.Type == GameEventType.AreaCleared:
                    var review = Session.Reviews.LastOrDefault();
                    game.Dialogue.Play(new[]
                    {
                        new DialogueLine(Brannoc, "Ha! Rattled its bones good and proper. Right, I'm off. I'll leave your town a nice review."),
                        new DialogueLine(Narrator, review != null ? $"Brannoc left a {review.Stars}-star review: \"{review.Text}\"" : "Brannoc wanders off."),
                        new DialogueLine(Narrator, "The mists roll back. This area is yours! Stone and berries are revealed beyond the trees.",
                            () => game.SwitchView(GameView.Area, instant: false)),
                        new DialogueLine(Narrator, "Further out, though, the mist hides a LOT more undead. You're going to need all the help you can get."),
                    }, () => GoTo(Step.BuildHome));
                    break;
                case Step.InBattle when e.Type == GameEventType.BattleLost || e.Type == GameEventType.BattleRetreated:
                    game.Dialogue.Play(new[]
                    {
                        new DialogueLine(Narrator, e.Type == GameEventType.BattleLost
                            ? "Brannoc has fallen... and, rather rudely, gets back up as a skeleton."
                            : "Brannoc legs it, muttering about one-star reviews."),
                        new DialogueLine(Narrator, "This is the tutorial, so let's pretend that didn't happen."),
                    }, () => GoTo(Step.Failed));
                    break;
            }
        }

        bool HasStandCardOrBuilding() => Session.BuildingCards.Any(d => d.Id == Ids.LemonadeStand) || Stand() != null;

        Building Stand() => Session.Buildings.FirstOrDefault(b => b.Def.Id == Ids.LemonadeStand);

        void GoTo(Step next)
        {
            step = next;
            switch (next)
            {
                case Step.GetLemon:
                    game.Hud.SetObjective("Pick a lemon",
                        "Press Leave Town (top right, or Tab) to head out into the area, then click the Lemon Tree. You can gather any resource yourself; it takes a moment.");
                    game.PointAt(Session.Nodes.First(n => n.Def.Id == Ids.LemonTree));
                    break;
                case Step.GetWood:
                    game.Hud.SetObjective("Gather 3 wood", "Click the oak trees to collect wood for a lemonade stand.");
                    game.PointAt(Session.Nodes.First(n => n.Def.Id == Ids.OakTree && !n.Map.Get(n.Coord).Fogged));
                    break;
                case Step.BuildStand:
                    game.Hud.SetObjective("Build a Lemonade Stand", "Click Build in your card tray (bottom left) and build a Lemonade Stand.");
                    game.PointAt(null);
                    break;
                case Step.PlaceStand:
                    game.Hud.SetObjective("Place the stand", "Head back into town (Enter Town, or click the town in the middle of the area) and drag the Lemonade Stand card onto an empty tile.");
                    break;
                case Step.MakeLemonade:
                    game.Hud.SetObjective("Make lemonade", "Click the Lemonade Stand and make a Lemonade from your lemon and sugar cane.");
                    game.PointAt(Stand());
                    break;
                case Step.WaitForHero:
                    game.Hud.SetObjective("Quench a hero's thirst", "When the lemonade is ready, Brannoc will walk over and drink it. Heroes pay for what they use.");
                    game.PointAt(brannoc);
                    break;
                case Step.Fight:
                    game.Hud.SetObjective("Fight the skeleton", "Leave town and click the skeleton at the edge of the mist. Choose Brannoc and fight!");
                    game.PointAt(Session.EnemyGroups.FirstOrDefault(g => g.Map == Session.AreaMap));
                    break;
                case Step.InBattle:
                    game.Hud.SetObjective("Defeat the skeleton", "Play cards to boost Brannoc, then End Round.");
                    game.PointAt(null);
                    break;
                case Step.BuildHome:
                    game.Hud.SetObjective("Get some workers",
                        "Nobody can run a town alone. Worker Homes are built from stone, and the mist has uncovered some: gather stone from the outcrops, then Build a Worker Home and place it in town. It houses 8 workers, who move in one every half game hour.");
                    game.PointAt(Session.Nodes.FirstOrDefault(n => n.Def.Id == Ids.StoneOutcrop));
                    Session.HeroArrivalsEnabled = true; // word of Brannoc's review gets around: visitors start arriving
                    break;
                case Step.StaffPicker:
                    game.Hud.SetObjective("Automate lemons",
                        "Build a Lemon Picker's Hut next to the Lemon Tree (or link them with a path), then click it and give it a worker.");
                    game.PointAt(Session.Nodes.First(n => n.Def.Id == Ids.LemonTree));
                    break;
                case Step.CartLemons:
                    game.Hud.SetObjective("Lay some paths",
                        "Press Paths (or R) and drag across tiles to link the hut to the town. Then click the hut and send a carter to the town. Longer paths mean slower deliveries.");
                    game.PointAt(null);
                    break;
                case Step.BuildFarm:
                    game.Hud.SetObjective("Grow sugar cane",
                        "Farms only grow on fertile land: the dark, furrowed tiles. Build a Sugar Cane Farm there, give it a worker, and send a carter to the town.");
                    break;
                case Step.StaffStand:
                    game.Hud.SetObjective("Lemonade on tap",
                        "Give the Lemonade Stand a worker. It will make lemonade by itself from the lemons and sugar cane in the town.");
                    game.PointAt(Stand());
                    break;
                case Step.FeedWorkers:
                    game.Hud.SetObjective("Feed your workers",
                        "Workers eat from the town every payday and leave if they go hungry twice. Build a Forager's Hut by the Berry Bush and cart berries home to the town.");
                    game.PointAt(Session.Nodes.FirstOrDefault(n => n.Def.Id == Ids.BerryBush));
                    break;
                case Step.Done:
                    game.PointAt(null);
                    game.Hud.SetObjective("Your town runs itself!",
                        "Lemons and sugar cane flow home, the stand makes lemonade, and berries feed your workers. Heroes now visit on their own: feed them, then open the World Map (M) to scout and fight beyond the mist. Claim areas to reach new resources.");
                    break;
                case Step.Failed:
                    game.Hud.SetObjective("Try again", "Restarting the opening...");
                    game.Restart();
                    break;
            }
        }
    }
}
