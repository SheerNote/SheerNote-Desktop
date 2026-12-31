namespace SheerNote;

/// <summary>图标路径，直接沿用原版 app.js 里的 SVG 数据。</summary>
public static class Ico
{
    public const string Up = "M6 15l6-6 6 6";
    public const string Left = "M15 5l-7 7 7 7";
    public const string Right = "M9 5l7 7-7 7";
    public const string Plus = "M12 4v16M4 12h16";
    public const string Enter = "M20 5v10H4m5-5-5 5 5 5";
    public const string Check = "M5 12l5 5L20 7";
    public const string Del = "M6 6l12 12M18 6L6 18";
    public const string Close = "M6 6l12 12M18 6L6 18";
    public const string Moon = "M20 15A9 9 0 0 1 9 4a9 9 0 1 0 11 11Z";
    public const string Sun = "M17 12a5 5 0 1 1-10 0 5 5 0 1 1 10 0M12 2v2m0 16v2M2 12h2m16 0h2M5 5l1 1m12 12 1 1M5 19l1-1M18 6l1-1";
    // 原版 note 用的是 a2 2 的圆弧；WPF 解析相对弧时会把圆角吃掉，看起来是"缺边的方框"，
    // 这里把圆弧换成等价的贝塞尔（k=0.5523*r），形状和原版一致，圆角能正常画出来。
    public const string Note = "M13 4H5C3.9 4 3 4.9 3 6v13c0 1.1.9 2 2 2h13c1.1 0 2-.9 2-2v-8 M9 15l1-4L19 2l3 3-9 9z";
    public const string Pin = "M9.5 3.9h5M10.6 3.9l-.7 5.1-2.3 2.2c-.5.5-.2 1.4.6 1.4h7.6c.8 0 1.1-.9.6-1.4l-2.3-2.2-.7-5.1M12 12.6v7.4";
    // 3.2：More 的三个点原来是等距硬编码，缩到 16px 会偏；改成居中的 .01 圆点
    public const string More = "M5 12h1M11.5 12h1M18 12h1";
    public const string Search = "M17 17l5 5M18 10.5a7.5 7.5 0 1 1-15 0a7.5 7.5 0 1 1 15 0";
    public const string Gear = "M9 4L10 2H14L15 4L18 6L20 5.7L22 9.4L20.2 11V13L22 15L20 18.5L17.5 18L15 20L14 22H10L9 20L6.5 18L4 18.5L2 15L3.8 13V11L2 9.4L4 5.7L6.5 6ZM15.4 12A3.4 3.4 0 1 1 8.6 12A3.4 3.4 0 1 1 15.4 12";
    public const string Minus = "M5 12h14";
    // 3.2：锁体从方角矩形改成圆角矩形（概念图的图标一律是圆头细线，方角锁在 16px 下像个"砖"）
    public const string Lock = "M8 10.2h8c1.5 0 2.8 1.2 2.8 2.8v5c0 1.5-1.2 2.8-2.8 2.8H8c-1.5 0-2.8-1.2-2.8-2.8v-5c0-1.5 1.2-2.8 2.8-2.8zM8.4 10.2V7.9c0-2 1.6-3.6 3.6-3.6s3.6 1.6 3.6 3.6v2.3";
    public const string Unlock = "M8 10.2h8c1.5 0 2.8 1.2 2.8 2.8v5c0 1.5-1.2 2.8-2.8 2.8H8c-1.5 0-2.8-1.2-2.8-2.8v-5c0-1.5 1.2-2.8 2.8-2.8zM8.4 10.2V7.9c0-2 1.6-3.6 3.6-3.6s3.6 1.6 3.6 3.6";
    // 4.1.25：垃圾桶改成一笔细线到底的随手图形 —— 只有盖、提手、微收口的桶身，
    // 桶身上那两道竖线（原来像"垃圾在里头"）拿掉，与另外两枚图标同为 1.5px 描边。
    public const string Trash = "M4.3 7.4h15.4M9.2 7.4V5.3h5.6v2.1M6.1 7.4l.9 12.9h9.9l.9-12.9";
    // 4.1.25：重点标记改用旗子（原来是一颗 7 DIP 的小圆点，和左边 20 的空心环挨着永远像一大一小）
    public const string Flag = "M6.7 20.2V3.2M6.7 3.2h10.4l-2.7 4.6 2.7 4.6H6.7";
    // 3.4.7：重点标记小窗的标题图标 —— 一块调色盘（圆盘 + 三个孔），16px 下也认得出
    public const string Tint = "M12 3.4a8.6 8.6 0 1 0 0 17.2c1.1 0 1.9-.8 1.9-1.8 0-.5-.2-1-.5-1.3-.3-.4-.5-.8-.5-1.3 0-1 .8-1.9 1.9-1.9h1.5A3.7 3.7 0 0 0 20 10.6c0-4-3.6-7.2-8-7.2Z M7.6 12.4h.01 M9.9 8.9h.01 M14.1 8.9h.01";
}
