// LocModel Downloader v3.2.0 - 有声视频子系统下载引擎（独立成段，无 WinForms 依赖）
// =====================================================================================
// 【独立成段说明】
//   本文件只做「下载动作」，界面在 H3Form.cs，清单在 H3Catalog.cs。
//   权重下载直接复用内核 DownloadEngine（分片 / 续传 / 校验 / 站点回落语义与主界面完全一致），
//   不新增任何线路，也不改动内核 Downloader / DownloadSeg。
//   回滚 = 删除本文件 + H3Catalog.cs + H3Form.cs + 还原 MainForm.cs 的 h3- 标记块。
//
// 【下载通道分工（按 LocModel 3.7.1 实测）】
//   ① 权重：HuggingFace 仓库 nihui-szyl/h3-ncnn → 走「下载站点」栏位（默认 hf-mirror.com，该仓库镜像
//      会 308 重定向，内核站点回落逻辑会改用官方域名，日志里可见）。
//   ② 程序包 h3-ncnn-vulkan-20261127-windows.zip：GitHub release 分发，HF 镜像不涵盖 → 绝对地址直连；
//      国内镜像只做运行期探测，探测不通过自动回退 GitHub 并在日志标注原因（不硬编码失效地址为权威源）。
// =====================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;

namespace LocModelDL
{
    public class H3Engine
    {
        // 测试钩子（仅回归用，正常运行时为空）：把程序包地址重定向到本地测试服务
        public const string EnvTestBase = "LOCMODEL_H3_TEST_BASE";
        // 测试钩子（仅回归用）：用真实清单以外的小文件清单替换权重清单
        public const string EnvTestSpec = "LOCMODEL_H3_TEST_SPEC";

        public string ModelsRoot = "";      // {模型保存位置}\h3video
        public string ProgramRoot = "";     // {程序数据目录}\h3video
        public string GroupKey = "core";
        public bool DoWeights = true;
        public bool DoProgram = false;
        public List<string> Sites = new List<string>();

        public volatile bool Cancelled;

        public event Action<string> Log;
        public event Action<long, long, double> Progress;

        DownloadEngine _eng;

        void L(string s) { Action<string> h = Log; if (h != null) try { h(s); } catch { } }
        void P(long done, long total, double sp) { Action<long, long, double> h = Progress; if (h != null) try { h(done, total, sp); } catch { } }

        // ---------------- 清单 → 下载项 ----------------

        public static List<DownloadItem> BuildItems(string modelsRoot, string groupKey)
        {
            List<DownloadItem> items = new List<DownloadItem>();
            foreach (H3File f in H3Catalog.FilesOf(groupKey))
            {
                DownloadItem it = new DownloadItem();
                it.Repo = H3Catalog.Repo;
                it.Path = f.SrcPath;
                it.DestPath = Path.Combine(modelsRoot, f.DestRel);
                it.ExpectedSize = f.Size;
                it.Label = f.DestRel + "  ← " + H3Catalog.Repo;
                items.Add(it);
            }
            return items;
        }

        // 回归用：specFile 每行 "srcPath|size"，用于把百 GB 级清单换成 KB 级假数据
        public static List<DownloadItem> BuildItemsFromSpec(string modelsRoot, string specFile)
        {
            List<DownloadItem> items = new List<DownloadItem>();
            if (string.IsNullOrEmpty(specFile) || !File.Exists(specFile)) return items;
            foreach (string raw in File.ReadAllLines(specFile))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] p = line.Split('|');
                if (p.Length < 2) continue;
                long size = 0;
                long.TryParse(p[1].Trim(), out size);
                DownloadItem it = new DownloadItem();
                it.Repo = H3Catalog.Repo;
                it.Path = p[0].Trim();
                it.DestPath = Path.Combine(modelsRoot, p[0].Trim().Replace('/', '\\'));
                it.ExpectedSize = size;
                it.Label = p[0].Trim() + "  ← " + H3Catalog.Repo;
                items.Add(it);
            }
            return items;
        }

        static string TestBase()
        {
            try { string s = Environment.GetEnvironmentVariable(EnvTestBase); return s == null ? "" : s.TrimEnd('/'); }
            catch { return ""; }
        }

        // 程序包候选地址：镜像（运行期探测）→ GitHub 权威源
        public static List<string> ProgramUrls(List<string> probeLog)
        {
            List<string> urls = new List<string>();
            string b = TestBase();
            if (b.Length > 0)
            {
                urls.Add(b + "/program/" + H3Catalog.ProgramZipName);
                return urls;
            }

            foreach (string m in H3Catalog.ProgramMirrorProbe)
            {
                string reason;
                if (Probe(m, 6000, out reason))
                {
                    urls.Add(m);
                    if (probeLog != null) probeLog.Add("国内镜像可用：" + m);
                }
                else
                {
                    if (probeLog != null) probeLog.Add("国内镜像不可用（" + reason + "），已回退 GitHub：" + m);
                }
            }
            foreach (string s in H3Catalog.ProgramSources) urls.Add(s);
            return urls;
        }

        // 运行期探测（只读 HEAD，不落盘）：返回 true 表示可下载
        public static bool Probe(string url, int timeoutMs, out string reason)
        {
            reason = "";
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "HEAD";
                req.AllowAutoRedirect = true;
                req.UserAgent = "LocModelDownloader/3.2.0";
                req.Timeout = timeoutMs;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    int code = (int)resp.StatusCode;
                    if (code >= 200 && code < 400) return true;
                    reason = "HTTP " + code;
                    return false;
                }
            }
            catch (WebException wex)
            {
                try
                {
                    HttpWebResponse r = wex.Response as HttpWebResponse;
                    reason = r != null ? "HTTP " + (int)r.StatusCode : wex.Status.ToString();
                }
                catch { reason = "网络异常"; }
                return false;
            }
            catch (Exception ex) { reason = ex.Message; return false; }
        }

        public static string WeightsUrlFor(string site, DownloadItem it)
        {
            return site.TrimEnd('/') + "/" + it.Repo + "/resolve/main/" + it.Path;
        }

        // ---------------- 执行 ----------------

        public bool Run()
        {
            bool ok = true;

            if (DoWeights)
            {
                if (ModelsRoot == null || ModelsRoot.Length == 0) { L("权重目录为空，跳过权重下载"); ok = false; }
                else
                {
                    try { if (!Directory.Exists(ModelsRoot)) Directory.CreateDirectory(ModelsRoot); }
                    catch (Exception ex) { L("权重目录不可写: " + ex.Message); return false; }
                    ok = RunWeights() && ok;
                }
            }

            if (DoProgram)
            {
                if (ProgramRoot == null || ProgramRoot.Length == 0) { L("程序包目录为空，跳过程序包下载"); ok = false; }
                else ok = RunProgram() && ok;
            }

            return ok;
        }

        bool RunWeights()
        {
            string spec = "";
            try { spec = Environment.GetEnvironmentVariable(EnvTestSpec); } catch { }
            List<DownloadItem> items = (spec != null && spec.Trim().Length > 0 && File.Exists(spec.Trim()))
                ? BuildItemsFromSpec(ModelsRoot, spec.Trim())
                : BuildItems(ModelsRoot, GroupKey);

            DownloadEngine eng = new DownloadEngine();
            eng.Log += delegate (string s) { L(s); };
            eng.Progress += delegate (long done, long total, double sp) { P(done, total, sp); };
            _eng = eng;
            DownloadEngine.SetMirrors(Sites);
            L("有声视频权重下载开始：" + H3Catalog.Get(GroupKey).Label + "，共 " + items.Count + " 个文件");
            bool r = eng.RunAll(items, Path.Combine(ModelsRoot, "_dl_tmp"));
            _eng = null;
            L(r ? "权重下载结束：全部完成" : "权重下载结束：存在失败项");
            return r;
        }

        bool RunProgram()
        {
            string dest = Path.Combine(ProgramRoot, H3Catalog.ProgramZipName);
            try { Directory.CreateDirectory(ProgramRoot); } catch { }

            List<string> probeLog = new List<string>();
            List<string> urls = ProgramUrls(probeLog);
            foreach (string s in probeLog) L(s);

            foreach (string url in urls)
            {
                L("程序包源： " + url);
                if (FetchAbsolute(url, dest))
                {
                    long len = -1;
                    try { len = new FileInfo(dest).Length; } catch { }
                    if (H3Catalog.ProgramZipSize > 0 && len != H3Catalog.ProgramZipSize)
                    {
                        L("程序包大小与清单不一致（实际 " + len + "，清单 " + H3Catalog.ProgramZipSize
                            + "）。文件已保留未删除，请人工核对是否为目标版本。");
                        return false;
                    }
                    L("程序包已保存：" + dest + "（解包由 LocModel 或手动完成，本下载器不解包）");
                    return true;
                }
            }
            L("程序包下载失败：所有来源均不可用。若网络受限，可用 LocModel 自带的有声视频安装功能下载程序包。");
            return false;
        }

        // 单文件绝对地址下载（支持 Range 续传，失败最多重试 2 次；.part 落盘后再改名）
        public bool FetchAbsolute(string url, string dest)
        {
            string part = dest + ".part";
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    long have = 0;
                    if (File.Exists(part)) have = new FileInfo(part).Length;
                    else if (File.Exists(dest)) { L("已存在，跳过：" + dest); return true; }

                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.AllowAutoRedirect = true;
                    req.UserAgent = "LocModelDownloader/3.2.0";
                    req.Timeout = 20000;
                    req.ReadWriteTimeout = 30000;
                    if (have > 0) req.AddRange((int)have);

                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    {
                        if (have > 0 && resp.StatusCode != HttpStatusCode.PartialContent)
                        {
                            have = 0; // 服务端不支持续传，从头来
                            try { File.Delete(part); } catch { }
                        }
                        long total = resp.ContentLength + have;
                        using (Stream rs = resp.GetResponseStream())
                        using (FileStream fs = new FileStream(part, have > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            byte[] buf = new byte[131072];
                            long done = have;
                            DateTime last = DateTime.UtcNow;
                            while (true)
                            {
                                DownloadEngine e = _eng;
                                if (Cancelled || (e != null && e.Cancelled)) { L("已取消"); return false; }
                                int n = rs.Read(buf, 0, buf.Length);
                                if (n <= 0) break;
                                fs.Write(buf, 0, n);
                                done += n;
                                if ((DateTime.UtcNow - last).TotalMilliseconds > 300)
                                {
                                    last = DateTime.UtcNow;
                                    P(done, total, 0);
                                }
                            }
                            fs.Flush();
                        }
                        L("下载完成：" + url);
                    }

                    if (File.Exists(dest)) { try { File.Delete(dest); } catch { } }
                    File.Move(part, dest);
                    return true;
                }
                catch (Exception ex)
                {
                    L("第 " + attempt + " 次尝试失败：" + ex.Message);
                    if (attempt < 3) Thread.Sleep(1200 * attempt);
                }
            }
            return false;
        }
    }
}
