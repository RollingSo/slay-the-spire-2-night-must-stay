"""Deterministic code/text export from the current local Duchess snapshot.

Translations below are authored text templates, not an external translation service.
Check the authoritative Feishu table before editing design/duchess/cards.json.
Run after editing that file; --check never modifies files.
"""
import argparse
import difflib
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
ROWS = json.loads((ROOT / 'design/duchess/cards.json').read_text(encoding='utf-8'))
NAME_LOCALIZATION = json.loads((ROOT / 'design/card_name_localization.json').read_text(encoding='utf-8'))['cards']

def validate_upgrade_contracts():
    keyword_flags = {'upgradeRetain', 'upgradeInnate', 'upgradeRemoveExhaust'}
    keyword_only_rows = []
    for row in ROWS:
        opt = row[8] if len(row) > 8 else {}
        value_change = any(effect[1] != effect[2] for effect in row[7])
        # Cost upgrades are shown by the card's energy badge, not duplicated in rules text.
        text_rule_change = bool(opt.get('upgradeTokens')) or bool(opt.get('upgradeX')) or opt.get('upgradedMoment', -1) >= 0 or opt.get('upgradeHits', -1) >= 0
        keyword_change = any(opt.get(key) for key in keyword_flags)
        # The game reads only .description, not .upgradeDescription. Any textual
        # upgrade must therefore be encoded with its native IfUpgraded formatter.
        if text_rule_change and effects_text(row, 0, False) == effects_text(row, 0, True):
            raise ValueError(f'{row[0]} upgrades its mechanics but has no visible upgraded rules-text difference')
        if not (value_change or text_rule_change or keyword_change):
            if any(effects_text(row, language, False) != effects_text(row, language, True) for language in range(3)):
                raise ValueError(f'{row[0]} has unexplained upgraded rules text')
        for language in range(3):
            base = effects_text(row, language, False)
            upgraded = effects_text(row, language, True)
            combined = runtime_description(row, language)
            if expand_upgrade_conditionals(combined, False) != base or expand_upgrade_conditionals(combined, True) != upgraded:
                raise ValueError(f'{row[0]} {language}: runtime description does not render both upgrade states')
        if opt.get('upgradeTokens'):
            base, upgraded = effects_text(row, 0, False), effects_text(row, 0, True)
            token_name = '辉剑' if any(effect[0] in ('RadiantBladeToDraw', 'RadiantBladeToHand', 'InstinctRadiantBladesToDraw', 'TransformDrawToRadiantBlade') for effect in row[7]) else '闪避'
            if f'[gold]{token_name}+[/gold]' in base or f'[gold]{token_name}+[/gold]' not in upgraded:
                raise ValueError(f'{row[0]} must generate {token_name} before upgrade and {token_name}+ only after upgrade')
        if keyword_change and not (value_change or text_rule_change):
            keyword_only_rows.append(row[0])

    source = (ROOT / 'src/Core/Models/Cards/DuchessCard.cs').read_text(encoding='utf-8')
    required_mutations = ('AddKeyword(CardKeyword.Retain)', 'AddKeyword(CardKeyword.Innate)',
                          'RemoveKeyword(CardKeyword.Exhaust)')
    if any(flag in str(ROWS) for flag in keyword_flags) and any(call not in source for call in required_mutations):
        raise ValueError('Duchess keyword upgrades must be explicit OnUpgrade mutations for upgrade previews')
    if any(effect[0] == 'Replay' for row in ROWS for effect in row[7]) and 'case "Replay":' not in source:
        raise ValueError('Native Replay must be accepted as a declarative marker by DuchessCard.OnPlay')
    if ('NextTurnEnergy' in str(ROWS) or 'FutureMomentEnergy' in str(ROWS)) \
            and '"Energy" or "NextTurnEnergy" or "FutureMomentEnergy"' not in source:
        raise ValueError('Duchess energyIcons variables must be backed by EnergyVar')
    for row in ROWS:
        for language in range(3):
            for upgraded in (False, True):
                if '[E]' in effects_text(row, language, upgraded):
                    raise ValueError(f'{row[0]} {language}: raw [E] is not a renderable energy icon; use energyIcons()')

def model_id(name):
    return re.sub(r'(?<!^)(?=[A-Z])', '_', 'Duchess' + name).upper()

def runtime_description(row, language):
    """Embed nonnumeric upgrades in the one description the game actually reads."""
    base = effects_text(row, language, False)
    upgraded = effects_text(row, language, True)
    parts = []
    for op, a0, a1, b0, b1 in difflib.SequenceMatcher(None, base, upgraded, autojunk=False).get_opcodes():
        before, after = base[a0:a1], upgraded[b0:b1]
        if op == 'equal':
            parts.append(before)
            continue
        if any(char in before + after for char in '{}|'):
            raise ValueError(f'{row[0]}: upgrade changes a formatter expression; author the conditional explicitly')
        parts.append('{IfUpgraded:show:' + after + '|' + before + '}')
    return ''.join(parts)

def expand_upgrade_conditionals(text, upgraded):
    return re.sub(r'\{IfUpgraded:show:([^{}|]*)\|([^{}]*)\}',
                  lambda match: match.group(1 if upgraded else 2), text)

def combat_damage_preview(language):
    # Match native BodySlam: combat-only calculated result, never a library zero.
    preview = ['（造成{CalculatedDamage:diff()}点伤害）',
               '(Deals {CalculatedDamage:diff()} damage)',
               '({CalculatedDamage:diff()}ダメージを与える)'][language]
    return '{InCombat:\n' + preview + '|}'

def uses_calculated_damage(row):
    opt = row[8]
    return opt.get('restageDivisor') or opt.get('concealedTripleDamage') or any(
        e[0] in ('ConcealedBonusDamage', 'MomentBonusDamage', 'ShuffleDoubleDamage') for e in row[7])

def effects_text(row, language, upgraded=False):
    opt = row[8] if len(row) > 8 else {}
    out = []
    # Native keywords are rendered from CanonicalKeywords. Do not duplicate
    # Retain, Exhaust or Innate in authored rules text.
    if opt.get('reaction'):
        out.append(['[gold]反应[/gold]。', '[gold]Reaction[/gold].', '[gold]リアクション[/gold]。'][language])
    if opt.get('unplayable'):
        out.append(['无法打出。', 'Cannot be played.', 'プレイできない。'][language])
    for effect in row[7]:
        kind = effect[0]
        var_key = 'Block' if kind in ('AllyBlock', 'BlockPerExhaust') else 'ExtraDamage' if kind in ('ConcealedBonusDamage', 'MomentBonusDamage') else kind
        var = '{' + var_key + ':diff()}'
        dodge = ['闪避', 'Dodge', '回避'][language] + ('+' if upgraded and opt.get('upgradeTokens') else '')
        if kind == 'Damage':
            hits = opt.get('upgradeHits', opt.get('hits', 1)) if upgraded else opt.get('hits', 1)
            target = ['对所有敌人', 'to ALL enemies', '敵全体に'][language] if opt.get('all') else ['', '', '敵1体に'][language]
            damage_var = '{CalculatedDamage:diff()}' if uses_calculated_damage(row) else var
            text = [f'{target}造成{var}点伤害' + (f'，共{hits}次' if hits > 1 else '') + '。',
                    f'Deal {damage_var} damage' + (' ' + target if target else '') + (f' {hits} times' if hits > 1 else '') + '.',
                    f'{target}{damage_var}ダメージを' + (f'{hits}回' if hits > 1 else '') + '与える。'][language]
            if language == 0:
                text = f'{target}造成{damage_var}点伤害' + (f'，共{hits}次' if hits > 1 else '') + '。'
        else:
            templates = {
                'OtherPlayersEnergy': ['其他玩家获得{OtherPlayersEnergy:energyIcons()}。', 'Other players gain {OtherPlayersEnergy:energyIcons()}.', 'ほかのプレイヤーが{OtherPlayersEnergy:energyIcons()}を得る。'],
                'AllyConcealmentPass': [f'给予另一名玩家{var}层[gold]隐匿[/gold]。将这张牌加入其[gold]抽牌堆[/gold]。', f'Give another player {var} [gold]Concealment[/gold]. Add this card to their [gold]draw pile[/gold].', f'ほかのプレイヤー1人に[gold]隠密[/gold]{var}を与える。このカードをそのプレイヤーの[gold]山札[/gold]に加える。'],
                'RewindDamage': ['造成{CalculationBase:diff()}点伤害。\n使[gold]时刻[/gold]逆时针变化为0。\n每变化1点[gold]时刻[/gold]，伤害增加{ExtraDamage:diff()}。', 'Deal {CalculationBase:diff()} damage.\nRewind [gold]Moment[/gold] counterclockwise to 0.\nIncrease damage by {ExtraDamage:diff()} per step.', '{CalculationBase:diff()}ダメージを与える。\n[gold]時刻[/gold]を反時計回りに0まで戻す。\n1変化するたびにダメージが{ExtraDamage:diff()}増加する。'],
                'RememberMoment': ['下个回合开始时，[gold]时刻[/gold]不会重置为0。', 'At the start of your next turn, [gold]Moment[/gold] will not reset to 0.', '次のターン開始時、[gold]時刻[/gold]は0にリセットされない。'],
                'MomentEffectEnergy': ['触发[gold]时刻[/gold]效果时，获得{MomentEffectEnergy:energyIcons()}。', 'Whenever you trigger a [gold]Moment[/gold] effect, gain {MomentEffectEnergy:energyIcons()}.', '[gold]時刻[/gold]効果を発動するたび、{MomentEffectEnergy:energyIcons()}を得る。'],
                'ConcealedStrength': [f'[gold]隐匿[/gold]时，获得{var}点[gold]力量[/gold]。', f'While [gold]Concealed[/gold], gain {var} [gold]Strength[/gold].', f'[gold]隠密[/gold]中、[gold]筋力[/gold]{var}を得る。'],
                'ZeroCostAttackBonus': [f'耗能为0的牌攻击伤害增加{var}。', f'Attacks that cost 0 deal {var} more damage.', f'コスト0のアタックはダメージが{var}増加する。'],
                'DodgePlayAoe': [f'每打出2张[gold]闪避[/gold]，对所有敌人造成{var}点伤害。', f'For every 2 [gold]Dodge[/gold] cards you play, deal {var} damage to ALL enemies.', f'[gold]回避[/gold]を2枚プレイするたび、敵全体に{var}ダメージを与える。'],
                'DrawDodgeFromPile': [f'从[gold]抽牌堆[/gold]中抽取{var}张[gold]闪避[/gold]。', f'Draw {var} [gold]Dodge[/gold] from your [gold]draw pile[/gold].', f'[gold]山札[/gold]から[gold]回避[/gold]を{var}枚引く。'],
                'MomentZeroSkillDiscount': [f'在[gold]时刻0[/gold]时，技能牌的耗能减少{var}。', f'At [gold]Moment 0[/gold], Skills cost {var} less Energy.', f'[gold]時刻0[/gold]の間、スキルのコストが{var}減少する。'],
                'MomentEffectConcealment': [f'触发[gold]时刻[/gold]效果时，获得{var}层[gold]隐匿[/gold]。', f'Whenever a [gold]Moment[/gold] effect triggers, gain {var} [gold]Concealment[/gold].', f'[gold]時刻[/gold]効果が発動するたび、[gold]隠密[/gold]を{var}得る。'],
                'MomentThreeSkillConcealment': [f'在[gold]时刻3[/gold]打出技能牌时，获得{var}层[gold]隐匿[/gold]。', f'Whenever you play a Skill at [gold]Moment 3[/gold], gain {var} [gold]Concealment[/gold].', f'[gold]時刻3[/gold]でスキルをプレイするたび、[gold]隠密[/gold]を{var}得る。'],
                'MomentMatchingCostDraw': [f'打出耗能与当前[gold]时刻[/gold]相同的牌时，抽{var}张牌。', f'Whenever you play a card whose Energy cost matches your current [gold]Moment[/gold], draw {var} card.', f'現在の[gold]時刻[/gold]と同じコストのカードをプレイするたび、カードを{var}枚引く。'],
                'ShuffleDoubleDamage': ['这张牌每次被洗入[gold]抽牌堆[/gold]时，伤害翻倍。\n打出后重置此加成。', 'Each time this card is shuffled into your [gold]draw pile[/gold], double its damage.\nReset this bonus after playing it.', 'このカードが[gold]山札[/gold]に加えてシャッフルされるたび、ダメージが2倍になる。\nプレイ後、この効果によるダメージ増加がリセットされる。'],
                'ConcealedKillNextCombatStrength': [f'若本场战斗中在[gold]隐匿[/gold]状态下[gold]斩杀[/gold]敌人，在下场战斗开始时获得{var}点[gold]力量[/gold]。', f'If you trigger [gold]Fatal[/gold] while [gold]Concealed[/gold] this combat, gain {var} [gold]Strength[/gold] at the start of the next combat.', f'この戦闘中に[gold]隠密[/gold]状態で[gold]リーサル[/gold]を発動したなら、次の戦闘開始時に[gold]筋力[/gold]{var}を得る。'],
                'ReturnSelfToHand': ['每当[gold]时刻[/gold]到达5时，将这张牌加入[gold]手牌[/gold]。', 'Whenever [gold]Moment[/gold] reaches 5, return this card to your [gold]hand[/gold].', '[gold]時刻[/gold]が5に到達するたび、このカードを[gold]手札[/gold]に戻す。'],
                'ShuffleHandAllDraw': ['将所有[gold]手牌[/gold]洗入[gold]抽牌堆[/gold]，抽等同于洗入数量的牌。', 'Shuffle your entire [gold]hand[/gold] into your [gold]draw pile[/gold], then draw that many cards.', '[gold]手札[/gold]をすべて[gold]山札[/gold]に加えてシャッフルし、同じ枚数引く。'],
                'Block': [f'获得{var}点[gold]格挡[/gold]。', f'Gain {var} [gold]Block[/gold].', f'[gold]ブロック[/gold]{var}を得る。'],
                'TurnStartSwap': ['每回合开始时，选择1张[gold]手牌[/gold]洗入[gold]抽牌堆[/gold]，抽1张牌。', 'At the start of each turn, choose 1 card in your [gold]hand[/gold], shuffle it into your [gold]draw pile[/gold], then draw 1 card.', '毎ターン開始時、[gold]手札[/gold]から1枚選んで[gold]山札[/gold]に加えてシャッフルし、カードを1枚引く。'],
                'HandToDrawTopBlock': [f'将[gold]手牌[/gold]中任意张牌放到[gold]抽牌堆[/gold]顶部。\n每放回1张，获得{var}点[gold]格挡[/gold]。', f'Put any number of cards from your [gold]hand[/gold] on top of your [gold]draw pile[/gold].\nGain {var} [gold]Block[/gold] for each card returned.', f'[gold]手札[/gold]から好きな枚数を[gold]山札[/gold]の一番上に置く。\n戻したカード1枚につき[gold]ブロック[/gold]{var}を得る。'],
                'AllyIntangible': [f'所有玩家获得{var}层[gold]无实体[/gold]。', f'ALL players gain {var} [gold]Intangible[/gold].', f'プレイヤー全員が[gold]無形[/gold]{var}を得る。'],
                'DrawUntilMomentHandSize': ['抽取卡牌，直至[gold]手牌[/gold]数等同于当前[gold]时刻[/gold]。', 'Draw cards until the number of cards in your [gold]hand[/gold] equals your current [gold]Moment[/gold].', '[gold]手札[/gold]の枚数が現在の[gold]時刻[/gold]と等しくなるまでカードを引く。'],
                'AoeDamage': [f'对所有敌人额外造成{var}点伤害。', f'Deal {var} additional damage to ALL enemies.', f'敵全体に追加で{var}ダメージを与える。'],
                'ExtraDamage': [f'额外造成{var}点伤害。', f'Deal {var} additional damage.', f'追加で{var}ダメージを与える。'],
                'AllyBlock': [f'所有玩家获得{var}点[gold]格挡[/gold]。', f'ALL players gain {var} [gold]Block[/gold].', f'プレイヤー全員が[gold]ブロック[/gold]{var}を得る。'],
                'Draw': [f'抽{var}张牌。', f'Draw {var} cards.', f'カードを{var}枚引く。'],
                'ReactionDraw': [f'回合中抽到[gold]反应[/gold]牌时，额外抽{var}张牌。', f'Whenever you draw a [gold]Reaction[/gold] card during your turn, draw {var} additional card.', f'[gold]リアクション[/gold]のカードを引くたび、追加で{var}枚引く。'],
                'ReactionDrawBlock': [f'回合中抽到[gold]反应[/gold]牌时，获得{var}点[gold]格挡[/gold]。', f'Whenever you draw a [gold]Reaction[/gold] card during your turn, gain {var} [gold]Block[/gold].', f'自分のターン中に[gold]リアクション[/gold]のカードを引くたび、[gold]ブロック[/gold]{var}を得る。'],
                'LoseConcealment': [f'失去{var}层[gold]隐匿[/gold]。', f'Lose {var} [gold]Concealment[/gold].', f'[gold]隠密[/gold]を{var}失う。'],
                'ExhaustHandUpTo': [f'[gold]消耗[/gold][gold]手牌[/gold]中最多{var}张牌。', f'[gold]Exhaust[/gold] up to {var} cards from your [gold]hand[/gold].', f'[gold]手札[/gold]から最大{var}枚を[gold]廃棄[/gold]する。'],
                'BlockPerExhaust': [f'每[gold]消耗[/gold]1张牌，获得{var}点[gold]格挡[/gold]。', f'Gain {var} [gold]Block[/gold] for each card [gold]Exhausted[/gold].', f'カードを1枚[gold]廃棄[/gold]するたびに、[gold]ブロック[/gold]{var}を得る。'],
                'Concealment': [f'获得{var}层[gold]隐匿[/gold]。', f'Gain {var} [gold]Concealment[/gold].', f'[gold]隠密[/gold]{var}を得る。'],
                'ConcealedBonusDamage': [f'[gold]隐匿[/gold]时打出，伤害额外加{var}。', f'If played while [gold]Concealed[/gold], deal {var} additional damage.', f'[gold]隠密[/gold]中にプレイすると、追加で{var}ダメージを与える。'],
                'MomentBonusDamage': [f'伤害增加{var}。', f'Increase damage by {var}.', f'ダメージが{var}増加する。'],
                'DrawReactionDamageBoost': [f'抽到这张牌时，使其在下次打出前伤害增加{var}。', f'When drawn, this card deals {var} more damage until it is next played.', f'このカードを引いたとき、次にプレイするまでダメージが{var}増加する。'],
                'DrawReactionFromPile': ['从[gold]抽牌堆[/gold]中随机抽取1张[gold]反应[/gold]牌。', 'Draw 1 random [gold]Reaction[/gold] card from your [gold]draw pile[/gold].', '[gold]山札[/gold]からランダムな[gold]リアクション[/gold]のカードを1枚引く。'],
                'RadiantBladeGrowth': [f'每打出1张[gold]辉剑[/gold]，本场战斗中所有[gold]辉剑[/gold]的伤害+{var}。', f'Whenever you play a [gold]Glintblade[/gold], all [gold]Glintblades[/gold] gain {var} damage for this combat.', f'[gold]輝剣[/gold]をプレイするたび、この戦闘中すべての[gold]輝剣[/gold]のダメージが{var}増加する。'],
                'FullBlockRadiantBlade': [f'本回合首次完全[gold]格挡[/gold]住一次完整攻击时，将{var}张[gold]辉剑[/gold]加入[gold]手牌[/gold]。', f'The first time you fully [gold]block[/gold] an entire attack this turn, add {var} [gold]Glintblades[/gold] to your [gold]hand[/gold].', f'このターン初めて攻撃全体を完全に防いだとき、[gold]輝剣[/gold]を{var}枚[gold]手札[/gold]に加える。'],
                'EndTurnDodge': [f'回合结束时，将{var}张[gold]{dodge}[/gold]洗入[gold]抽牌堆[/gold]。', f'At the end of your turn, shuffle {var} [gold]{dodge}[/gold] into your [gold]draw pile[/gold].', f'ターン終了時、[gold]{dodge}[/gold]を{var}枚[gold]山札[/gold]に加えてシャッフルする。'],
                'EndTurnRetain': [f'本回合结束时，[gold]保留[/gold]最多{var}张[gold]手牌[/gold]。', f'At the end of this turn, [gold]retain[/gold] up to {var} cards from your [gold]hand[/gold].', f'このターン終了時、[gold]手札[/gold]から最大{var}枚保留する。'],
                'MomentFiveFirstEnergy': ['到达[gold]时刻6[/gold]时，获得{MomentFiveFirstEnergy:energyIcons()}。', 'Whenever [gold]Moment[/gold] reaches 6, gain {MomentFiveFirstEnergy:energyIcons()}.', '[gold]時刻[/gold]が6に到達するたび、{MomentFiveFirstEnergy:energyIcons()}を得る。'],
                'MomentFiveBlock': [f'到达[gold]时刻2[/gold]时，获得{var}点[gold]格挡[/gold]。', f'When you reach [gold]Moment 2[/gold], gain {var} [gold]Block[/gold].', f'[gold]時刻2[/gold]に到達したとき、[gold]ブロック[/gold]{var}を得る。'],
                'MomentTwelveEndTurn': ['到达[gold]时刻12[/gold]时，结束你的回合。', 'When you reach [gold]Moment 12[/gold], end your turn.', '[gold]時刻12[/gold]に到達したとき、ターンを終了する。'],
                'RestageEndTurnAoe': [f'本回合每造成过{var}点伤害，回合结束时对所有敌人造成1点伤害。', f'At end of turn, deal 1 damage to ALL enemies for every {var} damage you dealt this turn.', f'このターン与えたダメージ{var}につき、ターン終了時に敵全体へ1ダメージを与える。'],
                'ReplayMomentThree': ['本回合内，重放你在[gold]时刻3[/gold]打出的卡牌。', 'This turn, replay cards you play at [gold]Moment 3[/gold].', 'このターン、[gold]時刻3[/gold]でプレイしたカードをリプレイする。'],
                'AllyDodgeDrawX': [f'将{var}张[gold]闪避[/gold]洗入其他玩家的[gold]抽牌堆[/gold]，其他玩家抽{var}张牌。', f'Shuffle {var} [gold]Dodge[/gold] into each other player’s [gold]draw pile[/gold].\nThey draw {var} cards.', f'ほかのプレイヤーの[gold]山札[/gold]に[gold]回避[/gold]を{var}枚加えてシャッフルし、カードを{var}枚引く。'],
                'TransformStrike': [f'选择[gold]抽牌堆[/gold]中的{var}张[gold]打击[/gold]，将其永久变化为[gold]卡利亚迅剑[/gold]。', f'Choose {var} [gold]Strike[/gold] in your [gold]draw pile[/gold] and permanently transform it into [gold]Carian Slicer[/gold].', f'[gold]山札[/gold]の[gold]ストライク[/gold]を{var}枚選び、恒久的に[gold]カーリアの速剣[/gold]に[gold]変化[/gold]させる。'],
                'ChooseDrawToTop': ['选择[gold]抽牌堆[/gold]中的1张牌放到[gold]抽牌堆[/gold]顶部。', 'Choose 1 card in your [gold]draw pile[/gold] and put it on top of your [gold]draw pile[/gold].', '[gold]山札[/gold]からカードを1枚選び、[gold]山札[/gold]の一番上に置く。'],
                'EndTurnMomentBlock': ['回合结束时，获得等同于当前[gold]时刻[/gold]的[gold]格挡[/gold]。', 'At the end of your turn, gain [gold]Block[/gold] equal to your current [gold]Moment[/gold].', 'ターン終了時、現在の[gold]時刻[/gold]に等しい[gold]ブロック[/gold]を得る。'],
                'ReturnHandDamageBoost': [f'将这张牌放回[gold]手牌[/gold]，在下次打出前伤害增加{var}。', f'Return this card to your [gold]hand[/gold]. Until it is next played, its damage increases by {var}.', f'このカードを[gold]手札[/gold]に戻す。次にプレイするまでダメージが{var}増加する。'],
                'Energy': ['获得{Energy:energyIcons()}。', 'Gain {Energy:energyIcons()}.', '{Energy:energyIcons()}を得る。'],
                'Weak': [(f'对所有敌人施加' if opt.get('all') else '施加') + f'{var}层[gold]虚弱[/gold]。', f'Apply {var} [gold]Weak[/gold]' + (' to ALL enemies' if opt.get('all') else '') + '.', ('敵全体に' if opt.get('all') else '敵1体に') + f'[gold]脱力[/gold]{var}を付与する。'],
                'WeakAll': [f'给予所有敌人{var}层[gold]虚弱[/gold]。', f'Apply {var} [gold]Weak[/gold] to ALL enemies.', f'敵全体に[gold]脱力[/gold]{var}を付与する。'],
                'Vulnerable': [(f'对所有敌人施加' if opt.get('all') else '施加') + f'{var}层[gold]易伤[/gold]。', f'Apply {var} [gold]Vulnerable[/gold]' + (' to ALL enemies' if opt.get('all') else '') + '.', ('敵全体に' if opt.get('all') else '敵1体に') + f'[gold]弱体[/gold]{var}を付与する。'],
                'Strength': [f'获得{var}点[gold]力量[/gold]。', f'Gain {var} [gold]Strength[/gold].', f'[gold]筋力[/gold]{var}を得る。'],
                'TemporaryStrength': [f'本回合内获得{var}点[gold]力量[/gold]。', f'Gain {var} [gold]Strength[/gold] this turn.', f'このターン、[gold]筋力[/gold]{var}を得る。'],
                'Dexterity': [f'获得{var}点[gold]敏捷[/gold]。', f'Gain {var} [gold]Dexterity[/gold].', f'[gold]敏捷性[/gold]{var}を得る。'],
                'DodgeToDraw': [f'将{var}张[gold]{dodge}[/gold]洗入[gold]抽牌堆[/gold]。', f'Shuffle {var} [gold]{dodge}[/gold] cards into your [gold]draw pile[/gold].', f'[gold]{dodge}[/gold]を{var}枚[gold]山札[/gold]に加えてシャッフルする。'],
                'DodgeToDrawTop': [f'将{var}张[gold]{dodge}[/gold]放到[gold]抽牌堆[/gold]顶部。', f'Put {var} [gold]{dodge}[/gold] cards on top of your [gold]draw pile[/gold].', f'[gold]{dodge}[/gold]を{var}枚[gold]山札[/gold]の一番上に置く。'],
                'DodgeToHand': [f'将{var}张[gold]{dodge}[/gold]加入[gold]手牌[/gold]。', f'Add {var} [gold]{dodge}[/gold] cards to your [gold]hand[/gold].', f'[gold]{dodge}[/gold]を{var}枚[gold]手札[/gold]に加える。'],
                'AllyDodge': [f'所有玩家将{var}张[gold]{dodge}[/gold]加入[gold]手牌[/gold]。', f'ALL players add {var} [gold]{dodge}[/gold] cards to their [gold]hands[/gold].', f'プレイヤー全員が[gold]{dodge}[/gold]を{var}枚[gold]手札[/gold]に加える。'],
                'AdvanceMoment': [f'[gold]时刻[/gold]额外增加{var}。', f'Advance [gold]Moment[/gold] by an additional {var}.', f'[gold]時刻[/gold]を追加で{var}進める。'],
                'SetMoment': [f'使[gold]时刻[/gold]变为{var}。', f'Set [gold]Moment[/gold] to {var}.', f'[gold]時刻[/gold]を{var}にする。'],
                'ReturnMoment': [f'使[gold]时刻[/gold]回到{var}。', f'Return [gold]Moment[/gold] to {var}.', f'[gold]時刻[/gold]を{var}に戻す。'],
                'ShuffleHand': [f'选择{var}张[gold]手牌[/gold]洗入[gold]抽牌堆[/gold]。', f'Choose {var} cards in your [gold]hand[/gold] and shuffle them into your [gold]draw pile[/gold].', f'[gold]手札[/gold]から{var}枚選び、[gold]山札[/gold]に加えてシャッフルする。'],
                'ShuffleDiscard': [f'选择{var}张[gold]弃牌堆[/gold]中的牌洗入[gold]抽牌堆[/gold]。', f'Choose {var} cards in your [gold]discard pile[/gold] and shuffle them into your [gold]draw pile[/gold].', f'[gold]捨て札[/gold]から{var}枚選び、[gold]山札[/gold]に加えてシャッフルする。'],
                'ShuffleDiscardAll': ['将[gold]弃牌堆[/gold]中的所有牌洗入[gold]抽牌堆[/gold]。', 'Shuffle all cards in your [gold]discard pile[/gold] into your [gold]draw pile[/gold].', '[gold]捨て札[/gold]のすべてのカードを[gold]山札[/gold]に加えてシャッフルする。'],
                'RewindTurn': ['使你的牌堆和能量回到回合开始时的状态。', 'Restore your piles and Energy to their state at the start of this turn.', 'カードの山とエナジーをこのターン開始時の状態に戻す。'],
                'RestageAoe': [f'本回合每造成过{var}点伤害，对所有敌人造成1点伤害。', f'Deal 1 damage to ALL enemies for every {var} damage dealt this turn.', f'このターンに与えたダメージ{var}につき、敵全体に1ダメージを与える。'],
                'Replay': [f'[gold]重放[/gold]{var}。', f'[gold]Replay[/gold] {var}.', f'[gold]リプレイ[/gold]{var}。'],
                'NextTurnEnergy': ['下回合开始时，获得{NextTurnEnergy:energyIcons()}。', 'At the start of next turn, gain {NextTurnEnergy:energyIcons()}.', '次のターン開始時、{NextTurnEnergy:energyIcons()}を得る。'],
                'NextTurnDraw': [f'下回合开始时，抽{var}张牌。', f'At the start of next turn, draw {var} cards.', f'次のターン開始時、カードを{var}枚引く。'],
                'NextTurnEnergyAndDraw': [f'下回合开始时，获得1能量并抽{var}张牌。', f'At the start of next turn, gain 1 Energy and draw {var} card.', f'次のターン開始時、エナジーを1得て、カードを{var}枚引く。'],
                'RadiantBladeToDraw': [f'将{var}张[gold]{["辉剑", "Glintblade", "輝剣"][language] + ("+" if upgraded and opt.get("upgradeTokens") else "")}[/gold]洗入[gold]抽牌堆[/gold]。', f'Shuffle {var} [gold]{"Glintblade+" if upgraded and opt.get("upgradeTokens") else "Glintblade"}[/gold] cards into your [gold]draw pile[/gold].', f'[gold]{"輝剣+" if upgraded and opt.get("upgradeTokens") else "輝剣"}[/gold]を{var}枚[gold]山札[/gold]に加えてシャッフルする。'],
                'InstinctRadiantBladesToDraw': [f'将{var}张带有[gold]本能[/gold]的[gold]{"辉剑+" if upgraded and opt.get("upgradeTokens") else "辉剑"}[/gold]洗入[gold]抽牌堆[/gold]。', f'Shuffle {var} [gold]{"Glintblade+" if upgraded and opt.get("upgradeTokens") else "Glintblade"}[/gold] cards with [gold]Instinct[/gold] into your [gold]draw pile[/gold].', f'[gold]本能[/gold]を付与した[gold]{"輝剣+" if upgraded and opt.get("upgradeTokens") else "輝剣"}[/gold]を{var}枚[gold]山札[/gold]に加えてシャッフルする。'],
                'MomentDamage': [f'造成等同于当前[gold]时刻[/gold]的伤害{("X+1" if upgraded and opt.get("upgradeX") else "X") if opt.get("xCost") else "1"}次。', f'Deal damage equal to your current [gold]Moment[/gold] {("X+1" if upgraded and opt.get("upgradeX") else "X") if opt.get("xCost") else "once"}.', f'現在の[gold]時刻[/gold]に等しいダメージを{("X+1" if upgraded and opt.get("upgradeX") else "X") if opt.get("xCost") else "1"}回与える。'],
                'MomentExtraHits': [f'额外造成{var}次伤害。', f'Hit {var} more time.', f'追加で{var}回ダメージを与える。'],
                'ReturnSelfToDrawTop': ['将这张牌放到[gold]抽牌堆[/gold]顶部。', 'Put this card on top of your [gold]draw pile[/gold].', 'このカードを[gold]山札[/gold]の一番上に置く。'],
                'RadiantBladeToHand': [f'将{var}张[gold]{["辉剑", "Glintblade", "輝剣"][language] + ("+" if upgraded and opt.get("upgradeTokens") else "")}[/gold]加入[gold]手牌[/gold]。', f'Add {var} [gold]{"Glintblade+" if upgraded and opt.get("upgradeTokens") else "Glintblade"}[/gold] cards to your [gold]hand[/gold].', f'[gold]{"輝剣+" if upgraded and opt.get("upgradeTokens") else "輝剣"}[/gold]を{var}枚[gold]手札[/gold]に加える。'],
                'RadiantBladeTurns': [f'接下来X{"+1" if upgraded and opt.get("upgradeX") else ""}个回合，在回合开始时将1张[gold]辉剑[/gold]加入[gold]手牌[/gold]。', f'For the next X{"+1" if upgraded and opt.get("upgradeX") else ""} turns, add 1 [gold]Glintblade[/gold] to your [gold]hand[/gold] at the start of your turn.', f'次のX{"+1" if upgraded and opt.get("upgradeX") else ""}ターンの間、ターン開始時に[gold]輝剣[/gold]1枚を[gold]手札[/gold]に加える。'],
                'ShuffleHandDamage': [f'选择任意张[gold]手牌[/gold]洗回[gold]抽牌堆[/gold]，每洗回1张，伤害增加{var}。', f'Shuffle any number of cards from your [gold]hand[/gold] into your [gold]draw pile[/gold]. Increase damage by {var} per card shuffled.', f'[gold]手札[/gold]を好きな枚数[gold]山札[/gold]に戻してシャッフルする。1枚につきダメージが{var}増加する。'],
                'TransformDrawToDodge': [f'选择[gold]抽牌堆[/gold]中的{var}张牌，将其[gold]变化[/gold]为[gold]{dodge}[/gold]。', f'[gold]Transform[/gold] {var} cards chosen from your [gold]draw pile[/gold] into [gold]{dodge}[/gold].', f'[gold]山札[/gold]から{var}枚選び、[gold]{dodge}[/gold]に[gold]変化[/gold]させる。'],
                'TransformDrawToRadiantBlade': [f'选择[gold]抽牌堆[/gold]中的{var}张牌，将其[gold]变化[/gold]为[gold]{"辉剑+" if upgraded and opt.get("upgradeTokens") else "辉剑"}[/gold]。', f'[gold]Transform[/gold] {var} cards chosen from your [gold]draw pile[/gold] into [gold]{"Glintblade+" if upgraded and opt.get("upgradeTokens") else "Glintblade"}[/gold].', f'[gold]山札[/gold]から{var}枚選び、[gold]{"輝剣+" if upgraded and opt.get("upgradeTokens") else "輝剣"}[/gold]に[gold]変化[/gold]させる。'],
                'Intangible': [f'获得{var}层[gold]无实体[/gold]。', f'Gain {var} [gold]Intangible[/gold].', f'[gold]無形[/gold]{var}を得る。'],
                'FutureMomentEnergy': ['下个回合到达[gold]时刻4[/gold]时，获得{FutureMomentEnergy:energyIcons()}。', 'When you reach [gold]Moment 4[/gold] next turn, gain {FutureMomentEnergy:energyIcons()}.', '次のターン[gold]時刻4[/gold]に到達した時、{FutureMomentEnergy:energyIcons()}を得る。'],
                'DodgeCurrentMoment': [f'将等同于当前[gold]时刻[/gold]数量的[gold]{dodge}[/gold]洗入[gold]抽牌堆[/gold]。', f'Shuffle [gold]{dodge}[/gold] cards equal to your current [gold]Moment[/gold] into your [gold]draw pile[/gold].', f'現在の[gold]時刻[/gold]に等しい枚数の[gold]{dodge}[/gold]を[gold]山札[/gold]に加えてシャッフルする。'],
                'DrawCurrentMoment': ['抽等同于当前[gold]时刻[/gold]数量的牌。', 'Draw cards equal to your current [gold]Moment[/gold].', '現在の[gold]時刻[/gold]に等しい枚数のカードを引く。'],
                'ReactionBlock': [f'每打出一张[gold]反应[/gold]牌，获得{var}点[gold]格挡[/gold]。', f'Whenever you play a [gold]Reaction[/gold] card, gain {var} [gold]Block[/gold].', f'[gold]リアクション[/gold]のカードをプレイするたび、[gold]ブロック[/gold]{var}を得る。'],
                'ShuffleAoeDamage': [f'这张牌每次被洗入[gold]抽牌堆[/gold]，对所有敌人造成{var}点伤害。', f'Whenever this card is shuffled into your [gold]draw pile[/gold], deal {var} damage to ALL enemies.', f'このカードが[gold]山札[/gold]に加えてシャッフルされるたび、敵全体に{var}ダメージを与える。'],
                'MomentFiveDraw': [f'每当[gold]时刻[/gold]到达5，抽{var}张牌。', f'Whenever [gold]Moment[/gold] reaches 5, draw {var} cards.', f'[gold]時刻[/gold]が5に到達するたび、カードを{var}枚引く。'],
                'DodgeMoment': [f'每打出一张[gold]闪避[/gold]，[gold]时刻[/gold]额外增加{var}。', f'Whenever you play [gold]Dodge[/gold], advance [gold]Moment[/gold] by an additional {var}.', f'[gold]回避[/gold]をプレイするたび、[gold]時刻[/gold]を追加で{var}進める。'],
                'ShuffleBlock': [f'每将一张[gold]手牌[/gold]或[gold]弃牌堆[/gold]中的牌洗入[gold]抽牌堆[/gold]，获得{var}点[gold]格挡[/gold]。', f'Whenever you shuffle a card from your [gold]hand[/gold] or [gold]discard pile[/gold] into your [gold]draw pile[/gold], gain {var} [gold]Block[/gold].', f'[gold]手札[/gold]か[gold]捨て札[/gold]からカードを[gold]山札[/gold]に加えてシャッフルするたび、[gold]ブロック[/gold]{var}を得る。'],
            }
            text = templates[kind][language]
            if kind == 'MomentDamage' and opt.get('xCost') and effect[1] == 2:
                hits = 'X+1' if upgraded and opt.get('upgradeX') else 'X'
                text = [f'造成等同于当前[gold]时刻[/gold]乘2的伤害{hits}次。',
                        f'Deal damage equal to twice your current [gold]Moment[/gold] {hits} times.',
                        f'現在の[gold]時刻[/gold]の2倍のダメージを{hits}回与える。'][language]
            if kind == 'MomentDamage' and not opt.get('xCost'):
                text = ['造成等同于当前[gold]时刻[/gold]的伤害。',
                        'Deal damage equal to your current [gold]Moment[/gold].',
                        '現在の[gold]時刻[/gold]に等しいダメージを与える。'][language]
            if kind in ('MomentDamage', 'RewindDamage', 'RestageAoe'):
                text += combat_damage_preview(language)
            if row[0] in ('SleightOfHand', 'DeathBlade'):
                weak = next((e for e in row[7] if e[0] == 'Weak'), None)
                vulnerable = next((e for e in row[7] if e[0] == 'Vulnerable'), None)
                if weak is None or vulnerable is None or weak[1:3] != vulnerable[1:3]:
                    raise ValueError(f'{row[0]} requires matching Weak and Vulnerable amounts')
                if kind == 'Vulnerable':
                    continue
                if kind == 'Weak':
                    all_enemies = row[0] == 'SleightOfHand'
                    text = [f'给予{"所有敌人" if all_enemies else ""}{var}层[gold]虚弱[/gold]和[gold]易伤[/gold]。',
                            f'Apply {var} [gold]Weak[/gold] and [gold]Vulnerable[/gold]' + (' to ALL enemies.' if all_enemies else '.'),
                            ('敵全体に' if all_enemies else '敵1体に') + f'[gold]脱力[/gold]と[gold]弱体[/gold]を{var}付与する。'][language]
                if row[0] == 'SleightOfHand' and kind == 'ShuffleHand':
                    text = [f'将{var}张[gold]手牌[/gold]洗入[gold]抽牌堆[/gold]。',
                            f'Shuffle {var} cards from your [gold]hand[/gold] into your [gold]draw pile[/gold].',
                            f'[gold]手札[/gold]を{var}枚[gold]山札[/gold]に加えてシャッフルする。'][language]
        if len(effect) > 3:
            prefix = {
                'first': ['若此牌是你本回合打出的第一张牌，', 'If this is your first card this turn, ', 'このターン最初にプレイしたカードなら、'],
                'afterSkill': ['若你本回合上一张打出的是技能牌，', 'If your previous card this turn was a Skill, ', 'このターン直前にプレイしたカードがスキルなら、'],
                'afterAttack': ['若你本回合上一张打出的是攻击牌，', 'If your previous card this turn was an Attack, ', 'このターン直前にプレイしたカードがアタックなら、'],
                'moment': [f'[gold]时刻{opt.get("upgradedMoment") if upgraded and opt.get("upgradedMoment") is not None else opt.get("moment")}[/gold]：', f'[gold]Moment {opt.get("upgradedMoment") if upgraded and opt.get("upgradedMoment") is not None else opt.get("moment")}[/gold]: ', f'[gold]時刻{opt.get("upgradedMoment") if upgraded and opt.get("upgradedMoment") is not None else opt.get("moment")}[/gold]：'],
                'moment2': ['[gold]时刻2[/gold]：', '[gold]Moment 2[/gold]: ', '[gold]時刻2[/gold]：'],
                'moment4': ['[gold]时刻4[/gold]：', '[gold]Moment 4[/gold]: ', '[gold]時刻4[/gold]：'],
                'concealed': ['[gold]隐匿[/gold]时：', 'While [gold]Concealed[/gold]: ', '[gold]隠密[/gold]中：'],
            }[effect[3]][language]
            text = prefix + (text[0].lower() + text[1:] if language == 1 else text)
        out.append(text)
    if opt.get('shuffleSelf'):
        out.append(['将这张牌洗入你的[gold]抽牌堆[/gold]。',
                    'Shuffle this card into your [gold]draw pile[/gold].',
                    'このカードを[gold]山札[/gold]に加えてシャッフルする。'][language])
    if opt.get('momentCostReduction'):
        moment = opt.get('moment')
        reduction = opt['momentCostReduction']
        compact = opt.get('compactMomentCostText')
        out.append(([f'[gold]时刻{moment}[/gold]：耗能-{reduction}。',
                     f'[gold]Moment {moment}[/gold]: Cost -{reduction}.',
                     f'[gold]時刻{moment}[/gold]：コスト-{reduction}。'] if compact else
                    [f'[gold]时刻{moment}[/gold]：此牌耗能-{reduction}。',
                     f'[gold]Moment {moment}[/gold]: this card costs {reduction} less Energy.',
                     f'[gold]時刻{moment}[/gold]：このカードのコストを{reduction}減らす。'])[language])
    if opt.get('restageDivisor'):
        divisor = opt['restageDivisor']
        moment = opt.get('moment', 5)
        out.append([
            f'[gold]时刻{moment}[/gold]：本回合每造成过{divisor}点伤害，此牌造成的伤害增加1点。',
            f'[gold]Moment {moment}[/gold]: For every {divisor} damage you have dealt this turn, this card deals 1 more damage.',
            f'[gold]時刻{moment}[/gold]：このターンに与えたダメージ{divisor}につき、このカードのダメージが1増加する。',
        ][language])
    if opt.get('concealedTripleDamage'):
        out.append(['[gold]隐匿[/gold]时打出，造成3倍伤害。', 'If played while [gold]Concealed[/gold], deal triple damage.', '[gold]隠密[/gold]中にプレイすると、ダメージが3倍になる。'][language])
    if opt.get('concealedCostReduction'):
        reduction = opt['concealedCostReduction']
        out.append([f'[gold]隐匿[/gold]时耗能-{reduction}。', f'Costs {reduction} less Energy while [gold]Concealed[/gold].', f'[gold]隠密[/gold]中はコスト-{reduction}。'][language])
    if opt.get('momentCostReductionDynamic'):
        out.append(['这张牌的耗能减少等同于当前[gold]时刻[/gold]的数量。', 'Costs less Energy equal to your current [gold]Moment[/gold].', '現在の[gold]時刻[/gold]に等しいだけコストが減少する。'][language])
    return '\n'.join(out)

def chinese_card_table():
    rarity_names = {'Basic': '初始', 'Common': '普通', 'Uncommon': '罕见',
                    'Rare': '稀有', 'Ancient': '先古', 'Token': '衍生'}
    type_names = {'Attack': '攻击', 'Skill': '技能', 'Power': '能力'}
    lines = [
        '# 女爵时刻版完整卡表',
        '',
        '本表由 `design/duchess/cards.json` 自动生成；数值格式为“基础 / 升级”。',
        '',
        '| 卡牌 | 分类 | 耗能 | 基础效果 | 升级后效果 |',
        '|---|---|---:|---|---|',
    ]
    for row in ROWS:
        opt = row[8] if len(row) > 8 else {}
        rendered = []
        for upgraded in (False, True):
            text = effects_text(row, 0, upgraded)
            for effect in row[7]:
                key = 'Block' if effect[0] in ('AllyBlock', 'BlockPerExhaust') else 'ExtraDamage' if effect[0] in ('ConcealedBonusDamage', 'MomentBonusDamage', 'RewindDamage') else effect[0]
                if effect[0] == 'Damage' and uses_calculated_damage(row):
                    key = 'CalculatedDamage'
                value = effect[2] if upgraded else effect[1]
                value_text = str(int(value)) if int(value) == value else str(value)
                text = text.replace('{' + key + ':diff()}', value_text)
            text = text.replace('{CalculatedDamage:diff()}', '动态伤害')
            if any(effect[0] == 'RewindDamage' for effect in row[7]):
                text = text.replace('{CalculationBase:diff()}', '6')
            text = re.sub(r'\{InCombat:\n(.*?)\|\}',
                          lambda match: '\n仅战斗中显示：' + match.group(1), text, flags=re.DOTALL)
            if opt.get('innate') or (upgraded and opt.get('upgradeInnate')):
                text = '固有。\n' + text
            rendered.append(text.replace('[gold]', '').replace('[/gold]', '')
                            .replace('\n', '<br>').replace('|', '\\|'))
        category = rarity_names[row[6]] + type_names[row[5]]
        cost = f'{row[4]} → {opt["upgradeCost"]}' if opt.get('upgradeCost', -1) >= 0 else row[4]
        lines.append(f'| {row[1]} | {category} | {cost} | {rendered[0]} | {rendered[1]} |')
    return '\n'.join(lines) + '\n'

def outputs():
    code = ['// Generated by tools/generate_duchess_cards.py. Edit design/duchess/cards.json.',
            'using System.Collections.Generic;', 'using MegaCrit.Sts2.Core.Entities.Cards;',
            'namespace NightMustStay.Core.Models.Cards;',
            'public static class DuchessCardCatalog { public static readonly Dictionary<string, DuchessCardSpec> All = new() {']
    for row in ROWS:
        name, _, _, _, cost, kind, rarity, effects, *options = row
        opt = options[0] if options else {}
        effect_code = ', '.join(f'new("{e[0]}", {e[1]}m, {e[2]}m, "{e[3] if len(e)>3 else ""}")' for e in effects)
        flags = ', '.join(f'{key}: {str(opt.get(value, False)).lower()}' for key, value in [('All','all'),('Exhaust','exhaust'),('Retain','retain'),('UpgradeTokens','upgradeTokens'),('Reaction','reaction'),('ShuffleSelf','shuffleSelf'),('UpgradeRetain','upgradeRetain'),('UpgradeInnate','upgradeInnate'),('UpgradeRemoveExhaust','upgradeRemoveExhaust'),('TargetSelf','targetSelf'),('XCost','xCost'),('UpgradeX','upgradeX'),('MultiplayerOnly','multiplayerOnly'),('ConcealedTripleDamage','concealedTripleDamage'),('MomentCostReductionDynamic','momentCostReductionDynamic')])
        if opt.get('innate'):
            flags += ', Innate: true'
        code.append(f'["Duchess{name}"] = new({cost}, CardType.{kind}, CardRarity.{rarity}, new DuchessEffect[] {{ {effect_code} }}, Hits: {opt.get("hits",1)}, UpgradeHits: {opt.get("upgradeHits",-1)}, ConcealedCostReduction: {opt.get("concealedCostReduction",0)}, {flags}, Moment: {opt.get("moment",-1)}, UpgradedMoment: {opt.get("upgradedMoment",-1)}, UpgradeCost: {opt.get("upgradeCost",-1)}, MomentCostReduction: {opt.get("momentCostReduction",0)}, RestageDivisor: {opt.get("restageDivisor",0)}, SecondaryMoment: {opt.get("secondaryMoment",-1)}),')
    code.append('}; }')
    for row in ROWS:
        name = 'Duchess' + row[0]
        code.append(f'public sealed class {name} : DuchessCard {{ public {name}() : base(nameof({name})) {{ }} }}')
    yield ROOT / 'src/Core/Models/Cards/DuchessCards.Generated.cs', '\n'.join(code) + '\n'
    pool = '''using Godot;
using MegaCrit.Sts2.Core.Models;
using NightMustStay.Core.Models.Cards;
namespace NightMustStay.Core.Models.CardPools;
public sealed class DuchessCardPool : CardPoolModel
{
    public override string Title => "duchess";
    public override string EnergyColorName => "duchess";
    public override string CardFrameMaterialPath => "card_frame_duchess";
    public override Color DeckEntryCardColor => NightMustStay.Core.CharacterThemeColors.Duchess;
    public override Color EnergyOutlineColor => new("17243D");
    public override bool IsColorless => false;
    protected override CardModel[] GenerateAllCards() => new CardModel[] {
'''
    pool += '\n'.join('        ModelDb.Card<Duchess' + row[0] + '>(),' for row in ROWS if row[6] != 'Token')
    yield ROOT / 'src/Core/Models/CardPools/DuchessCardPool.cs', pool + '\n    };\n}\n'
    yield ROOT / 'design/duchess/女爵时刻版完整卡表.md', chinese_card_table()
    support_path = ROOT / 'design/duchess/localization.json'
    support = json.loads(support_path.read_text(encoding='utf-8')) if support_path.exists() else {}
    for lang, locale in enumerate(['zhs', 'eng', 'jpn']):
        path = ROOT / f'NightMustStay/localization/{locale}/cards.json'
        data = json.loads(path.read_text(encoding='utf-8-sig'))
        live_keys = {model_id(row[0]) for row in ROWS}
        for key in list(data):
            if key.startswith('DUCHESS_') and key.rsplit('.', 1)[0] not in live_keys:
                del data[key]
        for row in ROWS:
            key = model_id(row[0])
            data[key + '.title'] = row[lang+1]
            data[key + '.description'] = runtime_description(row, lang)
            data[key + '.upgradeDescription'] = effects_text(row, lang, True)
        data.update({key: values[lang] for key, values in support.get('cards', {}).items()})
        for card_id, names in NAME_LOCALIZATION.items():
            if card_id + '.title' in data:
                data[card_id + '.title'] = names[locale]
        yield path, json.dumps(data, ensure_ascii=False, indent=2) + '\n'
    # Korean rules are authored separately; never restore English fallback titles.
    path = ROOT / 'NightMustStay/localization/kor/cards.json'
    data = json.loads(path.read_text(encoding='utf-8-sig'))
    for card_id, names in NAME_LOCALIZATION.items():
        data[card_id + '.title'] = names['kor']
    yield path, json.dumps(data, ensure_ascii=False, indent=2) + '\n'
    if support:
        for table, entries in support.items():
            if table == 'cards' or not entries:
                continue
            for language, locale in enumerate(['zhs', 'eng', 'jpn']):
                path = ROOT / f'NightMustStay/localization/{locale}/{table}.json'
                data = json.loads(path.read_text(encoding='utf-8-sig'))
                if table == 'powers':
                    for key in list(data):
                        if key.startswith('DUCHESS_') and key not in entries:
                            del data[key]
                data.update({key: values[language] for key, values in entries.items()})
                yield path, json.dumps(data, ensure_ascii=False, indent=2) + '\n'

def main():
    check = argparse.ArgumentParser()
    check.add_argument('--check', action='store_true')
    args = check.parse_args()
    validate_upgrade_contracts()
    mismatches = []
    for path, content in outputs():
        matches = path.exists() and path.read_text(encoding='utf-8-sig') == content
        if not matches and path.suffix == '.json' and path.exists():
            # Preserve the key order and formatting of unchanged shared localization.
            matches = json.loads(path.read_text(encoding='utf-8-sig')) == json.loads(content)
        if matches:
            continue
        if args.check:
            mismatches.append(str(path.relative_to(ROOT)))
        else:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(content, encoding='utf-8', newline='\n')
    if mismatches:
        raise SystemExit('Out-of-date Duchess exports: ' + ', '.join(mismatches))
    print(f'Duchess table: {len(ROWS)} cards; generated code and three authored locales agree.')

if __name__ == '__main__':
    main()
