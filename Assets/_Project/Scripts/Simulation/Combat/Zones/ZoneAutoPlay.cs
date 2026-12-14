using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// A plain, sensible player for zone battles: for tests and for balancing (how often does a party win?). It isn't
    /// clever: units go to the front of the busiest zone, damage finishes off what it can, heals go where they're needed.
    /// </summary>
    public static class ZoneAutoPlay
    {
        /// <summary>Plays out a whole battle (up to a round limit). Returns the outcome.</summary>
        public static ZoneBattleOutcome PlayOut(ZoneBattle battle, int maxRounds = 40)
        {
            while (battle.Outcome == ZoneBattleOutcome.Ongoing && battle.Round <= maxRounds) PlayRound(battle);
            return battle.Outcome;
        }

        /// <summary>Plays what cards it can, then fights the round.</summary>
        public static void PlayRound(ZoneBattle battle)
        {
            bool played = true;
            while (played && battle.Outcome == ZoneBattleOutcome.Ongoing)
            {
                played = false;
                // Units first (heroes before militia), then everything else.
                foreach (var card in battle.Hand.OrderByDescending(c => c.Kind == BattleCardKind.Unit).ThenByDescending(c => c.Hero != null).ToList())
                {
                    var target = Choose(battle, card);
                    if (target.Kind == BattleTarget.TargetKind.None || battle.Play(card, target) != null) continue;
                    played = true;
                    break;
                }
            }
            battle.Fight();
        }

        /// <summary>The busiest zone: the most enemy attack in it, or about to arrive; ties go to the lowest zone.</summary>
        static int BusiestZoneWithRoom(ZoneBattle b)
        {
            var warned = b.Warnings().Select(w => w.Zone).ToList();
            return Enumerable.Range(0, b.ZoneCount)
                .Where(z => FrontFreeSlot(b, z) >= 0)
                .OrderByDescending(z => b.EnemiesIn(z).Sum(e => e.Attack) + (warned.Contains(z) ? 1 : 0) - b.FriendliesIn(z).Count() * 3)
                .ThenBy(z => b.PileIn(z).Destroyed)
                .DefaultIfEmpty(-1).First();
        }

        static int FrontFreeSlot(ZoneBattle b, int zone)
        {
            for (int slot = ZoneBattle.FrontSlot; slot >= 0; slot--)
                if (b.FriendlyAt(zone, slot) == null) return slot;
            return -1;
        }

        static BattleTarget Choose(ZoneBattle b, BattleCard card)
        {
            if (card.Cost > b.Energy) return BattleTarget.None;
            switch (card.Kind)
            {
                case BattleCardKind.Unit:
                {
                    int zone = BusiestZoneWithRoom(b);
                    return zone < 0 ? BattleTarget.None : BattleTarget.AtSlot(zone, FrontFreeSlot(b, zone));
                }
                case BattleCardKind.Damage:
                {
                    var forecast = b.Forecast();
                    // Finish off an enemy that would otherwise live; failing that, hit the weakest pile.
                    var enemy = b.Enemies.Where(e => !forecast.Dies(e)).OrderBy(e => e.Hp).FirstOrDefault();
                    if (enemy != null) return BattleTarget.AtUnit(enemy);
                    var pile = b.Piles.Where(p => !p.Destroyed).OrderBy(p => p.Hp).FirstOrDefault();
                    return pile == null ? BattleTarget.None : BattleTarget.AtPile(pile.Zone);
                }
                case BattleCardKind.Heal:
                {
                    var hurt = b.Friendlies.Where(u => u.MaxHp - u.Hp >= card.Def.Amount / 2 + 1).OrderBy(u => (float)u.Hp / u.MaxHp).FirstOrDefault();
                    if (hurt != null) return BattleTarget.AtUnit(hurt);
                    return b.CampHp < b.CampMaxHp ? BattleTarget.AtCamp : BattleTarget.None;
                }
                case BattleCardKind.Modifier:
                {
                    var front = b.Friendlies.OrderByDescending(u => b.EnemiesIn(u.Zone).Count()).ThenByDescending(u => u.Slot).FirstOrDefault();
                    return front == null ? BattleTarget.None : BattleTarget.AtUnit(front);
                }
                default:
                    return BattleTarget.None; // moving units around needs more thought than this player has
            }
        }
    }
}
