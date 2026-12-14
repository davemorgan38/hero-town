using System;
using UnityEngine.UIElements;
using static HeroTown.Game.UI.UiKit;

namespace HeroTown.Game.UI
{
    public static partial class Panels
    {
        /// <summary>
        /// The pause menu: the game is paused while it's open. Save under a name, or load or delete an earlier save.
        /// </summary>
        /// <param name="saveProblem">Why saving isn't possible right now (null if it is).</param>
        /// <param name="save">Saves under the given name; returns an error, or null when it worked.</param>
        public static void OpenPauseMenu(ModalHost modal, Func<string> saveProblem, Func<string, string> save,
            Action<SaveSystem.Entry> load, Action closed)
        {
            var body = new ScrollView();
            body.style.maxHeight = 640;
            body.style.minWidth = 520;
            var message = Text(string.Empty, "subtle");

            var nameField = new TextField { value = DefaultName() };
            nameField.AddToClassList("save-name");
            nameField.style.flexGrow = 1;
            var list = El();
            Button saveButton = null;
            saveButton = Btn("Save", () =>
            {
                string error = save(nameField.value);
                message.text = error ?? $"Saved \"{nameField.value.Trim()}\".";
                message.EnableInClassList("missing", error != null);
                message.EnableInClassList("ok", error == null);
                Rebuild();
            });

            void Rebuild()
            {
                list.Clear();
                var problem = saveProblem();
                saveButton.SetEnabled(problem == null);
                saveButton.tooltip = problem;

                var saves = SaveSystem.List();
                if (saves.Count == 0) list.Add(Text("No saves yet.", "subtle"));
                foreach (var entry in saves)
                {
                    string when = entry.SavedAt.ToString("d MMM, HH:mm");
                    var info = El(null, Text(entry.Name, "body-text"),
                        Text(entry.Problem ?? $"{entry.GameTime}. Saved {when}.", entry.Problem != null ? "missing" : "subtle"));
                    info.style.flexShrink = 1;
                    info.style.flexGrow = 1;
                    var loadButton = Btn("Load", () => load(entry));
                    loadButton.SetEnabled(entry.Problem == null);
                    Button deleteButton = null;
                    deleteButton = Btn("Delete", () =>
                    {
                        // Two clicks: the first asks, the second deletes.
                        if (deleteButton.text != "Sure?")
                        {
                            deleteButton.text = "Sure?";
                            return;
                        }
                        SaveSystem.Delete(entry.Path);
                        Rebuild();
                    }, "btn btn--secondary");
                    list.Add(El("list-item", info, loadButton, deleteButton));
                }
            }

            body.Add(Btn("Resume", modal.Close));
            body.Add(Text("Save game", "unit__name"));
            body.Add(El("row", nameField, saveButton));
            body.Add(message);
            body.Add(Text("Saves", "unit__name"));
            body.Add(list);
            body.Add(Text("F5 quick saves, F9 loads the quick save. Saves from an older version of the game can't be loaded: make a new one.", "subtle"));
            Rebuild();

            modal.Open(ModalHost.Frame("Paused", modal.Close, body), closed: closed);
        }

        static string DefaultName() => $"Save {DateTime.Now:d MMM HH-mm}";
    }
}
