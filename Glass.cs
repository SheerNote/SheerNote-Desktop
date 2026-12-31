using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace SheerNote;

/// <summary>
/// 背景取样。做法：在窗口还没显示的时候（启动、收起后再唤回）直接抓一次桌面，
/// 缓存成一张图，再按窗口位置裁剪 —— 这样拿到的是"你屏幕上真实的样子"，
/// 不再依赖注册表里那个可能已经过期的壁纸文件（换过主题/壁纸、用了幻灯片或动态壁纸都会对不上）。
/// 滤镜链照 style.css：blur(--blur) saturate(180%) brightness(1.06)。
/// </summary>
public /// <summary>
/// 4.1.3：材质规格收口。全套厚度 / 圆角 / 拖动卡配方只在这里定义一次 ——
/// 以前 0x48 写在 UpdateAsPanel 里、拖动卡的 0xF2/0x6C 写在 NoteList.OnRender 里、
/// 圆角散在 26 / 27 两个调用点，下次给"资料库行 hover"加一层又会自己另配一套。
/// 规则来自《记事本交互设计方案-4.1》§7：只补不换，牌面（配方）照旧，只是集中。
/// </summary>
static class GlassSpec
{
    /// <summary>浮层面板要比窗口"厚一档"的同色底，免得浮起来压不住壁纸的亮处。</summary>
    public static byte PanelBoost(Palette p) => p.Dark ? (byte)0x48 : (byte)0x38;

    /// <summary>窗口玻璃：不加厚度（它就是基准）。</summary>
    public const byte WindowBoost = 0;

    public const double PanelRadius = 27;     // 设置面板
    public const double CardRadius = 26;      // 日期滚轮卡片

    // 拖动卡片（被拎起来的那一行）：整色均匀、不磨砂、不贴壁纸。
    // t = 拖动卡片通透度 0~1；卡面不透明度 0 → 0xF2 几乎实心，1 → 0x86 能看见桌面。
    public static byte DragBody(Palette p, double t) => (byte)Math.Round(
        p.Dark ? 0xF2 - 0x6C * t : 0xFA - 0x56 * t);

    /// <summary>拖动卡片的亮边：随通透度一起变亮（拉起来就有"被光照到"的边）。</summary>
    public static byte DragEdge(Palette p, double t) => (byte)Math.Round(
        (p.Dark ? 0x52 : 0x88) + (p.Dark ? 0x76 : 0x60) * t);

    /// <summary>拖动卡片的边宽（比普通行的发丝边粗一点，才看得出"这张在被拖着"）。</summary>
    public const double DragEdgeThickness = 1.4;
}

static class Wallpaper
{
    sealed class Shot
    {
        public BitmapSource Img;
        public System.Drawing.Rectangle Screen;
        public double Factor;
        public string Key;
    }

    static readonly List<Shot> _shots = new();
    static BitmapSource _fallback;
    static string _fallbackKey;

    /// <summary>丢了缓存、重新取到一张不一样的桌面时触发。</summary>
    public static event Action Changed;

    static string _sig;
    static System.Threading.Timer _watch;

    /// <summary>丢掉缓存，下次取样重新抓屏。窗口显示之前调用。</summary>
    public static void Refresh()
    {
        _shots.Clear();
        _fallback = null;
        _fallbackKey = null;
    }

    /// <summary>
    /// 3.3.8：开始盯壁纸。
    /// 3.3.7 之前缓存只在"启动 / 窗口显示"时清一次 —— 挂着运行的时候换桌面壁纸，
    /// 卡面底下贴的还是上一张壁纸（用户看到的就是"原壁纸残留"：一块跟当前桌面
    /// 完全无关的粉色/亮斑）。这里两秒比一次壁纸签名（每块屏的壁纸路径 + 文件改动时间），
    /// 变了就丢缓存并通知所有窗口重画。
    /// </summary>
    public static void StartWatch()
    {
        if (_watch != null) return;
        _sig = Signature();
        _watch = new System.Threading.Timer(_ => Poll(), null, 2000, 2000);
    }

    static void Poll()
    {
        try
        {
            var sig = Signature();
            if (sig == null) return;
            if (_sig == null) { _sig = sig; return; }
            if (sig == _sig) return;
            _sig = sig;

            Refresh();
            Changed?.Invoke();
        }
        catch { }
    }

    /// <summary>当前壁纸的签名：换图、换填充方式、换桌面底色都会变。</summary>
    static string Signature()
    {
        try
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(DesktopColor().ToArgb()).Append('|');
            foreach (var s in System.Windows.Forms.Screen.AllScreens)
            {
                var b = s.Bounds;
                sb.Append(b.X).Append(',').Append(b.Y).Append(',').Append(b.Width).Append(',').Append(b.Height);
                string path = WallpaperPath(b, out int pos);
                sb.Append('=').Append(pos).Append('|').Append(path ?? "");
                if (!string.IsNullOrEmpty(path))
                {
                    try { sb.Append('@').Append(System.IO.File.GetLastWriteTimeUtc(path).Ticks); } catch { }
                }
                sb.Append(';');
            }
            return sb.ToString();
        }
        catch { return null; }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr GetDC(IntPtr hWnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    static extern bool StretchBlt(IntPtr d, int dx, int dy, int dw, int dh, IntPtr s, int sx, int sy, int sw, int sh, int rop);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    static extern int SetStretchBltMode(IntPtr dc, int mode);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr hObject);

    static Shot For(double x, double y)
    {
        System.Drawing.Rectangle scr;
        try
        {
            scr = System.Windows.Forms.Screen.FromPoint(
                new System.Drawing.Point((int)x, (int)y)).Bounds;
        }
        catch { return null; }

        var key = scr.X + "," + scr.Y + "," + scr.Width + "," + scr.Height;
        foreach (var s in _shots) if (s.Key == key) return s;
        var shot = RenderWallpaper(scr, key);
        if (shot != null) _shots.Add(shot);
        return shot;
    }

    /// <summary>
    /// 把「桌面壁纸」按 Windows 的填充方式铺成一张和屏幕等大的图。
    /// 这里不再抓屏幕：抓屏幕会把背后开着的微信、浏览器一起截进来，糊完就成了那些浅色亮斑。
    /// 原版透出来的是桌面背景，所以取样源只取壁纸文件（读不到就退回桌面纯色）。
    /// </summary>
    static Shot RenderWallpaper(System.Drawing.Rectangle scr, string key)
    {
        if (scr.Width <= 0 || scr.Height <= 0) return null;
        try
        {
            double f = Math.Min(1.0, 1900.0 / scr.Width);
            int dw = Math.Max(1, (int)Math.Round(scr.Width * f));
            int dh = Math.Max(1, (int)Math.Round(scr.Height * f));

            string path = WallpaperPath(scr, out int pos);
            System.Drawing.Bitmap src = null;
            if (!string.IsNullOrEmpty(path))
            {
                try { src = new System.Drawing.Bitmap(path); } catch { src = null; }
            }

            using var dst = new System.Drawing.Bitmap(dw, dh, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = System.Drawing.Graphics.FromImage(dst))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.Clear(src == null ? DesktopColor() : System.Drawing.Color.White);
                if (src != null) PaintWallpaper(g, dw, dh, src, pos, f);
            }
            src?.Dispose();

            using var tuned = Tune(dst, 1.8f, 1.06f);
            IntPtr hb = tuned.GetHbitmap();
            BitmapSource bs;
            try
            {
                bs = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                    hb, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                bs.Freeze();
            }
            finally { DeleteObject(hb); }

            return new Shot { Img = bs, Screen = scr, Factor = f, Key = key };
        }
        catch (Exception ex)
        {
            if (Environment.GetEnvironmentVariable("SHEERNOTE_SHOT_DEBUG") == "1")
                try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sheernote_shot.log"), ex.ToString() + Environment.NewLine); } catch { }
            return null;
        }
    }

    /// <summary>pos：0 居中 / 1 平铺 / 2 拉伸 / 3 适应 / 4 填充 / 5 跨屏。</summary>
    static void PaintWallpaper(System.Drawing.Graphics g, int dw, int dh, System.Drawing.Bitmap src, int pos, double f)
    {
        double bw = src.Width * f, bh = src.Height * f;
        switch (pos)
        {
            case 1:   // 平铺
            {
                using var one = new System.Drawing.Bitmap(src,
                    Math.Max(1, (int)Math.Round(bw)), Math.Max(1, (int)Math.Round(bh)));
                for (double y = 0; y < dh; y += one.Height)
                    for (double x = 0; x < dw; x += one.Width)
                        g.DrawImage(one, (float)x, (float)y);
                return;
            }
            case 2:   // 拉伸
                g.DrawImage(src, new System.Drawing.RectangleF(0, 0, dw, dh));
                return;
            case 3:   // 适应：整张塞进去，两侧留桌面底色
            {
                double s = Math.Min(dw / (double)src.Width, dh / (double)src.Height);
                double w = src.Width * s, h = src.Height * s;
                g.DrawImage(src, new System.Drawing.RectangleF((float)((dw - w) / 2), (float)((dh - h) / 2), (float)w, (float)h));
                return;
            }
            case 0:   // 居中：原始大小
                g.DrawImage(src, new System.Drawing.RectangleF((float)((dw - bw) / 2), (float)((dh - bh) / 2), (float)bw, (float)bh));
                return;
            default:  // 4 填充 / 5 跨屏：铺满、裁掉多余
            {
                double s = Math.Max(dw / (double)src.Width, dh / (double)src.Height);
                double w = src.Width * s, h = src.Height * s;
                g.DrawImage(src, new System.Drawing.RectangleF((float)((dw - w) / 2), (float)((dh - h) / 2), (float)w, (float)h));
                return;
            }
        }
    }

    // ---------- 读当前桌面壁纸（优先用系统 API，注册表兜底） ----------

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct RECTI { public int Left, Top, Right, Bottom; }

    [System.Runtime.InteropServices.ComImport,
     System.Runtime.InteropServices.Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"),
     System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper
    {
        void SetWallpaper([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string monitor,
                          [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string path);
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)]
        string GetWallpaper([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string monitor);
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)]
        string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
        void GetMonitorRECT([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string monitor, out RECTI rect);
        void SetBackgroundColor(uint color);
        uint GetBackgroundColor();
        void SetPosition(int pos);
        int GetPosition();
        void Enable(int enable);
        int GetStatus();
    }

    [System.Runtime.InteropServices.ComImport,
     System.Runtime.InteropServices.Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")]
    class DesktopWallpaperCoClass { }

    static string WallpaperPath(System.Drawing.Rectangle screen, out int position)
    {
        position = 4;   // 默认"填充"
        try
        {
            var dw = (IDesktopWallpaper)new DesktopWallpaperCoClass();
            try
            {
                position = dw.GetPosition();
                uint n = dw.GetMonitorDevicePathCount();

                // 每块屏可以各自一张壁纸，所以先按屏幕矩形匹配（GetWallpaper(null) 在多屏下会返回空）
                for (uint i = 0; i < n; i++)
                {
                    var id = dw.GetMonitorDevicePathAt(i);
                    dw.GetMonitorRECT(id, out var rc);
                    if (rc.Left == screen.X && rc.Top == screen.Y &&
                        rc.Right - rc.Left == screen.Width && rc.Bottom - rc.Top == screen.Height)
                    {
                        var p = dw.GetWallpaper(id);
                        if (!string.IsNullOrWhiteSpace(p) && System.IO.File.Exists(p)) return p;
                    }
                }

                // 矩形对不上（个别驱动/缩放下坐标有偏差）：取交集最大的那块屏
                uint best = uint.MaxValue; long bestArea = 0;
                for (uint i = 0; i < n; i++)
                {
                    var id = dw.GetMonitorDevicePathAt(i);
                    dw.GetMonitorRECT(id, out var rc);
                    long iw = Math.Min(rc.Right, screen.Right) - Math.Max(rc.Left, screen.Left);
                    long ih = Math.Min(rc.Bottom, screen.Bottom) - Math.Max(rc.Top, screen.Top);
                    long area = iw > 0 && ih > 0 ? iw * ih : 0;
                    if (area > bestArea) { bestArea = area; best = i; }
                }
                if (best != uint.MaxValue)
                {
                    var p = dw.GetWallpaper(dw.GetMonitorDevicePathAt(best));
                    if (!string.IsNullOrWhiteSpace(p) && System.IO.File.Exists(p)) return p;
                }
            }
            finally { System.Runtime.InteropServices.Marshal.ReleaseComObject(dw); }
        }
        catch { }
        return CurrentPath();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern int GetSysColor(int index);

    static System.Drawing.Color DesktopColor()
    {
        try
        {
            int v = GetSysColor(1);      // COLOR_DESKTOP，字节顺序是 BGR
            return System.Drawing.Color.FromArgb(v & 0xFF, (v >> 8) & 0xFF, (v >> 16) & 0xFF);
        }
        catch { return System.Drawing.Color.FromArgb(0, 0, 0); }
    }

    /// <summary>saturate + brightness，对应 CSS 的 saturate(180%) brightness(1.06)。</summary>
    static System.Drawing.Bitmap Tune(System.Drawing.Bitmap src, float s, float brightness)
    {
        var dst = new System.Drawing.Bitmap(src.Width, src.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = System.Drawing.Graphics.FromImage(dst);
        var ia = new System.Drawing.Imaging.ImageAttributes();
        ia.SetColorMatrix(SaturationMatrix(s, brightness));
        g.DrawImage(src, new System.Drawing.Rectangle(0, 0, dst.Width, dst.Height),
            0, 0, src.Width, src.Height, System.Drawing.GraphicsUnit.Pixel, ia);
        ia.Dispose();
        return dst;
    }

    static System.Drawing.Imaging.ColorMatrix SaturationMatrix(float s, float brightness)
    {
        // 3.3.9：GDI+ 的 ColorMatrix 是"行向量 × 矩阵"的约定 ——
        //   R' = R*m00 + G*m10 + B*m20 + m40
        // 也就是说第 0 行管的是"谁能进 R'"，不是"R 能去哪"。
        // 3.3.7 之前这里按列向量铺的（第 0 行 = R 的三个权重），等于把矩阵转置了：
        // 灰阶还是灰阶，所以一直没被发现；但只要壁纸是暖色（皮肤、暖白高光），
        // 转置后的矩阵会把 G 通道几乎清零 —— 一张奶白的人脸被算成霓虹品红，
        // 玻璃就泛出一层"偏粉红色的映射"（用户 3.3.9 反馈的就是这个）。
        const float lr = 0.2126f, lg = 0.7152f, lb = 0.0722f;
        float sr = (1 - s) * lr, sg = (1 - s) * lg, sb = (1 - s) * lb;
        float b = brightness;
        return new System.Drawing.Imaging.ColorMatrix(new[]
        {
            new[] { (sr + s) * b, sr * b, sr * b, 0f, 0f },
            new[] { sg * b, (sg + s) * b, sg * b, 0f, 0f },
            new[] { sb * b, sb * b, (sb + s) * b, 0f, 0f },
            new[] { 0f, 0f, 0f, 1f, 0f },
            new[] { 0f, 0f, 0f, 0f, 1f },
        });
    }

    // ---------- 抓不到时的兜底：读壁纸文件 ----------

    static string CurrentPath()
    {
        try
        {
            var p = Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Control Panel\Desktop", "WallPaper", "") as string;
            if (!string.IsNullOrWhiteSpace(p) && System.IO.File.Exists(p)) return p;
        }
        catch { }
        var fallback = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Windows\Themes\TranscodedWallpaper");
        return System.IO.File.Exists(fallback) ? fallback : null;
    }

    static BitmapSource FallbackWallpaper()
    {
        var path = CurrentPath();
        if (path == null) return null;
        string key;
        try { key = path + "|" + System.IO.File.GetLastWriteTimeUtc(path).Ticks; }
        catch { return _fallback; }
        if (_fallback != null && key == _fallbackKey) return _fallback;

        try
        {
            using var src = new System.Drawing.Bitmap(path);
            // 3.3.20：这里原来按"宽 2560"封顶。4K 壁纸被缩到 2/3，再按 1.5 倍放大回窗口，
            // 于是模糊半径调到 0，玻璃里也还是"软两三个像素"（用户说的"精度不够"）。
            // 现在改成按**面积**封顶：只要不比 4K 大，就按原分辨率取样，窗口里是 1:1 的像素；
            // 超过 4K 的（5K/6K 屏）才等比缩下来，封顶就是 3840×2160 这一档。
            int w = src.Width, h = src.Height;
            const double MaxPix = 3840.0 * 2160.0;
            double pix = (double)w * h;
            if (pix > MaxPix)
            {
                double k = Math.Sqrt(MaxPix / pix);
                w = Math.Max(1, (int)Math.Round(w * k));
                h = Math.Max(1, (int)Math.Round(h * k));
            }
            using var small = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = System.Drawing.Graphics.FromImage(small))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, new System.Drawing.Rectangle(0, 0, w, h));
            }
            using var tuned = Tune(small, 1.8f, 1.06f);
            IntPtr hb = tuned.GetHbitmap();
            try
            {
                var bs = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                    hb, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                bs.Freeze();
                _fallback = bs;
                _fallbackKey = key;
            }
            finally { DeleteObject(hb); }
        }
        catch { }
        return _fallback;
    }

    /// <summary>把窗口的设备像素矩形换算成取样图上的矩形（Viewbox）。</summary>
    public static Rect ToImageRect(Rect device, out BitmapSource img)
    {
        // 3.3.2：这里以前先抓屏幕（CopyFromScreen）。抓到的屏幕里就有我们自己这扇窗 ——
        // 玻璃把"自己的日历"糊一遍又画回去，于是面板里浮出一层错位的白字、卡面东一块西一块泛白，
        // 也就是"色彩不均匀泛白"的真正来源。现在整窗和面板都只取壁纸文件本身：
        // 它才是"桌面背景"的真值，跟窗口自己画了什么完全无关。

        // 兜底：壁纸文件按"每块屏各自填满"换算
        img = FallbackWallpaper();
        if (img == null) return Rect.Empty;

        System.Drawing.Rectangle scr;
        try
        {
            scr = System.Windows.Forms.Screen.FromPoint(
                new System.Drawing.Point((int)device.X + 2, (int)device.Y + 2)).Bounds;
        }
        catch { return Rect.Empty; }
        if (scr.Width <= 0 || scr.Height <= 0) return Rect.Empty;

        double s = Math.Max(scr.Width / (double)img.PixelWidth, scr.Height / (double)img.PixelHeight);
        double destW = img.PixelWidth * s, destH = img.PixelHeight * s;
        double offX = scr.X + (scr.Width - destW) / 2;
        double offY = scr.Y + (scr.Height - destH) / 2;

        return new Rect(
            (device.X - offX) / s,
            (device.Y - offY) / s,
            device.Width / s,
            device.Height / s);
    }

    /// <summary>某块壁纸裁片的平均亮度（0 黑 / 1 白）。拖起来的卡片透出壁纸时，用它判断字要不要翻白。</summary>
    public static double LumaOf(Rect crop, BitmapSource img)
    {
        if (img == null || crop.IsEmpty || crop.Width < 1 || crop.Height < 1) return 0.5;
        try
        {
            int w = Math.Max(1, Math.Min(8, (int)crop.Width));
            int h = Math.Max(1, Math.Min(4, (int)crop.Height));
            int x = (int)(crop.X + crop.Width * 0.35);
            int y = (int)(crop.Y + crop.Height * 0.35);
            x = Math.Max(0, Math.Min(x, img.PixelWidth - w));
            y = Math.Max(0, Math.Min(y, img.PixelHeight - h));
            var conv = img.Format == PixelFormats.Bgra32 || img.Format == PixelFormats.Bgr32
                ? img
                : new FormatConvertedBitmap(img, PixelFormats.Bgra32, null, 0);
            var px = new byte[w * h * 4];
            conv.CopyPixels(new Int32Rect(x, y, w, h), px, w * 4, 0);
            double sum = 0;
            for (int i = 0; i + 3 < px.Length; i += 4)
                sum += 0.114 * px[i] + 0.587 * px[i + 1] + 0.299 * px[i + 2];
            return sum / (w * h) / 255.0;
        }
        catch { return 0.5; }
    }

    /// <summary>
    /// 某块壁纸裁片的平均色（3.3.5）：拖起来的卡片用它当"桌面透上来的那一层颜色"。
    /// 用一块均色而不是把壁纸贴进卡片 —— 贴图在卡片上是东一块西一块的（用户看到的"色彩不均匀"）。
    /// </summary>
    public static Color AverageColor(Rect crop, BitmapSource img, Color fallback)
    {
        if (img == null || crop.IsEmpty || crop.Width < 1 || crop.Height < 1) return fallback;
        try
        {
            int w = Math.Max(1, Math.Min(12, (int)crop.Width));
            int h = Math.Max(1, Math.Min(8, (int)crop.Height));
            int x = (int)crop.X;
            int y = (int)crop.Y;
            x = Math.Max(0, Math.Min(x, img.PixelWidth - w));
            y = Math.Max(0, Math.Min(y, img.PixelHeight - h));
            if (x < 0 || y < 0) return fallback;
            var conv = img.Format == PixelFormats.Bgra32 || img.Format == PixelFormats.Bgr32
                ? img
                : new FormatConvertedBitmap(img, PixelFormats.Bgra32, null, 0);
            var px = new byte[w * h * 4];
            conv.CopyPixels(new Int32Rect(x, y, w, h), px, w * 4, 0);
            double r = 0, g = 0, b = 0;
            for (int i = 0; i + 3 < px.Length; i += 4)
            {
                b += px[i]; g += px[i + 1]; r += px[i + 2];
            }
            int n = w * h;
            return Color.FromRgb((byte)Math.Round(r / n), (byte)Math.Round(g / n), (byte)Math.Round(b / n));
        }
        catch { return fallback; }
    }

    public static Rect DeviceRectOf(FrameworkElement element)
    {
        if (element == null || !element.IsVisible || element.ActualWidth <= 0) return Rect.Empty;
        try
        {
            double scale = VisualTreeHelper.GetDpi(element).DpiScaleX;
            var origin = element.PointToScreen(new Point(0, 0));
            return new Rect(origin.X, origin.Y, element.ActualWidth * scale, element.ActualHeight * scale);
        }
        catch { return Rect.Empty; }
    }
}

/// <summary>玻璃层：磨砂壁纸 + 底色 + 顶部光晕。整块被圆角裁切。</summary>
public sealed class GlassSurface : Grid
{
    readonly Rectangle _img = new();
    readonly Rectangle _acrylic = new();
    readonly Rectangle _tint = new();
    readonly Rectangle _accent = new();  // 任意色：一块纯色淡洗，叠在色洗之上（最上面那层颜色）
    readonly Rectangle _wash = new();    // 环境色洗：上冷蓝、下淡紫（浅）/ 墨蓝到紫黑（深），让玻璃透出概念图那种色，而不是一片白/一片黑
    readonly Rectangle _glint = new();
    readonly Rectangle _grain = new();   // 极淡的磨砂颗粒：玻璃之所以不像"一层塑料膜"，靠的就是这一点点不干净
    readonly Border _edge = new();
    readonly Border _edge2 = new();   // 内侧那道薄暗边：给玻璃一点"厚度"，四周同样均匀
    readonly Border _frame = new();   // 最外圈虹彩描边：一头青、中间白、一头淡紫
    readonly Rectangle _bloomA = new();   // 左上角那团冷白环境光
    readonly Rectangle _bloomB = new();   // 右下角那团淡紫环境光
    readonly Rectangle _topLine;
    ImageBrush _brush;
    RadialGradientBrush _glintBrush;
    double _imgPad;        // 壁纸层为了模糊外溢留的余量（0 档就是 0）：缩放时按它重排 _img
    Color _acrPlate;       // 亚克力板色（跟随重算桌面明暗图时要复用）
    double _acrStep;       // >0 = 当前是"透"档亚克力（要跟位置）；-1/0 = 不跟
    Rect _acrDev;          // 上一次算明暗图用的窗口矩形（按它节流）
    bool _frozen;

    /// <summary>
    /// 3.4.1：拖动 / 拉窗口期间把玻璃"冻住"。
    /// 之前每一帧位置变化都会走一遍完整重绘（重算壁纸裁切 + 逐像素重算明暗图 + 换一堆刷子），
    /// 在 225% 缩放、1700×2600 物理像素的窗上就是十几毫秒一帧 —— 用户看到的是掉帧和拖影。
    /// 冻结时只把壁纸那层收起来（窗口只显示板子本身），松手后一次性重画。
    /// </summary>
    public void Freeze()
    {
        if (_frozen) return;
        _frozen = true;
        _img.Visibility = Visibility.Collapsed;
    }

    public void Thaw() => _frozen = false;

    public bool Frozen => _frozen;

    /// <summary>
    /// 3.4.4：拖动 / 拉窗口期间"只让壁纸跟着走" —— 不重建任何画刷、不动底色/边光/模糊。
    ///
    /// 拖动时整块重算一次玻璃要重建几十支画刷（十几毫秒一帧），3.4.1 于是改成"位置挪够 6 DIP 才重算"。
    /// 但壁纸裁切也是跟着那一次重算走的，结果就是：窗口在屏幕上连续滑动，窗里的壁纸却停在原地，
    /// 每 6 DIP 才追一次 —— 看起来正是"最底层拖过的东西有拖影"＋"面板有微弱弹动感"。
    /// 现在每帧只改跟位置/尺寸有关的三样：壁纸层宽高、取样窗 Viewbox；颜色一律不动，所以不会掉帧。
    /// 换屏 / 换壁纸 / 亚克力色板（Fill 不是原壁纸）时直接返回，交给完整重画；松手后再收尾重画一次。
    /// </summary>
    public void FollowPosition(FrameworkElement host)
        => FollowRect(Wallpaper.DeviceRectOf(host));

    /// <summary>
    /// 3.4.5：拖动 / 拉窗口时"跟位置"的唯一入口 —— 直接给窗口当前的**设备像素矩形**。
    ///
    /// 为什么不自己去找位置：拖动时窗口是用 SetWindowPos 挪的（物理像素），
    /// WPF 里的 Left/Top（以及 PointToScreen）要晚一帧才跟上，
    /// 于是"用 PointToScreen 取位置"永远慢一步 —— 快拖时窗里那块壁纸会整块跟着窗走。
    /// 拖动/缩放的循环里本来就知道目标矩形，直接传进来就没有这个时差。
    ///
    /// 液态玻璃：只改取样窗 Viewbox（一次属性赋值）；亚克力色板：桌面明暗图是一张现算的位图，
    /// 只能重算，按 12 物理像素的粒度节流（那块图糊得很，看不出格子）。
    /// </summary>
    public void FollowRect(Rect device)
    {
        if (_frozen || device.IsEmpty) return;

        if (_acrStep > 0)
        {
            bool moved = Math.Abs(device.X - _acrDev.X) >= 12 || Math.Abs(device.Y - _acrDev.Y) >= 12
                         || Math.Abs(device.Width - _acrDev.Width) >= 1 || Math.Abs(device.Height - _acrDev.Height) >= 1;
            if (!moved) return;
            PaintAcrylicTint(device, _acrPlate, _acrStep);
            return;
        }

        if (_img.Visibility != Visibility.Visible) return;
        if (_img.Fill is not ImageBrush b || b.ViewboxUnits != BrushMappingMode.Absolute) return;
        var crop = Wallpaper.ToImageRect(device, out BitmapSource wp);
        if (crop.IsEmpty || wp == null) return;
        // 换了屏 / 换了壁纸：取样图已经不是同一张，交给完整刷新
        if (!ReferenceEquals(b.ImageSource, wp)) return;
        b.Viewbox = crop;

        // 拉窗口时尺寸变了：壁纸层要跟着长，否则新露出来的那截没有壁纸
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        _img.Width = w + _imgPad * 2;
        _img.Height = h + _imgPad * 2;
        _img.Margin = new Thickness(-_imgPad);
    }

    public GlassSurface()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;

        _img.HorizontalAlignment = HorizontalAlignment.Left;
        _img.VerticalAlignment = VerticalAlignment.Top;
        _img.IsHitTestVisible = false;
        // 3.4.1：壁纸/明暗图是"降采样再放大"，必须走高画质重采样，
        // 否则每个采样块的四个角都是硬切的（玻璃拉透时那道锯齿就是这么来的）。
        RenderOptions.SetBitmapScalingMode(_img, BitmapScalingMode.HighQuality);

        _tint.Stretch = Stretch.Fill;
        _accent.Stretch = Stretch.Fill;
        _accent.IsHitTestVisible = false;
        _accent.Visibility = Visibility.Collapsed;
        _wash.Stretch = Stretch.Fill;
        _wash.IsHitTestVisible = false;

        _grain.Stretch = Stretch.Fill;
        _grain.IsHitTestVisible = false;
        _grain.Fill = GrainBrush();
        _grain.Opacity = .20;

        _glint.Stretch = Stretch.Fill;
        _glint.Opacity = 0;
        _glintBrush = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.RelativeToBoundingBox,
            Center = new Point(.12, 0),
            GradientOrigin = new Point(.12, 0),
            RadiusX = .4,
            RadiusY = .25,
        };
        _glintBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x30, 255, 255, 255), 0));
        _glintBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
        _glint.Fill = _glintBrush;

        _edge.BorderThickness = new Thickness(1);
        _edge.CornerRadius = new CornerRadius(22);
        _edge.IsHitTestVisible = false;
        _edge.Opacity = .9;

        // 液态玻璃的"光在玻璃里折了一下"：外圈一条清晰亮边，里圈一圈柔光向内散开。
        // 两个圈都是闭合的、四周同一个值，所以顶边和底边依旧一模一样。
        // 3.3.2：里圈这道柔光收成 1.2px / blur 3 / 淡一档 —— 之前 1.6px + blur 7 会在卡面四边
        // 铺出一圈 10px 宽的白雾，用户看成了"底层页面有的部分泛白"。厚度靠这条细边就够了。
        _edge2.BorderThickness = new Thickness(1.2);
        _edge2.CornerRadius = new CornerRadius(21);
        _edge2.IsHitTestVisible = false;
        _edge2.Opacity = 1;
        _edge2.Effect = new BlurEffect
        {
            Radius = 3,
            KernelType = KernelType.Gaussian,
            RenderingBias = RenderingBias.Performance,
        };

        // 原版 article 的 inset 0 1px 0 #ffffff59。1px 描边在 225% 缩放下会被抖成一条彩色虚线，
        // 所以这里改成 8px 高的白到透明渐变，效果一样但不会有锯齿/彩边。
        _topLine = new Rectangle
        {
            Height = 8,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
            Fill = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0x3A, 255, 255, 255), 0),
                    new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 1),
                },
            },
        };

        // 环境光：玻璃背后那层壁纸被糊开后，亮的地方往左上散、紫的地方往右下散。
        _bloomA.Stretch = Stretch.Fill;
        _bloomA.IsHitTestVisible = false;
        _bloomB.Stretch = Stretch.Fill;
        _bloomB.IsHitTestVisible = false;

        _frame.BorderThickness = new Thickness(1.5);
        _frame.CornerRadius = new CornerRadius(26);
        _frame.IsHitTestVisible = false;

        // 3.3.1：磨砂颗粒、两团环境光斑、外圈彩光全部下线。
        // 用户要的是"一块干净的玻璃"：卡面不能有噪点（他说不要磨砂），
        // 也不能有东一块西一块的泛白（那是两团 bloom 铺出来的），外圈更不能多一层光晕。
        // 留着的只有：壁纸 → 底色 → 色洗 → 边光 → 虹彩细边。
        Children.Add(_img);
        Children.Add(_acrylic);
        Children.Add(_tint);
        Children.Add(_wash);
        Children.Add(_accent);
        Children.Add(_topLine);
        Children.Add(_glint);
        Children.Add(_edge2);
        Children.Add(_edge);
        Children.Add(_frame);
    }

    /// <summary>
    /// 深色玻璃那层"墨蓝靛"的浓度：越不透越厚（0x96），拉到最透也有 0x6A。
    /// 没有这一层，桌面壁纸的品红/橙会整块透上来，深色卡面就变成紫红（3.2 第一版就是这样，
    /// 概念图方向二的深色是"墨蓝里透一点蓝紫光"，不是"透壁纸"）。
    /// </summary>
    static byte DarkWash(double t) => (byte)Math.Round(0x42 + 0x1A * (1 - Math.Clamp(t, 0, 1)));

    /// <summary>
    /// 3.3.18：深色玻璃的"收尾系数"。
    /// 0.80 以下恒为 1（低/中通透度和以前完全一样），0.80→1.00 用 smoothstep 收到 0，
    /// 于是 100% 时底色三层全归零、窗口只剩磨砂壁纸和一圈白边 —— 真正透。
    /// 用曲线而不是直接砍掉，是因为滑块拖到最后一段要"越拉越快变透"，
    /// 突然归零会像卡了一下。
    /// </summary>
    static double ClearTail(double t)
    {
        double s = Math.Clamp((1 - t) / 0.20, 0, 1);
        return s * s * (3 - 2 * s);
    }

    /// <summary>3.3.19：窗口外圈那团彩光也要跟着收尾（它在卡片后面，卡片一透就整块透上来）。</summary>
    public static double ClearOf(double alphaPercent) => ClearTail(Math.Clamp(alphaPercent / 100.0, 0, 1));


    public void SetRadius(double r)
    {
        _edge.CornerRadius = new CornerRadius(r);
        _edge2.CornerRadius = new CornerRadius(Math.Max(0, r - 1));
        _frame.CornerRadius = new CornerRadius(r);
    }

    /// <summary>
    /// 玻璃最外圈那条亮边的画刷。窗口层要在裁剪区外面再描一道同样的边
    /// （裁剪是用几何剪裁做的，边缘不带抗锯齿，会留下台阶状的像素），
    /// 那道边必须跟里面这条同色，两条接在一起才是一条边。
    /// </summary>
    public Brush EdgeBrush => _edge.BorderBrush;

    /// <summary>
    /// 一张 64×64 的噪点，平铺在玻璃里当磨砂颗粒。透明度极低（几个百分点），
    /// 只在"看着像不像一块材料"这一层起作用；不想要时把 _grain.Opacity 设 0 即可。
    /// </summary>
    static Brush GrainBrush()
    {
        const int N = 64;
        var px = new byte[N * N * 4];
        var rnd = new Random(20261224);
        for (int i = 0; i < N * N; i++)
        {
            byte v = (byte)(rnd.Next(128, 255));
            px[i * 4 + 0] = v;          // B
            px[i * 4 + 1] = v;          // G
            px[i * 4 + 2] = v;          // R
            px[i * 4 + 3] = (byte)(rnd.Next(0, 46));   // A：颗粒自己带的浓淡
        }
        var bmp = BitmapSource.Create(N, N, 96, 96, PixelFormats.Bgra32, null, px, N * 4);
        bmp.Freeze();
        var br = new ImageBrush(bmp)
        {
            TileMode = TileMode.Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, N, N),
            Stretch = Stretch.None,
        };
        br.Freeze();
        return br;
    }

    /// <summary>
    /// 3.3.15：亚克力板材。和液态玻璃是**两套东西** ——
    /// 这块板的底色是实心的（alpha 255），桌面不参与合成，所以"换壁纸之后板子上残留
    /// 一块旧壁纸的亮斑 / 偏粉"这类问题在这一套里根本不可能发生。
    ///
    /// 板子要像"亚克力"而不是"一块纯色塑料"，靠的是三样（全都是均匀的一圈，不带渐变）：
    /// 外圈 1px 亮边、内圈 1px 柔光、最外一道很淡的收边。
    /// 不做竖向渐变、不做角落光斑：那些在浅色板上会被看成"色差"（3.3.11 的教训）。
    /// </summary>
    void PaintAcrylic(FrameworkElement host, Palette p, double plateAlphaPercent, bool panel)
    {
        var bc = Palette.AcrylicBase(Palette.AccentName);

        // 3.3.16：亚克力的"通透度"是阶梯式的（0/25/50/75/100），0 档 = 实心底色。
        // 之前这一层写死 alpha 255，滑块被压灰锁住 —— 用户要的是"板子也可以透一点"，
        // 但不要玻璃那种连续的薄：所以按档位换算成 255 → 95 的上色浓度，
        // 桌面透上来的是**磨砂过的**桌面（下面 _img 那道 blur），不是生壁纸。
        double step = Palette.SnapAcrylic(plateAlphaPercent);
        byte plateAlpha = panel
            ? (byte)255                                  // 面板永远实心：透出日历就是脏板
            : (byte)Math.Round(255 - 1.00 * step);       // 255 / 230 / 205 / 180 / 155
        // 面板浮在窗口上，要"比窗口亮一点点"才浮得起来（同一个色相，只是更浅一档）
        double k = panel ? 0.05 + 0.03 * (1 - step / 100.0) : 0;
        var c = k > 0 ? Palette.Mix(bc, Color.FromRgb(255, 255, 255), k) : bc;

        _acrylic.Fill = new SolidColorBrush(Color.FromArgb(plateAlpha, c.R, c.G, c.B));
        _tint.Fill = Brushes.Transparent;
        _wash.Fill = Brushes.Transparent;
        _wash.Opacity = 0;
        _accent.Visibility = Visibility.Collapsed;

        // 桌面这一层：0 档完全不参与（就是 3.3.15 那块实心板）；
        // 越往"透"走，桌面的**明暗**越明显 —— 注意这里不是把生壁纸贴在板子底下。
        // 生壁纸直接透上来会把颜色拽走：红板压在青壁纸上变成灰、压在奶油白上变成粉，
        // 就是用户之前反复否掉的"色彩映射不对"。亚克力真正该透的是桌面的光，
        // 所以先把那块壁纸按"板子色相 × 桌面亮度"重算成一张同色的明暗图（TintCrop），
        // 色相永远是板子自己的，桌面只负责给明暗。
        double t = step / 100.0;
        _acrPlate = bc;
        _acrStep = panel ? -1 : step;      // 面板永远实心，不参与"跟位置"
        _acrDev = Rect.Empty;
        if (!panel && step > 0)
        {
            PaintAcrylicTint(Wallpaper.DeviceRectOf(host), bc, step);
        }
        else _img.Visibility = Visibility.Collapsed;

        // 外圈亮边：深色板上是"切出来的一道白边"，亮板上要收一档（白边在白板上看不见）
        _edge.BorderBrush = new SolidColorBrush(Color.FromArgb(
            (byte)Math.Round((p.Dark ? 0x6A : 0x58) + (p.Dark ? 0x1E : 0x14) * t), 255, 255, 255));
        _edge2.BorderBrush = new SolidColorBrush(Color.FromArgb(p.Dark ? (byte)0x22 : (byte)0x18, 255, 255, 255));
        // 最外那道收边：亚克力不需要虹彩（彩边压在彩色板上就是一圈色差）
        _frame.BorderBrush = new SolidColorBrush(p.Dark
            ? Color.FromArgb(0x26, 255, 255, 255)
            : Color.FromArgb(0x1E, 0x1B, 0x31, 0x57));
        _topLine.Opacity = 0;
        _glint.Opacity = 0;
    }

    /// <summary>
    /// 3.4.5：亚克力板底下那张"桌面明暗图"——按给定窗口矩形现算一张。
    /// 它是位图（不是能挪的取样窗），所以拖动时只能重算；这也是 3.4.4 那一版
    /// "整块桌面背景跟着窗走"的原因：当时拖动期间只跟液态玻璃，亚克力这张图被冻住了。
    /// </summary>
    void PaintAcrylicTint(Rect rect, Color bc, double step)
    {
        Rect crop = Rect.Empty;
        BitmapSource wp = null;
        if (!rect.IsEmpty) crop = Wallpaper.ToImageRect(rect, out wp);
        var tinted = TintCrop(wp, crop, bc, step);
        if (tinted == null) { _img.Visibility = Visibility.Collapsed; return; }
        _img.Fill = new ImageBrush(tinted) { Stretch = Stretch.Fill };
        _img.Width = ActualWidth;
        _img.Height = ActualHeight;
        _img.Margin = new Thickness(0);
        _img.Opacity = 1;
        _img.Visibility = Visibility.Visible;
        _img.Effect = null;   // 已经是 384px 的粗采样，天然就是磨砂的
        _acrDev = rect;
    }

    /// <summary>
    /// 3.3.16：把窗口脚下那块壁纸重算成"板子色相的明暗图"。
    ///
    /// 为什么不是直接透壁纸：生壁纸带自己的颜色，压在有色的板子底下就是串色 ——
    /// 红板 + 青壁纸 = 灰，红板 + 奶油白壁纸 = 脏粉。这里只取壁纸的**亮度** L，
    /// 用它给板色乘一个 1 ± 0.8×档位 的系数：白桌面 → 板子亮一档，黑桌面 → 暗一档，
    /// 色相永远是板子自己的。采样只有 ~96px 宽，放大回来就是磨砂效果（不再另挂 BlurEffect）。
    /// </summary>
    static BitmapSource TintCrop(BitmapSource wp, Rect crop, Color plate, double step)
    {
        if (wp == null || crop.IsEmpty || crop.Width < 2 || crop.Height < 2) return null;
        try
        {
            // 3.4.1：采样宽度 96 → 384。
            // 96 宽铺到 340 DIP 的窗上是 3.5 倍、铺到 225% 缩放的屏上是 8 倍放大，
            // 放大后的每个采样块有十几个物理像素 —— 玻璃拉透时壁纸的高光边就是一级级的台阶
            // （用户截图里那道"锯齿"）。384 宽只剩 1~2 倍，块状感消失，成本每帧几毫秒级。
            double k = Math.Min(1, 384.0 / crop.Width);
            var tb = new TransformedBitmap(wp, new ScaleTransform(k, k));
            int cx = (int)Math.Round(crop.X * k);
            int cy = (int)Math.Round(crop.Y * k);
            int cw = Math.Max(2, (int)Math.Round(crop.Width * k));
            int ch = Math.Max(2, (int)Math.Round(crop.Height * k));
            cx = Math.Max(0, Math.Min(cx, tb.PixelWidth - 2));
            cy = Math.Max(0, Math.Min(cy, tb.PixelHeight - 2));
            cw = Math.Min(cw, tb.PixelWidth - cx);
            ch = Math.Min(ch, tb.PixelHeight - cy);
            if (cw < 2 || ch < 2) return null;

            BitmapSource conv = tb.Format == PixelFormats.Bgra32 || tb.Format == PixelFormats.Bgr32
                ? tb
                : new FormatConvertedBitmap(tb, PixelFormats.Bgra32, null, 0);
            var px = new byte[cw * ch * 4];
            conv.CopyPixels(new Int32Rect(cx, cy, cw, ch), px, cw * 4, 0);

            double amp = 0.9 * Math.Clamp(step / 100.0, 0, 1);
            // 桌面的颜色只借一点点（最多 32%）：借多了板子就被拽成别的颜色，
            // 借这一点刚好让人认出"底下是浅色还是深色桌面"，色相还在板子这边。
            double bleed = 0.32 * Math.Clamp(step / 100.0, 0, 1);
            for (int i = 0; i + 3 < px.Length; i += 4)
            {
                double l = (0.114 * px[i] + 0.587 * px[i + 1] + 0.299 * px[i + 2]) / 255.0;
                // 提亮/压暗都要封顶：一块深红色的板子遇到纯白桌面时，
                // 不封顶会被抬成三文鱼粉（就是"偏粉"的来源），封在 1.25 倍以内还是红。
                double f = Math.Clamp(1.0 + amp * (l - 0.5), 0.60, 1.25);
                double br = plate.R * f, bg = plate.G * f, bb = plate.B * f;
                px[i] = Cl(bb * (1 - bleed) + px[i] * bleed);
                px[i + 1] = Cl(bg * (1 - bleed) + px[i + 1] * bleed);
                px[i + 2] = Cl(br * (1 - bleed) + px[i + 2] * bleed);
                px[i + 3] = 255;
            }
            // 3.4.1：再来一遍 3×3 的轻平滑。放大倍率降下来之后剩下的那点硬边，
            // 用这一遍揉掉 —— 玻璃底下要的是"桌面的明暗"，不是壁纸的细节。
            Blur3(px, cw, ch);
            var bs = BitmapSource.Create(cw, ch, 96, 96, PixelFormats.Bgra32, null, px, cw * 4);
            bs.Freeze();
            return bs;
        }
        catch { return null; }
    }

    /// <summary>就地做一遍 3×3 平均（边缘不动），用来抹掉降采样后残留的块状台阶。</summary>
    static void Blur3(byte[] px, int w, int h)
    {
        if (w < 3 || h < 3) return;
        var copy = (byte[])px.Clone();
        for (int y = 1; y < h - 1; y++)
        {
            for (int x = 1; x < w - 1; x++)
            {
                int i = (y * w + x) * 4;
                for (int c = 0; c < 3; c++)
                {
                    int s = copy[i + c - 4 * w - 4] + copy[i + c - 4 * w] + copy[i + c - 4 * w + 4]
                          + copy[i + c - 4] + copy[i + c] + copy[i + c + 4]
                          + copy[i + c + 4 * w - 4] + copy[i + c + 4 * w] + copy[i + c + 4 * w + 4];
                    px[i + c] = (byte)(s / 9);
                }
            }
        }
    }

    static byte Cl(double v) => (byte)Math.Max(0, Math.Min(255, Math.Round(v)));

    public void SetGlint(Point p, bool on)
    {
        if (!on) { _glint.Opacity = 0; return; }
        double w = Math.Max(1, ActualWidth), h = Math.Max(1, ActualHeight);
        _glintBrush.Center = new Point(p.X / w, 0);
        _glintBrush.GradientOrigin = new Point(p.X / w, 0);
        _glint.Opacity = 1;
    }

    /// <summary>
    /// 浮在窗口里的玻璃（设置面板 / 日期卡片用）。
    ///
    /// 4.0.5：不再单独画一块实心板。之前面板是一块 100% 不透明的近黑/奶白板，
    /// 跟面板透明度没关系、也跟主题材质没关系 —— 用户把面板透明度拉到 68% 时，
    /// 窗口是透壁纸的玻璃，面板却是一块死黑的板，"像换了种材质"。
    /// 现在面板和窗口共用同一条 PaintGlass：同一壁纸取样、同一底色、同一边光/环境光，
    /// 只在窗口那层底上多加一层同色"厚度"（boost），读起来是"同一块玻璃厚了一档"。
    /// 面板透明度滑块仍然生效：0% 是几乎不透的实卡，100% 是能看见磨砂壁纸的薄玻璃。
    /// 因为取样的是桌面壁纸（不是面板底下的日期），面板再透也不会透出日历数字。
    /// </summary>
    public void UpdateAsPanel(FrameworkElement host, Palette p, double windowAlphaPercent, double blur,
                              double panelAlphaPercent, double radius)
    {
        if (_frozen) return;
        SetRadius(radius);
        if (Palette.Acrylic)
        {
            PaintAcrylic(host, p, panelAlphaPercent, true);
            return;
        }
        // 深色玻璃 100% 有"收到全透明"的收尾（ClearTail），面板不能吃这一段，
        // 否则面板会连壁纸都不取样、直接透出日历；所以面板走 clear=1 的另一支。
        // 4.0.5：面板要比窗口"厚一档"（否则浮不起来、字也压不住壁纸的亮处），
        // 但这层厚度只加在同色底上，材质配方和窗口完全一致。
        PaintGlass(host, p, panelAlphaPercent, blur, GlassSpec.PanelBoost(p), true);
    }

    public void Update(FrameworkElement host, Palette p, double alphaPercent, double blur, double radius)
    {
        if (_frozen) return;
        SetRadius(radius);

        // 3.3.15：亚克力色板整套走另一条路 —— 实心底色 + 阶梯通透度，桌面只在"透"档参与。
        if (Palette.Acrylic)
        {
            PaintAcrylic(host, p, Palette.AcrylicAlpha, false);
            return;
        }
        PaintGlass(host, p, alphaPercent, blur, 0, false);
    }

    /// <summary>
    /// 液态玻璃的公共画法：窗口和浮层面板共用这一支，只是面板多一层"厚度"（boost）。
    /// 这样两块东西的壁纸取样、底色、边光、环境光都出自同一套公式 —— 拖面板透明度时，
    /// 面板才会跟着主题一起变，而不是变成一块和窗口不像的实心板。
    /// </summary>
    void PaintGlass(FrameworkElement host, Palette p, double alphaPercent, double blur, double boost, bool panel)
    {
        _acrStep = -1;      // 液态玻璃：走取样窗快路径，不走亚克力的"明暗图重算"

        // 第一层：Windows 亚克力自带的奶白底。
        // 3.3.5：通透度必须在整段上都有变化 —— 用户反馈"深色下拖滑块什么都看不出来"，
        // 原因是以前只在 83% 以上才动一点点，下面 80% 的路程全是同一个样子。
        // 现在 0 = 一块实心玻璃（几乎白/墨到底），100 = 很薄的一层，桌面颜色明显透上来。
        double t = Math.Clamp(alphaPercent / 100.0, 0, 1);

        // 3.3.18：深色玻璃拉到 100% 时"就是透明的"。
        // 原来底下三层各留了一点残余，叠起来就是用户说的"100% 背景还有一层偏蓝"：
        //   ① 亚克力奶底 acrylicAlpha：224 → 48（100% 时还有 19% 的墨蓝 #0E1530）
        //   ② 卡片底色 DarkWash(t)：恒有 0x42（26% 的 #0A1028，几乎不随通透度变）
        //   ③ 环境色洗 #1C2C66 @0x20 → 100% 时 12.5% 的蓝
        // 这里给最后 20 个点做一段平滑收尾（80% 以下一点不动，观感保持原样）：
        // 90% 剩一半、95% 剩 16%、100% 归零 —— 只剩磨砂壁纸和那圈白边。
        double clear = panel ? 1 : (p.Dark ? ClearTail(t) : 1);

        byte acrylicAlpha = p.Dark
            ? (byte)Math.Round((0xE0 - 0xB0 * t) * clear)     // 224 → 48 →（收尾后）0
            : (byte)Math.Round(0xF8 - 0x3A * t);    // 248 → 190
        // 浅色玻璃有个"白度下限"：一块白玻璃贴在深色壁纸上，也不该被吃成灰紫。
        if (!p.Dark) acrylicAlpha = Math.Max(acrylicAlpha, (byte)0xBE);
        // 浮层面板：在窗口那层底上再加一层同色"厚度"，读起来是同一块玻璃厚了一档
        if (boost > 0) acrylicAlpha = (byte)Math.Min(0xF8, acrylicAlpha + boost);
        // 3.3.11：底板改成"整块同一个颜色"。
        // 原来是上白 #FDFEFF → 下青 #F1F4FC 的竖向渐变，本意是"光从上面来、玻璃有厚度"，
        // 但底色一渐变，整窗就成了"上半亮、下半暗"；底色该是平的，厚度交给边光和下缘，
        // 这也是液态玻璃那套"均匀底色 + 竖向边光"的原则。
        // 3.3.19：深色玻璃的底色全部从"墨蓝"换成中性黑（R=G=B）——
        // 用户看的是"整个底层背景都是深蓝黑，不应该有蓝色存在"。
        // 原来这一层是 #0E1530（墨蓝），叠上 #0A1028 的卡片底和 #1C2C66 的环境色洗，
        // 整块底就成了深蓝。现在三层都是中性灰黑，亮度跟原来的配色基本对齐
        // （#161616 / #111111 / #2E2E2E 的感知亮度 ≈ 22 / 17 / 46，和三个旧值一致），
        // 所以低通透度时"深色玻璃有多深"没变，只是不再偏蓝。
        _acrylic.Fill = p.Dark
            ? new SolidColorBrush(Color.FromArgb(acrylicAlpha, 0x16, 0x16, 0x16))
            : new SolidColorBrush(Color.FromArgb(acrylicAlpha, 0xFA, 0xFC, 0xFF));

        // 第二层：卡片底色，严格照原版 --alpha = 1 - 通透度/100（深色 0.18+0.82t）
        _tint.Fill = p.Dark
            ? new SolidColorBrush(Color.FromArgb((byte)Math.Round(DarkWash(t) * clear), 0x11, 0x11, 0x11))
            : new SolidColorBrush(p.Veil(alphaPercent));

        // 第三层：环境色洗（固定色相，不受壁纸影响）。3.3.5 起跟着通透度走：
        // 低通透度时这层压在实心玻璃上没意义，薄玻璃时才需要它把桌面颜色归一到窗体的色相。
        // 3.3.11：这里原来是"上冷蓝 → 中透 → 下淡紫"的三段竖渐变（#368EB8FA / #12D6E6FF / #1EA992EE），
        // 在彩色壁纸上被壁纸自身的颜色盖住了看不出来；换成纯白壁纸就原形毕露：
        // 上半偏蓝偏暗、下半偏亮偏粉，中段还因为中间那个高亮停点出现一条亮带。
        // 色洗只做"把桌面颜色归一到窗体色相"，不需要自己造光影，所以改成一块纯色。
        _wash.Fill = p.Dark
            ? new SolidColorBrush(Color.FromArgb((byte)Math.Round(0x20 * clear), 0x2E, 0x2E, 0x2E))
            : new SolidColorBrush(Color.FromArgb(0x0E, 0x8E, 0xB4, 0xE8));
        _wash.Opacity = 0.45 + 0.55 * t;
        _accent.Visibility = Visibility.Collapsed;

        // 液态玻璃：整圈一条同亮度的亮边 —— 顶边不再单独压白，和底边、两侧完全一致；
        // 内侧再压一道均匀的薄暗边当作"玻璃厚度"。两圈都是闭合的，所以顶底观感一致。
        double glassT = Math.Clamp((alphaPercent - 60) / 40.0, 0, 1);
        double edgeA = (p.Dark ? 0x62 : 0x8A) + (p.Dark ? 0x10 : 0x12) * glassT;
        _edge.BorderBrush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(edgeA), 255, 255, 255));
        _edge2.BorderBrush = new SolidColorBrush(Color.FromArgb(p.Dark ? (byte)0x16 : (byte)0x38, 255, 255, 255));

        // 虹彩外圈 + 两团环境光：这三层决定"像玻璃"还是"像半透明塑料板"
        // 深色整窗的虹彩只能当"一点色相暗示"（0.32），满了就成了绕窗口一圈的彩灯带 —— 概念图里没有
        // 3.3.11：浅色这圈从 1.0 降到 0.45 —— 它是"左白右粉"的横向渐变，
        // 铺在纯白桌面上会在右下角显出一道淡蓝/淡粉的线，看着像边没画干净。
        _frame.BorderBrush = UI.Iri(p.Dark, p.Dark ? 0.32 : 0.45);
        _bloomA.Fill = UI.Bloom(Color.FromArgb(p.Dark ? (byte)0x1E : (byte)0x66, 255, 255, 255), 0.14, -0.02, 0.92, 0.62);
        _bloomB.Fill = p.Dark
            ? UI.Bloom(Color.FromArgb((byte)Math.Round(0x12 * clear), 0xFF, 0xFF, 0xFF), 0.94, 1.0, 0.8, 0.6)
            : UI.Bloom(Color.FromArgb(0x34, 0xB6, 0xC4, 0xFF), 0.96, 1.0, 0.85, 0.6);

        // 上沿那 8px 天光在液态版里彻底不用：它会重新制造"顶边比底边亮"的问题
        _topLine.Opacity = 0;

        // 磨砂壁纸
        var rect = Wallpaper.DeviceRectOf(host);
        Rect crop = Rect.Empty;
        BitmapSource wp = null;
        if (!rect.IsEmpty) crop = Wallpaper.ToImageRect(rect, out wp);
        _brush = _brush ?? new ImageBrush();
        if (!crop.IsEmpty && wp != null)
        {
            _brush.ViewboxUnits = BrushMappingMode.Absolute;
            _brush.Viewbox = crop;
            _brush.Stretch = Stretch.Fill;
            _brush.ImageSource = wp;
            _img.Fill = _brush;

            // 3.3.5：模糊半径从 0px 起算（以前有个 16~22px 的底子，滑块调到 0 和 15 看着一样）。
            // 0 = 几乎不糊（能看出桌面上是字还是窗口），30 = 一团色雾。
            // 3.3.20：0 就是真的 0 —— 以前这里写的是 2 + blur*3，滑块 0 也还挂着 2px 高斯；
            // 而且不管几档都往外留 6px 余量再放大回去，等于又糊了一道。
            // 现在 0 档不挂 Effect、不留余量（1:1 贴像素），只有 >0 才上高斯。
            double blurRadius = blur * 3.0;
            bool soft = blurRadius >= 0.5;
            double pad = soft ? blurRadius * 2 + 6 : 0;
            _img.Width = ActualWidth + pad * 2;
            _img.Height = ActualHeight + pad * 2;
            _img.Margin = new Thickness(-pad);
            _imgPad = pad;
            _img.Visibility = Visibility.Visible;
            // 浅色玻璃的白必须压得住壁纸，否则深色壁纸一挪过来就变灰紫。
            // 3.3.5：这层跟着通透度整段变化（以前 100% 只从 0.22 挪到 0.42，几乎看不出）。
            // 3.3.19：深色再乘一道收尾 —— 这张壁纸是过了 saturate(180%) 的，
            // 100% 时它贴在窗里等于给桌面加了一层蓝紫滤镜（实测整窗比桌面蓝 5 级）。
            // 收尾段跟着底色一起淡出，100% 留在窗里的就真的是桌面本身，一点滤镜都不带。
            _img.Opacity = panel ? 1.0 : (p.Dark ? (0.25 + 0.70 * t) * clear : 0.05 + 0.55 * t);
            _img.Effect = soft
                ? new BlurEffect { Radius = Math.Min(blurRadius, 96), KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance }
                : null;
        }
        else
        {
            _img.Visibility = Visibility.Collapsed;
        }
    }
}
