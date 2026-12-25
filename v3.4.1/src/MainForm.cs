// LocModel Downloader v3.1.5 - UI
// v3.1.3：「开始下载」不再整段禁用按钮（仅提交/解析窗口用 _submitting 防重复点击）；_busy 与 btnCancel.Enabled 统一由 UpdateActionState 裁决；单实例互斥
// v3.1.2：在线搜索窗口可选「下载到主界面目录 / 自定义目录」+ 下载队列（串行排队）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LocModelDL
{
    // v3.1.2：一个下载任务（在线搜索窗口或主界面提交），队列里按提交顺序串行执行
    public sealed class DownloadJob
    {
        public string Repo = "";
        public string Quant = "";
        public string DestDir = "";      // 生效落盘基目录（已归一化为绝对路径）
        public string ModelsDir = "";    // 引擎 tempRoot 基准（= DestDir）
        public bool IsConvert;
        public string OutType = "";
        public long EstBytes;
        public List<DownloadItem> Items = new List<DownloadItem>();
        public List<string> SrcFiles = new List<string>();
        public List<long> SrcSizes = new List<long>();

        public string Key { get { return Repo + "|" + Quant + "|" + DestDir + (IsConvert ? "|c" : ""); } }

        public string Describe()
        {
            string s = Repo + " / " + Quant;
            if (IsConvert) s += "（源权重 + 本地转换）";
            return s + " → " + DestDir;
        }
    }

    public class MainForm : Form
    {
        // theme
        static readonly Color CBg = Color.FromArgb(24, 25, 28);
        static readonly Color CPanel = Color.FromArgb(35, 37, 42);
        static readonly Color CPanel2 = Color.FromArgb(43, 45, 51);
        static readonly Color CText = Color.FromArgb(228, 230, 235);
        static readonly Color CDim = Color.FromArgb(150, 155, 165);
        static readonly Color CAccent = Color.FromArgb(88, 132, 245);
        static readonly Color CLine = Color.FromArgb(56, 59, 66);
        // v3.1.0：复核通过（文件此前已下载完成）的行用绿色
        static readonly Color CExists = Color.FromArgb(126, 208, 148);

        LocModelInfo _info = new LocModelInfo();
        List<ModelEntry> _all = new List<ModelEntry>();
        List<ModelEntry> _view = new List<ModelEntry>();
        ModelEntry _sel;
        string _category = "image";
        bool _mismatchWarned = false;
        volatile bool _busy = false;
        // v3.1.3：提交/解析窗口（只用来防重复点击「开始下载」，不代表内核在跑）
        volatile bool _submitting = false;
        // v3.1.3：已点「取消下载」，等内核退出期间不再重复取消
        volatile bool _cancelling = false;
        DownloadEngine _eng;
        // v3.1.2：在线搜索窗口实例（任务执行中允许保持打开，便于连续提交多个任务）
        HubBrowserForm _hub;
        // v3.1.2：命令行自动化（--hubget / --conv / --hubcheck）不出汇总弹窗，避免脚本卡在对话框
        public static bool AutoQuiet = false;

        // ===== v3.1.2：下载队列（A 方案：串行排队，引擎侧仍是一次只跑一个任务）=====
        public const int QueueMax = 8;
        Queue<DownloadJob> _queue = new Queue<DownloadJob>();
        DownloadJob _current;
        Label lblQueue;
        Button btnClearQueue;
        int _batchDone = 0, _batchFail = 0, _batchCancel = 0;
        string _lastDoneDir = "";
        // 最近一次入队结果说明（在线搜索窗口取它回显）
        public string LastQueueNote = "";
        // 队列状态文本快照（自检用）
        public string LastQueueText = "";

        TextBox txtDir;
        TextBox txtSites;
        Label lblDirState;
        Label lblSiteState;
        // v3.0.0：并发分片下载
        ComboBox cboSeg;
        Label lblSegState;
        static readonly int[] SegValues = new int[] { 1, 2, 3, 4, 6, 8 };
        static readonly string[] SegItems = new string[] { "1（单连接）", "2 条连接", "3 条连接", "4 条连接（推荐）", "6 条连接", "8 条连接" };
        ListBox lstModels;
        Panel pnlDetail;
        Label lblTitle, lblOrg, lblDesc, lblRepo, lblSize, lblDepTitle, lblProgress;
        ComboBox cboQuant;
        ListBox lstDeps;
        Button btnDownload, btnCancel, btnOpen, btnRefresh, btnBrowse;
        ProgressBar pb;
        TextBox txtLog;
        Label lblStatus;
        ComboBox cboVer;
        Label lblVerState;
        // ===== v3.1.5 lip-begin：对口型子系统与配置只读查看入口（仅 3.6.5 可用）=====
        // 独立成段：这两个按钮与对应方法均以 lip-begin / lip-end 包裹，回滚时整段删除即可，
        // 不影响模型清单、详情区与下载内核。
        Button btnLipsync;
        Button btnCfgView;
        // ===== v3.1.5 lip-end =====
        // ===== v3.2.0 h3-begin：有声视频子系统入口（LocModel 3.7.1 新增）=====
        // 独立成段：按钮、AppendH3SiteNote、OpenH3 全部包裹在 h3-begin / h3-end 之间，
        // 回滚时整段删除，不影响模型清单、详情区、对口型子系统与下载内核。
        Button btnH3;
        // ===== v3.2.0 h3-end =====
        // ===== v3.3.0 engines-begin：引擎子系统入口（LocModel 3.8 新增：strata / magnitude）=====
        // 独立成段：按钮与 OpenEngines 全部包裹在 engines-begin / engines-end 之间，
        // 回滚时整段删除，不影响模型清单、详情区、有声视频、对口型子系统与下载内核。
        Button btnEng;
        // ===== v3.3.0 engines-end =====
        bool _verEventOn = false;
        string _ver = VersionStore.Load();
        LocModelProfile _profile = LocModelProfile.Get(VersionStore.Load());

        public MainForm()
        {
            Text = "LocModel 模型下载器 v3.4.1";
            Width = 1430; Height = 900;
            MinimumSize = new Size(1120, 760);
            BackColor = CBg; ForeColor = CText;
            Font = new Font("Microsoft YaHei UI", 9f);
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            DownloadConfig.Load();          // v3.0.0：并发分片下载配置（exe 同目录纯文本）
            BuildUI();
            txtSites.Text = SiteStore.Load();
            UpdateSegState();
            AppendLipsyncSiteNote();
            AppendH3SiteNote();             // v3.2.0：有声视频子系统站点注明（3.7.1 档位生效）
            FormClosing += delegate { try { SiteStore.Save(txtSites.Text); } catch { } };
            Shown += delegate { ReloadAll(true); };
        }

        void BuildUI()
        {
            // ===== 顶部：目录栏 =====
            Panel top = new Panel();
            top.Dock = DockStyle.Top; top.Height = 116; top.BackColor = CPanel; top.Padding = new Padding(16, 10, 16, 10);
            Controls.Add(top);

            Label l1 = new Label();
            l1.Text = "模型保存位置"; l1.ForeColor = CDim; l1.AutoSize = true; l1.Location = new Point(16, 12);
            top.Controls.Add(l1);

            txtDir = new TextBox();
            txtDir.Location = new Point(16, 34); txtDir.Width = 720; txtDir.Height = 26;
            txtDir.BackColor = CPanel2; txtDir.ForeColor = CText; txtDir.BorderStyle = BorderStyle.FixedSingle;
            txtDir.Font = new Font("Consolas", 9.5f);
            txtDir.TextChanged += delegate { OnDirChanged(); };
            top.Controls.Add(txtDir);

            btnBrowse = MakeButton("浏览…", 744, 33, 74);
            btnBrowse.Click += delegate { BrowseDir(); };
            top.Controls.Add(btnBrowse);

            btnRefresh = MakeButton("重新从 LocModel 获取", 826, 33, 168);
            btnRefresh.Click += delegate { ReloadAll(true); };
            top.Controls.Add(btnRefresh);

            btnOpen = MakeButton("打开目录", 1002, 33, 90);
            btnOpen.Click += delegate { OpenDir(); };
            top.Controls.Add(btnOpen);

            lblDirState = new Label();
            lblDirState.AutoSize = false; lblDirState.Location = new Point(16, 63); lblDirState.Width = 1080; lblDirState.Height = 18;
            lblDirState.ForeColor = CDim; lblDirState.Font = new Font("Microsoft YaHei UI", 8.5f);
            top.Controls.Add(lblDirState);

            // ===== 顶部第三行：LocModel 版本选择（v2.3 新增）=====
            Label lVer = new Label();
            lVer.Text = "LocModel 版本"; lVer.ForeColor = CDim; lVer.AutoSize = true; lVer.Location = new Point(16, 90);
            top.Controls.Add(lVer);

            cboVer = new ComboBox();
            cboVer.DropDownStyle = ComboBoxStyle.DropDownList;
            cboVer.Bounds = new Rectangle(104, 86, 180, 24);
            cboVer.BackColor = CPanel2; cboVer.ForeColor = CText; cboVer.FlatStyle = FlatStyle.Flat;
            foreach (string v in LocModelProfile.Versions) cboVer.Items.Add(LocModelProfile.LabelOf(v));
            int vi = Array.IndexOf(LocModelProfile.Versions, _ver);
            if (vi < 0) vi = 0;
            cboVer.SelectedIndex = vi;
            cboVer.SelectedIndexChanged += delegate { OnVersionChanged(); };
            top.Controls.Add(cboVer);

            lblVerState = new Label();
            lblVerState.AutoSize = false; lblVerState.Bounds = new Rectangle(296, 90, 560, 18);
            lblVerState.ForeColor = CDim; lblVerState.Font = new Font("Microsoft YaHei UI", 8.5f);
            lblVerState.Text = "切换后按该版本重新加载模型清单与落盘规则；下载与校验内核不随版本变化";
            top.Controls.Add(lblVerState);

            // ===== v3.1.5 lip-begin：3.6.5 专属入口（配置只读查看 / 对口型模型）=====
            btnCfgView = MakeButton("配置只读查看", 862, 88, 118);
            btnCfgView.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnCfgView.Click += delegate { OpenSettingsView(); };
            top.Controls.Add(btnCfgView);

            btnLipsync = MakeButton("对口型模型", 986, 88, 106);
            btnLipsync.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnLipsync.Click += delegate { OpenLipsync(); };
            top.Controls.Add(btnLipsync);
            // ===== v3.1.5 lip-end =====

            // ===== v3.2.0 h3-begin：有声视频入口（3.7.1 可用，其他档位点了会提示最低版本）=====
            btnH3 = MakeButton("有声视频模型", 1100, 88, 118);
            btnH3.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnH3.Click += delegate { OpenH3(); };
            top.Controls.Add(btnH3);
            // ===== v3.2.0 h3-end =====

            // ===== v3.3.0 engines-begin：引擎子系统入口（3.8 可用，其他档位点了会提示最低版本）=====
            btnEng = MakeButton("引擎子系统", 1226, 88, 118);
            btnEng.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnEng.Click += delegate { OpenEngines(); };
            top.Controls.Add(btnEng);
            // ===== v3.3.0 engines-end =====

            _verEventOn = true;

            // ===== 顶部第二行：下载站点（v2.2：默认 hf-mirror.com，可自定义多个，下载前自动测速择优）=====
            Panel site = new Panel();
            site.Dock = DockStyle.Top; site.Height = 124; site.BackColor = CPanel; site.Padding = new Padding(16, 6, 16, 6);
            Controls.Add(site);

            Label l2 = new Label();
            l2.Text = "下载站点（可填多个：每行一个或用逗号分隔；下载前自动测速，最快的线路优先使用）";
            l2.ForeColor = CDim; l2.AutoSize = true; l2.Location = new Point(16, 6);
            l2.Font = new Font("Microsoft YaHei UI", 8.5f);
            site.Controls.Add(l2);

            txtSites = new TextBox();
            txtSites.Multiline = true; txtSites.ScrollBars = ScrollBars.Vertical;
            txtSites.Bounds = new Rectangle(16, 26, 720, 48);
            txtSites.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            txtSites.BackColor = CPanel2; txtSites.ForeColor = CText; txtSites.BorderStyle = BorderStyle.FixedSingle;
            txtSites.Font = new Font("Consolas", 9f);
            site.Controls.Add(txtSites);

            Button btnSiteTest = MakeButton("测速预览", 744, 25, 96);
            btnSiteTest.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnSiteTest.Click += delegate { PreviewSites(); };
            site.Controls.Add(btnSiteTest);

            Button btnSiteReset = MakeButton("恢复默认", 848, 25, 88);
            btnSiteReset.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnSiteReset.Click += delegate
            {
                txtSites.Text = SiteStore.DefaultSite;
                SiteStore.Save(txtSites.Text);
                lblSiteState.Text = "已恢复默认站点：" + SiteStore.DefaultSite;
            };
            site.Controls.Add(btnSiteReset);

            lblSiteState = new Label();
            lblSiteState.AutoSize = false;
            lblSiteState.Bounds = new Rectangle(16, 76, 1076, 16);
            lblSiteState.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblSiteState.ForeColor = CDim; lblSiteState.Font = new Font("Microsoft YaHei UI", 8f);
            lblSiteState.Text = "只使用本栏位里的站点（下载 / 在线搜索 / 测速一致）；留空则用默认 " + SiteStore.DefaultSite + "。修改后自动保存，不再内置其它站点兜底。";
            site.Controls.Add(lblSiteState);

            // ===== v3.0.0：并发分片下载（Range 多连接）=====
            Label lSeg = new Label();
            lSeg.Text = "并发连接数";
            lSeg.ForeColor = CDim; lSeg.AutoSize = true; lSeg.Location = new Point(16, 101);
            lSeg.Font = new Font("Microsoft YaHei UI", 8.5f);
            site.Controls.Add(lSeg);

            cboSeg = new ComboBox();
            cboSeg.DropDownStyle = ComboBoxStyle.DropDownList;
            cboSeg.FlatStyle = FlatStyle.Flat;
            cboSeg.Bounds = new Rectangle(88, 97, 120, 24);
            cboSeg.BackColor = CPanel2; cboSeg.ForeColor = CText;
            foreach (string s in SegItems) cboSeg.Items.Add(s);
            cboSeg.SelectedIndex = SegIndex(DownloadConfig.Connections);
            cboSeg.SelectedIndexChanged += delegate { OnSegChanged(); };
            site.Controls.Add(cboSeg);

            lblSegState = new Label();
            lblSegState.AutoSize = false;
            lblSegState.Bounds = new Rectangle(220, 101, 972, 18);
            lblSegState.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblSegState.ForeColor = CDim; lblSegState.Font = new Font("Microsoft YaHei UI", 8f);
            site.Controls.Add(lblSegState);

            // ===== 左侧分类 =====
            Panel left = new Panel();
            left.Dock = DockStyle.Left; left.Width = 176; left.BackColor = CPanel; left.Padding = new Padding(10, 12, 10, 10);
            Controls.Add(left);

            string[] cats = new string[] { "图像模型", "视频模型", "语言 / 推理", "全部" };
            int y = 12;
            foreach (string c in cats)
            {
                Button b = MakeButton(c, 10, y, 156);
                b.Tag = c;
                b.Height = 38;
                b.Click += delegate(object s, EventArgs e)
                {
                    Button bb = (Button)s;
                    SetCategory((string)bb.Tag);
                };
                left.Controls.Add(b);
                y += 46;
            }

            Label tip = new Label();
            tip.Text = "下载规则与 LocModel\n自带下载页一致：\n· 语言模型 → {目录}\\{owner}__{repo}\\\n· 图像/视频 → {目录}\\image\\{模型名}\\\n· 共享依赖 → {目录}\\image\\common\\";
            tip.ForeColor = CDim; tip.AutoSize = false; tip.Bounds = new Rectangle(10, y + 16, 156, 190);
            tip.Font = new Font("Microsoft YaHei UI", 8f);
            left.Controls.Add(tip);

            // v2.4：在线搜索入口（等价 LocModel「搜索」选项卡）
            Button btnHub = MakeButton("在线搜索模型 …", 10, y + 214, 156);
            btnHub.Height = 40;
            btnHub.BackColor = CAccent; btnHub.ForeColor = Color.White;
            btnHub.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            btnHub.Click += delegate { OpenHubBrowser(); };
            left.Controls.Add(btnHub);

            // ===== 底部日志 =====
            Panel bottom = new Panel();
            // v3.1.2：日志区上方加「下载队列」一行，面板加高 34px
            bottom.Dock = DockStyle.Bottom; bottom.Height = 184; bottom.BackColor = CPanel;
            Controls.Add(bottom);

            Label lt = new Label();
            lt.Text = "运行日志"; lt.ForeColor = CDim; lt.AutoSize = true; lt.Location = new Point(14, 6);
            bottom.Controls.Add(lt);

            // v3.1.2：下载队列状态 + 清空队列
            lblQueue = new Label();
            lblQueue.AutoSize = false; lblQueue.Bounds = new Rectangle(88, 4, 780, 20);
            lblQueue.ForeColor = CAccent; lblQueue.Font = new Font("Microsoft YaHei UI", 8.5f);
            lblQueue.Text = "下载队列：空闲（最多排 " + QueueMax + " 个）";
            bottom.Controls.Add(lblQueue);

            btnClearQueue = MakeButton("清空队列", 878, 1, 94);
            btnClearQueue.Height = 24;
            btnClearQueue.Enabled = false;
            btnClearQueue.Click += delegate { ClearQueue(); };
            bottom.Controls.Add(btnClearQueue);

            txtLog = new TextBox();
            txtLog.Multiline = true; txtLog.ScrollBars = ScrollBars.Vertical; txtLog.ReadOnly = true;
            txtLog.Dock = DockStyle.Bottom; txtLog.Height = 120;
            txtLog.BackColor = Color.FromArgb(18, 19, 22); txtLog.ForeColor = Color.FromArgb(170, 200, 170);
            txtLog.BorderStyle = BorderStyle.None; txtLog.Font = new Font("Consolas", 8.5f);
            bottom.Controls.Add(txtLog);

            // ===== 中间模型列表 =====
            Panel mid = new Panel();
            mid.Dock = DockStyle.Left; mid.Width = 342; mid.BackColor = CBg; mid.Padding = new Padding(10, 10, 6, 8);
            Controls.Add(mid);

            lblStatus = new Label();
            lblStatus.Dock = DockStyle.Top; lblStatus.Height = 24; lblStatus.ForeColor = CDim;
            lblStatus.Font = new Font("Microsoft YaHei UI", 8.5f);
            lblStatus.Text = "正在从 LocModel 获取…";
            mid.Controls.Add(lblStatus);

            lstModels = new ListBox();
            lstModels.Dock = DockStyle.Fill;
            lstModels.BackColor = CBg; lstModels.ForeColor = CText; lstModels.BorderStyle = BorderStyle.None;
            lstModels.DrawMode = DrawMode.OwnerDrawFixed; lstModels.ItemHeight = 62;
            lstModels.IntegralHeight = false;
            lstModels.DrawItem += DrawModelItem;
            lstModels.SelectedIndexChanged += delegate { OnSelectModel(); };
            mid.Controls.Add(lstModels);

            // ===== 右侧详情 =====
            pnlDetail = new Panel();
            pnlDetail.Dock = DockStyle.Fill; pnlDetail.BackColor = CBg; pnlDetail.Padding = new Padding(18, 12, 18, 8);
            pnlDetail.AutoScroll = true;
            Controls.Add(pnlDetail);
            pnlDetail.BringToFront();

            lblTitle = new Label();
            lblTitle.AutoSize = false; lblTitle.Bounds = new Rectangle(18, 14, 700, 34);
            lblTitle.Font = new Font("Microsoft YaHei UI", 16f, FontStyle.Bold); lblTitle.ForeColor = CText;
            pnlDetail.Controls.Add(lblTitle);

            lblOrg = new Label();
            lblOrg.AutoSize = false; lblOrg.Bounds = new Rectangle(20, 50, 700, 22);
            lblOrg.ForeColor = CDim; lblOrg.Font = new Font("Microsoft YaHei UI", 9f);
            pnlDetail.Controls.Add(lblOrg);

            lblDesc = new Label();
            // v2.4.2：LocModel 3.5 起详情面板多一行「模型规格：…」，描述区加高 22px，下方控件整体下移
            lblDesc.AutoSize = false; lblDesc.Bounds = new Rectangle(20, 80, 700, 88);
            lblDesc.ForeColor = CText; lblDesc.Font = new Font("Microsoft YaHei UI", 9.5f);
            pnlDetail.Controls.Add(lblDesc);

            lblRepo = new Label();
            lblRepo.AutoSize = false; lblRepo.Bounds = new Rectangle(20, 172, 700, 20);
            lblRepo.ForeColor = Color.FromArgb(120, 180, 255); lblRepo.Font = new Font("Consolas", 9f);
            pnlDetail.Controls.Add(lblRepo);

            Label lq = new Label();
            lq.Text = "量化档"; lq.AutoSize = true; lq.Location = new Point(20, 204); lq.ForeColor = CDim;
            pnlDetail.Controls.Add(lq);

            cboQuant = new ComboBox();
            cboQuant.DropDownStyle = ComboBoxStyle.DropDownList;
            cboQuant.Bounds = new Rectangle(80, 200, 220, 26);
            cboQuant.BackColor = CPanel2; cboQuant.ForeColor = CText; cboQuant.FlatStyle = FlatStyle.Flat;
            cboQuant.SelectedIndexChanged += delegate { OnQuantChanged(); };
            pnlDetail.Controls.Add(cboQuant);

            lblSize = new Label();
            lblSize.AutoSize = false; lblSize.Bounds = new Rectangle(316, 204, 460, 20);
            lblSize.ForeColor = CDim; lblSize.Font = new Font("Microsoft YaHei UI", 8.5f);
            pnlDetail.Controls.Add(lblSize);

            btnDownload = MakeButton("开始下载", 20, 236, 130);
            btnDownload.BackColor = CAccent; btnDownload.ForeColor = Color.White; btnDownload.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            btnDownload.Height = 36;
            btnDownload.Click += delegate { StartDownload(); };
            pnlDetail.Controls.Add(btnDownload);

            btnCancel = MakeButton("取消下载", 160, 236, 104);
            btnCancel.Height = 36; btnCancel.Enabled = false;
            btnCancel.Click += delegate { RequestCancel(); };
            pnlDetail.Controls.Add(btnCancel);

            pb = new ProgressBar();
            pb.Bounds = new Rectangle(20, 280, 700, 14);
            pb.Style = ProgressBarStyle.Continuous;
            pnlDetail.Controls.Add(pb);

            lblProgress = new Label();
            lblProgress.AutoSize = false; lblProgress.Bounds = new Rectangle(20, 298, 700, 20);
            lblProgress.ForeColor = CDim; lblProgress.Font = new Font("Consolas", 8.5f);
            pnlDetail.Controls.Add(lblProgress);

            lblDepTitle = new Label();
            lblDepTitle.AutoSize = false; lblDepTitle.Bounds = new Rectangle(20, 328, 700, 20);
            lblDepTitle.ForeColor = CDim; lblDepTitle.Text = "本次将下载的文件";
            pnlDetail.Controls.Add(lblDepTitle);

            lstDeps = new ListBox();
            lstDeps.Bounds = new Rectangle(20, 352, 700, 190);
            lstDeps.BackColor = CPanel; lstDeps.ForeColor = CText; lstDeps.BorderStyle = BorderStyle.None;
            lstDeps.Font = new Font("Consolas", 8.5f);
            lstDeps.HorizontalScrollbar = true;
            // v3.1.0：自绘每条，已复核存在的文件用绿色
            lstDeps.DrawMode = DrawMode.OwnerDrawFixed;
            lstDeps.ItemHeight = (int)Math.Ceiling(lstDeps.Font.GetHeight()) + 4;
            lstDeps.DrawItem += LstDeps_DrawItem;
            pnlDetail.Controls.Add(lstDeps);

            Resize += delegate { LayoutDetail(); };

            // 停靠顺序：top 最先、Fill 最后
            pnlDetail.BringToFront();
            mid.SendToBack();
            left.SendToBack();
            bottom.SendToBack();
            site.SendToBack();     // v2.2：站点栏紧随目录栏，位于各类列表之上
            top.SendToBack();
        }

        Button MakeButton(string text, int x, int y, int w)
        {
            Button b = new Button();
            b.Text = text; b.Bounds = new Rectangle(x, y, w, 26);
            b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = CLine;
            b.BackColor = CPanel2; b.ForeColor = CText;
            b.Cursor = Cursors.Hand;
            return b;
        }

        // ============ v2.4 在线搜索（等价 LocModel「搜索」选项卡）============
        public string ModelsDir { get { return txtDir == null ? "" : txtDir.Text.Trim(); } }
        public bool IsDownloading { get { return _busy || _current != null || _queue.Count > 0; } }
        public void SetModelsDir(string d) { if (txtDir != null && !string.IsNullOrEmpty(d)) { txtDir.Text = d; try { Directory.CreateDirectory(d); } catch { } } }

        // v2.4.2：--uicheck 预览用，程序化选中模型（仅自检/截图，不影响正常交互）
        public void PreviewSelect(int index)
        {
            if (lstModels == null || index < 0 || index >= lstModels.Items.Count) return;
            lstModels.SelectedIndex = index;
            Application.DoEvents();
        }

        void OpenHubBrowser()
        {
            // v3.1.2：任务执行中也可以打开 —— 提交的任务会进队列，串行执行
            if (_hub != null) { _hub.Activate(); return; }
            SaveSitesAndApply();
            HubBrowserForm f = new HubBrowserForm(this);
            _hub = f;
            try { f.ShowDialog(this); }
            finally { _hub = null; }
        }

        // 在线搜索结果 → 复用本窗口的测速/进度/续传/校验内核
        public bool DownloadFromHub(string repo, string quantName, IList<string> files, IList<long> sizes)
        {
            return DownloadFromHub(repo, quantName, files, sizes, null);
        }

        // v3.1.2：destDir 为空 → 落主界面模型目录；非空 → 落该目录（不改主界面设置）
        public bool DownloadFromHub(string repo, string quantName, IList<string> files, IList<long> sizes, string destDir)
        {
            LastQueueNote = "";
            if (files == null || files.Count == 0) { MessageBox.Show(this, "没有可下载的文件", "清单为空"); return false; }
            string baseDir = HubDestStore.EffDir(ModelsDir, destDir);
            if (string.IsNullOrEmpty(baseDir)) { MessageBox.Show(this, "请先在主界面设置模型保存位置", "缺少目录"); return false; }
            try { if (!Directory.Exists(baseDir)) Directory.CreateDirectory(baseDir); } catch { }

            string mainDir;
            List<DownloadItem> list = BuildHubItems(repo, quantName, files, sizes, baseDir, out mainDir);

            DownloadJob j = new DownloadJob();
            j.Repo = repo; j.Quant = quantName; j.DestDir = baseDir; j.ModelsDir = baseDir;
            j.Items = list;
            string note;
            if (!EnqueueJob(j, out note))
            {
                LastQueueNote = note;
                MessageBox.Show(this, note, "未提交");
                return false;
            }
            LastQueueNote = note;
            Log("在线搜索下载：" + repo + " / " + quantName + "（" + list.Count + " 个文件）→ " + mainDir + "；" + note);
            return true;
        }

        // v3.1.2：在线搜索清单 → 下载项（落盘规则与 LocModel 语言模型一致：{基目录}\{owner}__{repo}\）
        List<DownloadItem> BuildHubItems(string repo, string quantName, IList<string> files, IList<long> sizes, string baseDir, out string mainDir)
        {
            mainDir = HubDestStore.ModelDirOf(baseDir, repo);
            try { if (!Directory.Exists(mainDir)) Directory.CreateDirectory(mainDir); } catch { }
            List<DownloadItem> list = new List<DownloadItem>();
            for (int i = 0; i < files.Count; i++)
            {
                DownloadItem it = new DownloadItem();
                it.Repo = repo; it.Path = files[i];
                it.DestPath = Path.Combine(mainDir, BaseName(files[i]));
                it.ExpectedSize = (sizes != null && i < sizes.Count && sizes[i] > 0) ? sizes[i] : -1;
                it.Label = repo + " / " + quantName + " / " + BaseName(files[i]);
                list.Add(it);
            }
            return list;
        }

        // 没有 GGUF 的仓库：先下载 safetensors 源权重，下载完成后本地转换 + 量化
        public bool DownloadAndConvert(string repo, string quantName, IList<string> files, IList<long> sizes, string outType, long estBytes)
        {
            return DownloadAndConvert(repo, quantName, files, sizes, outType, estBytes, null);
        }

        // v3.1.2：destDir 为空 → 落主界面模型目录；非空 → 落该目录（不改主界面设置）
        public bool DownloadAndConvert(string repo, string quantName, IList<string> files, IList<long> sizes, string outType, long estBytes, string destDir)
        {
            LastQueueNote = "";
            if (files == null || files.Count == 0) { MessageBox.Show(this, "没有可下载的源文件", "清单为空"); return false; }
            string baseDir = HubDestStore.EffDir(ModelsDir, destDir);
            if (string.IsNullOrEmpty(baseDir)) { MessageBox.Show(this, "请先在主界面设置模型保存位置", "缺少目录"); return false; }
            try { if (!Directory.Exists(baseDir)) Directory.CreateDirectory(baseDir); } catch { }

            DownloadJob j = new DownloadJob();
            j.Repo = repo; j.Quant = quantName; j.DestDir = baseDir; j.ModelsDir = baseDir;
            j.IsConvert = true; j.OutType = outType; j.EstBytes = estBytes;
            j.SrcFiles = new List<string>();
            for (int i = 0; i < files.Count; i++) j.SrcFiles.Add(files[i]);
            j.SrcSizes = new List<long>();
            for (int i = 0; i < files.Count; i++)
                j.SrcSizes.Add((sizes != null && i < sizes.Count && sizes[i] > 0) ? sizes[i] : -1);

            string note;
            if (!EnqueueJob(j, out note))
            {
                LastQueueNote = note;
                MessageBox.Show(this, note, "未提交");
                return false;
            }
            LastQueueNote = note;
            Log("下载并转换：" + repo + " / " + quantName + "（源 " + j.SrcFiles.Count + " 个文件）→ " + baseDir + "；" + note);
            return true;
        }

        // v3.1.2：转换任务的执行体 —— 排队被调度到才做空间预检、小文件直取与源权重下载
        void RunConvertJob(DownloadJob j)
        {
            string repo = j.Repo, quantName = j.Quant, outType = j.OutType;
            string mainDir = HubDestStore.ModelDirOf(j.DestDir, repo);
            string srcDir = Path.Combine(mainDir, "_source");
            try { if (!Directory.Exists(mainDir)) Directory.CreateDirectory(mainDir); } catch { }
            try { if (!Directory.Exists(srcDir)) Directory.CreateDirectory(srcDir); } catch { }

            long srcBytes = 0;
            List<DownloadItem> list = new List<DownloadItem>();
            List<string> tiny = new List<string>();
            for (int i = 0; i < j.SrcFiles.Count; i++)
            {
                long sz = (i < j.SrcSizes.Count) ? j.SrcSizes[i] : -1;
                // 内核 Verify 把 <512B 当错误响应丢弃，元数据小文件改走轻量 GET（见 CatalogService.FetchSmallFile）
                if (sz > 0 && sz < 512) { tiny.Add(j.SrcFiles[i]); continue; }
                DownloadItem it = new DownloadItem();
                it.Repo = repo; it.Path = j.SrcFiles[i];
                it.DestPath = Path.Combine(srcDir, BaseName(j.SrcFiles[i]));
                it.ExpectedSize = sz;
                it.Label = repo + " / 源权重 / " + BaseName(j.SrcFiles[i]);
                if (it.ExpectedSize > 0) srcBytes += it.ExpectedSize;
                list.Add(it);
            }

            // 空间预检：源权重 + f16 中间产物（≈源大小）+ 目标 GGUF
            long need = srcBytes + srcBytes + (j.EstBytes > 0 ? j.EstBytes : srcBytes / 2);
            try
            {
                DriveInfo di = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(j.DestDir)));
                if (need > 0 && di.AvailableFreeSpace < need)
                {
                    DialogResult dr = MessageBox.Show(this,
                        "下载源权重、转换和量化一共需要约 " + GB(need) + "，\n目标目录所在盘只剩 " + GB(di.AvailableFreeSpace) + "。\n\n继续可能中途失败，是否仍要继续？",
                        "空间不足", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                    if (dr != DialogResult.Yes)
                    {
                        Log("用户放弃：空间不足，本任务跳过");
                        FinishJob(false, true);
                        return;
                    }
                }
                else if (need > 0) Log("空间预检：需要约 " + GB(need) + "，目标盘剩余 " + GB(di.AvailableFreeSpace));
            }
            catch { }

            Log("下载并转换：" + repo + " / " + quantName + "（源 " + list.Count + " 个文件，" + GB(srcBytes) + "）→ " + srcDir);
            lblDepsRefresh(list);

            List<string> local = new List<string>();
            foreach (DownloadItem it in list) local.Add(it.DestPath);
            foreach (string p in tiny)
            {
                string dp = Path.Combine(srcDir, BaseName(p));
                string terr;
                if (CatalogService.FetchSmallFile(repo, p, dp, out terr)) { local.Add(dp); Log("小文件直取：" + BaseName(p)); }
                else Log("小文件获取失败：" + BaseName(p) + "（" + terr + "）");
            }
            string outDir = mainDir;
            if (list.Count == 0)
            {
                Log("源清单里只有元数据小文件，直接进入转换");
                StartConvert(repo, quantName, outType, srcDir, outDir, local);
                return;
            }
            RunDownload(list, j.DestDir, delegate(bool ok)
            {
                if (!ok)
                {
                    Log("源权重未全部下载成功，转换不启动；再次提交只会补下未完成的文件");
                    FinishJob(false, false);
                    return;
                }
                StartConvert(repo, quantName, outType, srcDir, outDir, local);
            });
        }

        void StartConvert(string repo, string quantName, string outType, string srcDir, string outDir, List<string> localFiles)
        {
            // v3.1.3：转换进场只写 _busy，按钮状态交给统一裁决
            _busy = true; _cancelling = false;
            UpdateActionState();
            pb.Value = 0; pb.Style = ProgressBarStyle.Marquee;
            lblProgress.Text = "正在本地转换 " + quantName + " …";
            Log("=== 开始转换 " + repo + " → " + quantName + " ===");

            ConvertRequest req = new ConvertRequest();
            req.Repo = repo; req.QuantName = quantName; req.OutType = outType;
            req.OutDir = outDir; req.SourceFiles = new List<string>(localFiles);

            ThreadPool.QueueUserWorkItem(delegate
            {
                ConvertOutcome oc = ConvertService.Run(req, delegate(string s)
                {
                    try { BeginInvoke((MethodInvoker)delegate { Log(s); }); } catch { }
                });
                try
                {
                    Invoke((MethodInvoker)delegate
                    {
                        pb.Style = ProgressBarStyle.Continuous;
                        // v3.1.3：_busy 与按钮状态由 FinishJob 统一收口，此处不再无条件赋值
                        if (oc.Ok)
                        {
                            pb.Value = 100; lblProgress.Text = "转换完成";
                            Log("=== 转换完成：" + oc.GgufPath + " ===");
                            long srcSize = 0;
                            foreach (string f in localFiles) { try { srcSize += new FileInfo(f).Length; } catch { } }
                            DialogResult dr = DialogResult.No;
                            if (!AutoQuiet)
                                dr = MessageBox.Show(this,
                                "转换完成：\n" + oc.GgufPath + "\n\n是否删除已下载的原始权重（约 " + GB(srcSize) + "）以释放空间？",
                                "转换完成", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                            if (dr == DialogResult.Yes)
                            {
                                int n = 0; long freed = 0;
                                foreach (string f in localFiles)
                                {
                                    try { long sz = new FileInfo(f).Length; File.Delete(f); freed += sz; n++; }
                                    catch { }
                                }
                                Log("已删除 " + n + " 个原始文件，释放 " + GB(freed));
                                try { if (Directory.Exists(srcDir) && Directory.GetFiles(srcDir).Length == 0) Directory.Delete(srcDir); } catch { }
                            }
                            FinishJob(true, false);
                        }
                        else
                        {
                            pb.Value = 0; lblProgress.Text = "转换失败";
                            Log("=== 转换失败：" + oc.Err + " ===");
                            if (!AutoQuiet)
                                MessageBox.Show(this, "转换失败：\n" + oc.Err + "\n\n源权重已保留在：\n" + srcDir, "转换失败");
                            FinishJob(false, false);
                        }
                    });
                }
                catch { }
            });
        }

        static string SafeSeg(string s)
        {
            StringBuilder sb = new StringBuilder();
            char[] bad = Path.GetInvalidFileNameChars();
            foreach (char c in s) sb.Append(Array.IndexOf(bad, c) >= 0 ? '_' : c);
            string r = sb.ToString().Trim().TrimEnd('.');
            return r.Length == 0 ? "model" : r;
        }

        // ============ v2.2 下载站点 ============
        List<string> ParseSites()
        {
            List<string> ok = SiteStore.Normalize(SiteStore.Parse(txtSites == null ? null : txtSites.Text));
            if (ok.Count == 0) ok.Add(SiteStore.DefaultSite);
            return ok;
        }

        // 归一化后回写输入框、落盘，并同步进 HF 解析链
        List<string> SaveSitesAndApply()
        {
            List<string> ok = ParseSites();
            string body = string.Join("\r\n", ok.ToArray());
            if (txtSites.Text != body) txtSites.Text = body;
            SiteStore.Save(body);
            CatalogService.SetHfBases(ok);
            return ok;
        }

        static string HostOf(string baseUrl)
        {
            try { return new Uri(baseUrl).Host; } catch { return baseUrl; }
        }

        void ShowSiteState(List<SiteSpeed> ranked, string prefix)
        {
            StringBuilder sb = new StringBuilder();
            foreach (SiteSpeed s in ranked)
            {
                if (sb.Length > 0) sb.Append("   |   ");
                sb.Append(HostOf(s.Base)).Append(" ").Append(s.Ok ? s.Human() : "不可用");
            }
            string txt = prefix + sb.ToString();
            if (txt.Length > 190) txt = txt.Substring(0, 190) + " …";
            lblSiteState.Text = txt;
        }

        // 测速结果 → 线路顺序：只取「下载站点」栏位里的站点，按速度优先
        // v3.1.1：不再把内置线路垫后兜底 —— 栏位里没写的站点一律不用
        static List<string> RankToOrder(List<SiteSpeed> ranked)
        {
            List<string> order = new List<string>();
            foreach (SiteSpeed r in ranked) if (!order.Contains(r.Base)) order.Add(r.Base);
            DownloadEngine.SetMirrors(order);
            return order;
        }

        // ===== v3.0.0：并发分片下载（Range 多连接）=====
        static int SegIndex(int conns)
        {
            int best = 0;
            for (int i = 0; i < SegValues.Length; i++) if (SegValues[i] == conns) { best = i; break; }
            if (SegValues[best] != conns) best = 3;      // 配置里是 5、7 之类的值时，界面落到「4 条连接」
            return best;
        }

        void OnSegChanged()
        {
            int i = cboSeg == null ? -1 : cboSeg.SelectedIndex;
            if (i < 0 || i >= SegValues.Length) i = 3;
            DownloadConfig.SetConnections(SegValues[i]);
            UpdateSegState();
            Log("并发连接数已设为 " + DownloadConfig.Connections
                + (DownloadConfig.SegmentEnabled ? "（Range 分片下载，单文件 ≥ " + DownloadConfig.MinSegMB + " MB 才拆分）" : "（单连接下载）"));
        }

        void UpdateSegState()
        {
            if (lblSegState == null) return;
            if (!DownloadConfig.SegmentEnabled)
                lblSegState.Text = "已关闭分片：退回 v2.4.x 单连接内核；命令行可用 --setconn N 切换。";
            else
                lblSegState.Text = "Range 多连接分片下载：单文件 ≥ " + DownloadConfig.MinSegMB + " MB 才拆分，最多 "
                    + DownloadConfig.Connections + " 条连接；服务器不支持 Range 或文件过小时自动回退单连接。改动立即生效并保存到 "
                    + DownloadConfig.CfgPath;
        }

        // 无模型可下载时用公开的小文件路径做同构测速
        void PreviewSites()
        {
            if (_busy) { Log("任务执行中，无法测速预览"); return; }
            List<string> sites = SaveSitesAndApply();
            string probe = SiteProbe.PreviewProbePath;
            lblSiteState.Text = "正在测速 " + sites.Count + " 个站点…";
            Log("开始测速预览（" + sites.Count + " 个站点，探测文件 " + probe + "）");
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<SiteSpeed> ranked = SiteProbe.Rank(sites, probe, 3, delegate(string s)
                {
                    try { BeginInvoke((MethodInvoker)delegate { Log(s); }); } catch { }
                });
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        ShowSiteState(ranked, "测速：");
                        List<string> order = RankToOrder(ranked);
                        Log("测速完成，线路顺序：" + string.Join(" → ", order.ToArray()));
                    });
                }
                catch { }
            });
        }

        // 用本批任务里最大的文件当测速目标，测速结果与真实下载同构
        static string PickProbePath(List<DownloadItem> list)
        {
            string best = null;
            long bestSize = long.MinValue;
            foreach (DownloadItem it in list)
            {
                if (it.ExpectedSize > bestSize) { bestSize = it.ExpectedSize; best = it.UrlPath; }
            }
            if (best == null && list.Count > 0) best = list[0].UrlPath;
            return best;
        }

        void LayoutDetail()
        {
            int w = pnlDetail.ClientSize.Width - 46;
            if (w < 400) w = 400;
            lblTitle.Width = w; lblOrg.Width = w; lblDesc.Width = w; lblRepo.Width = w;
            lblSize.Width = w - 300;
            pb.Width = w; lblProgress.Width = w; lblDepTitle.Width = w; lstDeps.Width = w;
        }

        // ============ 版本切换（v2.3）============
        // ===== v3.1.5 lip-begin：对口型子系统 + 配置只读查看（整段可删，回滚安全）=====
        // 站点注明：2026-11-28 实测 hf-mirror.com 对对口型全部 18 个权重文件均 200 且字节与清单一致，
        // 即默认站点已涵盖 → 按用户要求「涵盖则不调整」，站点栏位内容一字不改（不新增行、不写注释行），
        // 只在栏位下方的状态文字里补一句说明，避免动到唯一的线路来源。
        void AppendLipsyncSiteNote()
        {
            try
            {
                if (_profile == null || !_profile.HasLipsync) return;
                if (lblSiteState == null) return;
                string t = lblSiteState.Text == null ? "" : lblSiteState.Text;
                if (t.IndexOf("对口型模型用") >= 0) return;
                lblSiteState.Text = t + "（对口型模型用：实测 " + SiteStore.DefaultSite
                    + " 已涵盖其全部权重，站点栏位无需增改；程序包走 github.com，人声分离模型走 dl.fbaipublicfiles.com，均为绝对地址）";
            }
            catch { }
        }

        void OpenLipsync()
        {
            try
            {
                string variant = _info == null ? "" : _info.LipsyncVariant;
                string md = (txtDir.Text == null || txtDir.Text.Trim().Length == 0)
                    ? (_info == null ? "" : _info.ModelsDir) : txtDir.Text.Trim();
                LipsyncForm f = new LipsyncForm(ParseSites(), md, variant);
                f.ShowDialog(this);
            }
            catch (Exception ex) { Log("打开对口型面板失败: " + ex.Message); }
        }

        void OpenSettingsView()
        {
            try
            {
                SettingsView f = new SettingsView(_info);
                f.ShowDialog(this);
            }
            catch (Exception ex) { Log("打开配置只读窗口失败: " + ex.Message); }
        }
        // ===== v3.1.5 lip-end =====

        // ===== v3.2.0 h3-begin：有声视频子系统（整段可删，回滚安全）=====
        // 站点注明：该子系统的权重在 HF 仓库 nihui-szyl/h3-ncnn，默认站点 hf-mirror.com 实测会 308 重定向，
        // 内核站点回落会改走官方域名；程序包在 GitHub release，与站点栏位无关 → 只补一句说明，站点栏位不做任何改动。
        void AppendH3SiteNote()
        {
            try
            {
                if (_profile == null || !_profile.HasH3Video) return;
                if (lblSiteState == null) return;
                string t = lblSiteState.Text == null ? "" : lblSiteState.Text;
                if (t.IndexOf("有声视频模型用") >= 0) return;
                lblSiteState.Text = t + "（有声视频模型用：权重走 HF 仓库 nihui-szyl/h3-ncnn，"
                    + SiteStore.DefaultSite + " 对其会重定向，下载时自动改走官方域名并在日志标注；"
                    + "程序包走 github.com/nihui/h3-ncnn-vulkan 绝对地址）";
            }
            catch { }
        }

        void OpenH3()
        {
            try
            {
                if (_profile == null || !_profile.HasH3Video)
                {
                    MessageBox.Show(this,
                        "有声视频子系统是 LocModel 3.7.1 新增的，当前选择的是 LocModel "
                        + (_profile == null ? "" : _profile.Version) + " 档位。\n\n"
                        + "请先把顶部「LocModel 版本」切到 " + H3Catalog.MinVersion + "（默认档位），再打开本面板。",
                        "需要 LocModel " + H3Catalog.MinVersion);
                    return;
                }
                string md = (txtDir.Text == null || txtDir.Text.Trim().Length == 0)
                    ? (_info == null ? "" : _info.ModelsDir) : txtDir.Text.Trim();
                H3Form f = new H3Form(ParseSites(), md, _info == null ? "" : _info.Version);
                f.ShowDialog(this);
            }
            catch (Exception ex) { Log("打开有声视频面板失败: " + ex.Message); }
        }
        // ===== v3.2.0 h3-end =====

        // ===== v3.3.0 engines-begin：引擎子系统（整段可删，回滚安全）=====
        void OpenEngines()
        {
            try
            {
                if (_profile == null || !(_profile.HasStrataEngine || _profile.HasMagnitudeEngine))
                {
                    MessageBox.Show(this,
                        "strata / magnitude 引擎子系统是 LocModel " + EnginesCatalog.MinVersion + " 新增的，当前选择的是 LocModel "
                        + (_profile == null ? "" : _profile.Version) + " 档位。\n\n"
                        + "请先把顶部「LocModel 版本」切到 " + EnginesCatalog.MinVersion + "（默认档位），再打开本面板。",
                        "需要 LocModel " + EnginesCatalog.MinVersion);
                    return;
                }
                EnginesForm f = new EnginesForm(_info == null ? "" : _info.Version);
                f.ShowDialog(this);
                Log("引擎子系统面板已关闭（strata / magnitude 资产走 github.com 官方 release 绝对地址）");
            }
            catch (Exception ex) { Log("打开引擎子系统面板失败: " + ex.Message); }
        }
        // ===== v3.3.0 engines-end =====

        void OnVersionChanged()
        {
            if (!_verEventOn) return;
            int i = cboVer.SelectedIndex;
            string v = (i >= 0 && i < LocModelProfile.Versions.Length) ? LocModelProfile.Versions[i] : LocModelProfile.DefaultVersion;
            if (v == _ver) return;
            _ver = v;
            _profile = LocModelProfile.Get(v);
            try { VersionStore.Save(v); } catch { }
            AppendLipsyncSiteNote();
            AppendH3SiteNote();             // v3.2.0
            _sel = null;
            Log("已切换 LocModel 版本: " + v + " —— " + _profile.Note);
            ReloadAll(true);
        }

        // ============ 数据加载 ============
        void ReloadAll(bool showLog)
        {
            if (_busy) { Log("正在处理中，请稍候…"); return; }
            btnRefresh.Enabled = false;
            lblStatus.Text = "正在从 LocModel 获取目录与模型参数…";
            ThreadPool.QueueUserWorkItem(delegate
            {
                StringBuilder sb = new StringBuilder();
                LocModelProfile prof = LocModelProfile.Get(_ver);
                LocModelInfo info = LocModelProbe.Probe();
                sb.AppendLine("LocModel 程序: " + (info.ExePath == "" ? "未找到" : info.ExePath));
                sb.AppendLine("配置文件: " + (info.SettingsPath == "" ? "未找到" : info.SettingsPath));
                sb.AppendLine("默认模型目录: " + (info.ModelsDir == "" ? "(未知)" : info.ModelsDir));
                sb.AppendLine("使用版本: LocModel " + prof.Version + "（探测: " + (info.Version == "" ? "未知" : info.Version + " / " + info.VersionDetail) + "）");
                sb.AppendLine("版本适配: " + prof.Note);

                // 3.3 的加速线路并入自有 CDN 链（仅内存生效，不改 LocModel 配置）
                if (info.HasAccelLines) CatalogService.SetCatalogBases(info.AccelLines);

                // v2.4.2：3.5 的 hf_token 仅在直连 huggingface.co 时使用，日志只打码显示，绝不回写 settings.json
                if (prof.HasHfToken)
                {
                    CatalogService.SetHfToken(info.HfToken);
                    sb.AppendLine("HF Token: " + (info.HasHfToken
                        ? "已识别 " + CatalogService.MaskToken(info.HfToken) + "（仅 huggingface.co 直连带 Authorization，镜像站不携带）"
                        : "未配置（settings.hf_token 为空，直连 huggingface.co 时按匿名访问）"));
                }
                else CatalogService.SetHfToken("");

                if (prof.HasGithubMirror)
                    sb.AppendLine("GitHub 镜像: " + (string.IsNullOrEmpty(info.GithubMirror) ? "未配置" : info.GithubMirror)
                        + "   ·   加速节点 " + info.AccelNodes.Count + " 个"
                        + (string.IsNullOrEmpty(info.PreferredLine) ? "" : "   ·   首选线路 " + info.PreferredLine));

                string log1;
                List<ModelEntry> text = CatalogService.LoadTextCatalog(info.ExePath, out log1);
                sb.AppendLine(log1.Trim());

                List<ModelEntry> image = EmbeddedImageCatalog.Build(prof.Version);
                string log2;
                CatalogService.SyncImageCatalogFromExe(image, info.ExePath, prof, out log2);
                sb.AppendLine(log2);

                List<ModelEntry> all = new List<ModelEntry>();
                all.AddRange(image);
                all.AddRange(text);

                Invoke((MethodInvoker)delegate
                {
                    _info = info;
                    _profile = prof;
                    _all = all;
                    _mismatchWarned = false;
                    string def = info.ModelsDir;
                    if (!string.IsNullOrEmpty(def)) txtDir.Text = def;
                    ApplyCategory();
                    UpdateDirState();
                    btnRefresh.Enabled = true;
                    if (showLog) Log(sb.ToString().Trim());
                    lblStatus.Text = "共 " + _all.Count + " 个可下载模型（图像/视频 " + image.Count + " · 语言/推理 " + text.Count + "）   ·   LocModel " + prof.Version;
                    lblVerState.Text = "当前按 LocModel " + prof.Version + " 加载"
                        + (info.Version == "" ? "" : "（本机探测: " + info.Version + "，" + info.VersionDetail + "）")
                        + (string.Equals(info.Version, prof.Version, StringComparison.Ordinal) ? "  版本一致" : "  与选择不一致，将按所选版本解析")
                        + (info.HasAccelLines ? "   ·   已识别加速线路 " + info.AccelLines.Count + " 条" : "");
                });
            });
        }

        void SetCategory(string c)
        {
            _category = c;
            ApplyCategory();
        }

        void ApplyCategory()
        {
            _view = new List<ModelEntry>();
            foreach (ModelEntry m in _all)
            {
                if (_category == "全部") _view.Add(m);
                else if (_category == "图像模型" && m.Category == "image") _view.Add(m);
                else if (_category == "视频模型" && m.Category == "video") _view.Add(m);
                else if (_category == "语言 / 推理" && m.Category == "text") _view.Add(m);
            }
            lstModels.BeginUpdate();
            lstModels.Items.Clear();
            foreach (ModelEntry m in _view) lstModels.Items.Add(m.Name);
            lstModels.EndUpdate();
            if (_view.Count > 0) lstModels.SelectedIndex = 0;
            else ClearDetail();
        }

        void DrawModelItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _view.Count) return;
            ModelEntry m = _view[e.Index];
            bool sel = (e.State & DrawItemState.Selected) != 0;
            Color bg = sel ? Color.FromArgb(48, 62, 96) : CBg;
            using (SolidBrush b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, e.Bounds);

            Rectangle r = e.Bounds;
            using (SolidBrush b = new SolidBrush(sel ? Color.White : CText))
                e.Graphics.DrawString(m.Name, new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold), b, r.X + 10, r.Y + 8);
            using (SolidBrush b = new SolidBrush(CDim))
            {
                string sub = m.Org + (string.IsNullOrEmpty(m.Tags) ? "" : "  ·  " + m.Tags);
                if (sub.Length > 34) sub = sub.Substring(0, 34) + "…";
                e.Graphics.DrawString(sub, new Font("Microsoft YaHei UI", 8f), b, r.X + 10, r.Y + 30);
                string q = m.Quants.Count + " 个量化档";
                if (m.SizeMap.Count > 0)
                {
                    double min = double.MaxValue;
                    foreach (KeyValuePair<string, double> kv in m.SizeMap) if (kv.Value > 0 && kv.Value < min) min = kv.Value;
                    if (min != double.MaxValue) q += "  ·  最小 " + min.ToString("0.#") + " GB";
                }
                e.Graphics.DrawString(q, new Font("Microsoft YaHei UI", 8f), b, r.X + 10, r.Y + 45);
            }
            using (Pen p = new Pen(CLine)) e.Graphics.DrawLine(p, r.Left + 8, r.Bottom - 1, r.Right - 8, r.Bottom - 1);
        }

        void OnSelectModel()
        {
            int i = lstModels.SelectedIndex;
            if (i < 0 || i >= _view.Count) return;
            _sel = _view[i];
            lblTitle.Text = _sel.Name;
            lblOrg.Text = _sel.Org + "   ·   " + _sel.Release;
            lblDesc.Text = _sel.HasSpec ? (_sel.SpecText + "\r\n" + _sel.Desc) : _sel.Desc;
            lblRepo.Text = "仓库: " + _sel.Repo;
            cboQuant.Items.Clear();
            foreach (string q in _sel.Quants) cboQuant.Items.Add(q);
            if (cboQuant.Items.Count > 0) cboQuant.SelectedIndex = 0;
            LayoutDetail();
            UpdateDirState();
            OnQuantChanged();
        }

        void ClearDetail()
        {
            _sel = null;
            lblTitle.Text = ""; lblOrg.Text = ""; lblDesc.Text = ""; lblRepo.Text = "";
            cboQuant.Items.Clear(); lstDeps.Items.Clear(); lblSize.Text = "";
        }

        void OnQuantChanged()
        {
            if (_sel == null) return;
            string q = cboQuant.SelectedItem as string;
            if (q == null) return;
            double sz;
            string szText = "大小未知";
            if (_sel.SizeMap.TryGetValue(q, out sz) && sz > 0) szText = sz.ToString("0.#") + " GB（catalog 声明）";
            lblSize.Text = "分辨率/精度: " + q + "   ·   " + szText;

            // v3.1.0：下载前复核 —— 逐条判定目标文件是否已下载完成，已存在的行标绿并加「（已存在）」
            lstDeps.Items.Clear();
            List<DepsRow> rows = new List<DepsRow>();
            string modelsDirNow = txtDir.Text.Trim();
            string mainDirNow = string.IsNullOrEmpty(modelsDirNow) ? "" : _sel.TargetDir(modelsDirNow);
            string commonDirNow = string.IsNullOrEmpty(modelsDirNow) ? "" : Path.Combine(modelsDirNow, "image", "common");
            int existsNow = 0;

            foreach (Quant qq in _sel.BuildQuants())
                if (qq.Name == q)
                    foreach (QuantFile f in qq.Files)
                    {
                        string dest = string.IsNullOrEmpty(mainDirNow) ? "" : Path.Combine(mainDirNow, f.BaseName);
                        bool ex = DepsPrecheck.IsReady(dest, -1);
                        if (ex) existsNow++;
                        rows.Add(new DepsRow("主文件  " + f.Repo + "  →  " + f.BaseName + DepsPrecheck.Suffix(ex), ex, dest));
                    }
            if (_sel.Common.Count > 0)
            {
                rows.Add(new DepsRow("—— 依赖组件（image\\common）——", false, ""));
                foreach (QuantFile f in _sel.Common)
                {
                    string dest = string.IsNullOrEmpty(commonDirNow) ? "" : Path.Combine(commonDirNow, f.BaseName);
                    bool ex = DepsPrecheck.IsReady(dest, -1);
                    if (ex) existsNow++;
                    rows.Add(new DepsRow("依赖    " + f.Repo + "  →  " + f.BaseName + DepsPrecheck.Suffix(ex), ex, dest));
                }
            }
            if (!_sel.IsImageLike && _sel.Vision)
            {
                bool ex = DepsPrecheck.HasMmproj(mainDirNow);
                if (ex) existsNow++;
                rows.Add(new DepsRow("依赖    " + _sel.Repo + "  →  mmproj（自动配对）" + DepsPrecheck.Suffix(ex), ex, mainDirNow));
            }
            foreach (DepsRow r in rows) lstDeps.Items.Add(r);
            lblDepTitle.Text = DepsPrecheck.CountText(lstDeps.Items.Count, existsNow);

            // 异步取仓库真实字节数，显示实际占用
            ModelEntry sel = _sel;
            string quant = q;
            ThreadPool.QueueUserWorkItem(delegate
            {
                double total = 0;
                try
                {
                    Dictionary<string, long> szm = CatalogService.GetFileSizes(sel.Repo);
                    List<QuantFile> fs = sel.QuantsFiles(quant);
                    foreach (QuantFile f in fs)
                    {
                        long b;
                        if (szm.TryGetValue(f.Path, out b)) total += b / 1073741824.0;
                    }
                    foreach (QuantFile f in sel.Common)
                    {
                        Dictionary<string, long> dm = CatalogService.GetFileSizes(f.Repo);
                        long b;
                        if (dm.TryGetValue(f.Path, out b)) total += b / 1073741824.0;
                    }
                }
                catch { }
                if (total <= 0) return;
                // v3.1.1：窗口句柄未建立（如 --selftest 未 Show）时直接跳过 UI 回写，避免 Invoke 抛异常导致进程退出
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (_sel != sel) return;
                        lblSize.Text = lblSize.Text + "   ·   实占合计 " + total.ToString("0.#") + " GB（主文件+共享依赖）";
                    });
                }
                catch { }
            });
        }

        // ============ 目录 ============
        void BrowseDir()
        {
            FolderBrowserDialog fd = new FolderBrowserDialog();
            fd.Description = "选择模型保存位置（应与 LocModel 的模型目录一致，否则 LocModel 无法识别）";
            if (Directory.Exists(txtDir.Text)) fd.SelectedPath = txtDir.Text;
            if (fd.ShowDialog() == DialogResult.OK)
            {
                txtDir.Text = fd.SelectedPath;
                UpdateDirState();
                CheckMismatch(true);
            }
        }

        void OnDirChanged() { UpdateDirState(); }

        void UpdateDirState()
        {
            string def = _info.ModelsDir;
            string cur = txtDir.Text.Trim();
            if (string.IsNullOrEmpty(def)) { lblDirState.Text = "默认目录未知：请确认 LocModel 已安装并能读取其 settings.json"; lblDirState.ForeColor = Color.FromArgb(230, 170, 90); return; }
            lblDirState.Text = "LocModel 默认目录： " + def + "    " + (SameDir(cur, def) ? "（当前一致，LocModel 可直接识别）" : "（当前为自定义目录，与默认目录不一致）");
            lblDirState.ForeColor = SameDir(cur, def) ? Color.FromArgb(120, 190, 140) : Color.FromArgb(230, 170, 90);
        }

        static bool SameDir(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try
            {
                a = Path.GetFullPath(a).TrimEnd('\\');
                b = Path.GetFullPath(b).TrimEnd('\\');
            }
            catch { }
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        bool CheckMismatch(bool force)
        {
            if (_mismatchWarned && !force) return false;
            string def = _info.ModelsDir, cur = txtDir.Text.Trim();
            if (string.IsNullOrEmpty(def) || string.IsNullOrEmpty(cur)) return false;
            if (SameDir(cur, def)) return false;
            _mismatchWarned = true;
            MessageBox.Show(this,
                "用户自建目录与默认目录不一致，需用户在locmodel内自行更改默认目录或把下载到自定义目录内容复制到默认目录使用",
                "目录不一致提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return true;
        }

        void OpenDir()
        {
            string d = txtDir.Text.Trim();
            try
            {
                if (!Directory.Exists(d)) { MessageBox.Show(this, "目录不存在：\n" + d); return; }
                System.Diagnostics.Process.Start("explorer.exe", "\"" + d + "\"");
            }
            catch (Exception ex) { Log("打开目录失败: " + ex.Message); }
        }

        // ============ 下载 ============
        void StartDownload()
        {
            // v3.1.2：不再因为「已有任务在执行」拒绝 —— 点击「开始下载」即把任务提交进队列
            if (_sel == null) { MessageBox.Show(this, "请先选择模型"); return; }
            string q = cboQuant.SelectedItem as string;
            if (q == null) { MessageBox.Show(this, "请选择量化档"); return; }
            string modelsDir = txtDir.Text.Trim();
            if (string.IsNullOrEmpty(modelsDir)) { MessageBox.Show(this, "请先设置模型保存位置"); return; }

            // v2.2：站点设置先落地，清单解析阶段即可用用户站点作为 HF 解析链
            List<string> sites = SaveSitesAndApply();
            Log("下载站点 " + sites.Count + " 个：" + string.Join(" , ", sites.ToArray()));

            if (!SameDir(modelsDir, _info.ModelsDir) && CheckMismatch(false)) { /* 已提示，继续 */ }

            // 组装任务
            List<DownloadItem> items = new List<DownloadItem>();
            string mainDir = _sel.TargetDir(modelsDir);
            string commonDir = Path.Combine(modelsDir, "image", "common");

            List<Quant> qs = _sel.BuildQuants();
            Quant target = null;
            foreach (Quant x in qs) if (x.Name == q) { target = x; break; }
            if (target == null) { Log("量化档解析失败"); return; }

            lblProgress.Text = "正在解析下载清单…";
            // v3.1.3：清单解析窗口只用 _submitting 防重复点击，不写 _busy、不整体禁用按钮
            _submitting = true;
            UpdateActionState();

            ModelEntry sel = _sel;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<DownloadItem> list = new List<DownloadItem>();
                StringBuilder sb = new StringBuilder();
                try
                {
                    double sizeGB;
                    long expected = 0;
                    if (sel.SizeMap.TryGetValue(q, out sizeGB) && sizeGB > 0) expected = (long)(sizeGB * 1024.0 * 1024.0 * 1024.0);

                    // 主文件
                    List<string> files;
                    string err;
                    if (sel.IsImageLike)
                    {
                        files = new List<string>();
                        string e1;
                        List<string> a1 = CatalogService.ResolveQuantFiles(sel.Repo, q, sel.MainFileTemplate, out e1);
                        if (a1.Count == 0) sb.AppendLine("主文件定位失败: " + e1);
                        for (int k = 0; k < a1.Count; k++) if (!files.Contains(a1[k])) files.Add(a1[k]);
                        if (!string.IsNullOrEmpty(sel.MainFile2Template))
                        {
                            string e2;
                            List<string> a2 = CatalogService.ResolveQuantFiles(sel.Repo, q, sel.MainFile2Template, out e2);
                            if (a2.Count == 0) sb.AppendLine("第二主文件定位失败: " + e2);
                            for (int k = 0; k < a2.Count; k++) if (!files.Contains(a2[k])) files.Add(a2[k]);
                        }
                    }
                    else
                    {
                        files = CatalogService.ResolveQuantFiles(sel.Repo, q, sel.MainFileTemplate, out err);
                        if (files.Count == 0) sb.AppendLine("主文件定位失败: " + err);
                    }
                    foreach (string f in files)
                    {
                        DownloadItem it = new DownloadItem();
                        it.Repo = sel.Repo; it.Path = f;
                        it.DestPath = Path.Combine(mainDir, BaseName(f));
                        it.ExpectedSize = (files.Count == 1) ? expected : 0;
                        it.Label = sel.Name + " / " + q + " / " + BaseName(f);
                        list.Add(it);
                    }

                    // 语言/多模态模型的 mmproj
                    if (!sel.IsImageLike && sel.Vision)
                    {
                        string mm = CatalogService.PickMmproj(sel.Repo);
                        if (mm != null)
                        {
                            DownloadItem it = new DownloadItem();
                            it.Repo = sel.Repo; it.Path = mm;
                            it.DestPath = Path.Combine(mainDir, BaseName(mm));
                            it.ExpectedSize = -1;
                            it.Label = sel.Name + " / mmproj / " + BaseName(mm);
                            list.Add(it);
                        }
                    }

                    // 共享依赖（v3.4.1：TargetRel 非空时按 LocModel 期望相对路径落进模型目录，其余仍落 image\common）
                    foreach (QuantFile f in sel.Common)
                    {
                        DownloadItem it = new DownloadItem();
                        it.Repo = f.Repo; it.Path = f.Path;
                        if (!string.IsNullOrEmpty(f.TargetRel))
                            it.DestPath = Path.Combine(mainDir, f.TargetRel.Replace('/', '\\'));
                        else
                            it.DestPath = Path.Combine(commonDir, f.BaseName);
                        it.ExpectedSize = -1;
                        it.Label = "依赖 / " + f.BaseName;
                        list.Add(it);
                    }

                    // 用 HF tree 真实字节数补齐缺失容量（图像/视频模型无 catalog 尺寸）
                    foreach (DownloadItem it in list)
                    {
                        Dictionary<string, long> szm = CatalogService.GetFileSizes(it.Repo);
                        long real;
                        if (szm.TryGetValue(it.Path, out real) && real > 0) it.ExpectedSize = real;
                        if (it.ExpectedSize <= 0) it.ExpectedSize = -1;
                    }

                    // v2.4.2：识别 LocModel 主程序就地留下的 <file>.part 半成品（仅提示，不接管、不动文件）
                    if (_profile.ScanInlinePart)
                        foreach (string h in HalfPartScan.Scan(modelsDir, list)) sb.AppendLine(h);

                    // 磁盘空间
                    try
                    {
                        long need = 0; foreach (DownloadItem it in list) if (it.ExpectedSize > 0) need += it.ExpectedSize;
                        string root = Path.GetPathRoot(Path.GetFullPath(modelsDir));
                        DriveInfo di = new DriveInfo(root);
                        if (need > 0 && di.AvailableFreeSpace < need)
                            sb.AppendLine("警告: 目标盘剩余 " + GB(di.AvailableFreeSpace) + "，小于所需 " + GB(need));
                        else if (need > 0)
                            sb.AppendLine("目标盘剩余 " + GB(di.AvailableFreeSpace) + "，预计占用 " + GB(need));
                    }
                    catch { }
                }
                catch (Exception ex) { sb.AppendLine("清单解析异常: " + ex.Message); }

                Invoke((MethodInvoker)delegate
                {
                    Log(sb.ToString().Trim());
                    if (list.Count == 0)
                    {
                        // v3.1.3：退出清单解析窗口，按钮状态交给统一裁决（不再无条件改 _busy / btnCancel）
                        _submitting = false;
                        UpdateActionState();
                        lblProgress.Text = "未能生成下载清单";
                        if (!AutoQuiet) MessageBox.Show(this, "未能生成下载清单，请查看日志。\n可能是网络无法访问 HF 仓库接口。", "解析失败");
                        return;
                    }
                    lblDepsRefresh(list);

                    // v3.1.2：主界面「开始下载」与在线搜索窗口共用同一个排队队列
                    DownloadJob job = new DownloadJob();
                    job.Repo = sel.Repo; job.Quant = q;
                    job.DestDir = modelsDir; job.ModelsDir = modelsDir;
                    job.Items = list;

                    _submitting = false;
                    UpdateActionState();
                    string note;
                    bool acc = EnqueueJob(job, out note);
                    Log("已加入队列：" + job.Describe() + "；" + note);
                    if (!acc)
                    {
                        lblProgress.Text = "未加入队列";
                        if (!AutoQuiet) MessageBox.Show(this, note, "未提交");
                        return;
                    }
                    lblProgress.Text = "已加入队列";
                });
            });
        }

        // v3.1.0：listbox 自绘 —— 已复核存在的文件用绿色，其余正常色
        [DllImport("user32.dll")]
        static extern int GetScrollPos(IntPtr hWnd, int nBar);
        // v3.1.0：自检用 —— DrawToBitmap 抓不到自绘 ListBox，改用 PrintWindow(PW_RENDERFULLCONTENT) 抓真窗口像素
        [DllImport("user32.dll")]
        static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

        // v3.1.0：自检用 —— 把整窗真实像素存 PNG，供核对绿色标注渲染
        public void SaveWindowPng(string path)
        {
            try
            {
                using (Bitmap b = new Bitmap(Width, Height))
                {
                    using (Graphics g = Graphics.FromImage(b))
                    {
                        IntPtr dc = g.GetHdc();
                        PrintWindow(Handle, dc, 2);
                        g.ReleaseHdc(dc);
                    }
                    b.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            catch (Exception ex) { Console.WriteLine("printwindow_fail=" + ex.Message); }
        }

        void LstDeps_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= lstDeps.Items.Count) return;

            DepsRow row = lstDeps.Items[e.Index] as DepsRow;
            string text = row != null ? row.Text : (lstDeps.Items[e.Index] == null ? "" : lstDeps.Items[e.Index].ToString());
            bool exists = row != null && row.Exists;
            bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            using (SolidBrush back = new SolidBrush(sel ? CPanel2 : CPanel))
                e.Graphics.FillRectangle(back, e.Bounds);

            // 横向滚动偏移：OwnerDraw 下需要自己扣掉滚动量，否则长条目滚动后文字不跟随
            int pos = 0;
            try { pos = GetScrollPos(lstDeps.Handle, 0 /*SB_HORZ*/); } catch { }

            Color c = exists ? CExists : (sel ? CText : CText);
            using (SolidBrush b = new SolidBrush(c))
                e.Graphics.DrawString(text, e.Font, b, e.Bounds.X - pos, e.Bounds.Y + 2);

            if (sel) e.DrawFocusRectangle();
        }

        void lblDepsRefresh(List<DownloadItem> list)
        {
            // v3.1.0：清单落地后按真实目标路径再复核一次（此时 ExpectedSize 已补齐，判定最准）
            lstDeps.Items.Clear();
            int existsNow = 0;
            foreach (DownloadItem it in list)
            {
                bool ex = DepsPrecheck.IsReady(it.DestPath, it.ExpectedSize);
                if (ex) existsNow++;
                string line = (it.Path.StartsWith("mmproj") ? "mmproj  " : "") + it.Repo + "  →  " + it.DestPath;
                lstDeps.Items.Add(new DepsRow(line + DepsPrecheck.Suffix(ex), ex, it.DestPath));
            }
            lblDepTitle.Text = DepsPrecheck.CountText(list.Count, existsNow);
            Log("下载清单 " + list.Count + " 项，复核已存在 " + existsNow + " 项（绿色标注）");
        }

        void RunDownload(List<DownloadItem> list, string modelsDir)
        {
            RunDownload(list, modelsDir, null);
        }

        // v3.1.2：onFinished 由调用方传入（源权重下载完成后进入转换），取代原来的 _onFinished 单槽
        void RunDownload(List<DownloadItem> list, string modelsDir, System.Action<bool> onFinished)
        {
            string tempRoot = _profile.TempRoot(modelsDir);
            DownloadEngine eng = new DownloadEngine();
            _eng = eng;
            // v3.1.3：进场只写 _busy（内核真正在跑），不再整体禁用「开始下载」
            _busy = true; _cancelling = false;
            UpdateActionState();
            eng.Log += delegate(string s) { BeginInvoke((MethodInvoker)delegate { Log(s); }); };
            eng.Progress += delegate(long done, long total, double speed)
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (total > 0)
                    {
                        int pct = (int)(done * 100 / total);
                        pb.Value = pct > 100 ? 100 : pct;
                        lblProgress.Text = GB(done) + " / " + GB(total) + "   " + SpeedText(speed) + "   " + pct + "%";
                    }
                    else lblProgress.Text = GB(done) + "   已下载   " + SpeedText(speed);
                });
            };

            UpdateActionState();
            // 优化13：开始下载时进度归零，避免上次的 100% 残留到本次
            pb.Value = 0;
            List<string> siteList = ParseSites();
            string probePath = PickProbePath(list);
            lblProgress.Text = "正在测速 " + siteList.Count + " 个站点…";
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = false;
                try
                {
                    // v2.2：下载前对界面里的站点自动测速，速度最快的线路优先
                    Log("站点测速开始：共 " + siteList.Count + " 个，探测文件 " + probePath);
                    List<SiteSpeed> ranked = SiteProbe.Rank(siteList, probePath, 3, delegate(string s)
                    {
                        try { BeginInvoke((MethodInvoker)delegate { Log(s); }); } catch { }
                    });
                    List<string> order = RankToOrder(ranked);
                    Log("本次线路顺序：" + string.Join(" → ", order.ToArray()));
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            ShowSiteState(ranked, "测速：");
                            lblProgress.Text = "开始下载…";
                        });
                    }
                    catch { }
                    ok = eng.RunAll(list, tempRoot);
                }
                catch (Exception ex) { BeginInvoke((MethodInvoker)delegate { Log("异常: " + ex.Message); }); }
                Invoke((MethodInvoker)delegate
                {
                    // v3.1.3：_busy 与按钮状态由 FinishJob 统一收口；转换分支由 StartConvert 接手并保持 _busy
                    if (ok)
                    {
                        pb.Value = 100;
                        lblProgress.Text = "下载完成";
                        Log("=== 全部完成 ===");
                        _lastDoneDir = modelsDir;
                        try { if (Directory.Exists(tempRoot) && Directory.GetFiles(tempRoot).Length == 0) Directory.Delete(tempRoot); } catch { }
                        // v2.4.1：下载并转换流程由回调接管后续（源权重下载完成后自动进入转换）
                        if (onFinished != null) { onFinished(true); }
                        else FinishJob(true, false);
                    }
                    else if (eng.Cancelled)
                    {
                        lblProgress.Text = "已取消";
                        Log("=== 已取消（已下载部分保留，下次可续传） ===");
                        if (onFinished != null) onFinished(false);
                        else FinishJob(false, true);
                    }
                    else
                    {
                        // 缺陷4：单文件失败不再中断整批，这里提示部分失败并保留现场
                        lblProgress.Text = "部分文件失败";
                        Log("=== 任务结束（存在失败文件，详见上方日志） ===");
                        if (onFinished != null) { onFinished(false); }
                        else FinishJob(false, false);
                    }
                });
            });
        }


        void RequestCancel()
        {
            // v3.1.2：只取消「当前正在执行的这一个任务」，队列里等待的任务保留
            Log("正在取消…（仅取消当前任务，队列中等待的任务继续；已下载部分保留，下次可续传）");
            DownloadEngine e = _eng;
            // v3.1.3：真有内核在跑才进入「取消中」，按钮状态仍由统一裁决输出（不再无条件赋值）
            if (e != null)
            {
                e.Cancelled = true;
                _cancelling = true;
                UpdateActionState();
            }
        }

        // ===== v3.1.3：按钮与 busy 状态的唯一裁决入口 =====
        // 规则：_busy 只由 RunDownload / RunConvertJob 进出场写，任务结束由 FinishJob 收口；
        //       btnCancel 只在「有当前任务且尚未进入取消中」时可用；
        //       btnDownload 只受「清单提交/解析窗口」的 _submitting 约束 —— 下载执行期间保持可用，可继续把任务提交进队列。
        void UpdateActionState()
        {
            try
            {
                if (btnDownload != null) btnDownload.Enabled = !_submitting;
                if (btnCancel != null) btnCancel.Enabled = (_current != null) && !_cancelling;
            }
            catch { }
        }

        // v3.1.3：供在线搜索窗口读取队列状态（文案与主界面「下载队列」行保持一致）
        public string QueueStatusText()
        {
            if (_current == null && _queue.Count == 0) return "下载队列：空闲（最多排 " + QueueMax + " 个）";
            string head = _current != null ? "正在执行 " + _current.Repo + " / " + _current.Quant : "待调度";
            return "下载队列：" + head + " · 等待 " + _queue.Count + " 个 / 上限 " + QueueMax;
        }

        // v3.1.3：队列是否已满（在线搜索窗口据此提前提示）
        public bool QueueFullNow { get { return _queue.Count >= QueueMax; } }

        // ===== v3.1.2：下载队列（FIFO 串行，同一个内核一次只跑一个任务）=====
        public void UpdateQueueLabel()
        {
            if (lblQueue == null) return;
            if (_current == null && _queue.Count == 0)
            {
                lblQueue.Text = "下载队列：空闲（最多排 " + QueueMax + " 个）";
                if (btnClearQueue != null) btnClearQueue.Enabled = false;
            }
            else
            {
                string head = _current != null ? "正在执行 " + _current.Repo + " / " + _current.Quant : "空闲";
                lblQueue.Text = "下载队列：" + head + " · 等待 " + _queue.Count + " 个 / 上限 " + QueueMax;
                if (btnClearQueue != null) btnClearQueue.Enabled = _queue.Count > 0;
            }
            LastQueueText = lblQueue.Text;
        }

        public bool EnqueueJob(DownloadJob job)
        {
            string note;
            return EnqueueJob(job, out note);
        }

        // 去重（同 repo + 同量化档 + 同目标目录）→ 上限检查 → 入队 → 空闲则立即调度
        public bool EnqueueJob(DownloadJob job, out string note)
        {
            note = "";
            if (job == null) { note = "任务为空"; return false; }
            if (_current != null && _current.Key == job.Key) { note = "同一任务正在执行：" + job.Describe(); return false; }
            foreach (DownloadJob x in _queue)
                if (x.Key == job.Key) { note = "队列里已有相同任务（同仓库 + 同量化档 + 同目标目录），已跳过"; return false; }

            // 上一批全部结束后重置计数
            if (_current == null && _queue.Count == 0) { _batchDone = 0; _batchFail = 0; _batchCancel = 0; _lastDoneDir = ""; }

            if (_queue.Count >= QueueMax)
            {
                note = "队列已满（上限 " + QueueMax + " 个未开始任务），请等待完成或点「清空队列」";
                return false;
            }
            _queue.Enqueue(job);
            note = "已加入队列，等待 " + _queue.Count + " 个任务（含本次）";
            UpdateQueueLabel();
            StartNextJob();
            return true;
        }

        void StartNextJob()
        {
            if (_busy || _current != null) return;
            if (_queue.Count == 0) { UpdateQueueLabel(); return; }
            DownloadJob job = _queue.Dequeue();
            _current = job;
            UpdateQueueLabel();
            Log("开始任务：" + job.Describe() + (job.IsConvert ? "" : "（" + job.Items.Count + " 个文件）"));
            if (job.IsConvert)
            {
                RunConvertJob(job);
                return;
            }
            if (job.Items == null || job.Items.Count == 0)
            {
                Log("任务清单为空，跳过");
                FinishJob(false, true);
                return;
            }
            SaveSitesAndApply();
            lblDepsRefresh(job.Items);
            RunDownload(job.Items, job.ModelsDir, null);
        }

        // 一个任务结束时统一走这里：计数 → 刷新队列标签 → 调度下一个任务
        void FinishJob(bool ok, bool cancelled)
        {
            DownloadJob job = _current;
            _current = null;
            // v3.1.3：任务结束在这里统一清 _busy（唯一收口点）并刷新按钮状态
            _busy = false; _cancelling = false;
            UpdateActionState();
            if (ok) _batchDone++;
            else if (cancelled) _batchCancel++;
            else _batchFail++;
            Log((ok ? "任务完成：" : (cancelled ? "任务已取消：" : "任务失败："))
                + (job != null ? job.Describe() : "") + "（队列剩余 " + _queue.Count + " 个）");
            UpdateQueueLabel();
            try { BeginInvoke((MethodInvoker)delegate { StartNextJob(); MaybeFinishBatch(); }); }
            catch { StartNextJob(); MaybeFinishBatch(); }
        }

        // 队列彻底清空后，只弹一次汇总
        void MaybeFinishBatch()
        {
            if (_current != null || _queue.Count > 0) return;
            int total = _batchDone + _batchFail + _batchCancel;
            if (total == 0) return;
            string msg = "本次共 " + total + " 个任务：成功 " + _batchDone + " 个";
            if (_batchFail > 0) msg += "，失败 " + _batchFail + " 个";
            if (_batchCancel > 0) msg += "，取消/跳过 " + _batchCancel + " 个";
            if (!string.IsNullOrEmpty(_lastDoneDir)) msg += "\n\n最近完成的任务保存在：\n" + _lastDoneDir;
            Log("=== " + msg.Replace("\n\n", " ") + " ===");
            _batchDone = 0; _batchFail = 0; _batchCancel = 0;
            if (!AutoQuiet) MessageBox.Show(this, msg + "\n\n明细见运行日志。在 LocModel 中刷新模型列表即可看到。", "队列完成");
        }

        // 清空队列：只清「还没开始」的任务，正在执行的那个不受影响
        public void ClearQueue()
        {
            int n = _queue.Count;
            _queue.Clear();
            Log("已清空队列（移除 " + n + " 个未开始的任务；正在执行的任务继续，可点「取消下载」单独取消）");
            UpdateQueueLabel();
        }

        static string GB(long bytes)
        {
            double g = bytes / 1024.0 / 1024.0 / 1024.0;
            if (g >= 1) return g.ToString("0.00") + " GB";
            double m = bytes / 1024.0 / 1024.0;
            return m.ToString("0.0") + " MB";
        }

        static string SpeedText(double bps)
        {
            if (bps <= 0) return "--";
            double m = bps / 1024.0 / 1024.0;
            if (m >= 1) return m.ToString("0.0") + " MB/s";
            return (bps / 1024.0).ToString("0") + " KB/s";
        }

        static string BaseName(string p) { int i = p.LastIndexOf('/'); return i < 0 ? p : p.Substring(i + 1); }

        void Log(string s)
        {
            if (string.IsNullOrEmpty(s)) return;
            txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + s.Replace("\r\n", "\n").Replace("\n", "\r\n") + "\r\n");
        }

        // 自检：同步加载数据并转储界面状态，供自动化验证使用
        public void SelfTest()
        {
            StringBuilder sb = new StringBuilder();
            LocModelInfo info = LocModelProbe.Probe();
            _info = info;
            if (_profile.HasHfToken) CatalogService.SetHfToken(info.HfToken); else CatalogService.SetHfToken("");
            string log1;
            List<ModelEntry> text = CatalogService.LoadTextCatalog(info.ExePath, out log1);
            List<ModelEntry> image = EmbeddedImageCatalog.Build(_profile.Version);
            string log2;
            CatalogService.SyncImageCatalogFromExe(image, info.ExePath, _profile, out log2);
            _all = new List<ModelEntry>();
            _all.AddRange(image);
            _all.AddRange(text);
            txtDir.Text = info.ModelsDir;
            SetCategory("全部");
            sb.AppendLine("ModelsDir=" + info.ModelsDir);
            sb.AppendLine("AllCount=" + _all.Count + " image=" + image.Count + " text=" + text.Count);
            // v3.1.1：清单来源断言 —— 扫描能解析就以扫描为准（快照/在线只做兜底）
            sb.AppendLine("TextCatalogSource=" + (log1.IndexOf("以 LocModel 扫描为准", StringComparison.Ordinal) >= 0 ? "SCAN" : "FALLBACK")
                + " count=" + text.Count);
            sb.AppendLine("ImageCatalogSource=" + (log2.IndexOf("以扫描为准", StringComparison.Ordinal) >= 0 ? "SCAN" : "SNAPSHOT")
                + " count=" + image.Count);
            sb.AppendLine("ListBoxCount=" + lstModels.Items.Count);
            sb.AppendLine("StatusText=" + lblStatus.Text);
            sb.AppendLine("DirState=" + lblDirState.Text);
            sb.AppendLine("Sites=" + string.Join(" | ", ParseSites().ToArray()));
            sb.AppendLine("SiteCount=" + ParseSites().Count + " state=" + lblSiteState.Text);
            sb.AppendLine("SiteBox=" + txtSites.Bounds.Width + "x" + txtSites.Bounds.Height + " visible=" + txtSites.Visible);
            sb.AppendLine("Mirrors=" + string.Join(",", DownloadEngine.MirrorsSnapshot()));

            // ===== v3.1.5 lip-begin：对口型清单 + 版本档位 + token 打码 自检 =====
            {
                sb.AppendLine("-- v3.1.5 对口型子系统 --");
                // v3.4.0：默认档位切到 3.9，旧的 3.8 / 3.7.1 / 3.6.5 / 3.6 / 3.5 / 3.3 / 3.1 全部保留可切换
                bool verOk = LocModelProfile.DefaultVersion == "3.9"
                    && Array.IndexOf(LocModelProfile.Versions, "3.9") >= 0
                    && Array.IndexOf(LocModelProfile.Versions, "3.8") >= 0
                    && Array.IndexOf(LocModelProfile.Versions, "3.7.1") >= 0
                    && Array.IndexOf(LocModelProfile.Versions, "3.6.5") >= 0
                    && Array.IndexOf(LocModelProfile.Versions, "3.6") >= 0
                    && Array.IndexOf(LocModelProfile.Versions, "3.5") >= 0
                    && Array.IndexOf(LocModelProfile.Versions, "3.3") >= 0
                    && Array.IndexOf(LocModelProfile.Versions, "3.1") >= 0
                    && LocModelProfile.Normalize("3.9.0") == "3.9"
                    && LocModelProfile.Normalize("3.8.1") == "3.8"
                    && LocModelProfile.Normalize("3.7.1") == "3.7.1"
                    && LocModelProfile.Normalize("3.7.2") == "3.7.1"
                    && LocModelProfile.Normalize("3.6.5") == "3.6.5"
                    && LocModelProfile.Normalize("3.6") == "3.6";
                sb.AppendLine("VerPolicy=" + (verOk ? "OK" : "FAIL")
                    + " Versions=[" + string.Join(",", LocModelProfile.Versions) + "] Default=" + LocModelProfile.DefaultVersion);
                sb.AppendLine("VerLipsync=" + (LocModelProfile.Get("3.6.5").HasLipsync && !LocModelProfile.Get("3.6").HasLipsync ? "OK" : "FAIL")
                    + " 3.6.5=" + LocModelProfile.Get("3.6.5").HasLipsync + " 3.6=" + LocModelProfile.Get("3.6").HasLipsync);

                // 探测链：有 3.6.5 专有字段 → 必须判 3.6.5
                string detail;
                string det = LocModelProfile.Detect(null, false, true, true, out detail);
                string det2 = LocModelProfile.Detect(null, true, true, false, out detail);
                sb.AppendLine("Detect365=" + (det == "3.6.5" ? "OK" : "FAIL") + " -> " + det
                    + " Detect36=" + (det2 == "3.6" ? "OK" : "FAIL") + " -> " + det2);

                List<LipsyncVariant> all = new List<LipsyncVariant>(LipsyncCatalog.All());
                bool keysOk = all.Count == 2 && LipsyncCatalog.Get("hq").Files.Count > 0 && LipsyncCatalog.Get("low").Files.Count > 0;
                sb.AppendLine("LipVariants=" + (keysOk ? "OK" : "FAIL") + " count=" + all.Count);
                foreach (LipsyncVariant v in all)
                {
                    HashSet<string> dests = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    bool dup = false; long sum = 0;
                    foreach (LipsyncFile f in v.Files)
                    {
                        if (!dests.Add(f.DestRel)) dup = true;
                        sum += f.Size;
                        if (f.Repo.Length == 0 || f.SrcPath.Length == 0 || f.DestRel.Length == 0 || f.Size <= 0) dup = true;
                    }
                    sb.AppendLine("  " + v.Key + " files=" + v.Files.Count + " dup=" + dup
                        + " bytes=" + v.TotalBytes() + "(" + LipsyncCatalog.Fmt(sum) + ")");
                }
                // 结构自检：空目录下应全部判缺失
                string probeRoot = Path.Combine(Path.GetTempPath(), "locmodel_lipcheck_" + Guid.NewGuid().ToString("N"));
                List<string> miss = LipsyncCatalog.VerifyStructure(probeRoot, "hq");
                sb.AppendLine("LipVerifyEmpty=" + (miss.Count == LipsyncCatalog.Get("hq").Files.Count ? "OK" : "FAIL")
                    + " missing=" + miss.Count + "/" + LipsyncCatalog.Get("hq").Files.Count);
                // 命名规则：默认落盘 模型目录\lipsync，且能识别本机已装目录
                sb.AppendLine("LipRoot=" + LipsyncCatalog.DefaultRoot(@"D:\AI-Models")
                    + " Existing=" + (LipsyncCatalog.DetectExistingRoot(@"D:\AI-Models") == null ? "null" : "ok"));
                // 站点口径断言：hf-mirror 覆盖，不新增站点行
                sb.AppendLine("LipSiteNoteHasHfMirror=" + (LipsyncCatalog.SiteNote().IndexOf("hf-mirror.com") >= 0 ? "OK" : "FAIL")
                    + " " + LipsyncCatalog.SiteNote());
                // token 打码：只读展示，长度 <=8 → 全星号；长 token 保留首尾 4 位
                string m1 = SecretMask.Mask("sk-1234567890abcdef");
                string m2 = SecretMask.Mask("short");
                string m3 = SecretMask.Mask("");
                sb.AppendLine("TokenMask=" + ((m1 != "sk-1234567890abcdef" && m1.IndexOf("12345") < 0 && m2 == "*****" && m3 == "") ? "OK" : "FAIL")
                    + " long=" + m1 + " short=" + m2);
                sb.AppendLine("TokenLooksSecret=" + (SecretMask.LooksSecret("hf_token") && SecretMask.LooksSecret("api_key") && !SecretMask.LooksSecret("models_dir") ? "OK" : "FAIL"));
                sb.AppendLine("SettingsReadOnly=OK 本机 token 展示=" + info.HfTokenDisplay
                    + " HasHfToken=" + info.HasHfToken + " lipsync_variant=" + (info.LipsyncVariant == null ? "" : info.LipsyncVariant));
                sb.AppendLine("LipsyncVariantField=" + (info.HasV365Settings ? "有3.6.5字段" : "无3.6.5字段")
                    + " ExtraSettings=" + (info.ExtraSettings == null ? 0 : info.ExtraSettings.Count));
            }
            // ===== v3.1.5 lip-end =====

            // ===== v3.2.0 h3-begin：有声视频清单 + 数据目录兼容 自检 =====
            {
                sb.AppendLine("-- v3.2.0 有声视频子系统 --");
                H3Group[] groups = H3Catalog.All();
                bool gOk = groups != null && groups.Length == 2
                    && H3Catalog.Get("core").Files.Count > 0 && H3Catalog.Get("full").Files.Count > 0;
                sb.AppendLine("H3Groups=" + (gOk ? "OK" : "FAIL") + " count=" + (groups == null ? 0 : groups.Length));
                HashSet<string> fullSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (H3File f in H3Catalog.Get("full").Files) fullSet.Add(f.DestRel);
                // 核心组必须是完整组的子集（完整组 = 全量 43 项，核心组只挑主链路 11 项）
                bool subset = true;
                foreach (H3File f in H3Catalog.Get("core").Files) if (!fullSet.Contains(f.DestRel)) subset = false;
                foreach (H3Group g in groups)
                {
                    HashSet<string> dests = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    bool dup = false; long sum = 0;
                    foreach (H3File f in g.Files)
                    {
                        if (!dests.Add(f.DestRel)) dup = true;
                        sum += f.Size;
                        if (f.SrcPath.Length == 0 || f.DestRel.Length == 0 || f.Size <= 0) dup = true;
                    }
                    sb.AppendLine("  " + g.Key + " files=" + g.Files.Count + " dup=" + dup
                        + " bytes=" + g.TotalBytes() + "(" + H3Catalog.Fmt(sum) + ")");
                }
                sb.AppendLine("H3CoreSubsetOfFull=" + (subset ? "OK" : "FAIL")
                    + " minVersion=" + H3Catalog.MinVersion + " repo=" + H3Catalog.Repo);
                // 结构自检：空目录下核心组应全部判缺失
                string h3probe = Path.Combine(Path.GetTempPath(), "locmodel_h3check_" + Guid.NewGuid().ToString("N"));
                List<string> h3miss = H3Catalog.VerifyStructure(h3probe, "core");
                sb.AppendLine("H3VerifyEmpty=" + (h3miss.Count == H3Catalog.Get("core").Files.Count ? "OK" : "FAIL")
                    + " missing=" + h3miss.Count + "/" + H3Catalog.Get("core").Files.Count);
                // 落盘规则：权重 = 模型目录\h3video，程序包 = 程序数据目录\h3video
                sb.AppendLine("H3ModelsRoot=" + H3Catalog.DefaultModelsRoot(@"D:\AI-Models")
                    + " ProgramRoot=" + H3Catalog.DefaultProgramRoot());
                sb.AppendLine("H3ProgramPkg=" + H3Catalog.ProgramZipName + " size=" + H3Catalog.ProgramZipSize
                    + " sources=" + H3Catalog.ProgramSources.Length + " probe=" + H3Catalog.ProgramMirrorProbe.Length);
                sb.AppendLine("H3SiteNote=" + H3Catalog.SiteNote());
                // 版本位：3.7.1 独占有声视频与 LocModelData 数据目录名
                bool h3VerOk = LocModelProfile.Get("3.7.1").HasH3Video && !LocModelProfile.Get("3.6.5").HasH3Video
                    && LocModelProfile.Get("3.7.1").DataDirName == "LocModelData"
                    && LocModelProfile.Get("3.6.5").DataDirName == "LocModel";
                sb.AppendLine("H3VersionGate=" + (h3VerOk ? "OK" : "FAIL")
                    + " 3.7.1=" + LocModelProfile.Get("3.7.1").HasH3Video + "/" + LocModelProfile.Get("3.7.1").DataDirName
                    + " 3.6.5=" + LocModelProfile.Get("3.6.5").HasH3Video + "/" + LocModelProfile.Get("3.6.5").DataDirName);
                // 探测链：有 3.7.1 专有字段 → 必须判 3.7.1
                string h3detail;
                string d371 = LocModelProfile.Detect(null, true, true, true, true, out h3detail);
                sb.AppendLine("Detect371=" + (d371 == "3.7.1" ? "OK" : "FAIL") + " -> " + d371);
                // 数据目录兼容候选：LocModelData 必须排在 LocModel 之前
                List<string> roots = LocModelProbe.DataRootCandidates();
                bool orderOk = roots.Count > 1
                    && roots[0].IndexOf("LocModelData", StringComparison.OrdinalIgnoreCase) >= 0
                    && roots[roots.Count - 1].IndexOf("LocModelData", StringComparison.OrdinalIgnoreCase) < 0;
                sb.AppendLine("DataDirOrder=" + (orderOk ? "OK" : "FAIL") + " first=" + (roots.Count > 0 ? roots[0] : "")
                    + " count=" + roots.Count);
                sb.AppendLine("DataDirRead=DataDir=" + (info.DataDir == null ? "" : info.DataDir)
                    + " portable=" + info.IsPortable + " migrated=" + (info.MigratedFrom == null ? "" : info.MigratedFrom)
                    + " HasV37Settings=" + info.HasV37Settings + " V37Fields=" + (info.V37Fields == null ? 0 : info.V37Fields.Count));
            }
            // ===== v3.2.0 h3-end =====

            // ===== v3.4.0 engines-begin：引擎子系统（strata / magnitude）家族矩阵 + Strata 专用模型 自检 =====
            try
            {
                sb.AppendLine("-- v3.4.0 引擎子系统（strata / magnitude 家族矩阵）--");
                EngineSub st = EnginesCatalog.Strata();
                EngineSub mg = EnginesCatalog.Magnitude();

                bool engGateOk = LocModelProfile.Get("3.8").HasStrataEngine
                    && LocModelProfile.Get("3.8").HasMagnitudeEngine
                    && !LocModelProfile.Get("3.8").HasStrataModels
                    && !LocModelProfile.Get("3.8").HasMagnitudeDualPath
                    && !LocModelProfile.Get("3.7.1").HasStrataEngine
                    && !LocModelProfile.Get("3.7.1").HasMagnitudeEngine
                    && LocModelProfile.Get("3.9").HasStrataModels
                    && LocModelProfile.Get("3.9").HasMagnitudeDualPath;
                sb.AppendLine("EngVersionGate=" + (engGateOk ? "OK" : "FAIL")
                    + " 3.9=" + LocModelProfile.Get("3.9").HasStrataEngine + "/" + LocModelProfile.Get("3.9").HasMagnitudeEngine
                    + "/" + LocModelProfile.Get("3.9").HasStrataModels + "/" + LocModelProfile.Get("3.9").HasMagnitudeDualPath
                    + " 3.8=" + LocModelProfile.Get("3.8").HasStrataEngine + "/" + LocModelProfile.Get("3.8").HasMagnitudeEngine
                    + "/" + LocModelProfile.Get("3.8").HasStrataModels + "/" + LocModelProfile.Get("3.8").HasMagnitudeDualPath
                    + " 3.7.1=" + LocModelProfile.Get("3.7.1").HasStrataEngine + "/" + LocModelProfile.Get("3.7.1").HasMagnitudeEngine);

                bool engCountOk = st.FilesOf(null).Count == 45 && st.Groups.Count == 11
                    && mg.FilesOf(null).Count == 6 && mg.Groups.Count == 2;
                sb.AppendLine("EngCatalog=" + (engCountOk ? "OK" : "FAIL")
                    + " strata=" + st.FilesOf(null).Count + "files/" + st.Groups.Count + "groups"
                    + " magnitude=" + mg.FilesOf(null).Count + "files/" + mg.Groups.Count + "groups"
                    + " sum=" + (st.FilesOf(null).Count + mg.FilesOf(null).Count));

                bool engByteOk = st.GroupOf("core") != null && mg.GroupOf("core") != null
                    && st.GroupOf("control") != null && st.GroupOf("fam-engine") != null
                    && mg.GroupOf("extra") != null && st.GroupOf("legacy-ling32") != null
                    && st.GroupOf("core").TotalBytes() == 111290L
                    && st.GroupOf("control").TotalBytes() == 65514340L
                    && st.GroupOf("fam-engine").TotalBytes() == 2337487149L
                    && st.GroupOf("fam-q4").TotalBytes() == 2392365253L
                    && st.GroupOf("legacy-ling32").TotalBytes() == 175955570L
                    && mg.GroupOf("core").TotalBytes() == 41686611L
                    && mg.GroupOf("extra").TotalBytes() == 878357818L;
                sb.AppendLine("EngBytes=" + (engByteOk ? "OK" : "FAIL")
                    + " strataCore=" + st.GroupOf("core").TotalBytes()
                    + " strataControl=" + st.GroupOf("control").TotalBytes()
                    + " strataFamEngine=" + st.GroupOf("fam-engine").TotalBytes()
                    + " magnitudeCore=" + mg.GroupOf("core").TotalBytes()
                    + " magnitudeExtra=" + mg.GroupOf("extra").TotalBytes());

                string u1 = EnginesCatalog.UrlOf(st, st.GroupOf("core").Files[0]);
                string u2 = EnginesCatalog.UrlOf(mg, mg.GroupOf("core").Files[1]);
                bool engUrlOk = u1 == "https://github.com/Niko1221/Strata/releases/download/v0.2.41/install.ps1"
                    && u2 == "https://github.com/magnitudedev/magnitude/releases/download/@magnitudedev/cli@0.3.51/magnitude-cli-windows-x64-msvc.tar.gz";
                sb.AppendLine("EngUrl=" + (engUrlOk ? "OK" : "FAIL") + " " + u1
                    + " | " + EnginesCatalog.ReleaseBase(mg) + "…");

                // 旧家族包指向历史 tag：绝对地址优先于当前 tag
                string u3 = EnginesCatalog.UrlOf(st, st.GroupOf("legacy-hy4").Files[0]);
                bool engLegacyOk = EnginesCatalog.TagOf(st, st.GroupOf("legacy-hy4").Files[0]) == "v0.2.33"
                    && EnginesCatalog.TagOf(st, st.GroupOf("core").Files[0]) == "v0.2.41";
                sb.AppendLine("EngLegacyUrl=" + (engLegacyOk ? "OK" : "FAIL") + " " + u3);

                string sRoot = EnginesCatalog.DefaultRoot(st);
                string mRoot = EnginesCatalog.DefaultRoot(mg);
                bool engRootOk = sRoot.EndsWith("\\strata", StringComparison.OrdinalIgnoreCase)
                    && mRoot.EndsWith("\\magnitude", StringComparison.OrdinalIgnoreCase);
                sb.AppendLine("EngRoot=" + (engRootOk ? "OK" : "FAIL") + " strata=[" + sRoot + "] magnitude=[" + mRoot + "]");

                string anaErr = "";
                int sHits = 0, mHits = 0;
                string sState = "", mState = "";
                try
                {
                    EngineAnalysis sa = EnginesCatalog.Analyze(st, sRoot);
                    EngineAnalysis ma = EnginesCatalog.Analyze(mg, mRoot);
                    sHits = sa.Hits.Count; mHits = ma.Hits.Count;
                    sState = sa.State + "/" + sa.PresentFiles + "of" + sa.ExpectedFiles;
                    mState = ma.State + "/" + ma.PresentFiles + "of" + ma.ExpectedFiles;
                }
                catch (Exception ex) { anaErr = ex.Message; }
                bool anaOk = anaErr.Length == 0 && sHits > 0 && mHits > 0;
                sb.AppendLine("EngAnalyze=" + (anaOk ? "OK" : "FAIL") + (anaErr.Length > 0 ? " " + anaErr : "")
                    + " strata=" + sState + "/" + sHits + "hits magnitude=" + mState + "/" + mHits + "hits");

                // ---- v3.4.0 新增：Strata 专用模型（Qwen4-35B-A3B-Strata）清单与路径分析 ----
                List<StrataModelTier> tiers = StrataModelsCatalog.Tiers();
                List<StrataModelFile> allM = StrataModelsCatalog.FilesOf(null);
                int tokDup = 0;
                foreach (StrataModelTier t in tiers) foreach (StrataModelFile f in t.Files)
                    if (f.RelPath.StartsWith("tokenizer/", StringComparison.Ordinal)) tokDup++;
                bool mdCountOk = tiers.Count == 5 && allM.Count == 25 && tokDup == 18
                    && StrataModelsCatalog.DefaultOnKeys().Count == 0;
                sb.AppendLine("EngModels=" + (mdCountOk ? "OK" : "FAIL")
                    + " tiers=" + tiers.Count + " files=" + allM.Count + " tokenizerDup=" + tokDup
                    + " defaultOn=" + StrataModelsCatalog.DefaultOnKeys().Count
                    + " repo=" + StrataModelsCatalog.Repo);

                bool mdByteOk = StrataModelsCatalog.BytesOf(new List<string> { "tier-compact" }) == 26800993692L
                    && StrataModelsCatalog.BytesOf(null) == 137425942488L
                    && StrataModelsCatalog.TierOf("tier-extra").TotalBytes() == 1791019724L;
                sb.AppendLine("EngModelsBytes=" + (mdByteOk ? "OK" : "FAIL")
                    + " compact=" + StrataModelsCatalog.BytesOf(new List<string> { "tier-compact" })
                    + " all=" + StrataModelsCatalog.BytesOf(null));

                string mu = StrataModelsCatalog.UrlOf(StrataModelsCatalog.TierOf("tier-compact").Files[0], "https://hf-mirror.com");
                bool mdUrlOk = mu == "https://hf-mirror.com/strata-engine/Qwen4-35B-A3B-Strata/resolve/main/Qwen4-35B-A3B-Compact-v3.strata";
                string mr = StrataModelsCatalog.DefaultRoot(@"C:\Users\x\AppData\Local\LocModelData");
                bool mdRootOk = mr.EndsWith("\\strata\\models\\Qwen4-35B-A3B-Strata", StringComparison.OrdinalIgnoreCase);
                sb.AppendLine("EngModelsUrl=" + (mdUrlOk && mdRootOk ? "OK" : "FAIL") + " " + mu + " root=[" + mr + "]");

                string mdErr = "";
                int p1 = 0, e1 = 0; long b1 = 0;
                string mdProbe = Path.Combine(Path.GetTempPath(), "locmodel_mdcheck_" + Guid.NewGuid().ToString("N"));
                try { StrataModelsCatalog.Analyze(mdProbe, new List<string> { "tier-extra" }, out p1, out e1, out b1); }
                catch (Exception ex) { mdErr = ex.Message; }
                bool mdAnaOk = mdErr.Length == 0 && p1 == 0 && e1 == 12 && b1 == 0;
                sb.AppendLine("EngModelsAnalyze=" + (mdAnaOk ? "OK" : "FAIL") + (mdErr.Length > 0 ? " " + mdErr : "")
                    + " empty=" + p1 + "/" + e1 + " bytes=" + b1);

                // 探测链：真实 exe（若本机存在）必须被判为 3.9
                string engExe = info.ExePath;
                if (!string.IsNullOrEmpty(engExe) && File.Exists(engExe))
                {
                    string engDetail;
                    string d39 = LocModelProfile.Detect(engExe, false, true, true, true, out engDetail);
                    sb.AppendLine("EngDetect39=" + (d39 == "3.9" ? "OK" : "FAIL") + " -> " + d39 + " [" + engDetail + "]");
                }
                else
                {
                    sb.AppendLine("EngDetect39=SKIP（未找到 LocModel.exe）");
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("EngSelfTest=FAIL " + ex.Message);
            }
            // ===== v3.4.0 engines-end =====

            // ===== v3.4.1 imgfix-begin：图像/视频清单解析回归（防 v3.4.0 缺陷复发）=====
            // 覆盖三类已修缺陷：① 仓库名尾缀 GGUFs 被截断；② 依赖成对粘连 / 丢子路径；③ slug 与 LocModel 目录名不一致。
            sb.AppendLine("-- v3.4.1 图像/视频清单解析回归 --");
            try
            {
                Func<ModelEntry, string, string, bool> hasDep = delegate(ModelEntry m, string repo, string path)
                {
                    if (m == null) return false;
                    foreach (QuantFile qf in m.Common)
                        if (string.Equals(qf.Repo, repo, StringComparison.OrdinalIgnoreCase)
                            && string.Equals(qf.Path, path, StringComparison.OrdinalIgnoreCase)) return true;
                    return false;
                };
                Func<string, int> countExt = delegate(string p)
                {
                    int n = 0;
                    if (string.IsNullOrEmpty(p)) return 0;
                    foreach (string e in new string[] { ".gguf", ".safetensors", ".json", ".pth", ".model" })
                        if (p.IndexOf(e, StringComparison.OrdinalIgnoreCase) >= 0) n++;
                    return n;
                };

                List<ModelEntry> img = EmbeddedImageCatalog.Build("3.9");
                string ilog;
                CatalogService.SyncImageCatalogFromExe(img, info.ExePath, LocModelProfile.Get("3.9"), out ilog);

                ModelEntry kre = null, mos = null, wiv = null;
                foreach (ModelEntry m in img)
                {
                    if (m.Id == "krea-2-turbo") kre = m;
                    else if (m.Id == "moss-image") mos = m;
                    else if (m.Id == "wan2.1-i2v-14b-480p") wiv = m;
                }

                bool repoOk = kre != null && string.Equals(kre.Repo, "realrebelai/KREA-2_GGUFs", StringComparison.Ordinal)
                           && mos != null && string.Equals(mos.Repo, "leejet/MOSS-Image-SFT-GGUF", StringComparison.Ordinal)
                           && wiv != null && string.Equals(wiv.Repo, "city96/Wan2.1-I2V-14B-480P-gguf", StringComparison.Ordinal);
                sb.AppendLine((repoOk ? "ImgFix.Repo=OK" : "ImgFix.Repo=FAIL")
                    + " kre=" + (kre == null ? "null" : kre.Repo)
                    + " moss=" + (mos == null ? "null" : mos.Repo)
                    + " wan=" + (wiv == null ? "null" : wiv.Repo));

                bool slugOk = kre != null && mos != null && wiv != null;
                sb.AppendLine((slugOk ? "ImgFix.Slug=OK" : "ImgFix.Slug=FAIL")
                    + " kreaDir=" + (kre == null ? "-" : Path.GetFileName(kre.TargetDir(info.ModelsDir)))
                    + " mossDir=" + (mos == null ? "-" : Path.GetFileName(mos.TargetDir(info.ModelsDir))));

                bool qOk = kre != null && kre.Quants.Count == 5
                        && mos != null && mos.Quants.Count == 4
                        && wiv != null && wiv.Quants.Count == 1;
                sb.AppendLine((qOk ? "ImgFix.Quants=OK" : "ImgFix.Quants=FAIL")
                    + " krea=" + (kre == null ? 0 : kre.Quants.Count)
                    + " moss=" + (mos == null ? 0 : mos.Quants.Count)
                    + " wan=" + (wiv == null ? 0 : wiv.Quants.Count));

                bool kreDep = hasDep(kre, "Qwen/Qwen3-VL-4B-Instruct-GGUF", "Qwen3VL-4B-Instruct-Q4_K_M.gguf")
                           && hasDep(kre, "Comfy-Org/Wan_2.1_ComfyUI_repackaged", "split_files/vae/wan_2.1_vae.safetensors");
                bool mosDep = hasDep(mos, "Comfy-Org/MOSS-Image", "vae/flux2-vae.safetensors")
                           && hasDep(mos, "unsloth/Qwen3.5-9B-GGUF", "Qwen3.5-9B-Q4_K_M.gguf")
                           && hasDep(mos, "OpenMOSS-Team/MOSS-Image-Base", "tokenizer/tokenizer.json");
                bool wanDep = hasDep(wiv, "Kijai/WanVideo_comfy_GGUF", "InfiniteTalk/Wan2_1-InfiniteTalk_Single_Q4_K_M.gguf")
                           && hasDep(wiv, "Kijai/WanVideo_comfy", "Lightx2v/lightx2v_I2V_14B_480p_cfg_step_distill_rank64_bf16.safetensors")
                           && hasDep(wiv, "Comfy-Org/Wan_2.1_ComfyUI_repackaged", "split_files/text_encoders/umt5_xxl_fp8_e4m3fn_scaled.safetensors");
                sb.AppendLine(((kreDep && mosDep && wanDep) ? "ImgFix.Deps=OK" : "ImgFix.Deps=FAIL")
                    + " krea=" + kreDep + " moss=" + mosDep + " wan=" + wanDep);

                int stray = 0, subpath = 0;
                foreach (ModelEntry m in img)
                {
                    foreach (QuantFile qf in m.Common)
                    {
                        string p = qf.Path ?? "";
                        if (qf.Repo != null && (qf.Repo.StartsWith("gguf") || qf.Repo.IndexOf(".gguf") >= 0)) stray++;
                        if (countExt(p) > 1) stray++;
                        if (p.IndexOf('/') >= 0) subpath++;
                    }
                }
                sb.AppendLine((stray == 0 ? "ImgFix.StrayDep=OK" : "ImgFix.StrayDep=FAIL") + " stray=" + stray
                    + " subpathDeps=" + subpath + " imageModels=" + img.Count);

                // 主文件模板必须锁定 TURBO 子目录（仓库同时有 BASE/ 与 TURBO/，靠名字最短会误选 BASE）
                bool tplOk = kre != null && string.Equals(kre.MainFileTemplate, "TURBO/Krea-2-Turbo-{q}.gguf", StringComparison.Ordinal);
                sb.AppendLine((tplOk ? "ImgFix.Tpl=OK" : "ImgFix.Tpl=FAIL")
                    + " kreaTpl=" + (kre == null ? "null" : kre.MainFileTemplate));
            }
            catch (Exception ex)
            {
                sb.AppendLine("ImgFix.Exception=" + ex.Message);
            }
            // ===== v3.4.1 imgfix-end =====

            sb.AppendLine("-- v3.0.0 并发分片下载 --");
            sb.AppendLine("BuiltinMirrors=" + string.Join(",", DownloadEngine.BuiltinFileMirrors)
                + " HasM1M2=" + (Array.IndexOf(DownloadEngine.BuiltinFileMirrors, "https://m1.locmodel.com") >= 0
                              || Array.IndexOf(DownloadEngine.BuiltinFileMirrors, "https://m2.locmodel.com") >= 0));
            sb.AppendLine("SegConnections=" + DownloadConfig.Connections + " MinSegMB=" + DownloadConfig.MinSegMB
                + " SegmentEnabled=" + DownloadConfig.SegmentEnabled + " Cfg=" + DownloadConfig.CfgPath
                + " CfgExists=" + File.Exists(DownloadConfig.CfgPath));
            sb.AppendLine("SegCombo=" + (cboSeg == null ? "null" : cboSeg.SelectedIndex + "/" + cboSeg.Text)
                + " SegState=" + (lblSegState == null ? "null" : lblSegState.Bounds.Width + "x" + lblSegState.Bounds.Height));
            foreach (long tot in new long[] { 3L * 1024 * 1024 * 1024, 5L * 1024 * 1024 * 1024 + 7, 1L << 40 })
            {
                foreach (int cn in new int[] { 2, 4, 8 })
                {
                    long[] st, ln;
                    SegmentedFetcher.Plan(tot, cn, out st, out ln);
                    bool ok = st[0] == 0;
                    long acc = 0;
                    for (int i = 0; i < st.Length; i++)
                    {
                        if (st[i] != acc || ln[i] <= 0) ok = false;
                        acc += ln[i];
                    }
                    if (acc != tot) ok = false;
                    sb.AppendLine(string.Format("  Plan({0}B,{1}片) ok={2} 每片≈{3:0.0}MB sum={4}",
                        tot, cn, ok, (double)tot / cn / 1048576.0, acc));
                }
            }
            // 半成品判读：分片状态文件存在 → 视为分片；不存在 → 单连接
            string tmpSeg = Path.Combine(Path.GetTempPath(), "locmodel_segcheck_" + Guid.NewGuid().ToString("N") + ".part");
            sb.AppendLine("SegDetect.None=" + SegmentedFetcher.IsSegmentedPart(tmpSeg));

            // ===== v3.1.1 自检：站点只认「下载站点」栏位（无 huggingface.co 兜底）=====
            {
                bool onlyDefault = DownloadEngine.BuiltinFileMirrors.Length == 1
                    && DownloadEngine.BuiltinFileMirrors[0] == SiteStore.DefaultSite;
                bool noHfCom = true;
                foreach (string b in DownloadEngine.BuiltinFileMirrors)
                    if (b.IndexOf("huggingface.co", StringComparison.OrdinalIgnoreCase) >= 0) noHfCom = false;
                sb.AppendLine("SitePolicy=" + (onlyDefault && noHfCom ? "OK" : "FAIL")
                    + " DefaultSites=[" + string.Join(",", DownloadEngine.BuiltinFileMirrors) + "] NoHfCom=" + noHfCom);

                string[] backupHf = CatalogService.HfBasesSnapshot();
                string[] backupMir = DownloadEngine.MirrorsSnapshot();

                CatalogService.SetHfBases(new string[] { "https://example.org" });
                DownloadEngine.SetMirrors(new string[] { "https://example.org" });
                string[] hf1 = CatalogService.HfBasesSnapshot();
                string[] mir1 = DownloadEngine.MirrorsSnapshot();
                bool follow = hf1.Length == 1 && hf1[0] == "https://example.org"
                    && mir1.Length == 1 && mir1[0] == "https://example.org";
                sb.AppendLine("SiteFollow=" + (follow ? "OK" : "FAIL")
                    + " 只填一个站点 → HfBases=[" + string.Join(",", hf1) + "] Mirrors=[" + string.Join(",", mir1) + "]");

                // 栏位留空：只回填默认站点，不额外追加任何站点
                CatalogService.SetHfBases(new string[0]);
                DownloadEngine.SetMirrors(new string[0]);
                string[] hf2 = CatalogService.HfBasesSnapshot();
                string[] mir2 = DownloadEngine.MirrorsSnapshot();
                bool emptyOk = hf2.Length == 1 && hf2[0] == SiteStore.DefaultSite
                    && mir2.Length == 1 && mir2[0] == SiteStore.DefaultSite;
                sb.AppendLine("SiteEmptyFallback=" + (emptyOk ? "OK" : "FAIL")
                    + " 空栏位 → HfBases=[" + string.Join(",", hf2) + "] Mirrors=[" + string.Join(",", mir2) + "]");

                CatalogService.SetHfBases(backupHf);
                DownloadEngine.SetMirrors(backupMir);
            }
            try
            {
                File.WriteAllText(tmpSeg, "0123456789");
                File.WriteAllText(tmpSeg + ".seg", "size=100\r\nseg0=10\r\nseg1=30\r\n");
                sb.AppendLine("SegDetect.HasSeg=" + SegmentedFetcher.IsSegmentedPart(tmpSeg)
                    + " Progress=" + SegmentedFetcher.ProgressOf(tmpSeg));
            }
            finally
            {
                try { if (File.Exists(tmpSeg)) File.Delete(tmpSeg); } catch { }
                try { if (File.Exists(tmpSeg + ".seg")) File.Delete(tmpSeg + ".seg"); } catch { }
            }
            sb.AppendLine("HfBases=" + string.Join(",", CatalogService.HfBasesSnapshot()));
            sb.AppendLine("QuantCount=" + cboQuant.Items.Count + " title=" + lblTitle.Text);
            sb.AppendLine("DepsShown=" + lstDeps.Items.Count + " size=" + lblSize.Text);
            sb.AppendLine("FormSize=" + Width + "x" + Height + " ListBox=" + lstModels.ClientSize.Width + "x" + lstModels.ClientSize.Height + " visible=" + lstModels.Visible);
            sb.AppendLine("DetailPanel=" + pnlDetail.ClientSize.Width + "x" + pnlDetail.ClientSize.Height + " DepsList=" + lstDeps.ClientSize.Width + "x" + lstDeps.ClientSize.Height);
            sb.AppendLine("-- 前 6 条列表项 --");
            for (int i = 0; i < lstModels.Items.Count && i < 6; i++)
                sb.AppendLine("  " + i + ": " + _view[i].Name + " | " + _view[i].Category + " | 量化 " + _view[i].Quants.Count);
            sb.AppendLine("-- 分类切换 --");
            foreach (string c in new string[] { "图像模型", "视频模型", "语言 / 推理" })
            {
                SetCategory(c);
                sb.AppendLine("  " + c + " -> " + lstModels.Items.Count + " 项");
            }
            SetCategory("全部");

            // ===== v2.4.2 自检：版本差异表 / 规格字段 / token 打码 / 就地半成品 =====
            sb.AppendLine("-- v2.4.2 版本适配 --");
            foreach (string v in LocModelProfile.Versions)
            {
                LocModelProfile p = LocModelProfile.Get(v);
                List<ModelEntry> im = EmbeddedImageCatalog.Build(v);
                int withSpec = 0;
                foreach (ModelEntry me in im) if (me.HasSpec) withSpec++;
                sb.AppendLine("  " + v + ": label=" + LocModelProfile.LabelOf(v)
                    + " temp=" + p.TempSubDir + " lora=" + p.HasLoraDir + " comfy=" + p.RecognizeComfyDir
                    + " token=" + p.HasHfToken + " accelNodes=" + p.HasAccelNodes + " ghMirror=" + p.HasGithubMirror
                    + " catalogSpec=" + p.CatalogHasSpec + " imgAuthority=" + p.ImageAuthority
                    + " scanPart=" + p.ScanInlinePart + " images=" + im.Count + " imgSpec=" + withSpec);
            }
            sb.AppendLine("DefaultVersion=" + LocModelProfile.DefaultVersion
                + " Normalize(3.6.0)=" + LocModelProfile.Normalize("3.6.0")
                + " Normalize(v3.6)=" + LocModelProfile.Normalize("v3.6")
                + " Normalize(3.6.0-beta)=" + LocModelProfile.Normalize("3.6.0-beta")
                + " Normalize(3.5.0)=" + LocModelProfile.Normalize("3.5.0")
                + " Normalize(v3.5)=" + LocModelProfile.Normalize("v3.5")
                + " Normalize(3.5.0-beta)=" + LocModelProfile.Normalize("3.5.0-beta")
                + " Normalize(9.9)=" + LocModelProfile.Normalize("9.9"));

            // ===== v3.1.0 自检：下载前复核（已存在判定 / 绿色标注 / 「（已存在）」后缀）=====
            sb.AppendLine("-- v3.1.0 下载前复核 --");
            {
                string dir = Path.Combine(Path.GetTempPath(), "locmodel_precheck_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                try
                {
                    string pDone = Path.Combine(dir, "done.gguf");
                    string pPart = Path.Combine(dir, "half.gguf");
                    string pEmpty = Path.Combine(dir, "empty.gguf");
                    string pShort = Path.Combine(dir, "short.gguf");
                    string pMissing = Path.Combine(dir, "missing.gguf");

                    File.WriteAllBytes(pDone, new byte[2048]);              // 完整成品
                    File.WriteAllBytes(pPart, new byte[2048]);              // 成品 + 就地 .part 残留 → 未下完
                    File.WriteAllText(pPart + ".part", "stub");
                    File.WriteAllBytes(pEmpty, new byte[0]);                // 0 字节 → 未完成
                    File.WriteAllBytes(pShort, new byte[1024]);             // 小于声明大小 → 未完成
                    File.WriteAllBytes(Path.Combine(dir, "mmproj-x-F16.gguf"), new byte[16]); // mmproj 已存在
                    File.WriteAllText(Path.Combine(dir, "mmproj-y-F16.gguf.part"), "stub");   // mmproj 半成品不计数

                    sb.AppendLine("  IsReady.done(未知大小)=" + DepsPrecheck.IsReady(pDone, -1)
                        + " done(声明2048)=" + DepsPrecheck.IsReady(pDone, 2048)
                        + " half(有.part)=" + DepsPrecheck.IsReady(pPart, -1)
                        + " empty=" + DepsPrecheck.IsReady(pEmpty, -1)
                        + " short(声明4096)=" + DepsPrecheck.IsReady(pShort, 4096)
                        + " missing=" + DepsPrecheck.IsReady(pMissing, -1)
                        + " null=" + DepsPrecheck.IsReady(null, -1));
                    sb.AppendLine("  HasMmproj.dir=" + DepsPrecheck.HasMmproj(dir)
                        + " 空目录=" + DepsPrecheck.HasMmproj(Path.Combine(dir, "nope")));
                    sb.AppendLine("  Suffix(true)=" + DepsPrecheck.Suffix(true)
                        + " Suffix(false)=[" + DepsPrecheck.Suffix(false) + "]");
                    sb.AppendLine("  CountText(3,1)=" + DepsPrecheck.CountText(3, 1));
                    DepsRow dr = new DepsRow("主文件  x  →  y" + DepsPrecheck.Suffix(true), true, pDone);
                    sb.AppendLine("  RowText=" + dr.Text + " Exists=" + dr.Exists
                        + " DrawColor=" + (dr.Exists ? "CExists(Green)" : "CText"));
                }
                finally
                {
                    try { Directory.Delete(dir, true); } catch { }
                }
            }
            // v3.1.0：真实目录抽样 —— 用本机 models 目录实际情况核对绿色标注是否按复核结果生效
            sb.AppendLine("  -- 真实目录抽样（" + txtDir.Text + "）--");
            foreach (string id in new string[] { "z-image-turbo", "qwen-image-2.1" })
            {
                int idx = -1;
                for (int i = 0; i < _view.Count; i++) if (_view[i].Id == id) { idx = i; break; }
                if (idx < 0) { sb.AppendLine("    " + id + "：未在列表中"); continue; }
                lstModels.SelectedIndex = idx;
                Application.DoEvents();
                sb.AppendLine("    " + id + " quant=" + (cboQuant.SelectedItem == null ? "" : cboQuant.SelectedItem.ToString())
                    + " 标题=" + lblDepTitle.Text);
                int n = 0, ex2 = 0;
                foreach (object o in lstDeps.Items)
                {
                    DepsRow r = o as DepsRow;
                    if (r == null) continue;
                    n++;
                    if (r.Exists) ex2++;
                    if (n <= 6) sb.AppendLine("      [" + (r.Exists ? "绿色" : "常规") + "] " + r.Text);
                }
                sb.AppendLine("      合计 " + n + " 项，绿色 " + ex2 + " 项");
            }
            // v3.1.0：真实绘制路径验证 —— 直接调用自绘例程画到离屏位图，统计绿色像素，确认已存在行确实被画成绿色
            {
                List<object> keep = new List<object>();
                foreach (object o in lstDeps.Items) keep.Add(o);
                lstDeps.Items.Clear();
                lstDeps.Items.Add(new DepsRow("主文件  x  →  y" + DepsPrecheck.Suffix(true), true, null));
                lstDeps.Items.Add(new DepsRow("依赖    x  →  z", false, null));
                int green1 = 0, green2 = 0;
                using (Bitmap b = new Bitmap(640, 44))
                {
                    using (Graphics g = Graphics.FromImage(b))
                    {
                        g.Clear(Color.FromArgb(255, 0, 0, 0));
                        LstDeps_DrawItem(lstDeps, new DrawItemEventArgs(g, lstDeps.Font,
                            new Rectangle(0, 0, 640, 22), 0, DrawItemState.None));
                        LstDeps_DrawItem(lstDeps, new DrawItemEventArgs(g, lstDeps.Font,
                            new Rectangle(0, 22, 640, 22), 1, DrawItemState.None));
                    }
                    for (int y = 0; y < 44; y++)
                        for (int x = 0; x < 640; x++)
                        {
                            Color c = b.GetPixel(x, y);
                            bool isGreen = c.G > 150 && c.G > c.R + 30 && c.G > c.B + 20;
                            if (!isGreen) continue;
                            if (y < 22) green1++; else green2++;
                        }
                }
                sb.AppendLine("  绘制验证：已存在行绿色像素=" + green1 + "（>20 视为标绿成功），未存在行绿色像素=" + green2);
                lstDeps.Items.Clear();
                foreach (object o in keep) lstDeps.Items.Add(o);
            }
            {
                string det;
                string dv = LocModelProfile.Detect(info.ExePath, info.HasAccelLines, info.HasV35Settings, out det);
                sb.AppendLine("Detect=" + dv + " (" + det + ")");
            }
            int specAll = 0;
            foreach (ModelEntry me in _all) if (me.HasSpec) specAll++;
            sb.AppendLine("SpecFields=" + specAll + "/" + _all.Count);
            int shown = 0;
            foreach (ModelEntry me in _all)
            {
                if (!me.HasSpec) continue;
                if (shown++ >= 3) break;
                sb.AppendLine("  SpecSample=" + me.Id + " -> " + me.SpecText);
            }
            sb.AppendLine("MaskToken=" + CatalogService.MaskToken("hf_abcdefghijklmnc81")
                + " short=" + CatalogService.MaskToken("abc")
                + " empty=" + CatalogService.MaskToken(""));
            sb.AppendLine("-- 图像清单核对日志 (" + _profile.Version + ") --");
            foreach (string ln in log2.Replace("\r", "").Split('\n'))
                if (ln.Trim().Length > 0) sb.AppendLine("  " + ln.Trim());
            {
                // 用假 token 断言 Authorization 只在直连 huggingface.co 时携带
                string real = info.HfToken;
                CatalogService.SetHfToken("hf_FAKEfakeFAKEfakeFAKEc81");
                sb.AppendLine("AuthHF=" + CatalogService.DebugAuthHeader("https://huggingface.co/api/models/leejet/Qwen-Image-2.1-GGUF")
                    + " AuthMirror=" + CatalogService.DebugAuthHeader("https://hf-mirror.com/api/models/leejet/Qwen-Image-2.1-GGUF")
                    + " AuthOther=" + CatalogService.DebugAuthHeader("https://example.com/x"));
                CatalogService.SetHfToken(real);
            }
            {
                List<string> parts = HalfPartScan.ScanTree(info.ModelsDir, 2, 20);
                sb.AppendLine("InlineParts(scanTree)=" + parts.Count);
                foreach (string ps in parts) sb.AppendLine("  part" + ps);
            }

            // ===== v2.4.2 自检：详情面板布局与规格行（逐个模型点一遍，检查重叠/选中失败）=====
            sb.AppendLine("-- 详情面板布局 --");
            {
                int selOk = 0, selFail = 0, specRows = 0, overlap = 0;
                string lastDesc = "", lastRepo = "", lastSize = "";
                for (int i = 0; i < lstModels.Items.Count; i++)
                {
                    try
                    {
                        lstModels.SelectedIndex = i;
                        Application.DoEvents();
                        if (_sel == null) { selFail++; sb.AppendLine("  SEL-FAIL idx=" + i + " item=" + lstModels.Items[i]); continue; }
                        selOk++;
                        if (lblDesc.Text != null && lblDesc.Text.IndexOf("模型规格") >= 0) specRows++;
                        bool bad = lblDesc.Bottom > lblRepo.Top || lblRepo.Bottom > cboQuant.Top
                            || cboQuant.Bottom > btnDownload.Top || btnDownload.Bottom > pb.Top
                            || pb.Bottom > lblDepTitle.Top || lblDepTitle.Bottom > lstDeps.Top;
                        if (bad)
                        {
                            overlap++;
                            sb.AppendLine("  OVERLAP idx=" + i + " desc=" + lblDesc.Bounds + " repo=" + lblRepo.Bounds
                                + " quant=" + cboQuant.Bounds + " btn=" + btnDownload.Bounds + " pb=" + pb.Bounds
                                + " dep=" + lblDepTitle.Bounds + " list=" + lstDeps.Bounds);
                        }
                        lastDesc = (lblDesc.Text ?? "").Replace("\r\n", " | ");
                        lastRepo = lblRepo.Text; lastSize = lblSize.Text;
                    }
                    catch (Exception ex)
                    {
                        selFail++;
                        sb.AppendLine("  SEL-EX idx=" + i + " item=" + lstModels.Items[i] + " -> " + ex.GetType().Name + ": " + ex.Message);
                    }
                }
                sb.AppendLine("  selOk=" + selOk + " selFail=" + selFail + " specRows=" + specRows + " overlap=" + overlap);
                sb.AppendLine("  lastDesc=" + lastDesc);
                sb.AppendLine("  lastRepo=" + lastRepo + " lastSize=" + lastSize);
            }

            // ===== v3.1.2 自检：在线搜索下载目录记忆 / 落点 / 下载队列 =====
            sb.AppendLine("-- v3.1.2 在线搜索下载目录 + 队列 --");
            {
                string oldOverride = HubDestStore.OverridePath;
                string d1 = Path.Combine(Path.GetTempPath(), "locmodel_dest_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(d1);
                HubDestStore.OverridePath = Path.Combine(d1, "hubdest.txt");
                try
                {
                    int ok2 = 0, fail2 = 0;
                    sb.AppendLine("  CfgPath=" + HubDestStore.CfgPath);

                    // 1) 没有配置文件 → 默认「下载到主界面目录」
                    int m0; string r0;
                    HubDestStore.Load(out m0, out r0);
                    bool defMain = m0 == HubDestStore.ModeMain && r0.Length == 0 && HubDestStore.IsReady(m0, r0);
                    if (defMain) ok2++; else fail2++;
                    sb.AppendLine("  Load.无文件=" + (defMain ? "OK" : "FAIL") + " mode=" + m0 + " dir=[" + r0 + "]");

                    // 2) 保存 / 读取往返一致
                    string custom = Path.Combine(d1, "自定义 目录");
                    HubDestStore.Save(HubDestStore.ModeCustom, custom);
                    int m1; string r1;
                    HubDestStore.Load(out m1, out r1);
                    bool roundOk = m1 == HubDestStore.ModeCustom && r1 == custom;
                    if (roundOk) ok2++; else fail2++;
                    sb.AppendLine("  RoundTrip=" + (roundOk ? "OK" : "FAIL") + " mode=" + m1 + " dir=[" + r1 + "]");

                    // 3) mode=1 但目录为空 → 未就绪；mode=0 且目录为空 → 就绪（回落到主界面目录）
                    HubDestStore.Save(HubDestStore.ModeCustom, "");
                    int m2; string r2;
                    HubDestStore.Load(out m2, out r2);
                    bool readyOk = r2.Length == 0 && !HubDestStore.IsReady(m2, r2)
                        && HubDestStore.IsReady(HubDestStore.ModeMain, "");
                    if (readyOk) ok2++; else fail2++;
                    sb.AppendLine("  IsReady=" + (readyOk ? "OK" : "FAIL")
                        + " 自定义空目录=" + HubDestStore.IsReady(m2, r2)
                        + " 主目录空=" + HubDestStore.IsReady(HubDestStore.ModeMain, "")
                        + " mode=" + m2 + " dir=[" + r2 + "]");

                    // 4) 目录文本归一化：去引号/转绝对/去尾分隔符/滤非法字符
                    bool normQuoted = HubDestStore.Normalize("  \"  " + d1 + "\\\\ \"  ") == d1
                        && HubDestStore.Normalize(null) == "" && HubDestStore.Normalize("C:/a/b/") == @"C:\a\b";
                    if (normQuoted) ok2++; else fail2++;
                    sb.AppendLine("  Normalize=" + (normQuoted ? "OK" : "FAIL")
                        + " quoted=[" + HubDestStore.Normalize("  \"  " + d1 + "\\\\ \"  ") + "]"
                        + " empty=[" + HubDestStore.Normalize(null) + "]"
                        + " bad=[" + HubDestStore.Normalize("C:\\a|b?c") + "]");

                    // 5) 生效基目录 + 落盘子目录：destDir=null 等同 v3.1.1（落主界面目录）
                    string baseMain = @"E:\LocModels";
                    string effNull = HubDestStore.EffDir(baseMain, null);
                    string effCus = HubDestStore.EffDir(baseMain, custom);
                    string dNull = HubDestStore.ModelDirOf(effNull, "owner/repo");
                    string dCus = HubDestStore.ModelDirOf(effCus, "owner/repo");
                    bool effOk = effNull == baseMain && effCus == custom
                        && dNull == Path.Combine(baseMain, "owner__repo")
                        && dCus == Path.Combine(custom, "owner__repo");
                    if (effOk) ok2++; else fail2++;
                    sb.AppendLine("  Land=" + (effOk ? "OK" : "FAIL")
                        + " destDir=null→[" + dNull + "] custom→[" + dCus + "]");

                    // 6) 在线搜索清单落点（BuildHubItems）
                    string bdir = Path.Combine(d1, "hubmain");
                    string mdir;
                    List<DownloadItem> hItems = BuildHubItems("owner/repo", "Q4_K_M",
                        new string[] { "sub/model-Q4_K_M.gguf", "mmproj-F16.gguf" },
                        new long[] { 4096, 512 }, bdir, out mdir);
                    bool buildOk = mdir == Path.Combine(bdir, "owner__repo") && hItems.Count == 2
                        && hItems[0].DestPath == Path.Combine(mdir, "model-Q4_K_M.gguf")
                        && hItems[1].DestPath == Path.Combine(mdir, "mmproj-F16.gguf")
                        && hItems[0].ExpectedSize == 4096 && hItems[1].ExpectedSize == 512;
                    if (buildOk) ok2++; else fail2++;
                    sb.AppendLine("  BuildHubItems=" + (buildOk ? "OK" : "FAIL") + " mainDir=" + mdir
                        + " dest0=" + hItems[0].DestPath + " size=["
                        + hItems[0].ExpectedSize + "," + hItems[1].ExpectedSize + "]");

                    // 7) 队列：FIFO / 去重 / 上限 8 / 取消不清队列
                    bool keepBusy = _busy;
                    _busy = true;                       // 挡住调度，只验证排队逻辑（不触发真实下载）
                    ClearQueue();
                    DownloadJob ja = new DownloadJob(); ja.Repo = "o/a"; ja.Quant = "Q4"; ja.DestDir = bdir;
                    DownloadJob jb = new DownloadJob(); jb.Repo = "o/b"; jb.Quant = "Q4"; jb.DestDir = bdir;
                    DownloadJob jc = new DownloadJob(); jc.Repo = "o/a"; jc.Quant = "Q4"; jc.DestDir = custom; // 同仓库不同目录 → 不算重复
                    string n1, n2, n3, n4;
                    bool q1 = EnqueueJob(ja, out n1);
                    bool q2 = EnqueueJob(jb, out n2);
                    bool q3 = EnqueueJob(jc, out n3);
                    bool q4 = EnqueueJob(ja, out n4);          // 重复 → 拒绝
                    string head = _queue.Count > 0 ? _queue.Peek().Repo + "/" + _queue.Peek().Quant : "";
                    bool fifoOk = _queue.Count == 3 && head == "o/a/Q4" && q1 && q2 && q3 && !q4;
                    if (fifoOk) ok2++; else fail2++;
                    sb.AppendLine("  队列FIFO=" + (fifoOk ? "OK" : "FAIL")
                        + " count=" + _queue.Count + " head=" + head + " 重复被拒=" + (!q4) + " note=[" + n4 + "]");

                    int accepted = 0;
                    for (int i = 0; i < 6; i++)
                    {
                        DownloadJob jx = new DownloadJob();
                        jx.Repo = "o/x" + i; jx.Quant = "Q4"; jx.DestDir = bdir;
                        string nx;
                        if (EnqueueJob(jx, out nx)) accepted++;
                    }
                    DownloadJob jy = new DownloadJob();
                    jy.Repo = "o/overflow"; jy.Quant = "Q4"; jy.DestDir = bdir;
                    string nFull;
                    bool qFull = EnqueueJob(jy, out nFull);
                    bool capOk = accepted == 5 && !qFull && _queue.Count == QueueMax;
                    if (capOk) ok2++; else fail2++;
                    sb.AppendLine("  队列上限=" + (capOk ? "OK" : "FAIL")
                        + " 再收=" + accepted + " count=" + _queue.Count + " 超限被拒=" + (!qFull) + " note=[" + nFull + "]");

                    int before = _queue.Count;
                    RequestCancel();                      // 只取消当前任务，队列原样保留
                    bool cancelOk = _queue.Count == before;
                    if (cancelOk) ok2++; else fail2++;
                    sb.AppendLine("  取消不清队列=" + (cancelOk ? "OK" : "FAIL")
                        + " before=" + before + " after=" + _queue.Count);
                    ClearQueue();
                    bool clearOk = _queue.Count == 0 && _current == null;
                    if (clearOk) ok2++; else fail2++;
                    sb.AppendLine("  清空队列=" + (clearOk ? "OK" : "FAIL") + " count=" + _queue.Count + " label=[" + lblQueue.Text + "]");
                    _busy = keepBusy;
                    sb.AppendLine("  v312.sum ok=" + ok2 + " fail=" + fail2);
                    if (fail2 > 0) Environment.ExitCode = 1;
                }
                finally
                {
                    HubDestStore.OverridePath = oldOverride;
                    try { if (Directory.Exists(d1)) Directory.Delete(d1, true); } catch { }
                }
            }

            // ===== v3.1.3 自检：按钮状态统一裁决 / 解析窗口防重复 / FinishJob 收口 / 队列状态文本 / 单实例互斥 =====
            sb.AppendLine("-- v3.1.3 按钮状态 + 单实例 --");
            int ok3 = 0, fail3 = 0;
            {
                bool keepQuiet = AutoQuiet;
                AutoQuiet = true;                       // 自检期间禁止汇总弹窗阻塞
                try
                {
                    // 1) 对外可见版本号
                    bool verOk = Text == "LocModel 模型下载器 v3.4.1" && Text.IndexOf("v3.1.5") < 0 && Text.IndexOf("v3.1.3") < 0;
                    if (verOk) ok3++; else fail3++;
                    sb.AppendLine("  版本号=" + (verOk ? "OK" : "FAIL") + " title=[" + Text + "]");

                    // 2) 空闲态：可开始下载、取消不可用
                    _submitting = false; _cancelling = false; _busy = false; _current = null;
                    UpdateActionState();
                    bool idleOk = btnDownload.Enabled && !btnCancel.Enabled;
                    if (idleOk) ok3++; else fail3++;
                    sb.AppendLine("  空闲态=" + (idleOk ? "OK" : "FAIL")
                        + " btnDownload=" + btnDownload.Enabled + " btnCancel=" + btnCancel.Enabled);

                    // 3) 清单解析窗口：只禁「开始下载」防重复点击，不禁用取消（不再整段禁用）
                    _submitting = true; _current = null;
                    UpdateActionState();
                    bool subOk = !btnDownload.Enabled && !btnCancel.Enabled;
                    if (subOk) ok3++; else fail3++;
                    sb.AppendLine("  解析窗口=" + (subOk ? "OK" : "FAIL")
                        + " btnDownload=" + btnDownload.Enabled + " btnCancel=" + btnCancel.Enabled);

                    // 4) 下载执行中：内核在跑，「开始下载」依然可用（可继续把任务提交进队列），取消可用
                    _submitting = false;
                    DownloadJob jr = new DownloadJob();
                    jr.Repo = "o/run"; jr.Quant = "Q4"; jr.DestDir = @"E:\x";
                    _current = jr; _busy = true;
                    UpdateActionState();
                    bool runOk = btnDownload.Enabled && btnCancel.Enabled;
                    if (runOk) ok3++; else fail3++;
                    sb.AppendLine("  执行中=" + (runOk ? "OK" : "FAIL")
                        + " btnDownload=" + btnDownload.Enabled + " btnCancel=" + btnCancel.Enabled);

                    // 5) 取消中：取消按钮置灰，但仍可继续提交新任务
                    _cancelling = true;
                    UpdateActionState();
                    bool cancOk = btnDownload.Enabled && !btnCancel.Enabled;
                    if (cancOk) ok3++; else fail3++;
                    sb.AppendLine("  取消中=" + (cancOk ? "OK" : "FAIL")
                        + " btnDownload=" + btnDownload.Enabled + " btnCancel=" + btnCancel.Enabled);

                    // 6) FinishJob 收口：唯一清 _busy 的地方，同时恢复按钮
                    _busy = true; _cancelling = true;
                    FinishJob(false, true);
                    bool finOk = !_busy && !_cancelling && _current == null
                        && btnDownload.Enabled && !btnCancel.Enabled;
                    if (finOk) ok3++; else fail3++;
                    sb.AppendLine("  FinishJob=" + (finOk ? "OK" : "FAIL")
                        + " busy=" + _busy + " cancelling=" + _cancelling
                        + " current=" + (_current == null ? "null" : _current.Repo)
                        + " btnDownload=" + btnDownload.Enabled + " btnCancel=" + btnCancel.Enabled);

                    // 7) 队列状态文本（在线搜索窗口读这个）
                    string idleText = QueueStatusText();
                    bool q1 = idleText.IndexOf("空闲") >= 0 && !QueueFullNow;
                    if (q1) ok3++; else fail3++;
                    sb.AppendLine("  队列空闲文本=" + (q1 ? "OK" : "FAIL") + " [" + idleText + "]");
                    bool keepBusy3 = _busy;
                    _busy = true;                       // 挡住调度，只看文案
                    ClearQueue();
                    DownloadJob jq = new DownloadJob();
                    jq.Repo = "o/queue"; jq.Quant = "Q4"; jq.DestDir = @"E:\x";
                    string nq;
                    bool qAdd = EnqueueJob(jq, out nq);
                    string busyText = QueueStatusText();
                    bool q2 = qAdd && busyText.IndexOf("等待 1 个") >= 0;
                    if (q2) ok3++; else fail3++;
                    sb.AppendLine("  队列忙时文本=" + (q2 ? "OK" : "FAIL") + " [" + busyText + "]");
                    ClearQueue();
                    _busy = keepBusy3;

                    // 8) 单实例互斥：同名 Mutex 第二次创建必须拿到 created=false
                    // v3.4.1：若外部已有同名实例持锁（用户开着下载器时跑 --selftest 很常见），第一次创建就拿到
                    //         created1=false，此时判定为「外部实例占用」而非缺陷，记为 SKIP 不计入 fail。
                    bool created1 = false, created2 = true;
                    using (Mutex m1 = new Mutex(true, Program.SingleInstanceName, out created1))
                    {
                        using (Mutex m2 = new Mutex(true, Program.SingleInstanceName, out created2)) { }
                    }
                    bool externalHold = !created1;
                    bool singleOk = created1 && !created2;
                    if (singleOk) ok3++;
                    else if (!externalHold) fail3++;
                    sb.AppendLine("  单实例互斥=" + (singleOk ? "OK" : (externalHold ? "SKIP(外部实例占用)" : "FAIL"))
                        + " first=" + created1 + " second=" + created2
                        + " name=[" + Program.SingleInstanceName + "]");
                }
                catch (Exception ex3) { fail3++; sb.AppendLine("  v313 异常: " + ex3.Message); }
                finally
                {
                    AutoQuiet = keepQuiet;
                    _busy = false; _submitting = false; _cancelling = false; _current = null;
                    _batchDone = 0; _batchFail = 0; _batchCancel = 0;   // 清掉自检造的计数，避免延迟回调弹汇总框
                    try { ClearQueue(); } catch { }
                    try { UpdateActionState(); } catch { }
                }
            }
            sb.AppendLine("  v313.sum ok=" + ok3 + " fail=" + fail3);
            if (fail3 > 0) Environment.ExitCode = 1;

            txtDir.Text = @"E:\TestModels";
            UpdateDirState();
            sb.AppendLine("MismatchState=" + lblDirState.Text);
            sb.AppendLine("MismatchSameDir=" + SameDir(txtDir.Text, _info.ModelsDir));
            txtDir.Text = info.ModelsDir;
            Console.WriteLine(sb.ToString());
        }
    }

    static class Program
    {
        // v3.1.3：单实例互斥 —— 下载队列与下载内核都在进程内，双开会让两个实例同时往同一模型目录落盘
        public const string SingleInstanceName = @"Local\LocModelDownloader_SingleInstance_v3";
        static Mutex _singleInstance = null;

        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        // v3.1.3：非首实例把已存在的主窗口还原并置前
        static bool TryActivateExistingInstance()
        {
            try
            {
                System.Diagnostics.Process cur = System.Diagnostics.Process.GetCurrentProcess();
                System.Diagnostics.Process[] all = System.Diagnostics.Process.GetProcessesByName(cur.ProcessName);
                foreach (System.Diagnostics.Process p in all)
                {
                    try
                    {
                        if (p.Id == cur.Id) continue;
                        IntPtr h = p.MainWindowHandle;
                        if (h == IntPtr.Zero) continue;
                        ShowWindow(h, 9);          // SW_RESTORE
                        SetForegroundWindow(h);
                        Console.WriteLine("已有实例在运行，已切换到该窗口（PID " + p.Id + "）");
                        return true;
                    }
                    catch { }
                    finally { try { p.Dispose(); } catch { } }
                }
            }
            catch { }
            return false;
        }

        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // v3.1.3：命令行自动化（--selftest / --segtest / --setconn / --hubget 等）绕开单实例互斥，
            // 避免回归脚本被正在运行的界面实例拦住
            bool cliMode = args.Length > 0 && args[0] != null && args[0].StartsWith("--");
            if (!cliMode)
            {
                bool created = false;
                try { _singleInstance = new Mutex(true, SingleInstanceName, out created); }
                catch { created = true; }               // 互斥对象创建失败时按首实例放行，不阻塞用户
                if (!created)
                {
                    if (!TryActivateExistingInstance())
                        MessageBox.Show("LocModel 下载器已在运行中，请从任务栏切换过去。", "已在运行",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }

            // v3.0.0：--setconn <N> 直接改写并发连接数（无界面，便于脚本验收）
            if (args.Length > 1 && args[0] == "--setconn")
            {
                int n;
                if (!int.TryParse(args[1], out n)) { Console.WriteLine("ERR bad N"); return; }
                DownloadConfig.Load();
                DownloadConfig.SetConnections(n);
                Console.WriteLine("Connections=" + DownloadConfig.Connections + " MinSegMB=" + DownloadConfig.MinSegMB
                                  + " Cfg=" + DownloadConfig.CfgPath);
                return;
            }

            // v3.0.0：--segtest <url> <dest> [conns] [minMB] 分片内核端到端验收（不经过界面、不碰 LocModel 目录）
            if (args.Length > 2 && args[0] == "--segtest")
            {
                DownloadConfig.Load();
                int conns = DownloadConfig.Connections;
                if (args.Length > 3) int.TryParse(args[3], out conns);
                int minmb = DownloadConfig.MinSegMB;
                if (args.Length > 4) int.TryParse(args[4], out minmb);
                if (conns < 2) conns = 4;
                string part = args[2] + ".part";
                SegmentedFetcher seg = new SegmentedFetcher();
                seg.Log += delegate(string s) { Console.WriteLine("SEG " + s); };
                DateTime t0 = DateTime.UtcNow;
                double peak = 0;
                SegResult r = seg.Run(args[1], part, -1, conns, (long)minmb * 1024L * 1024L,
                    delegate(long done, double spd) { if (spd > peak) peak = spd; },
                    delegate { return false; });
                double sec = (DateTime.UtcNow - t0).TotalSeconds;
                long len = -1;
                try { if (File.Exists(part)) len = new FileInfo(part).Length; } catch { }
                Console.WriteLine(string.Format("result={0} conns={1} bytes={2} sec={3:0.0} avgMBps={4:0.00} peakMBps={5:0.00}",
                    r, conns, len, sec, sec > 0 ? len / 1048576.0 / sec : 0, peak / 1048576.0));
                if (r == SegResult.Done)
                {
                    try { if (File.Exists(args[2])) File.Delete(args[2]); File.Move(part, args[2]); } catch (Exception ex) { Console.WriteLine("ERR move " + ex.Message); }
                    Console.WriteLine("ok=1");
                }
                else Console.WriteLine("ok=0");
                return;
            }

            // ===== v3.1.5 lip-begin：对口型子系统命令行回归（无界面，走与界面【开始下载】同一段代码）=====
            // 用法：--lipget <落盘根目录> <weights|program|demucs|all> [站点1,站点2 | -]
            if (args.Length > 2 && args[0] == "--lipget")
            {
                string lipRoot = args[1];
                string what = (args[2] == null ? "" : args[2].Trim().ToLowerInvariant());
                List<string> lipSites = new List<string>();
                if (args.Length > 3 && args[3] != null && args[3] != "-")
                    foreach (string s in args[3].Split(new char[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                        if (s.Trim().Length > 0) lipSites.Add(s.Trim());

                DownloadConfig.Load();
                LipsyncEngine job = new LipsyncEngine();
                job.Root = lipRoot;
                job.Key = "hq";
                job.DoWeights = (what == "weights" || what == "all");
                job.DoProgram = (what == "program" || what == "all");
                job.DoDemucs = (what == "demucs" || what == "all");
                job.Sites = lipSites;
                job.Log += delegate(string s) { Console.WriteLine("LIP " + s); };
                job.Progress += delegate(long d, long t, double sp)
                {
                    if (t > 0) Console.WriteLine(string.Format("PROG {0}/{1} {2:0}%", d, t, t > 0 ? d * 100.0 / t : 0));
                };
                DateTime lipT0 = DateTime.UtcNow;
                bool lipOk = job.Run();
                Console.WriteLine(string.Format("LIPRESULT ok={0} sec={1:0.0} root={2}", lipOk, (DateTime.UtcNow - lipT0).TotalSeconds, lipRoot));

                // 落盘核对：按实际使用的清单（真实清单或测试 spec）逐项比对存在性与字节
                string lipSpec = "";
                try { lipSpec = Environment.GetEnvironmentVariable(LipsyncEngine.EnvTestSpec); } catch { }
                List<DownloadItem> checkItems = (lipSpec != null && lipSpec.Trim().Length > 0 && File.Exists(lipSpec.Trim()))
                    ? LipsyncEngine.BuildItemsFromSpec(lipRoot, lipSpec.Trim())
                    : LipsyncEngine.BuildItems(lipRoot, "hq");
                int lipBad = 0, lipGood = 0;
                if (job.DoWeights)
                {
                    foreach (DownloadItem it in checkItems)
                    {
                        long len = -1;
                        try { if (File.Exists(it.DestPath)) len = new FileInfo(it.DestPath).Length; } catch { }
                        bool okOne = len >= 0 && (it.ExpectedSize <= 0 || len == it.ExpectedSize);
                        if (okOne) lipGood++; else lipBad++;
                        Console.WriteLine(string.Format("CHECK {0} len={1} want={2} {3}", okOne ? "OK" : "BAD", len, it.ExpectedSize, it.DestPath));
                    }
                }
                foreach (string rel in new string[] { @"program\" + LipsyncCatalog.ProgramZipName, @"demucs\" + LipsyncCatalog.DemucsFileName })
                {
                    string full = Path.Combine(lipRoot, rel);
                    if (!File.Exists(full) && !(job.DoProgram && rel.StartsWith("program")) && !(job.DoDemucs && rel.StartsWith("demucs"))) continue;
                    long len = -1;
                    try { len = new FileInfo(full).Length; } catch { }
                    Console.WriteLine(string.Format("CHECK {0} len={1} {2}", len > 0 ? "OK" : "BAD", len, full));
                    if (len > 0) lipGood++; else lipBad++;
                }
                Console.WriteLine(string.Format("LIPSUM good={0} bad={1}", lipGood, lipBad));
                return;
            }
            // ===== v3.1.5 lip-end =====

            if (args.Length > 0 && args[0] == "--selftest")
            {
                MainForm f = new MainForm();
                f.SelfTest();
                return;
            }
            if (args.Length > 1 && args[0] == "--uicheck")
            {
                MainForm f = new MainForm();
                f.Show();
                Application.DoEvents();
                // v2.4.2：--uicheck <out.png> [模型序号] 可指定选中项，便于核对详情面板的规格行布局
                if (args.Length > 2)
                {
                    int idx;
                    if (int.TryParse(args[2], out idx))
                    {
                        for (int k = 0; k < 30; k++) { Application.DoEvents(); System.Threading.Thread.Sleep(100); }
                        f.PreviewSelect(idx);
                        for (int k = 0; k < 15; k++) { Application.DoEvents(); System.Threading.Thread.Sleep(100); }
                    }
                }
                System.Threading.Thread.Sleep(800);
                Application.DoEvents();
                Bitmap bmp = new Bitmap(f.Width, f.Height);
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                bmp.Dispose();
                // v3.1.0：DrawToBitmap 抓不到 ListBox 内容，额外用 PrintWindow 抓一份真像素，便于核对绿色标注
                f.SaveWindowPng(Path.ChangeExtension(args[1], ".pw.png"));
                f.Close();
                return;
            }
            if (args.Length > 2 && args[0] == "--hubcheck")
            {
                MainForm f = new MainForm();
                f.Show();
                Application.DoEvents();
                System.Threading.Thread.Sleep(600);
                Application.DoEvents();
                HubBrowserForm h = new HubBrowserForm(f);
                h.Show();
                Application.DoEvents();
                h.UiCheck(args[1], args[2]);
                // v3.1.2：--hubcheck 输出完即干净退出（搜索线程的回调可能在 Close 后再触达已释放窗体）
                Console.Out.Flush();
                Environment.Exit(0);
                return;
            }
            if (args.Length > 3 && args[0] == "--hubget")
            {
                // --hubget <repo> <file> <destDir> [hubDest]  ：走 DownloadFromHub 的端到端链路验证
                MainForm.AutoQuiet = true;   // v3.1.2：无人值守回归，禁止完成汇总弹窗阻塞
                MainForm f = new MainForm();
                f.Show();
                Application.DoEvents();
                System.Threading.Thread.Sleep(500);
                Application.DoEvents();
                f.SetModelsDir(args[3]);
                Application.DoEvents();
                string hubDest = args.Length > 4 ? args[4] : null;   // v3.1.2：null = 主界面目录，非空 = 自定义目录
                bool ok = hubDest == null
                    ? f.DownloadFromHub(args[1], "E2E", new string[] { args[2] }, null)
                    : f.DownloadFromHub(args[1], "E2E", new string[] { args[2] }, null, hubDest);
                Console.WriteLine("start=" + ok + " hubDest=[" + (hubDest == null ? "" : hubDest) + "] note=[" + f.LastQueueNote + "]");
                for (int i = 0; i < 600 && f.IsDownloading; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(200); }
                Application.DoEvents();
                System.Threading.Thread.Sleep(300);
                string dir = args[3];
                if (Directory.Exists(dir))
                    foreach (string sub in Directory.GetDirectories(dir))
                        foreach (string fp in Directory.GetFiles(sub, "*", SearchOption.AllDirectories))
                            Console.WriteLine("FILE " + fp + " " + new FileInfo(fp).Length);
                if (hubDest != null && Directory.Exists(hubDest))
                    foreach (string sub in Directory.GetDirectories(hubDest))
                        foreach (string fp in Directory.GetFiles(sub, "*", SearchOption.AllDirectories))
                            Console.WriteLine("HUBFILE " + fp + " " + new FileInfo(fp).Length);
                f.Close();
                return;
            }
            if (args.Length > 3 && args[0] == "--conv")
            {
                // --conv <repo> <quant> <destRoot>：源权重下载 + 本地转换的端到端验证（控制台输出）
                MainForm f = new MainForm();
                f.Show(); Application.DoEvents();
                string repo = args[1], quant = args[2], root = args[3];
                if (!Directory.Exists(root)) Directory.CreateDirectory(root);
                string err;
                List<QuantGroup> qs = RepoQuants.Parse(repo, out err);
                Console.WriteLine("quants=" + qs.Count + " err=" + (err == null ? "" : err));
                QuantGroup pick = null;
                foreach (QuantGroup g in qs)
                {
                    Console.WriteLine(string.Format("  kind={0} name={1} convert={2} files={3} bytes={4} est={5} outtype={6}",
                        g.Kind, g.Name, g.Convert, g.Files.Count, g.Bytes, g.EstBytes, g.OutType));
                    if (g.Convert && g.Name == quant) pick = g;
                }
                if (pick == null) { Console.WriteLine("NO_CONVERT_PLAN"); f.Close(); return; }
                string srcDir = Path.Combine(root, "_source");
                if (!Directory.Exists(srcDir)) Directory.CreateDirectory(srcDir);
                List<DownloadItem> list = new List<DownloadItem>();
                List<string> local = new List<string>();
                for (int i = 0; i < pick.Files.Count; i++)
                {
                    long sz = (pick.Sizes != null && i < pick.Sizes.Count) ? pick.Sizes[i] : -1;
                    string bn = pick.Files[i]; int sl2 = bn.LastIndexOf('/'); if (sl2 >= 0) bn = bn.Substring(sl2 + 1);
                    string dp = Path.Combine(srcDir, bn);
                    if (sz > 0 && sz < 512)
                    {
                        string terr;
                        if (CatalogService.FetchSmallFile(repo, pick.Files[i], dp, out terr)) { local.Add(dp); Console.WriteLine("SMALL ok " + bn); }
                        else Console.WriteLine("SMALL fail " + bn + " " + terr);
                        continue;
                    }
                    DownloadItem it = new DownloadItem();
                    it.Repo = repo; it.Path = pick.Files[i];
                    it.DestPath = dp;
                    it.ExpectedSize = sz;
                    it.Label = pick.Files[i];
                    list.Add(it);
                }
                DownloadEngine eng = new DownloadEngine();
                eng.Log += delegate(string s) { Console.WriteLine("DL " + s); };
                Console.WriteLine("download start, files=" + list.Count);
                bool ok = true;
                if (list.Count > 0) ok = eng.RunAll(list, Path.Combine(root, "_tmp"));
                Console.WriteLine("download=" + ok);
                if (!ok) { f.Close(); return; }
                foreach (DownloadItem it in list) local.Add(it.DestPath);
                ConvertRequest req = new ConvertRequest();
                req.Repo = repo; req.QuantName = pick.Name; req.OutType = pick.OutType;
                req.OutDir = root; req.SourceFiles = local; req.EstBytes = pick.EstBytes;
                ConvertOutcome oc = ConvertService.Run(req, delegate(string s) { Console.WriteLine("CV " + s); });
                Console.WriteLine("convert=" + oc.Ok + " path=" + oc.GgufPath + " err=" + oc.Err);
                f.Close();
                return;
            }
            Application.Run(new MainForm());
        }
    }
}
