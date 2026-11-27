using System;
using System.Collections.Generic;

namespace HeroTown.Simulation
{
    public readonly struct ItemAmount
    {
        public readonly string ItemId;
        public readonly int Amount;

        public ItemAmount(string itemId, int amount)
        {
            ItemId = itemId;
            Amount = amount;
        }

        public override string ToString() => $"{Amount}x {ItemId}";
    }

    /// <summary>A bag of item stacks. <see cref="StackLimit"/> caps each item type (0 = unlimited).</summary>
    public sealed class Inventory
    {
        readonly Dictionary<string, int> counts = new Dictionary<string, int>();
        readonly List<string> order = new List<string>();

        public int StackLimit { get; }

        public event Action Changed;
        /// <summary>Raised with the item id whenever some of an item is added.</summary>
        public event Action<string> ItemAdded;

        public Inventory(int stackLimit = 0)
        {
            StackLimit = stackLimit;
        }

        public int Count(string itemId) => counts.TryGetValue(itemId, out var n) ? n : 0;

        public bool Has(string itemId, int amount) => Count(itemId) >= amount;

        public bool HasAll(IEnumerable<ItemAmount> items)
        {
            foreach (var item in items)
                if (!Has(item.ItemId, item.Amount)) return false;
            return true;
        }

        public int SpaceFor(string itemId) => StackLimit <= 0 ? int.MaxValue : Math.Max(0, StackLimit - Count(itemId));

        /// <summary>Adds up to <paramref name="amount"/>; returns how many actually fitted.</summary>
        public int Add(string itemId, int amount)
        {
            if (amount <= 0) return 0;
            int added = Math.Min(amount, SpaceFor(itemId));
            if (added == 0) return 0;
            if (!counts.ContainsKey(itemId)) order.Add(itemId);
            counts[itemId] = Count(itemId) + added;
            ItemAdded?.Invoke(itemId);
            Changed?.Invoke();
            return added;
        }

        public bool Remove(string itemId, int amount)
        {
            if (amount <= 0) return true;
            if (!Has(itemId, amount)) return false;
            int left = Count(itemId) - amount;
            if (left == 0)
            {
                counts.Remove(itemId);
                order.Remove(itemId);
            }
            else
            {
                counts[itemId] = left;
            }
            Changed?.Invoke();
            return true;
        }

        /// <summary>Removes every listed amount, or nothing if any is missing.</summary>
        public bool RemoveAll(IReadOnlyList<ItemAmount> items)
        {
            if (!HasAll(items)) return false;
            foreach (var item in items) Remove(item.ItemId, item.Amount);
            return true;
        }

        /// <summary>Stacks in the order they were first added.</summary>
        public IEnumerable<ItemAmount> Items
        {
            get
            {
                foreach (var id in order) yield return new ItemAmount(id, counts[id]);
            }
        }

        public bool IsEmpty => counts.Count == 0;
    }
}
