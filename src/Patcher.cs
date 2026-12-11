using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

/// <summary>
/// 把 MSModKit.Hooks 的调用注入到 Assembly-CSharp 的关键方法开头。
/// 用法: patcher.exe &lt;Managed目录&gt; patch|restore|check
/// 设计要点：幂等（已注入则跳过）、可回滚（自动备份）、不依赖注入器。
/// </summary>
internal static class Patcher
{
    private const string TargetAsm = "Assembly-CSharp.dll";
    private const string ModAsm = "MSModKit.dll";

    // (类型, 方法, 钩子)
    private static readonly (string type, string method, string hook)[] Targets =
    {
        ("Monster", "Awake", "OnAwake"),
        ("Monster", "CalculateBaseStats", "OnCalc"),
    };

    private static int Main(string[] args)
    {
        try
        {
            if (args.Length < 2)
            {
                Console.WriteLine("用法: patcher.exe <Managed目录> patch|restore|check");
                return 2;
            }
            var dir = args[0];
            var cmd = args[1].ToLowerInvariant();
            var dll = Path.Combine(dir, TargetAsm);
            var bak = dll + ".msmodkit.bak";

            if (!File.Exists(dll)) { Console.WriteLine("找不到 " + dll); return 3; }

            switch (cmd)
            {
                case "check": return Check(dll);
                case "restore": return Restore(dll, bak);
                default: return Patch(dll, bak);
            }
        }
        catch (Exception e)
        {
            Console.WriteLine("错误: " + e.GetType().Name + ": " + e.Message);
            return 1;
        }
    }

    private static int Check(string dll)
    {
        using (var ms = new MemoryStream(File.ReadAllBytes(dll)))
        using (var asm = AssemblyDefinition.ReadAssembly(ms))
        {
            bool patched = HasHookRef(asm.MainModule);
            Console.WriteLine(patched ? "STATE=PATCHED" : "STATE=CLEAN");
            return patched ? 0 : 4;
        }
    }

    private static bool HasHookRef(ModuleDefinition mod)
    {
        if (!mod.AssemblyReferences.Any(r => r.Name == "MSModKit")) return false;
        var t = mod.GetType("Monster");
        if (t == null) return false;
        foreach (var (_, method, hook) in Targets)
        {
            var m = t.Methods.FirstOrDefault(x => x.Name == method);
            if (m == null || !m.HasBody) continue;
            if (m.Body.Instructions.Any(i => i.OpCode == OpCodes.Call &&
                i.Operand is MethodReference mr && mr.Name == hook))
                return true;
        }
        return false;
    }

    private static int Restore(string dll, string bak)
    {
        if (!File.Exists(bak)) { Console.WriteLine("RESULT=NO_BACKUP"); return 5; }
        File.Copy(bak, dll, true);
        Console.WriteLine("RESULT=RESTORED");
        return 0;
    }

    private static int Patch(string dll, string bak)
    {
        var modDll = Path.Combine(Path.GetDirectoryName(dll), ModAsm);
        if (!File.Exists(modDll)) { Console.WriteLine("RESULT=MISSING_RUNTIME"); return 3; }

        // 备份（只在首次创建，避免把已打过补丁的版本当成原始备份）
        if (!File.Exists(bak))
        {
            File.Copy(dll, bak, false);
            Console.WriteLine("BACKUP=OK");
        }

        // 必须先读入内存再写回，否则文件句柄会锁住目标文件
        byte[] bytes = File.ReadAllBytes(dll);
        using (var src = new MemoryStream(bytes))
        using (var asm = AssemblyDefinition.ReadAssembly(src))
        {
            var mod = asm.MainModule;

            if (HasHookRef(mod))
            {
                Console.WriteLine("RESULT=ALREADY_PATCHED");
                return 0;
            }

            var asmRef = mod.AssemblyReferences.FirstOrDefault(r => r.Name == "MSModKit");
            if (asmRef == null)
            {
                asmRef = new AssemblyNameReference("MSModKit", new Version(1, 0, 0, 0));
                mod.AssemblyReferences.Add(asmRef);
            }

            var hooksType = new TypeReference("MSModKit", "Hooks", mod, asmRef);
            var monster = mod.GetType("Monster");
            if (monster == null) { Console.WriteLine("RESULT=NO_MONSTER_TYPE"); return 6; }

            int injected = 0;
            foreach (var (_, method, hook) in Targets)
            {
                var m = monster.Methods.FirstOrDefault(x => x.Name == method);
                if (m == null || !m.HasBody) { Console.WriteLine("SKIP=" + method); continue; }

                if (m.Body.Instructions.Any(i => i.OpCode == OpCodes.Call &&
                    i.Operand is MethodReference mr && mr.Name == hook))
                    continue;

                var call = new MethodReference(hook, mod.TypeSystem.Void, hooksType) { HasThis = false };
                call.Parameters.Add(new ParameterDefinition(mod.TypeSystem.Object));

                var il = m.Body.GetILProcessor();
                var first = m.Body.Instructions[0];
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(first, il.Create(OpCodes.Call, call));
                if (m.Body.MaxStackSize < 8) m.Body.MaxStackSize = 8;

                injected++;
                Console.WriteLine("INJECTED=" + method);
            }

            if (injected == 0) { Console.WriteLine("RESULT=NOTHING_TO_DO"); return 7; }

            // 写到独立的流，源流保持可读
            using (var dst = new MemoryStream())
            {
                asm.Write(dst);
                File.WriteAllBytes(dll, dst.ToArray());
            }
            Console.WriteLine("RESULT=OK");
            Console.WriteLine("INJECT_COUNT=" + injected);
            return 0;
        }
    }
}
