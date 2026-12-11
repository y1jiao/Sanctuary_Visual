"""纯 Python .NET 程序集元数据解析器（ECMA-335），无第三方依赖。
用途：导出 Assembly-CSharp 的类型/字段清单，供 mod 工具生成真实可用的字段列表。
"""
import struct, sys, json, io

# ---------- 编码索引 ----------
CODED = {
    'TypeDefOrRef': (2, [0x02, 0x01, 0x1B]),
    'HasConstant': (2, [0x04, 0x08, 0x17]),
    'HasCustomAttribute': (5, [0x06, 0x04, 0x01, 0x02, 0x08, 0x09, 0x0A, 0x00, 0x0E, 0x17, 0x14, 0x11, 0x1A, 0x1B, 0x20, 0x23, 0x26, 0x27, 0x28, 0x2A, 0x2B, 0x2C]),
    'HasFieldMarshal': (1, [0x04, 0x08]),
    'HasDeclSecurity': (2, [0x02, 0x06, 0x20]),
    'MemberRefParent': (3, [0x02, 0x01, 0x1A, 0x06, 0x1B]),
    'HasSemantics': (1, [0x14, 0x17]),
    'MethodDefOrRef': (1, [0x06, 0x0A]),
    'MemberForwarded': (1, [0x04, 0x06]),
    'Implementation': (2, [0x26, 0x23, 0x27]),
    'CustomAttributeType': (3, [0x00, 0x00, 0x06, 0x0A, 0x00]),
    'ResolutionScope': (2, [0x00, 0x1A, 0x23, 0x01]),
    'TypeOrMethodDef': (1, [0x02, 0x06]),
}

# 表结构: (名称, [(列名, 类型)]) 类型: u1/u2/u4/str/guid/blob/rid:<table>/coded:<name>
TABLES = {
 0x00: ('Module', [('Generation','u2'),('Name','str'),('Mvid','guid'),('EncId','guid'),('EncBaseId','guid')]),
 0x01: ('TypeRef', [('ResolutionScope','coded:ResolutionScope'),('Name','str'),('Namespace','str')]),
 0x02: ('TypeDef', [('Flags','u4'),('Name','str'),('Namespace','str'),('Extends','coded:TypeDefOrRef'),('FieldList','rid:0x04'),('MethodList','rid:0x06')]),
 0x03: ('FieldPtr', [('Field','rid:0x04')]),
 0x04: ('Field', [('Flags','u2'),('Name','str'),('Signature','blob')]),
 0x05: ('MethodPtr', [('Method','rid:0x06')]),
 0x06: ('MethodDef', [('RVA','u4'),('ImplFlags','u2'),('Flags','u2'),('Name','str'),('Signature','blob'),('ParamList','rid:0x08')]),
 0x07: ('ParamPtr', [('Param','rid:0x08')]),
 0x08: ('Param', [('Flags','u2'),('Sequence','u2'),('Name','str')]),
 0x09: ('InterfaceImpl', [('Class','rid:0x02'),('Interface','coded:TypeDefOrRef')]),
 0x0A: ('MemberRef', [('Class','coded:MemberRefParent'),('Name','str'),('Signature','blob')]),
 0x0B: ('Constant', [('Type','u1'),('Padding','u1'),('Parent','coded:HasConstant'),('Value','blob')]),
 0x0C: ('CustomAttribute', [('Parent','coded:HasCustomAttribute'),('Type','coded:CustomAttributeType'),('Value','blob')]),
 0x0D: ('FieldMarshal', [('Parent','coded:HasFieldMarshal'),('NativeType','blob')]),
 0x0E: ('DeclSecurity', [('Action','u2'),('Parent','coded:HasDeclSecurity'),('PermissionSet','blob')]),
 0x0F: ('ClassLayout', [('PackingSize','u2'),('ClassSize','u4'),('Parent','rid:0x02')]),
 0x10: ('FieldLayout', [('Offset','u4'),('Field','rid:0x04')]),
 0x11: ('StandAloneSig', [('Signature','blob')]),
 0x12: ('EventMap', [('Parent','rid:0x02'),('EventList','rid:0x14')]),
 0x13: ('EventPtr', [('Event','rid:0x14')]),
 0x14: ('Event', [('EventFlags','u2'),('Name','str'),('EventType','coded:TypeDefOrRef')]),
 0x15: ('PropertyMap', [('Parent','rid:0x02'),('PropertyList','rid:0x17')]),
 0x16: ('PropertyPtr', [('Property','rid:0x17')]),
 0x17: ('Property', [('Flags','u2'),('Name','str'),('Type','blob')]),
 0x18: ('MethodSemantics', [('Semantics','u2'),('Method','rid:0x06'),('Association','coded:HasSemantics')]),
 0x19: ('MethodImpl', [('Class','rid:0x02'),('MethodBody','coded:MethodDefOrRef'),('MethodDeclaration','coded:MethodDefOrRef')]),
 0x1A: ('ModuleRef', [('Name','str')]),
 0x1B: ('TypeSpec', [('Signature','blob')]),
 0x1C: ('ImplMap', [('MappingFlags','u2'),('MemberForwarded','coded:MemberForwarded'),('ImportName','str'),('ImportScope','rid:0x1A')]),
 0x1D: ('FieldRVA', [('RVA','u4'),('Field','rid:0x04')]),
 0x1E: ('EncLog', [('Token','u4'),('FuncCode','u4')]),
 0x1F: ('EncMap', [('Token','u4')]),
 0x20: ('Assembly', [('HashAlgId','u4'),('Major','u2'),('Minor','u2'),('Build','u2'),('Rev','u2'),('Flags','u4'),('PublicKey','blob'),('Name','str'),('Culture','str')]),
 0x21: ('AssemblyProcessor', [('Processor','u4')]),
 0x22: ('AssemblyOS', [('OSPlatformID','u4'),('OSMajor','u4'),('OSMinor','u4')]),
 0x23: ('AssemblyRef', [('Major','u2'),('Minor','u2'),('Build','u2'),('Rev','u2'),('Flags','u4'),('PublicKeyOrToken','blob'),('Name','str'),('Culture','str'),('HashValue','blob')]),
 0x24: ('AssemblyRefProcessor', [('Processor','u4'),('AssemblyRef','rid:0x23')]),
 0x25: ('AssemblyRefOS', [('OSPlatformId','u4'),('OSMajor','u4'),('OSMinor','u4'),('AssemblyRef','rid:0x23')]),
 0x26: ('File', [('Flags','u4'),('Name','str'),('HashValue','blob')]),
 0x27: ('ExportedType', [('Flags','u4'),('TypeDefId','u4'),('TypeName','str'),('TypeNamespace','str'),('Implementation','coded:Implementation')]),
 0x28: ('ManifestResource', [('Offset','u4'),('Flags','u4'),('Name','str'),('Implementation','coded:Implementation')]),
 0x29: ('NestedClass', [('NestedClass','rid:0x02'),('EnclosingClass','rid:0x02')]),
 0x2A: ('GenericParam', [('Number','u2'),('Flags','u2'),('Owner','coded:TypeOrMethodDef'),('Name','str')]),
 0x2B: ('MethodSpec', [('Method','coded:MethodDefOrRef'),('Instantiation','blob')]),
 0x2C: ('GenericParamConstraint', [('Owner','rid:0x2A'),('Constraint','coded:TypeDefOrRef')]),
}


class Asm:
    def __init__(self, path):
        self.d = open(path, 'rb').read()
        self._pe()
        self._meta()

    def u1(self, o): return self.d[o]
    def u2(self, o): return struct.unpack_from('<H', self.d, o)[0]
    def u4(self, o): return struct.unpack_from('<I', self.d, o)[0]

    def _pe(self):
        d = self.d
        pe = self.u4(0x3C)
        assert d[pe:pe+4] == b'PE\0\0', 'not PE'
        nsec = self.u2(pe+6); optsz = self.u2(pe+20)
        opt = pe+24
        magic = self.u2(opt)
        ddir = opt + (96 if magic == 0x10b else 112)
        self.sections = []
        so = opt + optsz
        for i in range(nsec):
            s = so + i*40
            name = d[s:s+8].rstrip(b'\0').decode('latin1')
            vsize, vaddr, rsize, raddr = struct.unpack_from('<IIII', d, s+8)
            self.sections.append((vaddr, vsize, raddr, rsize))
        self.cli_rva = self.u4(ddir + 14*8)

    def rva2off(self, rva):
        for vaddr, vsize, raddr, rsize in self.sections:
            if vaddr <= rva < vaddr + max(vsize, rsize):
                return raddr + (rva - vaddr)
        return rva

    def _meta(self):
        cli = self.rva2off(self.cli_rva)
        md_rva = self.u4(cli+8)
        md = self.rva2off(md_rva)
        assert self.u4(md) == 0x424A5342, 'bad metadata signature'
        vlen = self.u4(md+12)
        p = md + 16 + vlen
        p += 2
        nstreams = self.u2(p); p += 2
        self.streams = {}
        for _ in range(nstreams):
            off = self.u4(p); size = self.u4(p+4); p += 8
            e = self.d.index(b'\0', p)
            name = self.d[p:e].decode('latin1')
            self.streams[name] = (md+off, size)
            p = e+1
            p = (p + 3) & ~3
        self._strings()
        self._tables()

    def _strings(self):
        off, size = self.streams.get('#Strings', (0, 0))
        self.strheap = self.d[off:off+size]

    def s(self, idx):
        if not idx: return ''
        e = self.strheap.find(b'\0', idx)
        return self.strheap[idx:e].decode('utf-8', 'replace')

    def _tables(self):
        off, size = self.streams['#~']
        self.heapSizes = self.d[off+6]
        valid = struct.unpack_from('<Q', self.d, off+8)[0]
        p = off + 24
        self.rows = {}
        for t in range(64):
            if valid >> t & 1:
                self.rows[t] = self.u4(p); p += 4
        self.tabstart = {}
        cur = p
        for t in range(64):
            if t not in self.rows: continue
            self.tabstart[t] = cur
            cur += self.rows[t] * self._rowsize(t)
        self._typedef_index()

    def _idx(self, t):
        return 4 if self.rows.get(t, 0) > 0xFFFF else 2

    def _coded_size(self, name):
        bits, tabs = CODED[name]
        mx = max(self.rows.get(t, 0) for t in tabs if t)
        return 4 if mx >= (1 << (16 - bits)) else 2

    def _colsize(self, typ):
        if typ in ('u1',): return 1
        if typ in ('u2',): return 2
        if typ in ('u4',): return 4
        if typ == 'str': return 4 if self.heapSizes & 1 else 2
        if typ == 'guid': return 4 if self.heapSizes & 2 else 2
        if typ == 'blob': return 4 if self.heapSizes & 4 else 2
        if typ.startswith('rid:'): return self._idx(int(typ[4:], 16))
        if typ.startswith('coded:'): return self._coded_size(typ[6:])
        raise ValueError(typ)

    def _rowsize(self, t):
        return sum(self._colsize(c) for _, c in TABLES[t][1])

    def row(self, t, i):
        """取第 i 行(1-based)的 dict"""
        cols = TABLES[t][1]
        p = self.tabstart[t] + (i-1) * self._rowsize(t)
        out = {}
        for name, typ in cols:
            sz = self._colsize(typ)
            v = int.from_bytes(self.d[p:p+sz], 'little'); p += sz
            out[name] = v
        return out

    def _typedef_index(self):
        self.types = []
        n = self.rows.get(0x02, 0)
        # Field 表总行数，用于字段区间
        self.nfields = self.rows.get(0x04, 0)
        for i in range(1, n+1):
            r = self.row(0x02, i)
            self.types.append({
                'name': self.s(r['Name']),
                'ns': self.s(r['Namespace']),
                'flags': r['Flags'],
                'fieldStart': r['FieldList'],
                'fieldEnd': 0,
                'methodStart': r['MethodList'],
                'methodEnd': 0,
                'extends': r['Extends'],
            })
        for i in range(len(self.types)-1):
            self.types[i]['fieldEnd'] = self.types[i+1]['fieldStart']
            self.types[i]['methodEnd'] = self.types[i+1]['methodStart']
        if self.types:
            self.types[-1]['fieldEnd'] = self.nfields + 1
            self.types[-1]['methodEnd'] = self.rows.get(0x06, 0) + 1
        self.nested = {}
        for i in range(1, self.rows.get(0x29, 0)+1):
            r = self.row(0x29, i)
            self.nested[r['NestedClass']] = r['EnclosingClass']

    def fields_of(self, idx):
        """idx: 1-based TypeDef 行号"""
        t = self.types[idx-1]
        out = []
        for fi in range(t['fieldStart'], t['fieldEnd']):
            if fi > self.nfields: break
            fr = self.row(0x04, fi)
            out.append({'name': self.s(fr['Name']), 'flags': fr['Flags'], 'sig': fr['Signature']})
        return out

    # ---------- 方法 / 签名 ----------
    def methods_of(self, idx):
        t = self.types[idx-1]
        n = self.rows.get(0x06, 0)
        start, end = t['methodStart'], t['methodEnd']
        out = []
        for mi in range(start, end):
            if mi > n: break
            r = self.row(0x06, mi)
            out.append({'name': self.s(r['Name']), 'rva': r['RVA'], 'flags': r['Flags']})
        return out

    def _blob(self, idx):
        off, size = self.streams.get('#Blob', (0, 0))
        d = self.d
        p = off + idx
        b0 = d[p]
        if b0 & 0x80 == 0: ln, p = b0, p+1
        elif b0 & 0xC0 == 0x80: ln, p = ((b0 & 0x3F) << 8) | d[p+1], p+2
        else: ln, p = ((b0 & 0x1F) << 24) | (d[p+1] << 16) | (d[p+2] << 8) | d[p+3], p+4
        return d[p:p+ln]

    @staticmethod
    def _cuint(b, p):
        x = b[p]
        if x & 0x80 == 0: return x, p+1
        if x & 0xC0 == 0x80: return ((x & 0x3F) << 8) | b[p+1], p+2
        return ((x & 0x1F) << 24) | (b[p+1] << 16) | (b[p+2] << 8) | b[p+3], p+4

    def _tdor_name(self, coded):
        tab = coded & 3
        rid = coded >> 2
        if tab == 0:  # TypeDef
            if 0 < rid <= len(self.types):
                t = self.types[rid-1]
                return (t['ns'] + '.' if t['ns'] else '') + t['name']
        elif tab == 1:  # TypeRef
            r = self.row(0x01, rid)
            ns, nm = self.s(r['Namespace']), self.s(r['Name'])
            return (ns + '.' if ns else '') + nm
        elif tab == 2:  # TypeSpec
            return '<typespec>'
        return '?'

    PRIM = {0x02:'bool',0x03:'char',0x04:'sbyte',0x05:'byte',0x06:'short',0x07:'ushort',
            0x08:'int',0x09:'uint',0x0A:'long',0x0B:'ulong',0x0C:'float',0x0D:'double',
            0x0E:'string',0x16:'TypedReference',0x18:'IntPtr',0x19:'UIntPtr',0x1C:'object'}

    def field_type(self, blobidx):
        """解码字段签名，返回可读类型名"""
        b = self._blob(blobidx)
        if not b: return '?'
        p = 1 if b[0] in (0x06, 0x05) else 0
        return self._type(b, p)[0]

    def _type(self, b, p):
        while p < len(b) and b[p] in (0x1F, 0x20):
            p += 1
            _, p = self._cuint(b, p)
        if p >= len(b): return '?', p
        e = b[p]; p += 1
        if e in self.PRIM: return self.PRIM[e], p
        if e in (0x11, 0x12):
            c, p = self._cuint(b, p)
            return self._tdor_name(c), p
        if e == 0x1D:
            inner, p = self._type(b, p)
            return inner + '[]', p
        if e == 0x15:
            base, p = self._type(b, p)
            cnt, p = self._cuint(b, p)
            args = []
            for _ in range(cnt):
                a, p = self._type(b, p)
                args.append(a)
            return base + '<' + ','.join(args) + '>', p
        if e in (0x13, 0x1E):
            _, p = self._cuint(b, p)
            return ('T' if e == 0x13 else 'M'), p
        if e == 0x0F:
            inner, p = self._type(b, p)
            return inner + '*', p
        return f'<{e:02x}>', p


if __name__ == '__main__':
    path = sys.argv[1]
    asm = Asm(path)
    print('types:', len(asm.types), 'fields:', asm.nfields)
    kw = sys.argv[2] if len(sys.argv) > 2 else None
    for i, t in enumerate(asm.types, 1):
        full = (t['ns'] + '.' if t['ns'] else '') + t['name']
        if kw and kw.lower() not in full.lower(): continue
        flds = asm.fields_of(i)
        print(f'\n=== {full}  ({len(flds)} fields) ===')
        for f in flds[:40]:
            print('   ', f['name'])
