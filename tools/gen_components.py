"""生成组件目录：所有带数值字段的「技能效果 / 被动技能」类型，附中文名。
输出 data/components.json
用法: python tools/gen_components.py
"""
import sys, os, json, re
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dump_schema import Asm

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASM = r"D:/steam/steamapps/common/Monster Sanctuary/Monster Sanctuary_Data/Managed/Assembly-CSharp.dll"

# 这些字段是运行时中间量，改了没用甚至有害
SKIP_FIELDS = {
    'TotalDamage', 'CalculatedDamage', 'CalculatedTotalDamage', 'DamageDealt',
    'DamagePreview', 'CurrentHit', 'BaseAttackMultiplier', 'CurrentHeal',
    'startedAnimElement', 'timer', 'checkedDeath', 'executingQueue',
    'actionQueue', 'Target', 'Caster', 'Timer', 'ActionQueueCounter',
    'action', 'monster',
}

# 游戏里没有对应中文串的组件，手工补译名
MANUAL_ZH = {
    'BaseAction': '技能通用',
    'ActionAnimElement': '元素动画', 'ActionAnimation': '播放动画',
    'ActionColorTween': '颜色渐变', 'ActionConditionalDamage': '条件伤害',
    'ActionDebuffOnHit': '命中附加减益', 'ActionFlash': '闪光',
    'ActionFrost': '霜冻', 'ActionKnockUp': '击飞',
    'ActionMovingAnimation': '移动动画', 'ActionMovingParticle': '移动粒子',
    'ActionParticle': '粒子效果', 'ActionRemoveBuff': '移除增益',
    'ActionRemoveDebuff': '移除减益', 'ActionRemoveStacks': '移除层数',
    'ActionSFX': '音效', 'ActionShake': '震屏', 'ActionSlowDown': '慢动作',
    'ActionSpecialBuff': '特殊增益',
    'PassiveAuraIncreaseStats': '光环·属性提升', 'PassiveBalistics': '弹道',
    'PassiveBuffMultiplier': '增益倍率', 'PassiveBurningFaith': '燃烧信仰',
    'PassiveChargingBuffs': '蓄能增益', 'PassiveChargingDebuffs': '蓄能减益',
    'PassiveChord': '共鸣', 'PassiveComboMaster': '连击大师',
    'PassiveCounterHit': '反击', 'PassiveCriticalBuff': '暴击增益',
    'PassiveDamageOnDebuff': '减益伤害', 'PassiveDebuffChance': '减益几率',
    'PassiveDebuffOnGettingHit': '受击附减益', 'PassiveDebuffTriggersDebuff': '减益连锁',
    'PassiveElementAffinity': '元素亲和', 'PassiveElementCritChance': '元素暴击率',
    'PassiveElementModifier': '元素修正', 'PassiveElementModifierAura': '元素光环',
    'PassiveEquipmentFocus': '装备专精', 'PassiveEquipmentSlot': '装备栏',
    'PassiveExtraBuff': '额外增益', 'PassiveForcefulBuff': '强力增益',
    'PassiveGainBuff': '获得增益', 'PassiveGoldAura': '黄金光环',
    'PassiveHardShield': '硬护盾', 'PassiveImproveBuff': '强化增益',
    'PassiveImproveStat': '属性提升', 'PassiveImproveStatDependant': '条件属性提升',
    'PassiveIncreaseBuffStacks': '增益层数增加', 'PassiveIncreaseDebuffStacks': '减益层数增加',
    'PassiveMeditate': '冥想', 'PassivePathTo': '修行之路',
    'PassiveReflectBleed': '反弹流血', 'PassiveScreech': '尖啸',
    'PassiveSevereNature': '严酷天性', 'PassiveShieldProcs': '护盾触发',
    'PassiveSlimeSupport': '黏液支援', 'PassiveSpecialBuffChance': '特殊增益几率',
    'PassiveSpecialBuffDamageModifier': '特殊增益伤害修正',
    'PassiveSpreadDebuff': '传播减益', 'PassiveStartCombatCharges': '开场蓄能',
    'PassiveStartCombatShield': '开场护盾', 'PassiveToxicHealth': '剧毒生命',
    'PassiveUncanny': '诡异', 'PassiveVenomousBite': '毒牙',
    'SorceryBoost': '巫术强化',
}


def spaced(x):
    return re.sub(r'(?<=[a-z0-9])(?=[A-Z])', ' ', x)


def norm(s):
    return re.sub(r'[^a-z0-9]', '', s.lower())


def main():
    a = Asm(ASM)
    idx = {(t['ns'] + '.' if t['ns'] else '') + t['name']: i for i, t in enumerate(a.types, 1)}

    def base_of(i):
        c = a.types[i - 1]['extends']
        return a._tdor_name(c) if c else None

    def chain(i, depth=8):
        out = []
        b = base_of(i)
        while b and depth > 0:
            out.append(b)
            if b in idx:
                b = base_of(idx[b])
            else:
                break
            depth -= 1
        return out

    l10n = {}
    lp = os.path.join(ROOT, 'data', 'l10n.json')
    if os.path.exists(lp):
        l10n = json.load(open(lp, encoding='utf-8'))
    nidx = {}
    for k, v in l10n.items():
        nidx.setdefault(norm(k), v)

    def zh_of(tname):
        # 游戏本地化里没有、但工具里必须给中文的，先查手工表
        if tname in MANUAL_ZH:
            return MANUAL_ZH[tname]
        base = tname
        for pre in ('Passive', 'Action', 'Skill'):
            if base.startswith(pre) and len(base) > len(pre) + 2:
                base = base[len(pre):]
                break
        for cand in (spaced(base), spaced(tname), base, tname):
            v = nidx.get(norm(cand))
            if v:
                return v
        return None

    groups = {'passive': '被动技能', 'action': '主动技能效果', 'base': '技能通用'}
    out = []
    for name, i in idx.items():
        ch = chain(i)
        group = None
        if 'PassiveSkill' in ch:
            group = 'passive'
        elif 'ActionModifier' in ch or 'ActionDamage' in ch or 'ActionHeal' in ch:
            group = 'action'
        elif name == 'BaseAction':
            group = 'base'
        if not group:
            continue

        fields = []
        for f in a.fields_of(i):
            t = a.field_type(f['sig'])
            if t not in ('int', 'float', 'double'):
                continue
            if f['name'] in SKIP_FIELDS or f['name'].startswith('<'):
                continue
            fields.append({'name': f['name'], 'type': t})
        if not fields:
            continue

        out.append({
            'type': name.split('.')[-1],
            'en': spaced(name.split('.')[-1]),
            'zh': zh_of(name.split('.')[-1]),
            'group': group,
            'fields': fields,
        })

    # 排序：技能通用 -> 技能效果 -> 被动技能；同组内有中文名的排前面（玩家看得懂）
    rank = {'base': 0, 'action': 1, 'passive': 2}
    out.sort(key=lambda x: (rank.get(x['group'], 9), 0 if x['zh'] else 1, x['zh'] or x['en']))
    p = os.path.join(ROOT, 'data', 'components.json')
    json.dump(out, open(p, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)

    from collections import Counter
    c = Counter(x['group'] for x in out)
    print('组件条目:', len(out), dict(c))
    print('其中有中文名:', sum(1 for x in out if x['zh']))
    for g in ('base', 'action', 'passive'):
        sample = [x for x in out if x['group'] == g][:4]
        print(f'--- {groups[g]} 示例 ---')
        for x in sample:
            print(f"   {x['zh'] or x['en']:16s} {x['type']:26s} {[f['name'] for f in x['fields']][:4]}")


if __name__ == '__main__':
    main()
