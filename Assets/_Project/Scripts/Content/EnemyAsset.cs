using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;

namespace HeroTown.Content
{
    [CreateAssetMenu(menuName = "Hero Town/Enemy", order = 6)]
    public sealed class EnemyAsset : ContentAsset
    {
        [Range(1, 20), Tooltip("Base level. Further rings of the world add levels, each making it about 35% stronger.")]
        public int Level = 1;
        [MinValue(1)] public int MaxHp = 8;
        [MinValue(0)] public int Attack = 2;
        [MinValue(1), SuffixLabel("rounds")] public int AttackInterval = 1;

        [BoxGroup("World"), MinValue(1), Tooltip("Ring of the world map (distance from town) where it starts turning up.")]
        public int FirstRing = 1;
        [BoxGroup("World"), Tooltip("Placed by hand only (the Necromancer), never rolled into ordinary groups.")]
        public bool IsBoss;
        [BoxGroup("World"), Tooltip("Loot heroes might pocket when they defeat one.")]
        public List<ItemAsset> Loot = new List<ItemAsset>();

        [AssetsOnly, Tooltip("Optional model. Placeholder shapes are used when empty.")] public GameObject Prefab;

        public EnemyDef ToSim() => new EnemyDef
        {
            Id = Id,
            Name = DisplayName,
            Level = Level,
            MaxHp = MaxHp,
            Attack = Attack,
            AttackInterval = AttackInterval,
            FirstRing = FirstRing,
            IsBoss = IsBoss,
            LootItemIds = Loot.Where(l => l != null).Select(l => l.Id).ToArray(),
        };
    }
}
