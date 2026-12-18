using Microsoft.AspNetCore.Mvc;
using PhoneRepair.Api.Data;
using PhoneRepair.Api.Services;
namespace PhoneRepair.Api.Controllers;

public record RepairDto(int CustomerId, int? TechnicianId, string? DeviceBrand, string? DeviceModel, string? Imei, string? Color,
 string? Accessories, string? ConditionOnReceipt, string? Problem, string? Diagnosis, decimal LaborAmount, decimal Discount, string? Notes);
public record StatusDto(string? Status, string? Diagnosis);
public record AddPartDto(int PartId, decimal Quantity);

[ApiController, Route("api/repairs")]
public class RepairsController(SqlHelper db, AccountingService accounting) : ControllerBase
{
 // الترتيب المسموح للتقدم في الحالات (لا رجوع للخلف). الإلغاء حالة منفصلة.
 private static readonly string[] Flow = ["Received", "Diagnosed", "WaitingApproval", "InProgress", "Ready", "Delivered"];

 [HttpGet]
 public IActionResult Get() => Ok(db.Query(@"SELECT o.*, c.Name AS CustomerName, t.Name AS TechnicianName,
   (SELECT TOP 1 i.Id FROM Invoices i WHERE i.RepairOrderId=o.Id) AS InvoiceId
   FROM RepairOrders o
   JOIN Customers c ON c.Id=o.CustomerId
   LEFT JOIN Technicians t ON t.Id=o.TechnicianId
   ORDER BY o.CreatedAt DESC"));

 [HttpGet("{id:int}/parts")]
 public IActionResult Parts(int id) => Ok(db.Query(@"SELECT rp.*, p.Name AS PartName
   FROM RepairParts rp JOIN Parts p ON p.Id=rp.PartId WHERE rp.RepairOrderId=@id ORDER BY rp.Id", new { id }));

 [HttpPost]
 public IActionResult Create(RepairDto x)
 {
  if (string.IsNullOrWhiteSpace(x.Problem) || string.IsNullOrWhiteSpace(x.DeviceBrand) || string.IsNullOrWhiteSpace(x.DeviceModel) || x.LaborAmount < 0 || x.Discount < 0)
   return BadRequest("أكمل بيانات الجهاز والعطل والأجرة");
  return db.InTransaction<IActionResult>(() =>
  {
   if (!db.Exists("SELECT 1 FROM Customers WHERE Id=@id", new { id = x.CustomerId })) throw new BusinessException("العميل غير موجود");
   if (x.TechnicianId is not null && !db.Exists("SELECT 1 FROM Technicians WHERE Id=@id AND IsActive=1", new { id = x.TechnicianId }))
    throw new BusinessException("الفني غير موجود أو غير فعّال");
   var row = db.QueryOne(@"INSERT INTO RepairOrders(OrderNo,CustomerId,TechnicianId,DeviceBrand,DeviceModel,IMEI,Color,Accessories,
       ConditionOnReceipt,Problem,Diagnosis,Status,LaborAmount,Discount,Notes)
     OUTPUT INSERTED.*
     VALUES(@no,@c,@t,@b,@m,@imei,@col,@acc,@cond,@pr,@dx,N'Received',@l,@d,@notes)",
    new
    {
     no = AccountingService.NextNo("RO"), c = x.CustomerId, t = x.TechnicianId, b = x.DeviceBrand.Trim(), m = x.DeviceModel.Trim(),
     imei = x.Imei, col = x.Color, acc = x.Accessories, cond = x.ConditionOnReceipt, pr = x.Problem.Trim(), dx = x.Diagnosis,
     l = x.LaborAmount, d = x.Discount, notes = x.Notes
    })!;
   db.Audit("Create", "RepairOrder", row.Int("id"), row.Str("orderNo"));
   return Ok(row);
  });
 }

 [HttpPut("{id:int}/status")]
 public IActionResult SetStatus(int id, StatusDto r)
 {
  if (r.Status is null || (r.Status != "Cancelled" && !Flow.Contains(r.Status))) return BadRequest("حالة غير معروفة");
  return db.InTransaction<IActionResult>(() =>
  {
   var o = db.QueryOne("SELECT * FROM RepairOrders WHERE Id=@id", new { id });
   if (o is null) throw new BusinessException("أمر الصيانة غير موجود", 404);
   var cur = o.Str("status")!;
   if (cur is "Delivered" or "Cancelled") throw new BusinessException("لا يمكن تغيير حالة أمر مغلق");
   var hasInvoice = db.Exists("SELECT 1 FROM Invoices WHERE RepairOrderId=@id", new { id });

   if (r.Status == "Cancelled")
   {
    if (hasInvoice) throw new BusinessException("لا يمكن إلغاء أمر صدرت له فاتورة");
    ReturnPartsToStock(id);
   }
   else
   {
    if (Array.IndexOf(Flow, r.Status) < Array.IndexOf(Flow, cur)) throw new BusinessException("لا يمكن إرجاع حالة الأمر إلى مرحلة سابقة");
    if (r.Status == "Delivered" && !hasInvoice) throw new BusinessException("أصدر الفاتورة قبل تسليم الجهاز");
   }

   db.Exec(@"UPDATE RepairOrders SET Status=@s, Diagnosis=COALESCE(@dx,Diagnosis),
      DeliveredAt=CASE WHEN @s=N'Delivered' THEN SYSUTCDATETIME() ELSE DeliveredAt END WHERE Id=@id",
    new { s = r.Status, dx = r.Diagnosis, id });
   db.Audit("Status", "RepairOrder", id, $"{cur} -> {r.Status}");
   return Ok(db.QueryOne("SELECT * FROM RepairOrders WHERE Id=@id", new { id }));
  });
 }

 [HttpPost("{id:int}/parts")]
 public IActionResult AddPart(int id, AddPartDto r)
 {
  if (r.Quantity <= 0) return BadRequest("الكمية يجب أن تكون أكبر من صفر");
  return db.InTransaction<IActionResult>(() =>
  {
   var order = db.QueryOne("SELECT * FROM RepairOrders WHERE Id=@id", new { id });
   var part = db.QueryOne("SELECT * FROM Parts WHERE Id=@id", new { id = r.PartId });
   if (order is null || part is null) throw new BusinessException("أمر الصيانة أو القطعة غير موجود", 404);
   if (order.Str("status") is "Delivered" or "Cancelled") throw new BusinessException("أمر الصيانة مغلق");
   if (db.Exists("SELECT 1 FROM Invoices WHERE RepairOrderId=@id", new { id }))
    throw new BusinessException("صدرت فاتورة لهذا الأمر، لا يمكن إضافة قطع بعد الفاتورة");
   if (!(bool)part["isActive"]!) throw new BusinessException("القطعة غير فعّالة");

   // شرط Quantity>=@q يحمي من الرصيد السالب حتى لو تغيّر الرصيد
   var updated = db.Exec("UPDATE Parts SET Quantity=Quantity-@q WHERE Id=@p AND Quantity>=@q", new { q = r.Quantity, p = r.PartId });
   if (updated == 0) throw new BusinessException("الرصيد غير كافٍ");

   var cost = part.Dec("purchaseCost");
   db.Exec(@"INSERT INTO RepairParts(RepairOrderId,PartId,Quantity,UnitCost,UnitPrice) VALUES(@o,@p,@q,@c,@pr)",
    new { o = id, p = r.PartId, q = r.Quantity, c = cost, pr = part.Dec("salePrice") });
   db.Exec(@"INSERT INTO StockMovements(PartId,MovementType,Quantity,UnitCost,SourceType,SourceId)
     VALUES(@p,N'REPAIR_OUT',@q,@c,N'Repair',@o)", new { p = r.PartId, q = r.Quantity, c = cost, o = id });

   // قيد التكلفة: مدين تكلفة قطع الغيار 5000 / دائن المخزون 1100
   var value = Math.Round(r.Quantity * cost, 2);
   if (value > 0) accounting.Post("صرف قطعة لأمر " + order.Str("orderNo"), "RepairPart", id, ("5000", value, 0), ("1100", 0, value));
   db.Audit("AddPart", "RepairOrder", id, $"part={r.PartId} qty={r.Quantity}");
   return Ok(new { message = "تم صرف القطعة", remaining = part.Dec("quantity") - r.Quantity });
  });
 }

 /// عند إلغاء الأمر: ترجع القطع المصروفة للمخزون ويُعكس قيد التكلفة.
 private void ReturnPartsToStock(int orderId)
 {
  decimal total = 0;
  foreach (var u in db.Query("SELECT PartId, Quantity, UnitCost FROM RepairParts WHERE RepairOrderId=@id", new { id = orderId }))
  {
   db.Exec("UPDATE Parts SET Quantity=Quantity+@q WHERE Id=@p", new { q = u.Dec("quantity"), p = u.Int("partId") });
   db.Exec(@"INSERT INTO StockMovements(PartId,MovementType,Quantity,UnitCost,SourceType,SourceId)
     VALUES(@p,N'REPAIR_RETURN',@q,@c,N'Repair',@o)", new { p = u.Int("partId"), q = u.Dec("quantity"), c = u.Dec("unitCost"), o = orderId });
   total += Math.Round(u.Dec("quantity") * u.Dec("unitCost"), 2);
  }
  if (total > 0) accounting.Post("إرجاع قطع أمر صيانة ملغي", "RepairCancel", orderId, ("1100", total, 0), ("5000", 0, total));
 }
}
