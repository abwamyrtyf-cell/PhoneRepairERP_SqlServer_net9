using PhoneRepair.Api.Data;
namespace PhoneRepair.Api.Services;

public class AccountingService(SqlHelper db)
{
 private static int _seq;

 /// رقم مستند فريد مثل INV-20261218120000123-001
 public static string NextNo(string prefix) =>
  $"{prefix}-{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Interlocked.Increment(ref _seq) % 1000:D3}";

 /// يرحّل قيداً متوازناً. تُستدعى داخل db.InTransaction. الأسطر الصفرية تُهمل.
 public int Post(string description, string source, int sourceId, params (string code, decimal debit, decimal credit)[] lines)
 {
  lines = lines.Where(l => l.debit != 0 || l.credit != 0).ToArray();
  if (lines.Length < 2) throw new BusinessException("القيد يحتاج طرفين على الأقل");
  if (lines.Sum(x => x.debit) != lines.Sum(x => x.credit)) throw new InvalidOperationException("القيد غير متوازن");

  var map = db.Query("SELECT Id, Code FROM Accounts").ToDictionary(r => r.Str("code")!, r => r.Int("id"));
  foreach (var l in lines)
   if (!map.ContainsKey(l.code)) throw new BusinessException($"الحساب {l.code} غير موجود في دليل الحسابات");

  var entryId = db.Insert(
   "INSERT INTO JournalEntries(EntryNo,Description,SourceType,SourceId,IsPosted) OUTPUT INSERTED.Id VALUES(@no,@d,@s,@sid,1)",
   new { no = NextNo("JE"), d = description, s = source, sid = sourceId });
  foreach (var l in lines)
   db.Exec("INSERT INTO JournalLines(JournalEntryId,AccountId,Debit,Credit) VALUES(@e,@a,@d,@c)",
    new { e = entryId, a = map[l.code], d = l.debit, c = l.credit });
  return entryId;
 }
}
