using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using static HeroTown.Game.UI.UiKit;

namespace HeroTown.Game.UI
{
    public readonly struct DialogueLine
    {
        public readonly string Speaker;
        public readonly string Text;
        /// <summary>Runs when this line is shown (e.g. give an item, spawn a hero).</summary>
        public readonly Action OnShow;

        public DialogueLine(string speaker, string text, Action onShow = null)
        {
            Speaker = speaker;
            Text = text;
            OnShow = onShow;
        }
    }

    /// <summary>Speech box with click/space to continue. Optional black "cutscene" backdrop.</summary>
    public sealed class DialogueView
    {
        readonly VisualElement cutscene;
        readonly VisualElement box;
        readonly Label speaker;
        readonly Label text;
        readonly Queue<DialogueLine> queue = new Queue<DialogueLine>();
        Action onComplete;

        public bool IsOpen { get; private set; }

        public DialogueView(VisualElement root)
        {
            cutscene = El("cutscene");
            speaker = Text("", "dialogue__speaker");
            text = Text("", "dialogue__text");
            box = El("panel dialogue", speaker, text, Text("Click or press Space to continue", "dialogue__hint"));
            box.RegisterCallback<ClickEvent>(_ => Advance());
            root.Add(cutscene);
            root.Add(box);
            Show(cutscene, false);
            Show(box, false);
        }

        public void Play(IEnumerable<DialogueLine> lines, Action completed = null, bool cutsceneBackdrop = false)
        {
            queue.Clear();
            foreach (var line in lines) queue.Enqueue(line);
            onComplete = completed;
            IsOpen = true;
            Show(cutscene, cutsceneBackdrop);
            Show(box, true);
            Advance();
        }

        public void Advance()
        {
            if (!IsOpen) return;
            if (queue.Count == 0)
            {
                IsOpen = false;
                Show(box, false);
                Show(cutscene, false);
                var done = onComplete;
                onComplete = null;
                done?.Invoke();
                return;
            }
            var line = queue.Dequeue();
            speaker.text = line.Speaker;
            Show(speaker, !string.IsNullOrEmpty(line.Speaker));
            text.text = line.Text;
            line.OnShow?.Invoke();
        }
    }
}
