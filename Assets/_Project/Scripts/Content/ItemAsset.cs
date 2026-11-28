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
        [Range(1, 5), Tooltip("1 = basic. Stronger heroes expect better and mark you down for less.")] public int Quality = 1;
        [PreviewField] public Sprite Icon;

        public ItemDef ToSim() => new ItemDef { Id = Id, Name = DisplayName, Category = Category, Price = Price, Quality = Quality };
    }
}
