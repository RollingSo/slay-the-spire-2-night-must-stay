using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using NightMustStay.Core.Models.Cards;
using NightMustStay.Core.Models.Characters;
using NightMustStay.Core.Models.Power;
internal static partial class WylderBattleArtRegression
{
 private static readonly List<CardModel> FinalAuto=new();
 private static Action<CardModel,Creature?>? ResolveFinalAuto;
 private static void FinalThreeCards()
 {
  int start=_checks;
  var h=new HarmonyLib.Harmony("wylder.final.three");
  h.CreateClassProcessor(typeof(Wylder).Assembly.GetType("NightMustStay.Core.Patches.WylderGrantedDesperationPatch")!).Patch();
  h.CreateClassProcessor(typeof(Wylder).Assembly.GetType("NightMustStay.Core.Patches.WylderGrantedDesperationTextPatch")!).Patch();
  h.CreateClassProcessor(typeof(Wylder).Assembly.GetType("NightMustStay.Core.Patches.WylderGrantedDesperationHoverPatch")!).Patch();
  h.Patch(AccessTools.Method(typeof(CardSelectCmd),nameof(CardSelectCmd.FromHand)),prefix:new HarmonyMethod(typeof(WylderBattleArtRegression),nameof(NovemberSelect)));
  h.Patch(AccessTools.Method(typeof(CardCmd),nameof(CardCmd.AutoPlay)),prefix:new HarmonyMethod(typeof(WylderBattleArtRegression),nameof(FinalAutoPlay)));
  try
  {
   Fixture();var loneLastResort=Card(ModelDb.Card<WylderLastResort>(),false);Put(loneLastResort,PileType.Hand);
   Check(!(bool)AccessTools.PropertyGetter(typeof(CardModel),"IsPlayable").Invoke(loneLastResort,null)!,"Last Resort cannot open an empty selector as the sole hand card");
   var lastResortTarget=Card(ModelDb.Card<WylderStrike>(),false);Put(lastResortTarget,PileType.Hand);
   Check((bool)AccessTools.PropertyGetter(typeof(CardModel),"IsPlayable").Invoke(loneLastResort,null)!,"Last Resort is playable with another hand card");
   foreach(bool up in new[]{false,true})
   {
    foreach(var model in new CardModel[]{ModelDb.Card<WylderEndlessWill>(),ModelDb.Card<WylderLastResort>(),ModelDb.Card<WylderShriekOfMilos>()})
    {
     Fixture();var card=Card(model,up);
     Check(card.EnergyCost.GetResolved()==(up?0:1)&&card.TargetType==TargetType.Self,"Final three cost upgrade and targeting");
     Check(card.Type==(card is WylderEndlessWill?CardType.Power:CardType.Skill)&&card.Rarity==(card is WylderEndlessWill?CardRarity.Uncommon:CardRarity.Rare),"Final three type and rarity");
     Check(card.Keywords.Contains(CardKeyword.Exhaust)==(card is WylderLastResort or WylderShriekOfMilos),"Last Resort and Shriek of Milos have native Exhaust");
    }
    Fixture();Play(Card(ModelDb.Card<WylderShriekOfMilos>(),up));
    var shriek=_owner.Creature.GetPower<WylderShriekOfMilosPower>()!;
    Check(shriek!=null&&_enemies.All(e=>e.GetPowerAmount<VulnerablePower>()==0)
      && _owner.Creature.GetPowerAmount<VigorPower>()==0,"Milos schedules its next-turn power");
    var attack=Card(ModelDb.Card<WylderStrike>(),false);
    var multiplier=AccessTools.Method(typeof(WylderShriekOfMilosPower),"DamageMultiplier");
    decimal Multiplier()=> (decimal)multiplier.Invoke(shriek,new object[]{_owner.Creature,attack,MegaCrit.Sts2.Core.ValueProps.ValueProp.Move})!;
    Check(Multiplier()==1,"Milos does not boost the turn when played");
    var combat=_owner.Creature.CombatState!;
    AccessTools.Method(typeof(WylderShriekOfMilosPower),"Schedule").Invoke(shriek,new object[]{combat.RoundNumber});
    shriek!.AfterSideTurnStart(CombatSide.Player,new[]{_owner.Creature},combat).GetAwaiter().GetResult();
    Check(Multiplier()==2,"Milos previews doubled damage on the eligible turn");
    var attackPlay=TrackingArrowRegression.MakePlay(attack,_owner);
    shriek.BeforeCardPlayed(attackPlay).GetAwaiter().GetResult();
    Check(Multiplier()==2,"Milos doubles the first attack through its entire resolution");
    shriek.AfterCardPlayedLate(null!,attackPlay).GetAwaiter().GetResult();
    Check(Multiplier()==1,"Milos does not boost a subsequent attack");
    Fixture();var will=Card(ModelDb.Card<WylderEndlessWill>(),up);Play(will);
    var power=_owner.Creature.GetPower<WylderEndlessWillPower>()!;
    ((Task)AccessTools.Method(typeof(WylderEndlessWillPower),"Trigger").Invoke(power,null)!).GetAwaiter().GetResult();
    Check(_owner.Creature.HasPower<WylderPursuitPower>(),"Endless Will enters Pursuit");
    Play(Card(ModelDb.Card<WylderStrike>(),false));Check(!_owner.Creature.HasPower<WylderPursuitPower>(),"Pursuit consumed normally");
    ((Task)AccessTools.Method(typeof(WylderEndlessWillPower),"Trigger").Invoke(power,null)!).GetAwaiter().GetResult();Check(_owner.Creature.HasPower<WylderPursuitPower>(),"Endless Will repeatedly reenters");
    Fixture();_payment=Card(ModelDb.Card<WylderStrike>(),false);Put(_payment,PileType.Hand);var other=Card(ModelDb.Card<WylderDefend>(),false);Put(other,PileType.Hand);
    Play(Card(ModelDb.Card<WylderLastResort>(),up));
    Check(_payment.EnergyCost.GetResolved()==1&&other.EnergyCost.GetResolved()==1,"Last Resort changes neither card's cost");
    var helper=typeof(Wylder).Assembly.GetType("NightMustStay.Core.Models.Cards.WylderGrantedDesperation")!;
    Check((bool)AccessTools.Method(helper,"Is").Invoke(null,new object[]{_payment})!&&!(bool)AccessTools.Method(helper,"Is").Invoke(null,new object[]{other})!,"Last Resort tags only selected copy");
    FinalAuto.Clear();_payment.BeforeSideTurnEnd(null!,CombatSide.Player,new[]{_owner.Creature}).GetAwaiter().GetResult();Check(FinalAuto.Count==0,"Normal hand card blocks granted Desperation");
    Put(other,PileType.Discard);_payment.BeforeSideTurnEnd(null!,CombatSide.Player,new[]{_owner.Creature}).GetAwaiter().GetResult();Check(FinalAuto.SequenceEqual(new[]{_payment}),"Granted Desperation actually auto-plays selected ordinary card");
    Check(_payment.EnergyCost.GetResolved()==1,"Granted Desperation leaves the card's cost unchanged after play");
    Fixture();_payment=Card(ModelDb.Card<WylderIntenseBurning>(),false);Put(_payment,PileType.Hand);Play(Card(ModelDb.Card<WylderLastResort>(),up));
    Check((bool)AccessTools.Method(helper,"Is").Invoke(null,new object[]{_payment})! && _payment.EnergyCost.CostsX && !_payment.EnergyCost.HasLocalModifiers,"X card gains Desperation without a cost modifier");
    Fixture();_payment=Card(ModelDb.Card<WylderStrike>(),false);Put(_payment,PileType.Hand);Play(Card(ModelDb.Card<WylderLastResort>(),up));Play(Card(ModelDb.Card<WylderLastResort>(),up));
    Check(_payment.EnergyCost.GetResolved()==1,"Repeated Last Resort leaves the cost unchanged");
    var native=Card(ModelDb.Card<WylderEndTheNight>(),false);Put(native,PileType.Hand);FinalAuto.Clear();
    _payment.BeforeSideTurnEnd(null!,CombatSide.Player,new[]{_owner.Creature}).GetAwaiter().GetResult();native.BeforeSideTurnEnd(null!,CombatSide.Player,new[]{_owner.Creature}).GetAwaiter().GetResult();
    Check(FinalAuto.SequenceEqual(new[]{_payment,native}),"Mixed granted and native Desperation each auto-play exactly once");
   }
   foreach(bool executionFirst in new[]{true,false})
   foreach(int remainingHp in new[]{49,50})
   {
    Fixture();FinalAuto.Clear();
    var execution=Card(ModelDb.Card<WylderDesperateSurvival>(),false);
    var damage=Card(ModelDb.Card<WylderDesperateFlurry>(),false);
    var followUp=Card(ModelDb.Card<WylderEndTheNight>(),false);
    foreach(var card in executionFirst?new[]{execution,damage,followUp}:new[]{damage,followUp,execution})
        Put(card,PileType.Hand);
    Creature? weakened=null;
    ResolveFinalAuto=(card,target)=>
    {
        if(card==damage)
        {
            weakened=target??throw new Exception("Missing damage target");
            weakened.SetCurrentHpInternal(remainingHp);
        }
        if(card==execution)
        {
            Check(ReferenceEquals(target,weakened),"Desperate Survival must pick the newly eligible enemy");
            target!.SetCurrentHpInternal(0);
        }
    };
    var first=executionFirst?execution:damage;
    first.BeforeSideTurnEnd(null!,CombatSide.Player,new[]{_owner.Creature}).GetAwaiter().GetResult();
    Check(FinalAuto.SequenceEqual(remainingHp==49?new[]{damage,execution,followUp}:new[]{damage,followUp}),
        "Desperate Survival fires as soon as another Desperation card leaves an enemy below 50, regardless of hand order");
   }
  }finally{ResolveFinalAuto=null;h.UnpatchAll(h.Id);}
  Console.WriteLine($"PASS: {_checks-start} final-three checks: cost upgrades, native damage preview/multihit, Vulnerable, buff consumption, repeated Pursuit and granted Desperation autoplay.");
 }
 public static bool FinalAutoPlay(CardModel card,Creature? target,ref Task __result){FinalAuto.Add(card);ResolveFinalAuto?.Invoke(card,target);Put(card,PileType.Discard);__result=Task.CompletedTask;return false;}
}
