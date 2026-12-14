using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using UnityEngine.UIElements;
using static HeroTown.Game.UI.UiKit;

namespace HeroTown.Game.UI
{
    /// <summary>
    /// The town deck: the cards the town owns (and the guild cards it can buy with town points) on the left, and the
    /// deck being built on the right. Click a card to put a copy in the deck, click it in the deck to take it out.
    /// Saving a deck makes it the one you fight with.
    /// </summary>
    public sealed class TownDeckPanel
    {
        readonly GameSession session;
        readonly ModalHost modal;
        readonly List<string> editing = new List<string>();
        readonly Label points = Text("", "unit__name");
        readonly Label guilds = Text("", "subtle");
        readonly VisualElement collection = El("td__grid");
        readonly VisualElement shop = El("td__grid");
        readonly VisualElement deckList = El("td__deck-list");
        readonly Label deckCount = Text("", "party__heading");
        readonly Label problem = Text("", "missing");
        readonly VisualElement savedRow = El("td__saved");
        readonly TextField nameField = new TextField();

        public static TownDeckPanel Current { get; private set; }

        public static TownDeckPanel Open(ModalHost modal, GameSession session) => new TownDeckPanel(modal, session);

        TownDeckPanel(ModalHost modal, GameSession session)
        {
            this.session = session;
            this.modal = modal;
            Current = this;
            Load(session.ActiveDeck);
            nameField.AddToClassList("save-name");

            var left = new ScrollView();
            left.AddToClassList("td__left");
            left.Add(Text("The town's cards: click one to add it to the deck", "party__heading"));
            left.Add(collection);
            left.Add(Text("Guild cards: buy copies with town points", "party__heading"));
            left.Add(shop);

            var right = El("td__right",
                Text("Saved decks", "party__heading"), savedRow,
                deckCount, deckList,
                El("row td__name-row", Text("Name", "subtle"), nameField),
                problem,
                El("row",
                    Btn("Save deck", Save, "btn"),
                    Btn("Clear", () => { editing.Clear(); Rebuild(); }, "btn btn--secondary")));

            var frame = ModalHost.Frame("Town Deck", modal.Close,
                El("row td__info", points, guilds),
                El("td__body", left, right));
            frame.AddToClassList("td");
            modal.Open(frame, null, () => { if (Current == this) Current = null; });
            Rebuild();
        }

        void Load(SavedDeck deck)
        {
            editing.Clear();
            if (deck == null) return;
            editing.AddRange(deck.CardIds);
            nameField.value = deck.Name;
        }

        int InDeck(string id) => editing.Count(c => c == id);

        /// <summary>Adds a copy to the deck being built, if the town has one spare and there's room.</summary>
        public void AddCard(string id)
        {
            if (editing.Count >= GameSession.DeckSize || InDeck(id) >= session.Owned(id)) return;
            editing.Add(id);
            Rebuild();
        }

        public void RemoveCard(string id)
        {
            editing.Remove(id);
            Rebuild();
        }

        public void Buy(string id)
        {
            problem.text = session.BuyCard(id) ?? string.Empty;
            Rebuild();
        }

        public void Save()
        {
            var why = session.SaveDeck(nameField.value, editing);
            problem.text = why ?? $"Saved. Your heroes will fight with \"{session.ActiveDeckName}\".";
            Rebuild();
        }

        void Rebuild()
        {
            points.text = $"Town points: {session.TownPoints}";
            var guildLines = session.Content.Buildings.All.Where(b => b.GuildClass != null).Select(b =>
            {
                int level = session.GuildLevel(b.GuildClass);
                return level == 0 ? $"{b.Name}: not built" : $"{b.Name}: level {level} of {b.MaxLevel}";
            }).ToList();
            guilds.text = (guildLines.Count == 0 ? string.Empty : string.Join("   ", guildLines) + ". ")
                          + "Town points come with each town level. Upgrading a guild unlocks more of its cards.";

            collection.Clear();
            foreach (var card in session.OwnedCards)
            {
                int owned = session.Owned(card.Id), used = InDeck(card.Id);
                var view = CardView(card, $"In deck {used} / {owned}");
                if (used >= owned || editing.Count >= GameSession.DeckSize) view.AddToClassList("td__card--spent");
                string id = card.Id;
                view.RegisterCallback<ClickEvent>(_ => AddCard(id));
                collection.Add(view);
            }

            shop.Clear();
            var forSale = session.Content.TownCards.All.Where(c => c.GuildLevel > 0).OrderBy(c => c.GuildLevel).ThenBy(c => c.Price).ToList();
            if (forSale.Count == 0) shop.Add(Text("No guild cards yet.", "subtle"));
            foreach (var card in forSale)
            {
                string why = session.BuyProblem(card);
                bool unlocked = session.IsCardUnlocked(card);
                var view = CardView(card, unlocked ? $"{card.Price} pt(s) · own {session.Owned(card.Id)}" : $"Guild level {card.GuildLevel}");
                if (!unlocked) view.AddToClassList("td__card--locked");
                string id = card.Id;
                var buy = Btn(unlocked ? $"Buy ({card.Price})" : "Locked", () => Buy(id), "btn btn--secondary td__buy");
                buy.SetEnabled(why == null);
                buy.tooltip = why ?? $"Spend {card.Price} town point(s) on a copy.";
                shop.Add(El("td__shop-item", view, buy));
            }

            deckCount.text = $"This deck: {editing.Count} / {GameSession.DeckSize} cards. Heroes join it when they fight.";
            deckList.Clear();
            foreach (var group in editing.GroupBy(id => id))
            {
                if (!session.Content.TownCards.TryGet(group.Key, out var card)) continue;
                string id = group.Key;
                var row = Btn($"{group.Count()} x {card.Name}  ({card.Cost})", () => RemoveCard(id), "btn btn--secondary td__deck-row");
                row.tooltip = "Take one out.";
                deckList.Add(row);
            }
            if (editing.Count == 0) deckList.Add(Text("Empty. Click the town's cards to add them.", "subtle"));

            savedRow.Clear();
            foreach (var deck in session.SavedDecks)
            {
                var saved = deck;
                bool active = deck.Name == session.ActiveDeckName;
                var load = Btn(active ? deck.Name + " (fighting)" : deck.Name, () =>
                {
                    Load(saved);
                    session.ChooseDeck(saved.Name);
                    problem.text = string.Empty;
                    Rebuild();
                }, active ? "btn" : "btn btn--secondary");
                load.tooltip = "Edit this deck and fight with it.";
                savedRow.Add(load);
            }
            var delete = Btn("Delete", () =>
            {
                session.DeleteDeck(nameField.value);
                Load(session.ActiveDeck);
                Rebuild();
            }, "btn btn--secondary");
            delete.SetEnabled(session.SavedDecks.Count > 1 && session.SavedDecks.Any(d => d.Name == nameField.value));
            delete.tooltip = "Delete the saved deck with this name (one deck is always kept).";
            savedRow.Add(delete);
        }

        /// <summary>A town card as it looks in battle, with a footer line.</summary>
        public static VisualElement CardView(BattleCardDef card, string footer)
        {
            return El("zb__card td__card",
                El("zb__card-top", Text(card.Cost.ToString(), "zb__cost"), Text(card.Name, "zb__card-name")),
                Text(Describe(card), "zb__card-text"),
                Text(footer, "zb__card-kind"));
        }

        public static string Describe(BattleCardDef card)
        {
            if (card.Kind != BattleCardKind.Unit || card.Unit == null) return card.Text ?? card.Name;
            var u = card.Unit;
            string extra = (u.Shield > 0 ? $"\nShield {u.Shield}" : string.Empty) + (u.Retaliate > 0 ? $"\nRetaliate {u.Retaliate}" : string.Empty)
                           + (u.MultiTarget > 1 ? $"\nHits {u.MultiTarget}" : string.Empty);
            return $"HP {u.MaxHp}  ATK {u.Attack} {u.AttackType}{extra}\n{card.Text}";
        }
    }
}
