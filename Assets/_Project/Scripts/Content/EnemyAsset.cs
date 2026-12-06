using System;
using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine.Serialization;
using UnityEngine;

namespace HeroTown.Content
{
    [CreateAssetMenu(menuName = "Hero Town/Enemy", order = 6)]
    public sealed class EnemyAsset : ContentAsset
    {
        [Range(1, 20), Tooltip("Base level. Further rings of the world add levels, each making it about 35% stronger.")]
        public int Level = 1;
        [MinValue(1)] public int MaxHp = 8;
        [Tooltip("The kind of damage its attacks do.")] public DamageType AttackType = DamageType.Slash;
        [Range(0, 5), Tooltip("Faster units act earlier in the round. Heroes are 1 to 3.")] public int Speed = 2;

        [BoxGroup("Routine"), Tooltip("Moves it cycles through, shown to the player a round ahead. Each enemy starts at a random point in the cycle.")]
        [ListDrawerSettings(ShowFoldout = false)]
        public List<Move> Moves = new List<Move>();

        [BoxGroup("Traits"), Tooltip("Damage multipliers: 0.5 resists, 1.5 is a weakness, 0 is immune. Unlisted types do normal damage.")]
        public List<DamageModifier> DamageTaken = new List<DamageModifier>();
        [BoxGroup("Traits"), Range(0f, 0.9f), Tooltip("Chance to dodge physical (Blunt, Slash, Pierce) hits.")]
        public float DodgeChance;
        [BoxGroup("Traits"), MinValue(0), Tooltip("HP regained at the end of each round.")]
        public int Regen;
        [BoxGroup("Traits"), ShowIf(nameof(Regen)), Tooltip("Being hit by any of these stops that round's regeneration.")]
        public List<DamageType> RegenStoppedBy = new List<DamageType>();
        [BoxGroup("Traits"), MinValue(0), Tooltip("Thick hide: every hit on it does this much less (never below 1).")]
        public int Hide;
        [BoxGroup("Traits"), Tooltip("The first time it drops to half health, these join the fight (a boss's second phase).")]
        public EnemyAsset CallsAtHalfHealth;
        [BoxGroup("Traits"), ShowIf(nameof(CallsAtHalfHealth)), MinValue(1)]
        public int HowMany = 2;

        [BoxGroup("World"), MinValue(1), FormerlySerializedAs("FirstRing"), Tooltip("Biome step where it starts turning up: 1 Meadows, 2 Dark Forest, 3 Swamp, 4 Mountains, 5 Volcano.")]
        public int FirstStep = 1;
        [BoxGroup("World"), Tooltip("Placed by hand only (the Necromancer), never rolled into ordinary groups.")]
        public bool IsBoss;
        [BoxGroup("World"), Tooltip("Only ever raised or called in by another enemy, never rolled into ordinary groups.")]
        public bool SummonOnly;
        [BoxGroup("World"), Tooltip("Loot heroes might pocket when they defeat one.")]
        public List<ItemAsset> Loot = new List<ItemAsset>();

        [AssetsOnly, Tooltip("Optional model. Placeholder shapes are used when empty.")] public GameObject Prefab;

        [Serializable]
        public sealed class Move
        {
            [HorizontalGroup("A"), LabelWidth(40)] public string Name = "Attack";
            [HorizontalGroup("A"), LabelWidth(35)] public EnemyMoveKind Kind;
            [HorizontalGroup("A"), LabelWidth(55), MinValue(0), Tooltip("Damage, or block for Guard.")] public int Amount = 3;
            [HorizontalGroup("B"), LabelWidth(45), ShowIf(nameof(IsAttack))] public MoveTarget Target;
            [HorizontalGroup("B"), LabelWidth(45), ShowIf(nameof(IsAttack))] public StatusType Status;
            [HorizontalGroup("B"), LabelWidth(55), ShowIf(nameof(HasStatus)), MinValue(0)] public int StatusAmount = 1;
            [ShowIf(nameof(IsSummon))] public EnemyAsset Summon;

            bool IsAttack => Kind == EnemyMoveKind.Attack;
            bool HasStatus => IsAttack && Status != StatusType.None;
            bool IsSummon => Kind == EnemyMoveKind.Summon;

            public EnemyMove ToSim() => new EnemyMove
            {
                Name = Name,
                Kind = Kind,
                Amount = Amount,
                Target = Target,
                Status = IsAttack ? Status : StatusType.None,
                StatusAmount = HasStatus ? StatusAmount : 0,
                SummonId = IsSummon && Summon != null ? Summon.Id : null,
            };
        }

        [Serializable]
        public struct DamageModifier
        {
            [HorizontalGroup, HideLabel] public DamageType Type;
            [HorizontalGroup, LabelText("x"), LabelWidth(12), MinValue(0)] public float Multiplier;
        }

        public EnemyDef ToSim() => new EnemyDef
        {
            Id = Id,
            Name = DisplayName,
            Level = Level,
            MaxHp = MaxHp,
            AttackType = AttackType,
            Speed = Speed,
            Moves = Moves.Where(m => m != null).Select(m => m.ToSim()).ToArray(),
            DamageTaken = DamageTaken.GroupBy(d => d.Type).ToDictionary(g => g.Key, g => g.Last().Multiplier),
            DodgeChance = DodgeChance,
            Regen = Regen,
            RegenStoppedBy = RegenStoppedBy.Distinct().ToArray(),
            FirstStep = FirstStep,
            IsBoss = IsBoss,
            SummonOnly = SummonOnly,
            Hide = Hide,
            HalfHpSummonId = CallsAtHalfHealth != null ? CallsAtHalfHealth.Id : null,
            HalfHpSummonCount = CallsAtHalfHealth != null ? HowMany : 0,
            LootItemIds = Loot.Where(l => l != null).Select(l => l.Id).ToArray(),
        };

        public override void Validate(List<string> errors)
        {
            base.Validate(errors);
            if (Moves.Count == 0) errors.Add($"{name}: has no moves");
            if (Moves.Any(m => m != null && m.Kind == EnemyMoveKind.Summon && m.Summon == null)) errors.Add($"{name}: a Summon move has nothing to summon");
        }
    }
}
