// LocModel Downloader v3.4.0 - 「Strata 专用模型」面板（独立成文件，仅界面与调度）
// =====================================================================================
// 为什么需要这个面板：
//   LocModel 3.9 内嵌串出现「正在下载 Strata 专用模型」「Qwen4-35B-A3B · Compact / Balanced /
//   Ultra」「--model-path」「strata-engine/Qwen4-35B-A3B-Strata/resolve/main」，说明 3.9 的
//   Strata 能力由「引擎 shape 包（GitHub）+ 专用模型权重（HuggingFace）」两部分组成。
//   v3.3.0 只纳管了前者；本面板补后者：清单在 StrataModelsCatalog.cs，下载复用
//   EnginesEngine.FetchAbsolute（.part 落盘后改名、Range 续传、最多 3 次重试）。
//
// 边界：
//   - 只读识别 + 下载，不写 LocModel 的 settings.json，不改 models_dir。
//   - 落盘目录默认 <数据目录>\strata\models\Qwen4-35B-A3B-Strata（推断口径），用户可改。
//   - SHA-256 仅对官方 SHA256SUMS.txt 收录项可校验；-v3 变体官方未收录，只按字节数核对。
// =====================================================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

namespace LocModelDL
{
    public class StrataModelsForm : Form
    {
        static readonly Color CBg = Color.FromArgb(24, 25, 28);
        static readonly Color CPanel = Color.FromArgb(35, 37, 42);
        static readonly Color CPanel2 = Color.FromArgb(43, 45, 51);
        static readonly Color CText = Color.FromArgb(228, 230, 235);
        static readonly Color CDim = Color.FromArgb(150, 155, 165);
        static readonly Color COk = Color.FromArgb(126, 208, 148);
        static readonly Color CWarn = Color.FromArgb(232, 178, 96);

        TextBox txtRoot;
        Button btnBrowse, btnOpen, btnAnalyze, btnStart, btnCancel;
        Panel pnlTiers;
        readonly List<CheckBox> _tierChecks = new List<CheckBox>();
        CheckBox chkSha;
        ProgressBar pb;
        Label lblState, lblNote;
        ListBox lstFiles;
        TextBox txtLog;

        EnginesEngine _job;
        Thread _worker;
        bool _busy;

        public StrataModelsForm()
        {
            Text = "Strata 专用模型（LocModel 3.9）：Qwen4-35B-A3B-Strata 下载与路径分析";
            Width = 1120; Height = 800; MinimumSize = new Size(1000, 700);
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
            head.Dock = DockStyle.Top; head.Height = 216; head.BackColor = CPanel; head.Padding = new Padding(16, 10, 16, 10);
            Controls.Add(head);

            Label l0 = new Label();
            l0.Text = "Strata 专用模型（HuggingFace 仓库 " + StrataModelsCatalog.Repo + "；权重走「下载站点」栏位，非 GitHub）";
            l0.ForeColor = CDim; l0.AutoSize = true; l0.Location = new Point(16, 8);
            head.Controls.Add(l0);

            Label l2 = new Label();
            l2.Text = "落盘目录（推断口径，可改；只读识别 LocModel 配置）";
            l2.ForeColor = CDim; l2.AutoSize = true; l2.Location = new Point(16, 38);
            head.Controls.Add(l2);

            txtRoot = new TextBox();
            txtRoot.Bounds = new Rectangle(16, 60, 760, 26);
            txtRoot.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            txtRoot.BackColor = CPanel2; txtRoot.ForeColor = CText; txtRoot.BorderStyle = BorderStyle.FixedSingle;
            txtRoot.Font = new Font("Consolas", 9.5f);
            txtRoot.TextChanged += delegate { RefreshFileList(); };
            head.Controls.Add(txtRoot);

            btnBrowse = MakeButton("浏览…", 786, 59, 72);
            btnBrowse.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnBrowse.Click += delegate { if (Browse()) RefreshFileList(); };
            head.Controls.Add(btnBrowse);

            btnOpen = MakeButton("打开目录", 864, 59, 86);
            btnOpen.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnOpen.Click += delegate { OpenDir(txtRoot.Text); };
            head.Controls.Add(btnOpen);

            Button btnReset = MakeButton("还原默认", 956, 59, 100);
            btnReset.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnReset.Click += delegate { LoadDefaults(); };
            head.Controls.Add(btnReset);

            Label l3 = new Label();
            l3.Text = "模型档位（三档主模型按显存择一；附加件与旧格式按需）";
            l3.ForeColor = CDim; l3.AutoSize = true; l3.Location = new Point(16, 94);
            head.Controls.Add(l3);

            pnlTiers = new Panel();
            pnlTiers.Bounds = new Rectangle(16, 114, 1040, 26);
            pnlTiers.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            pnlTiers.BackColor = Color.Transparent;
            head.Controls.Add(pnlTiers);

            foreach (StrataModelTier t in StrataModelsCatalog.Tiers())
            {
                CheckBox c = new CheckBox();
                c.Text = t.Label;
                c.AutoSize = true;
                c.Location = new Point(0, 3);
                c.ForeColor = CText; c.BackColor = Color.Transparent;
                c.Tag = t.Key; c.Checked = t.DefaultOn;
                c.CheckedChanged += delegate { RefreshFileList(); };
                pnlTiers.Controls.Add(c);
                _tierChecks.Add(c);
            }
            LayoutTiers();

            chkSha = new CheckBox();
            chkSha.Text = "下载后校验 SHA-256（仅官方 SHA256SUMS.txt 收录项；大文件耗时较长）";
            chkSha.AutoSize = true;
            chkSha.ForeColor = CDim; chkSha.BackColor = Color.Transparent;
            chkSha.Location = new Point(16, 146);
            head.Controls.Add(chkSha);

            lblNote = new Label();
            lblNote.AutoSize = false;
            lblNote.Bounds = new Rectangle(16, 172, 1040, 26);
            lblNote.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblNote.ForeColor = CWarn; lblNote.Font = new Font("Microsoft YaHei UI", 8f);
            lblNote.Text = StrataModelsCatalog.SiteNote();
            head.Controls.Add(lblNote);

            lblState = new Label();
            lblState.AutoSize = false;
            lblState.Bounds = new Rectangle(16, 198, 1040, 16);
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

            pb = new ProgressBar();
            pb.Bounds = new Rectangle(292, 12, 800, 18);
            pb.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            tools.Controls.Add(pb);

            Panel body = new Panel();
            body.Dock = DockStyle.Fill; body.BackColor = CBg; body.Padding = new Padding(16, 0, 16, 8);
            Controls.Add(body);

            lstFiles = new ListBox();
            lstFiles.Dock = DockStyle.Top; lstFiles.Height = 300;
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

        // 档位标签较长，按实测宽度换行排列
        void LayoutTiers()
        {
            int x = 0, y = 3, w = 0;
            try { w = pnlTiers.ClientSize.Width; } catch { w = 1040; }
            if (w <= 0) w = 1040;
            foreach (CheckBox c in _tierChecks)
            {
                int cw = TextRenderer.MeasureText(c.Text, c.Font).Width + 28;
                if (x > 0 && x + cw > w) { x = 0; y += 24; }
                c.Location = new Point(x, y);
                x += cw;
            }
            pnlTiers.Height = y + 22;
        }

        // ---------------- 状态 ----------------

        List<string> SelectedTierKeys()
        {
            List<string> l = new List<string>();
            foreach (CheckBox c in _tierChecks) if (c.Checked && c.Tag != null) l.Add((string)c.Tag);
            return l;
        }

        void LoadDefaults()
        {
            string root = StrataModelsCatalog.DefaultRoot();
            txtRoot.Text = root.Length > 0 ? root : "";
            LogLine("—— 模型仓库：" + StrataModelsCatalog.Repo + "（" + StrataModelsCatalog.Rev + "）");
            LogLine("落盘目录（推断）：" + root);
            LogLine("官方校验和仅覆盖 SHA256SUMS.txt 中 8 项；-v3 变体官方未收录，只按字节数核对。");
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
            string root = txtRoot.Text == null ? "" : txtRoot.Text.Trim();
            List<string> keys = SelectedTierKeys();

            foreach (StrataModelTier t in StrataModelsCatalog.Tiers())
            {
                bool on = keys.Contains(t.Key);
                lstFiles.Items.Add((on ? "▼ " : "   ") + "【" + t.Label + "】" + t.Desc);
                if (!on) continue;
                foreach (StrataModelFile f in t.Files)
                {
                    string full = "";
                    try { if (root.Length > 0) full = Path.Combine(root, f.RelPath.Replace('/', '\\')); } catch { }
                    string mark = " [?] ";
                    if (full.Length > 0)
                    {
                        long len = -1;
                        try { if (File.Exists(full)) len = new FileInfo(full).Length; } catch { }
                        if (len < 0) mark = " [缺] ";
                        else if (f.Size > 0 && len != f.Size) mark = " [不完整] ";
                        else mark = " [有] ";
                    }
                    lstFiles.Items.Add(mark + f.RelPath.PadRight(58) + FmtB(f.Size).PadLeft(9)
                        + "  " + (f.HasSha ? "SHA✓" : "SHA—") + "  " + f.Note);
                }
            }

            int present, expected; long bytes;
            StrataModelsCatalog.Analyze(root, keys, out present, out expected, out bytes);
            if (root.Length > 0)
            {
                string st = expected == 0 ? "未选档位" : (present == expected ? "完整" : (present > 0 ? "部分就绪" : "未安装"));
                SetState("状态：" + st + "  " + present + "/" + expected + " 项（" + FmtB(bytes) + "）；"
                    + "已选档位合计 " + FmtB(StrataModelsCatalog.BytesOf(keys)), 
                    expected > 0 && present == expected ? COk : CDim);
            }
            else SetState("落盘目录为空，无法分析或下载", CWarn);
        }

        // ---------------- 动作 ----------------

        bool Browse()
        {
            FolderBrowserDialog d = new FolderBrowserDialog();
            d.Description = "选择 Strata 专用模型落盘目录";
            try { if (Directory.Exists(txtRoot.Text)) d.SelectedPath = txtRoot.Text; } catch { }
            if (d.ShowDialog(this) != DialogResult.OK) return false;
            txtRoot.Text = d.SelectedPath;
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
            string root = txtRoot.Text == null ? "" : txtRoot.Text.Trim();
            List<string> keys = SelectedTierKeys();
            int present, expected; long bytes;
            string r = StrataModelsCatalog.Analyze(root, keys, out present, out expected, out bytes);
            LogLine("========== 路径分析：Strata 专用模型 ==========");
            foreach (string line in r.Split('\n'))
                if (line.Trim().Length > 0) LogLine(line.TrimEnd('\r'));
            RefreshFileList();
        }

        void StartDownload()
        {
            if (_busy) return;
            string root = txtRoot.Text == null ? "" : txtRoot.Text.Trim();
            if (root.Length == 0) { SetState("请先填写落盘目录", CWarn); return; }
            List<string> keys = SelectedTierKeys();
            if (keys.Count == 0) { SetState("请至少勾选一个档位", CWarn); return; }
            List<StrataModelFile> files = StrataModelsCatalog.FilesOf(keys);
            if (files.Count == 0) { SetState("未选中任何文件", CWarn); return; }

            long totalAll = StrataModelsCatalog.BytesOf(keys);
            bool doSha = chkSha.Checked;
            string site = StrataModelsCatalog.Site();

            EnginesEngine job = new EnginesEngine();
            job.Root = root;
            job.Log += delegate(string t) { UiLog(t); };
            _job = job;
            _busy = true;
            SetBusy(true);

            LogLine("========== 开始下载：Strata 专用模型（" + files.Count + " 个文件，合计 " + FmtB(totalAll) + "）==========");
            LogLine("站点：" + site);

            _worker = new Thread(delegate()
            {
                long doneBase = 0;
                bool ok = true;
                try
                {
                    foreach (StrataModelFile f in files)
                    {
                        if (job.Cancelled) { UiLog("已取消"); ok = false; break; }
                        string dest = Path.Combine(root, f.RelPath.Replace('/', '\\'));
                        string dir = Path.GetDirectoryName(dest);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        {
                            try { Directory.CreateDirectory(dir); } catch (Exception ex) { UiLog("目录不可写：" + ex.Message); ok = false; continue; }
                        }

                        long have = -1;
                        try { if (File.Exists(dest)) have = new FileInfo(dest).Length; } catch { }
                        if (have >= 0 && f.Size > 0 && have == f.Size)
                        {
                            UiLog("已存在且大小一致，跳过：" + f.RelPath);
                            doneBase += have;
                            UiProgress(doneBase, totalAll);
                            continue;
                        }

                        string url = StrataModelsCatalog.UrlOf(f, site);
                        long baseSnap = doneBase;
                        Action<long, long, double> pv = delegate(long d, long t, double sp) { UiProgress(baseSnap + d, totalAll); };
                        job.Progress += pv;
                        UiLog("—— " + f.RelPath + "（" + FmtB(f.Size) + (f.HasSha ? "，官方 SHA-256 可校验" : "，官方未收录校验和") + "）");
                        bool r;
                        try { r = job.FetchAbsolute(url, dest); }
                        finally { job.Progress -= pv; }

                        if (!r)
                        {
                            UiLog("下载失败：" + f.RelPath + "（可重试，.part 会保留续传）");
                            ok = false;
                            continue;
                        }

                        long len = -1;
                        try { len = new FileInfo(dest).Length; } catch { }
                        if (f.Size > 0 && len != f.Size)
                        {
                            UiLog("大小与清单不一致（实际 " + len + " / 清单 " + f.Size + "）；文件已保留未删除。");
                            ok = false;
                            continue;
                        }
                        doneBase += (len > 0 ? len : 0);
                        UiProgress(doneBase, totalAll);

                        if (doSha && f.HasSha)
                        {
                            UiLog("校验 SHA-256：" + f.RelPath + "（大文件需数分钟）");
                            string got = Sha256Of(dest);
                            if (string.Equals(got, f.Sha256, StringComparison.OrdinalIgnoreCase))
                                UiLog("SHA-256 一致：" + f.RelPath);
                            else
                            {
                                UiLog("SHA-256 不一致：" + f.RelPath + "（实际 " + got + " / 官方 " + f.Sha256 + "）；文件已保留未删除。");
                                ok = false;
                            }
                        }
                    }
                    UiLog(ok ? "========== 下载结束：全部完成 ==========" : "========== 下载结束：存在失败或校验不一致项 ==========");
                }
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

        static string Sha256Of(string path)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] h = sha.ComputeHash(fs);
                    System.Text.StringBuilder sb = new System.Text.StringBuilder(64);
                    foreach (byte b in h) sb.Append(b.ToString("x2"));
                    return sb.ToString();
                }
            }
            catch (Exception ex) { return "计算失败：" + ex.Message; }
        }

        void RequestCancel()
        {
            EnginesEngine j = _job;
            if (j == null) return;
            j.Cancelled = true;
            LogLine("已请求取消，等待当前读取块结束…");
        }

        void SetBusy(bool busy)
        {
            btnStart.Enabled = !busy;
            btnAnalyze.Enabled = !busy;
            btnBrowse.Enabled = !busy;
            chkSha.Enabled = !busy;
            foreach (CheckBox c in _tierChecks) c.Enabled = !busy;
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
                    SetState("下载中 " + FmtB(done) + " / " + FmtB(total), CDim);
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
            try { txtLog.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + s + "\r\n"); }
            catch { }
        }
    }
}
