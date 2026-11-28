using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;

namespace HeroTown.Content
{
    [CreateAssetMenu(menuName = "Hero Town/Hero", order = 5)]
    public sealed class HeroAsset : ContentAsset
    {
        [BoxGroup("Who")] public string Species = "Human";
        [BoxGroup("Who")] public string HeroClass = "Fighter";
        [BoxGroup("Who"), Range(1, 20)] public int Level = 1;

        [BoxGroup("Combat"), MinValue(1)] public int MaxHp = 10;
        [BoxGroup("Combat"), MinValue(0)] public int Attack = 1;
        [BoxGroup("Combat"), MinValue(1), SuffixLabel("rounds")] public int AttackInterval = 1;
        [BoxGroup("Combat"), Tooltip("The kind of damage their own attack does.")] public DamageType AttackType = DamageType.Slash;
        [BoxGroup("Combat"), Range(0, 5), Tooltip("Faster units act earlier in the round.")] public int Speed = 2;
        [BoxGroup("Combat")] public bool Ranged;
        [BoxGroup("Combat")] public CombatRow PreferredRow;
        [BoxGroup("Combat"), Tooltip("Cards this hero adds to the battle deck. Duplicates allowed.")]
        public List<CardAsset> Cards = new List<CardAsset>();

        [BoxGroup("Town"), Tooltip("What they want before they'll fight. Any item that meets the need will do.")]
        public List<NeedType> Needs = new List<NeedType>();
        [BoxGroup("Town"), MinValue(0)] public int Gold = 10;
        [BoxGroup("Town"), MinValue(0), Tooltip("Patience lost per game hour while waiting (1 = the whole meter). 0 = endlessly patient.")]
        public float PatienceDrainPerHour = 0.25f;
        [BoxGroup("Town"), MinValue(0.1f), SuffixLabel("tiles/sec")] public float WalkSpeed = 1.5f;
        [BoxGroup("Town"), TextArea] public string VictoryQuote;

        [AssetsOnly, Tooltip("Optional model. Placeholder shapes are used when empty.")] public GameObject Prefab;

        public HeroDef ToSim() => new HeroDef
        {
            Id = Id,
            Name = DisplayName,
            Species = Species,
            HeroClass = HeroClass,
            Level = Level,
            MaxHp = MaxHp,
            Attack = Attack,
            AttackInterval = AttackInterval,
            AttackType = AttackType,
            Speed = Speed,
            Ranged = Ranged,
            PreferredRow = PreferredRow,
            Needs = Needs.ToArray(),
            Gold = Gold,
            PatienceDrainPerHour = PatienceDrainPerHour,
            WalkSpeed = WalkSpeed,
            CardIds = Cards.Where(c => c != null).Select(c => c.Id).ToArray(),
            VictoryQuote = string.IsNullOrWhiteSpace(VictoryQuote) ? null : VictoryQuote,
        };

        public override void Validate(List<string> errors)
        {
            base.Validate(errors);
            if (Cards.Count == 0) errors.Add($"{name}: has no cards");
            if (Cards.Any(c => c == null)) errors.Add($"{name}: Cards has an empty slot");
        }
    }
}
