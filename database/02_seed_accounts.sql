USE PhoneRepairERP;
IF NOT EXISTS(SELECT 1 FROM Accounts)
BEGIN
 INSERT INTO Accounts(Code,Name,Type,NormalBalance,IsSystem) VALUES
 ('1000',N'الصندوق','Asset','Debit',1),
 ('1100',N'مخزون قطع الغيار','Asset','Debit',1),
 ('1200',N'ذمم العملاء','Asset','Debit',1),
 ('2000',N'ذمم الموردين','Liability','Credit',1),
 ('3000',N'رأس المال','Equity','Credit',1),
 ('4000',N'إيرادات أجور الصيانة','Revenue','Credit',1),
 ('4050',N'خصومات مسموح بها','Expense','Debit',1),
 ('4100',N'إيرادات قطع الغيار','Revenue','Credit',1),
 ('5000',N'تكلفة قطع الغيار المستخدمة','Expense','Debit',1),
 ('5100',N'أجور الفنيين','Expense','Debit',1),
 ('5200',N'مصروفات تشغيلية','Expense','Debit',1);
END
GO
