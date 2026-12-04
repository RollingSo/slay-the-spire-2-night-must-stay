using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

using NightMustStay.Core.Nodes.Vfx;

namespace NightMustStay.Core.Models.Cards;

public sealed class CursedClawCombo : CardModel
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Ethereal };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(5m, ValueProp.Move),
    };

    public override string PortraitPath =>
        "res://revenant_assets/cards/cursed_claw_combo.png";

    public CursedClawCombo()
        : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy)
    {
    }

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
            .CompatFromCard(this).WithRevenantFx(this, cardPlay.Target)
            .Targeting(cardPlay.Target)
            .WithHitCount(2)
            .Execute(context);

        var draw = PileType.Draw.GetPile(Owner);
        if (draw.Cards.Count > 0)
        {
            var selected = await CardSelectCmd.FromCombatPile(context, draw, Owner,
                new CardSelectorPrefs(SelectionScreenPrompt, 1));
            foreach (var card in selected)
                if (card.Owner == Owner && card.Pile?.Type == PileType.Draw)
                    await CardCmd.Discard(context, card);
        }
    }

    protected override void OnUpgrade() =>
        DynamicVars.Damage.UpgradeValueBy(2m);
}

public abstract class RevenantHaloCard : CardModel
{
    protected RevenantHaloCard(int cost, CardRarity rarity, TargetType targetType)
        : base(cost, CardType.Attack, rarity, targetType) { }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Ethereal };

    public override async Task AfterSideTurnStart(
        CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (Pile?.Type != PileType.Discard || Owner?.Creature is not { } owner
            || side != owner.Side || !participants.Contains(owner))
            return;

        await CardPileCmd.Add(this, PileType.Hand);
        if (Pile?.Type == PileType.Hand)
            RevenantAttackEffects.PlayHaloReturn(this);
    }
}

public sealed class Halo : RevenantHaloCard
{
    private ICombatState _lastCombatState;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(6m, ValueProp.Move),
        new DynamicVar("Growth", 4m),
    };

    public override string PortraitPath =>
        "res://revenant_assets/cards/halo.png";

    public Halo()
        : base(1, CardRarity.Common, TargetType.AnyEnemy)
    {
    }

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay cardPlay)
    {
        if (!ReferenceEquals(_lastCombatState, CombatState))
        {
            _lastCombatState = CombatState;
            DynamicVars.Damage.BaseValue = 6m;
        }

        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
            .CompatFromCard(this).WithRevenantFx(this, cardPlay.Target)
            .Targeting(cardPlay.Target)
            .Execute(context);

        IncreaseDamageForCurrentCombat();
    }

    public void IncreaseDamageForCurrentCombat() =>
        DynamicVars.Damage.BaseValue += DynamicVars["Growth"].BaseValue;

    protected override void OnUpgrade() =>
        DynamicVars["Growth"].UpgradeValueBy(3m);
}
