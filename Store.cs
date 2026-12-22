using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

class Entry
{
    public string Id, Day, Body, Rank;
    public bool Note, Done, Starred;
    public string Divider;
    public int MeasuredWidth,BodyHeight,Pictures;
    public override string ToString() { return Body; }
}

sealed class Store : IDisposable
{
    const string Lib = "winsqlite3.dll";
    [DllImport(Lib)] static extern int sqlite3_open16([MarshalAs(UnmanagedType.LPWStr)] string file, out IntPtr db);
    [DllImport(Lib)] static extern int sqlite3_prepare16_v2(IntPtr db, [MarshalAs(UnmanagedType.LPWStr)] string sql, int size, out IntPtr stmt, IntPtr tail);
    [DllImport(Lib)] static extern int sqlite3_bind_text16(IntPtr stmt, int index, [MarshalAs(UnmanagedType.LPWStr)] string value, int size, IntPtr destructor);
    [DllImport(Lib)] static extern int sqlite3_bind_blob(IntPtr stmt,int index,byte[] value,int size,IntPtr destructor);
    [DllImport(Lib)] static extern IntPtr sqlite3_column_blob(IntPtr stmt,int col);
    [DllImport(Lib)] static extern int sqlite3_column_bytes(IntPtr stmt,int col);
    [DllImport(Lib)] static extern int sqlite3_column_count(IntPtr stmt);
    [DllImport(Lib)] static extern int sqlite3_column_int(IntPtr stmt,int col);
    [DllImport(Lib)] static extern long sqlite3_last_insert_rowid(IntPtr db);
    [DllImport(Lib)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib)] static extern IntPtr sqlite3_column_text16(IntPtr stmt, int col);
    [DllImport(Lib)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
    [DllImport(Lib)] static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Lib)] static extern int sqlite3_close(IntPtr db);
    [DllImport(Lib)] static extern void sqlite3_interrupt(IntPtr db);
    [DllImport(Lib)] static extern int sqlite3_busy_timeout(IntPtr db,int milliseconds);
    readonly string file;
    IntPtr db;

    public Store(string file) : this(file,false) { }
    Store(string file,bool reader)
    {
        this.file=file;
        try {
            Check(sqlite3_open16(file, out db));
            Check(sqlite3_busy_timeout(db,150));
            if(reader) { Run("PRAGMA query_only=ON"); return; }
            Run("CREATE TABLE IF NOT EXISTS items(id INTEGER PRIMARY KEY, day TEXT NOT NULL, note INTEGER NOT NULL, body TEXT NOT NULL, done INTEGER NOT NULL DEFAULT 0)");
            if(Run("SELECT '', '', 0, '', 0,0,0 FROM pragma_table_info('items') WHERE name='starred'").Count==0) {
                Run("BEGIN IMMEDIATE");
                Run("ALTER TABLE items ADD COLUMN starred INTEGER NOT NULL DEFAULT 0");
                Run("ALTER TABLE items ADD COLUMN completed_day TEXT");
                Run("COMMIT");
            }
            if(Run("SELECT '', '', 0, '', 0,0,0 FROM pragma_table_info('items') WHERE name='position'").Count==0)
                Run("ALTER TABLE items ADD COLUMN position INTEGER");
            Run("CREATE TABLE IF NOT EXISTS attachments(id INTEGER PRIMARY KEY,item_id INTEGER NOT NULL,thumbnail BLOB NOT NULL,data BLOB NOT NULL)");
            Run("CREATE INDEX IF NOT EXISTS by_item ON attachments(item_id)");
            // Also clean up if a previous version deletes a record and SQLite reuses its id.
            Run("CREATE TRIGGER IF NOT EXISTS delete_pictures AFTER DELETE ON items BEGIN DELETE FROM attachments WHERE item_id=old.id; END");
            Run("CREATE INDEX IF NOT EXISTS manual_order ON items(coalesce(position,id))");
            Run("CREATE INDEX IF NOT EXISTS open_tasks ON items(day) WHERE note=0 AND done=0");
            Run("CREATE INDEX IF NOT EXISTS completed_tasks ON items(completed_day) WHERE completed_day IS NOT NULL");
            Run("CREATE INDEX IF NOT EXISTS note_positions ON items(starred,coalesce(position,id)) WHERE note=1");
            Run("CREATE INDEX IF NOT EXISTS by_day ON items(day, note)");
            Run("CREATE INDEX IF NOT EXISTS by_kind ON items(note, day)");
        } catch { Dispose(); throw; }
    }
    internal List<Entry> Search(string query,int page,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using(var reader=new Store(file,true))
        using(token.Register(()=>sqlite3_interrupt(reader.db))) {
            token.ThrowIfCancellationRequested();
            return reader.Read(4,"",query,page);
        }
    }
    public void Dispose() { if (db != IntPtr.Zero) sqlite3_close(db); db = IntPtr.Zero; }
    void Check(int code)
    {
        if (code != 0) throw new InvalidOperationException(Marshal.PtrToStringUni(sqlite3_errmsg16(db)));
    }
    static string Field(IntPtr stmt, int i) { return Marshal.PtrToStringUni(sqlite3_column_text16(stmt, i)); }
    void Execute(string sql,Action<IntPtr> read,params object[] args)
    {
        IntPtr stmt;
        Check(sqlite3_prepare16_v2(db,sql,-1,out stmt,IntPtr.Zero));
        try {
            for(int i=0;i<args.Length;i++) {
                var bytes=args[i] as byte[];
                if(bytes!=null) Check(sqlite3_bind_blob(stmt,i+1,bytes,bytes.Length,new IntPtr(-1)));
                else Check(sqlite3_bind_text16(stmt,i+1,(string)args[i],-1,new IntPtr(-1)));
            }
            int rc;
            while((rc=sqlite3_step(stmt))==100) read(stmt);
            if(rc!=101) Check(rc);
        } finally { sqlite3_finalize(stmt); }
    }
    internal List<Entry> Run(string sql,params string[] args)
    {
        var rows=new List<Entry>();
        Execute(sql,stmt=>rows.Add(new Entry { Id=Field(stmt,0), Day=Field(stmt,1), Note=Field(stmt,2)=="1", Body=Field(stmt,3),
            Done=Field(stmt,4)=="1", Starred=Field(stmt,5)=="1", Rank=Field(stmt,6), Pictures=sqlite3_column_count(stmt)>7 ? sqlite3_column_int(stmt,7):0 }),args);
        return rows;
    }
    static byte[] Blob(IntPtr stmt,int limit)
    {
        int length=sqlite3_column_bytes(stmt,0);
        if(length<=0 || length>limit) return null;
        var bytes=new byte[length];
        Marshal.Copy(sqlite3_column_blob(stmt,0),bytes,0,length);
        return bytes;
    }
    internal List<Picture> Pictures(string itemId)
    {
        var pictures=new List<Picture>();
        Execute("SELECT thumbnail,id FROM attachments WHERE item_id=? ORDER BY id",stmt=>
            pictures.Add(new Picture { Id=Field(stmt,1), Thumbnail=Blob(stmt,128*1024) }),itemId);
        return pictures;
    }
    internal byte[] Original(string id)
    {
        byte[] data=null;
        Execute("SELECT data FROM attachments WHERE id=?",stmt=>data=Blob(stmt,Picture.MaxBytes),id);
        return data;
    }
    internal void Save(Entry row,string day,bool note,string body,IList<Picture> pictures,IList<string> removed)
    {
        if(pictures.Count>Picture.MaxCount) throw new ArgumentException("每条记录最多添加 5 张图片。");
        bool changed=removed.Count!=0;
        foreach(var picture in pictures) if(picture.Id==null) changed=true;
        if(changed) Run("SAVEPOINT edit_record");
        try {
            if(row==null) Add(day,note,body); else Edit(row,body);
            if(!changed) return;
            string id=row==null ? sqlite3_last_insert_rowid(db).ToString():row.Id;
            foreach(string old in removed) Run("DELETE FROM attachments WHERE item_id=? AND id=?",id,old);
            foreach(var picture in pictures) if(picture.Id==null)
                Execute("INSERT INTO attachments(item_id,thumbnail,data) VALUES(?,?,?)",null,id,picture.Thumbnail,picture.Data);
            Run("RELEASE edit_record");
        } catch {
            if(changed) { Run("ROLLBACK TO edit_record"); Run("RELEASE edit_record"); }
            throw;
        }
    }
    public void Add(string day, bool note, string body)
    {
        if (String.IsNullOrWhiteSpace(body)) throw new ArgumentException("请输入内容");
        Run("INSERT INTO items(day,note,body,position) SELECT ?,?,?,coalesce(max(coalesce(position,id)),0)+1 FROM items", day, note ? "1":"0", body.Trim());
    }
    public static string Today { get { return DateTime.Today.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture); } }
    public void Toggle(Entry e)
    {
        if(e.Note) Run("UPDATE items SET starred=1-starred WHERE id=? AND note=1",e.Id);
        else Run("UPDATE items SET done=1-done,completed_day=CASE WHEN done=0 THEN ? END WHERE id=? AND note=0",Today,e.Id);
    }
    public void Edit(Entry e, string text) { Run("UPDATE items SET body=? WHERE id=?", text, e.Id); }
    public void Delete(Entry e) { Run("DELETE FROM items WHERE id=?", e.Id); }
    public void Move(IList<Entry> rows,int from,int to)
    {
        if(from==to) return;
        // Rotate only the occupied slots, preserving filtered-out records and other pages.
        int step=to>from ? 1:-1;
        Run("BEGIN IMMEDIATE");
        try {
            for(int i=from;i!=to;i+=step)
                Run("UPDATE items SET position=? WHERE id=?",rows[i].Rank,rows[i+step].Id);
            Run("UPDATE items SET position=? WHERE id=?",rows[to].Rank,rows[from].Id);
            Run("COMMIT");
        } catch { Run("ROLLBACK"); throw; }
    }
    public const int PageSize = 80;
    const string select = "SELECT id,day,note,body,done,starred,coalesce(position,id) AS ordering,(SELECT count(*) FROM attachments WHERE item_id=items.id) FROM items ";
    internal List<Entry> DailyTasks(string day)
    {
        // Keep a single original record. The three disjoint groups can use separate indexes.
        return Run(select + "WHERE note=0 AND day=?1 UNION ALL " +
            select + "WHERE note=0 AND done=0 AND day<?1 UNION ALL " +
            select + "WHERE note=0 AND done=1 AND completed_day=?1 AND day<?1 ORDER BY day DESC,ordering DESC",day);
    }
    internal List<DateTime> HistoryDays()
    {
        return Run("SELECT '',day,0,'',0,0,0 FROM items GROUP BY day ORDER BY day DESC")
            .ConvertAll(row=>DateTime.ParseExact(row.Day,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture));
    }
    public List<Entry> Read(int tab, string day, string query, int page,string today=null)
    {
        string limit = " LIMIT 81 OFFSET " + (page * PageSize);
        if (tab == 0 && day==(today ?? Today)) return DailyTasks(day);
        if (tab == 0) return Run(select + "WHERE day=? AND note=0 ORDER BY ordering DESC", day);
        if (tab == 1) return Run(select + "WHERE note=1 ORDER BY starred DESC,ordering DESC" + limit);
        if (tab == 2) return Run("SELECT '',day,0,printf('任务 %d / %d     备忘 %d',sum(done),sum(1-note),sum(note)),0,0,0 FROM items GROUP BY day ORDER BY day DESC" + limit);
        if (tab == 3) return Run(select + "WHERE day=? ORDER BY note,starred DESC,ordering DESC", day);
        return Run(select + "WHERE instr(lower(body),lower(?))>0 ORDER BY starred DESC,id DESC" + limit, query);
    }
}
