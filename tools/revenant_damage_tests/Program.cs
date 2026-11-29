using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.TestSupport;
using MegaCrit.Sts2.Core.ValueProps;
using NightMustStay.Core.Models.Cards;
using NightMustStay.Core.Models.Power;
using NightMustStay.Core.Models.Revenant;

try
{
    if (args.Contains("--card-damage-only"))
    {
        VerifyCardDamageUsesDynamicVars();
        Console.WriteLine("PASS: targeted Family damage and Call-before-Resonance card rules.");
        return 0;
    }

    VerifyRandomHitsUseAttackCommand();
    VerifyFreezeDamageFiltering();
    VerifyChargeRightClickGuard();
    VerifyUndyingMarchLifetime();
    VerifyFamilyCallStats();
    VerifySpiritFormStats();
    VerifyFamilyIntentDamage();
    VerifyPhantomCoStrikeDelayedDamage();
    VerifyGreaterRecoverTargetsAllSummons();
    VerifyChargedGurranqCallsBeforeResonance();
    VerifyNecroBossDeathIsolation();
    VerifyCardDamageUsesDynamicVars();
    VerifySpaceRendingFrenzyTargeting();
    VerifyWhiteShadowLureProtection();
    Console.WriteLine(
        "PASS: Revenant attacks, dynamic damage values, Freeze filtering, charge-card cancellation, Undying March lifetime, Family Call HP, Spirit Form HP, Family intents, and White Shadow Lure protection are regression-covered.");
    return 0;
}

catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}

static void VerifyNecroBossDeathIsolation()
{
    foreach (var listener in new[] { MegaCrit.Sts2.Core.Combat.CombatSide.Player, MegaCrit.Sts2.Core.Combat.CombatSide.Enemy })
    foreach (var deceased in new[] { MegaCrit.Sts2.Core.Combat.CombatSide.Player, MegaCrit.Sts2.Core.Combat.CombatSide.Enemy })
    {
        bool expected = listener == MegaCrit.Sts2.Core.Combat.CombatSide.Enemy
            && deceased == MegaCrit.Sts2.Core.Combat.CombatSide.Enemy;
        if (NightMustStay.Core.Patches.RevenantBossMinionDeathHookPatch.ShouldRun(listener, deceased) != expected)
            throw new InvalidOperationException("Necro deaths must not invoke enemy boss minion death responses.");
    }
    var patches = new[]
    {
        typeof(NightMustStay.Core.Patches.RevenantCrabBackgroundHookPatch),
        typeof(NightMustStay.Core.Patches.RevenantBossMinionDeathHookPatch)
    };
    foreach (Type patch in patches)
    {
        var targets = (IEnumerable<MethodBase>)patch.GetMethod("TargetMethods", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!;
        if (targets.Any(target => target == null) || targets.Count() != (patch == patches[0] ? 4 : 2))
            throw new InvalidOperationException("All special Necro hook patch targets must resolve.");
    }
}

static void VerifyChargedGurranqCallsBeforeResonance()
{
    MethodInfo onPlay = typeof(GurranqBeastClaw).GetMethod("OnPlay", BindingFlags.Instance | BindingFlags.NonPublic)!;
    Type state = onPlay.GetCustomAttribute<AsyncStateMachineAttribute>()!.StateMachineType;
    MethodInfo move = state.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
    var calls = ReadCalledMethods(move).ToArray();
    int callIndex = Array.FindIndex(calls, call => call.Name == "ChooseFamilyAndCall");
    int resonanceIndex = Array.FindIndex(calls, call => call.Name == "TriggerResonance");
    if (callIndex < 0 || resonanceIndex <= callIndex)
        throw new InvalidOperationException("Charged Gurranq's Beast Claw must Call before Resonance.");
}

static void VerifyGreaterRecoverTargetsAllSummons()
{
    Type helpers = typeof(GreaterRecover).Assembly.GetType("NightMustStay.Core.Models.Cards.RevenantCardHelpers", true)!;
    MethodInfo heal = helpers.GetMethod("HealSummons", BindingFlags.Static | BindingFlags.Public)!;
    Type healState = heal.GetCustomAttribute<AsyncStateMachineAttribute>()!.StateMachineType;
    MethodInfo healMove = healState.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
    if (!ReadCalledMethods(healMove).Any(call => call.Name == "GetLivingSummons"))
        throw new InvalidOperationException("Greater Recover must heal the shared living Family and Necro list.");
    MethodInfo onPlay = typeof(GreaterRecover).GetMethod("OnPlay", BindingFlags.Instance | BindingFlags.NonPublic)!;
    Type playState = onPlay.GetCustomAttribute<AsyncStateMachineAttribute>()!.StateMachineType;
    MethodInfo playMove = playState.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
    if (!ReadCalledMethods(playMove).Contains(heal))
        throw new InvalidOperationException("Greater Recover must call the all-summon healing helper.");
}

static void VerifyPhantomCoStrikeDelayedDamage()
{
    MethodInfo calculation = typeof(PhantomCoStrike).GetMethod("CalculateDelayedDamage", BindingFlags.Instance | BindingFlags.NonPublic)!;
    if (!ReadCalledMethods(calculation).Any(call => call.Name == "ModifyDamage"
        && call.DeclaringType?.Name == "Sts2BranchCompat"))
        throw new InvalidOperationException("Phantom Co-Strike must snapshot native enchantment and damage modifiers.");
    MethodInfo onPlay = typeof(PhantomCoStrike).GetMethod("OnPlay", BindingFlags.Instance | BindingFlags.NonPublic)!;
    Type stateMachine = onPlay.GetCustomAttribute<AsyncStateMachineAttribute>()!.StateMachineType;
    MethodInfo moveNext = stateMachine.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
    if (!ReadCalledMethods(moveNext).Contains(calculation))
        throw new InvalidOperationException("Phantom Co-Strike must use the modified snapshot when scheduling its delayed hit.");
}

static void VerifyFamilyIntentDamage()
{
    var helen = new RevenantFamilyAttackIntent(3);
    var frederick = new RevenantFamilyAttackIntent(5, 2);
    var poweredField = typeof(RevenantFamilyAttackIntent).GetField("_powered", BindingFlags.Instance | BindingFlags.NonPublic)!;
    if (!(bool)poweredField.GetValue(helen)! || !(bool)poweredField.GetValue(frederick)!)
        throw new InvalidOperationException("Every family intent must include powered damage modifiers by default.");
    foreach (string patchName in new[] { "RevenantFamilyIntentRefreshPatch", "RevenantFamilyIntentHidePatch" })
    {
        Type intentPatch = typeof(RevenantFamilyAttackIntent).Assembly.GetType("NightMustStay.Core.Patches." + patchName, true)!;
        var patchHarmony = new HarmonyLib.Harmony("NightMustStay.FamilyIntent.Tests." + patchName);
        patchHarmony.CreateClassProcessor(intentPatch).Patch();
        patchHarmony.UnpatchAll(patchHarmony.Id);
    }
    if (helen.GetTotalDamage(Array.Empty<Creature>(), null!) != 3)
        throw new InvalidOperationException("Helen's family intent must show 3 damage.");
    if (frederick.GetTotalDamage(Array.Empty<Creature>(), null!) != 10)
        throw new InvalidOperationException("Multi-hit family intent total damage is incorrect.");

    MethodInfo refresh = typeof(RevenantSummonManager).GetMethod(
        "RefreshFamilyIntents",
        BindingFlags.Instance | BindingFlags.NonPublic)!;
    if (!ReadCalledMethods(refresh).Any(call =>
            call.DeclaringType == typeof(RevenantFamilyAttackIntent)
            && call.IsConstructor))
    {
        throw new InvalidOperationException(
            "Family intent rendering no longer uses the Vulnerable-independent intent type.");
    }
}

static void VerifyCardDamageUsesDynamicVars()
{
    var lansseaxBlade = new LansseaxBlade();
    if (lansseaxBlade.DynamicVars.Damage.BaseValue != 42m
        || lansseaxBlade.DynamicVars.Damage is not DamageVar { Props: ValueProp.Move }
        || lansseaxBlade.TargetType != TargetType.AllEnemies)
        throw new InvalidOperationException("Lansseax Blade must expose its 42 area damage through DamageVar.");

    var formationBreakerHammer = new FormationBreakerHammer();
    DynamicVar frederickDamage = formationBreakerHammer.DynamicVars["FamilyDamage"];
    if (frederickDamage.BaseValue != 22m
        || formationBreakerHammer.Type != CardType.Attack
        || formationBreakerHammer.TargetType != TargetType.AnyEnemy
        || frederickDamage is not DamageVar { Props: ValueProp.Move }
        || frederickDamage.GetType().Name != "RevenantFamilyDamageVar")
    {
        throw new InvalidOperationException(
            "Formation Breaker Hammer must be a targeted Attack and expose Frederick's 22 damage dynamically.");
    }

    var giantSkeletonWrath = new GiantSkeletonWrath();
    var onPlay = typeof(GiantSkeletonWrath).GetMethod("OnPlay", BindingFlags.Instance | BindingFlags.NonPublic)!;
    var state = onPlay.GetCustomAttribute<AsyncStateMachineAttribute>()!.StateMachineType;
    var calls = ReadCalledMethods(state.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.NonPublic)!).ToArray();
    int call = Array.FindIndex(calls, m => m.Name == "CallFamily");
    int resonance = Array.FindIndex(calls, m => m.Name == "TriggerResonance");
    if (giantSkeletonWrath.Type != CardType.Skill || giantSkeletonWrath.TargetType != TargetType.Self
        || giantSkeletonWrath.DynamicVars.Repeat.IntValue != 2 || call < 0 || resonance <= call)
    {
        throw new InvalidOperationException(
            "Giant Skeleton Wrath must Call Sebastian before repeating Resonance twice.");
    }
}

static void VerifyFamilyCallStats()
{
    Type manager = typeof(RevenantSummonManager);
    MethodInfo initialHp = manager.GetMethod(
        "GetInitialFamilyHp",
        BindingFlags.Static | BindingFlags.NonPublic)!;
    foreach (RevenantFamilyId family in Enum.GetValues<RevenantFamilyId>())
    {
        int hp = (int)initialHp.Invoke(null, new object[] { family })!;
        if (hp != 6)
            throw new InvalidOperationException($"{family} should start with 6 HP, but starts with {hp}.");
    }

    MethodInfo stackedHp = manager.GetMethod(
        "CalculateFamilyHpIncrease",
        BindingFlags.Static | BindingFlags.NonPublic)!;
    object result = stackedHp.Invoke(null, new object[] { 12, 4, 6 })!;
    int maxHp = (int)result.GetType().GetField("Item1")!.GetValue(result)!;
    int currentHp = (int)result.GetType().GetField("Item2")!.GetValue(result)!;
    if (maxHp != 18 || currentHp != 10)
    {
        throw new InvalidOperationException(
            $"Calling with a Family present should add 6 Max HP and 6 current HP; got {maxHp}/{currentHp}.");
    }
}

static void VerifySpiritFormStats()
{
    var power = new SpiritFormPower();
    if (SpiritFormPower.FamilyHpGain != 6)
        throw new InvalidOperationException("Spirit Form should grant 6 Family HP.");
    if (power.StackType.ToString() != "Single")
        throw new InvalidOperationException("Spirit Form should trigger once per turn rather than once per stack.");

    MethodInfo trigger = typeof(SpiritFormPower).GetMethod(nameof(SpiritFormPower.AfterPlayerTurnStartLate))!;
    Type stateMachine = trigger.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType
        ?? throw new InvalidOperationException("Spirit Form trigger is no longer asynchronous.");
    MethodInfo moveNext = stateMachine.GetMethod(
        "MoveNext",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
    MethodBase[] calls = ReadCalledMethods(moveNext).ToArray();
    if (!calls.Any(call => call.Name == nameof(RevenantSummonManager.IncreaseSummonsMaxAndCurrentHp))
        || !calls.Any(call => call.Name == nameof(RevenantSummonManager.TriggerResonance)))
    {
        throw new InvalidOperationException(
            "Spirit Form must increase both Family Max/current HP and then trigger Resonance.");
    }
}

static void VerifyRandomHitsUseAttackCommand()
{
    Type helpers = typeof(GurranqsRock).Assembly.GetType(
        "NightMustStay.Core.Models.Cards.RevenantCardHelpers",
        throwOnError: true)!;
    MethodInfo helper = helpers.GetMethod(
        "DamageRandomEachHit",
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
    Type stateMachine = helper.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType
        ?? throw new InvalidOperationException("DamageRandomEachHit is no longer an async state machine.");
    MethodInfo moveNext = stateMachine.GetMethod(
        "MoveNext",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;

    MethodBase[] calls = ReadCalledMethods(moveNext).ToArray();
    if (!calls.Any(call => call.DeclaringType == typeof(DamageCmd) && call.Name == "Attack"))
        throw new InvalidOperationException("DamageRandomEachHit no longer constructs an AttackCommand.");
    if (!calls.Any(call => call.Name == "WithHitCount")
        || !calls.Any(call => call.Name == "TargetingRandomOpponents"))
    {
        throw new InvalidOperationException(
            "DamageRandomEachHit no longer executes one randomly-targeted multi-hit attack.");
    }
}

static void VerifyFreezeDamageFiltering()
{
    typeof(TestMode).GetProperty("IsOn")!.SetValue(null, true);
    Type patch = typeof(GurranqsRock).Assembly.GetType(
        "NightMustStay.Core.Patches.FreezeDamageBranchPatch",
        throwOnError: true)!;
    MethodInfo beforeModify = patch.GetMethod(
        "BeforeModify",
        BindingFlags.Static | BindingFlags.NonPublic)!;

    var player = (Player)RuntimeHelpers.GetUninitializedObject(typeof(Player));
    var owner = new Creature(player, 50, 50);
    var freeze = new FreezePower();
    typeof(AbstractModel).GetMethod(
        "NeverEverCallThisOutsideOfTests_SetIsMutable",
        BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(freeze, new object[] { true });
    typeof(PowerModel).GetProperty("Owner")!.SetValue(freeze, owner);
    freeze.SetAmount(3, false);

    decimal attackBonus = InvokeFreezeModifier(beforeModify, freeze, owner, ValueProp.Move);
    decimal thornsBonus = InvokeFreezeModifier(beforeModify, freeze, owner, ValueProp.Unpowered);
    if (attackBonus != 3m)
        throw new InvalidOperationException($"Freeze should add 3 to attack damage, but added {attackBonus}.");
    if (thornsBonus != 0m)
        throw new InvalidOperationException($"Freeze should not add to Unpowered/Thorns damage, but added {thornsBonus}.");

    var harmony = new HarmonyLib.Harmony("NightMustStay.RevenantDamage.Tests");
    harmony.CreateClassProcessor(patch).Patch();
    harmony.UnpatchAll(harmony.Id);
}

static void VerifyChargeRightClickGuard()
{
    Type patch = typeof(GurranqsRock).Assembly.GetType(
        "NightMustStay.Core.Patches.RevenantDirectPlayFallbackPatch",
        throwOnError: true)!;
    MethodInfo decision = patch.GetMethod(
        "ShouldCancelChargeDirectPlay",
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
    bool ShouldCancel(CardModel card, bool mouse, bool right) =>
        (bool)decision.Invoke(null, new object[] { card, mouse, right })!;

    if (!ShouldCancel(new BeastClaw(), true, true)
        || ShouldCancel(new BeastClaw(), true, false)
        || ShouldCancel(new BeastClaw(), false, true)
        || ShouldCancel(new StrikeRevenant(), true, true))
    {
        throw new InvalidOperationException("Charge right-click cancellation decision is incorrect.");
    }

    MethodInfo prefix = patch.GetMethod(
        "BeforeTryPlayCard",
        BindingFlags.Static | BindingFlags.NonPublic)!;
    MethodBase[] calls = ReadCalledMethods(prefix).ToArray();
    if (!calls.Any(call => call.DeclaringType == typeof(Input)
            && call.Name == nameof(Input.IsMouseButtonPressed))
        || !calls.Any(call => call.DeclaringType == typeof(NCardPlay)
            && call.Name == nameof(NCardPlay.CancelPlayCard)))
    {
        throw new InvalidOperationException(
            "TryPlayCard is no longer guarded by the right mouse button before synchronized play.");
    }

    if (calls.Any(call => call.Name is "get_Rng" or "NextItem"))
        throw new InvalidOperationException("Local charge-card input handling must not advance synchronized RNG.");

    var harmony = new HarmonyLib.Harmony("NightMustStay.ChargeInput.Tests");
    harmony.CreateClassProcessor(patch).Patch();
    harmony.UnpatchAll(harmony.Id);
}

static void VerifyUndyingMarchLifetime()
{
    Type powerType = typeof(UndyingMarchPower);
    MethodInfo? turnStart = powerType.GetMethod(
        "AfterSideTurnStart",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
    MethodInfo? turnEnd = powerType.GetMethod(
        "AfterSideTurnEnd",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);

    if (turnStart is null)
        throw new InvalidOperationException("Undying March must expire at the next allied turn start.");
    if (turnEnd is not null)
        throw new InvalidOperationException("Undying March must not expire at the turn end when it is played.");

    Type stateMachine = turnStart.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType
        ?? throw new InvalidOperationException("Undying March turn-start hook is no longer asynchronous.");
    MethodInfo moveNext = stateMachine.GetMethod(
        "MoveNext",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
    if (!ReadCalledMethods(moveNext).Any(call =>
            call.DeclaringType == typeof(PowerCmd) && call.Name == nameof(PowerCmd.Remove)))
    {
        throw new InvalidOperationException("Undying March turn-start hook no longer removes the power.");
    }
}

static void VerifySpaceRendingFrenzyTargeting()
{
    var card = new SpaceRendingFrenzy();
    if (card.TargetType != MegaCrit.Sts2.Core.Entities.Cards.TargetType.AnyEnemy
        || card.DynamicVars.ExtraDamage.BaseValue != 4m
        || card.DynamicVars["FamilyDamage"].BaseValue != 4m)
        throw new InvalidOperationException("Space-Rending Frenzy must target one enemy, cost each summon 4 HP and multiply total loss by 4.");

    MethodInfo onPlay = typeof(SpaceRendingFrenzy).GetMethod(
        "OnPlay", BindingFlags.Instance | BindingFlags.NonPublic)!;
    Type stateMachine = onPlay.GetCustomAttribute<AsyncStateMachineAttribute>()!.StateMachineType;
    MethodInfo moveNext = stateMachine.GetMethod(
        "MoveNext", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
    MethodBase[] calls = ReadCalledMethods(moveNext).ToArray();
    if (!calls.Any(call => call.Name == "get_Target")
        || !calls.Any(call => call.Name == "DamageSummons")
        || !calls.Any(call => call.Name == "Damage"
            && call.DeclaringType?.Name == "RevenantAttackEffects")
        || calls.Any(call => call.Name is "NextItem" or "get_CombatTargets" or "get_HittableEnemies"))
        throw new InvalidOperationException("Space-Rending Frenzy must use CardPlay.Target, not select a random enemy.");

    typeof(AbstractModel).GetMethod("NeverEverCallThisOutsideOfTests_SetIsMutable",
        BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(card, new object[] { true });
    typeof(SpaceRendingFrenzy).GetMethod("OnUpgrade",
        BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(card, null);
    if (card.DynamicVars.ExtraDamage.BaseValue != 5m
        || card.DynamicVars["FamilyDamage"].BaseValue != 4m)
        throw new InvalidOperationException("Upgraded Space-Rending Frenzy must multiply HP loss by 5 without changing its HP cost.");
}

static void VerifyWhiteShadowLureProtection()
{
    var card = new WhiteShadowLure();
    if (card.EnergyCost.GetResolved() != 0)
        throw new InvalidOperationException("White Shadow Lure must cost 0 Energy.");
    if (!card.CanonicalKeywords.Contains(MegaCrit.Sts2.Core.Entities.Cards.CardKeyword.Exhaust))
        throw new InvalidOperationException("White Shadow Lure must Exhaust after use.");

    MethodInfo routeDamage = typeof(RevenantSummonControllerPower).GetMethod(
        "AfterModifyingHpLostBeforeOsty",
        BindingFlags.Instance | BindingFlags.Public)!;
    Type stateMachine = routeDamage.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType
        ?? throw new InvalidOperationException("Revenant damage routing is no longer an async state machine.");
    MethodInfo moveNext = stateMachine.GetMethod(
        "MoveNext",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
    MethodBase[] calls = ReadCalledMethods(moveNext).ToArray();
    if (!calls.Any(call => call.Name == "HasPower"
            && call.IsGenericMethod
            && call.GetGenericArguments().SingleOrDefault() == typeof(MegaCrit.Sts2.Core.Models.Powers.BufferPower)))
    {
        throw new InvalidOperationException(
            "Revenant damage routing must recognize Buffer before allowing damage to overflow to the Revenant.");
    }
}

static decimal InvokeFreezeModifier(
    MethodInfo method,
    FreezePower freeze,
    Creature target,
    ValueProp props)
{
    object?[] arguments = { freeze, target, 10m, props, 0m };
    bool skipOriginal = !(bool)method.Invoke(null, arguments)!;
    if (!skipOriginal)
        throw new InvalidOperationException("Freeze prefix unexpectedly allowed the original modifier to run.");
    return (decimal)arguments[4]!;
}

static IEnumerable<MethodBase> ReadCalledMethods(MethodInfo method)
{
    byte[] il = method.GetMethodBody()?.GetILAsByteArray()
        ?? throw new InvalidOperationException($"{method} has no IL body.");
    Module module = method.Module;
    int index = 0;
    while (index < il.Length)
    {
        OpCode opCode = ReadOpCode(il, ref index);
        int operandStart = index;
        int operandSize = GetOperandSize(opCode.OperandType, il, operandStart);
        if (opCode.OperandType == OperandType.InlineMethod)
        {
            int token = BitConverter.ToInt32(il, operandStart);
            MethodBase? called = module.ResolveMethod(
                token,
                method.DeclaringType?.GetGenericArguments(),
                method.GetGenericArguments());
            if (called is not null)
                yield return called;
        }
        index += operandSize;
    }
}

static OpCode ReadOpCode(byte[] il, ref int index)
{
    byte first = il[index++];
    short value = first == 0xFE
        ? (short)(0xFE00 | il[index++])
        : first;
    return IlOpCodes.ByValue[value];
}

static int GetOperandSize(OperandType type, byte[] il, int index) => type switch
{
    OperandType.InlineNone => 0,
    OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
    OperandType.InlineVar => 2,
    OperandType.InlineBrTarget or OperandType.InlineField or OperandType.InlineI
        or OperandType.InlineMethod or OperandType.InlineSig or OperandType.InlineString
        or OperandType.InlineTok or OperandType.InlineType or OperandType.ShortInlineR => 4,
    OperandType.InlineI8 or OperandType.InlineR => 8,
    OperandType.InlineSwitch => 4 + BitConverter.ToInt32(il, index) * 4,
    _ => throw new NotSupportedException($"Unsupported IL operand type {type}.")
};

internal static class IlOpCodes
{
    internal static readonly IReadOnlyDictionary<short, OpCode> ByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.FieldType == typeof(OpCode))
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(opCode => opCode.Value);
}
