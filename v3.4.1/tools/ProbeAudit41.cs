// v3.4.1 全量审计探针：输出所有图像/视频模型条目的仓库、量化档、依赖、落盘目录与量化档解析结果（JSON）
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LocModelDL;

public class ProbeAudit41
{
    static string Esc(string s)
    {
        if (s == null) return "";
        StringBuilder b = new StringBuilder();
        foreach (char c in s)
        {
            if (c == '"' || c == '\\') { b.Append('\\'); b.Append(c); }
            else if (c == '\n') b.Append("\\n");
            else if (c == '\r') { }
            else if (c == '\t') b.Append(' ');
            else b.Append(c);
        }
        return b.ToString();
    }

    static string Arr(List<string> l)
    {
        StringBuilder b = new StringBuilder("[");
        for (int i = 0; i < l.Count; i++) { if (i > 0) b.Append(","); b.Append("\"").Append(Esc(l[i])).Append("\""); }
        return b.Append("]").ToString();
    }

    public static void Main(string[] args)
    {
        string exe = args.Length > 0 ? args[0] : @"D:\Users\jiasi\AppData\Local\LocModel\LocModel.exe";
        string models = args.Length > 1 ? args[1] : @"G:\AI-Models";
        string outPath = args.Length > 2 ? args[2] : @"evidence\audit-before.json";

        LocModelProfile p = LocModelProfile.Get("3.9");
        List<ModelEntry> list = EmbeddedImageCatalog.Build("3.9");
        string log;
        CatalogService.SyncImageCatalogFromExe(list, exe, p, out log);

        StringBuilder sb = new StringBuilder();
        sb.Append("{\n  \"syncLog\": \"").Append(Esc(log)).Append("\",\n");
        sb.Append("  \"count\": ").Append(list.Count).Append(",\n  \"models\": [\n");
        int n = 0;
        foreach (ModelEntry m in list)
        {
            if (!m.IsImageLike) continue;
            if (n++ > 0) sb.Append(",\n");
            sb.Append("    {\"id\": \"").Append(Esc(m.Id)).Append("\", ");
            sb.Append("\"name\": \"").Append(Esc(m.Name)).Append("\", ");
            sb.Append("\"repo\": \"").Append(Esc(m.Repo)).Append("\", ");
            sb.Append("\"template\": \"").Append(Esc(m.MainFileTemplate)).Append("\", ");
            sb.Append("\"category\": \"").Append(Esc(m.Category)).Append("\", ");
            sb.Append("\"targetDir\": \"").Append(Esc(m.TargetDir(models))).Append("\", ");
            sb.Append("\"quants\": ").Append(Arr(m.Quants)).Append(", ");
            List<string> deps = new List<string>();
            foreach (QuantFile qf in m.Common)
                deps.Add(qf.Repo + "::" + qf.Path + "::" + (qf.TargetRel == null ? "" : qf.TargetRel));
            sb.Append("\"deps\": ").Append(Arr(deps)).Append(", ");
            sb.Append("\"resolved\": {");
            bool first = true;
            foreach (string q in m.Quants)
            {
                string err;
                List<string> files = CatalogService.ResolveQuantFiles(m.Repo, q, m.MainFileTemplate, out err);
                if (!first) sb.Append(", ");
                first = false;
                sb.Append("\"").Append(Esc(q)).Append("\": ").Append(Arr(files));
            }
            sb.Append("}, \"errors\": {");
            first = true;
            foreach (string q in m.Quants)
            {
                string err;
                CatalogService.ResolveQuantFiles(m.Repo, q, m.MainFileTemplate, out err);
                if (string.IsNullOrEmpty(err)) continue;
                if (!first) sb.Append(", ");
                first = false;
                sb.Append("\"").Append(Esc(q)).Append("\": \"").Append(Esc(err)).Append("\"");
            }
            sb.Append("}}");
        }
        sb.Append("\n  ]\n}\n");

        try
        {
            FileInfo fi = new FileInfo(outPath);
            if (fi.Directory != null && !fi.Directory.Exists) fi.Directory.Create();
            File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
            Console.WriteLine("written " + outPath + " models=" + n);
        }
        catch (Exception ex) { Console.WriteLine("write fail: " + ex.Message); }
    }
}
