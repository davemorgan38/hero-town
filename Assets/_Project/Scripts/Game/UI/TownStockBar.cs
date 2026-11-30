using System;
using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using UnityEngine;
using UnityEngine.UIElements;
using static HeroTown.Game.UI.UiKit;

namespace HeroTown.Game.UI
{
    /// <summary>
    /// The town's stock in the top bar: the four biggest piles of one category as icons. Hovering opens a panel
    /// with everything in town, grouped by category: pick which category the bar shows, or tell the carriers to
    /// fetch a resource first for a while.
    /// </summary>
    public sealed class TownStockBar
    {
        public enum Group { Materials, Provisions, PotionsAndGear, Loot }

        const int QuickCount = 4;

        readonly GameSession session;
        readonly VisualElement bar;
        readonly Label groupLabel;
        readonly VisualElement chips;
        readonly VisualElement panel;
        Group shown = Group.Materials;
        int seenVersion = -1;
        bool open;

        public VisualElement Root { get; }
        /// <summary>Opens the town's own panel (take items, drop off yours).</summary>
        public event Action OpenTownClicked;

        public TownStockBar(GameSession session)
        {
            this.session = session;
            groupLabel = Text("", "stock-bar__group");
            chips = El("stock-bar__chips");
            bar = El("stock-bar", groupLabel, chips);
            bar.tooltip = "The town's stock. Hover for everything; click to open the town.";
            bar.RegisterCallback<ClickEvent>(_ => OpenTownClicked?.Invoke());
            panel = El("panel stock-panel");
            Root = El("stock", bar, panel);
            Show(panel, false);
            // Enter/leave cover the bar and the panel hanging under it, so moving down into the panel keeps it open.
            Root.RegisterCallback<PointerEnterEvent>(_ => SetOpen(true));
            Root.RegisterCallback<PointerLeaveEvent>(_ => SetOpen(false));
        }

        public static string NameOf(Group group)
        {
            switch (group)
            {
                case Group.Provisions: return "Food & Drink";
                case Group.PotionsAndGear: return "Potions & Gear";
                case Group.Loot: return "Loot";
                default: return "Materials";
            }
        }

        public static Group GroupOf(ItemCategory category)
        {
            switch (category)
            {
                case ItemCategory.Food:
                case ItemCategory.Drink: return Group.Provisions;
                case ItemCategory.Potion:
                case ItemCategory.Equipment: return Group.PotionsAndGear;
                case ItemCategory.Loot: return Group.Loot;
                default: return Group.Materials;
            }
        }

        static Color ColourOf(Group group)
        {
            switch (group)
            {
                case Group.Provisions: return new Color(0.67f, 0.47f, 0.63f);
                case Group.PotionsAndGear: return new Color(0.35f, 0.5f, 0.75f);
                case Group.Loot: return new Color(0.78f, 0.62f, 0.25f);
                default: return new Color(0.43f, 0.55f, 0.31f);
            }
        }

        Group GroupOfItem(string itemId) =>
            session.Content.Items.TryGet(itemId, out var def) ? GroupOf(def.Category) : Group.Materials;

        /// <summary>A small round badge with the item's initials, coloured by category (until there are real icons).</summary>
        VisualElement Icon(string itemId)
        {
            string name = session.Content.ItemName(itemId);
            string initials = new string(name.Split(' ').Where(w => w.Length > 0).Take(2).Select(w => char.ToUpperInvariant(w[0])).ToArray());
            var icon = Text(initials, "stock-icon");
            icon.style.backgroundColor = ColourOf(GroupOfItem(itemId));
            return icon;
        }

        public void Update()
        {
            Show(Root, session.HasTown);
            if (!session.HasTown || session.Version == seenVersion) return;
            seenVersion = session.Version;
            RebuildBar();
            if (open) RebuildPanel();
        }

        /// <summary>Only things made out in the area get carried; town-made goods (lemonade...) never move.</summary>
        bool Carried(string itemId) =>
            session.Content.Buildings.All.Any(b => b.Placement == MapKind.Area && b.AutoRecipeId != null
                                                   && session.Content.Recipes.Get(b.AutoRecipeId).Output.ItemId == itemId);

        void SetOpen(bool value)
        {
            open = value;
            Show(panel, value);
            if (value) RebuildPanel();
        }

        void RebuildBar()
        {
            groupLabel.text = NameOf(shown).ToUpperInvariant();
            chips.Clear();
            var top = session.TownStock.Items.Where(s => GroupOfItem(s.ItemId) == shown)
                .OrderByDescending(s => s.Amount).Take(QuickCount).ToList();
            if (top.Count == 0) chips.Add(Text("none yet", "stock-bar__empty"));
            foreach (var stack in top)
            {
                // Icon and count sit straight in the row (a wrapper per chip didn't size to its contents).
                var icon = Icon(stack.ItemId);
                icon.tooltip = session.Content.ItemName(stack.ItemId);
                if (session.PriorityItemId == stack.ItemId) icon.AddToClassList("stock-icon--priority");
                chips.Add(icon);
                chips.Add(Text(stack.Amount.ToString(), "stock-chip__count"));
            }
        }

        void RebuildPanel()
        {
            panel.Clear();
            panel.Add(Text("IN TOWN", "objective__label"));
            if (session.PriorityItemId != null)
                panel.Add(Text($"Carriers fetch {session.Content.ItemName(session.PriorityItemId)} first for {session.PriorityMinutesLeft / 60f:0.#} more hours.", "ok"));

            var byGroup = session.TownStock.Items.GroupBy(s => GroupOfItem(s.ItemId)).ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.Amount).ToList());
            foreach (Group group in Enum.GetValues(typeof(Group)))
            {
                var captured = group;
                var pick = Btn(group == shown ? "In the bar" : "Show in bar", () =>
                {
                    shown = captured;
                    seenVersion = -1;
                    RebuildPanel();
                }, group == shown ? "btn btn--secondary stock-panel__pick stock-panel__pick--on" : "btn btn--secondary stock-panel__pick");
                pick.SetEnabled(group != shown);
                var header = El("stock-panel__header", Text(NameOf(group), "unit__name"), El("top-bar__spacer"), pick);
                panel.Add(header);

                if (!byGroup.TryGetValue(group, out var stacks) || stacks.Count == 0)
                {
                    panel.Add(Text("None yet.", "subtle stock-panel__none"));
                    continue;
                }
                foreach (var stack in stacks)
                {
                    string itemId = stack.ItemId;
                    var row = El("stock-panel__row", Icon(itemId), Text(session.Content.ItemName(itemId), "body-text stock-panel__name"),
                        Text(stack.Amount.ToString(), "stock-panel__count"));
                    if (Carried(itemId))
                    {
                        bool first = session.PriorityItemId == itemId;
                        var carry = Btn(first ? "Carrying first" : "Carry first", () => session.Prioritise(itemId),
                            first ? "btn stock-panel__carry stock-panel__carry--on" : "btn btn--secondary stock-panel__carry");
                        carry.tooltip = first ? "Click to go back to biggest pile first."
                            : $"Carriers fetch this before anything else for {session.Content.Rules.PriorityHours:0.#} game hours.";
                        row.Add(carry);
                    }
                    panel.Add(row);
                }
            }
            panel.Add(Btn("Open the town's stock", () => OpenTownClicked?.Invoke(), "btn btn--secondary"));
        }
    }
}
