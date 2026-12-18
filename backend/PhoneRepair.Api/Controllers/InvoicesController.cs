using Microsoft.AspNetCore.Mvc;
using PhoneRepair.Api.Data;
using PhoneRepair.Api.Services;
namespace PhoneRepair.Api.Controllers;

public record PaymentDto(decimal Amount, string? Method, string? Reference);

[ApiController, Route("api/invoices")]
public class InvoicesController(SqlHelper db, AccountingService accounting) : ControllerBase
{
 [HttpGet]
 public IActionResult Get() => Ok(db.Query(@"SELECT i.*, i.Total-i.Paid AS Remaining, o.OrderNo, c.Name AS CustomerName
   FROM Invoices i
   JOIN RepairOrders o ON o.Id=i.RepairOrderId
   JOIN Customers c ON c.Id=o.CustomerId
   ORDER BY i.InvoiceDate DESC"));

 /// الفاتورة تُصدر لأمر بحالة Ready فقط.
 /// القيد: مدين ذمم العملاء 1200 (+ الخصومات 4050) / دائن إيراد الأجور 4000 وإيراد القطع 4100.
 [HttpPost("from-repair/{repairId:int}")]
 public IActionResult CreateFromRepair(int repairId)
 {
  return db.InTransaction<IActionResult>(() =>
  {
   var r = db.QueryOne("SELECT * FROM RepairOrders WHERE Id=@id", new { id = repairId });
   if (r is null) throw new BusinessException("أمر الصيانة غير موجود", 404);
   if (db.Exists("SELECT 1 FROM Invoices WHERE RepairOrderId=@id", new { id = repairId })) throw new BusinessException("صدرت فاتورة لهذا الأمر مسبقاً");
   if (r.Str("status") == "Cancelled") throw new BusinessException("الأمر ملغي");
   if (r.Str("status") != "Ready") throw new BusinessException("يجب أن تكون حالة الأمر «جاهز» (Ready) قبل إصدار الفاتورة");

   var labor = r.Dec("laborAmount");
   var discount = r.Dec("discount");
   var partsTotal = db.Query("SELECT Quantity, UnitPrice FROM RepairParts WHERE RepairOrderId=@id", new { id = repairId })
    .Sum(x => Math.Round(x.Dec("quantity") * x.Dec("unitPrice"), 2));
   var gross = labor + partsTotal;
   if (discount > gross) throw new BusinessException("الخصم أكبر من الإجمالي");
   var total = gross - discount;
   if (total <= 0) throw new BusinessException("إجمالي الفاتورة صفر؛ حدد أجرة الصيانة أو أضف قطعاً");

   if (discount > 0 && !db.Exists("SELECT 1 FROM Accounts WHERE Code=N'4050'"))
    throw new BusinessException("أضف حساب خصومات المبيعات 4050 قبل إصدار فواتير بخصم");

   var invoice = db.QueryOne(@"INSERT INTO Invoices(InvoiceNo,RepairOrderId,LaborTotal,PartsTotal,Discount,Total)
     OUTPUT INSERTED.* VALUES(@no,@o,@l,@p,@d,@t)",
    new { no = AccountingService.NextNo("INV"), o = repairId, l = labor, p = partsTotal, d = discount, t = total })!;

   accounting.Post("فاتورة صيانة " + invoice.Str("invoiceNo"), "Invoice", invoice.Int("id"),
    ("1200", total, 0), ("4050", discount, 0), ("4000", 0, labor), ("4100", 0, partsTotal));
   db.Audit("Create", "Invoice", invoice.Int("id"), invoice.Str("invoiceNo"));
   return Ok(invoice);
  });
 }

 /// التحصيل: مدين الصندوق 1000 / دائن ذمم العملاء 1200.
 [HttpPost("{id:int}/payments")]
 public IActionResult Pay(int id, PaymentDto p)
 {
  var amount = Math.Round(p.Amount, 2);
  if (amount <= 0) return BadRequest("قيمة الدفعة يجب أن تكون أكبر من صفر");
  var method = string.IsNullOrWhiteSpace(p.Method) ? "Cash" : p.Method.Trim();
  if (method.Length > 20) return BadRequest("طريقة الدفع طويلة");
  return db.InTransaction<IActionResult>(() =>
  {
   var inv = db.QueryOne("SELECT * FROM Invoices WHERE Id=@id", new { id });
   if (inv is null) throw new BusinessException("الفاتورة غير موجودة", 404);
   var total = inv.Dec("total");
   var paid = inv.Dec("paid");
   if (paid + amount > total) throw new BusinessException("الدفعة أكبر من المبلغ المتبقي");

   var payment = db.QueryOne("INSERT INTO Payments(InvoiceId,Amount,Method,Reference) OUTPUT INSERTED.* VALUES(@i,@a,@m,@r)",
    new { i = id, a = amount, m = method, r = p.Reference })!;
   var newPaid = paid + amount;
   var status = newPaid == total ? "Paid" : "Partial";
   db.Exec("UPDATE Invoices SET Paid=@p, Status=@s WHERE Id=@id", new { p = newPaid, s = status, id });
   accounting.Post("تحصيل فاتورة " + inv.Str("invoiceNo"), "Payment", payment.Int("id"), ("1000", amount, 0), ("1200", 0, amount));
   db.Audit("Payment", "Invoice", id, $"{amount} {method}");
   return Ok(new { payment, remaining = total - newPaid, status });
  });
 }
}
