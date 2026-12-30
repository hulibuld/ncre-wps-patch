using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NcreToolbox
{
    static class Program
    {
        private const int ATTACH_PARENT_PROCESS = -1;
        private static Assembly _cachedDnlib;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(int dwProcessId);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetStdHandle(int nStdHandle);

        [DllImport("kernel32.dll")]
        private static extern uint GetFileType(IntPtr hFile);

        [STAThread]
        static int Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += ResolveEmbeddedAssembly;

            if (args.Length > 0)
            {
                TryAttachConsole();
                return RunCli(args);
            }

            Application.ThreadException += (s, e) =>
                MessageBox.Show("操作发生异常：" + e.Exception.Message, "NCRE 工具箱", MessageBoxButtons.OK, MessageBoxIcon.Error);
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                var ex = e.ExceptionObject as Exception;
                MessageBox.Show("程序发生未处理异常：" + (ex != null ? ex.Message : "未知错误"), "NCRE 工具箱", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }

        private static Assembly ResolveEmbeddedAssembly(object sender, ResolveEventArgs e)
        {
            try
            {
                var asmName = new AssemblyName(e.Name);
                if (!string.Equals(asmName.Name, "dnlib", StringComparison.OrdinalIgnoreCase))
                    return null;

                if (_cachedDnlib != null) return _cachedDnlib;

                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("dnlib.dll"))
                {
                    if (s == null) return null;
                    using (var ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        _cachedDnlib = Assembly.Load(ms.ToArray());
                        return _cachedDnlib;
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static void TryAttachConsole()
        {
            try
            {
                if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
                IntPtr hOut = GetStdHandle(-11); // STD_OUTPUT_HANDLE
                if (hOut == IntPtr.Zero || hOut == new IntPtr(-1) || GetFileType(hOut) == 0)
                {
                    AttachConsole(ATTACH_PARENT_PROCESS);
                }
            }
            catch { }
        }

        private static int RunCli(string[] args)
        {
            try
            {
                string cmd = args[0].ToLowerInvariant();
                switch (cmd)
                {
                    case "--patch":
                    case "--patch-fixonly":
                    {
                        if (args.Length < 2) { Console.WriteLine("Usage: --patch <ncreDir_or_srcExe> [dstExe]"); return 1; }
                        PatchMode mode = (cmd == "--patch") ? PatchMode.FullScore : PatchMode.FixOnly;
                        if (Directory.Exists(args[1]))
                        {
                            var r = PatchEngine.ApplyPatchInDir(args[1], mode, Console.WriteLine);
                            PrintReport(r);
                        }
                        else
                        {
                            string dst = args.Length >= 3 ? args[2] : args[1] + ".patched.exe";
                            var r = PatchEngine.PatchAssembly(args[1], dst, mode);
                            PrintReport(r);
                        }
                        return 0;
                    }
                    case "--restore":
                    {
                        if (args.Length < 2) { Console.WriteLine("Usage: --restore <ncreDir>"); return 1; }
                        string msg;
                        bool ok = PatchEngine.RestoreBackup(args[1], out msg);
                        Console.WriteLine(msg);
                        return ok ? 0 : 1;
                    }
                    case "--detect":
                    {
                        if (args.Length < 2) { Console.WriteLine("Usage: --detect <ncreDir> [kswjjDir]"); return 1; }
                        string kswjj = args.Length >= 3 ? args[2] : AnswerFiller.AutoDetectKswjjDir(args[1]);
                        var res = BaseOpExecutor.DetectExam(args[1], kswjj);
                        Console.WriteLine(string.Format("DETECT exam={0} method={1} kswjj={2} detail={3}", res.ExamNo, res.Method, kswjj, res.Detail));
                        return res.ExamNo > 0 ? 0 : 1;
                    }
                    case "--fill":
                    {
                        if (args.Length < 3) { Console.WriteLine("Usage: --fill <ncreDir> <examNo> [kswjjDir]"); return 1; }
                        int examNo = int.Parse(args[2]);
                        string kswjj = args.Length >= 4 ? args[3] : AnswerFiller.AutoDetectKswjjDir(args[1]);
                        foreach (var line in AnswerFiller.FillExamAnswers(args[1], examNo, kswjj, new FillOptions()))
                            Console.WriteLine(line);
                        return 0;
                    }
                    case "--extract-nrbf":
                    {
                        if (args.Length < 3) { Console.WriteLine("Usage: --extract-nrbf <resourFile> <outDir>"); return 1; }
                        Directory.CreateDirectory(args[2]);
                        var items = NrbfExtractor.ExtractFromFile(args[1]);
                        foreach (var it in items)
                        {
                            string p = Path.Combine(args[2], it.FileName);
                            File.WriteAllBytes(p, it.Data);
                            Console.WriteLine("Extracted: " + it.FileName + " (" + it.Data.Length + " B) <- " + it.OriginalPath);
                        }
                        return 0;
                    }
                    case "--exec-base":
                    {
                        if (args.Length < 3) { Console.WriteLine("Usage: --exec-base <ABase1.xml> <kswjjDir>"); return 1; }
                        foreach (var line in BaseOpExecutor.ExecuteBaseXml(args[1], args[2]))
                            Console.WriteLine(line);
                        return 0;
                    }
                    default:
                        Console.WriteLine("Commands: --patch | --patch-fixonly | --restore | --detect | --fill | --extract-nrbf | --exec-base");
                        return 1;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("FATAL: " + ex.GetType().FullName + ": " + ex.Message);
                return 2;
            }
        }

        private static void PrintReport(PatchReport r)
        {
            Console.WriteLine(string.Format(
                "RESULT float={0} int={1} addr={2} chapter={3} writeerror={4} ph_fix={5} ph_fixo={6} xml={7} -> {8}",
                r.ScoreFloatReads, r.ScoreIntReads, r.ScoreAddrReads, r.ChapterResultPatched,
                r.WriteErrorNoop, r.PathHelperFixCalls, r.PathHelperFixOCalls, r.EmptyXmlFixed, r.TargetPath));
        }
    }
}
