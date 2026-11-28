using HeroTown.Game.UI;

namespace HeroTown.Game
{
    /// <summary>Story cutscenes outside the tutorial's own lines.</summary>
    public static class StoryScenes
    {
        const string Narrator = "";
        const string You = "You";
        const string Marta = "Old Marta";
        const string Pip = "Pip";

        /// <summary>The shanty camp: former townsfolk who fled the undead agree to come home and work.</summary>
        public static DialogueLine[] Camp() => new[]
        {
            new DialogueLine(Narrator, "Among the tents, a handful of weary faces peer out at you."),
            new DialogueLine(Marta, "Well I never. Somebody actually cleared out those bones."),
            new DialogueLine(You, "Who are you all?"),
            new DialogueLine(Marta, "We're what's left of Hero Town. Bakers, builders, carters, and one very bad juggler. When the undead came, we ran."),
            new DialogueLine(Pip, "I'm the juggler. I'm not bad. I'm out of practice. There's a difference."),
            new DialogueLine(You, "I'm rebuilding the town. Heroes are already coming back."),
            new DialogueLine(Marta, "Then we'll come home. Put a roof over our heads and we'll work for you."),
            new DialogueLine(Marta, "Stone roofs, mind. We've had quite enough of tents."),
            new DialogueLine(Narrator, "Workers unlocked! Build a Worker Home in town so the townsfolk have somewhere to live."),
        };
    }
}
