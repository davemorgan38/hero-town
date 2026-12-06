namespace HeroTown.Simulation
{
    public enum GameEventType
    {
        Harvested,
        BuildingCardCreated,
        BuildingPlaced,
        CraftStarted,
        CraftCompleted,
        HeroArrived,
        HeroNeedMet,
        HeroReady,
        HeroLeft,
        HeroDied,
        BattleStarted,
        BattleWon,
        BattleLost,
        BattleRetreated,
        /// <summary>The heroes ran out of cards: a soft loss, everyone alive goes home.</summary>
        BattleExhausted,
        AreaCleared,
        ReviewPosted,
        WorkerArrived,
        ScoutsSent,
        CampVisited,
        ScoutsReturned,
        EnemyGrew,
        Payday,
        /// <summary>The town reached a new level (from reviews).</summary>
        TownLevelUp,
        /// <summary>A new species of hero can now visit (subject: the SpeciesDef).</summary>
        SpeciesUnlocked,
        /// <summary>A boss was destroyed (the subject is its EnemyDef).</summary>
        BossBeaten,
        /// <summary>A warning for the player (output full, not enough resources...).</summary>
        Notice,
    }

    public sealed class GameEvent
    {
        public GameEventType Type { get; }
        public object Subject { get; }
        public string Message { get; }

        public GameEvent(GameEventType type, object subject = null, string message = null)
        {
            Type = type;
            Subject = subject;
            Message = message;
        }

        public override string ToString() => $"{Type}: {Message}";
    }
}
