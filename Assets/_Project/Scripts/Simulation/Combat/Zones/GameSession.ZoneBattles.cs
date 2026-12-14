using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// Fighting an undead group with the zone battle (Docs/REWORK.md): the group becomes a summoning pile, the party
    /// and the town deck go in, and the result comes back to the town (the dead stay dead, the rest go back to town).
    /// </summary>
    public sealed partial class GameSession
    {
        /// <summary>The zone battle being fought, or null.</summary>
        public ZoneBattle ActiveZoneBattle { get; private set; }
        EnemyGroup zoneBattleGroup;
        List<Hero> zoneBattleTeam;

        /// <summary>A fight is on (either kind): no saving, and the heroes in it are away.</summary>
        public bool InBattle => ActiveBattle != null || ActiveZoneBattle != null;

        /// <summary>The group being fought in the zone battle.</summary>
        public EnemyGroup ZoneBattleGroup => zoneBattleGroup;

        /// <summary>The camp's health in battle: more as the town grows.</summary>
        public int CampHp => Rules.CampHpBase + Rules.CampHpPerTownLevel * Math.Max(0, TownLevel - 1);

        /// <summary>
        /// Starts a zone battle. The first hero in the team leads (in the opening hand, free). Returns null if the fight
        /// can't start (nobody ready, the group not spotted, or no lanterns for the Dark Forest).
        /// </summary>
        public ZoneBattle StartZoneBattle(EnemyGroup group, IEnumerable<Hero> heroes)
        {
            if (InBattle) return null;
            var team = heroes.Where(h => h != null && h.State == HeroState.Ready).Distinct().ToList();
            if (team.Count == 0 || !CanFight(group) || FightProblem(group, team.Count) != null) return null;
            var area = AreaAt(group.Coord);
            PayEntry(area, team.Count);
            Reached(area);

            foreach (var hero in team)
            {
                hero.State = HeroState.InBattle;
                hero.Path.Clear();
            }
            bool mapped = area == null || area.Claimed || area.Scouting >= ScoutStage.Mapped;
            var setup = new ZoneBattleSetup
            {
                Piles = { PileSetup.FromGroup(group, mapped) },
                TownDeck = TownDeck.ToList(),
                Heroes = team,
                Lead = team[0],
                CampHp = CampHp,
                Content = Content,
                Seed = rng.Next(),
            };
            zoneBattleGroup = group;
            zoneBattleTeam = team;
            ActiveZoneBattle = new ZoneBattle(setup);
            Raise(GameEventType.BattleStarted, ActiveZoneBattle, $"Battle against {group.Name}");
            return ActiveZoneBattle;
        }

        /// <summary>
        /// Brings a finished zone battle home. Win: the group is gone, the heroes get loot and go back into town.
        /// Lose: the group is as it was (a full reset), and the heroes who lived see to their needs and leave.
        /// Heroes who fell are dead either way.
        /// </summary>
        public void FinishZoneBattle()
        {
            var battle = ActiveZoneBattle;
            if (battle == null || battle.Outcome == ZoneBattleOutcome.Ongoing) return;
            ActiveZoneBattle = null;
            var group = zoneBattleGroup;
            var team = zoneBattleTeam;
            zoneBattleGroup = null;
            zoneBattleTeam = null;
            bool victory = battle.Outcome == ZoneBattleOutcome.Victory;
            group.Revealed = true; // you've seen what's in it now

            foreach (var hero in battle.FallenHeroes)
            {
                hero.State = HeroState.Dead;
                hero.Path.Clear();
                Heroes.Remove(hero);
                FallenHeroes.Add(hero);
                Raise(GameEventType.HeroDied, hero, $"{hero.Name} has fallen.");
            }

            // Survivors: those on the board come back with their wounds; those never played are as they went in.
            var onBoard = battle.SurvivingHeroes.ToDictionary(s => s.hero, s => s.hp);
            var survivors = team.Where(h => !battle.FallenHeroes.Contains(h)).ToList();
            foreach (var hero in survivors)
                if (onBoard.TryGetValue(hero, out int hp)) hero.Hp = hp;

            if (victory)
            {
                RemoveEnemyGroup(group);
                Raise(GameEventType.BattleWon, group, $"{group.Name} defeated!");
                foreach (var boss in battle.DefeatedEnemies.Where(e => e.IsBoss).Select(e => e.Id).Distinct().ToList()) BeatBoss(boss);
                var defeated = battle.DefeatedEnemies.Select(d => new EnemySpec(d)).ToList();
                bool anyDied = battle.FallenHeroes.Count > 0;
                foreach (var hero in survivors)
                {
                    hero.WonFight = true;
                    hero.VisitRatings.Add(anyDied ? 4 : 5);
                    RollLoot(hero, defeated);
                    BeginAfterFight(hero);
                }
                if (group.Reward != null)
                {
                    TownStock.Add(group.Reward, 1);
                    string giver = survivors.FirstOrDefault()?.Name ?? "Your heroes";
                    Raise(GameEventType.Notice, group, $"{giver} found the {Content.ItemName(group.Reward)} and gives it to the town.");
                }
                if (!EnemyGroups.Any(g => SameArea(g.Coord, group.Coord))) ClearAreaAt(group.Coord);
            }
            else
            {
                Raise(GameEventType.BattleLost, group, $"{group.Name} was too strong: the camp fell.");
                foreach (var hero in survivors)
                {
                    hero.VisitRatings.Add(2);
                    BeginAfterFight(hero); // after-battle needs, then they leave
                }
            }
        }
    }
}
