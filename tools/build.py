"""构建 MSModKit：
   1) out/MSModKit.dll            —— 游戏内运行时（注入到 Assembly-CSharp）
   2) SanctuaryVisual.exe —— 单文件 GUI，内嵌 Cecil + 运行时 + 怪物/组件数据
前置：先跑 tools/extract_l10n.py 和 tools/gen_components.py
"""
import os, sys, subprocess, json, re

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
GAME = r"D:/steam/steamapps/common/Monster Sanctuary"
MANAGED = os.path.join(GAME, "Monster Sanctuary_Data", "Managed")
CORE = os.path.join(ROOT, "_tools", "bepinex", "BepInEx", "core")
OUT = os.path.join(ROOT, "out")
FW = r"C:/Windows/Microsoft.NET/Framework64/v4.0.30319"

# 蛋推导出的 id 与实际显示名不一致的，手工纠正
MANUAL = {
    "CrystalSlug": "Crystal Snail",
    "Rampeed": "Rampede",
    "Lavablob": "Lava Blob",
}

# 本地化表里确实没有的，直接补中文
ZH_FIX = {
    "Triceratops": "三角龙",
}


def dec(b):
    if not b:
        return ""
    for enc in ("utf-8", "mbcs", "gbk", "latin1"):
        try:
            return b.decode(enc)
        except Exception:
            continue
    return b.decode("utf-8", "replace")


def run(cmd):
    p = subprocess.run(cmd, capture_output=True)
    out, err = dec(p.stdout).strip(), dec(p.stderr).strip()
    if out:
        print(out)
    if err:
        print(err)
    return p.returncode


def norm(s):
    return re.sub(r'[^a-z0-9]', '', (s or '').lower())


def gen_monsters_tsv(path):
    ms = json.load(open(os.path.join(ROOT, "data", "monsters.json"), encoding="utf-8"))
    lp = os.path.join(ROOT, "data", "l10n.json")
    l10n = json.load(open(lp, encoding="utf-8")) if os.path.exists(lp) else {}
    nidx = {}
    for k, v in l10n.items():
        nidx.setdefault(norm(k), (k, v))

    rows, seen = [], set()
    for m in ms:
        en = m["name"]
        zh = l10n.get(en) or l10n.get(m["id"]) or ""
        if not zh:
            hit = nidx.get(norm(en))
            if hit:
                en, zh = hit
        if not zh and m["id"] in MANUAL:
            en = MANUAL[m["id"]]
            zh = l10n.get(en, "")
        if not zh:
            zh = ZH_FIX.get(en, "") or ZH_FIX.get(m["id"], "")
        key = norm(en)
        if key in seen:
            continue
        seen.add(key)
        rows.append((m["id"], en, zh))

    with open(path, "w", encoding="utf-8", newline="\n") as f:
        for a, b, c in rows:
            f.write(f"{a}\t{b}\t{c}\n")
    return len(rows), sum(1 for r in rows if r[2])


def gen_components_tsv(path):
    cp = os.path.join(ROOT, "data", "components.json")
    comps = json.load(open(cp, encoding="utf-8"))
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        for c in comps:
            fields = ",".join(f"{x['name']}:{x['type']}" for x in c["fields"])
            f.write(f"{c['group']}\t{c['type']}\t{c['zh'] or ''}\t{c['en']}\t{fields}\n")
    return len(comps)


def main():
    os.makedirs(OUT, exist_ok=True)
    CC = os.path.join(ROOT, "_tools", "roslyn", "tools", "c" + "sc." + "exe")
    if not os.path.exists(CC):
        print("缺少编译器")
        return 1

    unity_refs = [os.path.join(MANAGED, x) for x in
                  ("mscorlib.dll", "System.dll", "System.Core.dll",
                   "UnityEngine.dll", "UnityEngine.CoreModule.dll",
                   "UnityEngine.JSONSerializeModule.dll",
                   "UnityEngine.ImageConversionModule.dll")]

    # 1) 运行时库
    rt = os.path.join(OUT, "MSModKit.dll")
    rc = run([CC, "/nologo", "/target:library", "/optimize+", "/langversion:7.3",
              "/codepage:65001", "/out:" + rt] + ["/r:" + r for r in unity_refs] +
             [os.path.join(ROOT, "src", "Runtime.cs"),
              os.path.join(ROOT, "src", "Dump.cs")])
    if rc != 0:
        print("运行时库编译失败")
        return rc
    print("OK", os.path.basename(rt), os.path.getsize(rt), "bytes")

    # 2) 数据表
    mt = os.path.join(ROOT, "_tools", "monsters.tsv")
    n, nzh = gen_monsters_tsv(mt)
    print(f"怪物 {n} 条，有中文名 {nzh} 条")
    ct = os.path.join(ROOT, "_tools", "components.tsv")
    cn = gen_components_tsv(ct)
    print(f"组件 {cn} 条")

    # 3) GUI 单文件 exe
    cecil = os.path.join(CORE, "Mono.Cecil.dll")
    exe = os.path.join(ROOT, "SanctuaryVisual.exe")
    fwrefs = [os.path.join(FW, x) for x in
              ("mscorlib.dll", "System.dll", "System.Core.dll",
               "System.Windows.Forms.dll", "System.Drawing.dll")]
    st = os.path.join(ROOT, "_tools", "skilltree.tsv")
    atlas = os.path.join(ROOT, "_tools", "icons_atlas.png")
    res = ["/resource:" + cecil + ",Mono.Cecil.dll",
           "/resource:" + rt + ",MSModKit.dll",
           "/resource:" + mt + ",monsters.tsv",
           "/resource:" + ct + ",components.tsv"]
    if os.path.exists(st):
        res.append("/resource:" + st + ",skilltree.tsv")
    if os.path.exists(atlas):
        res.append("/resource:" + atlas + ",icons_atlas.png")
        patlas = os.path.join(ROOT, "_tools", "portrait_atlas.png")
        if os.path.exists(patlas):
            res.append("/resource:" + patlas + ",portrait_atlas.png")

    cmd = [CC, "/nologo", "/target:winexe", "/optimize+", "/langversion:7.3",
           "/codepage:65001", "/out:" + exe] + ["/r:" + r for r in fwrefs] + [
        "/r:" + cecil,
    ] + res + [
        os.path.join(ROOT, "src", "Tool.cs"),
        os.path.join(ROOT, "src", "SkillTree.cs"),
        os.path.join(ROOT, "src", "Randomizer.cs"),
        os.path.join(ROOT, "src", "Lang.cs"),
        os.path.join(ROOT, "src", "MainForm.cs"),
    ]
    rc = run(cmd)
    if rc != 0:
        print("GUI 编译失败")
        return rc
    print("OK", os.path.basename(exe), os.path.getsize(exe), "bytes")
    return 0


if __name__ == "__main__":
    sys.exit(main())
