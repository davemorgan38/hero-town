using System.Collections.Generic;
using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;

namespace HeroTown.Content
{
    [CreateAssetMenu(menuName = "Hero Town/Resource Node", order = 1)]
    public sealed class NodeAsset : ContentAsset
    {
        [Required] public ItemAsset Yield;
        [MinValue(1)] public int YieldAmount = 1;
        [MinValue(0), SuffixLabel("seconds")] public float HarvestCooldown = 0.4f;
        [AssetsOnly, Tooltip("Optional model. Placeholder shapes are used when empty.")] public GameObject Prefab;

        public NodeDef ToSim() => new NodeDef
        {
            Id = Id,
            Name = DisplayName,
            YieldItemId = Yield != null ? Yield.Id : null,
            YieldAmount = YieldAmount,
            HarvestCooldown = HarvestCooldown,
        };

        public override void Validate(List<string> errors)
        {
            base.Validate(errors);
            Require(errors, Yield, nameof(Yield));
        }
    }
}
