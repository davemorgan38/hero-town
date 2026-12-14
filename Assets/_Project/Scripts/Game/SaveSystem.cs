using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HeroTown.Simulation;
using UnityEngine;

namespace HeroTown.Game
{
    /// <summary>
    /// Save files on disk: one JSON file per save in the player's data folder (Saves/). Saves from an older format
    /// are listed but can't be loaded (they're thrown away rather than converted; make a new one).
    /// </summary>
    public static class SaveSystem
    {
        public const string QuickSaveName = "Quick Save";

        /// <summary>A save on disk, as listed in the pause menu.</summary>
        public sealed class Entry
        {
            public string Path;
            public string Name;
            public DateTime SavedAt;
            /// <summary>In-game day and time, e.g. "Day 3  14:20".</summary>
            public string GameTime;
            /// <summary>Why it can't be loaded (an old format, a broken file), or null.</summary>
            public string Problem;
        }

        public static string Folder => System.IO.Path.Combine(Application.persistentDataPath, "Saves");

        /// <summary>Set before the scene reloads; the new GameController picks it up instead of starting a new game.</summary>
        public static SaveData Pending { get; set; }

        /// <summary>Every save, newest first.</summary>
        public static List<Entry> List()
        {
            var entries = new List<Entry>();
            if (!Directory.Exists(Folder)) return entries;
            foreach (var path in Directory.GetFiles(Folder, "*.json"))
            {
                var entry = new Entry { Path = path, Name = System.IO.Path.GetFileNameWithoutExtension(path), SavedAt = File.GetLastWriteTime(path) };
                var data = TryRead(path);
                entry.Problem = GameSession.LoadProblem(data);
                if (data != null)
                {
                    if (!string.IsNullOrEmpty(data.Name)) entry.Name = data.Name;
                    entry.GameTime = new GameClock(data.Minutes).ToString();
                }
                entries.Add(entry);
            }
            return entries.OrderByDescending(e => e.SavedAt).ToList();
        }

        /// <summary>Writes a save under its name (replacing one with the same name). Returns the file path.</summary>
        public static string Write(SaveData data)
        {
            Directory.CreateDirectory(Folder);
            var path = PathFor(data.Name);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(data), Encoding.UTF8);
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
            return path;
        }

        /// <summary>Reads a save, or null if the file is missing or broken.</summary>
        public static SaveData TryRead(string path)
        {
            try
            {
                return File.Exists(path) ? JsonUtility.FromJson<SaveData>(File.ReadAllText(path, Encoding.UTF8)) : null;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Couldn't read save {path}: {e.Message}");
                return null;
            }
        }

        public static void Delete(string path)
        {
            if (File.Exists(path)) File.Delete(path);
        }

        public static string PathFor(string name) => System.IO.Path.Combine(Folder, FileNameFor(name) + ".json");

        /// <summary>A safe file name for a save name ("My save: day 3" becomes "My save_ day 3").</summary>
        static string FileNameFor(string name)
        {
            var invalid = System.IO.Path.GetInvalidFileNameChars();
            var clean = new string((name ?? string.Empty).Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
            return clean.Length == 0 ? "Save" : clean;
        }
    }
}
