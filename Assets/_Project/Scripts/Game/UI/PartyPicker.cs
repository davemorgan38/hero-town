using System;
using System.Linq;
using HeroTown.Simulation;
using UnityEngine;
using UnityEngine.UIElements;
using static HeroTown.Game.UI.UiKit;

namespace HeroTown.Game.UI
{
    /// <summary>
    /// Choosing who fights: the enemies along the top, four party slots, and the ready heroes below.
    /// Click a hero to add them to the first free slot (or take them out again), or drag them onto a slot.
    /// </summary>
    public sealed class PartyPicker
    {
        public const int Slots = 4;

        readonly GameSession session;
        readonly Action<Hero[]> fight;
        readonly EnemyGroup group;
        readonly Hero[] party = new Hero[Slots];
        readonly VisualElement frame;
        readonly VisualElement slotsRow = El("party__slots");
        readonly VisualElement roster = El("party__roster");
        readonly Label partyInfo = Text("", "subtle");
        readonly VisualElement deckRow = El("row party__decks");
        readonly Button fightButton;

        Hero pressed;
        Vector2 pressedAt;
        bool dragging;
        VisualElement ghost;

        public static PartyPicker Open(ModalHost modal, GameSession session, EnemyGroup group, Action<Hero[]> fight) =>
            new PartyPicker(modal, session, group, fight);

        PartyPicker(ModalHost modal, GameSession session, EnemyGroup group, Action<Hero[]> fight)
        {
            this.session = session;
            this.fight = fight;
            this.group = group;

            var enemies = El("party__enemies");
            foreach (var spec in group.Members) enemies.Add(EnemyCard(spec));

            fightButton = Btn("Fight!", () =>
            {
                var team = Team();
                if (team.Length > 0) fight(team);
            }, "btn btn--fight party__fight");

            frame = ModalHost.Frame($"Fight: {group.Name}", modal.Close,
                Text("The undead", "party__heading"), enemies,
                Text("Your party", "party__heading"), slotsRow, partyInfo, deckRow,
                Text("Ready heroes: click one, or drag it into a slot", "party__heading"), roster,
                El("row party__footer", Text("Heroes who fall in battle are gone for good, and rise again to join the enemy.", "subtle party__warning"), fightButton));
            frame.AddToClassList("party");
            frame.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            frame.RegisterCallback<PointerUpEvent>(OnPointerUp);
            modal.Open(frame, _ => RefreshIfHeroesChanged());
            Rebuild();
        }

        Hero[] Team() => party.Where(h => h != null && h.State == HeroState.Ready).ToArray();

        int knownReady = -1;

        void RefreshIfHeroesChanged()
        {
            int ready = session.ReadyHeroes.Count();
            if (ready != knownReady && !dragging) Rebuild();
        }

        // ---------- building ----------

        void Rebuild()
        {
            var ready = session.ReadyHeroes.ToList();
            knownReady = ready.Count;
            for (int i = 0; i < Slots; i++)
                if (party[i] != null && !ready.Contains(party[i])) party[i] = null;

            slotsRow.Clear();
            for (int i = 0; i < Slots; i++)
            {
                var slot = El("party__slot");
                slot.userData = i;
                if (i == 0) slot.Add(Text("Lead hero", "party__heading"));
                if (party[i] == null) slot.Add(Text(i == 0 ? "Lead: in hand, free" : "Empty slot", "party__slot-empty"));
                else
                {
                    var card = HeroCard(party[i]);
                    int colourIndex = party.Take(i).Count(h => h != null);
                    card.style.borderTopColor = BattleView.HeroColour(colourIndex);
                    card.style.borderTopWidth = 6;
                    slot.Add(card);
                    slot.AddToClassList("party__slot--filled");
                }
                slotsRow.Add(slot);
            }

            roster.Clear();
            var waiting = ready.Where(h => !party.Contains(h)).ToList();
            foreach (var hero in waiting) roster.Add(HeroCard(hero));
            if (ready.Count == 0) roster.Add(Text("No heroes are ready to fight. Meet their needs in town first.", "subtle"));
            else if (waiting.Count == 0) roster.Add(Text("Everyone ready is in the party.", "subtle"));

            deckRow.Clear();
            deckRow.Add(Text("Deck:", "subtle"));
            foreach (var deck in session.SavedDecks)
            {
                string name = deck.Name;
                bool active = name == session.ActiveDeckName;
                var choose = Btn(name, () => { session.ChooseDeck(name); Rebuild(); }, active ? "btn" : "btn btn--secondary");
                choose.tooltip = string.Join(", ", deck.CardIds.GroupBy(id => id).Select(g => $"{g.Count()} {session.Content.TownCards.Get(g.Key).Name}"));
                deckRow.Add(choose);
            }

            int count = Team().Length;
            // Gated biomes (the Dark Forest): every hero going in uses up an entry item.
            string gate = session.FightProblem(group, Math.Max(1, count));
            string item = session.EntryItem(session.AreaAt(group.Coord));
            fightButton.SetEnabled(count > 0 && gate == null);
            fightButton.text = count == 0 ? "Choose heroes" : gate != null ? "Need " + session.Content.ItemName(item).ToLowerInvariant() + "s" : "Fight!";
            partyInfo.text = gate ?? (count == 0
                ? "The first slot is your lead hero: always in your opening hand, and free to play."
                : $"{Team()[0].Name} leads. Deck \"{session.ActiveDeckName}\": {session.TownDeck.Count} town cards and {count} hero card(s). Camp: {session.CampHp} health.")
                + (gate == null && item != null ? $" Each hero uses up a {session.Content.ItemName(item).ToLowerInvariant()} going in (you have {session.EntryItemsHeld(item)})." : string.Empty);
        }

        VisualElement HeroCard(Hero hero)
        {
            var def = hero.Def;
            var stats = ZoneBattle.HeroStats(hero, session.Content);
            var card = El("party__hero",
                Text(hero.Name, "party__hero-name"),
                Text($"Lv {hero.Level} {def.Species} {def.HeroClass}", "party__hero-sub"),
                Text($"HP {hero.Hp}/{stats.MaxHp}   ·   ATK {stats.Attack} {stats.AttackType}" + (stats.Shield > 0 ? $"   ·   Shield {stats.Shield}" : string.Empty), "party__hero-stat"),
                Text($"{hero.WeaponName} {Gear.Roman(hero.WeaponTier)}   ·   {hero.ArmourName} {Gear.Roman(hero.ArmourTier)}" + (hero.Consumable != null ? "   ·   potion" : string.Empty), "party__hero-stat"));
            var signature = Panels.SignatureText(session, def, brief: true);
            if (signature != null)
            {
                var line = Text(signature, "party__hero-stat");
                line.tooltip = Panels.SignatureText(session, def);
                card.Add(line);
            }
            var patience = Progress(hero.Patience, "party__patience");
            patience.tooltip = "Patience: they'll leave town if it runs out.";
            card.Add(patience);
            card.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                pressed = hero;
                pressedAt = e.position;
                dragging = false;
                frame.CapturePointer(e.pointerId);
                e.StopPropagation();
            });
            return card;
        }

        static VisualElement EnemyCard(EnemySpec spec)
        {
            var def = spec.Def;
            var card = El("party__enemy",
                Text(spec.DisplayName, "party__hero-name"),
                Text($"Lv {spec.Level}   ·   HP {spec.MaxHp}   ·   Speed {def.Speed}", "party__hero-stat"));
            if (def.Moves.Length > 0)
                card.Add(Text("Moves: " + string.Join(", ", def.Moves.Select(m => m.Name).Distinct()), "party__hero-deck"));
            var chips = El("row unit__chips");
            foreach (var (label, text) in def.Traits())
            {
                var chip = Text(label, "chip " + (label.StartsWith("Weak") ? "chip--weak" : "chip--trait"));
                chip.tooltip = text;
                chips.Add(chip);
            }
            if (chips.childCount > 0) card.Add(chips);
            if (spec.IsRisenHero) card.AddToClassList("party__enemy--risen");
            return card;
        }

        // ---------- clicking and dragging ----------

        void OnPointerMove(PointerMoveEvent e)
        {
            if (pressed == null) return;
            if (!dragging && Vector2.Distance(pressedAt, e.position) > 6f)
            {
                dragging = true;
                ghost = HeroCard(pressed);
                ghost.AddToClassList("party__ghost");
                ghost.pickingMode = PickingMode.Ignore;
                ghost.Query<VisualElement>().ForEach(x => x.pickingMode = PickingMode.Ignore);
                frame.Add(ghost);
            }
            if (dragging)
            {
                var local = frame.WorldToLocal(e.position);
                ghost.style.left = local.x - 80;
                ghost.style.top = local.y - 30;
                foreach (var slot in slotsRow.Children())
                    slot.EnableInClassList("party__slot--hover", slot.worldBound.Contains(e.position));
            }
        }

        void OnPointerUp(PointerUpEvent e)
        {
            if (pressed == null) return;
            frame.ReleasePointer(e.pointerId);
            var hero = pressed;
            pressed = null;
            ghost?.RemoveFromHierarchy();
            ghost = null;

            if (!dragging) Toggle(hero);
            else
            {
                dragging = false;
                var target = slotsRow.Children().FirstOrDefault(s => s.worldBound.Contains(e.position));
                if (target != null) Place(hero, (int)target.userData);
                else Remove(hero); // dragged out of the party (or nowhere): back to the roster
            }
            Rebuild();
        }

        /// <summary>Same as clicking a hero card (for scripted play-tests).</summary>
        public void Click(Hero hero)
        {
            Toggle(hero);
            Rebuild();
        }

        void Toggle(Hero hero)
        {
            if (party.Contains(hero))
            {
                Remove(hero);
                return;
            }
            int free = Array.IndexOf(party, null);
            if (free >= 0) party[free] = hero;
        }

        void Place(Hero hero, int slot)
        {
            int from = Array.IndexOf(party, hero);
            var displaced = party[slot];
            party[slot] = hero;
            if (from >= 0 && from != slot) party[from] = displaced; // swap places
        }

        void Remove(Hero hero)
        {
            int at = Array.IndexOf(party, hero);
            if (at >= 0) party[at] = null;
        }
    }
}
