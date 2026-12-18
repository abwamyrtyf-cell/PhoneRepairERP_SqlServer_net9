using Microsoft.AspNetCore.Mvc;
using PhoneRepair.Api.Data;
using PhoneRepair.Api.Services;
namespace PhoneRepair.Api.Controllers;

public record PartDto(string? Sku, string? Name, decimal PurchaseCost, decimal SalePrice, decimal Quantity, decimal ReorderLevel);
public record PurchaseDto(decimal Quantity, decimal UnitCost, string? PaymentMethod);

[ApiController, Route("api/parts")]
public class PartsController(SqlHelper db, AccountingService accounting) : ControllerBase
{
 [HttpGet]
 public IActionResult Get() => Ok(db.Query(@"SELECT *,
   CAST(CASE WHEN ReorderLevel>0 AND Quantity<=ReorderLevel THEN 1 ELSE 0 END AS BIT) AS LowStock
   FROM Parts ORDER BY Name"));

 /// إضافة قطعة. الكمية المدخلة هنا تُعتبر رصيداً افتتاحياً: مدين المخزون 1100 / دائن رأس المال 3000.
 [HttpPost]
 public IActionResult Create(PartDto x)
 {
  if (string.IsNullOrWhiteSpace(x.Name) || x.PurchaseCost < 0 || x.SalePrice < 0 || x.Quantity < 0 || x.ReorderLevel < 0)
   return BadRequest("بيانات القطعة أو الكمية أو السعر غير صحيحة");
  var sku = string.IsNullOrWhiteSpace(x.Sku) ? null : x.Sku.Trim();
  return db.InTransaction<IActionResult>(() =>
  {
   if (sku is not null && db.Exists("SELECT 1 FROM Parts WHERE Sku=@s", new { s = sku }))
    throw new BusinessException("رمز القطعة (SKU) مستخدم مسبقاً");
   var row = db.QueryOne(@"INSERT INTO Parts(Sku,Name,PurchaseCost,SalePrice,Quantity,ReorderLevel) OUTPUT INSERTED.*
     VALUES(@sku,@n,@c,@p,@q,@r)",
    new { sku, n = x.Name.Trim(), c = x.PurchaseCost, p = x.SalePrice, q = x.Quantity, r = x.ReorderLevel })!;
   var partId = row.Int("id");
   if (x.Quantity > 0)
   {
    db.Exec(@"INSERT INTO StockMovements(PartId,MovementType,Quantity,UnitCost,SourceType,SourceId)
      VALUES(@p,N'OPENING',@q,@c,N'Part',@p)", new { p = partId, q = x.Quantity, c = x.PurchaseCost });
    var value = Math.Round(x.Quantity * x.PurchaseCost, 2);
    if (value > 0) accounting.Post("رصيد افتتاحي للقطعة " + x.Name.Trim(), "PartOpening", partId, ("1100", value, 0), ("3000", 0, value));
   }
   db.Audit("Create", "Part", partId, x.Name.Trim());
   return Ok(row);
  });
 }

 /// توريد/شراء كمية: مدين المخزون 1100 / دائن الصندوق 1000 (نقداً) أو الموردين 2000 (آجل). يحدّث متوسط التكلفة.
 [HttpPost("{id:int}/purchase")]
 public IActionResult Purchase(int id, PurchaseDto x)
 {
  if (x.Quantity <= 0 || x.UnitCost < 0) return BadRequest("الكمية يجب أن تكون أكبر من صفر والتكلفة غير سالبة");
  var method = string.IsNullOrWhiteSpace(x.PaymentMethod) ? "Cash" : x.PaymentMethod.Trim();
  if (method is not ("Cash" or "Credit")) return BadRequest("طريقة الدفع: Cash أو Credit");
  return db.InTransaction<IActionResult>(() =>
  {
   var part = db.QueryOne("SELECT * FROM Parts WHERE Id=@id", new { id });
   if (part is null) throw new BusinessException("القطعة غير موجودة", 404);
   var oldQty = part.Dec("quantity");
   var newQty = oldQty + x.Quantity;
   var newCost = Math.Round((oldQty * part.Dec("purchaseCost") + x.Quantity * x.UnitCost) / newQty, 2);
   db.Exec("UPDATE Parts SET Quantity=@q, PurchaseCost=@c WHERE Id=@id", new { q = newQty, c = newCost, id });
   db.Exec(@"INSERT INTO StockMovements(PartId,MovementType,Quantity,UnitCost,SourceType,SourceId)
     VALUES(@id,N'PURCHASE_IN',@q,@c,N'Purchase',@id)", new { id, q = x.Quantity, c = x.UnitCost });
   var value = Math.Round(x.Quantity * x.UnitCost, 2);
   if (value > 0) accounting.Post("توريد قطع: " + part.Str("name"), "Purchase", id, ("1100", value, 0), (method == "Cash" ? "1000" : "2000", 0, value));
   db.Audit("Purchase", "Part", id, $"qty={x.Quantity} cost={x.UnitCost} {method}");
   return Ok(new { quantity = newQty, purchaseCost = newCost });
  });
 }
}
