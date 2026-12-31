using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;

namespace SheerNote;

/// <summary>一条计划 / 一条随手记。</summary>
public sealed class Note
{
    public string text { get; set; } = "";
    public bool done { get; set; }
    public bool hot { get; set; }

    /// <summary>3.4：颜色标记（"#RRGGBB"）。null = 没标色（不写进 json）。</summary>
    public string color { get; set; }
    /// <summary>3.4：记录时间（Unix 毫秒）。老版本写入的条目没有这个键。</summary>
    public long? ms { get; set; }
    /// <summary>3.4：所属编组 id。null = 不在任何组里。</summary>
    public string gid { get; set; }

    /// <summary>
    /// 3.4：会话内身份。宿主每次刷新都会用克隆换掉列表里的对象，
    /// 选中集合如果存的是对象引用，一刷新就"选中没了"。存这个号才认得住同一张条目。
    /// 不写进 json。
    /// </summary>
    [JsonIgnore] public int uid = System.Threading.Interlocked.Increment(ref _uidSeed);
    static int _uidSeed;

    public Note() { }
    public Note(string t) { text = t; ms = Now; }
    public Note Clone() => new Note { text = text, done = done, hot = hot, color = color, ms = ms, gid = gid, uid = uid, extensions = extensions };
    [JsonExtensionData] public Dictionary<string, JsonElement> extensions { get; set; }

    /// <summary>当前时间戳（毫秒）。</summary>
    public static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>记录时间 → 本地时间（毫秒时间戳越界时返回 null，绝不让界面崩）。</summary>
    [JsonIgnore] public DateTime? Time
    {
        get
        {
            if (!ms.HasValue || ms.Value <= 0) return null;
            try { return DateTimeOffset.FromUnixTimeMilliseconds(ms.Value).ToLocalTime().DateTime; }
            catch { return null; }
        }
    }
}

/// <summary>3.4：一个编组的元信息（成员靠 Note.gid 指过来，顺序就是列表里的顺序）。</summary>
public sealed class NoteGroup
{
    public string name { get; set; } = "编组";
    public bool folded { get; set; }
    /// <summary>
    /// 3.7.0：计划管理面板里编组胶囊的先后。0 = 老数据（没排过序，按名字排）；
    /// 拖过一次之后按 10、20、30… 写回去，之后就一直按这个顺序显示。
    /// </summary>
    public int order { get; set; }
}

/// <summary>
/// 与原版完全一致的数据文件（%APPDATA%\local.shanlan.glass\notes.json）。
/// 旧版写入的未知字段会原样保留，两个版本可以互相读。
/// </summary>
public sealed class StoreData
{
    public double alpha { get; set; } = 83;
    public double blur { get; set; } = 24;
    /// <summary>拖动排序时那张亚克力卡片的独立通透度（0–100，越大越透）。</summary>
    public double cardAlpha { get; set; } = 20;
    /// <summary>"···"设置面板自身的透明度（0 = 接近原来的白卡，100 = 几乎全透）。</summary>
    public double panelAlpha { get; set; } = 55;
    public bool dark { get; set; }

    /// <summary>
    /// 材质："" = 液态玻璃（明暗走 dark），white/black/red/green/blue/yellow/purple = 亚克力色板。
    /// 两套材质各自记自己的通透度：液态玻璃用 alpha，亚克力用下面的 acrylicAlpha。
    /// </summary>
    public string accent { get; set; } = "";

    /// <summary>
    /// 亚克力板的通透度（阶梯式：0 / 25 / 50 / 75 / 100）。0 = 实心底色、桌面完全不参与。
    /// 和液态玻璃的 alpha 分开存：切回玻璃时玻璃还是原来那个通透度，谁也不改谁。
    /// </summary>
    public double acrylicAlpha { get; set; }

    /// <summary>
    /// 3.3.17：自定义板色（"#RRGGBB"）。accent 存 "#RRGGBB" 时它就是那块板的颜色；
    /// 平时切回预设色也不清空，下次打开取色页还从上次那个颜色接着调。
    /// </summary>
    public string customHex { get; set; } = "";

    public bool carry { get; set; }
    /// <summary>4.1.2：动效档位。2 完整 / 1 精简 / 0 关闭（老文件没有这个字段时按 2 读）。</summary>
    public int motion { get; set; } = 2;
    public string lastCarry { get; set; }
    public double memoExpandedHeight { get; set; } = 364;
    internal Action<List<Note>> ListSorted;
    /// <summary>把"昨日未完成"这条提示拖进垃圾桶后，记下被忽略的那一天（yyyy-MM-dd），当天不再出现。</summary>
    public string carrySkip { get; set; } = "";
    public string hotkey { get; set; }

    public List<Note> notes { get; set; } = new();
    public Dictionary<string, List<Note>> tasks { get; set; } = new();

    public double[] mainBounds { get; set; }
    public double[] memoBounds { get; set; }
    /// <summary>3.4.7：重点标记小窗的位置与大小（它是一块独立的玻璃，位置要记）。</summary>
    public double[] markBounds { get; set; }
    public double[] mainLite { get; set; }
    public double[] memoLite { get; set; }

    public bool mainLock { get; set; }
    public bool memoLock { get; set; }
    public string mainMode { get; set; } = "normal";
    public string memoMode { get; set; } = "normal";
    public string mainPrevious { get; set; } = "normal";
    public string memoPrevious { get; set; } = "normal";
    public bool memoCompact { get; set; }
    public bool folded { get; set; }

    /// <summary>3.4：随手记窗口 / 入口的自定义名称（空 = 用默认的"随手记"）。</summary>
    public string memoTitle { get; set; }
    /// <summary>3.4：编组元信息（键 = Note.gid）。</summary>
    public Dictionary<string, NoteGroup> groups { get; set; } = new();

    /// <summary>
    /// 4.1.7：一次性界面迁移标记。
    /// groupSeed = 1 表示"默认编组（工作 / 生活 / 学习）已经补齐过"，只补一次，
    /// 之后你把这几个组删掉也不会被复活。
    /// </summary>
    public int groupSeed { get; set; }

    /// <summary>
    /// 4.1.7：计划管理卡片从 430 收到 344（-20%）时，把存档里的宽度也按同样比例收一次的标记。
    /// 1 = 已经收过，之后你在面板上拉出来的宽度就是最终宽度。
    /// </summary>
    public int markW { get; set; }

    public int formatVersion { get; set; } = 4;
    public Dictionary<string,string> drafts { get; set; } = new();
    public List<Removed> trash { get; set; } = new();
    public bool autoHideInput { get; set; }
    [JsonIgnore] public IEnumerable<Note> All => notes.Concat(tasks.Values.SelectMany(l=>l));
    public void Remove(List<Note> list, Note n)
    {
        int index = list.IndexOf(n);
        if(index < 0) return;
        string day = ReferenceEquals(list,notes) ? "memo" :
            tasks.FirstOrDefault(kv=>ReferenceEquals(list,kv.Value)).Key;
        if(day == null) return;
        trash.Insert(0,new Removed{item=n, day=day, index=index, at=DateTime.Now});
        list.RemoveAt(index);
    }
    public List<Note> At(string day)
    {
        if(day=="memo") return notes;
        if(!tasks.TryGetValue(day,out var l)) tasks[day]=l=new();
        return l;
    }
    public void Recover(Removed r)
    {
        if(!trash.Remove(r)) return;
        if(r.item.gid!=null&&!groups.ContainsKey(r.item.gid)) r.item.gid=null;
        var list=At(r.day);
        list.Insert(Math.Clamp(r.index,0,list.Count),r.item);
    }
    [JsonExtensionData] public Dictionary<string, JsonElement> extra { get; set; }
}

/// <summary>带防抖保存与变更通知的数据仓库。</summary>
public sealed partial class Store
{
    public static readonly bool TaskButtons = System.IO.File.Exists(System.IO.Path.Combine(AppContext.BaseDirectory,"taskbar.flag"));

    // ---------- 4.1.11：数据默认跟着程序走 ----------
    // 以前是"exe 旁边有 portable.flag 才放程序目录，否则一律 %APPDATA%\local.shanlan.glass"，
    // 结果换台机器 / 把文件夹搬到 D 盘，数据还在旧位置，用户以为"数据丢了"。
    // 现在默认就写到 <exe 目录>\SheerNoteData：整个文件夹搬走，数据一起走。
    //  · 老位置（%APPDATA%\local.shanlan.glass）有数据、新位置还没有 → 第一次启动整份复制过来，
    //    老目录原样留着当兜底（复制不是搬走，出问题还能回滚）；
    //  · 程序装在 Program Files 这类只读位置（建目录 / 写文件失败）→ 自动退回老位置，不至于写不进去。
    public static string Dir = ResolveDir();
    public static string FilePath = System.IO.Path.Combine(Dir, "notes.json");

    /// <summary>老版本的数据位置（只读兜底也用它）。</summary>
    public static string LegacyDir =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "local.shanlan.glass");

    /// <summary>单实例互斥用：按数据目录区分，同一份数据只允许一个进程。</summary>
    public static string DirKey
    {
        get
        {
            string s = (Dir ?? "").ToLowerInvariant();
            uint h = 2166136261;
            foreach (char c in s) { h ^= c; h *= 16777619; }
            return h.ToString("x8");
        }
    }

    static string ResolveDir()
    {
        string app;
        try { app = System.IO.Path.Combine(AppContext.BaseDirectory, "SheerNoteData"); }
        catch { return LegacyDir; }
        try
        {
            System.IO.Directory.CreateDirectory(app);
            MigrateFromLegacy(app);
            // 真写一次才算数：有些目录能建不能写（受控文件夹、只读盘）
            string probe = System.IO.Path.Combine(app, ".write-probe");
            System.IO.File.WriteAllText(probe, "ok");
            System.IO.File.Delete(probe);
            return app;
        }
        catch
        {
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sheernote_dir.log"), DateTime.Now.ToString("HH:mm:ss ") + "程序目录不可写，退回 " + LegacyDir + "\r\n"); } catch { }
            return LegacyDir;
        }
    }

    static void MigrateFromLegacy(string app)
    {
        try
        {
            var old = LegacyDir;
            string oldFile = System.IO.Path.Combine(old, "notes.json");
            // 4.1.11：只搬这一次。留个记号，免得用户在新位置故意删掉 notes.json（想重来一份空白的）
            // 下次启动又被老目录那份"复活"回来。
            string mark = System.IO.Path.Combine(app, ".migrated");
            if (System.IO.File.Exists(mark)) return;
            if (System.IO.File.Exists(System.IO.Path.Combine(app, "notes.json"))) { TryWriteMark(mark, "已有数据，无需迁移"); return; }
            if (!System.IO.File.Exists(oldFile)) return;
            System.IO.File.Copy(oldFile, System.IO.Path.Combine(app, "notes.json"), true);
            string oldBk = System.IO.Path.Combine(old, "Backups");
            if (System.IO.Directory.Exists(oldBk))
            {
                string bk = System.IO.Path.Combine(app, "Backups");
                System.IO.Directory.CreateDirectory(bk);
                foreach (var f in System.IO.Directory.GetFiles(oldBk, "*.json"))
                {
                    try { System.IO.File.Copy(f, System.IO.Path.Combine(bk, System.IO.Path.GetFileName(f)), true); } catch { }
                }
            }
            try
            {
                System.IO.File.WriteAllText(System.IO.Path.Combine(app, "从旧位置迁移.txt"),
                    "这份数据是从老位置复制过来的：\r\n" + old + "\r\n复制时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") +
                    "\r\n老目录原样保留（没有删除）。以后都读写程序目录里的这一份。\r\n");
            }
            catch { }
            TryWriteMark(mark, "从 " + old + " 复制而来");
        }
        catch { }
    }

    static void TryWriteMark(string path, string why)
    {
        try { System.IO.File.WriteAllText(path, why + "\r\n" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n"); } catch { }
    }

    static readonly JsonSerializerOptions Opts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    readonly DispatcherTimer _timer;
    public StoreData Data { get; private set; }
    public event Action Changed;
    internal event Action WriteRecovered;
    void Saved()
    {
        bool retry=Problem!=null;
        Problem=null;
        if(retry)WriteRecovered?.Invoke();
    }

    public Store()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
        _timer.Tick += (_, _) => { _timer.Stop(); Flush(); };
        Load();
        Data.ListSorted=RememberDisplayOrder;
        _baseline = HistoryFrame.Capture(Data);
    }

    void Load()
    {
        try
        {
            var file = new System.IO.FileInfo(FilePath);
            if (!file.Exists)
            {
                // 4.1.7：全新安装（还没有 notes.json）也要有 工作 / 生活 / 学习 三个默认编组
                Data = new();
                Data.groupSeed = 1;
                SeedDefaultGroups(Data);
                return;
            }
            var json=System.IO.File.ReadAllText(FilePath);
            // 4.1.7：老文件里没有这两个迁移标记 → 载入时会把默认编组补齐、面板宽度收窄。
            // 迁移结果立刻落盘一次，别等用户随手点一下才写（否则每次启动都得重算一遍）。
            bool legacy = json.IndexOf("\"groupSeed\"", StringComparison.Ordinal) < 0
                       || json.IndexOf("\"markW\"", StringComparison.Ordinal) < 0;
            Data=ReadBackup(json);
            if (legacy) Touch(false);
            var original=System.IO.Path.Combine(Dir,"before-4.0.0.json");
            if(!System.IO.File.Exists(original)){
                using var parsed=JsonDocument.Parse(json);
                if(!parsed.RootElement.TryGetProperty("formatVersion",out var version)||version.GetInt32()<4)
                    System.IO.File.Copy(FilePath,original);
            }
            BackupOnce();
        }
        catch(Exception ex)
        {
            Data ??= new StoreData();
            Blocked=true;
            Problem="原文件未被覆盖。请在资料库里导出当前内容，检查数据目录后再恢复。\n"+ex.Message;
        }
    }
    static void NormalizeData(StoreData Data)
    {
        Data.drafts ??= new();
        Data.formatVersion=4;
        if(Data.memoExpandedHeight<160||Data.memoExpandedHeight>8000)Data.memoExpandedHeight=364;
        Data.trash ??= new();
        Data.notes ??= new();
        Data.tasks ??= new();
        Data.groups ??= new();
        foreach (var k in new List<string>(Data.tasks.Keys))
        {
            Data.tasks[k] ??= new();
            Data.tasks[k].RemoveAll(n => n == null);
            foreach (var n in Data.tasks[k]) n.text ??= "";
        }
        Data.notes.RemoveAll(n => n == null);
        foreach (var n in Data.notes) n.text ??= "";
        // 空的颜色 / 编组一律归零成 null：不写进 json，和原版文件保持一个样子
        foreach (var n in Data.notes) Normalize(n);
        foreach (var l in Data.tasks.Values) foreach (var n in l) Normalize(n);
        // 3.5.0：编组重新上线（3.4.2 曾整段清掉）。现在 gid / groups 是活数据：
        // 只做一次"孤儿清理" —— 指向不存在的组、或者组里一条成员都没有的，才归零。
        foreach (var n in Data.notes.Concat(Data.tasks.Values.SelectMany(x => x)))
            if (n.gid != null && !Data.groups.ContainsKey(n.gid)) n.gid = null;
        // 3.7.0：组里有几条成员不再是"这组还活不活"的判据 —— 用户可以先点「新增」建一个空组，
        // 再往里面拖计划；旧代码在载入时把空组当孤儿删掉，于是新建的分组一重启就没了。
        // 现在空组一律保留，组多到碍事就右键删（这是明确的动作）。
        foreach (var g in Data.groups.Values) if (string.IsNullOrWhiteSpace(g.name)) g.name = "编组";
        // 4.1.7：默认编组补齐（工作 / 生活 / 学习），只做一次。
        if (Data.groupSeed < 1)
        {
            Data.groupSeed = 1;
            SeedDefaultGroups(Data);
        }
        // 4.1.7：卡片设计宽 430 → 344（-20%）。存档里那条宽度（比如 382）是旧设计下你拉出来的 ——
        // 只改设计宽不改存档宽，内容会被放大 1.25 倍填满同样大小的窗口，看着反而"变胖"。
        // 所以这里把"卡片那一段"按 0.8 收一次：窗口 382 → 311，卡片 354 → 283，s 仍是 0.823，
        // 元素视觉大小不变，只是整块窄 20%。只做一次（markW 标记），以后你拉多宽就是多宽。
        if (Data.markW < 1)
        {
            Data.markW = 1;
            if (Data.markBounds is { Length: >= 4 } mb && mb[2] > 80)
                Data.markBounds = new[] { mb[0], mb[1], Math.Round(2 * 14 + (mb[2] - 2 * 14) * 0.8, 1), mb[3] };
        }
    }

    /// <summary>
    /// 4.1.7：新装 / 空库打开时编组行就该是 默认组 · 工作 · 生活 · 学习。
    /// 规则：缺哪个补哪个、已有的按 20/30/40 归位，别的组一个都不删（原有名字和成员全留着），
    /// 只把撞了 20/30/40 的组往后挪到 50+，保证这四个按顺序排在最前面。
    /// </summary>
    static void SeedDefaultGroups(StoreData Data)
    {
        Data.groups ??= new();
        var wanted = new (string name, int order)[] { ("工作", 20), ("生活", 30), ("学习", 40) };
        var byName = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in Data.groups)
            if (kv.Value?.name is string n && !byName.ContainsKey(n)) byName[n] = kv.Key;

        foreach (var (name, order) in wanted)
        {
            if (byName.TryGetValue(name, out var gid))
            {
                if (Data.groups[gid] != null) Data.groups[gid].order = order;   // 已有同名组：归到该在的位置
            }
            else
            {
                string id = "g" + Guid.NewGuid().ToString("N").Substring(0, 10);
                Data.groups[id] = new NoteGroup { name = name, order = order };
            }
        }

        // 其余组（含用户自己建的）一个都不删，只是按原来的先后统一挪到 50 之后，
        // 保证「工作 / 生活 / 学习」这三个固定排在最前面，且位置不跟它们撞号。
        var rest = Data.groups.Where(kv => kv.Value != null && kv.Value.name is not ("工作" or "生活" or "学习"))
                              .OrderBy(kv => kv.Value.order == 0 ? int.MaxValue : kv.Value.order)
                              .ThenBy(kv => kv.Value.name ?? "", StringComparer.Ordinal)
                              .ToList();
        int next = 50;
        foreach (var kv in rest) { kv.Value.order = next; next += 10; }
    }

    static void Normalize(Note n)
    {
        if (string.IsNullOrEmpty(n.color)) n.color = null;
        if (string.IsNullOrEmpty(n.gid)) n.gid = null;   // 3.5.0：不在任何组，就和原版文件一样不留字段
        if (n.ms.HasValue && n.ms.Value <= 0) n.ms = null;
    }

    /// <summary>改动后调用：通知界面并排队保存。</summary>
    public void Touch(bool notify = true)
    {
        if (notify) { Track(); Changed?.Invoke(); }
        _timer.Stop();
        _timer.Start();
    }

    public bool Flush()
    {
        _timer.Stop();
        if (Blocked) { Report(Problem); return false; }
        try
        {
            WriteSafe(FilePath,Data);
            Saved();
            return true;
        }
        catch(Exception ex)
        {
            Report("暂未写入磁盘，请检查空间与写入权限。\n"+ex.Message);
            return false;
        }
    }
}
