using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using System.Linq;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models.Powers;
using NightMustStay.Core.Models.Power;

namespace NightMustStay.Core.Patches;

[HarmonyPatch(typeof(DieForYouPower), nameof(DieForYouPower.ModifyUnblockedDamageTarget))]
public static class RevenantDieForYouPatch
{
    [HarmonyPrefix]
    public static bool UseOrderedRevenantDamageRouting(
        DieForYouPower __instance,
        Creature target,
        ref Creature __result)
    {
        Creature revenant = __instance.Owner.PetOwner?.Creature;
        if (revenant == null ||
            !revenant.Powers.OfType<RevenantSummonControllerPower>().Any())
        {
            return true;
        }

        // Family and Necro keep the visible stock power, but the Revenant's
        // controller owns the actual Necro -> Osty -> family -> Revenant routing. If
        // the stock hook also redirects, both summons can consume the same
        // damage instance or a routed hit can recurse.
        __result = target;
        return false;
    }
}

// Both branches ship the same DLL. A five-argument override silently loses
// virtual dispatch on 0.115. Patch the actual inherited method in each runtime.
[HarmonyPatch(typeof(AbstractModel), nameof(AbstractModel.ModifyHpLostBeforeOstyLate))]
public static class RevenantLegacyRoutingPatch
{
    internal static readonly System.Reflection.ParameterInfo[] Parameters =
        AccessTools.DeclaredMethod(typeof(AbstractModel), nameof(AbstractModel.ModifyHpLostBeforeOstyLate))
            .GetParameters();

    private static bool Prepare() => Parameters.Length == 5;

    private static void Postfix(AbstractModel __instance, Creature __0, ValueProp __2,
        Creature __3, CardModel __4, ref decimal __result)
    {
        if (__instance is RevenantSummonControllerPower controller)
            __result = controller.RouteHpLoss(__0, __result, __2, __3, __4, false);
    }
}

[HarmonyPatch(typeof(AbstractModel), nameof(AbstractModel.ModifyHpLostBeforeOstyLate))]
public static class RevenantTimedRoutingPatch
{
    private static bool Prepare()
    {
        var parameters = RevenantLegacyRoutingPatch.Parameters;
        if (parameters.Length == 5)
            return false;
        if (parameters.Length != 6 || parameters[5].ParameterType.Name != "DamagePreviewTiming"
            || parameters[5].ParameterType.GetEnumUnderlyingType() != typeof(int)
            || System.Enum.GetName(parameters[5].ParameterType, 0) != "None")
            throw new System.NotSupportedException("Unexpected HP loss timing signature");
        return true;
    }

    // DamagePreviewTiming is an Int32 enum absent from the stable API.
    private static void Postfix(AbstractModel __instance, Creature __0, ValueProp __2,
        Creature __3, CardModel __4, int __5, ref decimal __result)
    {
        if (__instance is RevenantSummonControllerPower controller)
            __result = controller.RouteHpLoss(__0, __result, __2, __3, __4, __5 != 0);
    }
}
