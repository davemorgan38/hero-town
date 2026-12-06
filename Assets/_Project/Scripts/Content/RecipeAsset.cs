using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;

namespace HeroTown.Content
{
    [CreateAssetMenu(menuName = "Hero Town/Recipe", order = 2)]
    public sealed class RecipeAsset : ContentAsset
    {
        public List<ItemStack> Inputs = new List<ItemStack>();
        public ItemStack Output;
        [MinValue(0.1f), SuffixLabel("seconds")] public float CraftSeconds = 3f;

        [BoxGroup("By-product"), Tooltip("Something that sometimes comes along with the output when workers make it (resin when felling trees).")]
        public bool HasByproduct;
        [BoxGroup("By-product"), ShowIf(nameof(HasByproduct))] public ItemStack Byproduct;
        [BoxGroup("By-product"), ShowIf(nameof(HasByproduct)), Range(0f, 1f), Tooltip("Chance per batch.")] public float ByproductChance = 0.2f;

        public RecipeDef ToSim() => new RecipeDef
        {
            Id = Id,
            Name = DisplayName,
            Inputs = Inputs.Select(i => i.ToSim()).ToArray(),
            Output = Output.ToSim(),
            CraftSeconds = CraftSeconds,
            Byproduct = HasByproduct && Byproduct.Item != null ? Byproduct.ToSim() : (ItemAmount?)null,
            ByproductChance = HasByproduct ? ByproductChance : 0f,
        };

        public override void Validate(List<string> errors)
        {
            base.Validate(errors);
            RequireStacks(errors, Inputs, nameof(Inputs));
            RequireStacks(errors, new[] { Output }, nameof(Output));
            if (HasByproduct) RequireStacks(errors, new[] { Byproduct }, nameof(Byproduct));
        }
    }
}
