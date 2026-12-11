"""从 sharedassets0.assets 的本地化块中提取「英文键 -> 简体中文」对照。
块结构：同一 key 连续出现多次(各语言)，其中包含一条中文、一条俄文、一条日文。
用法: python tools/extract_l10n.py
"""
import re, json, os, sys

ASSETS = r"D:/steam/steamapps/common/Monster Sanctuary/Monster Sanctuary_Data/sharedassets0.assets"


def is_cjk(t):
    return any('\u4e00' <= c <= '\u9fff' for c in t)


def is_cyrillic(t):
    return any('\u0400' <= c <= '\u04ff' for c in t)


def is_kana(t):
    return any('\u3040' <= c <= '\u30ff' for c in t)


def load_strings(path):
    d = open(path, 'rb').read()
    cands = [m.start() for m in re.finditer(rb'(?=[\x01-\x78]\x00\x00\x00)', d)]
    out = []
    for p in cands:
        L = d[p]
        if p + 4 + L > len(d):
            continue
        raw = d[p + 4:p + 4 + L]
        try:
            t = raw.decode('utf-8')
        except Exception:
            continue
        if not t or not all(ch.isprintable() for ch in t):
            continue
        out.append((p, t))
    out.sort()
    return out


def extract(strings):
    """返回 {英文键: 中文}"""
    res = {}
    n = len(strings)
    i = 0
    while i < n:
        p, key = strings[i]
        # 键必须是 ASCII 字母开头，且不含中文
        if not key or not key[0].isascii() or is_cjk(key):
            i += 1
            continue
        window = strings[i + 1:i + 15]
        repeats = sum(1 for _, t in window if t == key)
        zh = None
        for _, t in window:
            if is_cjk(t) and not is_kana(t) and not is_cyrillic(t):
                zh = t
                break
        # 有中文 + 键至少重复一次 + 存在其他语言(俄/日) => 判定为本地化块
        other = any(is_cyrillic(t) or is_kana(t) for _, t in window)
        if zh and repeats >= 1 and other and key not in res:
            res[key] = zh
        i += 1
    return res


def main():
    strings = load_strings(ASSETS)
    print("字符串总数:", len(strings))
    l10n = extract(strings)
    print("提取到对照条目:", len(l10n))

    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    os.makedirs(os.path.join(root, "data"), exist_ok=True)
    with open(os.path.join(root, "data", "l10n.json"), "w", encoding="utf-8") as f:
        json.dump(l10n, f, ensure_ascii=False, indent=1, sort_keys=True)

    for k in ["Tengu", "Blob", "Vaero", "Yowie", "Catzerker", "SpectralWolf", "Megarock", "GRulu"]:
        print(f"  {k:14s} -> {l10n.get(k, '（未匹配）')}")


if __name__ == "__main__":
    main()
