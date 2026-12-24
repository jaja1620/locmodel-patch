// tools\StrataModelsE2E.cs —— v3.4.0 专项 GUI 冒烟：Strata 专用模型面板
// 编译（不参与 src\*.cs 主程序）：
//   csc /nologo /codepage:65001 /target:exe /out:tools_build\StrataModelsE2E.exe /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Core.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll src\StrataModelsCatalog.cs src\StrataModelsForm.cs src\EnginesEngine.cs src\EnginesCatalog.cs src\LipsyncCatalog.cs tools\StrataModelsE2E.cs
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using LocModelDL;

static class StrataModelsE2E
{
    static int ok = 0, bad = 0;

    static void Check(bool cond, string label)
    {
        if (cond) { ok++; Console.WriteLine("CHECK OK   " + label); }
        else { bad++; Console.WriteLine("CHECK FAIL " + label); }
    }

    static void Walk(Control c, List<Control> acc)
    {
        acc.Add(c);
        foreach (Control k in c.Controls) Walk(k, acc);
    }

    [STAThread]
    static int Main(string[] args)
    {
        string outPng = args.Length > 0 ? args[0] : "evidence\\gui-strata-models.png";
        Console.WriteLine("StrataModelsE2E start");

        // 1) 清单层
        List<StrataModelTier> tiers = StrataModelsCatalog.Tiers();
        Check(tiers.Count == 5, "tiers=5 -> " + tiers.Count);
        int files = 0;
        foreach (StrataModelTier t in tiers) files += t.Files.Count;
        Check(StrataModelsCatalog.FilesOf(null).Count == 25, "dedup files=25 -> " + StrataModelsCatalog.FilesOf(null).Count);
        Check(files == 38, "raw files=38 -> " + files);
        Check(StrataModelsCatalog.BytesOf(null) == 137425942488L, "all bytes=" + StrataModelsCatalog.BytesOf(null));

        // 2) 窗口层
        StrataModelsForm f = null;
        string err = "";
        try
        {
            f = new StrataModelsForm();
            f.Show();
            for (int i = 0; i < 8; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(120); }
        }
        catch (Exception ex) { err = ex.ToString(); }
        Check(err.Length == 0, "ctor+show" + (err.Length > 0 ? " err=" + err : ""));

        if (f != null)
        {
            List<Control> acc = new List<Control>();
            Walk(f, acc);
            int chk = 0, lst = 0, txt = 0;
            foreach (Control c in acc)
            {
                if (c is CheckBox) chk++;
                if (c is ListBox) lst++;
                if (c is TextBox) txt++;
            }
            Check(f.Text.IndexOf("Strata 专用模型") >= 0 && f.Text.IndexOf("3.9") >= 0, "title=[" + f.Text + "]");
            Check(chk >= 6, "checkboxes=" + chk);
            Check(lst == 1, "listboxes=" + lst);
            Check(txt >= 2, "textboxes=" + txt);

            // 默认不勾选任何档位（体积巨大，避免误触）
            int checkedOn = 0;
            foreach (Control c in acc) { CheckBox b = c as CheckBox; if (b != null && b.Checked) checkedOn++; }
            Check(checkedOn == 0, "defaultChecked=" + checkedOn);

            try
            {
                Bitmap bmp = new Bitmap(f.Width, f.Height);
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                string dir = Path.GetDirectoryName(Path.GetFullPath(outPng));
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                bmp.Save(outPng, System.Drawing.Imaging.ImageFormat.Png);
                bmp.Dispose();
                Check(File.Exists(outPng) && new FileInfo(outPng).Length > 10000, "png=" + outPng + " " + new FileInfo(outPng).Length);
            }
            catch (Exception ex) { Check(false, "png err=" + ex.Message); }

            f.Close();
        }

        // 3) 引擎子系统面板
        EnginesForm ef = null;
        err = "";
        try
        {
            ef = new EnginesForm("3.9");
            ef.Show();
            for (int i = 0; i < 6; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(120); }
        }
        catch (Exception ex) { err = ex.ToString(); }
        Check(err.Length == 0, "engines ctor+show" + (err.Length > 0 ? " err=" + err : ""));
        if (ef != null)
        {
            // 触发引擎选择，动态生成组 CheckBox
            List<Control> pre = new List<Control>();
            Walk(ef, pre);
            foreach (Control c in pre) { ComboBox cb = c as ComboBox; if (cb != null && cb.Items.Count >= 2) { cb.SelectedIndex = 0; break; } }
            for (int i = 0; i < 6; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(100); }
            List<Control> eacc = new List<Control>();
            Walk(ef, eacc);
            int echk = 0; bool hasModelsBtn = false;
            foreach (Control c in eacc)
            {
                if (c is CheckBox) echk++;
                Button b = c as Button;
                if (b != null && b.Text != null && b.Text.StartsWith("Strata 专用模型")) hasModelsBtn = true;
            }
            Check(ef.Text.IndexOf("引擎子系统") >= 0, "engines title=[" + ef.Text + "]");
            Check(echk == 11, "engines strata group checkboxes=11 -> " + echk);

            // 切到 magnitude（index 1），组数应为 2
            foreach (Control c in pre) { ComboBox cb = c as ComboBox; if (cb != null && cb.Items.Count >= 2) { cb.SelectedIndex = 1; break; } }
            for (int i = 0; i < 6; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(100); }
            List<Control> macc = new List<Control>();
            Walk(ef, macc);
            int mchk = 0; foreach (Control c in macc) if (c is CheckBox) mchk++;
            Check(mchk == 2, "engines magnitude group checkboxes=2 -> " + mchk);
            Check(hasModelsBtn, "engines has StrataModels button");
            try
            {
                string png2 = outPng.Replace("strata-models", "engines");
                Bitmap bmp2 = new Bitmap(ef.Width, ef.Height);
                ef.DrawToBitmap(bmp2, new Rectangle(0, 0, ef.Width, ef.Height));
                bmp2.Save(png2, System.Drawing.Imaging.ImageFormat.Png);
                bmp2.Dispose();
                Check(File.Exists(png2), "engines png=" + png2);
            }
            catch (Exception ex) { Check(false, "engines png err=" + ex.Message); }
            ef.Close();
        }

        Console.WriteLine(string.Format("RESULT ok={0} bad={1}", ok, bad));
        return bad == 0 ? 0 : 1;
    }
}
