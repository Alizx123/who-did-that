using System.Globalization;
using Microsoft.Data.Sqlite;

namespace WhoDidThat.Core;

public record Health(double Hours, double LongestHours, double CpuPercent, double PeakMb, int Runs, int Crashes, int Errors);

/// <summary>The history on this PC. One file, one lock: the recorder writes rarely.</summary>
public class Store : IDisposable
{
    readonly SqliteConnection db;
    readonly object gate = new();
    long run;

    public Store(string file, bool readOnly = false)
    {
        db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false, Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate }.ToString());
        db.Open();
        if (!readOnly) Do("""
            CREATE TABLE IF NOT EXISTS incidents(id INTEGER PRIMARY KEY, time TEXT NOT NULL, kind TEXT NOT NULL, app TEXT, path TEXT, startedBy TEXT, task TEXT, script TEXT, victim TEXT, fullscreen INTEGER NOT NULL, confidence TEXT NOT NULL, why TEXT, lasted REAL);
            CREATE INDEX IF NOT EXISTS byTime ON incidents(time);
            CREATE TABLE IF NOT EXISTS verdicts(day TEXT, verdict TEXT, n INTEGER NOT NULL, PRIMARY KEY(day, verdict));
            CREATE TABLE IF NOT EXISTS runs(id INTEGER PRIMARY KEY, started TEXT, beat TEXT, awake REAL NOT NULL DEFAULT 0, cpu REAL NOT NULL DEFAULT 0, cores INTEGER, peak REAL NOT NULL DEFAULT 0, ended TEXT);
            CREATE TABLE IF NOT EXISTS errors(time TEXT, place TEXT, type TEXT);
            """);
    }

    static string At(DateTime t) => t.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
    static DateTime From(string s) => DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    SqliteCommand Command(string sql, object[] values)
    {
        var c = db.CreateCommand(); c.CommandText = sql;
        for (int i = 0; i < values.Length; i++) c.Parameters.AddWithValue("$" + (i + 1), values[i] ?? DBNull.Value);
        return c;
    }
    int Do(string sql, params object[] values) { lock (gate) { using var c = Command(sql, values); return c.ExecuteNonQuery(); } }
    object One(string sql, params object[] values) { lock (gate) { using var c = Command(sql, values); return c.ExecuteScalar() is var r && r is DBNull ? null : r; } }

    public void Add(Incident i)
    {
        lock (gate)
        {
            Do("INSERT INTO incidents(time,kind,app,path,startedBy,task,script,victim,fullscreen,confidence,why,lasted) VALUES($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)",
                At(i.Time), i.Kind.ToString(), i.App, i.Path, i.StartedBy, i.Task, i.Script, i.Victim, i.Fullscreen ? 1 : 0, i.Confidence.ToString(), i.Why, i.Lasted);
            i.Id = (long)One("SELECT last_insert_rowid()");
        }
    }

    public void Update(Incident i) => Do("UPDATE incidents SET kind=$2, startedBy=$3, task=$4, script=$5, lasted=$6, confidence=$7, why=$8 WHERE id=$1", i.Id, i.Kind.ToString(), i.StartedBy, i.Task, i.Script, i.Lasted, i.Confidence.ToString(), i.Why);

    public bool Has(IncidentKind kind, DateTime time) => One("SELECT 1 FROM incidents WHERE kind=$1 AND time=$2", kind.ToString(), At(time)) != null;

    public List<Incident> Since(DateTime from)
    {
        lock (gate)
        {
            using var c = Command("SELECT id,time,kind,app,path,startedBy,task,script,victim,fullscreen,confidence,why,lasted FROM incidents WHERE time>=$1 ORDER BY time DESC", [At(from)]);
            using var r = c.ExecuteReader(); var all = new List<Incident>();
            string S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
            while (r.Read()) all.Add(new Incident { Id = r.GetInt64(0), Time = From(r.GetString(1)), Kind = Enum.Parse<IncidentKind>(r.GetString(2)), App = S(3), Path = S(4), StartedBy = S(5), Task = S(6), Script = S(7), Victim = S(8), Fullscreen = r.GetInt64(9) != 0, Confidence = Enum.Parse<Confidence>(r.GetString(10)), Why = S(11), Lasted = r.IsDBNull(12) ? null : r.GetDouble(12) });
            return all;
        }
    }

    /// <summary>Only counts, to know how many normal switches passed without accusing anybody.</summary>
    public void Count(FocusVerdict v, DateTime time) => Do("INSERT INTO verdicts VALUES($1,$2,1) ON CONFLICT DO UPDATE SET n=n+1", time.ToString("yyyy-MM-dd"), v.ToString());
    public Dictionary<string, long> Counts()
    {
        lock (gate)
        {
            using var c = Command("SELECT verdict, SUM(n) FROM verdicts GROUP BY verdict", []); using var r = c.ExecuteReader(); var all = new Dictionary<string, long>();
            while (r.Read()) all[r.GetString(0)] = r.GetInt64(1);
            return all;
        }
    }

    public void Error(string place, Exception ex) => Do("INSERT INTO errors VALUES($1,$2,$3)", At(DateTime.UtcNow), place, ex.GetType().Name);

    public void Forget(DateTime before) => Do("DELETE FROM incidents WHERE time<$1", At(before));

    public void Clean(DateTime before)
    {
        Forget(before);
        Do("DELETE FROM errors WHERE time<$1", At(before));
        Do("DELETE FROM verdicts WHERE day<$1", before.ToString("yyyy-MM-dd"));
        Do("DELETE FROM runs WHERE beat<$1", At(before));
    }

    /// <summary>Starts a run. One that never said goodbye crashed, unless the PC itself went down after its last sign of life.</summary>
    public void Begin(DateTime now, DateTime boot, int cores)
    {
        Do("UPDATE runs SET ended=CASE WHEN beat<$1 THEN 'power' ELSE 'crash' END WHERE ended IS NULL", At(boot));
        lock (gate) { Do("INSERT INTO runs(started,beat,cores) VALUES($1,$1,$2)", At(now), cores); run = (long)One("SELECT last_insert_rowid()"); }
    }
    public void Beat(DateTime now, double awakeSeconds, double cpuSeconds, double mb) => Do("UPDATE runs SET beat=$2, awake=$3, cpu=$4, peak=MAX(peak,$5) WHERE id=$1", run, At(now), awakeSeconds, cpuSeconds, mb);
    public void End() => Do("UPDATE runs SET ended='clean' WHERE id=$1", run);

    public Health Health()
    {
        lock (gate)
        {
            double D(string sql) => Convert.ToDouble(One(sql) ?? 0.0);
            return new(D("SELECT SUM(awake) FROM runs") / 3600, D("SELECT MAX(awake) FROM runs") / 3600, D("SELECT 100*SUM(cpu)/NULLIF(SUM(awake*cores),0) FROM runs"), D("SELECT MAX(peak) FROM runs"),
                (int)D("SELECT COUNT(*) FROM runs"), (int)D("SELECT COUNT(*) FROM runs WHERE ended='crash'"), (int)D("SELECT COUNT(*) FROM errors"));
        }
    }

    public void Dispose() => db.Dispose();
}
