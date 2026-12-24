// LocModel Downloader v3.4.0 - strata / magnitude 引擎子系统面板（家族矩阵 + Strata 专用模型入口）
// =====================================================================================
// 本文件只做界面；下载动作在 EnginesEngine.cs，清单与路径分析在 EnginesCatalog.cs。
// 三者不触碰主窗体已有的模型清单 / 详情区 / 下载内核；回滚 = 删这三个文件
// + 还原 MainForm.cs 中 engines- 标记块。
//
// 落盘分工（与 LocModel 3.8 实测/内嵌串一致）：
//   ① strata    → {程序数据目录}\strata\（内嵌串 locmodel-strata- 推断；主程序自行调用 install.ps1 安装）
//   ② magnitude → {程序数据目录}\magnitude\downloads\（3.8 实测存在该目录）
//   程序数据目录 = %LOCALAPPDATA%\LocModelData（3.7.1 起）
// 本面板不写任何 LocModel 配置，不改 settings.json。
// =====================================================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace LocModelDL
{
    public class EnginesForm : Form
    {
        static readonly Color CBg = Color.FromArgb(24, 25, 28);
        static readonly Color CPanel = Color.FromArgb(35, 37, 42);
        static readonly Color CPanel2 = Color.FromArgb(43, 45, 51);
        static readonly Color CText = Color.FromArgb(228, 230, 235);
        static readonly Color CDim = Color.FromArgb(150, 155, 165);
        static readonly Color COk = Color.FromArgb(126, 208, 148);
        static readonly Color CWarn = Color.FromArgb(232, 178, 96);

        readonly string _lmVersion;
        readonly List<EngineSub> _subs = EnginesCatalog.All();

        ComboBox cboEng;
        TextBox txtRoot;
        Button btnBrowse, btnOpen, btnReset, btnAnalyze, btnStart, btnCancel, btnModels;
        Panel pnlGroups;
        readonly List<CheckBox> _groupChecks = new List<CheckBox>();
        ProgressBar pb;
        Label lblState, lblNote;
        ListBox lstFiles;
        TextBox txtLog;

        EnginesEngine _job;
        Thread _worker;
        bool _busy;

        public EnginesForm(string locModelVersion)
        {
            _lmVersion = locModelVersion == null ? "" : locModelVersion;

            Text = "引擎子系统（LocModel 3.8 起：strata / magnitude；3.9 扩展家族矩阵 + 专用模型）";
            Width = 1100; Height = 780; MinimumSize = new Size(1000, 700);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = CBg; ForeColor = CText;
            Font = new Font("Microsoft YaHei UI", 9f);

            BuildUI();
            LoadDefaults();
        }

        // ---------------- UI ----------------

        Button MakeButton(string text, int x, int y, int w)
        {
            Button b = new Button();
            b.Text = text; b.Bounds = new Rectangle(x, y, w, 28);
            b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = Color.FromArgb(56, 59, 66);
            b.BackColor = CPanel2; b.ForeColor = CText; b.Cursor = Cursors.Hand;
            return b;
        }

        void BuildUI()
        {
            Panel head = new Panel();
            head.Dock = DockStyle.Top; head.Height = 212; head.BackColor = CPanel; head.Padding = new Padding(16, 10, 16, 10);
            Controls.Add(head);

            Label l0 = new Label();
            l0.Text = "引擎子系统（strata / magnitude 资产走 github.com 官方 release 绝对地址，与「下载站点」栏位无关；Strata 专用模型另开面板）";
            l0.ForeColor = CDim; l0.AutoSize = true; l0.Location = new Point(16, 8);
            head.Controls.Add(l0);

            Label l1 = new Label();
            l1.Text = "引擎"; l1.ForeColor = CDim; l1.AutoSize = true; l1.Location = new Point(16, 38);
            head.Controls.Add(l1);

            cboEng = new ComboBox();
            cboEng.DropDownStyle = ComboBoxStyle.DropDownList;
            cboEng.FlatStyle = FlatStyle.Flat;
            cboEng.Bounds = new Rectangle(56, 34, 420, 24);
            cboEng.BackColor = CPanel2; cboEng.ForeColor = CText;
            foreach (EngineSub s in _subs)
                cboEng.Items.Add(s.Label + "  —  " + s.Repo + " " + s.Tag);
            cboEng.SelectedIndexChanged += delegate { OnEngineChanged(); };
            head.Controls.Add(cboEng);

            Label l1b = new Label();
            l1b.Text = "落盘根目录（只读识别，不改 LocModel 配置）";
            l1b.ForeColor = CDim; l1b.AutoSize = true; l1b.Location = new Point(496, 38);
            head.Controls.Add(l1b);

            Label l2 = new Label();
            l2.Text = "落盘根目录"; l2.ForeColor = CDim; l2.AutoSize = true; l2.Location = new Point(16, 70);
            head.Controls.Add(l2);

            txtRoot = new TextBox();
            txtRoot.Bounds = new Rectangle(16, 92, 760, 26);
            txtRoot.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            txtRoot.BackColor = CPanel2; txtRoot.ForeColor = CText; txtRoot.BorderStyle = BorderStyle.FixedSingle;
            txtRoot.Font = new Font("Consolas", 9.5f);
            txtRoot.TextChanged += delegate { RefreshFileList(); };
            head.Controls.Add(txtRoot);

            btnBrowse = MakeButton("浏览…", 786, 91, 72);
            btnBrowse.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnBrowse.Click += delegate { if (Browse(txtRoot, "选择引擎落盘根目录")) RefreshFileList(); };
            head.Controls.Add(btnBrowse);

            btnOpen = MakeButton("打开目录", 864, 91, 86);
            btnOpen.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnOpen.Click += delegate { OpenDir(txtRoot.Text); };
            head.Controls.Add(btnOpen);

            btnReset = MakeButton("还原默认", 956, 91, 100);
            btnReset.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnReset.Click += delegate { LoadDefaults(); };
            head.Controls.Add(btnReset);

            Label l3 = new Label();
            l3.Text = "组件分档"; l3.ForeColor = CDim; l3.AutoSize = true; l3.Location = new Point(16, 126);
            head.Controls.Add(l3);

            pnlGroups = new Panel();
            pnlGroups.Bounds = new Rectangle(16, 146, 1040, 26);
            pnlGroups.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            pnlGroups.BackColor = Color.Transparent;
            head.Controls.Add(pnlGroups);

            lblNote = new Label();
            lblNote.AutoSize = false;
            lblNote.Bounds = new Rectangle(16, 176, 1040, 16);
            lblNote.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblNote.ForeColor = CWarn; lblNote.Font = new Font("Microsoft YaHei UI", 8f);
            lblNote.Text = EnginesCatalog.SiteNote();
            head.Controls.Add(lblNote);

            lblState = new Label();
            lblState.AutoSize = false;
            lblState.Bounds = new Rectangle(16, 194, 1040, 16);
            lblState.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblState.ForeColor = CDim; lblState.Font = new Font("Microsoft YaHei UI", 8f);
            head.Controls.Add(lblState);

            Panel tools = new Panel();
            tools.Dock = DockStyle.Top; tools.Height = 44; tools.BackColor = CBg; tools.Padding = new Padding(16, 8, 16, 8);
            Controls.Add(tools);

            btnAnalyze = MakeButton("路径分析", 16, 8, 88);
            btnAnalyze.Click += delegate { DoAnalyze(); };
            tools.Controls.Add(btnAnalyze);

            btnStart = MakeButton("开始下载", 112, 8, 88);
            btnStart.Click += delegate { StartDownload(); };
            tools.Controls.Add(btnStart);

            btnCancel = MakeButton("取消", 208, 8, 72);
            btnCancel.Enabled = false;
            btnCancel.Click += delegate { RequestCancel(); };
            tools.Controls.Add(btnCancel);

            // v3.4.0 新增：Strata 专用模型（Qwen4-35B-A3B-Strata）下载与路径分析，仅 strata 引擎可用
            btnModels = MakeButton("Strata 专用模型…", 288, 8, 152);
            btnModels.Click += delegate { OpenStrataModels(); };
            tools.Controls.Add(btnModels);

            pb = new ProgressBar();
            pb.Bounds = new Rectangle(452, 12, 640, 18);
            pb.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            tools.Controls.Add(pb);

            Panel body = new Panel();
            body.Dock = DockStyle.Fill; body.BackColor = CBg; body.Padding = new Padding(16, 0, 16, 8);
            Controls.Add(body);

            lstFiles = new ListBox();
            lstFiles.Dock = DockStyle.Top; lstFiles.Height = 250;
            lstFiles.BackColor = CPanel2; lstFiles.ForeColor = CText; lstFiles.BorderStyle = BorderStyle.FixedSingle;
            lstFiles.Font = new Font("Consolas", 9f);
            lstFiles.HorizontalScrollbar = true;
            body.Controls.Add(lstFiles);

            txtLog = new TextBox();
            txtLog.Multiline = true; txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.Dock = DockStyle.Fill;
            txtLog.BackColor = CPanel; txtLog.ForeColor = CDim; txtLog.BorderStyle = BorderStyle.FixedSingle;
            txtLog.Font = new Font("Consolas", 8.5f);
            txtLog.ReadOnly = true;
            body.Controls.Add(txtLog);
        }

        // ---------------- 默认值 / 切换 ----------------

        EngineSub Cur
        {
            get
            {
                int i = cboEng.SelectedIndex;
                if (i < 0 || i >= _subs.Count) return null;
                return _subs[i];
            }
        }

        bool IsChecked(string key)
        {
            foreach (CheckBox c in _groupChecks)
                if (c.Tag != null && (string)c.Tag == key) return c.Checked;
            return false;
        }

        List<string> SelectedGroupKeys()
        {
            List<string> l = new List<string>();
            foreach (CheckBox c in _groupChecks) if (c.Checked && c.Tag != null) l.Add((string)c.Tag);
            return l;
        }

        void OnEngineChanged()
        {
            EngineSub s = Cur;
            pnlGroups.Controls.Clear();
            _groupChecks.Clear();
            if (s == null) return;
            int x = 16;
            foreach (EngineGroup g in s.Groups)
            {
                CheckBox c = new CheckBox();
                c.Text = g.Label + "（" + FmtB(g.TotalBytes()) + "）";
                c.AutoSize = true;
                c.Location = new Point(x, 3);
                c.ForeColor = CText; c.BackColor = Color.Transparent;
                c.Tag = g.Key;
                c.Checked = g.DefaultOn;
                c.CheckedChanged += delegate { RefreshFileList(); };
                pnlGroups.Controls.Add(c);
                _groupChecks.Add(c);
                x += TextRenderer.MeasureText(c.Text, c.Font).Width + 26;
            }
            LoadDefaults();
            if (btnModels != null) btnModels.Enabled = (s.Key == "strata");
        }

        // v3.4.0 新增：Strata 专用模型面板（Qwen4-35B-A3B-Strata）
        void OpenStrataModels()
        {
            try
            {
                StrataModelsForm f = new StrataModelsForm();
                f.ShowDialog(this);
            }
            catch (Exception ex) { LogLine("打开 Strata 专用模型面板失败：" + ex.Message); }
        }

        void LoadDefaults()
        {
            EngineSub s = Cur;
            if (s == null) return;
            string root = EnginesCatalog.DefaultRoot(s);
            txtRoot.Text = root.Length > 0 ? root : "";
            if (_lmVersion.Length > 0)
                SetState("LocModel 记录版本 " + _lmVersion + "；引擎根目录来源：" + s.RootSource, CDim);
            LogLine("—— " + s.Label + "：" + s.Desc);
            LogLine("落盘根目录：" + root + "（" + s.RootSource + "）");
            RefreshFileList();
        }

        void SetState(string s, Color c)
        {
            lblState.Text = s; lblState.ForeColor = c;
        }

        static string FmtB(long b)
        {
            if (b <= 0) return "未知";
            if (b < 1048576) return (b / 1024.0).ToString("F1") + " KB";
            if (b < 1073741824L) return (b / 1048576.0).ToString("F1") + " MB";
            return (b / 1073741824.0).ToString("F2") + " GB";
        }

        void RefreshFileList()
        {
            lstFiles.Items.Clear();
            EngineSub s = Cur;
            if (s == null) return;
            string root = txtRoot.Text == null ? "" : txtRoot.Text.Trim();
            EngineAnalysis a = EnginesCatalog.Analyze(s, root);

            Dictionary<string, string> st = new Dictionary<string, string>();
            foreach (EnginePathHit h in a.Hits)
                if (h.Kind == "file" && !st.ContainsKey(h.Path)) st[h.Path] = h.State;

            foreach (EngineGroup g in s.Groups)
            {
                bool on = IsChecked(g.Key);
                lstFiles.Items.Add((on ? "▼ " : "   ") + "【" + g.Label + "】" + g.Desc);
                if (!on) continue;
                foreach (EngineFile f in g.Files)
                {
                    string full = "";
                    try { if (root.Length > 0) full = Path.Combine(root, f.DestRel); } catch { }
                    string mark = "     ";
                    if (full.Length > 0 && st.ContainsKey(full))
                    {
                        string v = st[full];
                        if (v == "存在") mark = " [有] ";
                        else if (v == "大小不符") mark = " [不完整] ";
                        else mark = " [缺] ";
                    }
                    else if (full.Length == 0) mark = " [?] ";
                    else mark = " [缺] ";
                    lstFiles.Items.Add(mark + f.DestRel.PadRight(62) + FmtB(f.Size).PadLeft(9) + "  " + f.Note);
                }
            }

            if (root.Length > 0)
                SetState("状态：" + a.State + "  清单已就位 " + a.PresentFiles + "/" + a.ExpectedFiles
                    + " 项（" + FmtB(a.PresentBytes) + "）", a.PresentFiles == a.ExpectedFiles && a.ExpectedFiles > 0 ? COk : CDim);
            else
                SetState("落盘根目录为空，无法分析或下载", CWarn);
        }

        // ---------------- 动作 ----------------

        bool Browse(TextBox target, string desc)
        {
            FolderBrowserDialog d = new FolderBrowserDialog();
            d.Description = desc;
            try { if (Directory.Exists(target.Text)) d.SelectedPath = target.Text; } catch { }
            if (d.ShowDialog(this) != DialogResult.OK) return false;
            target.Text = d.SelectedPath;
            return true;
        }

        void OpenDir(string p)
        {
            try
            {
                if (string.IsNullOrEmpty(p)) return;
                if (!Directory.Exists(p)) Directory.CreateDirectory(p);
                System.Diagnostics.Process.Start("explorer.exe", "\"" + p + "\"");
            }
            catch (Exception ex) { LogLine("打开目录失败：" + ex.Message); }
        }

        void DoAnalyze()
        {
            EngineSub s = Cur;
            if (s == null) return;
            string root = txtRoot.Text == null ? "" : txtRoot.Text.Trim();
            EngineAnalysis a = EnginesCatalog.Analyze(s, root);
            LogLine("========== 路径分析：" + s.Label + " ==========");
            foreach (string line in EnginesCatalog.Describe(a).Split('\n'))
                if (line.Trim().Length > 0) LogLine(line.TrimEnd('\r'));
            RefreshFileList();
        }

        void StartDownload()
        {
            if (_busy) return;
            EngineSub s = Cur;
            if (s == null) return;
            string root = txtRoot.Text == null ? "" : txtRoot.Text.Trim();
            if (root.Length == 0) { SetState("请先填写落盘根目录", CWarn); return; }
            List<string> keys = SelectedGroupKeys();
            if (keys.Count == 0) { SetState("请至少勾选一个分档", CWarn); return; }

            EnginesEngine job = new EnginesEngine();
            job.EngineKey = s.Key;
            job.Root = root;
            job.GroupKeys = keys;
            job.Log += delegate(string t) { UiLog(t); };
            job.Progress += delegate(long d, long t, double sp) { UiProgress(d, t); };

            _job = job;
            _busy = true;
            SetBusy(true);
            LogLine("========== 开始下载：" + s.Label + " ==========");
            _worker = new Thread(delegate()
            {
                try { job.Run(); }
                catch (Exception ex) { UiLog("异常：" + ex.Message); }
                UiPost(delegate
                {
                    _busy = false; _job = null; SetBusy(false);
                    RefreshFileList();
                });
            });
            _worker.IsBackground = true;
            _worker.Start();
        }

        void RequestCancel()
        {
            EnginesEngine j = _job;
            if (j == null) return;
            j.Cancelled = true;
            LogLine("已请求取消，等待当前分片读取结束…");
        }

        void SetBusy(bool busy)
        {
            btnStart.Enabled = !busy;
            btnAnalyze.Enabled = !busy;
            btnReset.Enabled = !busy;
            btnBrowse.Enabled = !busy;
            cboEng.Enabled = !busy;
            foreach (CheckBox c in _groupChecks) c.Enabled = !busy;
            if (btnModels != null) btnModels.Enabled = !busy && Cur != null && Cur.Key == "strata";
            btnCancel.Enabled = busy;
            if (!busy) { pb.Value = 0; }
        }

        void UiProgress(long done, long total)
        {
            if (InvokeRequired) { try { BeginInvoke((Action)delegate { UiProgress(done, total); }); } catch { } return; }
            try
            {
                if (total > 0)
                {
                    int v = (int)(done * 1000L / total);
                    if (v < 0) v = 0; if (v > 1000) v = 1000;
                    pb.Value = v;
                    SetState("下载中 " + (done / 1048576.0).ToString("F1") + " / " + (total / 1048576.0).ToString("F1") + " MB", CDim);
                }
            }
            catch { }
        }

        void UiPost(Action a)
        {
            if (InvokeRequired) { try { BeginInvoke(a); } catch { } return; }
            a();
        }

        void UiLog(string s)
        {
            if (InvokeRequired) { try { BeginInvoke((Action)delegate { UiLog(s); }); } catch { } return; }
            LogLine(s);
        }

        void LogLine(string s)
        {
            try
            {
                txtLog.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + s + "\r\n");
            }
            catch { }
        }
    }
}
