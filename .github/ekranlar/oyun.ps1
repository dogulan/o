# Gerçek bir Direct3D 11 programı: tam ekrana geçer, her kareyi çizer, kare hızını dosyaya yazar.
param([int]$Screen = 0, [int]$Seconds = 12, [string]$Out)
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -ReferencedAssemblies System.Windows.Forms, System.Windows.Forms.Primitives, System.Drawing.Common, System.Drawing.Primitives, System.ComponentModel.Primitives, System.Runtime.InteropServices, System.Diagnostics.Process @"
using System; using System.Runtime.InteropServices; using System.Windows.Forms;
public static class Oyun {
  [StructLayout(LayoutKind.Sequential)] struct SCD { public int W, H, RN, RD, Fmt, Scan, Scl, SC, SQ, Usage, Count; public IntPtr Wnd; public int Windowed, Effect, Flags; }
  [DllImport("d3d11")] static extern int D3D11CreateDeviceAndSwapChain(IntPtr a, int type, IntPtr sw, int flags, IntPtr lv, int n, int sdk, ref SCD d, out IntPtr sc, out IntPtr dev, out int got, out IntPtr ctx);
  [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr c);
  [DllImport("kernel32")] static extern void Sleep(int ms);
  [DllImport("shell32")] static extern int SHQueryUserNotificationState(out int s);
  delegate int PresentF(IntPtr t, int sync, int f); delegate int GetBufferF(IntPtr t, int i, ref Guid g, out IntPtr o); delegate int SetFsF(IntPtr t, int on, IntPtr o);
  delegate int ResizeF(IntPtr t, int n, int w, int h, int f, int fl); delegate int RtvF(IntPtr t, IntPtr r, IntPtr d, out IntPtr v); delegate void ClearF(IntPtr t, IntPtr v, float[] c);
  static T M<T>(IntPtr o, int i) { return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), i * IntPtr.Size)); }
  public static void Run(int screen, int seconds, string path) {
    SetProcessDpiAwarenessContext((IntPtr)(-4));
    var s = Screen.AllScreens[Math.Min(screen, Screen.AllScreens.Length - 1)].Bounds;
    var f = new Form { Text = "Oyun", FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = s, BackColor = System.Drawing.Color.Black };
    f.Show(); f.Activate();
    var d = new SCD { W = s.Width, H = s.Height, Fmt = 28, SC = 1, Usage = 0x20, Count = 1, Wnd = f.Handle, Windowed = 1 };
    IntPtr sc, dev, ctx; int lv; string drv = "donanım";
    int hr = D3D11CreateDeviceAndSwapChain(IntPtr.Zero, 1, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, ref d, out sc, out dev, out lv, out ctx);
    if (hr < 0) { drv = "WARP (yazılım)"; hr = D3D11CreateDeviceAndSwapChain(IntPtr.Zero, 5, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, ref d, out sc, out dev, out lv, out ctx); }
    if (hr < 0) { System.IO.File.WriteAllText(path, "Direct3D açılamadı 0x" + hr.ToString("X")); return; }
    // Windows özel tam ekrana yalnızca öndeki pencereyi alır: öne gelene dek dene
    int fs = -1; var wait = System.Diagnostics.Stopwatch.StartNew();
    while (wait.Elapsed.TotalSeconds < 6 && (fs = M<SetFsF>(sc, 10)(sc, 1, IntPtr.Zero)) != 0) { Application.DoEvents(); Sleep(100); }
    M<ResizeF>(sc, 13)(sc, 1, s.Width, s.Height, 28, 0);
    var g = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); IntPtr tex, rtv;
    M<GetBufferF>(sc, 9)(sc, 0, ref g, out tex); M<RtvF>(dev, 9)(dev, tex, IntPtr.Zero, out rtv); 
    var bind = Marshal.GetDelegateForFunctionPointer<ClearF>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(ctx), 50 * IntPtr.Size)); var present = M<PresentF>(sc, 8);
    var sw = System.Diagnostics.Stopwatch.StartNew(); int n = 0, bad = 0, state = 0; double worst = 0, last = 0;
    while (sw.Elapsed.TotalSeconds < seconds) {
      var t = sw.Elapsed.TotalSeconds; bind(ctx, rtv, new float[] { (float)(.5 + .5 * Math.Sin(t * 2)), .35f, .2f, 1 });
      if (present(sc, 0, 0) != 0) bad++; n++;
      if (t > 3) worst = Math.Max(worst, t - last); last = t;
      if (n % 50 == 0) Application.DoEvents();
      if (state == 0 && t > 4) SHQueryUserNotificationState(out state);
    }
    System.IO.File.WriteAllText(path, string.Format("{0}; özel tam ekran: {1}; {2:0} kare/sn; en uzun kare {3:0.0} ms; Windows durumu {4} (3 = Direct3D tam ekran); sunulamayan {5}", drv, fs == 0 ? "evet" : "hayır 0x" + fs.ToString("X"), n / sw.Elapsed.TotalSeconds, worst * 1000, state, bad));
    M<SetFsF>(sc, 10)(sc, 0, IntPtr.Zero); f.Close();
  }
}
"@
[Oyun]::Run($Screen, $Seconds, $Out)
