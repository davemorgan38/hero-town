using System.Collections.Generic;
using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;

namespace HeroTown.Content
{
    /// <summary>A battle card, built from simple parts. Leave a part at zero to skip it.</summary>
    [CreateAssetMenu(menuName = "Hero Town/Card", order = 4)]
    public sealed class CardAsset : ContentAsset
    {
        [MinValue(0)] public int Cost = 1;
        [TextArea] public string Text;

        [BoxGroup("Damage"), MinValue(0), LabelText("Min")] public int DamageMin;
        [BoxGroup("Damage"), MinValue(0), LabelText("Max")] public int DamageMax;
        [BoxGroup("Damage"), LabelText("Type")] public DamageType DamageType;
        [BoxGroup("Damage"), Tooltip("One chosen enemy, or every enemy. Also who gets the status.")] public CardTarget Target;

        [BoxGroup("Support"), MinValue(0)] public int Block;
        [BoxGroup("Support"), MinValue(0)] public int Heal;
        [BoxGroup("Support"), Tooltip("Block and healing go to every hero, not just the card's owner.")] public bool WholeParty;

        [BoxGroup("Status"), Tooltip("Put on the targeted enemies.")] public StatusType Status;
        [BoxGroup("Status"), MinValue(0), ShowIf(nameof(HasStatus)), Tooltip("Rounds (or bleed damage per round).")] public int StatusAmount = 1;

        [BoxGroup("Stamina"), Tooltip("One use: lost for the rest of the battle once played. Make these strong.")] public bool Lost;
        [BoxGroup("Stamina"), ShowIf(nameof(Lost)), Tooltip("The class's signature card: the hero's species adds its twist when it's played.")] public bool Signature;
        [BoxGroup("Stamina"), MinValue(0), Tooltip("Cards put back from the discard pile into the draw pile (recovers stamina; never lost cards).")] public int Recover;
        [BoxGroup("Tempo"), MinValue(0), Tooltip("Energy gained when played: lets the party play more of this round's hand.")] public int GainEnergy;
        [BoxGroup("Tempo"), Tooltip("Returns the last card played this round (not one-shot cards) to the hand, to play again.")] public bool Encore;

        [BoxGroup("Combo"), Tooltip("When the bonus kicks in. Blunt cards also stagger enemies, and any Slash hit on a Staggered enemy does +3, without needing a combo here.")]
        public ComboCondition Combo;
        [BoxGroup("Combo"), ShowIf(nameof(HasCombo)), MinValue(0), Tooltip("Extra damage when the combo holds.")] public int ComboDamage;
        [BoxGroup("Combo"), ShowIf(nameof(HasCombo)), Tooltip("Double damage when the combo holds.")] public bool ComboDouble;
        [BoxGroup("Combo"), ShowIf(nameof(HasCombo)), Tooltip("Combo damage is per stack of the status (Bleed).")] public bool ComboPerStack;
        [BoxGroup("Combo"), ShowIf(nameof(HasCombo)), Tooltip("Costs nothing when the combo holds.")] public bool ComboFree;

        bool HasCombo => Combo != ComboCondition.None;
        bool HasStatus => Status != StatusType.None;

        public CardDef ToSim() => new CardDef
        {
            Id = Id,
            Name = DisplayName,
            Cost = Cost,
            Text = Text,
            DamageMin = DamageMin,
            DamageMax = Mathf.Max(DamageMin, DamageMax),
            DamageType = DamageType,
            Target = Target,
            Block = Block,
            Heal = Heal,
            WholeParty = WholeParty,
            Status = Status,
            StatusAmount = HasStatus ? StatusAmount : 0,
            Lost = Lost,
            Signature = Lost && Signature,
            Recover = Recover,
            GainEnergy = GainEnergy,
            Encore = Encore,
            Combo = Combo,
            ComboDamage = HasCombo ? ComboDamage : 0,
            ComboDouble = HasCombo && ComboDouble,
            ComboPerStack = HasCombo && ComboPerStack,
            ComboFree = HasCombo && ComboFree,
        };

        public override void Validate(List<string> errors)
        {
            base.Validate(errors);
            if (DamageMax < DamageMin) errors.Add($"{name}: damage max is below min");
            if (DamageMax == 0 && Block == 0 && Heal == 0 && Recover == 0 && GainEnergy == 0 && !Encore && Status == StatusType.None) errors.Add($"{name}: does nothing");
            if (string.IsNullOrWhiteSpace(Text)) errors.Add($"{name}: has no card text");
        }
    }
}
