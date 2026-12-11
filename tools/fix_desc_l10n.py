"""补齐技能描述的中文翻译。

背景：
  游戏把技能描述存在 prefab 上（英文原文，带 {Might} 这种富文本标记）。
  运行时取出来的 Description 已经把花括号剥掉了，所以和资源里的原文对不上，
  之前按精确匹配只能命中一部分。

做法：
  1. 扫 sharedassets0.assets 里的所有字符串（长度前缀 4 字节小端）
  2. 归一化（去花括号、去空白、小写）后建索引
  3. 对每条英文描述，找到资源里对应的原文，再往后找同一条本地化块里的中文
  4. 输出 data/desc_zh.json：{归一化英文: 中文}

用法: python tools/fix_desc_l10n.py
"""
import json
import os
import re
import struct

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSETS = r"D:/steam/steamapps/common/Monster Sanctuary/Monster Sanctuary_Data/sharedassets0.assets"
DUMP = os.path.join(ROOT, "_dumpdata", "skilltrees.json")
OUT = os.path.join(ROOT, "data", "desc_zh.json")

MAXLEN = 250      # 描述串很少超过 250 字符
WINDOW = 30       # 英文原文之后最多看 30 条同块字符串


def is_cjk(t):
    return any('\u4e00' <= c <= '\u9fff' for c in t)


def is_kana(t):
    return any('\u3040' <= c <= '\u30ff' for c in t)


def is_cyr(t):
    return any('\u0400' <= c <= '\u04ff' for c in t)


def norm(s):
    """去花括号 + 去空白 + 小写，用来抹平「带标记的模板」和「剥掉标记的运行时文本」"""
    return re.sub(r'[{}\s]', '', (s or '')).lower()


def load_strings(path):
    d = open(path, 'rb').read()
    out = []
    i = 0
    n = len(d)
    while i < n - 4:
        L = d[i]
        if 1 <= L <= MAXLEN and d[i + 1] == 0 and d[i + 2] == 0 and d[i + 3] == 0:
            raw = d[i + 4:i + 4 + L]
            try:
                t = raw.decode('utf-8')
            except Exception:
                i += 1
                continue
            # 描述里带换行是常态，不能只用 isprintable 卡掉
            if t and all(ch.isprintable() or ch in "\n\r\t" for ch in t):
                out.append((i, t))
                i += 4 + L
                continue
        i += 1
    return out


def strip_tags(s):
    return re.sub(r'\{([^{}]*)\}', r'\1', s or '').strip()


def main():
    strings = load_strings(ASSETS)
    print("字符串总数:", len(strings))

    idx = {}
    for i, (_, t) in enumerate(strings):
        idx.setdefault(norm(t), []).append(i)

    dump = json.load(open(DUMP, encoding="utf-8"))
    skills = dump["skills"]

    # 需要翻译的：有英文原文、且还没有中文的
    need = []
    for k, s in skills.items():
        d = (s.get("d") or "").strip()
        if d and not is_cjk(d):
            need.append((k, d))
    print("待翻译描述:", len(need))

    res = {}
    miss = []
    for k, d in need:
        nk = norm(d)
        cands = idx.get(nk) or []
        if not cands:
            # 退一步：用前 60 个归一化字符做前缀匹配，容忍标点/措辞微差
            pref = nk[:60]
            cands = [i for i, (_, t) in enumerate(strings)
                     if len(norm(t)) >= 40 and norm(t).startswith(pref)]
        zh = None
        for ci in cands[:3]:
            for j in range(ci + 1, min(ci + WINDOW, len(strings))):
                t = strings[j][1]
                if is_cjk(t) and not is_kana(t) and not is_cyr(t) and len(t) > 6:
                    zh = t
                    break
            if zh:
                break
        if zh:
            res[nk] = strip_tags(zh)
        else:
            miss.append((k, d))

    print("匹配到中文:", len(res), " 仍然缺失:", len(miss))
    for k, d in miss[:15]:
        print("  ×", k, "|", d[:80])

    json.dump(res, open(OUT, "w", encoding="utf-8"), ensure_ascii=False,
              indent=1, sort_keys=True)
    print("写出", OUT, os.path.getsize(OUT), "bytes")


if __name__ == "__main__":
    main()
