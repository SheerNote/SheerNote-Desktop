using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Collections.Generic;
using System.Globalization;

namespace SheerNote;
public sealed class Removed
{
    public Note item { get; set; }
    public string day { get; set; }
    public int index { get; set; }
    public DateTime at { get; set; }
    internal Removed Copy()=> new(){item=item.Clone(),day=day,index=index,at=at};
}

public sealed partial class Store
{
    public string Problem {get; private set;}
    public bool Blocked {get;private set;}
    public event Action<string> WriteProblem;
    public event Action Edited;
    public long Revision {get;private set;}
    void Report(string issue) { Problem=issue; WriteProblem?.Invoke(issue); }
    public const string Memo="memo";
    public static string Key(DateTime d)=>d.ToString("yyyy-M-d",CultureInfo.InvariantCulture);
    public static bool IsDay(string day,out DateTime date)=>DateTime.TryParseExact(day,"yyyy-M-d",
        CultureInfo.InvariantCulture, DateTimeStyles.None,out date);
    public static string Display(string day)=>day==Memo?"随手记":IsDay(day,out var d)?d.ToString("yyyy-MM-dd"):day;
    public void Draft(string key,string text)
    {
        if(string.IsNullOrEmpty(text))Data.drafts.Remove(key);
        else Data.drafts[key]=text;
        Touch(false);
    }
    public static StoreData ReadBackup(string json)
    {
        using var doc=JsonDocument.Parse(json);
        var root=doc.RootElement;
        if(root.ValueKind!=JsonValueKind.Object || !root.TryGetProperty("notes",out var memo) ||
           memo.ValueKind!=JsonValueKind.Array || !root.TryGetProperty("tasks",out var tasks) ||
           tasks.ValueKind!=JsonValueKind.Object)
            throw new InvalidDataException("未识别的清笺备份。");
        var d=JsonSerializer.Deserialize<StoreData>(json,Opts);
        if(d==null||d.formatVersion>4) throw new InvalidDataException("不支持的备份版本。");
        d.groups??=new(); d.trash??=new(); d.drafts??=new();
        if(d.tasks.Any(p=>p.Value==null||!IsDay(p.Key,out _)) || d.groups.Any(p=>p.Value==null) ||
           d.trash.Any(r=>r?.item==null||r.day!=Memo&&!IsDay(r.day,out _)) ||
           d.All.Concat(d.trash.Select(t=>t.item)).Any(n=>n==null||string.IsNullOrWhiteSpace(n.text)
               ||!string.IsNullOrEmpty(n.color)&&!Palette.IsCustom(n.color)))
            throw new InvalidDataException("日期、颜色或条目格式不完整。");
        if(d.tasks.Keys.Select(k=>{IsDay(k,out var date);return date;}).Distinct().Count()!=d.tasks.Count)
            throw new InvalidDataException("同一天有重复的日期键。");
        d.tasks=d.tasks.ToDictionary(p=>{IsDay(p.Key,out var date);return Key(date);},p=>p.Value);
        foreach(var b in new[]{d.mainBounds,d.memoBounds,d.markBounds,d.mainLite,d.memoLite})
            if(b!=null&&b.Any(x=>!double.IsFinite(x)))throw new InvalidDataException("窗口参数有误。");
        NormalizeData(d);
        return d;
    }
    public static void WriteSafe(string path,StoreData data)
    {
        path=Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                JsonSerializer.Serialize(stream,data,Opts);
                stream.Flush(true);
            }
            using(var verify=JsonDocument.Parse(File.ReadAllBytes(tmp))){
                var root=verify.RootElement;
                var tasks=root.GetProperty("tasks");
                if(root.GetProperty("notes").GetArrayLength()!=data.notes.Count||
                    root.GetProperty("trash").GetArrayLength()!=data.trash.Count||
                    root.GetProperty("groups").EnumerateObject().Count()!=data.groups.Count||
                    root.GetProperty("drafts").EnumerateObject().Count()!=data.drafts.Count||
                    tasks.EnumerateObject().Count()!=data.tasks.Count||
                    tasks.EnumerateObject().Any(p=>p.Value.GetArrayLength()!=data.tasks[p.Name].Count))
                        throw new IOException("备份校验失败。");
            }
            File.Move(tmp,path,true);
        }
        finally {try{if(File.Exists(tmp))File.Delete(tmp);}catch{}}
    }
    void BackupOnce()
    {
        var folder=Path.Combine(Dir,"Backups");
        string daily=Path.Combine(folder,"auto-"+DateTime.Today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)+".json");
        if(File.Exists(daily))return;
        Directory.CreateDirectory(folder);
        File.Copy(FilePath,daily);
        foreach(var path in Directory.GetFiles(folder,"auto-????-??-??.json")
           .Where(p=>DateTime.TryParseExact(Path.GetFileNameWithoutExtension(p),"'auto-'yyyy-MM-dd",
              CultureInfo.InvariantCulture,DateTimeStyles.None,out _))
           .OrderByDescending(p=>p).Skip(14))try{File.Delete(path);}catch{}
    }
    public void Restore(StoreData imported)
    {
        var valid=ReadBackup(JsonSerializer.Serialize(imported,Opts));
        var dir=Path.Combine(Dir,"Backups");Directory.CreateDirectory(dir);
        string safety=Path.Combine(dir,"before-restore-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff"));
        if(File.Exists(FilePath))File.Copy(FilePath,safety+"-disk.json");
        WriteSafe(safety+"-session.json",Data);
        // Keep active window geometry and preferences. Content follows the imported notebook.
        var next=JsonSerializer.Deserialize<StoreData>(JsonSerializer.Serialize(Data,Opts),Opts);
        next.notes=valid.notes;next.tasks=valid.tasks;next.groups=valid.groups;next.trash=valid.trash;
        next.drafts=valid.drafts; next.memoTitle=valid.memoTitle;
        WriteSafe(FilePath,next);
        Data=next;Data.ListSorted=RememberDisplayOrder; _timer.Stop();Blocked=false;Saved();
        _history.Clear();_baseline=HistoryFrame.Capture(Data);Revision++;Changed?.Invoke();
    }
    public record Hit(string Day, Note Item, string Group);
    public int CarryForward(DateTime today)
    {
        if(!Data.carry||Data.lastCarry==Key(today))return 0;
        Data.lastCarry=Key(today);
        string from=Key(today.AddDays(-1));
        if(!Data.tasks.TryGetValue(from,out var list)||list.All(n=>n.done))return 0;
        return Move(list.Where(n=>!n.done),from,Key(today),false).Count;
    }
    public IEnumerable<Hit> Results(string query)
    {
        string q=query.Trim();
        return Find(q).OrderByDescending(h=>q.Length==0?0:
            h.Item.text.Equals(q,StringComparison.OrdinalIgnoreCase)?4:
            h.Item.text.StartsWith(q,StringComparison.OrdinalIgnoreCase)?3:
            h.Item.text.Contains(q,StringComparison.OrdinalIgnoreCase)?2:1)
            .ThenByDescending(h=>h.Item.ms??0);
    }
    public IEnumerable<Hit> Find(string text)
    {
        text=text.Trim();
        foreach(var source in Data.tasks.Prepend(new KeyValuePair<string,List<Note>>(Memo,Data.notes)))
        {
            if(source.Value.Count==0)continue;
            bool date=Display(source.Key).Contains(text,StringComparison.OrdinalIgnoreCase);
            foreach(var n in source.Value)
            {
                var label=n.gid!=null&&Data.groups.TryGetValue(n.gid,out var group)?group.name:"";
                if(date||label.Contains(text,StringComparison.OrdinalIgnoreCase)||n.text.Contains(text,StringComparison.OrdinalIgnoreCase))
                    yield return new Hit(source.Key,n,label);
            }
        }
    }
    internal static Dictionary<string,NoteGroup> CopyGroups(Dictionary<string,NoteGroup> source)=>
        source.ToDictionary(p=>p.Key,p=>new NoteGroup{name=p.Value.name,order=p.Value.order,folded=p.Value.folded});

    // A shared journal for both windows. Drafts, wallpaper and window movement are never undone.
    sealed class HistoryFrame
    {
        public List<Note> notes;
        public Dictionary<string,List<Note>> tasks;
        public Dictionary<string,NoteGroup> groups;
        public List<Removed> trash;
        public static HistoryFrame Capture(StoreData d)=>new(){
            notes=d.notes.Select(n=>n.Clone()).ToList(),
            tasks=d.tasks.Where(p=>p.Value.Count>0).ToDictionary(p=>p.Key,p=>p.Value.Select(n=>n.Clone()).ToList()),
            groups=CopyGroups(d.groups),trash=d.trash.Select(r=>r.Copy()).ToList()};
        static bool Same(List<Note> a,List<Note> b)
        {
            if(a.Count!=b.Count)return false;
            for(int i=0;i<a.Count;i++)
            {
                var x=a[i];var y=b[i];
                if(x.uid!=y.uid||x.text!=y.text||x.done!=y.done||x.hot!=y.hot||x.color!=y.color||x.gid!=y.gid)return false;
            }
            return true;
        }
        public bool Matches(StoreData d)=>Same(d.notes,notes)&&trash.Count==d.trash.Count&&
            d.groups.Count==groups.Count&&d.groups.All(p=>groups.TryGetValue(p.Key,out var g)&&g.name==p.Value.name&&g.order==p.Value.order)&&
            d.tasks.Count(p=>p.Value.Count!=0)==tasks.Count&&tasks.All(p=>d.tasks.TryGetValue(p.Key,out var t)&&Same(t,p.Value));
    }
    readonly List<HistoryFrame> _history=new();
    HistoryFrame _baseline;
    // Only synchronize the order of the exact same IDs. Never pull unsaved edits into the journal.
    void RememberDisplayOrder(List<Note> list)
    {
        if(_baseline==null||list.Count<2)return;
        var old=_baseline.notes;
        if(!ReferenceEquals(list,Data.notes)){
            var day=Data.tasks.FirstOrDefault(p=>ReferenceEquals(p.Value,list)).Key;
            if(day==null||!_baseline.tasks.TryGetValue(day,out old))return;
        }
        if(list.Count!=old.Count||list.Select(n=>n.uid).SequenceEqual(old.Select(n=>n.uid)))return;
        var map=old.ToDictionary(n=>n.uid);
        if(list.Any(n=>!map.ContainsKey(n.uid)))return;
        for(int i=0;i<list.Count;i++)old[i]=map[list[i].uid];
    }
    public bool CanUndo=>_history.Count!=0;
    void Track()
    {
        if(_baseline==null||_baseline.Matches(Data))return;
        _history.Add(_baseline);
        int limit=Data.All.Take(5001).Count()>5000?4:16;
        if(_history.Count>limit)_history.RemoveRange(0,_history.Count-limit);
        _baseline=HistoryFrame.Capture(Data);Revision++;Edited?.Invoke();
    }
    public bool Undo()
    {
        // Rebuild may have settled completed rows at the bottom since the last edit.
        // All user operations already call Touch, so never journal that visual sort as an edit.
        if(!CanUndo)return false;
        var prev=_history[^1];_history.RemoveAt(_history.Count-1);
        Data.notes=prev.notes;Data.tasks=prev.tasks;Data.groups=prev.groups;Data.trash=prev.trash;
        _baseline=HistoryFrame.Capture(Data);Revision++;
        Touch(false);Changed?.Invoke();return true;
    }
    public List<Note> Move(IEnumerable<Note> source,string from,string to,bool copy)
    {
        if(from==to&&!copy)return source.ToList();
        var changed=new List<Note>();
        var origin=Data.At(from);var dest=Data.At(to);
        foreach(var n in source.ToList())
        {
            if(!origin.Contains(n))continue;
            var item=copy?new Note(n.text){done=n.done,hot=n.hot,color=n.color,gid=n.gid,ms=n.ms,extensions=n.extensions}:n;
            if(!copy)origin.Remove(n);
            dest.Add(item);
            changed.Add(item);
        }
        return changed;
    }
}
