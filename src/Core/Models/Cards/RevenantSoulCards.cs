using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using NightMustStay.Core.Models.Power;
using NightMustStay.Core.Models.Revenant;

using NightMustStay.Core.Nodes.Vfx;

namespace NightMustStay.Core.Models.Cards;

public sealed class BurnLife : CardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar("SummonDamage", 12m, ValueProp.Unpowered),
        new BlockVar(8m, ValueProp.Move),
        new EnergyVar(2),
    };

    public override bool GainsBlock => true;
    protected override bool IsPlayable => GetSummonTargets().Any();
    public override string PortraitPath => "res://revenant_assets/cards/burn_life.png";

    // The native single-target input path also works in solo combat.
    public BurnLife() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    internal IEnumerable<Creature> GetSummonTargets() => Owner == null
        ? Enumerable.Empty<Creature>()
        : RevenantSummonManager.For(Owner).GetLivingSummons()
            .Where(summon => summon.CombatState == Owner.Creature.CombatState);

    internal bool IsValidSummonTarget(Creature target) => target != null && GetSummonTargets().Contains(target);

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay cardPlay)
    {
        if (!IsValidSummonTarget(cardPlay.Target))
            return;

        await NightMustStay.Core.Compatibility.Sts2BranchCompat.Damage(
            context, cardPlay.Target, DynamicVars["SummonDamage"].BaseValue, ValueProp.Unpowered, Owner.Creature, this);
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
        await PlayerCmd.GainEnergy(DynamicVars.Energy.IntValue, Owner);
    }

    protected override void OnUpgrade() { DynamicVars.Block.UpgradeValueBy(1m); DynamicVars.Energy.UpgradeValueBy(1m); }
}

public sealed class SoulChargingClaw : CardModel, IRevenantChargeCard
{
    private bool _chargeComplete;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(5m, ValueProp.Move),
        new PowerVar<FreezePower>("Freeze", 2m),
        new BoolVar("Ready"),
    };

    [SavedProperty]
    public bool ChargeComplete
    {
        get => _chargeComplete;
        set
        {
            AssertMutable();
            _chargeComplete = value;
            ((BoolVar)DynamicVars["Ready"]).BoolVal = value;
        }
    }
    public bool IsChargeComplete => ChargeComplete;
    public override string PortraitPath => "res://revenant_assets/cards/soul_charging_claw.png";
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new IHoverTip[]
    {
        HoverTipFactory.FromPower<FreezePower>(),
        new CardHoverTip(CreateOppositeChargePreview()),
    };

    public SoulChargingClaw() : base(0, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override void AddExtraArgsToDescription(LocString description) =>
        RevenantCardHelpers.AddChargeStateDescription(this, description, IsChargeComplete);

    private SoulChargingClaw CreateOppositeChargePreview()
    {
        var preview = (SoulChargingClaw)MutableClone();
        preview.SetChargePreviewState(!IsChargeComplete);
        return preview;
    }

    private void SetChargePreviewState(bool complete)
    {
        ChargeComplete = complete;
    }

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        if (!IsChargeComplete && cardPlay.Target == Owner.Creature)
        {
            await CompleteCharge(context);
            return;
        }

        bool wasCharged = IsChargeComplete;
        ChargeComplete = false;

        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).CompatFromCard(this).WithRevenantFx(this, cardPlay.Target).Targeting(cardPlay.Target).Execute(context);
        if (wasCharged && cardPlay.Target.IsAlive)
        {
            await PowerCmd.Apply<FreezePower>(
                context,
                cardPlay.Target,
                DynamicVars["Freeze"].BaseValue,
                Owner.Creature,
                this);
            await RevenantSummonManager.For(Owner).NotifyChargedCardPlayed(context);
        }
    }

    public async Task CompleteCharge(PlayerChoiceContext context)
    {
        if (IsChargeComplete)
            return;
        ChargeComplete = true;
        await RevenantSummonManager.For(Owner).NotifyChargeCompleted(this);
        await ChargeReturnPower.Schedule(context, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(1m);
        DynamicVars["Freeze"].UpgradeValueBy(1m);
    }
}

public sealed class GazeBeyond : CardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new PowerVar<VulnerablePower>("Vulnerable", 2m),

    };

    public override string PortraitPath => "res://revenant_assets/cards/gaze_beyond.png";
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new IHoverTip[]
    {
        HoverTipFactory.FromPower<VulnerablePower>(),

    };

    public GazeBeyond() : base(3, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay cardPlay)
    {
        await PowerCmd.Apply<VulnerablePower>(
            context,
            CombatState.HittableEnemies,
            DynamicVars["Vulnerable"].BaseValue,
            Owner.Creature,
            this);

    }

    public override Task AfterCardChangedPilesLate(CardModel card, PileType oldPileType, AbstractModel source) =>
        card == this
            ? RevenantCardHelpers.AutoPlayWhenRecovered(this, oldPileType)
            : Task.CompletedTask;

    protected override void OnUpgrade()
    {
        DynamicVars["Vulnerable"].UpgradeValueBy(1m);

    }
}
