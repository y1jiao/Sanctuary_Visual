"""独立校验补丁结果：不依赖 Cecil，直接读 PE/IL 字节确认注入的调用。
用法: python tools/verify_patch.py <Assembly-CSharp.dll 路径>
"""
import sys, struct, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dump_schema import Asm

OPCODES_1 = {0x02: 'ldarg.0', 0x28: 'call'}


def method_body_il(a, rva):
    """返回方法体的原始 IL 字节"""
    off = a.rva2off(rva)
    b = a.d[off]
    if (b & 0x3) == 0x2:                 # tiny
        size = b >> 2
        return a.d[off+1:off+1+size]
    # fat
    flags = struct.unpack_from('<H', a.d, off)[0]
    hsize = (flags >> 12) * 4
    code_size = struct.unpack_from('<I', a.d, off+4)[0]
    start = off + hsize
    return a.d[start:start+code_size]


def memberref_name(a, token):
    tab = token >> 24
    rid = token & 0xFFFFFF
    if tab != 0x0A:
        return f'<token 0x{token:08X}>'
    r = a.row(0x0A, rid)
    name = a.s(r['Name'])
    cls = r['Class']
    # MemberRefParent: 3 bits tag
    tag = cls & 7
    idx = cls >> 3
    owner = '?'
    if tag == 1:   # TypeRef
        tr = a.row(0x01, idx)
        ns, nm = a.s(tr['Namespace']), a.s(tr['Name'])
        owner = (ns + '.' if ns else '') + nm
    elif tag == 0: # TypeDef
        t = a.types[idx-1]
        owner = (t['ns'] + '.' if t['ns'] else '') + t['name']
    return f'{owner}::{name}'


def main(path):
    a = Asm(path)
    # 1) 是否新增了 MSModKit 引用
    refs = []
    for i in range(1, a.rows.get(0x23, 0) + 1):
        refs.append(a.s(a.row(0x23, i)['Name']))
    print('程序集引用中包含 MSModKit:', 'MSModKit' in refs)

    # 2) 检查注入
    monster_idx = None
    for i, t in enumerate(a.types, 1):
        if t['name'] == 'Monster' and not t['ns']:
            monster_idx = i
            break
    if monster_idx is None:
        print('未找到 Monster 类型'); return 1

    ok = True
    for m in a.methods_of(monster_idx):
        if m['name'] not in ('Awake', 'CalculateBaseStats'):
            continue
        il = method_body_il(a, m['rva'])
        if len(il) < 6:
            print(f'{m["name"]}: IL 过短'); ok = False; continue
        op1 = il[0]
        op2 = il[1]
        token = struct.unpack_from('<I', il, 2)[0]
        target = memberref_name(a, token)
        good = (op1 == 0x02 and op2 == 0x28 and target.startswith('MSModKit.Hooks::'))
        ok = ok and good
        print(f'{m["name"]:22s} 前两条指令: {OPCODES_1.get(op1, hex(op1))}, '
              f'{OPCODES_1.get(op2, hex(op2))} {target}   -> {"正确" if good else "错误"}')

    print('\n结论:', '补丁已验证生效' if ok else '补丁异常')
    return 0 if ok else 1


if __name__ == '__main__':
    sys.exit(main(sys.argv[1]))
