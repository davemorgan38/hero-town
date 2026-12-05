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

        [BoxGroup("Equipment"), Tooltip("Armour or a weapon heroes can buy to upgrade their gear.")] public bool IsGear;
        [BoxGroup("Equipment"), ShowIf(nameof(IsGear))] public GearSlot Slot;
        [BoxGroup("Equipment"), ShowIf(nameof(IsGear)), Range(1, Gear.TopTier), Tooltip("Heroes can use it from level 1 (I), 4 (II), 8 (III), 13 (IV) or 18 (V).")]
        public int Tier = 2;
        [BoxGroup("Equipment"), ShowIf("@IsGear && Slot == GearSlot.Weapon"), Tooltip("Which classes can use it.")] public WeaponFamily Family;

        public ItemDef ToSim() => new ItemDef
        {
            Id = Id, Name = DisplayName, Category = Category, Price = Price, Quality = Quality,
            Slot = IsGear ? Slot : (GearSlot?)null, Tier = IsGear ? Tier : 1, Family = Family,
        };
    }
}
