using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>A saved battle deck: a name and exactly <see cref="GameSession.DeckSize"/> town cards (heroes are added per fight).</summary>
    public sealed class SavedDeck
    {
        public string Name { get; internal set; }
        public List<string> CardIds { get; } = new List<string>();
    }

    /// <summary>
    /// The town deck (Docs/REWORK.md): the cards the town owns, town points to buy more, decks you save, and guilds.
    /// Each hero class has a guild building: heroes of that class only come once it's built, and each guild level
    /// unlocks more of that class's cards for buying. A class's level 0 cards (and the general starters) are owned
    /// from the start.
    /// </summary>
    public sealed partial class GameSession
    {
        /// <summary>Town cards in a battle deck (heroes come on top).</summary>
        public const int DeckSize = 10;
        /// <summary>The class the town starts with: its heroes come even before there's a guild.</summary>
        public const string FirstClassId = "fighter";
        public const string StarterDeckName = "Starter";

        readonly Dictionary<string, int> ownedCards = new Dictionary<string, int>();
        readonly List<SavedDeck> savedDecks = new List<SavedDeck>();
        bool townDeckStarted;

        /// <summary>Spent on town cards. The town earns some each time it levels up.</summary>
        public int TownPoints { get; private set; }
        public IReadOnlyList<SavedDeck> SavedDecks
        {
            get
            {
                StartTownDeck();
                return savedDecks;
            }
        }
        /// <summary>The deck taken into the next fight.</summary>
        public string ActiveDeckName { get; private set; } = StarterDeckName;

        /// <summary>The starting collection and the Starter deck (done once, lazily, so content is in place).</summary>
        void StartTownDeck()
        {
            if (townDeckStarted) return;
            townDeckStarted = true;
            foreach (var card in Content.TownCards.All.Where(c => c.StarterCopies > 0 && c.GuildLevel == 0))
                ownedCards[card.Id] = (ownedCards.TryGetValue(card.Id, out var n) ? n : 0) + card.StarterCopies;
            if (savedDecks.Count > 0) return;
            var starter = new SavedDeck { Name = StarterDeckName };
            foreach (var card in Content.TownCards.All.Where(c => c.StarterCopies > 0 && c.GuildLevel == 0))
                for (int i = 0; i < card.StarterCopies && starter.CardIds.Count < DeckSize; i++) starter.CardIds.Add(card.Id);
            savedDecks.Add(starter);
        }

        public void AddTownPoints(int amount)
        {
            TownPoints = Math.Max(0, TownPoints + amount);
            Touch();
        }

        // ------------------------------------------------------------------ the collection

        public int Owned(string cardId)
        {
            StartTownDeck();
            return ownedCards.TryGetValue(cardId ?? string.Empty, out var n) ? n : 0;
        }

        /// <summary>Every town card the town owns at least one of.</summary>
        public IEnumerable<BattleCardDef> OwnedCards => Content.TownCards.All.Where(c => Owned(c.Id) > 0);

        /// <summary>The guild for a class, if one has been built (the highest level if there are several).</summary>
        public Building GuildFor(string classId) =>
            Buildings.Where(b => b.Def.GuildClass == classId).OrderByDescending(b => b.Level).FirstOrDefault();

        public int GuildLevel(string classId) => GuildFor(classId)?.Level ?? 0;

        /// <summary>Why a card can't be bought yet (null if it can be): its guild isn't built or high enough, or too few points.</summary>
        public string BuyProblem(BattleCardDef card)
        {
            if (card.GuildLevel <= 0) return card.StarterCopies > 0 ? "Part of the starting collection." : "Not for sale yet.";
            if (card.ClassId == null) return "General cards come with the Town Hall (coming later).";
            int level = GuildLevel(card.ClassId);
            string guild = GuildName(card.ClassId);
            if (level == 0) return $"Build the {guild} first.";
            if (level < card.GuildLevel) return $"Upgrade the {guild} to level {card.GuildLevel}.";
            if (TownPoints < card.Price) return $"Needs {card.Price} town point(s); you have {TownPoints}.";
            return null;
        }

        /// <summary>Unlocked for buying (whether or not there are points for it).</summary>
        public bool IsCardUnlocked(BattleCardDef card) =>
            card.GuildLevel > 0 && card.ClassId != null && GuildLevel(card.ClassId) >= card.GuildLevel;

        /// <summary>Buys one copy with town points. Returns why not, or null when bought.</summary>
        public string BuyCard(string cardId)
        {
            if (!Content.TownCards.TryGet(cardId, out var card)) return "No such card.";
            var problem = BuyProblem(card);
            if (problem != null) return problem;
            TownPoints -= card.Price;
            ownedCards[card.Id] = Owned(card.Id) + 1;
            Raise(GameEventType.Notice, card, $"Bought a {card.Name} card for the town deck.");
            return null;
        }

        string GuildName(string classId) =>
            Content.Buildings.All.FirstOrDefault(b => b.GuildClass == classId)?.Name ?? $"{classId} guild";

        // ------------------------------------------------------------------ decks

        /// <summary>Why a list of cards can't be a deck (null if it can): it must be exactly DeckSize cards the town owns.</summary>
        public string DeckProblem(IEnumerable<string> cardIds)
        {
            var ids = cardIds.ToList();
            if (ids.Count != DeckSize) return $"A deck has {DeckSize} cards ({ids.Count} chosen).";
            foreach (var group in ids.GroupBy(id => id))
            {
                if (!Content.TownCards.TryGet(group.Key, out var card)) return $"Unknown card {group.Key}.";
                if (group.Count() > Owned(group.Key)) return $"The town only owns {Owned(group.Key)} {card.Name}.";
            }
            return null;
        }

        /// <summary>Saves a deck under a name (replacing one with that name) and makes it the one you fight with.</summary>
        public string SaveDeck(string name, IEnumerable<string> cardIds)
        {
            StartTownDeck();
            name = (name ?? string.Empty).Trim();
            if (name.Length == 0) return "Give the deck a name.";
            var ids = cardIds.ToList();
            var problem = DeckProblem(ids);
            if (problem != null) return problem;
            var deck = savedDecks.FirstOrDefault(d => d.Name == name);
            if (deck == null) savedDecks.Add(deck = new SavedDeck { Name = name });
            deck.CardIds.Clear();
            deck.CardIds.AddRange(ids);
            ActiveDeckName = name;
            Touch();
            return null;
        }

        public bool DeleteDeck(string name)
        {
            StartTownDeck();
            if (savedDecks.Count <= 1) return false; // always keep one to fight with
            var deck = savedDecks.FirstOrDefault(d => d.Name == name);
            if (deck == null) return false;
            savedDecks.Remove(deck);
            if (ActiveDeckName == name) ActiveDeckName = savedDecks[0].Name;
            Touch();
            return true;
        }

        public bool ChooseDeck(string name)
        {
            if (SavedDecks.All(d => d.Name != name)) return false;
            ActiveDeckName = name;
            Touch();
            return true;
        }

        public SavedDeck ActiveDeck => SavedDecks.FirstOrDefault(d => d.Name == ActiveDeckName) ?? SavedDecks.FirstOrDefault();

        /// <summary>The cards the town takes into the next fight (the active deck; anything it no longer owns is left out).</summary>
        public IReadOnlyList<BattleCardDef> TownDeck
        {
            get
            {
                var deck = ActiveDeck;
                if (deck == null) return Array.Empty<BattleCardDef>();
                var counts = new Dictionary<string, int>();
                var cards = new List<BattleCardDef>();
                foreach (var id in deck.CardIds)
                {
                    counts[id] = (counts.TryGetValue(id, out var n) ? n : 0) + 1;
                    if (counts[id] <= Owned(id) && Content.TownCards.TryGet(id, out var card)) cards.Add(card);
                }
                return cards;
            }
        }

        // ------------------------------------------------------------------ guild upgrades

        /// <summary>Why a building can't be upgraded (null if it can).</summary>
        public string UpgradeProblem(Building building)
        {
            if (building.Level >= building.Def.MaxLevel) return building.Def.MaxLevel > 1 ? "Fully upgraded." : "This building has no upgrades.";
            var cost = building.Def.UpgradeCosts[building.Level - 1];
            var missing = cost.Where(c => Spendable(c.ItemId) < c.Amount).ToList();
            return missing.Count == 0 ? null : "Needs " + string.Join(" and ", missing.Select(c => $"{c.Amount} {Content.ItemName(c.ItemId)}")) + ".";
        }

        /// <summary>The next upgrade's cost, or null at the top level.</summary>
        public ItemAmount[] UpgradeCost(Building building) =>
            building.Level < building.Def.MaxLevel ? building.Def.UpgradeCosts[building.Level - 1] : null;

        public bool UpgradeBuilding(Building building)
        {
            if (UpgradeProblem(building) != null) return false;
            Pay(UpgradeCost(building));
            building.Level++;
            string unlocked = building.Def.GuildClass == null ? string.Empty
                : $" New {ClassName(building.Def.GuildClass)} cards can be bought with town points.";
            Raise(GameEventType.Notice, building, $"The {building.Def.Name} is now level {building.Level}.{unlocked}");
            return true;
        }

        string ClassName(string classId) => Content.HeroClasses.TryGet(classId, out var c) ? c.Name : classId;

        // ------------------------------------------------------------------ which heroes come

        /// <summary>
        /// Heroes of a class come once its guild is built. Until the town has any guild, the first class (Fighters) comes
        /// anyway, so the opening works (the new opening will hold them back until the Fighters Guild is built).
        /// </summary>
        public bool IsClassAttracted(HeroClassDef heroClass)
        {
            if (GuildFor(heroClass.Id) != null) return true;
            bool anyGuild = Buildings.Any(b => b.Def.GuildClass != null);
            return !anyGuild && heroClass.Id == FirstClassId;
        }
    }
}
