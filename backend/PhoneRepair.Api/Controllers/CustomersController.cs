using Microsoft.AspNetCore.Mvc;
using PhoneRepair.Api.Data;
namespace PhoneRepair.Api.Controllers;

public record CustomerDto(string? Name, string? Phone, string? Address, string? Notes);

[ApiController, Route("api/customers")]
public class CustomersController(SqlHelper db) : ControllerBase
{
 [HttpGet]
 public IActionResult Get() => Ok(db.Query("SELECT * FROM Customers ORDER BY Name"));

 [HttpPost]
 public IActionResult Create(CustomerDto x)
 {
  if (string.IsNullOrWhiteSpace(x.Name)) return BadRequest("اسم العميل مطلوب");
  return db.InTransaction<IActionResult>(() =>
  {
   var name = x.Name.Trim();
   var row = db.QueryOne("INSERT INTO Customers(Name,Phone,Address,Notes) OUTPUT INSERTED.* VALUES(@n,@p,@a,@no)",
    new { n = name, p = x.Phone, a = x.Address, no = x.Notes })!;
   db.Audit("Create", "Customer", row.Int("id"), name);
   return Ok(row);
  });
 }
}
