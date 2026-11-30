using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using NightMustStay.Core.Models.Cards;
using NightMustStay.Core.Models.Power;
using NightMustStay.Core.Models.Revenant;

internal static class RevenantCardBalanceRegression
{
    private static readonly List<(CardModel Card, Creature? Target)> AutoPlays = new();

    public static void Run()
    {
        var graveRob = ModelDb.Card<GraveRob>().ToMutable();
        if (!graveRob.Keywords.Contains(CardKeyword.Exhaust) || graveRob.DynamicVars.Cards.IntValue != 1)
            throw new Exception("Grave Rob must start with Exhaust and Recover 1.");
        NightMustStay.Core.Compatibility.Sts2BranchCompat.UpgradeInternal(graveRob);
        if (graveRob.Keywords.Contains(CardKeyword.Exhaust) || graveRob.DynamicVars.Cards.IntValue != 1)
            throw new Exception("Grave Rob+ must only remove Exhaust.");
        if (ModelDb.Card<SoulReturn>().Rarity != CardRarity.Uncommon)
            throw new Exception("Soul Return must be Uncommon.");

        var gurranq = (GurranqBeastClaw)ModelDb.Card<GurranqBeastClaw>().ToMutable();
        gurranq.ChargeComplete = true;
        NightMustStay.Core.Compatibility.Sts2BranchCompat.UpgradeInternal(gurranq);
        if (gurranq.DynamicVars.Damage.BaseValue != 32 || gurranq.DynamicVars["ChargeDamage"].BaseValue != 15)
            throw new Exception("Upgrading a charged Gurranq's Beast Claw must raise its current damage to 32 with a 15-point bonus.");
        gurranq.ChargeComplete = false;
        if (gurranq.DynamicVars.Damage.BaseValue != 17)
            throw new Exception("Spending Charge on Gurranq's Beast Claw+ must restore its 17 base damage.");

        foreach (bool upgraded in new[] { false, true })
        {
            var hammer = ModelDb.Card<FormationBreakerHammer>().ToMutable();
            var wrath = ModelDb.Card<GiantSkeletonWrath>().ToMutable();
            var claw = ModelDb.Card<SoulChargingClaw>().ToMutable();
            var spear = ModelDb.Card<AncientDragonSpear>().ToMutable();
            if (upgraded)
            {
                NightMustStay.Core.Compatibility.Sts2BranchCompat.UpgradeInternal(hammer);
                NightMustStay.Core.Compatibility.Sts2BranchCompat.UpgradeInternal(wrath);
                NightMustStay.Core.Compatibility.Sts2BranchCompat.UpgradeInternal(claw);
                NightMustStay.Core.Compatibility.Sts2BranchCompat.UpgradeInternal(spear);
            }
            if (hammer.Type != CardType.Attack || hammer.TargetType != TargetType.AnyEnemy
                || hammer.DynamicVars["Vulnerable"].IntValue != 2
                || hammer.DynamicVars["FamilyDamage"].BaseValue != (upgraded ? 33 : 22)
                || hammer.Keywords.Contains(CardKeyword.Retain))
                throw new Exception("Formation Breaker Hammer must apply Vulnerable 2 and have 22/33 targeted Family damage.");
            if (wrath.Type != CardType.Skill || wrath.TargetType != TargetType.Self
                || wrath.DynamicVars.Repeat.IntValue != (upgraded ? 3 : 2))
                throw new Exception("Giant Skeleton Wrath must be an untargeted Skill with 2/3 Resonance triggers.");
            if (claw.EnergyCost.GetResolved() != 0 || claw.DynamicVars.Damage.BaseValue != (upgraded ? 6 : 5)
                || claw.DynamicVars["Freeze"].IntValue != (upgraded ? 3 : 2))
                throw new Exception("Soul-Charging Claw must cost 0, deal 5/6 damage and apply 2/3 charged Freeze.");
            if (spear.EnergyCost.GetResolved() != 2 || spear.DynamicVars.Damage.BaseValue != (upgraded ? 10 : 9)
                || spear.DynamicVars["Vulnerable"].IntValue != (upgraded ? 3 : 2)
                || !spear.Keywords.Contains(CardKeyword.Exhaust))
                throw new Exception("Ancient Dragons' Lightning Spear must cost 2, deal 9/10, apply 2/3 Vulnerable and Exhaust.");
        }

        VerifyTargetsAndRecover();
        VerifyGoldenOrder();
        Console.WriteLine("PASS: Revenant card upgrades, Burn Life summon targeting, and Ancient Dragons' Lightning Spear recovery autoplay.");
    }

    private static int _goldenOrderEnergy;

    private static void VerifyGoldenOrder()
    {
        var harmony = new HarmonyLib.Harmony("night-must-stay.tests.golden-order");
        harmony.Patch(AccessTools.Method(typeof(PlayerCmd), nameof(PlayerCmd.GainEnergy)),
            prefix: new HarmonyMethod(typeof(RevenantCardBalanceRegression), nameof(CaptureGoldenOrderEnergy)));
        var combat = new CombatState();
        var history = CombatManager.Instance.History;
        try
        {
            var player = TrackingArrowRegression.MakePlayer();
            var ally = TrackingArrowRegression.MakePlayer();
            var owner = new Creature(player, 70, 70) { CombatState = combat };
            var teammate = new Creature(ally, 70, 70) { CombatState = combat };
            AccessTools.Field(typeof(Player), "<Creature>k__BackingField").SetValue(player, owner);
            AccessTools.Field(typeof(Player), "<Creature>k__BackingField").SetValue(ally, teammate);
            var power = ModelDb.Power<GoldenOrderPower>().ToMutable();
            AccessTools.PropertySetter(typeof(PowerModel), nameof(PowerModel.Owner)).Invoke(power, [owner]);
            power.SetAmount(1, false);
            var ethereal = ModelDb.Card<ThreefoldHalo>().ToMutable();
            var allyEthereal = ModelDb.Card<ThreefoldHalo>().ToMutable();
            var ordinary = ModelDb.Card<GoldenOrder>().ToMutable();
            ethereal.Owner = ordinary.Owner = player;
            allyEthereal.Owner = ally;
            _goldenOrderEnergy = 0;
            history.Clear();
            Play(ordinary, 0);
            Play(allyEthereal, 0);
            Play(ethereal, 1);
            Play(ethereal, 1);
            combat.RoundNumber++;
            Play(ethereal, 2);

            void Play(CardModel card, int expectedEnergy)
            {
                var play = TrackingArrowRegression.MakePlay(card, card.Owner);
                history.CardPlayStarted(combat, play);
                power.AfterCardPlayed(null!, play).GetAwaiter().GetResult();
                if (_goldenOrderEnergy != expectedEnergy)
                    throw new Exception("Golden Order must grant energy on the owner's first Ethereal play each turn.");
            }
        }
        finally
        {
            history.Clear();
            harmony.UnpatchAll(harmony.Id);
        }
    }

    private static bool CaptureGoldenOrderEnergy(decimal amount, ref Task __result)
    {
        _goldenOrderEnergy += (int)amount;
        __result = Task.CompletedTask;
        return false;
    }

    private static void VerifyTargetsAndRecover()
    {
        var harmony = new HarmonyLib.Harmony("night-must-stay.tests.revenant-card-balance");
        var assembly = typeof(BurnLife).Assembly;
        foreach (string patch in new[] { "AdvanceAndRetreatTargetValidationPatch", "RevenantBurnLifeAutoTargetPatch" })
            harmony.CreateClassProcessor(assembly.GetType($"NightMustStay.Core.Patches.{patch}")!).Patch();
        harmony.Patch(AccessTools.Method(typeof(CardCmd), nameof(CardCmd.AutoPlay)),
            prefix: new HarmonyMethod(typeof(RevenantCardBalanceRegression), nameof(CaptureAutoPlay))
                { priority = Priority.Last });
        var combat = new CombatState();
        var player = TrackingArrowRegression.MakePlayer();
        var owner = new Creature(player, 70, 70) { CombatState = combat };
        AccessTools.Field(typeof(Player), "<Creature>k__BackingField").SetValue(player, owner);
        var manager = RevenantSummonManager.For(player);
        try
        {
            var burn = ModelDb.Card<BurnLife>().ToMutable();
            burn.Owner = player;
            var playable = AccessTools.PropertyGetter(typeof(BurnLife), "IsPlayable");
            if (burn.TargetType != TargetType.AnyEnemy || burn.DynamicVars["SummonDamage"].IntValue != 12
                || (bool)playable.Invoke(burn, null)!)
                throw new Exception("Burn Life must use a single target for 12 damage and require a summon.");
            AutoPlays.Clear();
            CardCmd.AutoPlay(null!, burn, null).GetAwaiter().GetResult();
            if (AutoPlays.Count != 0)
                throw new Exception("Burn Life must not autoplay without a summon.");

            var family = new Creature(player, 6, 6) { CombatState = combat };
            var necro = new Creature(player, 20, 20) { CombatState = combat };
            var departedNecro = new Creature(player, 20, 20);
            var foreign = new Creature(TrackingArrowRegression.MakePlayer(), 6, 6) { CombatState = combat };
            AccessTools.Field(typeof(RevenantSummonManager), "_familyCreature").SetValue(manager, family);
            manager.RegisterNecro(new RevenantNecro { SourceMonster = null!, Creature = necro });
            manager.RegisterNecro(new RevenantNecro { SourceMonster = null!, Creature = departedNecro });
            if (!(bool)playable.Invoke(burn, null)! || !burn.IsValidTarget(family) || !burn.IsValidTarget(necro)
                || burn.IsValidTarget(departedNecro) || burn.IsValidTarget(owner) || burn.IsValidTarget(foreign)
                || burn.IsValidTarget(null))
                throw new Exception("Burn Life may target only the owner's living summons in this combat.");
            CardCmd.AutoPlay(null!, burn, necro).GetAwaiter().GetResult();
            CardCmd.AutoPlay(null!, burn, null).GetAwaiter().GetResult();
            if (!AutoPlays.SequenceEqual(new (CardModel, Creature?)[] { (burn, necro), (burn, family) }))
                throw new Exception("Burn Life autoplay must keep a valid target or choose an eligible summon.");

            var spear = ModelDb.Card<AncientDragonSpear>().ToMutable();
            spear.Owner = player;
            var hand = PileType.Hand.GetPile(player);
            hand.AddInternal(spear, silent: true);
            AutoPlays.Clear();
            spear.AfterCardChangedPiles(spear, PileType.Draw, null!).GetAwaiter().GetResult();
            spear.AfterCardChangedPiles(burn, PileType.Discard, null!).GetAwaiter().GetResult();
            spear.AfterCardChangedPiles(spear, PileType.Discard, null!).GetAwaiter().GetResult();
            if (!AutoPlays.SequenceEqual(new (CardModel, Creature?)[] { (spear, null) }))
                throw new Exception("Only the spear's own discard-to-hand recovery may autoplay it.");
        }
        finally
        {
            RevenantSummonManager.Clear(player);
            harmony.UnpatchAll(harmony.Id);
        }
    }

    private static bool CaptureAutoPlay(CardModel __1, Creature? __2, ref Task __result)
    {
        AutoPlays.Add((__1, __2));
        __result = Task.CompletedTask;
        return false;
    }
}
