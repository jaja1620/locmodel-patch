// LocModel Downloader v3.2.0 - 有声视频下载面板（独立成段）
// =====================================================================================
// 本文件只做界面；下载动作在 H3Engine.cs，清单与落盘规则在 H3Catalog.cs。
// 三者不触碰主窗体已有的模型清单 / 详情区 / 下载内核；回滚 = 删这三个文件
// + 还原 MainForm.cs 中 h3- 标记块。
//
// 落盘分工（与 LocModel 3.7.1 实测一致）：
//   ① 权重 → {模型保存位置}\h3video\h3\...（LocModel 按 models_dir\h3video 读取）
//   ② 程序包 h3-ncnn-vulkan-20261127-windows.zip → {程序数据目录}\h3video\（3.7.1 为 %LOCALAPPDATA%\LocModelData\h3video）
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
    public class H3Form : Form
    {
        static readonly Color CBg = Color.FromArgb(24, 25, 28);
        static readonly Color CPanel = Color.FromArgb(35, 37, 42);
        static readonly Color CPanel2 = Color.FromArgb(43, 45, 51);
        static readonly Color CText = Color.FromArgb(228, 230, 235);
        static readonly Color CDim = Color.FromArgb(150, 155, 165);
        static readonly Color COk = Color.FromArgb(126, 208, 148);
        static readonly Color CWarn = Color.FromArgb(232, 178, 96);

        readonly List<string> _sites;
        readonly string _modelsDir;
        readonly string _lmVersion;

        TextBox txtModelsRoot, txtProgramRoot;
        ComboBox cboGroup;
        CheckBox chkWeights, chkProgram;
        Button btnBrowseModels, btnBrowseProgram, btnOpen, btnVerify, btnStart, btnCancel;
        ProgressBar pb;
        Label lblState, lblNote;
        ListBox lstFiles;
        TextBox txtLog;

        H3Engine _job;
        Thread _worker;
        bool _busy;

        public H3Form(List<string> sites, string modelsDir, string locModelVersion)
        {
            _sites = sites == null ? new List<string>() : sites;
            _modelsDir = modelsDir == null ? "" : modelsDir;
            _lmVersion = locModelVersion == null ? "" : locModelVersion;

            Text = "有声视频模型（LocModel 3.7.1 子系统）";
            Width = 1000; Height = 740; MinimumSize = new Size(900, 640);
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

        CheckBox MakeCheck(string text, int x, int y, int w)
        {
            CheckBox c = new CheckBox();
            c.Text = text; c.Bounds = new Rectangle(x, y, w, 22);
            c.ForeColor = CText; c.BackColor = Color.Transparent;
            return c;
        }

        void BuildUI()
        {
            Panel head = new Panel();
            head.Dock = DockStyle.Top; head.Height = 186; head.BackColor = CPanel; head.Padding = new Padding(16, 10, 16, 10);
            Controls.Add(head);

            Label l1 = new Label();
            l1.Text = "权重目录（落盘 {模型保存位置}\\h3video，LocModel 按此路径读取）";
            l1.ForeColor = CDim; l1.AutoSize = true; l1.Location = new Point(16, 8);
            head.Controls.Add(l1);

            txtModelsRoot = new TextBox();
            txtModelsRoot.Bounds = new Rectangle(16, 30, 770, 26);
            txtModelsRoot.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            txtModelsRoot.BackColor = CPanel2; txtModelsRoot.ForeColor = CText; txtModelsRoot.BorderStyle = BorderStyle.FixedSingle;
            txtModelsRoot.Font = new Font("Consolas", 9.5f);
            txtModelsRoot.TextChanged += delegate { RefreshFileList(); };
            head.Controls.Add(txtModelsRoot);

            btnBrowseModels = MakeButton("浏览…", 794, 29, 72);
            btnBrowseModels.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnBrowseModels.Click += delegate { if (Browse(txtModelsRoot, "选择有声视频权重目录（应为 模型保存位置\\h3video）")) RefreshFileList(); };
            head.Controls.Add(btnBrowseModels);

            btnOpen = MakeButton("打开目录", 872, 29, 86);
            btnOpen.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnOpen.Click += delegate { OpenDir(txtModelsRoot.Text); };
            head.Controls.Add(btnOpen);

            Label l1b = new Label();
            l1b.Text = "程序包目录（落盘 LocModel 程序数据目录\\h3video，3.7.1 为 %LOCALAPPDATA%\\LocModelData\\h3video）";
            l1b.ForeColor = CDim; l1b.AutoSize = true; l1b.Location = new Point(16, 62);
            head.Controls.Add(l1b);

            txtProgramRoot = new TextBox();
            txtProgramRoot.Bounds = new Rectangle(16, 84, 770, 26);
            txtProgramRoot.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            txtProgramRoot.BackColor = CPanel2; txtProgramRoot.ForeColor = CText; txtProgramRoot.BorderStyle = BorderStyle.FixedSingle;
            txtProgramRoot.Font = new Font("Consolas", 9.5f);
            head.Controls.Add(txtProgramRoot);

            btnBrowseProgram = MakeButton("浏览…", 794, 83, 72);
            btnBrowseProgram.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnBrowseProgram.Click += delegate { Browse(txtProgramRoot, "选择有声视频程序包目录（应为 LocModel 程序数据目录\\h3video）"); };
            head.Controls.Add(btnBrowseProgram);

            Label l2 = new Label();
            l2.Text = "档位"; l2.ForeColor = CDim; l2.AutoSize = true; l2.Location = new Point(16, 122);
            head.Controls.Add(l2);

            cboGroup = new ComboBox();
            cboGroup.DropDownStyle = ComboBoxStyle.DropDownList;
            cboGroup.FlatStyle = FlatStyle.Flat;
            cboGroup.Bounds = new Rectangle(56, 118, 380, 24);
            cboGroup.BackColor = CPanel2; cboGroup.ForeColor = CText;
            foreach (H3Group g in H3Catalog.All()) cboGroup.Items.Add(g.Label + "  —  " + H3Catalog.Fmt(g.TotalBytes()) + "  /  " + g.Files.Count + " 项");
            cboGroup.SelectedIndex = 0;
            cboGroup.SelectedIndexChanged += delegate { RefreshFileList(); };
            head.Controls.Add(cboGroup);

            chkWeights = MakeCheck("模型权重", 452, 120, 100);
            chkProgram = MakeCheck("程序包（GitHub nihui/h3-ncnn-vulkan）", 558, 120, 300);
            chkWeights.Checked = true;
            head.Controls.Add(chkWeights); head.Controls.Add(chkProgram);

            lblNote = new Label();
            lblNote.AutoSize = false;
            lblNote.Bounds = new Rectangle(16, 146, 950, 16);
            lblNote.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblNote.ForeColor = CWarn; lblNote.Font = new Font("Microsoft YaHei UI", 8f);
            lblNote.Text = H3Catalog.SiteNote();
            head.Controls.Add(lblNote);

            lblState = new Label();
            lblState.AutoSize = false;
            lblState.Bounds = new Rectangle(16, 164, 950, 16);
            lblState.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblState.ForeColor = CDim; lblState.Font = new Font("Microsoft YaHei UI", 8f);
            head.Controls.Add(lblState);

            Panel tools = new Panel();
            tools.Dock = DockStyle.Top; tools.Height = 44; tools.BackColor = CBg; tools.Padding = new Padding(16, 8, 16, 8);
            Controls.Add(tools);

            btnVerify = MakeButton("结构自检", 16, 8, 88);
            btnVerify.Click += delegate { DoVerify(); };
            tools.Controls.Add(btnVerify);

            btnStart = MakeButton("开始下载", 112, 8, 88);
            btnStart.Click += delegate { StartDownload(); };
            tools.Controls.Add(btnStart);

            btnCancel = MakeButton("取消", 208, 8, 72);
            btnCancel.Enabled = false;
            btnCancel.Click += delegate { RequestCancel(); };
            tools.Controls.Add(btnCancel);

            pb = new ProgressBar();
            pb.Bounds = new Rectangle(292, 12, 680, 18);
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

        // ---------------- 默认值 ----------------

        void LoadDefaults()
        {
            string mr = H3Catalog.DefaultModelsRoot(_modelsDir);
            txtModelsRoot.Text = mr.Length > 0 ? mr : "";

            string pr = H3Catalog.DefaultProgramRoot();
            txtProgramRoot.Text = pr.Length > 0 ? pr : "";

            string existed = H3Catalog.DetectExistingRoot(_modelsDir);
            if (existed.Length > 0)
                SetState("已检测到本机有声视频目录：" + existed, COk);
            else if (_lmVersion.Length > 0)
                SetState("本机未发现有声视频目录；LocModel 记录版本 " + _lmVersion
                    + "，权重默认落盘 {模型保存位置}\\h3video，程序包默认落盘 LocModel 程序数据目录 h3video（只读识别，不改任何配置）。", CDim);
            else
                SetState("本机未发现有声视频目录，按 3.7.1 默认路径预填。", CDim);

            RefreshFileList();

            // v3.2.0：程序数据目录里可能残留主程序没下完的 .part（含 h3-ncnn 程序包），只提示不接管
            try
            {
                foreach (string s in HalfPartScan.ScanProgramParts(pr))
                    LogLine(s);
            }
            catch { }
        }

        void SetState(string s, Color c)
        {
            lblState.Text = s; lblState.ForeColor = c;
        }

        string CurKey()
        {
            return cboGroup.SelectedIndex == 1 ? "full" : "core";
        }

        void RefreshFileList()
        {
            lstFiles.Items.Clear();
            string root = (txtModelsRoot.Text == null ? "" : txtModelsRoot.Text.Trim());
            H3Group g = H3Catalog.Get(CurKey());
            int have = 0, miss = 0, partial = 0;
            foreach (H3File f in g.Files)
            {
                string full = "";
                try { full = root.Length > 0 ? Path.Combine(root, f.DestRel) : ""; } catch { }
                string mark = "  ";
                if (full.Length > 0)
                {
                    if (File.Exists(full))
                    {
                        long len = -1;
                        try { len = new FileInfo(full).Length; } catch { }
                        if (f.Size > 0 && len == f.Size) { mark = "[有] "; have++; }
                        else { mark = "[不完整] "; partial++; }
                    }
                    else { mark = "[缺] "; miss++; }
                }
                lstFiles.Items.Add(string.Format("{0}{1}  {2,11}  {3}", mark, f.DestRel, H3Catalog.Fmt(f.Size), f.Note));
            }
            if (chkProgram.Checked)
                lstFiles.Items.Add(string.Format("  program\\{0}  {1}  ← github.com/nihui/h3-ncnn-vulkan", H3Catalog.ProgramZipName, H3Catalog.Fmt(H3Catalog.ProgramZipSize)));
            if (root.Length > 0 && g.Files.Count > 0)
                SetState(string.Format("{0}：共 {1} 项（{2}），已就位 {3}，缺失 {4}，不完整 {5}",
                    g.Label, g.Files.Count, H3Catalog.Fmt(g.TotalBytes()), have, miss, partial), CDim);
        }

        // ---------------- 动作 ----------------

        bool Browse(TextBox target, string desc)
        {
            FolderBrowserDialog d = new FolderBrowserDialog();
            d.Description = desc;
            if (Directory.Exists(target.Text)) d.SelectedPath = target.Text;
            if (d.ShowDialog(this) == DialogResult.OK) { target.Text = d.SelectedPath; return true; }
            return false;
        }

        void OpenDir(string p)
        {
            try
            {
                p = p == null ? "" : p.Trim();
                if (p.Length == 0) return;
                if (!Directory.Exists(p)) Directory.CreateDirectory(p);
                System.Diagnostics.Process.Start("explorer.exe", "\"" + p + "\"");
            }
            catch (Exception ex) { LogLine("打开目录失败: " + ex.Message); }
        }

        void LogLine(string s)
        {
            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + s;
            try
            {
                if (txtLog.InvokeRequired) { txtLog.BeginInvoke(new Action<string>(LogLine), new object[] { s }); return; }
                txtLog.AppendText(line + "\r\n");
            }
            catch { }
        }

        void DoVerify()
        {
            RefreshFileList();
            string root = txtModelsRoot.Text == null ? "" : txtModelsRoot.Text.Trim();
            List<string> bad = H3Catalog.VerifyStructure(root, CurKey());
            if (bad.Count == 0) { SetState("结构自检通过：当前档位全部权重就位且大小一致。", COk); LogLine("结构自检通过（" + H3Catalog.Get(CurKey()).Label + "）"); return; }
            SetState("结构自检未通过，缺失/不完整 " + bad.Count + " 项（清单见下方日志）。", CWarn);
            foreach (string b in bad) LogLine("缺失/不完整 - " + b);
        }

        void RequestCancel()
        {
            H3Engine j = _job;
            if (j != null) j.Cancelled = true;
            LogLine("已请求取消，等待当前分片收尾…");
        }

        void StartDownload()
        {
            if (_busy) return;
            string mr = txtModelsRoot.Text == null ? "" : txtModelsRoot.Text.Trim();
            string pr = txtProgramRoot.Text == null ? "" : txtProgramRoot.Text.Trim();
            if (!chkWeights.Checked && !chkProgram.Checked)
            { MessageBox.Show(this, "至少勾选一项下载内容。", "提示"); return; }
            if (chkWeights.Checked && mr.Length == 0)
            { MessageBox.Show(this, "请先选择权重目录。", "提示"); return; }
            if (chkProgram.Checked && pr.Length == 0)
            { MessageBox.Show(this, "请先选择程序包目录。", "提示"); return; }

            try { if (mr.Length > 0 && !Directory.Exists(mr)) Directory.CreateDirectory(mr); }
            catch (Exception ex) { MessageBox.Show(this, "权重目录不可写：" + ex.Message, "提示"); return; }
            try { if (pr.Length > 0 && !Directory.Exists(pr)) Directory.CreateDirectory(pr); }
            catch (Exception ex) { MessageBox.Show(this, "程序包目录不可写：" + ex.Message, "提示"); return; }

            H3Engine job = new H3Engine();
            job.ModelsRoot = mr;
            job.ProgramRoot = pr;
            job.GroupKey = CurKey();
            job.DoWeights = chkWeights.Checked;
            job.DoProgram = chkProgram.Checked;
            job.Sites = new List<string>(_sites);
            job.Log += delegate (string s) { LogLine(s); };
            job.Progress += delegate (long done, long total, double sp) { UiProgress(done, total, sp); };
            _job = job;

            _busy = true;
            btnStart.Enabled = false; btnCancel.Enabled = true; btnVerify.Enabled = false;
            pb.Value = 0;
            txtLog.Clear();
            LogLine("权重目录：" + mr);
            LogLine("程序包目录：" + pr);
            LogLine("档位：" + H3Catalog.Get(job.GroupKey).Label);
            LogLine("下载站点（仅用于权重）：" + (job.Sites.Count == 0 ? "（栏位为空，用默认站点）" : string.Join(" , ", job.Sites.ToArray())));

            Thread t = new Thread(delegate ()
            {
                bool ok = false;
                try { ok = job.Run(); }
                catch (Exception ex) { LogLine("异常终止: " + ex.Message); }
                UiDone(ok);
            });
            t.IsBackground = true;
            _worker = t;
            t.Start();
        }

        void UiDone(bool ok)
        {
            if (IsDisposed) return;
            try
            {
                BeginInvoke(new Action<bool>(delegate (bool ok2)
                {
                    _busy = false; btnStart.Enabled = true; btnCancel.Enabled = false; btnVerify.Enabled = true;
                    _job = null;
                    string root = txtModelsRoot.Text.Trim();
                    List<string> bad = H3Catalog.VerifyStructure(root, CurKey());
                    if (ok && bad.Count == 0) SetState("下载完成，结构自检通过。", COk);
                    else if (ok && bad.Count > 0) SetState("下载流程结束，仍有 " + bad.Count + " 项缺失/不完整，请再点“开始下载”续传或看日志。", CWarn);
                    else SetState("下载未全部成功，请看日志；已完成的文件不会重下。", CWarn);
                    RefreshFileList();
                }), new object[] { ok });
            }
            catch { }
        }

        void UiProgress(long done, long total, double sp)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke(new Action<long, long, double>(delegate (long d, long t, double s2)
                {
                    if (t <= 0) return;
                    int v = (int)Math.Min(100, Math.Max(0, d * 100 / t));
                    pb.Value = v;
                    SetState(string.Format("总进度 {0}/{1}（{2}%）{3}", H3Catalog.Fmt(d), H3Catalog.Fmt(t), v,
                        s2 > 0 ? "  " + H3Catalog.Fmt((long)s2) + "/s" : ""), CDim);
                }), new object[] { done, total, sp });
            }
            catch { }
        }
    }
}
