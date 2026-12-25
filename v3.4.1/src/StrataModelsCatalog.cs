// LocModel Downloader v3.4.0 - Strata 专用模型（Qwen4-35B-A3B-Strata）清单与路径分析
// =====================================================================================
// 【为什么单独成文件】
//   LocModel 3.9 内嵌串明确出现：strata-engine/Qwen4-35B-A3B-Strata、Qwen4-35B-A3B-Compact /
//   Balanced / Ultra、Qwen4-35B-A3B-Compact-v3.strata、Qwen4-35B-A3B-PLE-Q4/Q8_0.gguf、
//   tokenizer/、assets/、SHA256SUMS.txt、--model-path、正在下载 Strata 专用模型。
//   即 3.9 的「Strata 专用模型」与引擎 shape 包是两套资产：shape 包在 GitHub（EnginesCatalog），
//   模型本体在 HuggingFace（本文件）。两者必须分开管理，避免把 20 GB 级别的权重混进引擎清单。
//
// 【口径与实测边界（务必保留）】
//   - 文件名 / 字节数：2026-12-24 实测 HF 仓库 strata-engine/Qwen4-35B-A3B-Strata（main）返回的
//     siblings 列表，26 个条目逐个取 size。
//   - SHA-256：仅仓库根 SHA256SUMS.txt（752 字节，8 行）收录的 8 个文件有官方校验和。
//     `-v3` 变体（Compact-v3 / Balanced-v3）**不在** SHA256SUMS.txt 内 → 这两项只按字节数校验，
//     界面必须标注「官方未收录校验和」，不得伪称已校验。
//   - 落盘目录：<数据目录>\strata\models\Qwen4-35B-A3B-Strata 是「推断」口径（由 --model-path /
//     data-dir 内嵌串推得），3.9 未给出明确的模型目录约定，界面须提示用户可改目录。
//   - 本文件不写 settings.json、不读 models_dir 做自动搬运；只做清单、下载、分析。
// =====================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LocModelDL
{
    // 一个模型文件
    public class StrataModelFile
    {
        public string RelPath;   // 仓库内相对路径，也是落盘相对路径（tokenizer/xxx 保留子目录）
        public long Size;        // 期望字节；-1 未知
        public string Sha256;    // 官方 SHA-256（小写）；空 = 官方未收录
        public string Note;

        public StrataModelFile(string relPath, long size, string sha256, string note)
        {
            RelPath = relPath; Size = size;
            Sha256 = sha256 == null ? "" : sha256.ToLowerInvariant();
            Note = note == null ? "" : note;
        }

        public string FileName
        {
            get
            {
                int i = RelPath.LastIndexOf('/');
                return i < 0 ? RelPath : RelPath.Substring(i + 1);
            }
        }

        public bool HasSha { get { return Sha256.Length == 64; } }
    }

    // 一个档位（三档主模型 / 附加件 / 旧格式）
    public class StrataModelTier
    {
        public string Key;
        public string Label;
        public string Desc;
        public bool DefaultOn;
        public List<StrataModelFile> Files = new List<StrataModelFile>();

        public StrataModelTier(string key, string label, string desc, bool defaultOn)
        {
            Key = key; Label = label; Desc = desc; DefaultOn = defaultOn;
        }

        public long TotalBytes()
        {
            long t = 0;
            foreach (StrataModelFile f in Files) if (f.Size > 0) t += f.Size;
            return t;
        }
    }

    public static class StrataModelsCatalog
    {
        public const string Repo = "strata-engine/Qwen4-35B-A3B-Strata";
        public const string Rev = "main";

        // 官方 SHA-256（SHA256SUMS.txt 原文 8 项）
        const string SHA_ULTRA = "63c6473c4e561457590e9b209ad6b0366011a60fdec12f6d74781e2bb2205438";
        const string SHA_BALANCED = "8f2ee55fe78b42653909e2d21caa8a120e7e9cf055b4af30506b2beca1340be7";
        const string SHA_COMPACT = "57bd0ebba1813cbbc0677803fe63ea35a09bb6131273da765a8a2dde979a4829";
        const string SHA_MTP = "a88c15d27b271bb379ff03755c49bea761d5c17ec55ddb0b3ef36e1a3eebcbc2";
        const string SHA_VISION = "950cf1924f70cc7022d77a8608e2530441c877c4668095571392ded39f2005b0";
        const string SHA_LOOP = "072faae7c344eaa807fa19c0e6c2a1d87bec7503452f5403be75d05e2210b7f2";
        const string SHA_PLE_Q8 = "d40e5a44c5859d1a9c215c219feb1108d212898f8f3b74565703e3147d7bbf56";
        const string SHA_PLE_Q4 = "2d98fe1c307fa80497dfc5e10ac47afddee0154a210f420431fe51831cda2c60";

        static List<StrataModelFile> Tokenizer()
        {
            List<StrataModelFile> l = new List<StrataModelFile>();
            l.Add(new StrataModelFile("tokenizer/tokenizer.json", 13305274L, "", "分词器主文件（3.9 内嵌串 tokenizer/）"));
            l.Add(new StrataModelFile("tokenizer/tokenizer_config.json", 8645L, "", "分词器配置"));
            l.Add(new StrataModelFile("tokenizer/tiktoken.model", 4827458L, "", "tiktoken 词表（内嵌串 tiktoken_config.json）"));
            l.Add(new StrataModelFile("tokenizer/chat_template.jinja", 11897L, "", "对话模板"));
            l.Add(new StrataModelFile("tokenizer/generation_config.json", 201L, "", "生成参数"));
            l.Add(new StrataModelFile("tokenizer/SHA256SUMS.txt", 425L, "", "分词器自身校验和"));
            return l;
        }

        public static List<StrataModelTier> Tiers()
        {
            List<StrataModelTier> l = new List<StrataModelTier>();

            // ---- 三档主模型（内嵌串 Compact / Balanced / Ultra，界面按显卡显存选一档）----
            StrataModelTier c = new StrataModelTier("tier-compact",
                "Qwen4-35B-A3B · Compact（v3 格式，约 24.9 GB）",
                "内嵌串「Qwen4-35B-A3B · Compact」；Qwen4-35B-A3B-Compact-v3.strata 为 3.9 使用的新格式，另需 PLE 查表文件与分词器", false);
            c.Files.Add(new StrataModelFile("Qwen4-35B-A3B-Compact-v3.strata", 15262613504L, "",
                "Compact 新格式（3.9 内嵌串 Compact-v3）；SHA256SUMS.txt 未收录，仅按字节数校验"));
            c.Files.Add(new StrataModelFile("Qwen4-35B-A3B-PLE-Q4.gguf", 11520226288L, SHA_PLE_Q4,
                "PLE 查表文件 Q4（内嵌串 Qwen4-35B-A3B-PLE-Q4.gguf / (ple) table）"));
            foreach (StrataModelFile f in Tokenizer()) c.Files.Add(f);
            l.Add(c);

            StrataModelTier b = new StrataModelTier("tier-balanced",
                "Qwen4-35B-A3B · Balanced（v3 格式，约 33.9 GB）",
                "内嵌串「Qwen4-35B-A3B · Balanced」；Qwen4-35B-A3B-Balanced-v3.strata 为 3.9 使用的新格式", false);
            b.Files.Add(new StrataModelFile("Qwen4-35B-A3B-Balanced-v3.strata", 24869666816L, "",
                "Balanced 新格式（3.9 内嵌串 Balanced-v3）；SHA256SUMS.txt 未收录，仅按字节数校验"));
            b.Files.Add(new StrataModelFile("Qwen4-35B-A3B-PLE-Q4.gguf", 11520226288L, SHA_PLE_Q4,
                "PLE 查表文件 Q4"));
            foreach (StrataModelFile f in Tokenizer()) b.Files.Add(f);
            l.Add(b);

            StrataModelTier u = new StrataModelTier("tier-ultra",
                "Qwen4-35B-A3B · Ultra（约 46.4 GB）",
                "内嵌串「Qwen4-35B-A3B · Ultra」；Ultra 只有标准 .strata 格式（无 v3 变体），配 Q8 精度 PLE", false);
            u.Files.Add(new StrataModelFile("Qwen4-35B-A3B-Ultra.strata", 28078309376L, SHA_ULTRA,
                "Ultra 权重（官方 SHA256SUMS.txt 已收录）"));
            u.Files.Add(new StrataModelFile("Qwen4-35B-A3B-PLE-Q8_0.gguf", 21760423792L, SHA_PLE_Q8,
                "PLE 查表文件 Q8_0（精度更高、体积更大）"));
            foreach (StrataModelFile f in Tokenizer()) u.Files.Add(f);
            l.Add(u);

            // ---- 附加件（视觉 / 循环 / 多 token 预测 / 资源与说明）----
            StrataModelTier e = new StrataModelTier("tier-extra",
                "附加件（Vision / Loop / MTP / assets，约 1.8 GB）",
                "内嵌串 Qwen4-35B-A3B-Vision.strata、Qwen4-35B-A3B-Loop.safetensors、MTP.strata 与 assets/、README.md、SHA256SUMS.txt；按需勾选", false);
            e.Files.Add(new StrataModelFile("Qwen4-35B-A3B-Vision.strata", 893190144L, SHA_VISION,
                "视觉扩展权重（内嵌串 Qwen4-35B-A3B-Vision.strata）"));
            e.Files.Add(new StrataModelFile("Qwen4-35B-A3B-Loop.safetensors", 147355424L, SHA_LOOP,
                "Loop 附加权重（内嵌串 Qwen4-35B-A3B-Loop.safetensors）"));
            e.Files.Add(new StrataModelFile("Qwen4-35B-A3B-MTP.strata", 375226368L, SHA_MTP,
                "MTP 多 token 预测（内嵌串 Qwen4-35B-A3B-MTP.strata）"));
            e.Files.Add(new StrataModelFile("Qwen4-35B-A3B-MTP-ptq-e45bb9529f2e.strata", 375226368L, "",
                "MTP 量化变体（文件名含构型哈希，SHA256SUMS.txt 未收录）"));
            e.Files.Add(new StrataModelFile("SHA256SUMS.txt", 752L, "", "官方校验和原文（8 项），到本地后可用于人工复核"));
            e.Files.Add(new StrataModelFile("README.md", 9897L, "", "仓库说明（家族支持范围 / 硬件要求）"));
            e.Files.Add(new StrataModelFile("assets/btn-coffee.svg", 725L, "", "资源"));
            e.Files.Add(new StrataModelFile("assets/btn-sponsor.svg", 874L, "", "资源"));
            e.Files.Add(new StrataModelFile("assets/masthead-dark.svg", 2299L, "", "资源"));
            e.Files.Add(new StrataModelFile("assets/masthead-light.svg", 2299L, "", "资源"));
            e.Files.Add(new StrataModelFile("assets/quality-dark.svg", 2287L, "", "资源"));
            e.Files.Add(new StrataModelFile("assets/quality-light.svg", 2287L, "", "资源"));
            l.Add(e);

            // ---- 旧格式（非 v3，仓库仍在提供）----
            StrataModelTier g = new StrataModelTier("tier-legacy",
                "旧格式 Compact / Balanced（非 v3，约 31.8 GB）",
                "仓库根仍保留 Qwen4-35B-A3B-Compact.strata / Balanced.strata（非 v3），官方 SHA256SUMS.txt 已收录；"
              + "3.9 已改用 -v3，仅在需要回退旧格式时勾选", false);
            g.Files.Add(new StrataModelFile("Qwen4-35B-A3B-Compact.strata", 11489329152L, SHA_COMPACT,
                "Compact 旧格式（非 v3；官方 SHA256SUMS.txt 已收录）"));
            g.Files.Add(new StrataModelFile("Qwen4-35B-A3B-Balanced.strata", 22636199936L, SHA_BALANCED,
                "Balanced 旧格式（非 v3；官方 SHA256SUMS.txt 已收录）"));
            l.Add(g);

            return l;
        }

        public static StrataModelTier TierOf(string key)
        {
            foreach (StrataModelTier t in Tiers()) if (string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }

        public static List<string> DefaultOnKeys()
        {
            List<string> l = new List<string>();
            foreach (StrataModelTier t in Tiers()) if (t.DefaultOn) l.Add(t.Key);
            return l;
        }

        // 指定档位的全部文件（按 RelPath 去重，保持顺序；tokenizer 在三档间重复，此处收敛）
        public static List<StrataModelFile> FilesOf(List<string> tierKeys)
        {
            List<StrataModelFile> outp = new List<StrataModelFile>();
            List<string> seen = new List<string>();
            foreach (StrataModelTier t in Tiers())
            {
                if (tierKeys != null && tierKeys.Count > 0 && !tierKeys.Contains(t.Key)) continue;
                foreach (StrataModelFile f in t.Files)
                {
                    if (seen.Contains(f.RelPath)) continue;
                    seen.Add(f.RelPath);
                    outp.Add(f);
                }
            }
            return outp;
        }

        public static long BytesOf(List<string> tierKeys)
        {
            long t = 0;
            foreach (StrataModelFile f in FilesOf(tierKeys)) if (f.Size > 0) t += f.Size;
            return t;
        }

        // ---------------- 目录 ----------------

        // 推断落点：<数据目录>\strata\models\Qwen4-35B-A3B-Strata
        public static string DefaultRoot()
        {
            return DefaultRoot(EnginesCatalog.DataDirBase());
        }

        public static string DefaultRoot(string dataDir)
        {
            if (string.IsNullOrEmpty(dataDir)) return "";
            try
            {
                string strata = Path.Combine(dataDir.TrimEnd('\\', '/'), "strata");
                return Path.Combine(Path.Combine(strata, "models"), "Qwen4-35B-A3B-Strata");
            }
            catch { return ""; }
        }

        // ---------------- 地址 ----------------

        // 首选 HF 站点（复用「下载站点」栏位解析链；栏位为空时为 hf-mirror.com）
        public static string Site()
        {
            try
            {
                string[] b = CatalogService.HfBasesSnapshot();
                if (b != null && b.Length > 0 && !string.IsNullOrEmpty(b[0])) return b[0].TrimEnd('/');
            }
            catch { }
            return "https://hf-mirror.com";
        }

        public static string UrlOf(StrataModelFile f, string site)
        {
            string s = string.IsNullOrEmpty(site) ? Site() : site.TrimEnd('/');
            return s + "/" + Repo + "/resolve/" + Rev + "/" + f.RelPath;
        }

        public static string UrlOf(StrataModelFile f)
        {
            return UrlOf(f, Site());
        }

        public static string SiteNote()
        {
            return "模型仓库 " + Repo + " 走「下载站点」栏位（默认 hf-mirror.com，实测 resolve 路径 200）；"
                 + "引擎 shape 包走 github.com 绝对地址。单档 24–47 GB，建议放在 G 盘等大容量盘，下载可断点续传。";
        }

        // ---------------- 路径分析（只读） ----------------

        // 返回文本报告；present/expected/bytes 为出参（供界面与自检使用）
        public static string Analyze(string root, List<string> tierKeys, out int present, out int expected, out long bytes)
        {
            present = 0; expected = 0; bytes = 0;
            StringBuilder sb = new StringBuilder();
            List<StrataModelFile> files = FilesOf(tierKeys);
            expected = files.Count;
            sb.AppendLine("目录：" + (string.IsNullOrEmpty(root) ? "（未指定）" : root));
            sb.AppendLine("范围：" + (tierKeys == null || tierKeys.Count == 0 ? "全部档位" : string.Join(" / ", tierKeys.ToArray())));
            bool rootExists = false;
            try { rootExists = !string.IsNullOrEmpty(root) && Directory.Exists(root); } catch { }
            sb.AppendLine("目录存在：" + (rootExists ? "是" : "否"));
            foreach (StrataModelFile f in files)
            {
                string p = "";
                try { p = string.IsNullOrEmpty(root) ? f.RelPath : Path.Combine(root, f.RelPath.Replace('/', '\\')); }
                catch { p = f.RelPath; }
                long len = -1;
                try { if (File.Exists(p)) len = new FileInfo(p).Length; } catch { }
                string st;
                if (len < 0) st = "缺失";
                else if (f.Size > 0 && len != f.Size) st = "大小不符";
                else { st = "存在"; present++; bytes += len; }
                sb.Append("  [" + st + "] " + f.RelPath);
                if (len >= 0) sb.Append("（本地 " + len + " B / 清单 " + f.Size + " B）");
                else sb.Append("（清单 " + f.Size + " B）");
                sb.Append("  校验：" + (f.HasSha ? "官方 SHA-256 已收录" : "官方未收录，仅按字节数"));
                sb.AppendLine();
            }
            if (expected > 0)
            {
                string state = present == expected ? "完整" : (present > 0 ? "部分就绪" : "未安装");
                sb.AppendLine("结论：" + state + "（" + present + "/" + expected + " 项，"
                    + (bytes / 1073741824.0).ToString("F2") + " GB）");
            }
            return sb.ToString();
        }
    }
}
