using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using NightMustStay.Core.Models.Cards;
using NightMustStay.Core.Models.Revenant;

namespace NightMustStay.Core.Patches;

internal static class IroneyeHybridTargetState
{
    private static readonly Dictionary<ulong, CardModel> ActiveCardPlays = new();

    public static bool IsActive => ActiveCardPlays.Count > 0;
    public static CardModel ActiveCard => ActiveCardPlays.Values.FirstOrDefault();

    public static bool IsHybridTargetCard(CardModel card) =>
        card is WylderTwinToken
            or WylderGrappleShot
            or AdvanceAndRetreat
            or IroneyeSwift
            or AncientDragonLightning { IsChargeComplete: false }
            or BeastClaw { IsChargeComplete: false }
            or DeathLightning { IsChargeComplete: false }
            or LightningSpear
            or GurranqBeastClaw { IsChargeComplete: false }
            or SoulChargingClaw
            or NightMustStayEnsemble { IsChargeComplete: false }
            or WatchfulWaiting { IsChargeComplete: false }
            or BurnLife
            or EmergencyRestore;

    public static void Begin(NCardPlay play)
    {
        if (play.Holder?.CardModel is { } card && IsHybridTargetCard(card))
            ActiveCardPlays[play.GetInstanceId()] = card;
    }

    public static void End(NCardPlay play) => ActiveCardPlays.Remove(play.GetInstanceId());

    public static bool IsValid(Creature creature, CardModel card)
    {
        if (!creature.IsAlive)
            return false;
        if (card is WylderTwinToken)
            return creature.Player != null && creature.Side == card.Owner.Creature.Side;
        if (card is BurnLife burnLife)
            return burnLife.IsValidSummonTarget(creature);
        if (card is EmergencyRestore)
        {
            RevenantSummonManager manager = RevenantSummonManager.For(card.Owner);
            return creature == card.Owner.Creature
                || manager.IsFamilyCreature(creature)
                || manager.IsNecroCreature(creature);
        }
        if (card is WatchfulWaiting)
            return creature.Side != card.Owner.Creature.Side || creature == card.Owner.Creature;
        if (card is IRevenantChargeCard { IsChargeComplete: true })
            return creature.Side != card.Owner.Creature.Side;
        return creature.Side != card.Owner.Creature.Side || creature == card.Owner.Creature;
    }
}

[HarmonyPatch(typeof(CardModel), nameof(CardModel.CanPlay), new[] {
    typeof(UnplayableReason), typeof(AbstractModel) },
    new[] { ArgumentType.Out, ArgumentType.Out })]
internal static class TwinTokenCanPlayPatch
{
    [HarmonyPostfix]
    private static void AllowLivingOwner(CardModel __instance, ref UnplayableReason reason, ref bool __result)
    {
        if (__instance is WylderTwinToken && reason.HasFlag(UnplayableReason.NoLivingAllies)
            && __instance.Owner.Creature.IsAlive)
        {
            reason &= ~UnplayableReason.NoLivingAllies;
            __result = reason == UnplayableReason.None;
        }
    }
}

[HarmonyPatch(typeof(CardModel), nameof(CardModel.IsValidTarget))]
internal static class AdvanceAndRetreatTargetValidationPatch
{
    [HarmonyPrefix]
    private static bool BeforeIsValidTarget(
        CardModel __instance,
        Creature target,
        ref bool __result)
    {
        if (!IroneyeHybridTargetState.IsHybridTargetCard(__instance))
            return true;

        __result = target != null && IroneyeHybridTargetState.IsValid(target, __instance);
        return false;
    }
}

[HarmonyPatch(typeof(NCardPlay), "TryPlayCard")]
internal static class RevenantDirectPlayFallbackPatch
{
    [HarmonyPrefix]
    private static bool BeforeTryPlayCard(NCardPlay __instance, ref Creature target)
    {
        CardModel card = __instance.Holder?.CardModel;
        if (ShouldCancelChargeDirectPlay(
                card,
                __instance is NMouseCardPlay,
                Input.IsMouseButtonPressed(MouseButton.Right)))
        {
            // Target selection can finish synchronously on the same right-click
            // event before NMouseCardPlay._Input receives it. Stop at the last
            // local UI gate, before TryManualPlay creates a synchronized
            // CardPlay, so cancellation cannot diverge between peers.
            __instance.CancelPlayCard();
            return false;
        }

        if (target != null)
            return true;

        if (card is not BeastClaw { IsChargeComplete: false }
            && card is not AncientDragonLightning { IsChargeComplete: false }
            && card is not DeathLightning { IsChargeComplete: false }
            && card is not GurranqBeastClaw { IsChargeComplete: false }
            && card is not NightMustStayEnsemble { IsChargeComplete: false }
            && card is not WatchfulWaiting { IsChargeComplete: false })
            return true;

        // This prefix runs in the local input/UI path, before the synchronized
        // CardPlay action is created. Advancing CombatTargets RNG here changes
        // only the acting peer and causes a checksum divergence. These cards
        // do not use the fallback target for their actual effect, so use a
        // deterministic placeholder instead.
        target = card.CombatState.HittableEnemies.FirstOrDefault();
        return true;
    }

    internal static bool ShouldCancelChargeDirectPlay(
        CardModel card,
        bool isMousePlay,
        bool rightMousePressed) =>
        card is IRevenantChargeCard && isMousePlay && rightMousePressed;
}

[HarmonyPatch(typeof(NTargetManager), "AllowedToTargetCreature")]
internal static class AdvanceAndRetreatTargetManagerPatch
{
    [HarmonyPrefix]
    private static bool BeforeAllowedToTargetCreature(Creature creature, ref bool __result)
    {
        if (!IroneyeHybridTargetState.IsActive)
            return true;

        CardModel card = IroneyeHybridTargetState.ActiveCard;
        if (card == null)
            return true;

        __result = IroneyeHybridTargetState.IsValid(creature, card);
        return false;
    }
}

[HarmonyPatch(typeof(NMouseCardPlay), nameof(NMouseCardPlay.Start))]
internal static class AdvanceAndRetreatMouseStartPatch
{
    [HarmonyPrefix]
    private static void BeforeStart(NMouseCardPlay __instance) =>
        IroneyeHybridTargetState.Begin(__instance);
}

[HarmonyPatch(typeof(NMouseCardPlay), "_ExitTree")]
internal static class AdvanceAndRetreatMouseExitPatch
{
    [HarmonyPostfix]
    private static void AfterExitTree(NMouseCardPlay __instance) =>
        IroneyeHybridTargetState.End(__instance);
}

[HarmonyPatch(typeof(NControllerCardPlay), nameof(NControllerCardPlay.Start))]
internal static class AdvanceAndRetreatControllerStartPatch
{
    [HarmonyPrefix]
    private static void BeforeStart(NControllerCardPlay __instance) =>
        IroneyeHybridTargetState.Begin(__instance);
}

[HarmonyPatch(typeof(NControllerCardPlay), "_ExitTree")]
internal static class AdvanceAndRetreatControllerExitPatch
{
    [HarmonyPostfix]
    private static void AfterExitTree(NControllerCardPlay __instance) =>
        IroneyeHybridTargetState.End(__instance);
}

[HarmonyPatch(typeof(NControllerCardPlay), "SingleCreatureTargeting")]
internal static class AdvanceAndRetreatControllerTargetingPatch
{
    private static readonly MethodInfo TryPlayCardMethod =
        AccessTools.Method(typeof(NCardPlay), "TryPlayCard");

    [HarmonyPrefix]
    private static bool BeforeSingleCreatureTargeting(
        NControllerCardPlay __instance,
        ref Task __result)
    {
        if (__instance.Holder?.CardModel is not { } card
            || !IroneyeHybridTargetState.IsHybridTargetCard(card))
            return true;

        __result = RunHybridTargeting(__instance, card);
        return false;
    }

    private static async Task RunHybridTargeting(
        NControllerCardPlay play,
        CardModel card)
    {
        IEnumerable<Creature> targets = card switch
        {
            WylderTwinToken => card.CombatState.PlayerCreatures,
            BurnLife burnLife => burnLife.GetSummonTargets(),
            EmergencyRestore => GetEmergencyRestoreTargets(card),
            _ => card.CombatState.GetOpponentsOf(card.Owner.Creature)
                .Where(creature => creature.IsHittable)
                .Prepend(card.Owner.Creature)
        };
        List<NCreature> nodes = targets
            .Where(creature => IroneyeHybridTargetState.IsValid(creature, card))
            .Select(creature => NCombatRoom.Instance.GetCreatureNode(creature))
            .OfType<NCreature>()
            .ToList();
        if (nodes.Count == 0)
        {
            play.CancelPlayCard();
            return;
        }

        NTargetManager manager = NTargetManager.Instance;
        manager.StartTargeting(
            card is WylderTwinToken ? TargetType.AnyAlly : TargetType.AnyEnemy,
            play.Holder.CardNode,
            TargetMode.Controller,
            () => !GodotObject.IsInstanceValid(play),
            null);
        NCombatRoom.Instance.RestrictControllerNavigation(nodes.Select(node => node.Hitbox));
        nodes[0].Hitbox.TryGrabFocus();

        Node selected = await manager.SelectionFinished();
        NCombatRoom.Instance.EnableControllerNavigation();
        if (!GodotObject.IsInstanceValid(play))
            return;

        Creature target = selected switch
        {
            NCreature creatureNode => creatureNode.Entity,
            NMultiplayerPlayerState playerState => playerState.Player.Creature,
            _ => null,
        };
        if (target == null)
        {
            play.CancelPlayCard();
            return;
        }

        TryPlayCardMethod.Invoke(play, new object[] { target });
    }

    private static IEnumerable<Creature> GetEmergencyRestoreTargets(CardModel card)
    {
        RevenantSummonManager manager = RevenantSummonManager.For(card.Owner);
        yield return card.Owner.Creature;
        if (manager.CurrentFamilyCreature is { IsAlive: true } family)
            yield return family;
        foreach (RevenantNecro necro in manager.GetLivingNecros())
            yield return necro.Creature;
    }
}

[HarmonyPatch(typeof(CardCmd), nameof(CardCmd.AutoPlay))]
internal static class RevenantBurnLifeAutoTargetPatch
{
    [HarmonyPrefix]
    private static bool BeforeAutoPlay(CardModel __1, ref Creature __2, ref Task __result)
    {
        if (__1 is not BurnLife burnLife)
            return true;

        __2 ??= burnLife.GetSummonTargets().FirstOrDefault();
        if (burnLife.IsValidSummonTarget(__2))
            return true;

        __result = Task.CompletedTask;
        return false;
    }
}
