using System.Collections.Generic;
using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;

namespace HeroTown.Content
{
    /// <summary>
    /// A card for the town's battle deck (zone battles): militia to put in a slot, or a trick. The town starts with
    /// some copies; class cards are bought with town points once that class's guild is built (or upgraded).
    /// </summary>
    [CreateAssetMenu(menuName = "Hero Town/Town Card", order = 4)]
    public sealed class TownCardAsset : ContentAsset
    {
        [MinValue(0)] public int Cost = 1;
        public BattleCardKind Kind;
        [TextArea] public string Text;

        [BoxGroup("Unit"), ShowIf(nameof(IsUnit)), MinValue(1)] public int MaxHp = 6;
        [BoxGroup("Unit"), ShowIf(nameof(IsUnit)), MinValue(0)] public int Attack = 2;
        [BoxGroup("Unit"), ShowIf(nameof(IsUnit))] public DamageType AttackType = DamageType.Blunt;
        [BoxGroup("Unit"), ShowIf(nameof(IsUnit)), MinValue(0)] public int Shield;
        [BoxGroup("Unit"), ShowIf(nameof(IsUnit)), MinValue(0), Tooltip("Hits back for this much when struck.")] public int Retaliate;
        [BoxGroup("Unit"), ShowIf(nameof(IsUnit)), MinValue(1), Tooltip("How many of the nearest foes each attack hits.")] public int MultiTarget = 1;

        [BoxGroup("Effect"), HideIf(nameof(IsUnitOrMove)), MinValue(0), Tooltip("Damage, healing, or how much the stat goes up.")] public int Amount = 3;
        [BoxGroup("Effect"), ShowIf(nameof(IsModifier))] public UnitStat Stat;
        [BoxGroup("Effect"), ShowIf(nameof(IsDamage))] public DamageType DamageType = DamageType.Blunt;

        [BoxGroup("Unlock"), Tooltip("The class whose guild sells it. Empty: a general card.")] public HeroClassAsset HeroClass;
        [BoxGroup("Unlock"), MinValue(0), Tooltip("Guild level that unlocks it for buying (1 = once built). 0 = not sold: starting cards only.")] public int GuildLevel;
        [BoxGroup("Unlock"), MinValue(0), Tooltip("Town points per copy.")] public int Price = 1;
        [BoxGroup("Unlock"), MinValue(0), Tooltip("Copies the town owns from the start (the Starter deck is made of these).")] public int StarterCopies;

        bool IsUnit => Kind == BattleCardKind.Unit;
        bool IsModifier => Kind == BattleCardKind.Modifier;
        bool IsDamage => Kind == BattleCardKind.Damage;
        bool IsUnitOrMove => Kind == BattleCardKind.Unit || Kind == BattleCardKind.Move;

        public BattleCardDef ToSim() => new BattleCardDef
        {
            Id = Id,
            Name = DisplayName,
            Cost = Cost,
            Kind = Kind,
            Text = Text,
            Unit = IsUnit
                ? new UnitStats { MaxHp = MaxHp, Attack = Attack, AttackType = AttackType, Shield = Shield, Retaliate = Retaliate, MultiTarget = Mathf.Max(1, MultiTarget) }
                : null,
            Stat = Stat,
            Amount = IsUnitOrMove ? 0 : Amount,
            DamageType = DamageType,
            ClassId = HeroClass != null ? HeroClass.Id : null,
            GuildLevel = GuildLevel,
            Price = Price,
            StarterCopies = StarterCopies,
        };

        public override void Validate(List<string> errors)
        {
            base.Validate(errors);
            if (string.IsNullOrWhiteSpace(Text)) errors.Add($"{name}: has no card text");
            if (!IsUnitOrMove && Amount == 0) errors.Add($"{name}: does nothing (Amount is 0)");
            if (GuildLevel > 0 && HeroClass == null) errors.Add($"{name}: sold at a guild level but has no class");
            if (GuildLevel == 0 && StarterCopies == 0) errors.Add($"{name}: not sold and not a starting card, so the town can never have it");
        }
    }
}
