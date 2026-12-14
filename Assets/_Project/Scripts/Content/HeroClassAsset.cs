using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;

namespace HeroTown.Content
{
    /// <summary>A class random heroes can roll (Fighter, Wizard...): level 1 stats, growth per level, and their cards.</summary>
    [CreateAssetMenu(menuName = "Hero Town/Hero Class", order = 5)]
    public sealed class HeroClassAsset : ContentAsset
    {
        [BoxGroup("Combat"), MinValue(1)] public int MaxHp = 10;
        [BoxGroup("Combat"), MinValue(0), Tooltip("Extra HP for each level after the first.")] public int HpPerLevel = 2;
        [BoxGroup("Combat"), MinValue(0)] public int Attack = 1;
        [BoxGroup("Combat"), MinValue(0), Tooltip("Extra attack per level after the first (rounded down).")] public float AttackPerLevel = 0.5f;
        [BoxGroup("Combat"), MinValue(1), SuffixLabel("rounds")] public int AttackInterval = 1;
        [BoxGroup("Combat"), Tooltip("The kind of damage their own attack does.")] public DamageType AttackType = DamageType.Slash;
        [BoxGroup("Combat"), Range(0, 5), Tooltip("Faster units act earlier in the round.")] public int Speed = 2;
        [BoxGroup("Combat")] public bool Ranged;
        [BoxGroup("Combat")] public CombatRow PreferredRow;
        [BoxGroup("Combat"), Tooltip("Cards this class adds to the battle deck. Duplicates allowed.")]
        public List<CardAsset> Cards = new List<CardAsset>();

        [BoxGroup("Zone battles"), MinValue(0), Tooltip("Attack at level 1 in zone battles.")] public int BattleAttack = 3;
        [BoxGroup("Zone battles"), MinValue(0), Tooltip("Extra attack per level after the first (rounded down).")] public float BattleAttackPerLevel = 1f;
        [BoxGroup("Zone battles"), MinValue(0)] public int BattleShield;
        [BoxGroup("Zone battles"), MinValue(0), Tooltip("Hits back for this much when struck.")] public int BattleRetaliate;
        [BoxGroup("Zone battles"), MinValue(1), Tooltip("How many of the nearest foes each attack hits.")] public int BattleMultiTarget = 1;

        [BoxGroup("Town"), MinValue(0), Tooltip("Patience lost per game hour while waiting, at level 1. Higher levels lose it faster.")]
        public float PatienceDrainPerHour = 0.4f;
        [BoxGroup("Combat"), Range(0f, 1f), Tooltip("Chance per defeated enemy to pocket some loot (and want to sell it after).")]
        public float LootChance = 0.15f;

        [Tooltip("Tunic colour for the placeholder model (and the hero's colour in battle).")] public Color Colour = new Color(0.25f, 0.45f, 0.85f);
        [AssetsOnly, Tooltip("Model for heroes of this class (named heroes can set their own). Placeholder shapes are used when empty.")] public GameObject Prefab;

        public HeroClassDef ToSim() => new HeroClassDef
        {
            Id = Id,
            Name = DisplayName,
            MaxHp = MaxHp,
            HpPerLevel = HpPerLevel,
            Attack = Attack,
            AttackPerLevel = AttackPerLevel,
            AttackInterval = AttackInterval,
            AttackType = AttackType,
            Speed = Speed,
            Ranged = Ranged,
            PreferredRow = PreferredRow,
            CardIds = Cards.Where(c => c != null).Select(c => c.Id).ToArray(),
            PatienceDrainPerHour = PatienceDrainPerHour,
            LootChance = LootChance,
            BattleAttack = BattleAttack,
            BattleAttackPerLevel = BattleAttackPerLevel,
            BattleShield = BattleShield,
            BattleRetaliate = BattleRetaliate,
            BattleMultiTarget = Mathf.Max(1, BattleMultiTarget),
        };

        public override void Validate(List<string> errors)
        {
            base.Validate(errors);
            if (Cards.Count == 0) errors.Add($"{name}: has no cards");
            if (Cards.Any(c => c == null)) errors.Add($"{name}: Cards has an empty slot");
            if (!Ranged && PreferredRow == CombatRow.Back) errors.Add($"{name}: melee class in the back row can never attack");
        }
    }
}
