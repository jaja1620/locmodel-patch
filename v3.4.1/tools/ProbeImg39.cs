// v3.4.0 图像模型复核探针：输出 moss-image-sft / krea-2 条目的 repo、量化档、依赖、落盘目录与解析出的文件
using System;
using System.Collections.Generic;
using System.IO;
using LocModelDL;

public class ProbeImg39
{
    static void Main(string[] args)
    {
        string exe = args.Length > 0 ? args[0] : @"D:\Users\jiasi\AppData\Local\LocModel\LocModel.exe";
        string models = args.Length > 1 ? args[1] : @"G:\AI-Models";
        LocModelProfile p = LocModelProfile.Get("3.9");
        List<ModelEntry> list = EmbeddedImageCatalog.Build("3.9");
        Console.WriteLine("snapshot count = " + list.Count);
        string log;
        CatalogService.SyncImageCatalogFromExe(list, exe, p, out log);
        Console.WriteLine("--- sync log (tail) ---");
        string[] lines = log.Split('\n');
        int from = Math.Max(0, lines.Length - 40);
        for (int i = from; i < lines.Length; i++) Console.WriteLine(lines[i]);
        Console.WriteLine("total after sync = " + list.Count);
        Console.WriteLine();
        foreach (ModelEntry m in list)
        {
            string key = (m.Id + " " + m.Repo).ToLowerInvariant();
            if (key.IndexOf("moss") < 0 && key.IndexOf("krea") < 0) continue;
            Console.WriteLine("=== " + m.Id + " | name=" + m.Name + " | repo=" + m.Repo);
            Console.WriteLine("    release=" + m.Release);
            Console.WriteLine("    template=" + (m.MainFileTemplate ?? "(null)") + " | tpl2=" + (m.MainFile2Template ?? "(null)"));
            Console.WriteLine("    quants=" + string.Join(",", m.Quants.ToArray()));
            Console.WriteLine("    targetDir=" + m.TargetDir(models));
            Console.WriteLine("    isImageLike=" + m.IsImageLike + " category=" + m.Category + " vision=" + m.Vision);
            for (int i = 0; i < m.Common.Count; i++)
                Console.WriteLine("    dep[" + i + "]=" + m.Common[i].Repo + " :: " + m.Common[i].Path);
            foreach (string q in m.Quants)
            {
                string err;
                List<string> files = CatalogService.ResolveQuantFiles(m.Repo, q, m.MainFileTemplate, out err);
                Console.WriteLine("    [" + q + "] -> " + (files.Count == 0 ? ("EMPTY (" + err + ")") : string.Join(" ; ", files.ToArray())));
            }
            Console.WriteLine();
        }
    }
}
