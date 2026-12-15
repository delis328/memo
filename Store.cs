using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

class Entry
{
    public string Id, Day, Body;
    public bool Note, Done;
    public override string ToString() { return Body; }
}

sealed class Store : IDisposable
{
    const string Lib = "winsqlite3.dll";
    [DllImport(Lib)] static extern int sqlite3_open16([MarshalAs(UnmanagedType.LPWStr)] string file, out IntPtr db);
    [DllImport(Lib)] static extern int sqlite3_prepare16_v2(IntPtr db, [MarshalAs(UnmanagedType.LPWStr)] string sql, int size, out IntPtr stmt, IntPtr tail);
    [DllImport(Lib)] static extern int sqlite3_bind_text16(IntPtr stmt, int index, [MarshalAs(UnmanagedType.LPWStr)] string value, int size, IntPtr destructor);
    [DllImport(Lib)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib)] static extern IntPtr sqlite3_column_text16(IntPtr stmt, int col);
    [DllImport(Lib)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
    [DllImport(Lib)] static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Lib)] static extern int sqlite3_close(IntPtr db);
    IntPtr db;

    public Store(string file)
    {
        try {
            Check(sqlite3_open16(file, out db));
            Run("CREATE TABLE IF NOT EXISTS items(id INTEGER PRIMARY KEY, day TEXT NOT NULL, note INTEGER NOT NULL, body TEXT NOT NULL, done INTEGER NOT NULL DEFAULT 0)");
            Run("CREATE INDEX IF NOT EXISTS by_day ON items(day, note)");
            Run("CREATE INDEX IF NOT EXISTS by_kind ON items(note, day)");
        } catch { Dispose(); throw; }
    }
    public void Dispose() { if (db != IntPtr.Zero) sqlite3_close(db); db = IntPtr.Zero; }
    void Check(int code)
    {
        if (code != 0) throw new InvalidOperationException(Marshal.PtrToStringUni(sqlite3_errmsg16(db)));
    }
    static string Field(IntPtr stmt, int i) { return Marshal.PtrToStringUni(sqlite3_column_text16(stmt, i)); }
    internal List<Entry> Run(string sql, params string[] args)
    {
        IntPtr stmt;
        Check(sqlite3_prepare16_v2(db, sql, -1, out stmt, IntPtr.Zero));
        try {
            for (int i = 0; i < args.Length; i++)
                Check(sqlite3_bind_text16(stmt, i+1, args[i], -1, new IntPtr(-1)));
            var rows = new List<Entry>();
            int rc;
            while ((rc = sqlite3_step(stmt)) == 100)
                rows.Add(new Entry { Id = Field(stmt,0), Day = Field(stmt,1), Note = Field(stmt,2)=="1", Body = Field(stmt,3), Done = Field(stmt,4)=="1" });
            if (rc != 101) Check(rc);
            return rows;
        } finally { sqlite3_finalize(stmt); }
    }
    public void Add(string day, bool note, string body)
    {
        if (String.IsNullOrWhiteSpace(body)) throw new ArgumentException("请输入内容");
        Run("INSERT INTO items(day,note,body) VALUES(?,?,?)", day, note ? "1":"0", body.Trim());
    }
    public void Toggle(Entry e) { Run("UPDATE items SET done=1-done WHERE id=? AND note=0", e.Id); }
    public void Edit(Entry e, string text) { Run("UPDATE items SET body=? WHERE id=?", text, e.Id); }
    public void Delete(Entry e) { Run("DELETE FROM items WHERE id=?", e.Id); }
    public const int PageSize = 80;
    public List<Entry> Read(int tab, string day, string query, int page)
    {
        const string select = "SELECT id,day,note,body,done FROM items ";
        string limit = " LIMIT 81 OFFSET " + (page * PageSize);
        if (tab == 0) return Run(select + "WHERE day=? AND note=0 ORDER BY id DESC", day);
        if (tab == 1) return Run(select + "WHERE note=1 ORDER BY day DESC,id DESC" + limit);
        if (tab == 2) return Run("SELECT '',day,0,printf('任务 %d / %d     备忘 %d',sum(done),sum(1-note),sum(note)),0 FROM items GROUP BY day ORDER BY day DESC" + limit);
        if (tab == 3) return Run(select + "WHERE day=? ORDER BY note,id DESC", day);
        return Run(select + "WHERE instr(lower(body),lower(?))>0 ORDER BY id DESC" + limit, query);
    }
}
