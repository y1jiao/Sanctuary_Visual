"""把游戏里导出的技能树（dump/skilltrees.json）+ 图标（dump/icons/*.png）
   合成工具内置的数据文件：
     _tools/skilltree.tsv   技能 / 组件字段 / 怪物技能树
     _tools/icons_atlas.png 所有技能图标拼成的一张图集
   用法: python tools/gen_skilltree.py
"""
import os, sys, json, re, zlib, struct

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
# 优先用项目里存档的导出结果，其次用游戏目录下的最新导出
DUMP_LOCAL = os.path.join(ROOT, "_dumpdata")
DUMP_GAME = r"D:/steam/steamapps/common/Monster Sanctuary/MSModKit/dump"
DUMP = DUMP_LOCAL if os.path.exists(os.path.join(DUMP_LOCAL, "skilltrees.json")) else DUMP_GAME
CELL = 16          # 图标原始尺寸
COLS = 32          # 图集列数


# ---------------------------------------------------------------- PNG
def png_read(path):
    d = open(path, 'rb').read()
    if d[:8] != b'\x89PNG\r\n\x1a\n':
        return None
    i = 8
    idat = b''
    w = h = bd = ct = 0
    while i < len(d):
        ln = struct.unpack('>I', d[i:i + 4])[0]
        typ = d[i + 4:i + 8]
        data = d[i + 8:i + 8 + ln]
        if typ == b'IHDR':
            w, h, bd, ct = struct.unpack('>IIBB', data[:10])
        elif typ == b'IDAT':
            idat += data
        elif typ == b'IEND':
            break
        i += 12 + ln
    if bd != 8 or ct != 6:
        return None
    raw = zlib.decompress(idat)
    bpp = 4
    out = []
    prev = bytearray(w * bpp)
    p = 0
    for _ in range(h):
        ft = raw[p]; p += 1
        line = bytearray(raw[p:p + w * bpp]); p += w * bpp
        if ft == 1:
            for x in range(bpp, len(line)):
                line[x] = (line[x] + line[x - bpp]) & 255
        elif ft == 2:
            for x in range(len(line)):
                line[x] = (line[x] + prev[x]) & 255
        elif ft == 3:
            for x in range(len(line)):
                a = line[x - bpp] if x >= bpp else 0
                line[x] = (line[x] + ((a + prev[x]) >> 1)) & 255
        elif ft == 4:
            for x in range(len(line)):
                a = line[x - bpp] if x >= bpp else 0
                b = prev[x]
                c = prev[x - bpp] if x >= bpp else 0
                pp = a + b - c
                pa, pb, pc = abs(pp - a), abs(pp - b), abs(pp - c)
                pr = a if (pa <= pb and pa <= pc) else (b if pb <= pc else c)
                line[x] = (line[x] + pr) & 255
        out.append(bytes(line))
        prev = line
    return w, h, out


def png_write(path, w, h, rows):
    raw = b''.join(b'\x00' + r for r in rows)

    def chunk(t, data):
        c = t + data
        return struct.pack('>I', len(data)) + c + struct.pack('>I', zlib.crc32(c) & 0xffffffff)

    png = b'\x89PNG\r\n\x1a\n'
    png += chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 6, 0, 0, 0))
    png += chunk(b'IDAT', zlib.compress(raw, 9))
    png += chunk(b'IEND', b'')
    open(path, 'wb').write(png)


# ---------------------------------------------------------------- 工具
def norm(s):
    return re.sub(r'[^a-z0-9]', '', (s or '').lower())


def spaced(x):
    x = re.sub(r'(?<=[a-z0-9])(?=[A-Z])', ' ', x or '')
    x = re.sub(r'(?<=[A-Za-z])(?=\d)', ' ', x)
    return re.sub(r'\s+', ' ', x).strip()


def clean(s):
    """把 {Poison} 这类占位符的花括号去掉，方便阅读"""
    return re.sub(r'\{([^{}]*)\}', r'\1', s or '').strip()


def tsv(s):
    return (s or '').replace('\t', ' ').replace('\n', ' ').replace('\r', ' ')


def split_camel(x):
    x = re.sub(r'(?<=[a-z0-9])(?=[A-Z])', ' ', x or '')
    x = re.sub(r'(?<=[A-Z])(?=[A-Z][a-z])', ' ', x)
    return x.strip()


def fit_square(rows, w, h, S):
    """把任意尺寸的图按比例缩放到 S×S 的透明底方格里（面积平均，避免锯齿）"""
    sc = min(float(S) / w, float(S) / h)
    dw = max(1, int(round(w * sc)))
    dh = max(1, int(round(h * sc)))
    ox, oy = (S - dw) // 2, (S - dh) // 2
    out = [bytearray(S * 4) for _ in range(S)]
    for y in range(dh):
        y0 = int(y / sc)
        y1 = min(h, max(y0 + 1, int((y + 1) / sc)))
        dst = out[oy + y]
        for x in range(dw):
            x0 = int(x / sc)
            x1 = min(w, max(x0 + 1, int((x + 1) / sc)))
            ra = ga = ba = sa = n = 0
            for yy in range(y0, y1):
                row = rows[yy]
                for xx in range(x0, x1):
                    i = xx * 4
                    a = row[i + 3]
                    sa += a
                    ra += row[i] * a
                    ga += row[i + 1] * a
                    ba += row[i + 2] * a
                    n += 1
            if not n:
                continue
            di = (ox + x) * 4
            if sa:
                dst[di] = ra // sa
                dst[di + 1] = ga // sa
                dst[di + 2] = ba // sa
            dst[di + 3] = sa // n
    return out


def main():
    src = os.path.join(DUMP, 'skilltrees.json')
    if not os.path.exists(src):
        print('缺少', src, '—— 先跑 --dump')
        return 1
    d = json.load(open(src, encoding='utf-8'))
    skills = d['skills']
    monsters = d['monsters']

    l10n = {}
    lp = os.path.join(ROOT, 'data', 'l10n.json')
    if os.path.exists(lp):
        l10n = json.load(open(lp, encoding='utf-8'))
    nidx = {}
    for k, v in l10n.items():
        nidx.setdefault(norm(k), v)

    # 组件类型 -> 中文名，用于给「游戏里本来就没写说明」的主动技能拼一句构成
    compzh = {}
    cp = os.path.join(ROOT, '_tools', 'components.tsv')
    if os.path.exists(cp):
        for line in open(cp, encoding='utf-8'):
            p = line.rstrip('\n').split('\t')
            if len(p) >= 3 and p[1] and p[2]:
                compzh[p[1]] = p[2]

    def zh_of(en):
        if not en:
            return ''
        v = l10n.get(en)
        if v:
            return v
        return nidx.get(norm(en), '')

    def resolve(en):
        """技能名在游戏里不统一：有的写 'Poison Bomb'，有的写 'PoisonBomb3'。
           这里统一成「可读英文 + 中文」，数字后缀表示等级。"""
        if not en:
            return '', ''
        z = zh_of(en)
        if z:
            return spaced(en) or en, z
        m = re.match(r'^(.*?)(\d+)$', en)
        base, num = (m.group(1), m.group(2)) if m else (en, '')
        for cand in (base, spaced(base)):
            z = zh_of(cand)
            if z:
                return (spaced(base) + (' ' + num if num else '')), (z + (' ' + num if num else ''))
        return spaced(en) or en, ''

    # 怪物中文名
    mzh = {}
    mp = os.path.join(ROOT, '_tools', 'monsters.tsv')
    if os.path.exists(mp):
        for line in open(mp, encoding='utf-8'):
            p = line.rstrip('\n').split('\t')
            if len(p) >= 3 and p[2]:
                mzh.setdefault(norm(p[1]), p[2])
                mzh.setdefault(norm(p[0]), p[2])

    # ---------- 图标图集 ----------
    icon_dir = os.path.join(DUMP, 'icons')
    files = sorted(os.listdir(icon_dir)) if os.path.isdir(icon_dir) else []
    cells = {}
    for f in files:
        if not f.lower().endswith('.png'):
            continue
        try:
            got = png_read(os.path.join(icon_dir, f))
        except Exception:
            continue
        if not got:
            continue
        w, h, rows = got
        if w != CELL or h != CELL:
            continue
        cells[f[:-4]] = rows

    keys = sorted(cells)
    rows_n = (len(keys) + COLS - 1) // COLS
    AW, AH = COLS * CELL, max(1, rows_n) * CELL
    atlas = [bytearray(AW * 4) for _ in range(AH)]
    icon_idx = {}
    for i, k in enumerate(keys):
        cx, cy = i % COLS, i // COLS
        icon_idx[k] = i
        for y in range(CELL):
            atlas[cy * CELL + y][cx * CELL * 4:(cx * CELL + CELL) * 4] = cells[k][y]
    png_write(os.path.join(ROOT, '_tools', 'icons_atlas.png'), AW, AH,
              [bytes(r) for r in atlas])
    print(f'图标图集 {AW}x{AH}，{len(keys)} 个图标，'
          f'{os.path.getsize(os.path.join(ROOT, "_tools", "icons_atlas.png"))} bytes')

    # ---------- 怪物立绘图集 ----------
    # 立绘大小不一（100~180px），统一缩放到 PC 见方再拼，透明底
    PC = 32
    PCOLS = 16
    pics = {}
    for f in files:
        if not (f.startswith('monster_') and f.lower().endswith('.png')):
            continue
        try:
            got = png_read(os.path.join(icon_dir, f))
        except Exception:
            continue
        if not got:
            continue
        w, h, rows = got
        pics[f[:-4]] = fit_square(rows, w, h, PC)

    pkeys = sorted(pics)
    prows = (len(pkeys) + PCOLS - 1) // PCOLS
    PAW, PAH = PCOLS * PC, max(1, prows) * PC
    patlas = [bytearray(PAW * 4) for _ in range(PAH)]
    pic_idx = {}
    for i, k in enumerate(pkeys):
        cx, cy = i % PCOLS, i // PCOLS
        pic_idx[k] = i
        for y in range(PC):
            patlas[cy * PC + y][cx * PC * 4:(cx * PC + PC) * 4] = pics[k][y]
    png_write(os.path.join(ROOT, '_tools', 'portrait_atlas.png'), PAW, PAH,
              [bytes(r) for r in patlas])
    print(f'立绘图集 {PAW}x{PAH}，{len(pkeys)} 张，'
          f'{os.path.getsize(os.path.join(ROOT, "_tools", "portrait_atlas.png"))} bytes')

    # ---------- 文本数据 ----------
    out = []
    out.append(f'#ATLAS\t{COLS}\t{CELL}\t{len(keys)}')
    out.append(f'#PORTRAIT\t{PCOLS}\t{PC}\t{len(pkeys)}')

    def snake(x):
        x = re.sub(r'(?<=[a-z0-9])(?=[A-Z])', '_', x or '')
        return re.sub(r'[^A-Za-z0-9]+', '_', x).strip('_').lower()

    info = {}
    for k in sorted(skills):
        s = skills[k]
        en_raw = s.get('n') or k
        en, zh = resolve(en_raw)
        if not zh:
            en2, zh2 = resolve(k)
            en = en or en2
            zh = zh2
        icon = icon_idx.get(s.get('i') or '', -1)
        if icon < 0:
            for cand in ('icon_' + snake(en), 'icon_' + snake(k)):
                if cand in icon_idx:
                    icon = icon_idx[cand]
                    break
        info[k] = {'en': en, 'zh': zh, 'icon': icon, 's': s}

    # 升级版（Fire Punches 2/3…）常常没有独立图标和中文名，借用基础版
    for k, v in info.items():
        if v['icon'] >= 0 and v['zh']:
            continue
        m = re.match(r'^(.*?)(\d+)$', k)
        if not m:
            continue
        b, num = m.group(1), m.group(2)
        for cand in (b + '1', b, b.rstrip('s'), b.rstrip('s') + '1'):
            src = info.get(cand)
            if not src:
                continue
            if v['icon'] < 0 and src['icon'] >= 0:
                v['icon'] = src['icon']
            if not v['zh'] and src['zh']:
                v['zh'] = src['zh'] + ' ' + num
            if v['icon'] >= 0 and v['zh']:
                break

    nzh = 0
    # 描述的中文：l10n 里能精确命中的先用，剩下的查 fix_desc_l10n.py 产出的对照表
    descmap = {}
    dp = os.path.join(ROOT, 'data', 'desc_zh.json')
    if os.path.exists(dp):
        descmap = json.load(open(dp, encoding='utf-8'))

    def desc_key(s):
        return re.sub(r'[{}\s]', '', s or '').lower()

    for k in sorted(info):
        v = info[k]
        s = v['s']
        if v['zh']:
            nzh += 1
        desc = clean(s.get('d') or '')
        if desc:
            desc_zh = clean(zh_of(s.get('d') or ''))
            if not desc_zh:
                desc_zh = descmap.get(desc_key(s.get('d') or ''), '')
            if desc_zh:
                desc = desc_zh
        if not desc:
            # 主动技能在游戏里没有存说明，是运行时拼出来的。
            # 这里按它挂的组件给一句「构成」，比空白有用。
            parts = []
            for comp in s.get('c') or []:
                z = compzh.get(comp.get('t') or '')
                if z and z not in parts:
                    parts.append(z)
            parts = [x for x in parts if x not in ('音效', '元素特效', '特效')]
            if parts:
                desc = '构成：' + ' · '.join(parts)
        # 第 9 列 dmg：是不是伤害技能（挂了 ActionDamage 组件）
        comps = [c.get('t') or '' for c in (s.get('c') or [])]
        dmg = 1 if any(t == 'ActionDamage' for t in comps) else 0
        # 第 10 列：英文版「构成」，英文界面用
        desc_en = ''
        if desc.startswith('构成：'):
            parts_en = []
            for t in comps:
                e = split_camel(t[6:] if t.startswith('Action') else t)
                if e and e.lower() not in ('sfx', 'anim element', 'animation', 'color tween',
                                           'particle', 'moving animation', 'moving particle'):
                    if e not in parts_en:
                        parts_en.append(e)
            if parts_en:
                desc_en = 'Components: ' + ' · '.join(parts_en)
        out.append('\t'.join(['S', k, tsv(v['zh']), tsv(v['en']), s.get('k', 'a'),
                              str(v['icon']), str(s.get('m') or 0), tsv(desc), str(dmg),
                              tsv(desc_en)]))
        for comp in s.get('c') or []:
            for f in comp.get('f') or []:
                out.append('\t'.join(['F', k, comp['t'], f[0], f[1], str(f[2])]))

    nmon = 0
    ntrees = 0
    for m in monsters:
        en = m.get('en') or m.get('go')
        go = m.get('go') or ''
        zh = (mzh.get(norm(en)) or mzh.get(norm(go))
              or zh_of(en) or zh_of(spaced(en)) or zh_of(go))
        trees = m.get('trees') or []
        if not trees:
            continue
        # M 行：英文名 / 中文名 / GameObject 名 / 树数量 / 光明转化 / 黑暗转化
        pic = pic_idx.get('monster_' + go, -1)
        out.append('\t'.join(['M', tsv(en), tsv(zh), tsv(go), str(len(trees)),
                              tsv(m.get('light') or ''), tsv(m.get('dark') or ''), str(pic)]))
        # U 行：必杀技（每只怪 3 个，按顺序）
        for ui, uk in enumerate(m.get('ult') or []):
            out.append('\t'.join(['U', tsv(go), str(ui), tsv(uk)]))
        for ti, t in enumerate(trees):
            # 空层要保留，否则后面的层号会整体前移，和游戏里的行对不上
            tiers = ['|'.join(tier) for tier in t]
            # 身份证 = 第一个非空层的第一个技能（有的树不是从第 1 行开始的）
            tid = ('tree%d' % ti)
            for tier in t:
                if tier:
                    tid = tier[0]
                    break
            out.append('\t'.join(['T', tsv(go), tsv(tid), ';'.join(tiers)]))
            ntrees += 1
        nmon += 1

    dst = os.path.join(ROOT, '_tools', 'skilltree.tsv')
    with open(dst, 'w', encoding='utf-8', newline='\n') as f:
        f.write('\n'.join(out) + '\n')
    print(f'技能 {len(skills)} 条（有中文名 {nzh}），怪物 {nmon} 只 / 技能树 {ntrees} 棵，'
          f'文件 {os.path.getsize(dst)} bytes')


if __name__ == '__main__':
    sys.exit(main())
