using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;

namespace HeroTown.Content
{
    [CreateAssetMenu(menuName = "Hero Town/Item", order = 0)]
    public sealed class ItemAsset : ContentAsset
    {
        public ItemCategory Category;
        [MinValue(0), Tooltip("What a hero pays to consume one in town.")] public int Price = 1;
        [PreviewField] public Sprite Icon;

        public ItemDef ToSim() => new ItemDef { Id = Id, Name = DisplayName, Category = Category, Price = Price };
    }
}
