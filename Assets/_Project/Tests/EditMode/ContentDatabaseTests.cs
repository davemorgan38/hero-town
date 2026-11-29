using System.Linq;
using System.Reflection;
using HeroTown.Content;
using HeroTown.Simulation;
using NUnit.Framework;
using UnityEditor;

namespace HeroTown.Tests
{
    public static class TestContent
    {
        public const string DatabasePath = "Assets/_Project/Content/ContentDatabase.asset";

        public static ContentDatabase Load()
        {
            var db = AssetDatabase.LoadAssetAtPath<ContentDatabase>(DatabasePath);
            Assert.That(db, Is.Not.Null, $"Content Database not found at {DatabasePath}");
            return db;
        }

        /// <summary>Plays a fight out: cards played sensibly (or not at all), then Fight!, until it ends.</summary>
        public static BattleOutcome FightOut(this Battle battle, bool useCards = true, int maxRounds = 60)
        {
            for (int i = 0; i < maxRounds && battle.Outcome == BattleOutcome.Ongoing; i++)
            {
                if (battle.RestPending) battle.AutoRest(); // resting isn't "using cards": always choose something
                if (useCards) battle.AutoPlay();
                battle.Fight();
            }
            return battle.Outcome;
        }
    }

    /// <summary>Catches broken content before it reaches a play session (our free stand-in for Odin Validator).</summary>
    public class ContentDatabaseTests
    {
        [Test]
        public void Database_HasNoValidationProblems()
        {
            var problems = TestContent.Load().Validate();
            Assert.That(problems, Is.Empty, "Content problems:\n- " + string.Join("\n- ", problems));
        }

        [Test]
        public void Database_ContainsEveryContentAssetInTheProject()
        {
            var db = TestContent.Load();
            var registered = db.All.Where(a => a != null).ToHashSet();
            var missing = AssetDatabase.FindAssets("t:ContentAsset")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<ContentAsset>)
                .Where(a => a != null && !registered.Contains(a))
                .Select(a => a.name)
                .ToList();
            Assert.That(missing, Is.Empty, "Not in the Content Database (use its 'Collect all content assets' button): " + string.Join(", ", missing));
        }

        [Test]
        public void Database_BuildsIntoSimulationContent()
        {
            var content = TestContent.Load().Build();
            Assert.That(content.Items.All, Is.Not.Empty);
            Assert.That(content.Heroes.All, Is.Not.Empty);
        }

        [Test]
        public void EveryIdUsedInCode_ExistsInContent()
        {
            var content = TestContent.Load().Build();
            var known = content.Items.All.Select(d => d.Id)
                .Concat(content.Nodes.All.Select(d => d.Id))
                .Concat(content.Recipes.All.Select(d => d.Id))
                .Concat(content.Buildings.All.Select(d => d.Id))
                .Concat(content.Cards.All.Select(d => d.Id))
                .Concat(content.Heroes.All.Select(d => d.Id))
                .Concat(content.Enemies.All.Select(d => d.Id))
                .ToHashSet();

            var missing = typeof(Ids).GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.IsLiteral)
                .Select(f => (string)f.GetRawConstantValue())
                .Where(id => !known.Contains(id))
                .ToList();
            Assert.That(missing, Is.Empty, "Ids referenced in code but missing from content: " + string.Join(", ", missing));
        }

        [Test]
        public void OpeningScenario_BuildsFromContent()
        {
            var session = OpeningScenario.CreateSession(TestContent.Load().Build());
            Assert.That(session.Nodes, Is.Not.Empty);
            Assert.That(session.EnemyGroups, Is.Not.Empty);
        }
    }
}
