using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;

namespace HeroTown.Content
{
    [CreateAssetMenu(menuName = "Hero Town/Card", order = 4)]
    public sealed class CardAsset : ContentAsset
    {
        [MinValue(0)] public int Cost = 1;
        public CardEffect Effect;
        [MinValue(0)] public int Amount;
        [TextArea] public string Text;

        public CardDef ToSim() => new CardDef { Id = Id, Name = DisplayName, Cost = Cost, Effect = Effect, Amount = Amount, Text = Text };
    }
}
