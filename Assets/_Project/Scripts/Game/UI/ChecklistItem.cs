namespace HeroTown.Game.UI
{
    /// <summary>
    /// One line of an objective's checklist: a tick box and a label, and when <see cref="Need"/> is more than 1
    /// a little progress bar ("2/4 wood"). <see cref="Indent"/> nests sub-tasks; headers group them.
    /// </summary>
    public sealed class ChecklistItem
    {
        public string Label;
        public bool Done;
        public int Have;
        public int Need;
        public int Indent;
        public bool Header;

        public static ChecklistItem Task(string label, bool done, int indent = 0) =>
            new ChecklistItem { Label = label, Done = done, Indent = indent };

        /// <summary>A counted task, e.g. "Gather wood" 2/4; done once Have reaches Need.</summary>
        public static ChecklistItem Count(string label, int have, int need, int indent = 0) =>
            new ChecklistItem { Label = label, Have = have, Need = need, Done = have >= need, Indent = indent };

        public static ChecklistItem Heading(string label, bool done = false, int indent = 0) =>
            new ChecklistItem { Label = label, Done = done, Indent = indent, Header = true };
    }
}
