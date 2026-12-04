using System;
using System.Collections.Generic;
using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Serialization;

namespace HeroTown.Content
{
    [CreateAssetMenu(menuName = "Hero Town/Resource Node", order = 1)]
    public sealed class NodeAsset : ContentAsset
    {
        [Required] public ItemAsset Yield;
        [MinValue(1)] public int YieldAmount = 1;
        [MinValue(0.1f), SuffixLabel("seconds"), FormerlySerializedAs("HarvestCooldown"), Tooltip("How long the player takes to gather once by hand.")]
        public float HarvestSeconds = 1f;
        [AssetsOnly, Tooltip("Optional model. Placeholder shapes are used when empty.")] public GameObject Prefab;

        [Serializable]
        public sealed class BiomeModel
        {
            public Biome Biome;
            [AssetsOnly, Required] public GameObject Prefab;
        }

        [TableList, Tooltip("A different model in some biomes (snowy trees in the mountains, dead ones in the Necropolis). Elsewhere it uses Prefab.")]
        public List<BiomeModel> BiomePrefabs = new List<BiomeModel>();

        public NodeDef ToSim() => new NodeDef
        {
            Id = Id,
            Name = DisplayName,
            YieldItemId = Yield != null ? Yield.Id : null,
            YieldAmount = YieldAmount,
            HarvestSeconds = HarvestSeconds,
        };

        public override void Validate(List<string> errors)
        {
            base.Validate(errors);
            Require(errors, Yield, nameof(Yield));
        }
    }
}
