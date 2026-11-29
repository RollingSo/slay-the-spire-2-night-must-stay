using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using NightMustStay.Core.Models.Cards;
using NightMustStay.Core.Models.Power;

namespace NightMustStay.Core.Patches;

[HarmonyPatch]
public static class DuchessMomentPatch
{
    [HarmonyPatch(typeof(Hook), nameof(Hook.BeforeCombatStart))]
    [HarmonyPostfix]
    public static void AttachAtCombatStart(ICombatState __1, ref Task __result) =>
        __result = AttachAfterHooks(__result, __1);

    private static async Task AttachAfterHooks(Task original, ICombatState combatState)
    {
        await original;
        foreach (var player in combatState.Players)
        {
            if (player.Creature.IsAlive)
                await DuchessMomentPower.Ensure(new BlockingPlayerChoiceContext(), player.Creature);
        }
    }

    [HarmonyPatch(typeof(Hook), nameof(Hook.BeforeCardPlayed))]
    [HarmonyPostfix]
    public static void RepairMissingController(CardPlay __1, ref Task __result)
    {
        if (__1.Card.Owner?.Creature is { IsAlive: true } owner && !owner.HasPower<DuchessMomentPower>())
            __result = RepairAfterHooks(__result, __1);
    }

    private static async Task RepairAfterHooks(Task original, CardPlay play)
    {
        await original;
        if (!play.Card.Owner.Creature.HasPower<DuchessMomentPower>())
            await DuchessMomentPower.Ensure(new BlockingPlayerChoiceContext(), play.Card.Owner.Creature);
    }
}

[HarmonyPatch]
internal static class DuchessRandomDrawPileInsertPatch
{
    [HarmonyTargetMethod]
    public static MethodBase TargetMethod()
    {
        System.Type[] parameters =
            [typeof(IEnumerable<CardModel>), typeof(CardPile), typeof(CardPilePosition), typeof(AbstractModel), typeof(bool)];
        return AccessTools.Method(typeof(CardPileCmd), nameof(CardPileCmd.Add), parameters)
            ?? AccessTools.Method(typeof(CardPileCmd), nameof(CardPileCmd.Add), [.. parameters, typeof(bool)]);
    }

    [HarmonyPrefix]
    private static void BeforeAdd(ref IEnumerable<CardModel> __0, CardPile __1, CardPilePosition __2,
        out DuchessShuffleDamageScope __state)
    {
        __state = DuchessShuffleDamageScope.Current.Value;
        if (__1.Type == PileType.Draw && __2 == CardPilePosition.Random)
        {
            // Keep a single enumeration even for a lazy sequence of cards.
            if (__0 is not IReadOnlyCollection<CardModel>) __0 = __0.ToArray();
            DuchessShuffleDamageScope.Begin(__1, __0.OfType<DuchessGreatCaria>()
                .Where(card => card.Pile?.IsCombatPile == true));
        }
    }

    [HarmonyFinalizer]
    private static void RestoreScope(DuchessShuffleDamageScope __state) =>
        DuchessShuffleDamageScope.Current.Value = __state;
}

[HarmonyPatch(typeof(CardPileCmd), nameof(CardPileCmd.Shuffle))]
internal static class DuchessDiscardShufflePatch
{
    [HarmonyPrefix]
    private static void BeforeShuffle(Player __1, out DuchessShuffleDamageScope __state)
    {
        __state = DuchessShuffleDamageScope.Current.Value;
        DuchessShuffleDamageScope.Begin(PileType.Draw.GetPile(__1),
            PileType.Discard.GetPile(__1).Cards.OfType<DuchessGreatCaria>());
    }

    [HarmonyFinalizer]
    private static void RestoreScope(DuchessShuffleDamageScope __state) =>
        DuchessShuffleDamageScope.Current.Value = __state;
}

[HarmonyPatch(typeof(CardPile), nameof(CardPile.AddInternal))]
internal static class DuchessShuffleCardInsertedPatch
{
    [HarmonyPostfix]
    private static void AfterInsert(CardPile __instance, CardModel __0)
    {
        if (__0 is DuchessGreatCaria card && DuchessShuffleDamageScope.Current.Value is { } shuffle
            && __instance == shuffle.DrawPile && shuffle.Cards.Remove(card))
            card.ShuffleDamageMultiplier *= 2m;
    }
}

// The async native command captures this scope; its caller and other players' commands
// retain their own scope. Commit only when the card actually enters the draw pile.
internal sealed record DuchessShuffleDamageScope(CardPile DrawPile, HashSet<DuchessGreatCaria> Cards)
{
    internal static readonly AsyncLocal<DuchessShuffleDamageScope> Current = new();

    internal static void Begin(CardPile drawPile, IEnumerable<DuchessGreatCaria> cards)
    {
        HashSet<DuchessGreatCaria> candidates = cards.ToHashSet();
        Current.Value = candidates.Count > 0 ? new DuchessShuffleDamageScope(drawPile, candidates) : null;
    }
}
