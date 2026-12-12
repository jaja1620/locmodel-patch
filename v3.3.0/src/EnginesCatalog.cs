// LocModel Downloader v3.3.0 - strata / magnitude 引擎子系统清单与路径分析规则
// =====================================================================================
// 【独立成段说明】
//   本文件是 v3.3.0 新增「引擎子系统」的唯一清单来源，全文只放数据与目录规则：
//     ① 每个引擎的官方 release 资产清单（资产名 / 期望字节 / 落盘子目录 / 备注）
//     ② 分档（核心组 / App 安装器 / 引擎包 / 可选组件）与字节合计
//     ③ 落盘根目录规则（程序数据目录下 strata\ 与 magnitude\downloads\）
//     ④ 路径分析（扫描既有安装、比对清单、给出状态与缺口）
//   下载动作在 EnginesEngine.cs，界面在 EnginesForm.cs。三者不触碰内核 Downloader / DownloadSeg / 校验逻辑，
//   回滚 = 删除这三个文件 + 还原 MainForm.cs 中 engines- 标记块。
//
// 【清单来源与验证（2026-12-12 实测 GitHub API releases/latest）】
//   - strata：仓库 Niko1221/Strata，tag v0.2.29，资产 31 个；Windows 相关 10 个，本清单收录 10 个。
//   - magnitude：仓库 magnitudedev/magnitude，tag @magnitudedev/cli@0.3.28，资产 31 个；Windows 相关 6 个，本清单收录 6 个。
//   - 每项字节为 API 返回的 size 原值，未做估算。
//   - LocModel 3.8 主程序（LocModel.exe，30,401,848 字节）内嵌串取证结论：
//       strata   : strata_install / strata_launch / strata_launch_catalog / strata-progress / strata-log /
//                  strata/latest / STRATA_FEED / STRATA_SOURCE / install.ps1 / locmodel-strata- /
//                  strata.cmd / terminal / current / bin / --data-dir / --family / --model / HF_ENDPOINT
//       magnitude: magnitude_install / magnitude_prepare / magnitude_status / magnitude_cancel /
//                  magnitude-launcher.exe / magnitude-incoming- / magnitude-retired- / .current- /
//                  magnitude-models.json / windows-x64-msvc / icacls 提权 / http://127.0.0.1:10100 /inference/v1
//     即 3.8 由主程序自行调用官方 install.ps1 与 launcher 完成安装与启动，本下载器只负责把资产完整取回本地。
//
// 【路径分析口径（重要）】
//   3.8 在本机的实测痕迹只有 %LOCALAPPDATA%\LocModelData\magnitude\downloads\（空目录）；
//   strata 目录尚未生成（该引擎未在本机使用过）。因此：
//     - magnitude 根目录为「实测确认」（<数据目录>\magnitude\downloads）。
//     - strata 根目录为「按内嵌串推断」（<数据目录>\strata\，另有 locmodel-strata-* 与 strata.cmd 兜底探测）。
//   分析结果对推断项一律标注「推断」，不把推断当实测。
// =====================================================================================
using System;
using System.Collections.Generic;
using System.IO;

namespace LocModelDL
{
    // 单个引擎资产
    public class EngineFile
    {
        public string AssetName;   // release 资产名（也是落盘文件名）
        public long Size;          // 期望字节；-1 表示未知
        public string SubDir;      // 落盘子目录（相对引擎根，空表示根目录）
        public string Note = "";   // 界面备注

        public EngineFile(string assetName, long size, string subDir, string note)
        {
            AssetName = assetName; Size = size; SubDir = subDir == null ? "" : subDir; Note = note;
        }

        public string DestRel
        {
            get
            {
                if (SubDir == null || SubDir.Length == 0) return AssetName;
                return SubDir.TrimEnd('\\', '/') + "\\" + AssetName;
            }
        }
    }

    // 一个分档
    public class EngineGroup
    {
        public string Key;         // core / app / engine / extra
        public string Label;
        public string Desc;
        public bool DefaultOn;     // 默认勾选
        public List<EngineFile> Files = new List<EngineFile>();

        public EngineGroup(string key, string label, string desc, bool defaultOn)
        {
            Key = key; Label = label; Desc = desc; DefaultOn = defaultOn;
        }

        public long TotalBytes()
        {
            long t = 0;
            foreach (EngineFile f in Files) if (f.Size > 0) t += f.Size;
            return t;
        }
    }

    // 一个引擎子系统
    public class EngineSub
    {
        public string Key;          // strata / magnitude
        public string Label;        // 界面显示
        public string Repo;         // GitHub 仓库
        public string Tag;          // 发布 tag
        public string RootDirName;  // 程序数据目录下的目录名
        public string RootSource;   // 实测 / 推断
        public string Desc;
        public List<EngineGroup> Groups = new List<EngineGroup>();

        public EngineSub(string key, string label, string repo, string tag, string rootDirName, string rootSource, string desc)
        {
            Key = key; Label = label; Repo = repo; Tag = tag;
            RootDirName = rootDirName; RootSource = rootSource; Desc = desc;
        }

        public EngineGroup GroupOf(string key)
        {
            foreach (EngineGroup g in Groups) if (g.Key == key) return g;
            return null;
        }

        // 指定分档集合的全部资产（去重，保留顺序）
        public List<EngineFile> FilesOf(List<string> groupKeys)
        {
            List<EngineFile> outp = new List<EngineFile>();
            List<string> seen = new List<string>();
            foreach (EngineGroup g in Groups)
            {
                if (groupKeys != null && groupKeys.Count > 0 && !groupKeys.Contains(g.Key)) continue;
                foreach (EngineFile f in g.Files)
                {
                    if (seen.Contains(f.DestRel)) continue;
                    seen.Add(f.DestRel);
                    outp.Add(f);
                }
            }
            return outp;
        }
    }

    // 路径分析结果
    public class EnginePathHit
    {
        public string Path;        // 绝对路径
        public string Kind;        // root / file / dir
        public long Bytes;         // -1 表示目录或未知
        public string State;       // 存在 / 缺失 / 大小不符 / 命中
        public string Note = "";
    }

    public class EngineAnalysis
    {
        public EngineSub Engine;
        public string Root = "";
        public string State = "";      // 未安装 / 部分就绪 / 完整 / 版本待核
        public long PresentBytes;
        public int PresentFiles;
        public int ExpectedFiles;
        public List<EnginePathHit> Hits = new List<EnginePathHit>();
        public List<string> Notes = new List<string>();
    }

    public static class EnginesCatalog
    {
        // 引擎子系统随 LocModel 3.8 引入（3.7.1 及以前没有）
        public const string MinVersion = "3.8";

        // ---------------- strata ----------------
        public static EngineSub Strata()
        {
            EngineSub s = new EngineSub("strata", "Strata 引擎", "Niko1221/Strata", "v0.2.29",
                "strata", "推断（内嵌串 locmodel-strata- / strata.cmd）",
                "Strata 为独立引擎子系统，由主程序调用官方 install.ps1（STRATA_FEED）安装；本下载器取回安装元数据与控制面。");

            EngineGroup core = new EngineGroup("core", "核心组（安装元数据 + 控制面）",
                "install.ps1 / install-manifest / latest.json / SHA256SUMS / strata-feed / control zip，约 60.8 MB", true);
            core.Files.Add(new EngineFile("install.ps1", 16236L, "", "官方安装脚本，主程序以 powershell -File 调用"));
            core.Files.Add(new EngineFile("install-manifest.txt", 545L, "", "安装清单"));
            core.Files.Add(new EngineFile("latest.json", 2110L, "", "渠道版本指针"));
            core.Files.Add(new EngineFile("SHA256SUMS.txt", 3083L, "", "官方校验和，可用于人工核对"));
            core.Files.Add(new EngineFile("strata-feed.json", 59231L, "", "STRATA_FEED：引擎与模型源清单（59 KB）"));
            core.Files.Add(new EngineFile("strata-control-0.1.78-windows-x86_64.zip", 63667055L, "control", "控制面组件（Windows x64）"));
            s.Groups.Add(core);

            EngineGroup app = new EngineGroup("app", "App 安装器",
                "Strata-0.2.29-windows-x64-setup.exe，约 99.6 MB（主程序装 App 时使用）", false);
            app.Files.Add(new EngineFile("Strata-0.2.29-windows-x64-setup.exe", 104398241L, "", "Desktop App 安装器"));
            s.Groups.Add(app);

            EngineGroup eng = new EngineGroup("engine", "引擎包（按显卡二选一）",
                "cuda13 约 663 MB / cuda12 约 1.08 GB / sycl 约 63.7 MB", false);
            eng.Files.Add(new EngineFile("strata-q4-lite-0.1.77-windows-x86_64-cuda-cuda13.tar.gz", 694765674L, "engine", "CUDA 13 运行时（体积小，推荐 NVIDIA 新驱动）"));
            eng.Files.Add(new EngineFile("strata-q4-lite-0.1.77-windows-x86_64-cuda-cuda12.tar.gz", 1165028368L, "engine", "CUDA 12 运行时（旧驱动选此项）"));
            eng.Files.Add(new EngineFile("strata-q4-lite-0.1.78-windows-x86_64-sycl-port.tar.gz", 66768826L, "engine", "SYCL 移植版（Intel 显卡）"));
            s.Groups.Add(eng);
            return s;
        }

        // ---------------- magnitude ----------------
        public static EngineSub Magnitude()
        {
            EngineSub s = new EngineSub("magnitude", "Magnitude 引擎", "magnitudedev/magnitude", "@magnitudedev/cli@0.3.28",
                "magnitude", "实测（%LOCALAPPDATA%\\LocModelData\\magnitude\\downloads）",
                "Magnitude 为独立引擎子系统，主程序用 launcher + magnitude-models.json 管理，服务端口 10100（/inference/v1）。");

            EngineGroup core = new EngineGroup("core", "核心组（发布描述 + CLI）",
                "magnitude-release.json / magnitude-cli-windows-x64-msvc.tar.gz，约 39.7 MB", true);
            core.Files.Add(new EngineFile("magnitude-release.json", 9143L, "", "发布描述（主程序按 tag_name/artifacts 解析）"));
            core.Files.Add(new EngineFile("magnitude-cli-windows-x64-msvc.tar.gz", 41656576L, "downloads", "CLI 主体（Windows x64 MSVC）"));
            s.Groups.Add(core);

            EngineGroup extra = new EngineGroup("extra", "可选组件",
                "cli-only / acn / icn-base / desktop 安装器，约 555 MB", false);
            extra.Files.Add(new EngineFile("magnitude-cli-only-windows-x64-msvc.tar.gz", 95609871L, "downloads", "仅 CLI（更大，含调试符号）"));
            extra.Files.Add(new EngineFile("magnitude-acn-windows-x64-msvc.tar.gz", 53701834L, "downloads", "acn 组件"));
            extra.Files.Add(new EngineFile("magnitude-icn-base-windows-x64-msvc.tar.gz", 177761719L, "downloads", "icn-base 基础镜像组件"));
            extra.Files.Add(new EngineFile("magnitude-desktop-windows-x64-0.3.28.exe", 254737472L, "", "Desktop App 安装器"));
            s.Groups.Add(extra);
            return s;
        }

        public static List<EngineSub> All()
        {
            List<EngineSub> l = new List<EngineSub>();
            l.Add(Strata());
            l.Add(Magnitude());
            return l;
        }

        public static EngineSub ByKey(string key)
        {
            foreach (EngineSub s in All()) if (string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase)) return s;
            return null;
        }

        // ---------------- 地址 ----------------

        public static string ReleaseBase(EngineSub s)
        {
            return "https://github.com/" + s.Repo + "/releases/download/" + s.Tag + "/";
        }

        public static string UrlOf(EngineSub s, EngineFile f)
        {
            return ReleaseBase(s) + f.AssetName;
        }

        public static string SiteNote()
        {
            return "strata / magnitude 资产均在 github.com 官方 release（绝对地址，不经过「下载站点」栏位）；"
                 + "如需国内加速，可在 github_mirror 生效的 LocModel 版本上由主程序自行下载，或用浏览器手动取回后放入对应目录";
        }

        // ---------------- 目录规则 ----------------

        // 程序数据目录（3.7.1 起为 %LOCALAPPDATA%\LocModelData）
        public static string DataDirBase()
        {
            try { return LipsyncCatalog.ProgramDataBase(); } catch { return ""; }
        }

        // 引擎根目录：<数据目录>\<RootDirName>
        public static string DefaultRoot(EngineSub s)
        {
            return DefaultRoot(s, DataDirBase());
        }

        public static string DefaultRoot(EngineSub s, string dataDir)
        {
            if (string.IsNullOrEmpty(dataDir) || s == null) return "";
            try { return Path.Combine(dataDir.TrimEnd('\\', '/'), s.RootDirName); }
            catch { return ""; }
        }

        // ---------------- 路径分析 ----------------

        public static EngineAnalysis Analyze(EngineSub s, string root)
        {
            EngineAnalysis a = new EngineAnalysis();
            a.Engine = s;
            a.Root = root == null ? "" : root;
            if (s == null) { a.State = "未识别引擎"; return a; }

            if (string.IsNullOrEmpty(root))
            {
                a.State = "未安装";
                a.Notes.Add("未取到引擎根目录（数据目录不可用）");
                return a;
            }

            a.Notes.Add("根目录来源：" + s.RootSource);

            // 1) 根目录本身
            bool rootExists = false;
            try { rootExists = Directory.Exists(root); } catch { }
            EnginePathHit hr = new EnginePathHit();
            hr.Path = root; hr.Kind = "root"; hr.Bytes = -1;
            hr.State = rootExists ? "存在" : "缺失";
            hr.Note = "引擎根目录";
            a.Hits.Add(hr);

            // 2) 清单逐项比对
            List<EngineFile> all = s.FilesOf(null);
            a.ExpectedFiles = all.Count;
            foreach (EngineFile f in all)
            {
                string p = "";
                try { p = Path.Combine(root, f.DestRel); } catch { p = f.DestRel; }
                EnginePathHit h = new EnginePathHit();
                h.Path = p; h.Kind = "file"; h.Bytes = -1;
                long len = -1;
                try { if (File.Exists(p)) len = new FileInfo(p).Length; } catch { }
                if (len < 0)
                {
                    h.State = "缺失";
                    h.Note = f.Note;
                }
                else if (f.Size > 0 && len != f.Size)
                {
                    h.State = "大小不符";
                    h.Bytes = len;
                    h.Note = "实际 " + len + " / 清单 " + f.Size;
                }
                else
                {
                    h.State = "存在";
                    h.Bytes = len;
                    h.Note = f.Note;
                    a.PresentFiles++;
                    a.PresentBytes += len;
                }
                a.Hits.Add(h);
            }

            // 3) 主程序运行时痕迹（判断「主程序自己装过」）
            if (s.Key == "strata")
            {
                ScanTree(root, "strata.cmd", a, "主程序调用的启动脚本（内嵌串 strata.cmd）");
                ScanTree(root, "strata-log", a, "运行日志目录（内嵌串 strata-log）");
                ProbeSibling(s, a, "locmodel-strata-", true);
            }
            else if (s.Key == "magnitude")
            {
                ScanTree(root, "magnitude-launcher.exe", a, "launcher（内嵌串 magnitude-launcher.exe）");
                ScanTree(root, "magnitude-models.json", a, "模型清单（内嵌串 magnitude-models.json）");
                ProbeSibling(s, a, ".current-", true);
            }

            // 4) 结论
            if (!rootExists && a.PresentFiles == 0) a.State = "未安装";
            else if (a.ExpectedFiles > 0 && a.PresentFiles == a.ExpectedFiles) a.State = "清单完整";
            else if (a.PresentFiles > 0) a.State = "部分就绪（缺 " + (a.ExpectedFiles - a.PresentFiles) + " 项）";
            else a.State = "目录存在但清单文件缺失";

            return a;
        }

        // 在根目录下递归（最多 4 层）查找指定文件名
        static void ScanTree(string root, string fileName, EngineAnalysis a, string note)
        {
            try
            {
                if (!Directory.Exists(root)) return;
                int hits = 0;
                Queue<string> q = new Queue<string>();
                Dictionary<string, int> depth = new Dictionary<string, int>();
                q.Enqueue(root); depth[root] = 0;
                while (q.Count > 0 && hits < 3)
                {
                    string d = q.Dequeue();
                    int dep = depth[d];
                    if (dep >= 4) continue;
                    string[] files;
                    try { files = Directory.GetFiles(d); } catch { files = new string[0]; }
                    foreach (string f in files)
                    {
                        string n = Path.GetFileName(f);
                        if (n.Equals(fileName, StringComparison.OrdinalIgnoreCase) || n.StartsWith(fileName, StringComparison.OrdinalIgnoreCase))
                        {
                            EnginePathHit h = new EnginePathHit();
                            h.Path = f; h.Kind = "file"; h.Bytes = -1;
                            try { h.Bytes = new FileInfo(f).Length; } catch { }
                            h.State = "命中";
                            h.Note = note;
                            a.Hits.Add(h);
                            hits++;
                            if (hits >= 3) return;
                        }
                    }
                    string[] dirs;
                    try { dirs = Directory.GetDirectories(d); } catch { dirs = new string[0]; }
                    foreach (string sub in dirs)
                    {
                        depth[sub] = dep + 1;
                        q.Enqueue(sub);
                    }
                }
            }
            catch { }
        }

        // 在数据目录下探测同级兄弟目录（如 locmodel-strata-xxx / .current-xxx）
        static void ProbeSibling(EngineSub s, EngineAnalysis a, string prefix, bool isPrefix)
        {
            try
            {
                string dataDir = DataDirBase();
                if (string.IsNullOrEmpty(dataDir) || !Directory.Exists(dataDir)) return;
                string[] dirs = Directory.GetDirectories(dataDir);
                int n = 0;
                foreach (string d in dirs)
                {
                    string name = Path.GetFileName(d);
                    bool hit = isPrefix
                        ? name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                        : name.Equals(prefix, StringComparison.OrdinalIgnoreCase);
                    if (!hit) continue;
                    EnginePathHit h = new EnginePathHit();
                    h.Path = d; h.Kind = "dir"; h.Bytes = -1;
                    h.State = "命中";
                    h.Note = "同级目录（前缀 " + prefix + "）";
                    a.Hits.Add(h);
                    n++;
                    if (n >= 5) break;
                }
            }
            catch { }
        }

        // 分析文字（供界面与 --selftest 复用）
        public static string Describe(EngineAnalysis a)
        {
            if (a == null) return "";
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.AppendLine("引擎：" + a.Engine.Label + "（" + a.Engine.Repo + " " + a.Engine.Tag + "）");
            sb.AppendLine("根目录：" + a.Root);
            sb.AppendLine("状态：" + a.State);
            sb.AppendLine("清单：" + a.PresentFiles + "/" + a.ExpectedFiles + " 项，已就位 "
                + (a.PresentBytes / 1048576.0).ToString("F1") + " MB");
            foreach (string n in a.Notes) sb.AppendLine("说明：" + n);
            foreach (EnginePathHit h in a.Hits)
            {
                sb.Append("  [" + h.State + "] " + h.Path);
                if (h.Bytes >= 0) sb.Append("（" + h.Bytes + " B）");
                if (h.Note.Length > 0) sb.Append("  " + h.Note);
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
