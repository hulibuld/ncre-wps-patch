using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Xml.Linq;

namespace NcreToolbox
{
    public class DetectResult
    {
        public int ExamNo;
        public string Method;
        public string Detail;
    }

    public static class BaseOpExecutor
    {
        private sealed class QueFingerprint
        {
            public long Size;
            public string Sha256;
        }

        private static readonly object _queCacheLock = new object();
        private static readonly Dictionary<string, Dictionary<int, List<QueFingerprint>>> _queIndexCache =
            new Dictionary<string, Dictionary<int, List<QueFingerprint>>>(StringComparer.OrdinalIgnoreCase);

        private static string CombineRel(string root, string rel)
        {
            if (string.IsNullOrWhiteSpace(rel)) return root;
            string cleaned = rel.Trim().TrimStart('\\', '/');
            if (Path.DirectorySeparatorChar != '\\')
                cleaned = cleaned.Replace('\\', Path.DirectorySeparatorChar);
            return Path.Combine(root, cleaned);
        }

        private static string Sha256Bytes(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(data);
                return BitConverter.ToString(h).Replace("-", "").ToLowerInvariant();
            }
        }

        private static bool IsSamePathIgnoreCase(string a, string b)
        {
            try
            {
                string fa = Path.GetFullPath(a).TrimEnd('\\', '/');
                string fb = Path.GetFullPath(b).TrimEnd('\\', '/');
                return string.Equals(fa, fb, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            }
        }

        private static bool IsSamePathExact(string a, string b)
        {
            try
            {
                string fa = Path.GetFullPath(a).TrimEnd('\\', '/');
                string fb = Path.GetFullPath(b).TrimEnd('\\', '/');
                return string.Equals(fa, fb, StringComparison.Ordinal);
            }
            catch
            {
                return string.Equals(a, b, StringComparison.Ordinal);
            }
        }

        private static Dictionary<int, List<QueFingerprint>> GetOrBuildQueIndex(string resourDir)
        {
            string key;
            try { key = Path.GetFullPath(resourDir).TrimEnd('\\', '/'); }
            catch { key = resourDir; }

            lock (_queCacheLock)
            {
                Dictionary<int, List<QueFingerprint>> cached;
                if (_queIndexCache.TryGetValue(key, out cached))
                    return cached;
            }

            var index = new Dictionary<int, List<QueFingerprint>>();
            string[] prefixes = { "WPW", "WPE", "WPP" };
            int totalEntries = 0;

            for (int exam = 1; exam <= 25; exam++)
            {
                var list = new List<QueFingerprint>();
                string id3 = exam.ToString("D3");
                foreach (string pfx in prefixes)
                {
                    string qDir = Path.Combine(resourDir, pfx + id3 + "Que");
                    if (!Directory.Exists(qDir)) continue;
                    foreach (string qf in Directory.GetFiles(qDir))
                    {
                        try
                        {
                            var items = NrbfExtractor.ExtractFromFile(qf);
                            foreach (var it in items)
                            {
                                if (it.FileName.StartsWith("~$")) continue;
                                string ext = Path.GetExtension(it.FileName).ToLowerInvariant();
                                if (ext != ".docx" && ext != ".xlsx" && ext != ".pptx") continue;
                                list.Add(new QueFingerprint
                                {
                                    Size = it.Data.Length,
                                    Sha256 = Sha256Bytes(it.Data)
                                });
                                totalEntries++;
                            }
                        }
                        catch { }
                    }
                }
                if (list.Count > 0) index[exam] = list;
            }

            if (totalEntries > 0)
            {
                lock (_queCacheLock)
                {
                    _queIndexCache[key] = index;
                }
            }
            return index;
        }

        // Multi-signal exam detector (supports Exam001..025 without ABase1.xml collision!
        // Uses size-first filtering + in-memory Resour/*Que fingerprint cache):
        // 1. Primary: match SHA-256 or exact size of candidate folder's wps.docx / Book.xlsx / ys.pptx against Resour/*Que.
        // 2. Fallback: score ABase1.xml path hits (warns if tied across sets like Exam001/011/013).
        public static DetectResult DetectExam(string ncreDir, string kswjjDir)
        {
            if (!Directory.Exists(kswjjDir))
                return new DetectResult { ExamNo = 0, Method = "none", Detail = "考生文件夹不存在" };

            // Collect candidate Office files (per-file try/catch so one locked file won't abort scanning)
            var candHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var candSizes = new HashSet<long>();
            try
            {
                foreach (string f in Directory.GetFiles(kswjjDir))
                {
                    try
                    {
                        string ext = Path.GetExtension(f).ToLowerInvariant();
                        string bn = Path.GetFileName(f);
                        if (bn.StartsWith("~$")) continue;
                        if (ext == ".docx" || ext == ".xlsx" || ext == ".pptx")
                        {
                            byte[] buf = File.ReadAllBytes(f);
                            candHashes.Add(Sha256Bytes(buf));
                            candSizes.Add(buf.Length);
                        }
                    }
                    catch { }
                }
            }
            catch { }

            string resourDir = Path.Combine(ncreDir, "Resour");
            if (Directory.Exists(resourDir) && candHashes.Count > 0)
            {
                var queIndex = GetOrBuildQueIndex(resourDir);
                int bestExactHits = 0, bestSizeHits = 0;
                var exactTied = new List<int>();
                var sizeTied = new List<int>();

                for (int exam = 1; exam <= 25; exam++)
                {
                    List<QueFingerprint> fps;
                    if (!queIndex.TryGetValue(exam, out fps)) continue;

                    int exactHits = 0, sizeHits = 0;
                    foreach (var fp in fps)
                    {
                        // Size-first check: skip hash lookup immediately if byte length does not match
                        if (!candSizes.Contains(fp.Size)) continue;
                        if (candHashes.Contains(fp.Sha256)) exactHits++;
                        else sizeHits++;
                    }

                    if (exactHits > bestExactHits) { bestExactHits = exactHits; exactTied.Clear(); exactTied.Add(exam); }
                    else if (exactHits == bestExactHits && exactHits > 0) exactTied.Add(exam);

                    if (sizeHits > bestSizeHits) { bestSizeHits = sizeHits; sizeTied.Clear(); sizeTied.Add(exam); }
                    else if (sizeHits == bestSizeHits && sizeHits > 0) sizeTied.Add(exam);
                }

                if (bestExactHits > 0 && exactTied.Count > 0)
                {
                    string detail = exactTied.Count == 1
                        ? "通过初始题目文档 SHA-256 精确匹配（命中 " + bestExactHits + " 份）"
                        : "SHA-256 并列匹配多套题（" + string.Join("/", exactTied.ConvertAll(x => x.ToString())) + "），请人工核对！";
                    return new DetectResult { ExamNo = exactTied[0], Method = exactTied.Count == 1 ? "que_sha256" : "que_sha256_tied", Detail = detail };
                }
                if (bestSizeHits > 0 && sizeTied.Count > 0)
                {
                    string detail = sizeTied.Count == 1
                        ? "通过题目文档体积近似匹配（命中 " + bestSizeHits + " 份），请核对"
                        : "文档体积并列匹配多套题（" + string.Join("/", sizeTied.ConvertAll(x => x.ToString())) + "），请人工核对！";
                    return new DetectResult { ExamNo = sizeTied[0], Method = sizeTied.Count == 1 ? "que_size" : "que_size_tied", Detail = detail };
                }
            }

            // Fallback: ABase1.xml path matching (detect ties!)
            int bestBaseScore = 0;
            var tied = new List<int>();
            for (int exam = 1; exam <= 19; exam++)
            {
                string xmlPath = Path.Combine(ncreDir, "XmlScorePoint", "Exam" + exam.ToString("D3"), "ABase1.xml");
                if (!File.Exists(xmlPath)) continue;
                int hits = 0;
                try
                {
                    var doc = XDocument.Load(xmlPath);
                    foreach (var sp in doc.Descendants("ScorePoint"))
                    {
                        string oldRel = (string)sp.Element("strOld") ?? "";
                        string nowRel = (string)sp.Element("strNow") ?? "";
                        if (!string.IsNullOrWhiteSpace(oldRel))
                        {
                            string p = CombineRel(kswjjDir, oldRel);
                            if (File.Exists(p) || Directory.Exists(p)) hits += 2;
                            else
                            {
                                string parent = Path.GetDirectoryName(p);
                                if (!string.IsNullOrEmpty(parent) && parent != kswjjDir && Directory.Exists(parent)) hits += 1;
                            }
                        }
                        if (!string.IsNullOrWhiteSpace(nowRel))
                        {
                            string p = CombineRel(kswjjDir, nowRel);
                            string parent = Path.GetDirectoryName(p);
                            if (!string.IsNullOrEmpty(parent) && parent != kswjjDir && Directory.Exists(parent)) hits += 1;
                        }
                    }
                }
                catch { }

                if (hits > bestBaseScore)
                {
                    bestBaseScore = hits;
                    tied.Clear();
                    tied.Add(exam);
                }
                else if (hits == bestBaseScore && hits > 0)
                {
                    tied.Add(exam);
                }
            }

            if (bestBaseScore >= 2 && tied.Count > 0)
            {
                string detail = tied.Count == 1
                    ? "通过基本操作目录结构唯一匹配"
                    : "基本操作目录与多套题相同（" + string.Join("/", tied.ConvertAll(x => x.ToString())) + "），请人工核对！";
                return new DetectResult { ExamNo = tied[0], Method = tied.Count == 1 ? "base_unique" : "base_tied", Detail = detail };
            }

            return new DetectResult { ExamNo = 0, Method = "none", Detail = "未能自动识别，请手动选择套题号（1~25）" };
        }

        public static List<string> ExecuteBaseXml(string xmlPath, string kswjjDir)
        {
            var logs = new List<string>();
            if (!File.Exists(xmlPath))
            {
                logs.Add("[SKIP] 未找到评分点文件: " + xmlPath);
                return logs;
            }
            Directory.CreateDirectory(kswjjDir);
            var doc = XDocument.Load(xmlPath);

            foreach (var sp in doc.Descendants("ScorePoint"))
            {
                string key = ((string)sp.Element("strKey") ?? "").Trim();
                string oldRel = ((string)sp.Element("strOld") ?? "").Trim();
                string nowRel = ((string)sp.Element("strNow") ?? "").Trim();
                string n1 = ((string)sp.Element("strNew1") ?? "").Trim();
                string n2 = ((string)sp.Element("strNew2") ?? "").Trim();
                string n3 = ((string)sp.Element("strNew3") ?? "").Trim();

                string oldPath = CombineRel(kswjjDir, oldRel);
                string nowPath = CombineRel(kswjjDir, nowRel);

                try
                {
                    switch (key)
                    {
                        case "Base_Xinj":
                            Directory.CreateDirectory(nowPath);
                            logs.Add("[OK] 新建文件夹: " + nowRel);
                            break;

                        case "Base_Fuz":
                            CopyAny(oldPath, nowPath);
                            logs.Add("[OK] 复制: " + oldRel + " -> " + nowRel);
                            break;

                        case "Base_Yid":
                        case "Base_Chongmm":
                        {
                            string status = MoveAny(oldPath, nowPath);
                            string label = (key == "Base_Yid" ? "移动" : "重命名");
                            logs.Add(status == "already"
                                ? "[SKIP] " + label + " 目标已存在（视为已完成）: " + nowRel
                                : "[OK] " + label + ": " + oldRel + " -> " + nowRel);
                            break;
                        }

                        case "Base_Shancwj":
                            DeleteAny(oldPath);
                            logs.Add("[OK] 删除: " + oldRel);
                            break;

                        case "Base_Shezsx":
                            ApplyAttributes(nowPath, n1, n2, n3);
                            logs.Add("[OK] 设置属性(" + n1 + "/" + n2 + "/" + n3 + "): " + nowRel);
                            break;

                        case "Base_Kuaijfs":
                        {
                            // Ensure .lnk extension for WScript.Shell.CreateShortcut
                            string lnkPath = nowPath;
                            if (!lnkPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                                lnkPath += ".lnk";
                            CreateShortcut(lnkPath, oldPath);
                            logs.Add("[OK] 创建快捷方式: " + Path.GetFileName(lnkPath) + " -> " + oldRel);
                            break;
                        }

                        default:
                            logs.Add("[SKIP] 未知操作类型: " + key);
                            break;
                    }
                }
                catch (Exception ex)
                {
                    logs.Add("[WARN] " + key + " (" + oldRel + " -> " + nowRel + ") 失败: " + ex.Message);
                }
            }
            return logs;
        }

        public static void ClearReadOnly(string path)
        {
            try
            {
                if (File.Exists(path) || Directory.Exists(path))
                {
                    var attrs = File.GetAttributes(path);
                    if ((attrs & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
                }
            }
            catch { }
        }

        private static void CopyAny(string src, string dst)
        {
            if (File.Exists(src))
            {
                if (IsSamePathIgnoreCase(src, dst)) return;
                string parent = Path.GetDirectoryName(dst);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                if (File.Exists(dst)) ClearReadOnly(dst);
                File.Copy(src, dst, true);
            }
            else if (Directory.Exists(src))
            {
                if (IsSamePathIgnoreCase(src, dst)) return;
                CopyDirectory(src, dst);
            }
            else
            {
                throw new FileNotFoundException("源路径不存在", src);
            }
        }

        private static void CopyDirectory(string srcDir, string dstDir)
        {
            Directory.CreateDirectory(dstDir);
            foreach (string file in Directory.GetFiles(srcDir))
            {
                string target = Path.Combine(dstDir, Path.GetFileName(file));
                if (File.Exists(target)) ClearReadOnly(target);
                File.Copy(file, target, true);
            }
            foreach (string sub in Directory.GetDirectories(srcDir))
            {
                CopyDirectory(sub, Path.Combine(dstDir, Path.GetFileName(sub)));
            }
        }

        public static string MoveAny(string src, string dst)
        {
            if (File.Exists(src))
            {
                // Guard against case-only rename on case-insensitive filesystems (Windows NTFS)
                if (IsSamePathIgnoreCase(src, dst))
                {
                    if (IsSamePathExact(src, dst)) return "already";
                    ClearReadOnly(src);
                    string tmp = src + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".casetmp";
                    File.Move(src, tmp);
                    try
                    {
                        File.Move(tmp, dst);
                    }
                    catch
                    {
                        try { if (File.Exists(tmp) && !File.Exists(src)) File.Move(tmp, src); } catch { }
                        throw;
                    }
                    return "moved";
                }
                string parent = Path.GetDirectoryName(dst);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                if (File.Exists(dst)) { ClearReadOnly(dst); File.Delete(dst); }
                ClearReadOnly(src);
                File.Move(src, dst);
                return "moved";
            }
            if (Directory.Exists(src))
            {
                if (IsSamePathIgnoreCase(src, dst))
                {
                    if (IsSamePathExact(src, dst)) return "already";
                    ClearReadOnly(src);
                    string tmp = src.TrimEnd('\\', '/') + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".casetmp";
                    Directory.Move(src, tmp);
                    try
                    {
                        Directory.Move(tmp, dst);
                    }
                    catch
                    {
                        try { if (Directory.Exists(tmp) && !Directory.Exists(src)) Directory.Move(tmp, src); } catch { }
                        throw;
                    }
                    return "moved";
                }
                if (Directory.Exists(dst)) DeleteAny(dst);
                string parent = Path.GetDirectoryName(dst);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                ClearReadOnly(src);
                Directory.Move(src, dst);
                return "moved";
            }
            if (File.Exists(dst) || Directory.Exists(dst))
                return "already";

            throw new FileNotFoundException("源路径与目标路径均不存在", src);
        }

        private static void DeleteAny(string path)
        {
            if (File.Exists(path))
            {
                ClearReadOnly(path);
                File.Delete(path);
            }
            else if (Directory.Exists(path))
            {
                foreach (string f in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
                    ClearReadOnly(f);
                foreach (string d in Directory.GetDirectories(path, "*", SearchOption.AllDirectories))
                    ClearReadOnly(d);
                ClearReadOnly(path);
                Directory.Delete(path, true);
            }
        }

        private static void ApplyAttributes(string path, string readOnlyFlag, string hiddenFlag, string archiveFlag)
        {
            if (!File.Exists(path) && !Directory.Exists(path))
                throw new FileNotFoundException("目标不存在", path);

            FileAttributes attrs = File.GetAttributes(path);
            if (readOnlyFlag == "是") attrs |= FileAttributes.ReadOnly;
            else if (readOnlyFlag == "否") attrs &= ~FileAttributes.ReadOnly;

            if (hiddenFlag == "是") attrs |= FileAttributes.Hidden;
            else if (hiddenFlag == "否") attrs &= ~FileAttributes.Hidden;

            if (archiveFlag == "是") attrs |= FileAttributes.Archive;
            else if (archiveFlag == "否") attrs &= ~FileAttributes.Archive;

            File.SetAttributes(path, attrs);
        }

        private static void CreateShortcut(string lnkPath, string targetPath)
        {
            string parent = Path.GetDirectoryName(lnkPath);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            if (File.Exists(lnkPath)) ClearReadOnly(lnkPath);

            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
                throw new PlatformNotSupportedException("WScript.Shell COM 不可用（仅限 Windows）");

            object shell = null;
            object shortcut = null;
            try
            {
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember("CreateShortcut",
                    System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
                scType.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { Path.GetDirectoryName(targetPath) ?? "" });
                scType.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, shortcut, null);
            }
            finally
            {
                if (shortcut != null && System.Runtime.InteropServices.Marshal.IsComObject(shortcut))
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(shortcut);
                if (shell != null && System.Runtime.InteropServices.Marshal.IsComObject(shell))
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
            }
        }
    }
}
