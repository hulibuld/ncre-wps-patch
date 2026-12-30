using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NcreToolbox
{
    public class MainForm : Form
    {
        private TextBox _txtNcreDir;
        private Label _lblStatus;
        private TextBox _txtPatchLog;
        private Button _btnFull, _btnFixOnly, _btnRestore, _btnLaunch;

        private TextBox _txtKswjjDir;
        private NumericUpDown _numExam;
        private CheckBox _chkBase, _chkWord, _chkExcel, _chkPpt, _chkNet;
        private TextBox _txtFillLog;
        private Button _btnFill;

        private ComboBox _cboChoiceFile;
        private TextBox _txtChoiceSearch;
        private ListView _lvChoice;
        private TextBox _txtChoiceDetail;
        private List<ChoiceItem> _currentChoices = new List<ChoiceItem>();
        private string _lastNcreDir = "";

        public MainForm()
        {
            Text = "NCRE 一级 WPS 本地维护与学习辅助工具箱 v2.2";
            AutoScaleMode = AutoScaleMode.Dpi;
            Size = new Size(780, 600);
            MinimumSize = new Size(720, 520);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9f);

            var topPanel = new Panel { Dock = DockStyle.Top, Height = 50, Padding = new Padding(10, 10, 10, 6) };
            var lblDir = new Label { Text = "NCRE目录:", Location = new Point(10, 16), AutoSize = true };
            _txtNcreDir = new TextBox
            {
                Location = new Point(88, 13),
                Width = 480,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _txtNcreDir.Leave += (s, e) =>
            {
                string cur = _txtNcreDir.Text.Trim();
                if (!string.Equals(cur, _lastNcreDir, StringComparison.OrdinalIgnoreCase))
                {
                    RefreshStatus();
                    RefreshChoiceList();
                    RefreshKswjjIfNeeded();
                }
            };

            var btnBrowse = new Button
            {
                Text = "浏览...",
                Location = new Point(576, 11),
                Width = 76,
                Height = 26,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            var btnDetect = new Button
            {
                Text = "自动定位",
                Location = new Point(660, 11),
                Width = 88,
                Height = 26,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            btnBrowse.Click += (s, e) => BrowseDir(_txtNcreDir, () =>
            {
                RefreshStatus();
                RefreshChoiceList();
                RefreshKswjjIfNeeded();
            });
            btnDetect.Click += (s, e) => AutoLocate();
            topPanel.Controls.AddRange(new Control[] { lblDir, _txtNcreDir, btnBrowse, btnDetect });

            var tabs = new TabControl { Dock = DockStyle.Fill };
            tabs.TabPages.Add(BuildPatchTab());
            tabs.TabPages.Add(BuildFillTab());
            tabs.TabPages.Add(BuildChoiceTab());

            Controls.Add(tabs);
            Controls.Add(topPanel);

            AutoLocate();
        }

        private TabPage BuildPatchTab()
        {
            var tab = new TabPage("1. 环境修复与版本管理");
            tab.Padding = new Padding(12);

            _lblStatus = new Label
            {
                Location = new Point(14, 14),
                Size = new Size(720, 42),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Text = "状态: 等待定位 NCRE 目录..."
            };

            _btnFixOnly = new Button
            {
                Text = "仅基础修复（保留真实判分）",
                Location = new Point(14, 64),
                Size = new Size(210, 36),
                BackColor = Color.FromArgb(46, 139, 87),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            _btnFixOnly.Click += (s, e) => RunPatchAsync(PatchMode.FixOnly);

            _btnFull = new Button
            {
                Text = "评分链路测试补丁（可选）",
                Location = new Point(236, 64),
                Size = new Size(190, 36),
                BackColor = Color.FromArgb(30, 120, 210),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            _btnFull.Click += (s, e) => RunPatchAsync(PatchMode.FullScore);

            _btnRestore = new Button
            {
                Text = "一键还原原版",
                Location = new Point(438, 64),
                Size = new Size(125, 36)
            };
            _btnRestore.Click += (s, e) => RunRestore();

            _btnLaunch = new Button
            {
                Text = "启动 NCRE",
                Location = new Point(575, 64),
                Size = new Size(120, 36)
            };
            _btnLaunch.Click += (s, e) => LaunchNcre();

            var lblHint = new Label
            {
                Location = new Point(14, 108),
                Size = new Size(720, 36),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = Color.DimGray,
                Text = "提示：推荐「仅基础修复（保留真实判分）」，再切到第 2 页提取标准参考样本至本地练习目录进行对照自查（不触发自动交卷）。"
            };

            _txtPatchLog = new TextBox
            {
                Location = new Point(14, 150),
                Size = new Size(720, 310),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 9f)
            };

            tab.Controls.AddRange(new Control[] { _lblStatus, _btnFixOnly, _btnFull, _btnRestore, _btnLaunch, lblHint, _txtPatchLog });
            return tab;
        }

        private TabPage BuildFillTab()
        {
            var tab = new TabPage("2. 标准参考答案提取（不交卷）");
            tab.Padding = new Padding(12);

            var lblK = new Label { Text = "练习目录:", Location = new Point(14, 18), AutoSize = true };
            _txtKswjjDir = new TextBox
            {
                Text = "",
                Location = new Point(98, 15),
                Width = 370,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            var btnDetectK = new Button
            {
                Text = "探测目录",
                Location = new Point(476, 13),
                Width = 78,
                Height = 26,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            var btnBrowseK = new Button
            {
                Text = "浏览...",
                Location = new Point(560, 13),
                Width = 70,
                Height = 26,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            var btnOpenK = new Button
            {
                Text = "打开文件夹",
                Location = new Point(636, 13),
                Width = 96,
                Height = 26,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            btnDetectK.Click += (s, e) =>
            {
                _txtKswjjDir.Text = AnswerFiller.AutoDetectKswjjDir(_txtNcreDir.Text.Trim());
                AppendFillLog("已探测到最近活动的练习目录: " + _txtKswjjDir.Text);
            };
            btnBrowseK.Click += (s, e) => BrowseDir(_txtKswjjDir, null);
            btnOpenK.Click += (s, e) =>
            {
                try
                {
                    string target = _txtKswjjDir.Text.Trim();
                    if (Directory.Exists(target))
                        Process.Start("explorer.exe", "\"" + target + "\"");
                    else
                        MessageBox.Show("练习目录尚不存在，请先在 NCRE 中进入练习。", "提示");
                }
                catch (Exception ex)
                {
                    MessageBox.Show("打开文件夹失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };

            var lblE = new Label { Text = "套题号 (1-25):", Location = new Point(14, 54), AutoSize = true };
            _numExam = new NumericUpDown { Location = new Point(112, 51), Width = 70, Minimum = 1, Maximum = 25, Value = 1 };
            var btnDetectExam = new Button { Text = "自动识别当前套题", Location = new Point(194, 49), Width = 145, Height = 26 };
            btnDetectExam.Click += (s, e) =>
            {
                string ncreDir = _txtNcreDir.Text.Trim();
                string kswjjDir = _txtKswjjDir.Text.Trim();
                btnDetectExam.Enabled = false;
                AppendFillLog("正在识别当前套题...");
                Task.Run(() =>
                {
                    try
                    {
                        var res = BaseOpExecutor.DetectExam(ncreDir, kswjjDir);
                        SafeInvoke(() =>
                        {
                            if (res.ExamNo > 0) _numExam.Value = res.ExamNo;
                            AppendFillLog(string.Format("识别结果：第 {0} 套 [{1}] - {2}", res.ExamNo, res.Method, res.Detail));
                            btnDetectExam.Enabled = true;
                        });
                    }
                    catch (Exception ex)
                    {
                        SafeInvoke(() =>
                        {
                            AppendFillLog("[ERR] 识别异常: " + ex.Message);
                            btnDetectExam.Enabled = true;
                        });
                    }
                });
            };

            _chkBase = new CheckBox { Text = "基本操作 (ABase1)", Location = new Point(14, 88), Checked = true, AutoSize = true };
            _chkWord = new CheckBox { Text = "WPS文字", Location = new Point(165, 88), Checked = true, AutoSize = true };
            _chkExcel = new CheckBox { Text = "WPS表格", Location = new Point(260, 88), Checked = true, AutoSize = true };
            _chkPpt = new CheckBox { Text = "WPS演示", Location = new Point(355, 88), Checked = true, AutoSize = true };
            _chkNet = new CheckBox { Text = "上网/邮件", Location = new Point(450, 88), Checked = true, AutoSize = true };

            _btnFill = new Button
            {
                Text = "提取标准参考样本（不自动交卷）",
                Location = new Point(14, 122),
                Size = new Size(260, 36),
                BackColor = Color.FromArgb(30, 120, 210),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            _btnFill.Click += (s, e) => RunFillAnswersAsync();

            _txtFillLog = new TextBox
            {
                Location = new Point(14, 168),
                Size = new Size(720, 290),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 9f)
            };

            tab.Controls.AddRange(new Control[]
            {
                lblK, _txtKswjjDir, btnDetectK, btnBrowseK, btnOpenK,
                lblE, _numExam, btnDetectExam,
                _chkBase, _chkWord, _chkExcel, _chkPpt, _chkNet,
                _btnFill, _txtFillLog
            });
            return tab;
        }

        private TabPage BuildChoiceTab()
        {
            var tab = new TabPage("3. 选择题库本地检索");
            tab.Padding = new Padding(12);

            var lblF = new Label { Text = "题库文件:", Location = new Point(14, 16), AutoSize = true };
            _cboChoiceFile = new ComboBox { Location = new Point(82, 13), Width = 170, DropDownStyle = ComboBoxStyle.DropDownList };
            _cboChoiceFile.SelectedIndexChanged += (s, e) => LoadSelectedChoiceFile();

            var lblS = new Label { Text = "搜索题干:", Location = new Point(268, 16), AutoSize = true };
            _txtChoiceSearch = new TextBox
            {
                Location = new Point(336, 13),
                Width = 398,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _txtChoiceSearch.TextChanged += (s, e) => FilterChoices();

            _lvChoice = new ListView
            {
                Location = new Point(14, 48),
                Size = new Size(720, 310),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true
            };
            _lvChoice.Columns.Add("题号", 52);
            _lvChoice.Columns.Add("答案", 52);
            _lvChoice.Columns.Add("题干（双击复制参考选项）", 590);
            _lvChoice.SelectedIndexChanged += (s, e) => ShowChoiceDetail();
            _lvChoice.DoubleClick += (s, e) => CopySelectedChoice();

            _txtChoiceDetail = new TextBox
            {
                Location = new Point(14, 366),
                Size = new Size(720, 92),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = SystemColors.Info
            };

            tab.Controls.AddRange(new Control[] { lblF, _cboChoiceFile, lblS, _txtChoiceSearch, _lvChoice, _txtChoiceDetail });
            return tab;
        }

        private void BrowseDir(TextBox tb, Action onDone)
        {
            using (var dlg = new FolderBrowserDialog())
            {
                try
                {
                    if (Directory.Exists(tb.Text)) dlg.SelectedPath = tb.Text;
                }
                catch { }
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    tb.Text = dlg.SelectedPath;
                    if (onDone != null) onDone();
                }
            }
        }

        private void AutoLocate()
        {
            try
            {
                string dir = PatchEngine.AutoFindNcreDir();
                if (!string.IsNullOrEmpty(dir)) _txtNcreDir.Text = dir;
            }
            catch { }
            RefreshStatus();
            RefreshChoiceList();
            RefreshKswjjIfNeeded();
        }

        private void RefreshKswjjIfNeeded()
        {
            try
            {
                string cur = _txtKswjjDir.Text.Trim();
                if (string.IsNullOrEmpty(cur) || !Directory.Exists(cur))
                    _txtKswjjDir.Text = AnswerFiller.AutoDetectKswjjDir(_txtNcreDir.Text.Trim());
            }
            catch { }
        }

        private void RefreshStatus()
        {
            string dir = _txtNcreDir.Text.Trim();
            _lastNcreDir = dir;
            string exe = Path.Combine(dir, "NCREOneProject.exe");
            if (!File.Exists(exe))
            {
                _lblStatus.Text = "状态: 当前目录未找到 NCREOneProject.exe，请手动选择原版 一级WPS 目录。";
                return;
            }
            try
            {
                string md5 = PatchEngine.ComputeMd5(exe);
                bool hasBak = File.Exists(Path.Combine(dir, PatchEngine.BackupFileName));
                string kind = string.Equals(md5, PatchEngine.OrigExeMd5, StringComparison.OrdinalIgnoreCase) ? "原版未修改" : "已修复 / 改动版";
                _lblStatus.Text = "状态: 已就绪 | 当前程序: " + kind + " (MD5: " + md5.Substring(0, 12) + "...)\r\n原版备份: " + (hasBak ? "已存在（支持随时一键还原）" : "尚未生成（检测到干净原版时将自动备份）");
            }
            catch (Exception ex)
            {
                _lblStatus.Text = "状态: 无法读取 NCREOneProject.exe（可能正被占用或无权限）: " + ex.Message;
            }
        }

        private void SetPatchButtonsEnabled(bool enabled)
        {
            _btnFull.Enabled = enabled;
            _btnFixOnly.Enabled = enabled;
            _btnRestore.Enabled = enabled;
            _btnLaunch.Enabled = enabled;
        }

        private void RunPatchAsync(PatchMode mode)
        {
            string dir = _txtNcreDir.Text.Trim();
            _txtPatchLog.Clear();
            SetPatchButtonsEnabled(false);
            AppendPatchLog("正在后台执行 [" + (mode == PatchMode.FullScore ? "评分链路测试补丁" : "仅基础修复") + "] -> " + dir);

            Task.Run(() =>
            {
                try
                {
                    var r = PatchEngine.ApplyPatchInDir(dir, mode, msg => SafeInvoke(() => AppendPatchLog(msg)));
                    SafeInvoke(() =>
                    {
                        AppendPatchLog(string.Format(
                            "完成！float={0} int={1} addr={2} chapter={3} writeerror={4} ph_fix={5} ph_fixo={6} xml={7}",
                            r.ScoreFloatReads, r.ScoreIntReads, r.ScoreAddrReads, r.ChapterResultPatched,
                            r.WriteErrorNoop, r.PathHelperFixCalls, r.PathHelperFixOCalls, r.EmptyXmlFixed));
                        RefreshStatus();
                        SetPatchButtonsEnabled(true);
                        MessageBox.Show("操作执行成功！", "NCRE 工具箱", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    });
                }
                catch (Exception ex)
                {
                    SafeInvoke(() =>
                    {
                        AppendPatchLog("[ERR] " + ex.Message);
                        SetPatchButtonsEnabled(true);
                        MessageBox.Show("执行失败: " + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    });
                }
            });
        }

        private void RunRestore()
        {
            string msg;
            if (PatchEngine.RestoreBackup(_txtNcreDir.Text.Trim(), out msg))
            {
                AppendPatchLog(msg);
                RefreshStatus();
                MessageBox.Show(msg, "还原成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                AppendPatchLog("[ERR] " + msg);
                MessageBox.Show(msg, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void LaunchNcre()
        {
            try
            {
                string dir = _txtNcreDir.Text.Trim();
                string exe = Path.Combine(dir, "NCREOneProject.exe");
                if (!File.Exists(exe)) { MessageBox.Show("未找到 NCREOneProject.exe", "提示"); return; }
                Process.Start(new ProcessStartInfo { FileName = exe, WorkingDirectory = dir });
            }
            catch (Exception ex)
            {
                MessageBox.Show("启动 NCRE 失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RunFillAnswersAsync()
        {
            string ncreDir = _txtNcreDir.Text.Trim();
            int examNo = (int)_numExam.Value;
            string kswjjDir = _txtKswjjDir.Text.Trim();
            var opts = new FillOptions
            {
                FillBase = _chkBase.Checked,
                FillWord = _chkWord.Checked,
                FillExcel = _chkExcel.Checked,
                FillPpt = _chkPpt.Checked,
                FillInternet = _chkNet.Checked
            };

            _txtFillLog.Clear();
            _btnFill.Enabled = false;
            AppendFillLog("正在提取第 " + examNo + " 套标准参考样本...");

            Task.Run(() =>
            {
                try
                {
                    var logs = AnswerFiller.FillExamAnswers(ncreDir, examNo, kswjjDir, opts);
                    SafeInvoke(() =>
                    {
                        foreach (var line in logs) AppendFillLog(line);
                        _btnFill.Enabled = true;
                    });
                }
                catch (Exception ex)
                {
                    SafeInvoke(() =>
                    {
                        AppendFillLog("[ERR] " + ex.Message);
                        _btnFill.Enabled = true;
                    });
                }
            });
        }

        private void RefreshChoiceList()
        {
            try
            {
                _cboChoiceFile.Items.Clear();
                foreach (var f in AnswerFiller.ListChoiceFiles(_txtNcreDir.Text.Trim()))
                    _cboChoiceFile.Items.Add(f);
                if (_cboChoiceFile.Items.Count > 0) _cboChoiceFile.SelectedIndex = 0;
            }
            catch { }
        }

        private void LoadSelectedChoiceFile()
        {
            if (_cboChoiceFile.SelectedItem == null) return;
            try
            {
                _currentChoices = AnswerFiller.LoadChoiceAnswers(_txtNcreDir.Text.Trim(), _cboChoiceFile.SelectedItem.ToString());
                FilterChoices();
            }
            catch (Exception ex)
            {
                _currentChoices.Clear();
                _lvChoice.Items.Clear();
                _txtChoiceDetail.Text = "读取题库失败: " + ex.Message;
            }
        }

        private void FilterChoices()
        {
            string kw = _txtChoiceSearch.Text.Trim();
            _lvChoice.BeginUpdate();
            _lvChoice.Items.Clear();
            foreach (var c in _currentChoices)
            {
                if (!string.IsNullOrEmpty(kw) &&
                    c.Title.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0 &&
                    c.No.ToString() != kw) continue;
                var lvi = new ListViewItem(c.No.ToString()) { Tag = c };
                lvi.SubItems.Add(c.Answer);
                lvi.SubItems.Add(c.Title);
                _lvChoice.Items.Add(lvi);
            }
            _lvChoice.EndUpdate();
        }

        private void ShowChoiceDetail()
        {
            if (_lvChoice.SelectedItems.Count == 0) return;
            var c = _lvChoice.SelectedItems[0].Tag as ChoiceItem;
            if (c == null) return;
            _txtChoiceDetail.Text = string.Format("第 {0} 题 | 参考选项：{1}\r\n{2}\r\n{3}", c.No, c.Answer, c.Title, c.Desc);
        }

        private void CopySelectedChoice()
        {
            if (_lvChoice.SelectedItems.Count == 0) return;
            var c = _lvChoice.SelectedItems[0].Tag as ChoiceItem;
            if (c == null) return;
            try
            {
                Clipboard.SetText(string.Format("{0}. {1}", c.No, c.Answer));
                _txtChoiceDetail.Text = "已复制: " + c.No + ". " + c.Answer + "\r\n" + c.Title;
            }
            catch { }
        }

        private void SafeInvoke(Action act)
        {
            try
            {
                if (IsDisposed || Disposing || !IsHandleCreated) return;
                if (InvokeRequired) BeginInvoke(act);
                else act();
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        private void AppendPatchLog(string s) { _txtPatchLog.AppendText(s + Environment.NewLine); }
        private void AppendFillLog(string s) { _txtFillLog.AppendText(s + Environment.NewLine); }
    }
}
