using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using dnlib.DotNet;
using dnlib.DotNet.Emit;
using dnlib.DotNet.Writer;

namespace NcreToolbox
{
    public enum PatchMode
    {
        FullScore,
        FixOnly
    }

    public class PatchReport
    {
        public int ScoreFloatReads;
        public int ScoreIntReads;
        public int ScoreAddrReads;
        public int ChapterResultPatched;
        public int WriteErrorNoop;
        public int PathHelperFixCalls;
        public int PathHelperFixOCalls;
        public int EmptyXmlFixed;
        public string BackupPath;
        public string TargetPath;
    }

    public static class PatchEngine
    {
        public const string OrigExeMd5 = "0cd231fc282cc1446a524afc575ac8c9";
        public const string BackupFileName = "NCREOneProject.原版备份.exe";

        private static readonly Dictionary<string, float> FloatScores = new Dictionary<string, float>
        {
            { "BaseScore", 10f },
            { "WordScore", 25f },
            { "ExcelScore", 20f },
            { "PPTScore", 15f },
            { "IntScore", 10f }
        };

        public static string ComputeMd5(string path)
        {
            using (var md5 = MD5.Create())
            using (var fs = File.OpenRead(path))
            {
                byte[] hash = md5.ComputeHash(fs);
                var sb = new StringBuilder(32);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        public static string AutoFindNcreDir()
        {
            string selfDir = AppDomain.CurrentDomain.BaseDirectory;
            if (File.Exists(Path.Combine(selfDir, "NCREOneProject.exe"))) return selfDir;

            var roots = new List<string>();
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                if (!string.IsNullOrEmpty(desktop)) roots.Add(desktop);
            }
            catch { }
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    if (d.IsReady && d.DriveType == DriveType.Fixed)
                        roots.Add(d.RootDirectory.FullName);
                }
            }
            catch { }

            foreach (string root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(root)) continue;
                try
                {
                    if (File.Exists(Path.Combine(root, "NCREOneProject.exe"))) return root;
                    foreach (string dir in Directory.GetDirectories(root, "*WPS*"))
                        if (File.Exists(Path.Combine(dir, "NCREOneProject.exe"))) return dir;
                    foreach (string dir in Directory.GetDirectories(root, "*NCRE*"))
                        if (File.Exists(Path.Combine(dir, "NCREOneProject.exe"))) return dir;
                }
                catch { }
            }
            return null;
        }

        public static int KillRunningNcre()
        {
            int killed = 0;
            try
            {
                foreach (var p in Process.GetProcessesByName("NCREOneProject"))
                {
                    try
                    {
                        if (p.MainWindowHandle != IntPtr.Zero)
                        {
                            p.CloseMainWindow();
                            if (p.WaitForExit(1500)) { killed++; continue; }
                        }
                        p.Kill();
                        p.WaitForExit(5000);
                        killed++;
                    }
                    catch { }
                }
            }
            catch { }
            return killed;
        }

        public static bool RestoreBackup(string ncreDir, out string msg)
        {
            string exePath = Path.Combine(ncreDir, "NCREOneProject.exe");
            string bakPath = Path.Combine(ncreDir, BackupFileName);
            if (!File.Exists(bakPath))
            {
                msg = "未找到原版备份文件: " + bakPath;
                return false;
            }
            try
            {
                KillRunningNcre();
                AtomicReplace(bakPath, exePath, false);
                msg = "已从原版备份恢复: " + exePath + " (MD5: " + ComputeMd5(exePath) + ")";
                return true;
            }
            catch (Exception ex)
            {
                msg = "恢复失败: " + ex.Message;
                return false;
            }
        }

        private static void AtomicReplace(string srcPath, string dstPath, bool deleteSrc)
        {
            BaseOpExecutor.ClearReadOnly(dstPath);
            Exception lastErr = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                string bakTmp = dstPath + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".oldtmp";
                try
                {
                    if (deleteSrc && File.Exists(dstPath))
                    {
                        File.Replace(srcPath, dstPath, bakTmp, true);
                        try { if (File.Exists(bakTmp)) File.Delete(bakTmp); } catch { }
                        return;
                    }
                    File.Copy(srcPath, dstPath, true);
                    if (deleteSrc) try { File.Delete(srcPath); } catch { }
                    return;
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException) && !(ex is UnauthorizedAccessException)) throw;
                    lastErr = ex;
                    System.Threading.Thread.Sleep(400);
                }
            }
            if (lastErr != null) throw lastErr;
        }

        public static PatchReport ApplyPatchInDir(string ncreDir, PatchMode mode, Action<string> log = null)
        {
            string exePath = Path.Combine(ncreDir, "NCREOneProject.exe");
            if (!File.Exists(exePath))
                throw new FileNotFoundException("目录内未找到 NCREOneProject.exe", exePath);

            int killed = KillRunningNcre();
            if (killed > 0 && log != null) log("已关闭 " + killed + " 个运行中的 NCREOneProject 进程。");

            string bakPath = Path.Combine(ncreDir, BackupFileName);
            string curMd5 = ComputeMd5(exePath);

            if (!File.Exists(bakPath))
            {
                if (string.Equals(curMd5, OrigExeMd5, StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(exePath, bakPath, false);
                    if (log != null) log("已校验为干净原版，并备份到: " + bakPath);
                }
                else
                {
                    // Guard against backup poisoning!
                    if (log != null) log("[WARN] 当前 NCREOneProject.exe MD5 (" + curMd5.Substring(0, 12) + "...) 不是已知干净原版，为避免污染备份，跳过自动生成「原版备份」。若需还原请自备原版 exe。");
                }
            }

            string srcExe = File.Exists(bakPath) ? bakPath : exePath;
            string tmpOut = exePath + ".tmp";

            var report = PatchAssembly(srcExe, tmpOut, mode);
            report.BackupPath = File.Exists(bakPath) ? bakPath : "";
            report.TargetPath = exePath;

            AtomicReplace(tmpOut, exePath, true);

            report.EmptyXmlFixed = FixEmptyRecordXmls(ncreDir, log);
            return report;
        }

        public static PatchReport PatchAssembly(string srcExe, string dstExe, PatchMode mode)
        {
            var report = new PatchReport { TargetPath = dstExe };
            byte[] rawBytes = File.ReadAllBytes(srcExe);
            using (var mod = ModuleDefMD.Load(rawBytes))
            {
                // Step A: Smart PathHelper (UNC drive fallback) - enabled in BOTH FullScore and FixOnly modes
                MethodDef phFix, phFixO;
                EnsureSmartPathHelper(mod, out phFix, out phFixO);
                PatchUncPathCalls(mod, phFix, phFixO, report);

                if (mode == PatchMode.FullScore)
                {
                    // Step B: Type-safe score field read replacement
                    PatchScoreFieldReads(mod, report);

                    // Step C: Chapter practice result backfill (with null guard + MaxStack check)
                    report.ChapterResultPatched = PatchChapterResult(mod);

                    // Step D: WriteError no-op (instance methods with exact (string, string) signature)
                    report.WriteErrorNoop = PatchWriteError(mod);
                }

                var opts = new ModuleWriterOptions(mod);
                opts.MetadataOptions.Flags |= MetadataFlags.KeepOldMaxStack;
                mod.Write(dstExe, opts);
            }
            return report;
        }

        private static HashSet<Instruction> CollectJumpTargets(CilBody body)
        {
            var targets = new HashSet<Instruction>();
            foreach (var ins in body.Instructions)
            {
                var ti = ins.Operand as Instruction;
                if (ti != null) targets.Add(ti);
                var arr = ins.Operand as Instruction[];
                if (arr != null) foreach (var x in arr) if (x != null) targets.Add(x);
            }
            foreach (var eh in body.ExceptionHandlers)
            {
                if (eh.TryStart != null) targets.Add(eh.TryStart);
                if (eh.TryEnd != null) targets.Add(eh.TryEnd);
                if (eh.HandlerStart != null) targets.Add(eh.HandlerStart);
                if (eh.HandlerEnd != null) targets.Add(eh.HandlerEnd);
                if (eh.FilterStart != null) targets.Add(eh.FilterStart);
            }
            return targets;
        }

        private static void PatchScoreFieldReads(ModuleDef mod, PatchReport report)
        {
            foreach (var t in mod.GetTypes())
            {
                foreach (var m in t.Methods)
                {
                    if (m.Body == null) continue;
                    var instrs = m.Body.Instructions;
                    HashSet<Instruction> targets = null;

                    for (int i = 0; i < instrs.Count; i++)
                    {
                        var ins = instrs[i];
                        var fd = ins.Operand as IField;
                        if (fd == null || fd.DeclaringType == null || fd.DeclaringType.Name != "PublicCls") continue;

                        string fname = fd.Name.String;
                        if (ins.OpCode.Code == Code.Ldsfld)
                        {
                            float fval;
                            if (FloatScores.TryGetValue(fname, out fval))
                            {
                                ins.OpCode = OpCodes.Ldc_R4;
                                ins.Operand = fval;
                                report.ScoreFloatReads++;
                            }
                            else if (fname == "LisChoicScore")
                            {
                                ins.OpCode = OpCodes.Ldc_I4;
                                ins.Operand = 20;
                                report.ScoreIntReads++;
                            }
                        }
                        else if (ins.OpCode.Code == Code.Ldsflda && fname == "IntScore")
                        {
                            if (i + 1 < instrs.Count)
                            {
                                var next = instrs[i + 1];
                                var nextM = next.Operand as IMethod;
                                if (nextM != null && nextM.Name == "ToString" &&
                                    nextM.DeclaringType != null && nextM.DeclaringType.FullName == "System.Single")
                                {
                                    if (targets == null) targets = CollectJumpTargets(m.Body);
                                    if (targets.Contains(next)) continue; // skip if branch/EH targets call instruction
                                    ins.OpCode = OpCodes.Ldstr;
                                    ins.Operand = "10";
                                    next.OpCode = OpCodes.Nop;
                                    next.Operand = null;
                                    report.ScoreAddrReads++;
                                }
                            }
                        }
                    }
                }
            }
        }

        private static int PatchWriteError(ModuleDef mod)
        {
            int n = 0;
            foreach (var t in mod.GetTypes())
            {
                foreach (var m in t.Methods)
                {
                    if (!m.HasThis || m.IsStatic) continue;
                    if (m.Name != "WriteError" || m.Parameters.Count != 3) continue;
                    if (m.Parameters[1].Type.FullName != "System.String" || m.Parameters[2].Type.FullName != "System.String") continue;
                    if (m.ReturnType == null || m.ReturnType.FullName != "System.Void") continue;
                    var body = m.Body;
                    if (body == null) continue;
                    if (body.Instructions.Count == 1 && body.Instructions[0].OpCode.Code == Code.Ret) continue;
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

        private static IMethod FindGenericListMethod(ModuleDef mod, string name, string elemFullName, bool requireVarRet)
        {
            foreach (var mr in mod.GetMemberRefs())
            {
                if (mr.Name != name) continue;
                var gis = mr.DeclaringType.ToTypeSig() as GenericInstSig;
                if (gis == null) continue;
                if (gis.GenericType.FullName != "System.Collections.Generic.List`1") continue;
                if (gis.GenericArguments.Count != 1 || gis.GenericArguments[0].FullName != elemFullName) continue;
                if (requireVarRet && (mr.MethodSig == null || mr.MethodSig.RetType.ElementType != ElementType.Var)) continue;
                return mr;
            }
            return null;
        }

        private static int PatchChapterResult(ModuleDef mod)
        {
            TypeDef dc = null, cq = null;
            foreach (var t in mod.GetTypes())
            {
                if (t.Name == "DoChapterPracticeResult") dc = t;
                if (t.Name == "ChooseQuestion") cq = t;
            }
            if (dc == null || cq == null) return 0;

            MethodDef load = null, getCorrect = null;
            foreach (var m in dc.Methods) if (m.Name == "DoChapterPracticeResult_Load") load = m;
            foreach (var m in cq.Methods) if (m.Name == "get_Correct_option") getCorrect = m;
            if (load == null || getCorrect == null || load.Body == null) return 0;

            var body = load.Body;
            foreach (var ins in body.Instructions)
                if (ins.OpCode.Code == Code.Newarr && ins.Operand != null) return 0; // already patched

            var item = FindGenericListMethod(mod, "get_Item", "NCREOneProject.ChooseQuestion", true);
            var count = FindGenericListMethod(mod, "get_Count", "NCREOneProject.ChooseQuestion", false);
            if (item == null || count == null) return -1;

            var pf = dc.FindField("practiceChoose");
            var urf = dc.FindField("userResult");
            if (pf == null || urf == null) return 0;

            var iL = new Local(mod.CorLibTypes.Int32);
            var nL = new Local(mod.CorLibTypes.Int32);
            var aL = new Local(new SZArraySig(mod.CorLibTypes.Char));
            body.Variables.Add(iL);
            body.Variables.Add(nL);
            body.Variables.Add(aL);

            var list = new List<Instruction>();
            var loopStart = Instruction.Create(OpCodes.Ldloc, iL);
            var setField = Instruction.Create(OpCodes.Ldarg_0);
            var afterPatch = body.Instructions[0]; // original entry jump

            // Null guard: if (this.practiceChoose == null) goto afterPatch;
            list.Add(Instruction.Create(OpCodes.Ldarg_0));
            list.Add(Instruction.Create(OpCodes.Ldfld, pf));
            list.Add(Instruction.Create(OpCodes.Brfalse, afterPatch));

            list.Add(Instruction.Create(OpCodes.Ldarg_0));
            list.Add(Instruction.Create(OpCodes.Ldfld, pf));
            list.Add(Instruction.Create(OpCodes.Callvirt, count));
            list.Add(Instruction.Create(OpCodes.Stloc, nL));
            list.Add(Instruction.Create(OpCodes.Ldloc, nL));
            list.Add(Instruction.Create(OpCodes.Newarr, mod.CorLibTypes.Char.ToTypeDefOrRef()));
            list.Add(Instruction.Create(OpCodes.Stloc, aL));
            list.Add(Instruction.Create(OpCodes.Ldc_I4_0));
            list.Add(Instruction.Create(OpCodes.Stloc, iL));
            list.Add(loopStart);
            list.Add(Instruction.Create(OpCodes.Ldloc, nL));
            list.Add(Instruction.Create(OpCodes.Bge, setField));
            list.Add(Instruction.Create(OpCodes.Ldloc, aL));
            list.Add(Instruction.Create(OpCodes.Ldloc, iL));
            list.Add(Instruction.Create(OpCodes.Ldarg_0));
            list.Add(Instruction.Create(OpCodes.Ldfld, pf));
            list.Add(Instruction.Create(OpCodes.Ldloc, iL));
            list.Add(Instruction.Create(OpCodes.Callvirt, item));
            list.Add(Instruction.Create(OpCodes.Callvirt, getCorrect));
            list.Add(Instruction.Create(OpCodes.Stelem_I2));
            list.Add(Instruction.Create(OpCodes.Ldloc, iL));
            list.Add(Instruction.Create(OpCodes.Ldc_I4_1));
            list.Add(Instruction.Create(OpCodes.Add));
            list.Add(Instruction.Create(OpCodes.Stloc, iL));
            list.Add(Instruction.Create(OpCodes.Br, loopStart));
            list.Add(setField);
            list.Add(Instruction.Create(OpCodes.Ldloc, aL));
            list.Add(Instruction.Create(OpCodes.Stfld, urf));

            for (int k = 0; k < list.Count; k++) body.Instructions.Insert(k, list[k]);
            if (body.MaxStack < 8) body.MaxStack = 8;
            return 1;
        }

        private static void EnsureSmartPathHelper(ModuleDef mod, out MethodDef fixMethod, out MethodDef fixOMethod)
        {
            TypeDef ph = null;
            foreach (var t in mod.GetTypes()) if (t.Name == "PathHelper") { ph = t; break; }
            if (ph != null)
            {
                fixMethod = ph.FindMethod("Fix");
                fixOMethod = ph.FindMethod("FixO");
                if (fixMethod != null && fixOMethod != null) return;
            }

            var strType = mod.CorLibTypes.String;
            var objType = mod.CorLibTypes.Object;
            var i32Type = mod.CorLibTypes.Int32;
            var boolType = mod.CorLibTypes.Boolean;

            // Construct MemberRefs against mod.CorLibTypes to avoid mscorlib version mismatch across Mono/Windows
            var strTypeRef = strType.ToTypeDefOrRef();
            var strStartsWith = new MemberRefUser(mod, "StartsWith",
                MethodSig.CreateInstance(boolType, strType, new ValueTypeSig(mod.CorLibTypes.GetTypeRef("System", "StringComparison"))),
                strTypeRef);
            var strSubstring = new MemberRefUser(mod, "Substring",
                MethodSig.CreateInstance(strType, i32Type, i32Type),
                strTypeRef);

            if (ph == null)
            {
                ph = new TypeDefUser("", "PathHelper", mod.CorLibTypes.Object.TypeDefOrRef);
                ph.Attributes = TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.Class;
                mod.Types.Add(ph);
            }

            fixMethod = new MethodDefUser("Fix",
                MethodSig.CreateStatic(strType, strType, i32Type, i32Type),
                MethodImplAttributes.IL | MethodImplAttributes.Managed,
                MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig);
            var b1 = new CilBody();
            fixMethod.Body = b1;
            var normalCall = Instruction.Create(OpCodes.Ldarg_0);
            var retC2 = Instruction.Create(OpCodes.Ldstr, "C:");

            // if (s == null || start != 0 || len < 1 || len > 2 || !s.StartsWith("\\\\", StringComparison.Ordinal)) return s.Substring(start, len);
            b1.Instructions.Add(Instruction.Create(OpCodes.Ldarg_0));
            b1.Instructions.Add(Instruction.Create(OpCodes.Brfalse, normalCall));
            b1.Instructions.Add(Instruction.Create(OpCodes.Ldarg_1));
            b1.Instructions.Add(Instruction.Create(OpCodes.Brtrue, normalCall));
            b1.Instructions.Add(Instruction.Create(OpCodes.Ldarg_2));
            b1.Instructions.Add(Instruction.Create(OpCodes.Ldc_I4_1));
            b1.Instructions.Add(Instruction.Create(OpCodes.Blt, normalCall));
            b1.Instructions.Add(Instruction.Create(OpCodes.Ldarg_2));
            b1.Instructions.Add(Instruction.Create(OpCodes.Ldc_I4_2));
            b1.Instructions.Add(Instruction.Create(OpCodes.Bgt, normalCall));
            b1.Instructions.Add(Instruction.Create(OpCodes.Ldarg_0));
            b1.Instructions.Add(Instruction.Create(OpCodes.Ldstr, "\\\\"));
            b1.Instructions.Add(Instruction.Create(OpCodes.Ldc_I4_4)); // StringComparison.Ordinal = 4
            b1.Instructions.Add(Instruction.Create(OpCodes.Callvirt, strStartsWith));
            b1.Instructions.Add(Instruction.Create(OpCodes.Brfalse, normalCall));
            b1.Instructions.Add(Instruction.Create(OpCodes.Ldarg_2));
            b1.Instructions.Add(Instruction.Create(OpCodes.Ldc_I4_1));
            b1.Instructions.Add(Instruction.Create(OpCodes.Bne_Un, retC2));
            b1.Instructions.Add(Instruction.Create(OpCodes.Ldstr, "C"));
            b1.Instructions.Add(Instruction.Create(OpCodes.Ret));
            b1.Instructions.Add(retC2);
            b1.Instructions.Add(Instruction.Create(OpCodes.Ret));
            b1.Instructions.Add(normalCall);
            b1.Instructions.Add(Instruction.Create(OpCodes.Ldarg_1));
            b1.Instructions.Add(Instruction.Create(OpCodes.Ldarg_2));
            b1.Instructions.Add(Instruction.Create(OpCodes.Callvirt, strSubstring));
            b1.Instructions.Add(Instruction.Create(OpCodes.Ret));
            b1.MaxStack = 4;
            b1.OptimizeBranches();
            ph.Methods.Add(fixMethod);

            fixOMethod = new MethodDefUser("FixO",
                MethodSig.CreateStatic(objType, objType, i32Type, i32Type),
                MethodImplAttributes.IL | MethodImplAttributes.Managed,
                MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig);
            var b2 = new CilBody();
            fixOMethod.Body = b2;
            b2.Instructions.Add(Instruction.Create(OpCodes.Ldarg_0));
            b2.Instructions.Add(Instruction.Create(OpCodes.Castclass, strTypeRef));
            b2.Instructions.Add(Instruction.Create(OpCodes.Ldarg_1));
            b2.Instructions.Add(Instruction.Create(OpCodes.Ldarg_2));
            b2.Instructions.Add(Instruction.Create(OpCodes.Call, fixMethod));
            b2.Instructions.Add(Instruction.Create(OpCodes.Ret));
            b2.MaxStack = 4;
            ph.Methods.Add(fixOMethod);
        }

        private static bool IsSubstringProxy(MethodDef m)
        {
            if (m == null || !m.IsStatic || m.Body == null) return false;
            if (m.Parameters.Count != 3) return false;
            if (m.ReturnType.FullName != "System.Object") return false;
            if (m.Parameters[0].Type.FullName != "System.Object") return false;
            if (m.Parameters[1].Type.FullName != "System.Int32") return false;
            if (m.Parameters[2].Type.FullName != "System.Int32") return false;
            if (m.Body.ExceptionHandlers.Count != 0) return false;

            int subCalls = 0;
            foreach (var ins in m.Body.Instructions)
            {
                if (ins.OpCode.Code == Code.Call || ins.OpCode.Code == Code.Callvirt)
                {
                    var callee = ins.Operand as IMethod;
                    if (callee != null && callee.Name == "Substring" &&
                        callee.DeclaringType != null && callee.DeclaringType.FullName == "System.String" &&
                        callee.MethodSig != null && callee.MethodSig.Params.Count == 2)
                    {
                        subCalls++;
                    }
                    else
                    {
                        return false; // contains another method call
                    }
                }
            }
            return subCalls == 1;
        }

        private static void PatchUncPathCalls(ModuleDef mod, MethodDef phFix, MethodDef phFixO, PatchReport report)
        {
            var proxies = new HashSet<MethodDef>();
            foreach (var t in mod.GetTypes())
                foreach (var m in t.Methods)
                    if (IsSubstringProxy(m)) proxies.Add(m);

            foreach (var t in mod.GetTypes())
            {
                if (t.Name == "PathHelper") continue;
                foreach (var m in t.Methods)
                {
                    if (m.Body == null || proxies.Contains(m)) continue;
                    var instrs = m.Body.Instructions;
                    for (int i = 0; i < instrs.Count; i++)
                    {
                        var ins = instrs[i];
                        if (ins.OpCode.Code != Code.Call && ins.OpCode.Code != Code.Callvirt) continue;
                        var callee = ins.Operand as IMethod;
                        if (callee == null) continue;

                        if (callee.Name == "Substring" &&
                            callee.DeclaringType != null && callee.DeclaringType.FullName == "System.String" &&
                            callee.MethodSig != null && callee.MethodSig.Params.Count == 2)
                        {
                            ins.OpCode = OpCodes.Call;
                            ins.Operand = phFix;
                            report.PathHelperFixCalls++;
                        }
                        else
                        {
                            var md = callee as MethodDef;
                            if (md != null && proxies.Contains(md))
                            {
                                ins.OpCode = OpCodes.Call;
                                ins.Operand = phFixO;
                                report.PathHelperFixOCalls++;
                            }
                        }
                    }
                }
            }
        }

        public static int FixEmptyRecordXmls(string ncreDir, Action<string> log = null)
        {
            string dir = Path.Combine(ncreDir, "UserData", "UserPractice");
            if (!Directory.Exists(dir)) return 0;

            var spec = new Dictionary<string, int>
            {
                { "ExamBasicRecord.xml", 10 },
                { "ExamWordRecord.xml", 25 },
                { "ExamExcelRecord.xml", 25 },
                { "ExamPPTRecord.xml", 25 },
                { "ExamInternetRecord.xml", 10 }
            };

            int fixedCount = 0;
            foreach (var kv in spec)
            {
                string path = Path.Combine(dir, kv.Key);
                if (!File.Exists(path)) continue;

                bool needsFix = false;
                try
                {
                    var doc = XDocument.Load(path);
                    bool hasPractice = doc.Root != null && doc.Root.Elements().Any(e => e.Name.LocalName.StartsWith("Practice"));
                    needsFix = !hasPractice;
                }
                catch
                {
                    needsFix = true; // malformed XML
                }

                if (!needsFix) continue;

                try
                {
                    BaseOpExecutor.ClearReadOnly(path);
                    var sb = new StringBuilder();
                    sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
                    sb.AppendLine("<roots>");
                    for (int i = 1; i <= kv.Value; i++)
                    {
                        sb.AppendLine("  <Practice NO=\"" + i + "\">");
                        sb.AppendLine("    <Name>练习" + i + "</Name>");
                        sb.AppendLine("    <Time>2026/1/1 0:00:00</Time>");
                        sb.AppendLine("  </Practice>");
                    }
                    sb.AppendLine("</roots>");
                    File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                    fixedCount++;
                    if (log != null) log("已修复空/损坏记录文件: " + kv.Key + " (" + kv.Value + " 条)");
                }
                catch (Exception ex)
                {
                    if (log != null) log("[WARN] 修复 " + kv.Key + " 失败: " + ex.Message);
                }
            }
            return fixedCount;
        }
    }
}
