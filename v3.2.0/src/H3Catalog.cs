// LocModel Downloader v3.2.0 - 有声视频子系统（h3video）清单与落盘规则
// =====================================================================================
// 【独立成段说明】
//   本文件是 v3.2.0 新增「有声视频子系统」的唯一清单来源，全文只放数据与目录规则：
//     ① 权重清单（HuggingFace 仓库 nihui-szyl/h3-ncnn / 仓库内路径 / 落盘相对路径 / 期望字节）
//     ② 分档（核心组 / 完整组）与两组字节合计
//     ③ 落盘根目录规则（程序数据目录 h3video 放程序包；模型目录 h3video 放权重）
//     ④ 程序包通道（GitHub nihui/h3-ncnn-vulkan release，国内镜像运行期探测后回退）
//   下载动作在 H3Engine.cs，界面在 H3Form.cs。三者不触碰内核 Downloader / DownloadSeg / 校验逻辑，
//   回滚 = 删除这三个文件 + 还原 MainForm.cs 中 h3- 标记块。
//
// 【清单来源与验证】
//   - 清单取自 HuggingFace API：GET https://huggingface.co/api/models/nihui-szyl/h3-ncnn/tree/main?recursive=true
//     实测 44 项（其中 .gitattributes 不下发，本清单 43 项），总 206,041,947,716 字节 ≈ 191.89 GB。
//     每项字节为该 API 返回的 size 原值，未做任何估算。
//   - 仓库为 ncnn + Vulkan 后端、MiniMax-H3 蒸馏权重；LocModel 3.7.1 按 {模型目录}\h3video\h3\... 读取。
//   - 国内镜像：hf-mirror.com 对 nihui-szyl/h3-ncnn 的 resolve/tree 均返回 308 重定向到 huggingface.co，
//     即该仓库无法经 hf-mirror 获取 → 界面对此仓库单独提示，站点栏位仍可自定义。
//   - 程序包在 GitHub release tag 20261127，资产 h3-ncnn-vulkan-20261127-windows.zip（13,267,952 字节，
//     实测 200）。modelscope 上同名镜像目录已被源方删空（404），故只作运行期探测候选，
//     探测不通过时自动回退 GitHub 并在日志标注原因（不把失效地址当权威地址）。
// =====================================================================================
using System;
using System.Collections.Generic;
using System.IO;

namespace LocModelDL
{
    // 单个有声视频权重文件（仓库内路径即落盘相对路径，保持仓库目录结构）
    public class H3File
    {
        public string SrcPath;     // 仓库内路径，也是落盘相对路径，例：h3\vae\decoder.ncnn.bin
        public long Size;          // 期望字节；-1 表示未知
        public string Note = "";   // 界面备注

        public H3File(string srcPath, long size, string note)
        {
            SrcPath = srcPath; Size = size; Note = note;
        }

        public string DestRel
        {
            get { return SrcPath.Replace('/', '\\'); }
        }
    }

    // 一个档位（核心组 / 完整组）
    public class H3Group
    {
        public string Key;         // core / full
        public string Label;       // 界面显示
        public string Desc;        // 说明（体积 / 用途）
        public List<H3File> Files = new List<H3File>();

        public H3Group(string key, string label, string desc)
        {
            Key = key; Label = label; Desc = desc;
        }

        public long TotalBytes()
        {
            long t = 0;
            foreach (H3File f in Files) if (f.Size > 0) t += f.Size;
            return t;
        }
    }

    public static class H3Catalog
    {
        // 有声视频子系统随 LocModel 3.7.1 引入（3.6.5 及以前没有）
        public const string MinVersion = "3.7.1";

        // 权重仓库（HF）：ncnn + Vulkan，MiniMax-H3 蒸馏
        public const string Repo = "nihui-szyl/h3-ncnn";

        // 落盘目录名：程序数据目录\h3video 放程序包；{模型保存位置}\h3video 放权重（仓库结构保持 h3\ 前缀）
        public const string RootDirName = "h3video";

        // 程序包（HF 之外的通道，绝对地址）
        public const string ProgramZipName = "h3-ncnn-vulkan-20261127-windows.zip";
        public const long ProgramZipSize = 13267952L;

        // 国内镜像候选（只作运行期探测，不是权威地址；探测失败自动回退 GitHub 并标注原因）
        public static readonly string[] ProgramMirrorProbe = new string[] {
            "https://modelscope.cn/models/modelmoree/llama.cpp-releases/resolve/master/h3video/" + ProgramZipName
        };

        // 权威程序包源：GitHub release 资产（实测 200）
        public static readonly string[] ProgramSources = new string[] {
            "https://github.com/nihui/h3-ncnn-vulkan/releases/download/20261127/" + ProgramZipName
        };

        // 站点覆盖结论（供界面注明；文字与实际探测一致，勿随意改口径）
        public static string SiteNote()
        {
            return "有声视频权重仓库 " + Repo + " 经 hf-mirror.com 会 308 重定向到 huggingface.co（该仓库镜像不生效），"
                 + "下载站点可保持默认由下载器自动回落；程序包走 github.com/nihui/h3-ncnn-vulkan（绝对地址，不经过站点栏位）";
        }

        // ---------------- 目录规则 ----------------

        // 权重根目录：{模型保存位置}\h3video（LocModel 3.7.1 实测读取 models_dir\h3video\h3\...）
        public static string DefaultModelsRoot(string modelsDir)
        {
            if (string.IsNullOrEmpty(modelsDir)) return "";
            try { return Path.Combine(modelsDir.TrimEnd('\\', '/'), RootDirName); }
            catch { return ""; }
        }

        // 程序包根目录：{LocModel 程序数据目录}\h3video（3.7.1 为 %LOCALAPPDATA%\LocModelData\h3video）
        public static string DefaultProgramRoot()
        {
            string b = "";
            try { b = LipsyncCatalog.ProgramDataBase(); } catch { }
            if (string.IsNullOrEmpty(b)) return "";
            try { return Path.Combine(b, RootDirName); } catch { return ""; }
        }

        // 探测本机已有的 h3video 目录：优先程序数据目录，其次模型目录；返回 "" 表示未安装
        public static string DetectExistingRoot(string modelsDir)
        {
            List<string> cand = new List<string>();
            string pr = DefaultProgramRoot();
            if (!string.IsNullOrEmpty(pr)) cand.Add(pr);
            string mr = DefaultModelsRoot(modelsDir);
            if (!string.IsNullOrEmpty(mr)) cand.Add(mr);
            foreach (string c in cand)
            {
                try
                {
                    if (!Directory.Exists(c)) continue;
                    if (Directory.GetFiles(c).Length > 0 || Directory.GetDirectories(c).Length > 0) return c;
                }
                catch { }
            }
            return "";
        }

        // 结构自检：返回缺失/不完整的相对路径列表（空列表 = 结构完整）
        public static List<string> VerifyStructure(string root, string groupKey)
        {
            List<string> bad = new List<string>();
            if (string.IsNullOrEmpty(root)) { bad.Add("（未选择有声视频目录）"); return bad; }
            foreach (H3File f in FilesOf(groupKey))
            {
                string full = "";
                try { full = Path.Combine(root, f.DestRel); } catch { bad.Add(f.DestRel); continue; }
                if (!File.Exists(full)) { bad.Add(f.DestRel + "（缺失）"); continue; }
                try
                {
                    long len = new FileInfo(full).Length;
                    if (f.Size > 0 && len != f.Size)
                        bad.Add(f.DestRel + "（大小 " + len + "，应为 " + f.Size + "）");
                }
                catch { bad.Add(f.DestRel + "（不可读）"); }
            }
            return bad;
        }

        // ---------------- 清单 ----------------

        // 核心组：ref2va 主链路 + steps50 固定调制 + 画面时间编码器 + 声音编码器（11 项）
        static readonly string[] CorePaths = new string[] {
            "h3/transformer/ref2va/transformer-core.ncnn.bin",
            "h3/transformer/ref2va/transformer-core.ncnn.param",
            "h3/transformer/ref2va/fixed-build/modulations.ncnn.bin",
            "h3/transformer/ref2va/fixed-build/modulations.ncnn.param",
            "h3/transformer/ref2va/fixed-modulations-bf16-steps50-both.bin",
            "h3/transformer/ref2va/fixed-modulations-bf16-steps50-video.bin",
            "h3/transformer/ref2va/fixed-modulations-bf16-steps50-audio.bin",
            "h3/vae/encoder_temporal.ncnn.bin",
            "h3/vae/encoder_temporal.ncnn.param",
            "h3/audio_vae/encoder.ncnn.bin",
            "h3/audio_vae/encoder.ncnn.param"
        };

        static bool IsCore(string path)
        {
            for (int i = 0; i < CorePaths.Length; i++)
                if (string.Equals(CorePaths[i], path, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static H3Group[] Build()
        {
            List<H3File> all = new List<H3File>();
            all.Add(new H3File("h3/text_encoder/text_encoder.ncnn.bin", 48760884200L, "文本编码器"));   // 完整组追加
            all.Add(new H3File("h3/transformer/fl2va/transformer-core.ncnn.bin", 40139518216L, "视频主干权重"));   // 完整组追加
            all.Add(new H3File("h3/transformer/ref2va/transformer-core.ncnn.bin", 40139518216L, "视频主干权重"));   // 核心组
            all.Add(new H3File("h3/transformer/fl2va/fixed-build/modulations.ncnn.bin", 26142079912L, "主干调制权重"));   // 完整组追加
            all.Add(new H3File("h3/transformer/ref2va/fixed-build/modulations.ncnn.bin", 26142079912L, "主干调制权重"));   // 核心组
            all.Add(new H3File("h3/vae/decoder.ncnn.bin", 9694134328L, "画面解码器"));   // 完整组追加
            all.Add(new H3File("h3/transformer/fl2va/fixed-modulations-bf16-steps50-both.bin", 1891170075L, "固定调制（画面+声音）"));   // 完整组追加
            all.Add(new H3File("h3/transformer/ref2va/fixed-modulations-bf16-steps50-both.bin", 1891170075L, "固定调制（画面+声音）"));   // 核心组
            all.Add(new H3File("h3/text_encoder/embedding.bin", 1555824644L, "文本编码嵌入"));   // 完整组追加
            all.Add(new H3File("h3/transformer/fl2va/fixed-modulations-bf16-steps50-audio.bin", 1415953179L, "固定调制（声音）"));   // 完整组追加
            all.Add(new H3File("h3/transformer/fl2va/fixed-modulations-bf16-steps50-video.bin", 1415953179L, "固定调制（画面）"));   // 完整组追加
            all.Add(new H3File("h3/transformer/ref2va/fixed-modulations-bf16-steps50-audio.bin", 1415953179L, "固定调制（声音）"));   // 核心组
            all.Add(new H3File("h3/transformer/ref2va/fixed-modulations-bf16-steps50-video.bin", 1415953179L, "固定调制（画面）"));   // 核心组
            all.Add(new H3File("h3/vision/vision_encoder.ncnn.bin", 1185534856L, "视觉编码器"));   // 完整组追加
            all.Add(new H3File("h3/transformer/fl2va/fixed-modulations-bf16-steps50-none.bin", 940736283L, "固定调制（无）"));   // 完整组追加
            all.Add(new H3File("h3/vae/encoder_temporal.ncnn.bin", 721351688L, "画面时间编码器"));   // 核心组
            all.Add(new H3File("h3/audio_vae/encoder.ncnn.bin", 345540956L, "声音编码器"));   // 核心组
            all.Add(new H3File("h3/audio_vae/decoder.ncnn.bin", 261417816L, "画面解码器"));   // 完整组追加
            all.Add(new H3File("h3/vae/encoder_spatial.ncnn.bin", 242386952L, "画面空间编码器"));   // 完整组追加
            all.Add(new H3File("h3/transformer/fl2va/fixed-modulations-bf16-pi-h3-4step-video.bin", 116380054L, ""));   // 完整组追加
            all.Add(new H3File("h3/transformer/fl2va/fixed-modulations-bf16-pi-h3-4step-none.bin", 77586838L, ""));   // 完整组追加
            all.Add(new H3File("h3/transformer/fl2va/fixed-modulations-bf16-pi-h3-2step-video.bin", 58190209L, ""));   // 完整组追加
            all.Add(new H3File("h3/transformer/fl2va/fixed-modulations-bf16-pi-h3-2step-none.bin", 38793601L, ""));   // 完整组追加
            all.Add(new H3File("h3/transformer/pi-h3.safetensors", 19392264L, "采样调度权重"));   // 完整组追加
            all.Add(new H3File("h3/vision/vision_pos_embed.f32", 10616832L, "视觉位置编码"));   // 完整组追加
            all.Add(new H3File("h3/processor/merges.txt", 1671839L, "分词词表"));   // 完整组追加
            all.Add(new H3File("h3/processor/vocab.txt", 1521492L, "分词词表"));   // 完整组追加
            all.Add(new H3File("h3/transformer/fl2va/transformer-core.ncnn.param", 140279L, "网络结构"));   // 完整组追加
            all.Add(new H3File("h3/transformer/ref2va/transformer-core.ncnn.param", 140279L, "网络结构"));   // 核心组
            all.Add(new H3File("h3/text_encoder/text_encoder.ncnn.param", 87392L, "文本编码器结构"));   // 完整组追加
            all.Add(new H3File("h3/vae/decoder.ncnn.param", 83992L, "网络结构"));   // 完整组追加
            all.Add(new H3File("h3/audio_vae/decoder.ncnn.param", 70145L, "声音解码器"));   // 完整组追加
            all.Add(new H3File("h3/vision/vision_encoder.ncnn.param", 39716L, "视觉编码器"));   // 完整组追加
            all.Add(new H3File("h3/vae/encoder_temporal.ncnn.param", 19144L, "画面时间编码器"));   // 核心组
            all.Add(new H3File("h3/LICENSE", 17604L, "许可证"));   // 完整组追加
            all.Add(new H3File("h3/vae/encoder_spatial.ncnn.param", 13005L, "画面空间编码器"));   // 完整组追加
            all.Add(new H3File("h3/audio_vae/encoder.ncnn.param", 7256L, "声音编码器"));   // 核心组
            all.Add(new H3File("h3/transformer/fl2va/fixed-build/modulations.ncnn.param", 6061L, "网络结构"));   // 完整组追加
            all.Add(new H3File("h3/transformer/ref2va/fixed-build/modulations.ncnn.param", 6061L, "网络结构"));   // 核心组
            all.Add(new H3File("README.md", 1789L, "说明"));   // 完整组追加
            all.Add(new H3File("h3/NOTICE", 412L, "版权声明"));   // 完整组追加
            all.Add(new H3File("h3/processor/added_tokens.txt", 366L, "分词词表"));   // 完整组追加
            all.Add(new H3File("config.json", 241L, "仓库配置"));   // 完整组追加

            H3Group core = new H3Group("core", "核心组（ref2va 主链路）",
                "主干 + 固定调制 + 画面时间编码器 + 声音编码器，合计 72.1 GB（" + LocModelDL.LipsyncCatalog.Fmt(72071739945) + "），先下这一组即可出片");
            H3Group full = new H3Group("full", "完整组（含 fl2va 与文本/视觉编码器）",
                "全部 43 个文件，合计 206.0 GB（" + LocModelDL.LipsyncCatalog.Fmt(206041947716) + "），另含 fl2va 全套、文本编码器、画面解码器、视觉编码器");

            foreach (H3File f in all) if (IsCore(f.SrcPath)) core.Files.Add(f);
            full.Files.AddRange(all);

            return new H3Group[] { core, full };
        }

        static H3Group[] _all;

        public static H3Group[] All()
        {
            if (_all == null) _all = Build();
            return _all;
        }

        public static H3Group Get(string key)
        {
            foreach (H3Group g in All())
                if (string.Equals(g.Key, key, StringComparison.OrdinalIgnoreCase)) return g;
            return All()[0];
        }

        public static List<H3File> FilesOf(string key)
        {
            return Get(key).Files;
        }

        public static string Fmt(long bytes)
        {
            return LipsyncCatalog.Fmt(bytes);
        }
    }
}
