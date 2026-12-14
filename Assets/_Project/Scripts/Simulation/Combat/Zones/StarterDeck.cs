using System.Collections.Generic;

namespace HeroTown.Simulation
{
    /// <summary>
    /// The town's battle deck until classes, town cards and deck building arrive (step 4 of Docs/REWORK.md):
    /// 10 cards of militia and simple tricks. Numbers are first guesses.
    /// </summary>
    public static class StarterDeck
    {
        public static readonly BattleCardDef Militia = new BattleCardDef
        {
            Id = "militia", Name = "Militia", Cost = 1, Kind = BattleCardKind.Unit,
            Text = "Townsfolk with clubs. Put them in a slot.",
            Unit = new UnitStats { MaxHp = 6, Attack = 2, AttackType = DamageType.Blunt },
        };

        public static readonly BattleCardDef ThrowRock = new BattleCardDef
        {
            Id = "throw_rock", Name = "Throw Rock", Cost = 1, Kind = BattleCardKind.Damage, Amount = 3, DamageType = DamageType.Blunt,
            Text = "3 Blunt damage to an enemy or a pile.",
        };

        public static readonly BattleCardDef Bandage = new BattleCardDef
        {
            Id = "bandage", Name = "Bandage", Cost = 1, Kind = BattleCardKind.Heal, Amount = 5,
            Text = "Heal 5 to one of your units, or patch up the camp.",
        };

        public static readonly BattleCardDef Sharpen = new BattleCardDef
        {
            Id = "sharpen", Name = "Sharpen", Cost = 1, Kind = BattleCardKind.Modifier, Stat = UnitStat.Attack, Amount = 2,
            Text = "+2 attack to one of your units.",
        };

        public static readonly BattleCardDef ShieldUp = new BattleCardDef
        {
            Id = "shield_up", Name = "Shield Up", Cost = 1, Kind = BattleCardKind.Modifier, Stat = UnitStat.Shield, Amount = 4,
            Text = "+4 shield to one of your units: it soaks hits until it's used up.",
        };

        public static readonly BattleCardDef Regroup = new BattleCardDef
        {
            Id = "regroup", Name = "Regroup", Cost = 0, Kind = BattleCardKind.Move,
            Text = "Move one of your units to any empty slot, in any zone.",
        };

        public static readonly IReadOnlyList<BattleCardDef> Cards = new[]
        {
            Militia, Militia, Militia, Militia, ThrowRock, ThrowRock, Bandage, Sharpen, ShieldUp, Regroup,
        };
    }
}
