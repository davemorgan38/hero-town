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

        public RecipeDef ToSim() => new RecipeDef
        {
            Id = Id,
            Name = DisplayName,
            Inputs = Inputs.Select(i => i.ToSim()).ToArray(),
            Output = Output.ToSim(),
            CraftSeconds = CraftSeconds,
        };

        public override void Validate(List<string> errors)
        {
            base.Validate(errors);
            RequireStacks(errors, Inputs, nameof(Inputs));
            RequireStacks(errors, new[] { Output }, nameof(Output));
        }
    }
}
