using Microsoft.AspNetCore.Mvc;
using PhoneRepair.Api.Data;
using PhoneRepair.Api.Services;
namespace PhoneRepair.Api.Controllers;

public record ExpenseDto(string? Description, decimal Amount, string? PaymentMethod);

[ApiController, Route("api/expenses")]
public class ExpensesController(SqlHelper db, AccountingService accounting) : ControllerBase
{
 [HttpGet]
 public IActionResult Get() => Ok(db.Query("SELECT TOP 200 * FROM Expenses ORDER BY ExpenseDate DESC, Id DESC"));

 /// المصروف التشغيلي: مدين مصروفات تشغيلية 5200 / دائن الصندوق 1000.
 [HttpPost]
 public IActionResult Create(ExpenseDto x)
 {
  var amount = Math.Round(x.Amount, 2);
  if (string.IsNullOrWhiteSpace(x.Description) || amount <= 0) return BadRequest("أدخل وصف المصروف ومبلغاً أكبر من صفر");
  return db.InTransaction<IActionResult>(() =>
  {
   var row = db.QueryOne("INSERT INTO Expenses(Description,Amount,PaymentMethod) OUTPUT INSERTED.* VALUES(@d,@a,@m)",
    new { d = x.Description.Trim(), a = amount, m = string.IsNullOrWhiteSpace(x.PaymentMethod) ? "Cash" : x.PaymentMethod.Trim() })!;
   accounting.Post("مصروف: " + x.Description.Trim(), "Expense", row.Int("id"), ("5200", amount, 0), ("1000", 0, amount));
   db.Audit("Create", "Expense", row.Int("id"), x.Description.Trim());
   return Ok(row);
  });
 }
}
