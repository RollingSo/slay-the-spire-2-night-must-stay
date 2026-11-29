using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using NightMustStay.Core.Models.Cards;
using NightMustStay.Core.Models.Characters;
using NightMustStay.Core.Models.Power;
using NightMustStay.Core.Patches;

internal static class DuchessDamagePreviewRegression
{
    private static readonly List<(Creature[] Targets, decimal Amount, ValueProp Props, CardModel? Source)> DanceDamage = new();
    private static decimal _attackDamage;

    public static void Run()
    {
        var combat = new CombatState();
        var player = TrackingArrowRegression.MakePlayer();
        var owner = new Creature(player, 70, 70) { CombatState = combat };
        AccessTools.Field(typeof(Player), "<Creature>k__BackingField").SetValue(player, owner);
        AccessTools.Field(typeof(Player), "<Character>k__BackingField").SetValue(player, ModelDb.Character<Duchess>());
        var enemy = new Creature(TrackingArrowRegression.MakePlayer(), 70, 70);
        AccessTools.Field(typeof(Creature), "<Side>k__BackingField").SetValue(enemy, CombatSide.Enemy);
        var moment = ModelDb.Power<DuchessMomentPower>().ToMutable();
        AccessTools.PropertySetter(typeof(PowerModel), nameof(PowerModel.Owner)).Invoke(moment, [owner]);
        ((List<PowerModel>)AccessTools.Field(typeof(Creature), "_powers").GetValue(owner)!).Add(moment);

        var manager = CombatManager.Instance;
        var harmony = new HarmonyLib.Harmony("night-must-stay.tests.duchess-damage-preview");
        harmony.Patch(AccessTools.PropertyGetter(typeof(CombatManager), nameof(CombatManager.IsInProgress)),
            prefix: new HarmonyMethod(typeof(DuchessDamagePreviewRegression), nameof(ForceCombatInProgress)));
        harmony.Patch(AccessTools.Method(typeof(AttackCommand), nameof(AttackCommand.Execute)),
            prefix: new HarmonyMethod(typeof(DuchessDamagePreviewRegression), nameof(CaptureAttackDamage)));
        var mod = typeof(DuchessMomentPatch).Assembly;
        var insertion = mod.GetType("NightMustStay.Core.Patches.DuchessShuffleCardInsertedPatch")!;
        var nativeShuffle = mod.GetType("NightMustStay.Core.Patches.DuchessDiscardShufflePatch")!;
        var randomInsert = mod.GetType("NightMustStay.Core.Patches.DuchessRandomDrawPileInsertPatch")!;
        harmony.CreateClassProcessor(insertion).Patch();
        try
        {
            var restage = ModelDb.Card<DuchessRestage>().ToMutable();
            restage.Owner = player;
            PileType.Hand.GetPile(player).AddInternal(restage, silent: true);
            foreach (var (currentMoment, damageDealt, expected) in new[] { (5, 8, 4), (6, 1, 4), (6, 2, 5), (6, 7, 7) })
            {
                manager.History.Clear();
                moment.SetAmount(currentMoment + 1, false);
                manager.History.DamageReceived(combat, enemy, owner,
                    new DamageResult(enemy, ValueProp.Move) { UnblockedDamage = damageDealt }, restage);
                if (restage.DynamicVars.CalculatedDamage.Calculate(enemy) != expected)
                    throw new Exception("Dagger Restage preview must count whole pairs of damage at Moment 6 only.");
            }

            foreach (bool upgraded in new[] { false, true })
            {
                var grandeur = ModelDb.Card<DuchessGreatCaria>().ToMutable();
                if (upgraded) NightMustStay.Core.Compatibility.Sts2BranchCompat.UpgradeInternal(grandeur);
                int baseDamage = upgraded ? 12 : 9;
                if (grandeur.DynamicVars.CalculatedDamage.Calculate(null) != baseDamage)
                    throw new Exception("Carian Grandeur must preview its base damage outside combat.");
                grandeur.Owner = player;
                CardPile discard = PileType.Discard.GetPile(player);
                CardPile draw = PileType.Draw.GetPile(player);
                discard.AddInternal(grandeur, silent: true);
                object?[] shuffleArgs = [player, null];
                AccessTools.Method(nativeShuffle, "BeforeShuffle").Invoke(null, shuffleArgs);
                if (grandeur.DynamicVars.CalculatedDamage.Calculate(null) != baseDamage)
                    throw new Exception("Planning a shuffle must not buff a card still in the discard pile.");
                AccessTools.Method(nativeShuffle, "RestoreScope").Invoke(null, [shuffleArgs[1]]);
                discard.RemoveInternal(grandeur, silent: true);
                draw.AddInternal(grandeur, silent: true);
                if (grandeur.DynamicVars.CalculatedDamage.Calculate(null) != baseDamage)
                    throw new Exception("An ordinary insert after an interrupted shuffle must not gain the bonus.");

                int expectedDamage = baseDamage;
                for (int count = 0; count < 3; count++)
                {
                    draw.RemoveInternal(grandeur, silent: true);
                    discard.AddInternal(grandeur, silent: true);
                    AccessTools.Method(nativeShuffle, "BeforeShuffle").Invoke(null, shuffleArgs);
                    Task insert = MoveAsync(grandeur, discard, draw);
                    AccessTools.Method(nativeShuffle, "RestoreScope").Invoke(null, [shuffleArgs[1]]);
                    insert.GetAwaiter().GetResult();
                    expectedDamage *= 2;
                    if (grandeur.DynamicVars.CalculatedDamage.Calculate(null) != expectedDamage)
                        throw new Exception("Every new shuffle must double Carian Grandeur's current damage.");
                }

                CardPile hand = PileType.Hand.GetPile(player);
                CardPile playPile = PileType.Play.GetPile(player);
                MoveAsync(grandeur, draw, hand).GetAwaiter().GetResult();
                if (grandeur.DynamicVars.CalculatedDamage.Calculate(null) != expectedDamage)
                    throw new Exception("Drawing Carian Grandeur must keep every damage multiplier.");
                MoveAsync(grandeur, hand, playPile).GetAwaiter().GetResult();
                var play = TrackingArrowRegression.MakePlay(grandeur, player);
                _attackDamage = 0;
                ((Task)AccessTools.Method(typeof(DuchessCard), "OnPlay").Invoke(grandeur, [null, play])!).GetAwaiter().GetResult();
                if (_attackDamage != expectedDamage || grandeur.DynamicVars.CalculatedDamage.Calculate(null) != baseDamage)
                    throw new Exception("Carian Grandeur must deal accumulated damage and then reset to its base damage.");

                var topDecked = ModelDb.Card<DuchessGreatCaria>().ToMutable();
                topDecked.Owner = player;
                discard.AddInternal(topDecked, silent: true);
                InsertWithPosition(CardPilePosition.Top);
                if (topDecked.DynamicVars.CalculatedDamage.Calculate(null) != 9)
                    throw new Exception("Placing Carian Grandeur on top must not count as shuffling.");
                draw.RemoveInternal(topDecked, silent: true);
                discard.AddInternal(topDecked, silent: true);
                InsertWithPosition(CardPilePosition.Random);
                if (topDecked.DynamicVars.CalculatedDamage.Calculate(null) != 18)
                    throw new Exception("A random insert into the draw pile must double Carian Grandeur.");

                void InsertWithPosition(CardPilePosition position)
                {
                    object?[] addArgs = [new CardModel[] { topDecked }, draw, position, null];
                    AccessTools.Method(randomInsert, "BeforeAdd").Invoke(null, addArgs);
                    Task insert = MoveAsync(topDecked, discard, draw);
                    AccessTools.Method(randomInsert, "RestoreScope").Invoke(null, [addArgs[3]]);
                    insert.GetAwaiter().GetResult();
                }
            }
            CheckGracefulSwordDance(harmony, combat, player, enemy);
        }
        finally
        {
            manager.History.Clear();
            harmony.UnpatchAll(harmony.Id);
        }
        Console.WriteLine("PASS: Dagger Restage damage history and normal/upgraded Carian Grandeur shuffle previews.");
    }

    private static void CheckGracefulSwordDance(HarmonyLib.Harmony harmony, CombatState combat, Player player, Creature enemy)
    {
        var otherEnemy = new Creature(player, 70, 70) { CombatState = combat };
        AccessTools.Field(typeof(Creature), "<Side>k__BackingField").SetValue(otherEnemy, CombatSide.Enemy);
        enemy.CombatState = combat;
        var enemies = (List<Creature>)AccessTools.Field(typeof(CombatState), "_enemies").GetValue(combat)!;
        enemies.AddRange([enemy, otherEnemy]);
        var power = (DuchessGracefulSwordDancePower)ModelDb.Power<DuchessGracefulSwordDancePower>().ToMutable();
        AccessTools.PropertySetter(typeof(PowerModel), nameof(PowerModel.Owner)).Invoke(power, [player.Creature]);
        power.SetAmount(7, false);
        var damage = typeof(NightMustStay.Core.Compatibility.Sts2BranchCompat).GetMethods().Single(method =>
            method.Name == "Damage" && method.GetParameters() is { Length: 6 } parameters
            && parameters[1].ParameterType == typeof(IEnumerable<Creature>) && parameters[2].ParameterType == typeof(decimal));
        harmony.Patch(damage, prefix: new HarmonyMethod(typeof(DuchessDamagePreviewRegression), nameof(CaptureDanceDamage)));
        var dodge = ModelDb.Card<DuchessDodge>().ToMutable();
        var defend = ModelDb.Card<DuchessDefend>().ToMutable();
        dodge.Owner = defend.Owner = player;
        DanceDamage.Clear();
        foreach (CardModel card in new[] { dodge, defend, dodge, dodge, dodge })
            power.AfterCardPlayed(null!, TrackingArrowRegression.MakePlay(card, player)).GetAwaiter().GetResult();
        if (DanceDamage.Count != 2 || DanceDamage.Any(hit => hit.Amount != 7 || hit.Props != ValueProp.Unpowered
                || hit.Source != null || !hit.Targets.SequenceEqual(enemies)))
            throw new Exception("Every second Dodge must deal one instance of independent power damage to all enemies.");
        Console.WriteLine("PASS: Graceful Sword Dance pairs nonconsecutive Dodges and deals independent AOE damage.");
    }

    private static bool CaptureDanceDamage(IEnumerable<Creature> __1, decimal __2, ValueProp __3, CardModel? __5,
        ref Task<IEnumerable<DamageResult>> __result)
    {
        DanceDamage.Add((__1.ToArray(), __2, __3, __5));
        __result = Task.FromResult(Enumerable.Empty<DamageResult>());
        return false;
    }

    private static async Task MoveAsync(CardModel card, CardPile from, CardPile to)
    {
        await Task.Yield();
        from.RemoveInternal(card, silent: true);
        to.AddInternal(card, silent: true);
    }

    private static bool CaptureAttackDamage(AttackCommand __instance, ref Task<AttackCommand> __result)
    {
        _attackDamage = (decimal)AccessTools.Field(typeof(AttackCommand), "_damagePerHit").GetValue(__instance)!;
        __result = Task.FromResult(__instance);
        return false;
    }

    private static bool ForceCombatInProgress(ref bool __result)
    {
        __result = true;
        return false;
    }
}
