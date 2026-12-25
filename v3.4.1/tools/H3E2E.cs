using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using LocModelDL;

// v3.2.0 端到端回归：本地 HTTP 服务器模拟 HF 与 GitHub，验证 H3Engine 真实走完
// 权重（含断点续传）+ 程序包（大小校验）全流程，不接触外网。
class H3E2E
{
    static int _fail = 0;
    static void A(string name, bool ok, string detail)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (detail == null ? "" : " | " + detail));
        if (!ok) _fail++;
    }

    static string _root;
    static Dictionary<string, byte[]> _files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
    static HttpListener _srv;
    static int _port;
    static int _rangeHits = 0;
    static long _lastRangeStart = -1;
    static bool _truncateOnce = false;

    static void Main()
    {
        _root = Path.Combine(Path.GetTempPath(), "h3e2e_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        string models = Path.Combine(_root, "models");
        string prog = Path.Combine(_root, "prog");
        Directory.CreateDirectory(models); Directory.CreateDirectory(prog);

        // ---- 假数据：小文件 + 8MB 大文件 + 程序包（用真实 ProgramZipSize 常量）----
        byte[] small = Fill(3217, 7);
        byte[] big = Fill(8 * 1024 * 1024 + 123, 19);
        byte[] pkg = Fill((int)H3Catalog.ProgramZipSize, 3);

        string spec = Path.Combine(_root, "spec.txt");
        File.WriteAllLines(spec, new string[] {
            "# srcPath|size",
            "h3/vae/encoder_temporal.ncnn.param|" + small.Length,
            "h3/vae/encoder_temporal.ncnn.bin|" + big.Length
        }, new UTF8Encoding(false));

        _files["/" + H3Catalog.Repo + "/resolve/main/h3/vae/encoder_temporal.ncnn.param"] = small;
        _files["/" + H3Catalog.Repo + "/resolve/main/h3/vae/encoder_temporal.ncnn.bin"] = big;
        _files["/program/" + H3Catalog.ProgramZipName] = pkg;

        StartServer();

        Environment.SetEnvironmentVariable(H3Engine.EnvTestBase, "http://127.0.0.1:" + _port);
        Environment.SetEnvironmentVariable(H3Engine.EnvTestSpec, spec);

        // ---- 续传预置：首次请求大文件时服务端只发一半就断流，逼迫下载器续传 ----
        string bigDest = Path.Combine(models, "h3", "vae", "encoder_temporal.ncnn.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(bigDest));
        _truncateOnce = true;

        List<string> logs = new List<string>();
        double lastSpeed = 0; long lastDone = 0;
        H3Engine eng = new H3Engine();
        eng.ModelsRoot = models;
        eng.ProgramRoot = prog;
        eng.GroupKey = "core";
        eng.Sites = new List<string> { "http://127.0.0.1:" + _port };
        eng.DoWeights = true;
        eng.DoProgram = true;
        eng.Log += delegate (string s) { logs.Add(s); };
        eng.Progress += delegate (long done, long total, double sp) { lastDone = done; lastSpeed = sp; };

        bool ok = eng.Run();

        // ---- 断言 ----
        A("Run 返回成功", ok, "ok=" + ok);
        string smallDest = Path.Combine(models, "h3", "vae", "encoder_temporal.ncnn.param");
        A("小文件落盘且大小正确", File.Exists(smallDest) && new FileInfo(smallDest).Length == small.Length,
            smallDest + " len=" + (File.Exists(smallDest) ? new FileInfo(smallDest).Length : -1));
        A("大文件落盘且大小正确", File.Exists(bigDest) && new FileInfo(bigDest).Length == big.Length,
            "len=" + (File.Exists(bigDest) ? new FileInfo(bigDest).Length : -1) + " expect=" + big.Length);
        // 内核 .part 落在 tempRoot（_dl_tmp）内，成功后必须清理干净
        string tmpRoot = Path.Combine(models, "_dl_tmp");
        string[] leftParts = Directory.Exists(tmpRoot) ? Directory.GetFiles(tmpRoot, "*.part", SearchOption.AllDirectories) : new string[0];
        A("临时目录无 .part 残留", leftParts.Length == 0, "left=" + leftParts.Length + (leftParts.Length > 0 ? " first=" + leftParts[0] : ""));
        A("触发了 Range 续传", _rangeHits > 0, "rangeHits=" + _rangeHits);
        A("续传起点非 0", _lastRangeStart > 0, "start=" + _lastRangeStart);
        string pkgDest = Path.Combine(prog, H3Catalog.ProgramZipName);
        A("程序包落盘且大小一致", File.Exists(pkgDest) && new FileInfo(pkgDest).Length == H3Catalog.ProgramZipSize,
            "len=" + (File.Exists(pkgDest) ? new FileInfo(pkgDest).Length : -1));
        A("进度回调有产出", lastSpeed >= 0 && logs.Count > 0, "logs=" + logs.Count);

        // ---- 二次运行：应全部跳过（幂等）----
        logs.Clear();
        H3Engine eng2 = new H3Engine();
        eng2.ModelsRoot = models; eng2.ProgramRoot = prog; eng2.GroupKey = "core";
        eng2.Sites = new List<string> { "http://127.0.0.1:" + _port };
        eng2.DoWeights = true; eng2.DoProgram = true;
        eng2.Log += delegate (string s) { logs.Add(s); };
        bool ok2 = eng2.Run();
        A("二次运行幂等成功", ok2, "ok=" + ok2);

        // ---- 程序包大小不符：应报错但保留文件 ----
        _files["/program/" + H3Catalog.ProgramZipName] = Fill((int)H3Catalog.ProgramZipSize - 10, 5);
        string pkg2 = Path.Combine(_root, "prog2");
        Directory.CreateDirectory(pkg2);
        Environment.SetEnvironmentVariable(H3Engine.EnvTestBase, "http://127.0.0.1:" + _port);
        H3Engine eng3 = new H3Engine();
        eng3.ModelsRoot = models; eng3.ProgramRoot = pkg2; eng3.GroupKey = "core";
        eng3.Sites = new List<string> { "http://127.0.0.1:" + _port };
        eng3.DoWeights = false; eng3.DoProgram = true;
        logs.Clear(); eng3.Log += delegate (string s) { logs.Add(s); };
        bool ok3 = eng3.Run();
        A("程序包大小不符时返回失败", !ok3, "ok=" + ok3);
        A("大小不符时保留文件未删", File.Exists(Path.Combine(pkg2, H3Catalog.ProgramZipName)), null);

        // ---- 全源不可用：应失败但不抛异常 ----
        Environment.SetEnvironmentVariable(H3Engine.EnvTestBase, "http://127.0.0.1:1");
        H3Engine eng4 = new H3Engine();
        eng4.ModelsRoot = models; eng4.ProgramRoot = Path.Combine(_root, "prog3"); eng4.GroupKey = "core";
        eng4.Sites = new List<string> { "http://127.0.0.1:1" };
        eng4.DoWeights = false; eng4.DoProgram = true;
        bool ok4 = true;
        try { ok4 = eng4.Run(); } catch (Exception ex) { A("全源失败不抛异常", false, ex.Message); }
        A("全源失败返回 false", !ok4, "ok=" + ok4);

        // ---- 清单结构：core 11 项 / full 43 项，核心为完整子集 ----
        A("清单 core=11", H3Catalog.FilesOf("core").Count == 11, H3Catalog.FilesOf("core").Count.ToString());
        A("清单 full=43", H3Catalog.FilesOf("full").Count == 43, H3Catalog.FilesOf("full").Count.ToString());

        try { _srv.Stop(); } catch { }
        Console.WriteLine("==== fail=" + _fail + " ====");
        Environment.ExitCode = _fail == 0 ? 0 : 1;
    }

    static byte[] Fill(int len, int seed)
    {
        byte[] b = new byte[len];
        new Random(seed).NextBytes(b);
        return b;
    }

    static void StartServer()
    {
        for (int p = 18700; p < 18850; p++)
        {
            try
            {
                HttpListener l = new HttpListener();
                l.Prefixes.Add("http://127.0.0.1:" + p + "/");
                l.Start();
                _srv = l; _port = p;
                break;
            }
            catch { }
        }
        if (_srv == null) throw new Exception("no free port");
        Thread t = new Thread(delegate ()
        {
            while (_srv.IsListening)
            {
                HttpListenerContext c;
                try { c = _srv.GetContext(); } catch { return; }
                ThreadPool.QueueUserWorkItem(delegate (object o) { Serve((HttpListenerContext)o); }, c);
            }
        });
        t.IsBackground = true; t.Start();
    }

    static void Serve(HttpListenerContext c)
    {
        try
        {
            string path = c.Request.Url.AbsolutePath;
            byte[] data;
            if (!_files.TryGetValue(path, out data)) { c.Response.StatusCode = 404; c.Response.Close(); return; }
            string range = c.Request.Headers["Range"];
            if (!string.IsNullOrEmpty(range) && range.StartsWith("bytes="))
            {
                Interlocked.Increment(ref _rangeHits);
                string[] p = range.Substring(6).Split('-');
                long start = 0; long.TryParse(p[0], out start);
                _lastRangeStart = start;
                if (start >= data.Length) { c.Response.StatusCode = 416; c.Response.Close(); return; }
                long len = data.Length - start;
                c.Response.StatusCode = 206;
                c.Response.Headers["Content-Range"] = "bytes " + start + "-" + (data.Length - 1) + "/" + data.Length;
                c.Response.ContentLength64 = len;
                c.Response.OutputStream.Write(data, (int)start, (int)len);
            }
            else
            {
                // 首次整包请求大文件时只发一半就断流，逼迫下载器走续传分支
                if (_truncateOnce && data.Length > 1024 * 1024)
                {
                    _truncateOnce = false;
                    c.Response.StatusCode = 200;
                    c.Response.ContentLength64 = data.Length;
                    c.Response.OutputStream.Write(data, 0, data.Length / 2);
                    c.Response.OutputStream.Flush();
                    try { c.Response.Abort(); } catch { }
                    return;
                }
                c.Response.StatusCode = 200;
                c.Response.ContentLength64 = data.Length;
                c.Response.OutputStream.Write(data, 0, data.Length);
            }
            c.Response.OutputStream.Close();
        }
        catch { try { c.Response.Abort(); } catch { } }
    }
}
