-- ترقية قاعدة PhoneRepairERP المنشأة بالنسخة القديمة من 01_create_database.sql (آمن لإعادة التشغيل)
USE PhoneRepairERP;
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Invoice_Paid')
    ALTER TABLE Invoices ADD CONSTRAINT CK_Invoice_Paid CHECK (Paid >= 0 AND Paid <= Total);
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Tech_Commission')
    ALTER TABLE Technicians ADD CONSTRAINT CK_Tech_Commission CHECK (CommissionPercent BETWEEN 0 AND 100);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_RepairParts_Order')
    CREATE INDEX IX_RepairParts_Order ON RepairParts(RepairOrderId);
GO
