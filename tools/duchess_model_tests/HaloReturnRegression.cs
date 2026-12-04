using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using NightMustStay.Core.Models.Cards;
using NightMustStay.Core.Models.Characters;
using NightMustStay.Core.Nodes.Vfx;

internal static class HaloReturnRegression
{
    private static decimal _damage;

    public static void Run()
    {
        var harmony = new HarmonyLib.Harmony("night-must-stay.tests.halo-return");
        harmony.Patch(typeof(CardPileCmd).GetMethods().Single(method => method.Name == nameof(CardPileCmd.Add)
            && method.GetParameters()[0].ParameterType == typeof(CardModel)
            && method.GetParameters()[1].ParameterType == typeof(PileType)),
            prefix: new HarmonyMethod(typeof(HaloReturnRegression), nameof(Recover)));
        harmony.Patch(AccessTools.Method(typeof(AttackCommand), nameof(AttackCommand.Execute)),
            prefix: new HarmonyMethod(typeof(HaloReturnRegression), nameof(Attack)));
        harmony.Patch(AccessTools.Method(typeof(RevenantAttackEffects), nameof(RevenantAttackEffects.Damage)),
            prefix: new HarmonyMethod(typeof(HaloReturnRegression), nameof(DirectDamage)));
        harmony.Patch(AccessTools.Method(typeof(RevenantAttackEffects), nameof(RevenantAttackEffects.PlayHaloReturn)),
            prefix: new HarmonyMethod(typeof(HaloReturnRegression), nameof(SkipVisual)));
        try
        {
            var combat = new CombatState();
            var player = TrackingArrowRegression.MakePlayer();
            var owner = new Creature(player, 70, 70) { CombatState = combat };
            AccessTools.Field(typeof(Player), "<Creature>k__BackingField").SetValue(player, owner);
            AccessTools.Field(typeof(Player), "<Character>k__BackingField").SetValue(player, ModelDb.Character<Revenant>());
            var enemy = new Creature(TrackingArrowRegression.MakePlayer(), 70, 70) { CombatState = combat };
            AccessTools.Field(typeof(Creature), "<Side>k__BackingField").SetValue(enemy, CombatSide.Enemy);

            foreach (bool upgraded in new[] { false, true })
            foreach (var (canonical, initialDamage, addedDamage) in new (CardModel, decimal, decimal)[]
            {
                (ModelDb.Card<Halo>(), 6, upgraded ? 7 : 4),
                (ModelDb.Card<ThreefoldHalo>(), upgraded ? 11 : 8, 0),
                (ModelDb.Card<RadagonHalo>(), upgraded ? 12 : 9, 0),
            })
            {
                var card = canonical.ToMutable();
                card.Owner = player;
                if (upgraded) card.UpgradeInternal();
                if (!card.Keywords.Contains(CardKeyword.Ethereal))
                    throw new Exception($"{card.Id} must have Ethereal.");

                // Recovery must also work after a discard without a preceding play.
                PileType.Discard.GetPile(player).AddInternal(card, silent: true);
                StartTurn(CombatSide.Enemy, enemy);
                StartTurn(owner.Side, enemy);
                if (card.Pile?.Type != PileType.Discard)
                    throw new Exception($"{card.Id} recovered on a turn its owner did not start.");
                StartTurn(owner.Side, owner);
                if (card.Pile?.Type != PileType.Hand || card.DynamicVars.Damage.BaseValue != initialDamage
                    || card.EnergyCost.GetResolved() != card.EnergyCost.Canonical)
                    throw new Exception($"{card.Id} must recover unplayed without changing damage or cost.");

                decimal expectedDamage = initialDamage;
                for (int playNumber = 1; playNumber <= 3; playNumber++)
                {
                    Move(card, PileType.Play);
                    var play = TrackingArrowRegression.MakePlay(card, player);
                    typeof(CardPlay).GetProperty(nameof(CardPlay.Target))!.SetValue(play, enemy);
                    _damage = -1;
                    ((Task)AccessTools.Method(card.GetType(), "OnPlay").Invoke(card, [null, play])!)
                        .GetAwaiter().GetResult();
                    if (_damage != expectedDamage)
                        throw new Exception($"{card.Id} used the wrong damage on play {playNumber}.");

                    expectedDamage = card is RadagonHalo ? expectedDamage * 2 : expectedDamage + addedDamage;
                    int expectedCost = card is ThreefoldHalo ? Math.Max(0, 2 - playNumber) : card.EnergyCost.Canonical;
                    card.DynamicVars.Damage.UpdateCardPreview(card, default, enemy, false);
                    if (card.DynamicVars.Damage.PreviewValue != expectedDamage
                        || card.EnergyCost.GetResolved() != expectedCost)
                        throw new Exception($"{card.Id} did not change its damage or cost immediately after play.");

                    foreach (PileType pile in new[] { PileType.Draw, PileType.Exhaust, PileType.Discard })
                    {
                        Move(card, pile);
                        StartTurn(owner.Side, owner);
                        PileType expectedPile = pile == PileType.Discard ? PileType.Hand : pile;
                        if (card.Pile?.Type != expectedPile || card.DynamicVars.Damage.BaseValue != expectedDamage
                            || card.EnergyCost.GetResolved() != expectedCost)
                            throw new Exception($"{card.Id} changed unexpectedly at turn start from {pile}.");
                    }
                }

                card.Pile!.RemoveInternal(card, silent: true);

                void StartTurn(CombatSide side, Creature participant) =>
                    card.AfterSideTurnStart(side, new[] { participant }, combat).GetAwaiter().GetResult();
            }

            Console.WriteLine("PASS: all three normal/upgraded Halos grow or discount on play, preview current values, and recover only from the owner's discard at turn start.");
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
        }
    }

    private static void Move(CardModel card, PileType destination)
    {
        card.Pile!.RemoveInternal(card, silent: true);
        destination.GetPile(card.Owner).AddInternal(card, silent: true);
    }

    private static bool Recover(CardModel card, PileType newPileType, ref Task<CardPileAddResult> __result)
    {
        Move(card, newPileType);
        __result = Task.FromResult(new CardPileAddResult { success = true, cardAdded = card });
        return false;
    }

    private static bool Attack(AttackCommand __instance, ref Task<AttackCommand> __result)
    {
        _damage = (decimal)AccessTools.Field(typeof(AttackCommand), "_damagePerHit").GetValue(__instance)!;
        __result = Task.FromResult(__instance);
        return false;
    }

    private static bool DirectDamage(decimal amount, ref Task __result)
    {
        _damage = amount;
        __result = Task.CompletedTask;
        return false;
    }

    private static bool SkipVisual() => false;
}
