using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace HeroTown.Game.UI
{
    /// <summary>Tiny helpers for building UI Toolkit trees in code.</summary>
    public static class UiKit
    {
        public static VisualElement El(string classes = null, params VisualElement[] children)
        {
            var el = new VisualElement();
            AddClasses(el, classes);
            foreach (var child in children) el.Add(child);
            return el;
        }

        public static Label Text(string text, string classes = null)
        {
            var label = new Label(text);
            AddClasses(label, classes);
            return label;
        }

        public static Button Btn(string text, Action onClick, string classes = "btn")
        {
            var button = new Button(onClick) { text = text };
            AddClasses(button, classes);
            return button;
        }

        public static VisualElement Progress(float value, string extraClass = null, string fillName = null)
        {
            var fill = El("progress__fill");
            if (fillName != null) fill.name = fillName;
            fill.style.width = Length.Percent(Mathf.Clamp01(value) * 100f);
            var bar = El("progress", fill);
            AddClasses(bar, extraClass);
            return bar;
        }

        public static void SetProgress(VisualElement bar, float value)
        {
            var fill = bar.Q(className: "progress__fill");
            if (fill != null) fill.style.width = Length.Percent(Mathf.Clamp01(value) * 100f);
        }

        public static void AddClasses(VisualElement el, string classes)
        {
            if (string.IsNullOrEmpty(classes)) return;
            foreach (var c in classes.Split(' '))
                if (c.Length > 0) el.AddToClassList(c);
        }

        public static void Show(VisualElement el, bool show) =>
            el.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;

        /// <summary>A card-shaped element used both in the tray and in battle.</summary>
        public static VisualElement Card(string name, string art, string footer, string kindClass)
        {
            var card = El("card " + kindClass,
                El("card__header", Text(name, "card__name")),
                El("card__art", Text(art, "card__art-text")),
                El("card__footer", Text(footer)));
            return card;
        }
    }
}
