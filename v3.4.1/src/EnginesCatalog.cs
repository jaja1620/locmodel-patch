// LocModel Downloader v3.4.0 - strata / magnitude 引擎子系统清单与路径分析规则
// =====================================================================================
// 【独立成段说明】
//   本文件是「引擎子系统」的唯一清单来源，全文只放数据与目录规则：
//     ① 每个引擎的官方 release 资产清单（资产名 / 期望字节 / SHA-256 / 落盘子目录 / 备注）
//     ② 分档（核心组 / 控制面 / App 安装器 / 家族 shape 包 / 旧家族）与字节合计
//     ③ 落盘根目录规则（程序数据目录下 strata\ 与 magnitude\downloads\）与「另有安装」探测点
//     ④ 路径分析（扫描既有安装、比对清单、给出状态与缺口）
//   下载动作在 EnginesEngine.cs，界面在 EnginesForm.cs，专用模型清单在 StrataModelsCatalog.cs。
//   三者不触碰内核 Downloader / DownloadSeg / 校验逻辑；回滚 = 删除本文件与 EnginesEngine.cs /
//   EnginesForm.cs / StrataModelsCatalog.cs，并还原 MainForm.cs 中 engines- 标记块。
//
// 【v3.4.0 相对 v3.3.0 的清单变化（2026-12-24 实测）】
//   - strata：tag v0.2.29 → v0.2.41（published 2026-12-23T20:07:16Z，资产 80 个）。
//       数据源改为官方 strata-feed.json（schema_version=1 / sequence=167 / channel=stable），
//       逐项取 filename / size / sha256 / backend / build_id，不再依赖 release 资产命名猜测。
//       家族矩阵：engine / q4_lite / dsv41 / glimmer / nemochonk 五族 × cuda12 / cuda13 / hip / sycl 四后端
//       = Windows 20 包（单包 10 MB – 870 MB）；旧家族 hy4 / inkling2 / ling32（0.1.83，tag v0.2.33）
//       保留可下载并标注「非最新」，共 17 包。
//   - magnitude：tag @magnitudedev/cli@0.3.28 → @magnitudedev/cli@0.3.51（published 2026-12-23T15:42:07Z）。
//       release.json 升为 schemaVersion=2（version / tag / acnRevision / sourceCommit / rpc / artifacts[35]），
//       本清单按 artifacts 的 host=windows-x64-msvc 取 5 项（cli / desktop(cli-only) / acn / icn-base / desktop exe）。
//   - 路径分析：magnitude 增加「双路径」——除 <数据目录>\magnitude\downloads 外，同时探测
//       %LOCALAPPDATA%\Programs\Magnitude CLI（官方 CLI 实测安装位置，本机 magnitude.exe 197,424 B），
//       避免主程序已装在系统目录时被误报为「未安装」。strata 增加 App 安装位置探测。
//
// 【路径分析口径（务必区分实测与推断）】
//   - magnitude 数据目录 <数据目录>\magnitude\downloads：实测（本机存在，空）。
//   - magnitude CLI 系统目录 %LOCALAPPDATA%\Programs\Magnitude CLI：实测（本机 magnitude.exe 存在）。
//   - strata 数据目录 <数据目录>\strata：推断（内嵌串 strata_installed / strata.cmd / --data-dir）。
//   - strata App 目录 %LOCALAPPDATA%\Programs\Strata：推断（官方 setup.exe 默认安装位，本机未安装）。
//   推断项在界面与分析文本中一律标「推断」，不当作实测事实。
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
        public string Url = "";    // 绝对地址；空表示用 ReleaseBase + AssetName
        public string Sha256 = ""; // 官方 SHA-256（小写）；空表示只按大小校验

        public EngineFile(string assetName, long size, string subDir, string note)
        {
            AssetName = assetName; Size = size; SubDir = subDir == null ? "" : subDir; Note = note;
        }

        public EngineFile(string assetName, long size, string subDir, string note, string url, string sha256)
        {
            AssetName = assetName; Size = size; SubDir = subDir == null ? "" : subDir; Note = note;
            Url = url == null ? "" : url; Sha256 = sha256 == null ? "" : sha256.ToLowerInvariant();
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
        public string Key;         // core / control / app / fam-* / legacy-*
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
        public List<string> AltRoots = new List<string>();  // 另一处可能已安装的位置（只分析，不下载）
        public string AltLabel = "";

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

        public List<string> DefaultOnKeys()
        {
            List<string> l = new List<string>();
            foreach (EngineGroup g in Groups) if (g.DefaultOn) l.Add(g.Key);
            return l;
        }

        public int FileCount
        {
            get { return FilesOf(null).Count; }
        }

        public long DefaultOnBytes()
        {
            long t = 0;
            foreach (EngineGroup g in Groups) if (g.DefaultOn) t += g.TotalBytes();
            return t;
        }
    }

    // 路径分析结果
    public class EnginePathHit
    {
        public string Path;        // 绝对路径
        public string Kind;        // root / alt-root / file / dir
        public long Bytes;         // -1 表示目录或未知
        public string State;       // 存在 / 缺失 / 大小不符 / 命中
        public string Note = "";
    }

    public class EngineAnalysis
    {
        public EngineSub Engine;
        public string Root = "";
        public string State = "";      // 未安装 / 部分就绪 / 清单完整 / 目录存在但清单缺失 / 未纳入本目录
        public long PresentBytes;
        public int PresentFiles;
        public int ExpectedFiles;
        public int AltPresent;         // 另一处安装命中数
        public List<EnginePathHit> Hits = new List<EnginePathHit>();
        public List<string> Notes = new List<string>();
    }

    public static class EnginesCatalog
    {
        // 引擎子系统随 LocModel 3.8 引入（3.7.1 及以前没有）；3.9 起为必备
        public const string MinVersion = "3.8";

        // ---------------- strata ----------------
        public static EngineSub Strata()
        {
            EngineSub s = new EngineSub("strata", "Strata 引擎", "Niko1221/Strata", "v0.2.41",
                "strata", "推断（内嵌串 strata_installed / strata.cmd / --data-dir）",
                "Strata 为独立引擎子系统：主程序调用官方 install.ps1 与 strata-feed 安装控制面与 shape 引擎，"
              + "并按家族下载专用模型（Qwen4-35B-A3B 等）。本下载器负责取回控制面、shape 引擎包与运行清单。");
            s.AltRoots.Add(AltProgramsPath("Strata"));
            s.AltLabel = "%LOCALAPPDATA%\\Programs\\Strata（官方 setup.exe 默认安装位，推断）";

        // ---- 核心组 / 控制面 / App 安装器（元数据为 release 根资产，按大小校验） ----
        EngineGroup core = new EngineGroup("core", "核心组（安装元数据 + 运行清单）",
            "install.ps1 / install-manifest / latest.json / SHA256SUMS / strata-feed（含签名），共 6 个文件，约 108.6 KB", true);
        core.Files.Add(new EngineFile("install.ps1", 16236L, "", "官方安装脚本，主程序以 powershell -File 调用", "", ""));
        core.Files.Add(new EngineFile("install-manifest.txt", 545L, "", "安装清单（平台/版本/控制面包名与校验）", "", ""));
        core.Files.Add(new EngineFile("latest.json", 2134L, "", "渠道版本指针（version 0.2.41）", "", ""));
        core.Files.Add(new EngineFile("SHA256SUMS.txt", 8896L, "", "官方校验和（可用于人工核对引擎包）", "", ""));
        core.Files.Add(new EngineFile("strata-feed.json", 83328L, "", "STRATA_FEED：引擎与模型源清单（83 KB）", "", ""));
        core.Files.Add(new EngineFile("strata-feed.json.sig", 151L, "", "feed 签名（3.9 内嵌串 signed feed / update feed 校验用）", "", ""));
        s.Groups.Add(core);

        EngineGroup control = new EngineGroup("control", "控制面（control 0.1.93）",
            "strata-control-0.1.93-windows-x86_64.zip，约 62.5 MB", true);
        control.Files.Add(new EngineFile("strata-control-0.1.93-windows-x86_64.zip", 65514340L, "control", "控制面组件（Windows x64，feed control.packages 同款）", "", "837af644822d3b7ce0fd92d50ce27867bf37b4dcb275dc14329c38dbe2f618e2"));
        s.Groups.Add(control);

        EngineGroup app = new EngineGroup("app", "App 安装器（可选）",
            "Strata-0.2.41-windows-x64-setup.exe，约 98.3 MB（主程序装 Desktop App 时使用）", false);
        app.Files.Add(new EngineFile("Strata-0.2.41-windows-x64-setup.exe", 103099217L, "", "Desktop App 安装器（latest.json 指针文件）", "", ""));
        s.Groups.Add(app);

        EngineGroup g_fam_engine = new EngineGroup("fam-engine", "Qwen 通用引擎内核（engine）",
            "通用引擎内核，不绑定模型家族，按显卡选后端；4 个后端合计约 2.2 GB", true);
        g_fam_engine.Files.Add(new EngineFile("strata-engine-0.1.93-windows-x86_64-cuda-cuda12.tar.gz", 870941367L, "engine", "CUDA 12（旧驱动）", "", "fff3eff649cf42811f7c9626e870c5057330fe5208f4a78d86238f1a802eef63"));
        g_fam_engine.Files.Add(new EngineFile("strata-engine-0.1.93-windows-x86_64-cuda-cuda13.tar.gz", 548309151L, "engine", "CUDA 13（新驱动）", "", "70609adf8dbb81448cfdeb48ff57824f46d87023a262f27f010dd0a6c7e16318"));
        g_fam_engine.Files.Add(new EngineFile("strata-engine-0.1.93-windows-x86_64-hip.tar.gz", 852874534L, "engine", "HIP（AMD ROCm）", "", "478df008dc5be715a4956c842371c801261a8d6a3e7369cc18e3f0ca5d999112"));
        g_fam_engine.Files.Add(new EngineFile("strata-engine-0.1.93-windows-x86_64-sycl.tar.gz", 65362097L, "engine", "SYCL（Intel 显卡）", "", "2a711b3d943fabcb3c88d88144819631907834ca3e50da73e0f242c74585d087"));
        s.Groups.Add(g_fam_engine);

        EngineGroup g_fam_q4 = new EngineGroup("fam-q4", "Qwen4 家族（q4_lite）",
            "Qwen4-35B-A3B 专用 shape，与「Strata 专用模型」配套；4 个后端合计约 6.1 GB", false);
        g_fam_q4.Files.Add(new EngineFile("strata-q4-lite-0.1.93-windows-x86_64-cuda-cuda12.tar.gz", 896321751L, "engine", "CUDA 12（旧驱动）", "", "2f15ede52e81bc04702f1b9ad1b9cdcb1be235914339259af4269eef11ed50d2"));
        g_fam_q4.Files.Add(new EngineFile("strata-q4-lite-0.1.93-windows-x86_64-cuda-cuda13.tar.gz", 561878176L, "engine", "CUDA 13（新驱动）", "", "ddba8fc45a69f729cded64a2bd294f02a5b732833a04ef94d9f55637f43c055b"));
        g_fam_q4.Files.Add(new EngineFile("strata-q4-lite-0.1.93-windows-x86_64-hip.tar.gz", 855046895L, "engine", "HIP（AMD ROCm）", "", "64aac8fb0ad28d36f51c97027b2ae329898891922a102d7a1342b328bab13360"));
        g_fam_q4.Files.Add(new EngineFile("strata-q4-lite-0.1.93-windows-x86_64-sycl.tar.gz", 79118431L, "engine", "SYCL（Intel 显卡）", "", "d8f499f9269523faaced67813cdff6f9671cb117c8de614f6a33a47d706c63ce"));
        s.Groups.Add(g_fam_q4);

        EngineGroup g_fam_dsv41 = new EngineGroup("fam-dsv41", "DSV41 家族",
            "DeepSeek-V4.1 专用 shape；4 个后端合计约 5.5 GB", false);
        g_fam_dsv41.Files.Add(new EngineFile("strata-dsv41-0.1.93-windows-x86_64-cuda-cuda12.tar.gz", 658092047L, "engine", "CUDA 12（旧驱动）", "", "6ef252cf2954d284422249d638a76e2104b139679c740adeb42415b8fe3106e3"));
        g_fam_dsv41.Files.Add(new EngineFile("strata-dsv41-0.1.93-windows-x86_64-cuda-cuda13.tar.gz", 455071972L, "engine", "CUDA 13（新驱动）", "", "6e9a20f71746d7a0af9bfaa3833acaf0a011c524207a2efddad061f58a2b5720"));
        g_fam_dsv41.Files.Add(new EngineFile("strata-dsv41-0.1.93-windows-x86_64-hip.tar.gz", 630062833L, "engine", "HIP（AMD ROCm）", "", "02263b4f365a655e86d70e790d95e9957626c3ea3f1d73c485b41a6703395024"));
        g_fam_dsv41.Files.Add(new EngineFile("strata-dsv41-0.1.93-windows-x86_64-sycl.tar.gz", 32088781L, "engine", "SYCL（Intel 显卡）", "", "7541c143923c25d9b0c73018e7c1a0c9daed5f7c0d0e8a21df811368eb4d561e"));
        s.Groups.Add(g_fam_dsv41);

        EngineGroup g_fam_glimmer = new EngineGroup("fam-glimmer", "Glimmer 家族",
            "Muse-Glimmer 专用 shape；4 个后端合计约 5.1 GB", false);
        g_fam_glimmer.Files.Add(new EngineFile("strata-glimmer-0.1.93-windows-x86_64-cuda-cuda12.tar.gz", 863506930L, "engine", "CUDA 12（旧驱动）", "", "fea632f39288bb588e4b87aad86a42e88f30670a2d338b5d67d711f33c61f8fe"));
        g_fam_glimmer.Files.Add(new EngineFile("strata-glimmer-0.1.93-windows-x86_64-cuda-cuda13.tar.gz", 579762913L, "engine", "CUDA 13（新驱动）", "", "a01624a319900f0c64a43fd232bf07168ea10ad6ce33cc13c3de205647a58556"));
        g_fam_glimmer.Files.Add(new EngineFile("strata-glimmer-0.1.93-windows-x86_64-hip.tar.gz", 64616204L, "engine", "HIP（AMD ROCm）", "", "d0affa6b7e6dfee7084d5b754c38385fb434f78a1d689eee0f753350f9a7b87e"));
        g_fam_glimmer.Files.Add(new EngineFile("strata-glimmer-0.1.93-windows-x86_64-sycl.tar.gz", 20116433L, "engine", "SYCL（Intel 显卡）", "", "c46201b094568b2f47d8d09dda0c1f84d943ca71c85a89eb0f55085890c7a6ea"));
        s.Groups.Add(g_fam_glimmer);

        EngineGroup g_fam_nemochonk = new EngineGroup("fam-nemochonk", "Nemochonk 家族",
            "Nemochonk 专用 shape；4 个后端合计约 5.3 GB", false);
        g_fam_nemochonk.Files.Add(new EngineFile("strata-nemochonk-0.1.93-windows-x86_64-cuda-cuda12.tar.gz", 836475416L, "engine", "CUDA 12（旧驱动）", "", "933b1241c700986504d4004519b1126dcc6a7bfe82f6d6b742dd3f0e6b1c50c1"));
        g_fam_nemochonk.Files.Add(new EngineFile("strata-nemochonk-0.1.93-windows-x86_64-cuda-cuda13.tar.gz", 568780112L, "engine", "CUDA 13（新驱动）", "", "d774a673ab96ce27f95a7f8592267de3a0f4c98bb98094ee5c14ffdc67c15af2"));
        g_fam_nemochonk.Files.Add(new EngineFile("strata-nemochonk-0.1.93-windows-x86_64-hip.tar.gz", 614713943L, "engine", "HIP（AMD ROCm）", "", "4a879ba39814207e2cd92a49d41bd6f0352b0dee4d496a3038ecc629b103e53c"));
        g_fam_nemochonk.Files.Add(new EngineFile("strata-nemochonk-0.1.93-windows-x86_64-sycl.tar.gz", 10632955L, "engine", "SYCL（Intel 显卡）", "", "c378e76652d7c2b38ed8a9ca540f22cbd4aca67fa66c483c0aa841e097c87779"));
        s.Groups.Add(g_fam_nemochonk);

        EngineGroup g_legacy_hy4 = new EngineGroup("legacy-hy4", "Legacy · HY4（0.1.83，非最新）",
            "旧版 HY-4 shape，直连 tag v0.2.33；6 个包合计约 2.5 GB", false);
        g_legacy_hy4.Files.Add(new EngineFile("strata-hy4-0.1.83-windows-x86_64-cuda-cuda12.tar.gz", 590509851L, "engine", "CUDA 12（旧驱动）（0.1.83）", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-hy4-0.1.83-windows-x86_64-cuda-cuda12.tar.gz", "e5c000aa15a68469ffdc6b48ac2841c1e3b8410dfdb082ac086f6eb9277e5960"));
        g_legacy_hy4.Files.Add(new EngineFile("strata-hy4-0.1.83-windows-x86_64-cuda-cuda13.tar.gz", 426350759L, "engine", "CUDA 13（新驱动）（0.1.83）", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-hy4-0.1.83-windows-x86_64-cuda-cuda13.tar.gz", "9992954c996c8a6388c06c31ec42a5b604250b10a9c23c6d2ebecc506c53dbd9"));
        g_legacy_hy4.Files.Add(new EngineFile("strata-hy4-0.1.83-windows-x86_64-hip-rdna2.tar.gz", 56331929L, "engine", "HIP（AMD ROCm）（0.1.83） RDNA2", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-hy4-0.1.83-windows-x86_64-hip-rdna2.tar.gz", "974bfb9769fa67f8c56c4a3ef41f892e050511246c6615d62895530487370714"));
        g_legacy_hy4.Files.Add(new EngineFile("strata-hy4-0.1.83-windows-x86_64-hip-rdna3.tar.gz", 60581883L, "engine", "HIP（AMD ROCm）（0.1.83） RDNA3", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-hy4-0.1.83-windows-x86_64-hip-rdna3.tar.gz", "8d121c2c8d3a4930a4261d3d6158561da30b8fccfca2e55b58e1cd314614b6c2"));
        g_legacy_hy4.Files.Add(new EngineFile("strata-hy4-0.1.83-windows-x86_64-hip-rx9070.tar.gz", 57653780L, "engine", "HIP（AMD ROCm）（0.1.83） RX9070", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-hy4-0.1.83-windows-x86_64-hip-rx9070.tar.gz", "7ba1bfc16e80f4a03e15e98d7ec1f64393f88fb7e43a7b7638842be988b584ad"));
        g_legacy_hy4.Files.Add(new EngineFile("strata-hy4-0.1.83-windows-x86_64-hip-strix.tar.gz", 53426302L, "engine", "HIP（AMD ROCm）（0.1.83） Strix", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-hy4-0.1.83-windows-x86_64-hip-strix.tar.gz", "125e48f26b7c7071537bf40c5a8a1085c13989dfbda8798f15792969e461b68f"));
        s.Groups.Add(g_legacy_hy4);

        EngineGroup g_legacy_inkling2 = new EngineGroup("legacy-inkling2", "Legacy · Inkling2（0.1.83，非最新）",
            "旧版 Inkling-2 shape，直连 tag v0.2.33；7 个包合计约 2.7 GB", false);
        g_legacy_inkling2.Files.Add(new EngineFile("strata-inkling-0.1.83-windows-x86_64-cuda-cuda12.tar.gz", 640792461L, "engine", "CUDA 12（旧驱动）（0.1.83）", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-inkling-0.1.83-windows-x86_64-cuda-cuda12.tar.gz", "ee33c41d3f85abe4e5104b50d962c9fc30de5a909fec520c96a0b7540e61c795"));
        g_legacy_inkling2.Files.Add(new EngineFile("strata-inkling-0.1.83-windows-x86_64-cuda-cuda13.tar.gz", 446020599L, "engine", "CUDA 13（新驱动）（0.1.83）", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-inkling-0.1.83-windows-x86_64-cuda-cuda13.tar.gz", "5329765f6c694defde52efd0084480e485a16265a2ab29dda41a75685becfa96"));
        g_legacy_inkling2.Files.Add(new EngineFile("strata-inkling-0.1.83-windows-x86_64-hip-rdna2.tar.gz", 52933928L, "engine", "HIP（AMD ROCm）（0.1.83） RDNA2", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-inkling-0.1.83-windows-x86_64-hip-rdna2.tar.gz", "3030d085737a1c9cea89d07bc401decb5f9f0fafa679046483a10b00ad81bbdd"));
        g_legacy_inkling2.Files.Add(new EngineFile("strata-inkling-0.1.83-windows-x86_64-hip-rdna3.tar.gz", 55436194L, "engine", "HIP（AMD ROCm）（0.1.83） RDNA3", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-inkling-0.1.83-windows-x86_64-hip-rdna3.tar.gz", "a9074c8bdb2dcaa172c8b48fe409a2e0ee587813161e0d5f571aa75abc7f8322"));
        g_legacy_inkling2.Files.Add(new EngineFile("strata-inkling-0.1.83-windows-x86_64-hip-rx9070.tar.gz", 54220148L, "engine", "HIP（AMD ROCm）（0.1.83） RX9070", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-inkling-0.1.83-windows-x86_64-hip-rx9070.tar.gz", "543c299102c6a641467c6008b344d0d83df350eb21ee21397a083b66f2f3a025"));
        g_legacy_inkling2.Files.Add(new EngineFile("strata-inkling-0.1.83-windows-x86_64-hip-strix.tar.gz", 52454900L, "engine", "HIP（AMD ROCm）（0.1.83） Strix", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-inkling-0.1.83-windows-x86_64-hip-strix.tar.gz", "67a3500e38d589388e72d2bae323fb02a7a37f3be13974676233b2d124100352"));
        g_legacy_inkling2.Files.Add(new EngineFile("strata-inkling-0.1.83-windows-x86_64-sycl.tar.gz", 20163594L, "engine", "SYCL（Intel 显卡）（0.1.83）", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-inkling-0.1.83-windows-x86_64-sycl.tar.gz", "581407b87bc1be554b844b1d55f9cc76174e079bee9aa87b46a5d2798e791a8e"));
        s.Groups.Add(g_legacy_inkling2);

        EngineGroup g_legacy_ling32 = new EngineGroup("legacy-ling32", "Legacy · Ling32（0.1.83，非最新）",
            "旧版 Ling-3.2 shape，直连 tag v0.2.33；4 个包合计约 0.4 GB", false);
        g_legacy_ling32.Files.Add(new EngineFile("strata-ling32-0.1.83-windows-x86_64-cuda-cuda12.tar.gz", 89318451L, "engine", "CUDA 12（旧驱动）（0.1.83）", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-ling32-0.1.83-windows-x86_64-cuda-cuda12.tar.gz", "12d7b59312f027ea70b63d21cc68dc6c303bbdf4421e062f4d93a4d46b0cf6a5"));
        g_legacy_ling32.Files.Add(new EngineFile("strata-ling32-0.1.83-windows-x86_64-cuda-cuda13.tar.gz", 53725491L, "engine", "CUDA 13（新驱动）（0.1.83）", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-ling32-0.1.83-windows-x86_64-cuda-cuda13.tar.gz", "8f55b721bee3acfa3ad3b3b73d58de658819e25d56d365b5ed0dfee03fb958ba"));
        g_legacy_ling32.Files.Add(new EngineFile("strata-ling32-0.1.83-windows-x86_64-hip.tar.gz", 16518050L, "engine", "HIP（AMD ROCm）（0.1.83）", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-ling32-0.1.83-windows-x86_64-hip.tar.gz", "18cbb1f3d25d8b1e7a612754863e4f91a6b99bccf439c9eb73169966bfaf13a8"));
        g_legacy_ling32.Files.Add(new EngineFile("strata-ling32-0.1.83-windows-x86_64-sycl.tar.gz", 16393578L, "engine", "SYCL（Intel 显卡）（0.1.83）", "https://github.com/Niko1221/Strata/releases/download/v0.2.33/strata-ling32-0.1.83-windows-x86_64-sycl.tar.gz", "6b99855c0b0e9634b66ca463d7609350c3f809bb1fcc7dab2e3b4d9c57121968"));
        s.Groups.Add(g_legacy_ling32);

            return s;
        }

        // ---------------- magnitude ----------------
        public static EngineSub Magnitude()
        {
            EngineSub s = new EngineSub("magnitude", "Magnitude 引擎", "magnitudedev/magnitude", "@magnitudedev/cli@0.3.51",
                "magnitude", "实测（%LOCALAPPDATA%\\LocModelData\\magnitude\\downloads）",
                "Magnitude 为独立引擎子系统：0.3.51 起 release.json 为 schemaVersion=2，按 artifacts 分发 "
              + "cli / cli-only / acn / icn-base / desktop；主程序用 launcher 管理，服务端口 10100（/inference/v1）。");
            s.AltRoots.Add(AltProgramsPath("Magnitude CLI"));
            s.AltLabel = "%LOCALAPPDATA%\\Programs\\Magnitude CLI（实测：magnitude.exe 197,424 B 已安装）";

        EngineGroup core = new EngineGroup("core", "核心组（发布描述 + CLI）",
            "magnitude-release.json / magnitude-cli-windows-x64-msvc.tar.gz，约 39.7 MB", true);
        core.Files.Add(new EngineFile("magnitude-release.json", 10716L, "", "发布描述 schemaVersion=2 / version 0.3.51 / artifacts 35 项", "", ""));
        core.Files.Add(new EngineFile("magnitude-cli-windows-x64-msvc.tar.gz", 41675895L, "downloads", "CLI 主体", "", "bf5b602096bbe291245f41ec77787e376058405d61286d40e5da0343322bc88f"));
        s.Groups.Add(core);

        EngineGroup extra = new EngineGroup("extra", "可选组件（0.3.51 全量 artifacts）",
            "cli-only / acn / icn-base / desktop 安装器，合计约 837.7 MB", false);
        extra.Files.Add(new EngineFile("magnitude-cli-only-windows-x64-msvc.tar.gz", 170597852L, "downloads", "cli-only 变体（含调试符号，体积更大；artifacts kind=desktop）", "", "027a226dba9c95c54d0e953c8bcf087ef2a0e19b9003ed423d82d02042e4b6fb"));
        extra.Files.Add(new EngineFile("magnitude-acn-windows-x64-msvc.tar.gz", 128679604L, "downloads", "acn 组件（kind=acn）", "", "87b9f2aace22f83d3d691502d8993ef63dbd8d64c37cea037e391ac6ec563a64"));
        extra.Files.Add(new EngineFile("magnitude-icn-base-windows-x64-msvc.tar.gz", 189177242L, "downloads", "icn-base 基础镜像（nativeBuild 0.1.0+src.40d214fd，backend cpu）（kind=icn-base）", "", "1387f95efbbafa8b1a8e8a88a1ab2293aa45dfab4f80fce14547c885f3b30fe6"));
        extra.Files.Add(new EngineFile("magnitude-desktop-windows-x64-0.3.51.exe", 389903120L, "", "Desktop App 安装器（kind=desktop）", "", "c875a3e54c59d2137811aeccabaefe488a1015d6bc7cf19c730e01d981fcf165"));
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

        // 绝对地址优先（旧家族包指向历史 tag），否则用当前 tag 拼装
        public static string UrlOf(EngineSub s, EngineFile f)
        {
            if (f != null && f.Url != null && f.Url.Length > 0) return f.Url;
            return ReleaseBase(s) + f.AssetName;
        }

        // 资产实际来源 tag（用于界面提示「非最新」）
        public static string TagOf(EngineSub s, EngineFile f)
        {
            string u = UrlOf(s, f);
            int i = u.IndexOf("/releases/download/", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return s.Tag;
            string rest = u.Substring(i + "/releases/download/".Length);
            int j = rest.IndexOf('/');
            return j < 0 ? rest : rest.Substring(0, j);
        }

        public static string SiteNote()
        {
            return "strata / magnitude 资产均在 github.com 官方 release（绝对地址，不经过「下载站点」栏位）；"
                 + "strata 的旧家族包指向历史 tag（v0.2.33 / v0.2.30 / v0.2.27），属官方仍在提供但非最新的构建；"
                 + "如需国内加速，可在 github_mirror 生效的 LocModel 版本上由主程序自行下载，或用浏览器手动取回后放入对应目录";
        }

        // ---------------- 目录规则 ----------------

        // 程序数据目录（3.7.1 起为 %LOCALAPPDATA%\LocModelData）
        public static string DataDirBase()
        {
            try { return LipsyncCatalog.ProgramDataBase(); } catch { return ""; }
        }

        // %LOCALAPPDATA%\Programs\<name>（官方安装器默认落点）
        public static string AltProgramsPath(string name)
        {
            try
            {
                string lad = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(lad)) return "";
                return Path.Combine(Path.Combine(lad, "Programs"), name);
            }
            catch { return ""; }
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

            // 2) 另一处可能已安装的位置（只分析，不参与清单比对）
            foreach (string alt in s.AltRoots)
            {
                if (string.IsNullOrEmpty(alt)) continue;
                bool ex = false;
                try { ex = Directory.Exists(alt); } catch { }
                EnginePathHit h = new EnginePathHit();
                h.Path = alt; h.Kind = "alt-root"; h.Bytes = -1;
                h.State = ex ? "存在" : "缺失";
                h.Note = "另有安装位置：" + s.AltLabel;
                a.Hits.Add(h);
                if (ex)
                {
                    a.AltPresent++;
                    // 命中可执行文件则再记一条
                    string exe = "";
                    try
                    {
                        string name = s.Key == "magnitude" ? "magnitude.exe" : "strata.exe";
                        string p = Path.Combine(alt, name);
                        if (File.Exists(p)) exe = p;
                        else
                        {
                            string[] subs = Directory.GetDirectories(alt);
                            foreach (string d in subs)
                            {
                                string q = Path.Combine(d, name);
                                if (File.Exists(q)) { exe = q; break; }
                            }
                        }
                    }
                    catch { }
                    if (exe.Length > 0)
                    {
                        EnginePathHit he = new EnginePathHit();
                        he.Path = exe; he.Kind = "file"; he.State = "命中"; he.Note = "系统目录已安装的可执行文件";
                        try { he.Bytes = new FileInfo(exe).Length; } catch { }
                        a.Hits.Add(he);
                    }
                }
            }

            // 3) 清单逐项比对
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

            // 4) 主程序运行时痕迹（判断「主程序自己装过」）
            if (s.Key == "strata")
            {
                ScanTree(root, "strata.cmd", a, "主程序调用的启动脚本（内嵌串 strata.cmd）");
                ScanTree(root, "strata-log", a, "运行日志目录（内嵌串 strata-log）");
                ScanTree(root, "already on this computer", a, "安装判据串（3.9 内嵌「already on this computer」）");
                ProbeSibling(s, a, "locmodel-strata-", true);
            }
            else if (s.Key == "magnitude")
            {
                ScanTree(root, "magnitude-launcher.exe", a, "launcher（内嵌串 magnitude-launcher.exe）");
                ScanTree(root, "magnitude-models.json", a, "模型清单（内嵌串 magnitude-models.json）");
                ProbeSibling(s, a, ".current-", true);
                ProbeSibling(s, a, "magnitude-incoming-", true);
            }

            // 5) 结论
            if (a.ExpectedFiles > 0 && a.PresentFiles == a.ExpectedFiles) a.State = "清单完整";
            else if (a.PresentFiles > 0) a.State = "部分就绪（缺 " + (a.ExpectedFiles - a.PresentFiles) + " 项）";
            else if (!rootExists && a.AltPresent > 0) a.State = "未纳入本目录（系统另有安装）";
            else if (rootExists) a.State = "目录存在但清单文件缺失";
            else a.State = "未安装";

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
            if (a.AltPresent > 0) sb.AppendLine("另有安装：" + a.AltPresent + " 处（" + a.Engine.AltLabel + "）");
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
