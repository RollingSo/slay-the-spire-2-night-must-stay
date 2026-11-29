using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace NightMustStay.Core.Models.Power;

public sealed class DuchessMomentZeroSkillDiscountPower : PowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (card.Owner?.Creature != Owner || card.Type != CardType.Skill || DuchessMomentPower.Current(Owner.Player) != 0)
            return false;
        modifiedCost = System.Math.Max(0, originalCost - Amount);
        return modifiedCost != originalCost;
    }
}

public sealed class DuchessMomentEffectConcealmentPower : PowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public async Task OnMomentEffect(PlayerChoiceContext context, CardModel source)
    {
        Flash();
        await PowerCmd.Apply<DuchessConcealmentPower>(context, Owner, Amount, Owner, source);
    }
}

public abstract class DuchessMomentPlayPower : PowerModel
{
    protected override object InitInternalData() => new HashSet<CardPlay>();
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override Task BeforeCardPlayed(CardPlay play)
    {
        if (play.Card.Owner?.Creature == Owner && Matches(play, DuchessMomentPower.Current(Owner.Player)))
            GetInternalData<HashSet<CardPlay>>().Add(play);
        return Task.CompletedTask;
    }

    public override Task AfterCardPlayed(PlayerChoiceContext context, CardPlay play)
    {
        if (!GetInternalData<HashSet<CardPlay>>().Remove(play))
            return Task.CompletedTask;
        Flash();
        return Reward(context, play);
    }

    protected abstract bool Matches(CardPlay play, int moment);
    protected abstract Task Reward(PlayerChoiceContext context, CardPlay play);
}

public sealed class DuchessMomentThreeSkillConcealmentPower : DuchessMomentPlayPower
{
    protected override bool Matches(CardPlay play, int moment) => moment == 3 && play.Card.Type == CardType.Skill;

    protected override async Task Reward(PlayerChoiceContext context, CardPlay play) =>
        await PowerCmd.Apply<DuchessConcealmentPower>(context, Owner, Amount, Owner, play.Card);
}

public sealed class DuchessMomentMatchingCostDrawPower : DuchessMomentPlayPower
{
    protected override bool Matches(CardPlay play, int moment) => play.Resources.EnergyValue == moment;

    protected override Task Reward(PlayerChoiceContext context, CardPlay play) =>
        CardPileCmd.Draw(context, Amount, Owner.Player);
}

public sealed class DuchessEternalFormPower : PowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public async Task OnMomentEffect()
    {
        Flash();
        await PlayerCmd.GainEnergy(Amount, Owner.Player);
    }
}

public sealed class DuchessShadowSwordPower : PowerModel
{
    [SavedProperty]
    public decimal AppliedStrength { get; set; }
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override Task AfterApplied(Creature applier, CardModel cardSource) =>
        Synchronize(new BlockingPlayerChoiceContext());

    public override Task AfterPowerAmountChanged(PlayerChoiceContext context, PowerModel power,
        decimal amount, Creature applier, CardModel cardSource) =>
        power.Owner == Owner && (power is DuchessConcealmentPower || power == this)
            ? Synchronize(context) : Task.CompletedTask;

    public async Task Synchronize(PlayerChoiceContext context)
    {
        decimal desired = Owner.GetPower<DuchessConcealmentPower>() is { Amount: > 0 } ? Amount : 0;
        decimal delta = desired - AppliedStrength;
        if (delta == 0) return;
        AppliedStrength = desired;
        await PowerCmd.Apply<StrengthPower>(context, Owner, delta, Owner, null);
    }

    public override async Task AfterRemoved(Creature oldOwner)
    {
        decimal previous = AppliedStrength;
        AppliedStrength = 0;
        if (previous != 0)
            await PowerCmd.Apply<StrengthPower>(new BlockingPlayerChoiceContext(), oldOwner, -previous, oldOwner, null);
    }
}
