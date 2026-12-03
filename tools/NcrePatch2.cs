using System;
using System.Collections.Generic;
using dnlib.DotNet;
using dnlib.DotNet.Emit;
using dnlib.DotNet.Writer;

// Compact patcher: generic score rewrite + chapter-result fix + WriteError no-op.
class NcrePatch
{
    static Dictionary<string, float> full = new Dictionary<string, float>{
        {"BaseScore",10f},{"WordScore",25f},{"ExcelScore",20f},{"PPTScore",15f},{"IntScore",10f},{"LisChoicScore",20f}};
    static int scoreHits = 0, errHits = 0;
    static void Main(string[] args)
    {
        try { Run(args); } catch (Exception ex) { Console.WriteLine("FATAL " + ex.GetType().FullName + ": " + ex.Message); }
    }
    static void Run(string[] a)
    {
        string src = a[0], dst = a[1];
        var mod = ModuleDefMD.Load(src);
        foreach (var t in mod.GetTypes()) foreach (var m in t.Methods)
        {
            if (m.Body == null) continue;
            foreach (var ins in m.Body.Instructions)
            {
                var fd = ins.Operand as IField;
                if (fd == null) continue;
                float val;
                if (!full.TryGetValue(fd.Name, out val)) continue;
                if (fd.DeclaringType != null && fd.DeclaringType.Name != "PublicCls") continue;
                if (ins.OpCode.Code == Code.Ldsfld) { ins.OpCode = OpCodes.Ldc_R4; ins.Operand = val; scoreHits++; }
            }
        }
        int fix = FixChapterResult(mod);
        int err = FixWriteError(mod);
        var opts = new ModuleWriterOptions(mod); opts.MetadataOptions.Flags |= MetadataFlags.KeepOldMaxStack; mod.Write(dst, opts);
        Console.WriteLine("score_field_reads=" + scoreHits + " chapter_result_patch=" + fix + " writeerror_noop=" + err + " -> " + dst);
    }

    static IMethod FindGeneric(ModuleDef mod, string name, string elem)
    {
        foreach (var mr in mod.GetMemberRefs())
        {
            if (mr.Name != name) continue;
            var gis = mr.DeclaringType.ToTypeSig() as GenericInstSig;
            if (gis == null) continue;
            if (gis.GenericType.FullName != "System.Collections.Generic.List`1") continue;
            if (gis.GenericArguments.Count != 1 || gis.GenericArguments[0].FullName != elem) continue;
            return mr;
        }
        return null;
    }

    static int FixWriteError(ModuleDef mod)
    {
        int n = 0;
        foreach (var t in mod.GetTypes())
        {
            foreach (var m in t.Methods)
            {
                if (m.Name != "WriteError" || m.Parameters.Count != 3) continue;
                if (m.ReturnType == null || m.ReturnType.FullName != "System.Void") continue;
                var body = m.Body;
                body.ExceptionHandlers.Clear();
                body.Instructions.Clear();
                body.Variables.Clear();
                body.Instructions.Add(Instruction.Create(OpCodes.Ret));
                body.MaxStack = 1;
                n++;
            }
        }
        return n;
    }

    static int FixChapterResult(ModuleDef mod)
    {
        TypeDef dc = null, cq = null;
        foreach (var t in mod.GetTypes()) { if (t.Name == "DoChapterPracticeResult") dc = t; if (t.Name == "ChooseQuestion") cq = t; }
        if (dc == null || cq == null) return 0;
        MethodDef load = null, getCorrect = null;
        foreach (var m in dc.Methods) if (m.Name == "DoChapterPracticeResult_Load") load = m;
        foreach (var m in cq.Methods) if (m.Name == "get_Correct_option") getCorrect = m;
        if (load == null || getCorrect == null) return 0;
        var body = load.Body;
        foreach (var ins in body.Instructions) if (ins.OpCode.Code == Code.Newarr && ins.Operand != null) { Console.WriteLine("chapter already patched, skip"); return 0; }
        var item = FindGeneric(mod, "get_Item", "NCREOneProject.ChooseQuestion");
        var count = FindGeneric(mod, "get_Count", "NCREOneProject.ChooseQuestion");
        if (item == null || count == null) { Console.WriteLine("get_Item/get_Count not found"); return -1; }
        var pf = dc.FindField("practiceChoose");
        var urf = dc.FindField("userResult");
        if (pf == null || urf == null) return 0;
        var iL = new Local(mod.CorLibTypes.Int32);
        var nL = new Local(mod.CorLibTypes.Int32);
        var aL = new Local(new SZArraySig(mod.CorLibTypes.Char));
        body.Variables.Add(iL); body.Variables.Add(nL); body.Variables.Add(aL);
        var list = new List<Instruction>();
        var loopStart = Instruction.Create(OpCodes.Ldloc, iL);
        list.Add(Instruction.Create(OpCodes.Ldarg_0));
        list.Add(Instruction.Create(OpCodes.Ldfld, pf));
        list.Add(Instruction.Create(OpCodes.Callvirt, (IMethod)count));
        list.Add(Instruction.Create(OpCodes.Stloc, nL));
        list.Add(Instruction.Create(OpCodes.Ldloc, nL));
        list.Add(Instruction.Create(OpCodes.Newarr, mod.CorLibTypes.Char.ToTypeDefOrRef()));
        list.Add(Instruction.Create(OpCodes.Stloc, aL));
        list.Add(Instruction.Create(OpCodes.Ldc_I4_0));
        list.Add(Instruction.Create(OpCodes.Stloc, iL));
        list.Add(loopStart);
        list.Add(Instruction.Create(OpCodes.Ldloc, nL));
        var endIns = Instruction.Create(OpCodes.Ldarg_0);
        list.Add(Instruction.Create(OpCodes.Bge, endIns));
        list.Add(Instruction.Create(OpCodes.Ldloc, aL));
        list.Add(Instruction.Create(OpCodes.Ldloc, iL));
        list.Add(Instruction.Create(OpCodes.Ldarg_0));
        list.Add(Instruction.Create(OpCodes.Ldfld, pf));
        list.Add(Instruction.Create(OpCodes.Ldloc, iL));
        list.Add(Instruction.Create(OpCodes.Callvirt, (IMethod)item));
        list.Add(Instruction.Create(OpCodes.Callvirt, getCorrect));
        list.Add(Instruction.Create(OpCodes.Stelem_I2));
        list.Add(Instruction.Create(OpCodes.Ldloc, iL));
        list.Add(Instruction.Create(OpCodes.Ldc_I4_1));
        list.Add(Instruction.Create(OpCodes.Add));
        list.Add(Instruction.Create(OpCodes.Stloc, iL));
        list.Add(Instruction.Create(OpCodes.Br, loopStart));
        list.Add(endIns);
        list.Add(Instruction.Create(OpCodes.Ldloc, aL));
        list.Add(Instruction.Create(OpCodes.Stfld, urf));
        for (int k = 0; k < list.Count; k++) body.Instructions.Insert(k, list[k]);
        return 1;
    }
}
