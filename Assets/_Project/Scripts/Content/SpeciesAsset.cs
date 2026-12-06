using System.Collections.Generic;
using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;

namespace HeroTown.Content
{
    /// <summary>
    /// A species heroes can be. Each adds a twist to the hero's class signature card (the class's one-shot card),
    /// so a few pieces of data make every class and species combination play differently.
    /// </summary>
    [CreateAssetMenu(menuName = "Hero Town/Species", order = 8)]
    public sealed class SpeciesAsset : ContentAsset
    {
        [TextArea] public string Description;

        [BoxGroup("Signature twist"), Tooltip("What happens on top of the class's signature card.")]
        public SpeciesTwist Twist;
        [BoxGroup("Signature twist"), Tooltip("Short name, e.g. Stubborn.")]
        public string TwistName;
        [BoxGroup("Signature twist"), TextArea, Tooltip("Shown on the card, e.g. \"Everyone gains 4 block.\"")]
        public string TwistText;
        [BoxGroup("Signature twist"), MinValue(0), Tooltip("The twist's number: block, cards, damage, heal...")]
        public int Amount;

        [BoxGroup("Unlock")] public SpeciesUnlock Unlock;
        [BoxGroup("Unlock"), ShowIf(nameof(Unlock), SpeciesUnlock.Rating), Range(1f, 5f)] public float UnlockRating = 3f;
        [BoxGroup("Unlock"), ShowIf(nameof(Unlock), SpeciesUnlock.Biome)] public Biome UnlockBiome = Biome.DarkForest;

        public SpeciesDef ToSim() => new SpeciesDef
        {
            Id = Id,
            Name = DisplayName,
            Description = Description,
            Twist = Twist,
            TwistName = TwistName,
            TwistText = TwistText,
            Amount = Amount,
            Unlock = Unlock,
            UnlockRating = UnlockRating,
            UnlockBiome = UnlockBiome,
        };

        public override void Validate(List<string> errors)
        {
            base.Validate(errors);
            if (Twist == SpeciesTwist.None) errors.Add($"{name}: has no signature twist");
            if (string.IsNullOrWhiteSpace(TwistText)) errors.Add($"{name}: twist text is empty");
        }
    }
}
