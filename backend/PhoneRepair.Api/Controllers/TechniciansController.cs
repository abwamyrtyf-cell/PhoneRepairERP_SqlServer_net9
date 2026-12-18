using Microsoft.AspNetCore.Mvc;
using PhoneRepair.Api.Data;
namespace PhoneRepair.Api.Controllers;

public record TechnicianDto(string? Name, string? Phone, decimal CommissionPercent);

[ApiController, Route("api/technicians")]
public class TechniciansController(SqlHelper db) : ControllerBase
{
 [HttpGet]
 public IActionResult Get() => Ok(db.Query("SELECT * FROM Technicians ORDER BY Name"));

 [HttpPost]
 public IActionResult Create(TechnicianDto x)
 {
  if (string.IsNullOrWhiteSpace(x.Name) || x.CommissionPercent < 0 || x.CommissionPercent > 100) return BadRequest("تحقق من الاسم والعمولة");
  return db.InTransaction<IActionResult>(() =>
  {
   var name = x.Name.Trim();
   var row = db.QueryOne("INSERT INTO Technicians(Name,Phone,CommissionPercent) OUTPUT INSERTED.* VALUES(@n,@p,@c)",
    new { n = name, p = x.Phone, c = x.CommissionPercent })!;
   db.Audit("Create", "Technician", row.Int("id"), name);
   return Ok(row);
  });
 }

 /// عمولة الفني = نسبته من أجرة الصيانة للأوامر المسلَّمة (تقرير فقط، لا يُرحَّل قيد).
 [HttpGet("{id:int}/commissions")]
 public IActionResult Commissions(int id)
 {
  var tech = db.QueryOne("SELECT * FROM Technicians WHERE Id=@id", new { id });
  if (tech is null) return NotFound("الفني غير موجود");
  var orders = db.Query(@"SELECT o.Id AS OrderId, o.OrderNo, o.LaborAmount, t.CommissionPercent,
    CAST(o.LaborAmount*t.CommissionPercent/100 AS DECIMAL(18,2)) AS Commission
    FROM RepairOrders o JOIN Technicians t ON t.Id=o.TechnicianId
    WHERE o.TechnicianId=@id AND o.Status=N'Delivered' ORDER BY o.DeliveredAt DESC", new { id });
  return Ok(new { technician = tech, orders, totalCommission = orders.Sum(r => r.Dec("commission")) });
 }
}
