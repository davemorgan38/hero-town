using System;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// Hero equipment in town. Heroes may arrive hoping to upgrade their armour or weapon; a town shop selling a
    /// suitable piece (the right slot and family, a better tier they can use) serves it like any other need. Unlike
    /// needs, a missing upgrade doesn't stop them fighting: they become ready anyway and mark the visit down.
    /// Ready heroes with spare gold also buy a potion to carry into battle, if the town has one on sale.
    /// </summary>
    public sealed partial class GameSession
    {
        /// <summary>The best upgrade for this slot in a building's output that this hero can use, or null.</summary>
        public string BestGearFor(Building building, Hero hero, GearSlot slot) =>
            building.Output.Items
                .Select(s => Content.Items.Get(s.ItemId))
                .Where(i => i.Slot == slot && i.Tier > hero.TierOf(slot) && i.Tier <= hero.MaxGearTier
                            && (slot == GearSlot.Armour || i.Family == hero.WeaponFamily))
                .OrderByDescending(i => i.Tier)
                .Select(i => i.Id)
                .FirstOrDefault();

        /// <summary>A town building selling an upgrade this hero hopes for, and which want it meets.</summary>
        (Building building, GearWant want) GearShopFor(Hero hero)
        {
            foreach (var want in hero.GearWants.Where(w => !w.Met))
            {
                var shop = Buildings.FirstOrDefault(b => b.Map == TownMap && BestGearFor(b, hero, want.Slot) != null);
                if (shop != null) return (shop, want);
            }
            return (null, null);
        }

        /// <summary>Buys the upgrade from the shop they walked to. False if it's gone or they can't afford it.</summary>
        bool BuyGear(Hero hero, Building shop)
        {
            foreach (var want in hero.GearWants.Where(w => !w.Met))
            {
                var itemId = BestGearFor(shop, hero, want.Slot);
                if (itemId == null) continue;
                var item = Content.Items.Get(itemId);
                if (hero.Gold < item.Price)
                {
                    Notify($"{hero.Name} wanted the {item.Name} but couldn't afford it.");
                    want.Met = true; // they've given up on it this visit
                    hero.VisitRatings.Add(2);
                    return true;
                }
                shop.Output.Remove(itemId, 1);
                hero.Gold -= item.Price;
                Gold += item.Price;
                if (want.Slot == GearSlot.Armour) hero.ArmourTier = item.Tier;
                else hero.WeaponTier = item.Tier;
                want.Met = true;
                hero.VisitRatings.Add(RatingFor(hero.Patience));
                Raise(GameEventType.HeroNeedMet, hero, $"{hero.Name} bought the {item.Name} (+{item.Price} gold)");
                return true;
            }
            return false;
        }

        /// <summary>Becoming ready without an upgrade they hoped for: they say so, and it counts against the visit.</summary>
        void NoteMissingGear(Hero hero)
        {
            foreach (var want in hero.GearWants.Where(w => !w.Met && !w.Noted))
            {
                want.Noted = true;
                hero.VisitRatings.Add(2);
                string tier = Gear.Roman(hero.MaxGearTier);
                Notify($"{hero.Name} hoped for {want.Describe} (up to tier {tier}), but nobody in town sells one.");
            }
        }

        /// <summary>A ready hero with spare gold picks up a potion for the fight, if the town has one on sale.</summary>
        void TryBuyPotion(Hero hero)
        {
            if (hero.Consumable != null) return;
            foreach (var shop in Buildings.Where(b => b.Map == TownMap))
            {
                var potion = shop.Output.Items.Select(s => Content.Items.Get(s.ItemId))
                    .FirstOrDefault(i => i.Category == ItemCategory.Potion && i.Price <= hero.Gold);
                if (potion == null) continue;
                shop.Output.Remove(potion.Id, 1);
                hero.Gold -= potion.Price;
                Gold += potion.Price;
                hero.Consumable = potion.Id;
                Raise(GameEventType.HeroNeedMet, hero, $"{hero.Name} bought a {potion.Name} to carry into battle (+{potion.Price} gold)");
                return;
            }
        }
    }
}
