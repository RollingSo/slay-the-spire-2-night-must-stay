using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using NightMustStay.Core.Compatibility;
using NightMustStay.Core.Models.Cards;
using NightMustStay.Core.Models.Power;

internal static class HuntRegression
{
    private static readonly List<(Player Player, decimal Count)> Draws = new();

    public static void Run()
    {
        var harmony = new HarmonyLib.Harmony("night-must-stay.tests.hunt");
        Patch(typeof(CardPileCmd), nameof(CardPileCmd.Draw),
            [typeof(PlayerChoiceContext), typeof(decimal), typeof(Player), typeof(bool)], nameof(Draw));
        Patch(typeof(PowerCmd), nameof(PowerCmd.Decrement), [typeof(PowerModel)], nameof(Decrement));
        Patch(typeof(Sts2BranchCompat), nameof(Sts2BranchCompat.Damage),
            [typeof(PlayerChoiceContext), typeof(Creature), typeof(decimal), typeof(ValueProp), typeof(Creature), typeof(CardModel)],
            nameof(Damage));

        try
        {
            var combat = new CombatState();
            Player firstHunter = AddPlayer(combat);
            Player secondHunter = AddPlayer(combat);
            Player teammate = AddPlayer(combat);
            Player downedHunter = AddPlayer(combat);
            AddPower<HuntPower>(firstHunter.Creature, 2);
            AddPower<HuntPower>(secondHunter.Creature, 4);
            AddPower<HuntPower>(downedHunter.Creature, 2);
            downedHunter.Creature.SetCurrentHpInternal(0);

            var enemy = new Creature(TrackingArrowRegression.MakePlayer(), 70, 70) { CombatState = combat };
            AccessTools.Field(typeof(Creature), "<Side>k__BackingField").SetValue(enemy, CombatSide.Enemy);
            var mark = AddPower<NightMustStayMarkPower>(enemy, 2);
            var context = new BlockingPlayerChoiceContext();
            (Player, decimal)[] expected = [(firstHunter, 2m), (secondHunter, 4m)];
            Draws.Clear();

            foreach (Player dealer in new[] { teammate, firstHunter })
            {
                var attack = ModelDb.Card<WylderStrike>().ToMutable();
                attack.Owner = dealer;
                mark.AfterDamageReceived(context, enemy,
                    new DamageResult(enemy, ValueProp.Move) { UnblockedDamage = 5 },
                    ValueProp.Move, dealer.Creature, attack).GetAwaiter().GetResult();
            }

            mark.TriggerOne(context, teammate.Creature, ModelDb.Card<WylderStrike>()).GetAwaiter().GetResult();
            if (mark.Amount != 0 || !Draws.SequenceEqual(expected.Concat(expected)))
                throw new Exception("Each Mark trigger must draw for each living Hunt owner once, including the attacker if eligible.");

            Console.WriteLine("PASS: teammate and self Mark triggers draw once for each living Hunt owner and respect stacks and depleted Marks (draw and damage commands stubbed).");
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
        }

        void Patch(Type type, string method, Type[] arguments, string prefix) =>
            harmony.Patch(AccessTools.Method(type, method, arguments),
                prefix: new HarmonyMethod(typeof(HuntRegression), prefix));
    }

    private static Player AddPlayer(CombatState combat)
    {
        Player player = TrackingArrowRegression.MakePlayer();
        var creature = new Creature(player, 70, 70) { CombatState = combat };
        AccessTools.Field(typeof(Player), "<Creature>k__BackingField").SetValue(player, creature);
        AccessTools.Field(typeof(Player), "_relics").SetValue(player, new List<RelicModel>());
        ((List<Creature>)AccessTools.Field(typeof(CombatState), "_allies").GetValue(combat)!).Add(creature);
        return player;
    }

    private static T AddPower<T>(Creature creature, int amount) where T : PowerModel
    {
        var power = (T)ModelDb.Power<T>().ToMutable();
        AccessTools.PropertySetter(typeof(PowerModel), nameof(PowerModel.Owner)).Invoke(power, [creature]);
        power.SetAmount(amount, false);
        ((List<PowerModel>)AccessTools.Field(typeof(Creature), "_powers").GetValue(creature)!).Add(power);
        return power;
    }

    private static bool Draw(decimal count, Player player, ref Task<IEnumerable<CardModel>> __result)
    {
        Draws.Add((player, count));
        __result = Task.FromResult<IEnumerable<CardModel>>(Array.Empty<CardModel>());
        return false;
    }

    private static bool Decrement(PowerModel power, ref Task __result)
    {
        power.SetAmount(power.Amount - 1, false);
        __result = Task.CompletedTask;
        return false;
    }

    private static bool Damage(ref Task<IEnumerable<DamageResult>> __result)
    {
        __result = Task.FromResult<IEnumerable<DamageResult>>(Array.Empty<DamageResult>());
        return false;
    }
}
