// LocModel Downloader v3.4.0 - strata / magnitude 引擎子系统下载引擎（独立成段，无 WinForms 依赖）
// =====================================================================================
// 【独立成段说明】
//   本文件只做「下载动作」，界面在 EnginesForm.cs，清单与路径分析在 EnginesCatalog.cs。
//   资产全部是 github.com 官方 release 的绝对地址（不经 HF 站点栏位），因此沿用 H3Engine 的
//   绝对地址下载语义：.part 落盘后改名、Range 续传、失败最多重试 3 次、大小与清单比对。
//   不改动内核 Downloader.cs / DownloadSeg.cs / SiteProbe.cs，也不新增线路。
//   回滚 = 删除本文件 + EnginesCatalog.cs + EnginesForm.cs + 还原 MainForm.cs 的 engines- 标记块。
// =====================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;

namespace LocModelDL
{
    public class EngineTask
    {
        public string Url;
        public string Dest;
        public long Size;
        public string Label;
    }

    public class EnginesEngine
    {
        // 测试钩子（仅回归用）：把 release 地址前缀替换为本地测试服务
        public const string EnvTestBase = "LOCMODEL_ENGINES_TEST_BASE";

        public string EngineKey = "strata";
        public string Root = "";
        public List<string> GroupKeys = new List<string>();
        public volatile bool Cancelled;

        public event Action<string> Log;
        public event Action<long, long, double> Progress;

        void L(string s) { Action<string> h = Log; if (h != null) try { h(s); } catch { } }
        void P(long done, long total, double sp) { Action<long, long, double> h = Progress; if (h != null) try { h(done, total, sp); } catch { } }

        static string TestBase()
        {
            try { string s = Environment.GetEnvironmentVariable(EnvTestBase); return s == null ? "" : s.TrimEnd('/'); }
            catch { return ""; }
        }

        // ---------------- 清单 → 下载任务 ----------------

        public static List<EngineTask> BuildTasks(EngineSub s, string root, List<string> groupKeys)
        {
            List<EngineTask> tasks = new List<EngineTask>();
            if (s == null || string.IsNullOrEmpty(root)) return tasks;
            string tb = TestBase();
            foreach (EngineFile f in s.FilesOf(groupKeys))
            {
                EngineTask t = new EngineTask();
                t.Url = tb.Length > 0
                    ? tb + "/" + s.Key + "/" + f.AssetName
                    : EnginesCatalog.UrlOf(s, f);
                try { t.Dest = Path.Combine(root, f.DestRel); }
                catch { t.Dest = f.AssetName; }
                t.Size = f.Size;
                t.Label = f.DestRel;
                tasks.Add(t);
            }
            return tasks;
        }

        public long TotalBytes()
        {
            EngineSub s = EnginesCatalog.ByKey(EngineKey);
            long t = 0;
            foreach (EngineFile f in s.FilesOf(GroupKeys)) if (f.Size > 0) t += f.Size;
            return t;
        }

        // ---------------- 执行 ----------------

        public bool Run()
        {
            EngineSub s = EnginesCatalog.ByKey(EngineKey);
            if (s == null) { L("未知引擎：" + EngineKey); return false; }
            if (string.IsNullOrEmpty(Root)) { L("引擎根目录为空，无法下载"); return false; }

            try { if (!Directory.Exists(Root)) Directory.CreateDirectory(Root); }
            catch (Exception ex) { L("引擎根目录不可写：" + ex.Message); return false; }

            List<EngineTask> tasks = BuildTasks(s, Root, GroupKeys);
            if (tasks.Count == 0) { L("未选中任何组件"); return false; }

            long total = 0;
            foreach (EngineTask t in tasks) if (t.Size > 0) total += t.Size;
            L(s.Label + " 下载开始：" + tasks.Count + " 个组件，合计 " + Mb(total));

            bool ok = true;
            long done = 0;
            foreach (EngineTask t in tasks)
            {
                if (Cancelled) { L("已取消"); return false; }
                L("—— " + t.Label + "（" + Mb(t.Size) + "）");

                // 已就位且大小一致则跳过
                long have = -1;
                try { if (File.Exists(t.Dest)) have = new FileInfo(t.Dest).Length; } catch { }
                if (have >= 0 && t.Size > 0 && have == t.Size)
                {
                    L("已存在且大小一致，跳过：" + t.Dest);
                    done += have;
                    P(done, total, 0);
                    continue;
                }
                if (have >= 0 && t.Size > 0 && have != t.Size)
                    L("已存在但大小不符（实际 " + have + " / 清单 " + t.Size + "），将重新下载");

                bool r = FetchAbsolute(t.Url, t.Dest);
                if (r)
                {
                    long len = -1;
                    try { len = new FileInfo(t.Dest).Length; } catch { }
                    if (t.Size > 0 && len != t.Size)
                    {
                        L("大小与清单不一致（实际 " + len + " / 清单 " + t.Size + "）。文件已保留未删除，请人工核对。");
                        ok = false;
                    }
                    else
                    {
                        done += (len > 0 ? len : 0);
                        P(done, total, 0);
                    }
                }
                else ok = false;
            }

            L(s.Label + (ok ? " 下载结束：全部完成" : " 下载结束：存在失败项"));
            return ok;
        }

        static string Mb(long b)
        {
            if (b < 0) return "未知";
            if (b < 1048576) return (b / 1024.0).ToString("F1") + " KB";
            if (b < 1073741824L) return (b / 1048576.0).ToString("F1") + " MB";
            return (b / 1073741824.0).ToString("F2") + " GB";
        }

        // 单文件绝对地址下载（Range 续传，最多 3 次；.part 落盘后改名）
        public bool FetchAbsolute(string url, string dest)
        {
            string part = dest + ".part";
            try
            {
                string dir = Path.GetDirectoryName(dest);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            }
            catch { }

            for (int attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    long start = 0;
                    if (File.Exists(part)) start = new FileInfo(part).Length;
                    else if (File.Exists(dest)) { L("已存在，跳过：" + dest); return true; }

                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.AllowAutoRedirect = true;
                    req.UserAgent = "LocModelDownloader/3.4.1";
                    req.Timeout = 20000;
                    req.ReadWriteTimeout = 30000;
                    if (start > 0) req.AddRange(start);

                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    {
                        if (start > 0 && resp.StatusCode != HttpStatusCode.PartialContent)
                        {
                            start = 0;
                            try { File.Delete(part); } catch { }
                        }
                        long total = resp.ContentLength + start;
                        using (Stream rs = resp.GetResponseStream())
                        using (FileStream fs = new FileStream(part, start > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            byte[] buf = new byte[131072];
                            long cur = start;
                            DateTime last = DateTime.UtcNow;
                            while (true)
                            {
                                if (Cancelled) { L("已取消"); return false; }
                                int n = rs.Read(buf, 0, buf.Length);
                                if (n <= 0) break;
                                fs.Write(buf, 0, n);
                                cur += n;
                                if ((DateTime.UtcNow - last).TotalMilliseconds > 300)
                                {
                                    last = DateTime.UtcNow;
                                    P(cur, total, 0);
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
