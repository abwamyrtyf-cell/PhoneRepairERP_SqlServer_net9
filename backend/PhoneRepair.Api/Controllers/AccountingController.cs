using Microsoft.AspNetCore.Mvc;
using PhoneRepair.Api.Data;
namespace PhoneRepair.Api.Controllers;

[ApiController, Route("api/accounting")]
public class AccountingController(SqlHelper db) : ControllerBase
{
 [HttpGet("accounts")]
 public IActionResult Accounts() => Ok(db.Query("SELECT * FROM Accounts ORDER BY Code"));

 [HttpGet("trial-balance")]
 public IActionResult TrialBalance()
 {
  var rows = db.Query(@"SELECT a.Code, a.Name, a.Type, ISNULL(SUM(l.Debit),0) AS Debit, ISNULL(SUM(l.Credit),0) AS Credit
    FROM Accounts a LEFT JOIN JournalLines l ON l.AccountId=a.Id
    GROUP BY a.Code, a.Name, a.Type ORDER BY a.Code");
  var totalDebit = rows.Sum(r => r.Dec("debit"));
  var totalCredit = rows.Sum(r => r.Dec("credit"));
  return Ok(new { accounts = rows, totalDebit, totalCredit, isBalanced = totalDebit == totalCredit });
 }
}
