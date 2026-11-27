using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;

namespace HeroTown.Content
{
    [CreateAssetMenu(menuName = "Hero Town/Enemy", order = 6)]
    public sealed class EnemyAsset : ContentAsset
    {
        [Range(1, 20)] public int Level = 1;
        [MinValue(1)] public int MaxHp = 8;
        [MinValue(0)] public int Attack = 2;
        [MinValue(1), SuffixLabel("rounds")] public int AttackInterval = 1;
        [AssetsOnly, Tooltip("Optional model. Placeholder shapes are used when empty.")] public GameObject Prefab;

        public EnemyDef ToSim() => new EnemyDef { Id = Id, Name = DisplayName, Level = Level, MaxHp = MaxHp, Attack = Attack, AttackInterval = AttackInterval };
    }
}
