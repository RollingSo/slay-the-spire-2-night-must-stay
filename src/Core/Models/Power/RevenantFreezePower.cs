using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;

namespace NightMustStay.Core.Models.Power;

public sealed class FreezePower : PowerModel
{
    public override PowerType Type => PowerType.Debuff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext context,
        CombatSide side,
        IEnumerable<Creature> creatures)
    {
        if (side != Owner.Side || !creatures.Contains(Owner))
            return;

        if (Amount <= 1m)
            await PowerCmd.Remove(this);
        else
            await PowerCmd.ModifyAmount(context, this, -1m, Applier, null);
    }
}

/// <summary>
/// Remembers cards played on the Revenant to activate Charge. The card follows
/// the normal play flow into the discard pile, so it can be recovered early;
/// at the start of the next turn it is returned from any combat pile. This also
/// covers the draw pile when the discard pile was shuffled before this power
/// resolves. Moving it with CardPileCmd deliberately fires the normal pile
/// change hooks.
/// </summary>
public sealed class ChargeReturnPower : PowerModel
{
    private sealed class Data
    {
        public readonly List<CardModel> Cards = new();
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    protected override bool IsVisibleInternal => false;

    protected override object InitInternalData() => new Data();

    public static async Task Schedule(PlayerChoiceContext context, CardModel card)
    {
        Creature owner = card.Owner.Creature;
        ChargeReturnPower power = owner.GetPower<ChargeReturnPower>();
        if (power == null)
        {
            power = await PowerCmd.Apply<ChargeReturnPower>(
                context,
                owner,
                1m,
                owner,
                card);
        }
        power?.Remember(card);
    }

    public override Task AfterApplied(Creature applier, CardModel cardSource)
    {
        Remember(cardSource);
        return Task.CompletedTask;
    }

    private void Remember(CardModel card)
    {
        if (card != null && !GetInternalData<Data>().Cards.Contains(card))
            GetInternalData<Data>().Cards.Add(card);
    }

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> creatures,
        ICombatState combatState)
    {
        if (side != Owner.Side || !creatures.Contains(Owner))
            return;

        foreach (CardModel card in GetInternalData<Data>().Cards.ToArray())
        {
            if (card?.Pile != null
                && card.Pile.Type.IsCombatPile()
                && card.Pile.Type != PileType.Hand)
                await CardPileCmd.Add(card, PileType.Hand);
        }

        await PowerCmd.Remove(this);
    }
}
