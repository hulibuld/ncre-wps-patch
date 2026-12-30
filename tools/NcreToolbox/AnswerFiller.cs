using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace NcreToolbox
{
    public class FillOptions
    {
        public bool FillBase = true;
        public bool FillWord = true;
        public bool FillExcel = true;
        public bool FillPpt = true;
        public bool FillInternet = true;
    }

    public class ChoiceItem
    {
        public int No;
        public string Answer;
        public string Title;
        public string Desc;
    }

    public static class AnswerFiller
    {
        private static string TryGetLocalDriveRoot(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try
            {
                string trimmed = path.Trim();
                if (trimmed.StartsWith("\\\\")) return null;
                if (trimmed.Length >= 2 && char.IsLetter(trimmed[0]) && trimmed[1] == ':')
                    return trimmed.Substring(0, 2).ToUpperInvariant() + "\\";
                string full = Path.GetFullPath(trimmed);
                string root = Path.GetPathRoot(full);
                if (!string.IsNullOrEmpty(root) && root.Length >= 2 && char.IsLetter(root[0]) && root[1] == ':')
                    return root.Substring(0, 2).ToUpperInvariant() + "\\";
            }
            catch { }
            return null;
        }

        // Auto-detects the most recently active candidate directory (14600001 vs Temp vs other subdirs).
        // Prioritizes ncreDir's drive letter (matching NCREOneProject's StartupPath.Substring(0,2) behavior),
        // then falls back to C:\ncre_kswjj and other ready fixed drives.
        public static string AutoDetectKswjjDir(string ncreDir = null)
        {
            string preferredDrive = TryGetLocalDriveRoot(ncreDir);
            var candidateRoots = new List<string>();
            if (!string.IsNullOrEmpty(preferredDrive))
                candidateRoots.Add(Path.Combine(preferredDrive, "ncre_kswjj"));
            candidateRoots.Add(@"C:\ncre_kswjj");

            try
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    if (d.IsReady && d.DriveType == DriveType.Fixed)
                        candidateRoots.Add(Path.Combine(d.RootDirectory.FullName, "ncre_kswjj"));
                }
            }
            catch { }

            string fallbackDir = !string.IsNullOrEmpty(preferredDrive)
                ? Path.Combine(preferredDrive, "ncre_kswjj", "14600001")
                : @"C:\ncre_kswjj\14600001";

            // First prefer active subdirs on ncreDir's own drive so another drive's Temp does not override it
            if (!string.IsNullOrEmpty(preferredDrive))
            {
                string prefRoot = Path.Combine(preferredDrive, "ncre_kswjj");
                string prefBest = FindNewestSubdir(prefRoot);
                if (!string.IsNullOrEmpty(prefBest)) return prefBest;
            }

            string bestDir = fallbackDir;
            DateTime bestTime = DateTime.MinValue;

            foreach (string baseRoot in candidateRoots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(baseRoot)) continue;
                try
                {
                    foreach (string sub in Directory.GetDirectories(baseRoot))
                    {
                        try
                        {
                            DateTime latest = GetTreeLatestWriteUtc(sub);
                            if (latest > bestTime)
                            {
                                bestTime = latest;
                                bestDir = sub;
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return bestDir;
        }

        private static string FindNewestSubdir(string baseRoot)
        {
            if (!Directory.Exists(baseRoot)) return null;
            string bestDir = null;
            DateTime bestTime = DateTime.MinValue;
            try
            {
                foreach (string sub in Directory.GetDirectories(baseRoot))
                {
                    try
                    {
                        DateTime latest = GetTreeLatestWriteUtc(sub);
                        if (latest > bestTime)
                        {
                            bestTime = latest;
                            bestDir = sub;
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return bestDir;
        }

        private static DateTime GetTreeLatestWriteUtc(string dir)
        {
            DateTime latest = DateTime.MinValue;
            try { latest = Directory.GetLastWriteTimeUtc(dir); } catch { }
            try
            {
                foreach (string f in Directory.GetFiles(dir))
                {
                    try
                    {
                        DateTime ft = File.GetLastWriteTimeUtc(f);
                        if (ft > latest) latest = ft;
                    }
                    catch { }
                }
            }
            catch { }
            try
            {
                foreach (string child in Directory.GetDirectories(dir))
                {
                    DateTime ct = GetTreeLatestWriteUtc(child);
                    if (ct > latest) latest = ct;
                }
            }
            catch { }
            return latest;
        }

        public static List<string> FillExamAnswers(string ncreDir, int examNo, string kswjjDir, FillOptions opts)
        {
            var logs = new List<string>();
            if (examNo < 1 || examNo > 25)
            {
                logs.Add("[ERR] 套题号必须在 1~25 之间。");
                return logs;
            }
            try
            {
                Directory.CreateDirectory(kswjjDir);
            }
            catch (Exception ex)
            {
                logs.Add("[ERR] 无法创建或访问练习目录 (" + kswjjDir + "): " + ex.Message);
                return logs;
            }

            string id3 = examNo.ToString("D3");
            logs.Add("=== 开始提取第 " + examNo + " 套标准参考样本到: " + kswjjDir + " ===");

            // 1. 基本操作 (Exam001..019 via ABase1.xml)
            if (opts.FillBase)
            {
                string baseXml = Path.Combine(ncreDir, "XmlScorePoint", "Exam" + id3, "ABase1.xml");
                if (File.Exists(baseXml))
                {
                    logs.AddRange(BaseOpExecutor.ExecuteBaseXml(baseXml, kswjjDir));
                }
                else
                {
                    logs.Add("[SKIP] 第 " + examNo + " 套无 ABase1.xml（Exam020~025 为单项练习）");
                }
            }

            // 2. Word / Excel / PPT / Internet from Resour/*Ans/
            string resourDir = Path.Combine(ncreDir, "Resour");
            if (opts.FillWord)
                ExtractCategory(resourDir, "WPW" + id3 + "Ans", "WPS文字", kswjjDir, false, logs);
            if (opts.FillExcel)
                ExtractCategory(resourDir, "WPE" + id3 + "Ans", "WPS表格", kswjjDir, false, logs);
            if (opts.FillPpt)
                ExtractCategory(resourDir, "WPP" + id3 + "Ans", "WPS演示", kswjjDir, false, logs);
            if (opts.FillInternet)
            {
                string directWpi = "WPI" + id3 + "Ans";
                if (Directory.Exists(Path.Combine(resourDir, directWpi)))
                {
                    ExtractCategory(resourDir, directWpi, "上网/邮件素材", kswjjDir, true, logs);
                }
                else if (examNo >= 11 && examNo <= 19)
                {
                    string mappedWpi = "WPI" + (((examNo - 1) % 10) + 1).ToString("D3") + "Ans";
                    if (Directory.Exists(Path.Combine(resourDir, mappedWpi)))
                    {
                        logs.Add("[INFO] 第 " + examNo + " 套无独立 WPI 目录，按套题映射尝试 " + mappedWpi + "（请核对题目要求）");
                        ExtractCategory(resourDir, mappedWpi, "上网/邮件素材", kswjjDir, true, logs);
                    }
                    else
                    {
                        logs.Add("[SKIP] 未找到对应的上网/邮件素材目录。");
                    }
                }
                else
                {
                    logs.Add("[SKIP] 第 " + examNo + " 套无上网/邮件素材（Exam020~025 为单项练习）");
                }
            }

            logs.Add("=== 参考样本提取完成（不自动交卷，可在练习目录内自行对照或修改） ===");
            return logs;
        }

        private static void ExtractCategory(string resourDir, string subFolder, string label, string dstDir, bool stripAttachExt, List<string> logs)
        {
            string ansDir = Path.Combine(resourDir, subFolder);
            if (!Directory.Exists(ansDir))
            {
                logs.Add("[SKIP] " + label + " 未找到目录: " + subFolder);
                return;
            }

            var writtenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int written = 0;
            foreach (string file in Directory.GetFiles(ansDir))
            {
                try
                {
                    var items = NrbfExtractor.ExtractFromFile(file);
                    foreach (var it in items)
                    {
                        // Skip Office temp lock files like ~$ys.pptx
                        if (it.FileName.StartsWith("~$")) continue;

                        string targetName = it.FileName;
                        if (stripAttachExt && targetName.EndsWith(".attach", StringComparison.OrdinalIgnoreCase))
                        {
                            string stripped = targetName.Substring(0, targetName.Length - 7);
                            if (!string.IsNullOrEmpty(stripped))
                            {
                                logs.Add("[INFO] " + label + " 自动去除附件后缀: " + targetName + " -> " + stripped);
                                targetName = stripped;
                            }
                        }

                        if (!writtenNames.Add(targetName))
                        {
                            logs.Add("[SKIP] " + label + " 跳过重复同名文件: " + targetName);
                            continue;
                        }

                        string outPath = Path.Combine(dstDir, targetName);
                        try
                        {
                            BaseOpExecutor.ClearReadOnly(outPath);
                            File.WriteAllBytes(outPath, it.Data);
                            logs.Add("[OK] " + label + " -> " + targetName + " (" + it.Data.Length + " B)");
                            written++;
                        }
                        catch (IOException ioEx)
                        {
                            logs.Add("[WARN] " + label + " 写入被占用 (" + targetName + ")，请先关闭 WPS 后重试！详情: " + ioEx.Message);
                        }
                        catch (UnauthorizedAccessException uaEx)
                        {
                            logs.Add("[WARN] " + label + " 无写入权限 (" + targetName + "): " + uaEx.Message);
                        }
                    }
                }
                catch (Exception ex)
                {
                    logs.Add("[WARN] " + label + " 解包失败 (" + Path.GetFileName(file) + "): " + ex.Message);
                }
            }
            if (written == 0)
                logs.Add("[WARN] " + label + " 未写入任何新文件。");
        }

        public static List<string> ListChoiceFiles(string ncreDir)
        {
            try
            {
                string dir = Path.Combine(ncreDir, "UserData", "ChooseFile");
                if (!Directory.Exists(dir)) return new List<string>();
                return Directory.GetFiles(dir, "MS*.xml")
                    .Select(Path.GetFileName)
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch
            {
                return new List<string>();
            }
        }

        public static List<ChoiceItem> LoadChoiceAnswers(string ncreDir, string fileName)
        {
            var list = new List<ChoiceItem>();
            string path = Path.Combine(ncreDir, "UserData", "ChooseFile", fileName);
            if (!File.Exists(path)) return list;

            var doc = XDocument.Load(path);
            foreach (var q in doc.Descendants("ChooseQuestion"))
            {
                int no = 0;
                int.TryParse((string)q.Element("QuestionNO") ?? "0", out no);
                int code = 0;
                int.TryParse((string)q.Element("Correct_option") ?? "0", out code);
                string ans = (code >= 65 && code <= 90) ? ((char)code).ToString() : code.ToString();
                string title = ((string)q.Element("QuestionTitle") ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                string desc = ((string)q.Element("Option_Description") ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                list.Add(new ChoiceItem { No = no, Answer = ans, Title = title, Desc = desc });
            }
            return list;
        }
    }
}
