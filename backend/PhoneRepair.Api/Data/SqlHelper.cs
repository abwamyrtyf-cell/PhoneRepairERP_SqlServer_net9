using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace PhoneRepair.Api.Data;

/// خطأ في قواعد العمل (يُحوَّل إلى رد 400 أو 404 ويُلغي المعاملة الجارية).
public class BusinessException(string message, int status = 400) : Exception(message)
{
    public int Status { get; } = status;
}

/// خطأ قادم من SQL Server أو من قناة الاتصال به.
public class SqlHelperException(string message, int? number = null) : Exception(message)
{
    public int? Number { get; } = number;
}

/// صف نتيجة: مفاتيحه camelCase (مثل orderNo) وقيمه long أو decimal أو string أو bool أو null.
public class Row : Dictionary<string, object?>
{
    public int Int(string key) => Convert.ToInt32(this[key]);
    public decimal Dec(string key) => Convert.ToDecimal(this[key]);
    public string? Str(string key) => this[key]?.ToString();
    public bool IsNull(string key) => this[key] is null;
}

/// طبقة الوصول إلى SQL Server بدون أي حزمة NuGet.
/// الفكرة: .NET لا يحتوي مشغّل SQL Server مدمجاً، لكن Windows PowerShell 5.1 (مثبّت مع ويندوز) يحتوي System.Data.SqlClient،
/// فنشغّل عملية PowerShell واحدة دائمة ونتخاطب معها بسطور JSON. الاستعلامات كلها بمعاملات (Parameters) فلا يوجد حقن SQL.
/// كل الطلبات تُنفَّذ واحداً تلو الآخر (lock) فلا توجد سباقات على المخزون أو الأرصدة.
/// لاحقاً، عند توفر Microsoft.Data.SqlClient يكفي استبدال الجزء الداخلي (Call) دون تغيير بقية المشروع.
public sealed class SqlHelper : IDisposable
{
    private readonly object _gate = new();
    private readonly string _connectionString;
    private Process? _proc;
    private string _lastErr = "";
    private int _txDepth;

    public SqlHelper(IConfiguration cfg)
    {
        _connectionString = cfg.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection غير موجود في appsettings.json");
    }

    // ---------- واجهة الاستخدام ----------

    public List<Row> Query(string sql, object? args = null)
    {
        var res = Call(new Dictionary<string, object?> { ["op"] = "query", ["sql"] = sql, ["params"] = ToParams(args) });
        var list = new List<Row>();
        foreach (var r in res.GetProperty("rows").EnumerateArray())
        {
            var row = new Row();
            foreach (var p in r.EnumerateObject())
                row[JsonNamingPolicy.CamelCase.ConvertName(p.Name)] = ToValue(p.Value);
            list.Add(row);
        }
        return list;
    }

    public Row? QueryOne(string sql, object? args = null) => Query(sql, args).FirstOrDefault();

    public bool Exists(string sql, object? args = null) => Query(sql, args).Count > 0;

    public T? Scalar<T>(string sql, object? args = null)
    {
        var row = QueryOne(sql, args);
        if (row is null || row.Count == 0) return default;
        var v = row.Values.First();
        return v is null ? default : (T)Convert.ChangeType(v, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
    }

    /// ينفّذ أمراً (INSERT/UPDATE/DELETE) ويرجع عدد الصفوف المتأثرة.
    public int Exec(string sql, object? args = null)
    {
        var res = Call(new Dictionary<string, object?> { ["op"] = "exec", ["sql"] = sql, ["params"] = ToParams(args) });
        return res.GetProperty("affected").GetInt32();
    }

    /// ينفّذ INSERT يحتوي OUTPUT INSERTED.Id ويرجع الرقم الجديد.
    public int Insert(string sql, object? args = null) => Query(sql, args)[0].Int("id");

    public void Audit(string action, string entity, int? entityId, string? details = null) =>
        Exec("INSERT INTO AuditLogs(Action,Entity,EntityId,Details) VALUES(@a,@e,@i,@d)",
            new { a = action, e = entity, i = entityId, d = details });

    /// ينفّذ العمل داخل معاملة واحدة: عند أي استثناء يتم التراجع عن كل شيء.
    public T InTransaction<T>(Func<T> work)
    {
        lock (_gate)
        {
            if (_txDepth > 0) return work();
            Call(new Dictionary<string, object?> { ["op"] = "begin" });
            _txDepth = 1;
            try
            {
                var result = work();
                Call(new Dictionary<string, object?> { ["op"] = "commit" });
                return result;
            }
            catch
            {
                try { Call(new Dictionary<string, object?> { ["op"] = "rollback" }); } catch { /* تجاهل */ }
                throw;
            }
            finally { _txDepth = 0; }
        }
    }

    public void Dispose() => KillWorker();

    // ---------- القناة الداخلية ----------

    private static Dictionary<string, object?>? ToParams(object? args)
    {
        if (args is null) return null;
        var d = new Dictionary<string, object?>();
        if (args is IDictionary<string, object?> src)
        {
            foreach (var kv in src) d["@" + kv.Key] = kv.Value;
            return d;
        }
        foreach (var p in args.GetType().GetProperties()) d["@" + p.Name] = p.GetValue(args);
        return d;
    }

    private static object? ToValue(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => e.TryGetInt64(out var l) ? l : e.GetDecimal(),
        _ => e.GetString()
    };

    private JsonElement Call(Dictionary<string, object?> req)
    {
        lock (_gate)
        {
            EnsureStarted();
            var proc = _proc!;
            string? resp;
            try
            {
                proc.StandardInput.WriteLine(JsonSerializer.Serialize(req));
                proc.StandardInput.Flush();
                do { resp = proc.StandardOutput.ReadLine(); }
                while (resp is not null && !resp.StartsWith('{'));
            }
            catch (IOException) { resp = null; }

            if (resp is null)
            {
                KillWorker();
                throw new SqlHelperException("توقفت قناة الاتصال بـ SQL Server. " + _lastErr);
            }

            using var doc = JsonDocument.Parse(resp);
            var root = doc.RootElement.Clone();
            if (!root.GetProperty("ok").GetBoolean())
            {
                int? num = root.TryGetProperty("number", out var n) && n.ValueKind == JsonValueKind.Number ? n.GetInt32() : null;
                throw new SqlHelperException(root.GetProperty("error").GetString() ?? "خطأ في قاعدة البيانات", num);
            }
            return root;
        }
    }

    private void EnsureStarted()
    {
        if (_proc is { HasExited: false }) return;
        KillWorker();

        var script = Path.Combine(Path.GetTempPath(), "phonerepair_sql_worker.ps1");
        File.WriteAllText(script, WorkerScript, new UTF8Encoding(true));

        var psi = new ProcessStartInfo("powershell.exe")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script })
            psi.ArgumentList.Add(a);

        Process p;
        try { p = Process.Start(psi)!; }
        catch (Exception ex)
        {
            throw new SqlHelperException("تعذر تشغيل powershell.exe (يلزم للاتصال بـ SQL Server دون حزم خارجية): " + ex.Message);
        }
        p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) _lastErr = e.Data; };
        p.BeginErrorReadLine();
        _proc = p;

        try { Call(new Dictionary<string, object?> { ["op"] = "open", ["conn"] = _connectionString }); }
        catch { KillWorker(); throw; }
    }

    private void KillWorker()
    {
        try { _proc?.Kill(true); } catch { /* تجاهل */ }
        try { _proc?.Dispose(); } catch { /* تجاهل */ }
        _proc = null;
    }

    // سكربت العامل (ASCII فقط ليقرأه Windows PowerShell 5.1 بدون مشاكل ترميز)
    private const string WorkerScript = """
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.Data
Add-Type -AssemblyName System.Web.Extensions

$ser = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$ser.MaxJsonLength = [int]::MaxValue
$utf8 = New-Object System.Text.UTF8Encoding($false)
$in = New-Object System.IO.StreamReader([Console]::OpenStandardInput(), $utf8)
$out = New-Object System.IO.StreamWriter([Console]::OpenStandardOutput(), $utf8)
$out.AutoFlush = $true
$conn = $null
$tx = $null

function Send-Reply($obj) { $out.WriteLine($ser.Serialize($obj)) }

function Convert-Value($v) {
  if ($v -is [System.DBNull]) { return $null }
  if ($v -is [datetime]) { return $v.ToString('yyyy-MM-ddTHH:mm:ss.fffffff', [System.Globalization.CultureInfo]::InvariantCulture) }
  return $v
}

function New-Cmd($req) {
  $cmd = $conn.CreateCommand()
  $cmd.CommandText = $req['sql']
  $cmd.CommandTimeout = 30
  if ($tx -ne $null) { $cmd.Transaction = $tx }
  $p = $req['params']
  if ($p -ne $null) {
    foreach ($k in $p.Keys) {
      $val = $p[$k]
      if ($val -eq $null) { $val = [System.DBNull]::Value }
      [void]$cmd.Parameters.AddWithValue($k, $val)
    }
  }
  return $cmd
}

while ($true) {
  $line = $in.ReadLine()
  if ($line -eq $null) { break }
  if ($line.Trim().Length -eq 0) { continue }
  try {
    $req = $ser.DeserializeObject($line)
    $op = $req['op']
    if ($op -eq 'open') {
      $conn = New-Object System.Data.SqlClient.SqlConnection($req['conn'])
      $conn.Open()
      Send-Reply @{ ok = $true }
    }
    elseif ($op -eq 'begin') {
      if ($tx -ne $null) { try { $tx.Rollback() } catch { } ; $tx = $null }
      $tx = $conn.BeginTransaction()
      Send-Reply @{ ok = $true }
    }
    elseif ($op -eq 'commit') {
      $tx.Commit()
      $tx = $null
      Send-Reply @{ ok = $true }
    }
    elseif ($op -eq 'rollback') {
      if ($tx -ne $null) { try { $tx.Rollback() } catch { } ; $tx = $null }
      Send-Reply @{ ok = $true }
    }
    elseif ($op -eq 'query') {
      $cmd = New-Cmd $req
      $rd = $cmd.ExecuteReader()
      $rows = [System.Collections.ArrayList]::new()
      try {
        while ($rd.Read()) {
          $row = @{}
          for ($i = 0; $i -lt $rd.FieldCount; $i++) {
            $row[$rd.GetName($i)] = Convert-Value $rd.GetValue($i)
          }
          [void]$rows.Add($row)
        }
      } finally { $rd.Dispose() }
      Send-Reply @{ ok = $true; rows = $rows }
    }
    elseif ($op -eq 'exec') {
      $cmd = New-Cmd $req
      $n = $cmd.ExecuteNonQuery()
      Send-Reply @{ ok = $true; affected = $n }
    }
    else {
      Send-Reply @{ ok = $false; error = ('unknown op: ' + $op); number = 0 }
    }
  }
  catch {
    $e = $_.Exception
    while ($e -ne $null -and -not ($e -is [System.Data.SqlClient.SqlException]) -and $e.InnerException -ne $null) { $e = $e.InnerException }
    $num = 0
    if ($e -is [System.Data.SqlClient.SqlException]) { $num = $e.Number }
    Send-Reply @{ ok = $false; error = $e.Message; number = $num }
  }
}
""";
}

