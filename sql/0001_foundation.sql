SET XACT_ABORT ON;
IF DB_ID(N'DentalPracticeDemo') IS NULL
    CREATE DATABASE DentalPracticeDemo;
GO
USE DentalPracticeDemo;
GO
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.FoundationSchema', N'U') IS NULL
    CREATE TABLE dbo.FoundationSchema (Version int NOT NULL PRIMARY KEY);
IF OBJECT_ID(N'dbo.FoundationClinic', N'U') IS NULL
    CREATE TABLE dbo.FoundationClinic (Id int NOT NULL PRIMARY KEY, Label nvarchar(100) NOT NULL);
IF NOT EXISTS (SELECT 1 FROM dbo.FoundationSchema WHERE Version = 1)
    INSERT INTO dbo.FoundationSchema (Version) VALUES (1);
IF NOT EXISTS (SELECT 1 FROM dbo.FoundationClinic WHERE Id = 1)
    INSERT INTO dbo.FoundationClinic (Id, Label) VALUES (1, N'Synthetic clinic A');
IF NOT EXISTS (SELECT 1 FROM dbo.FoundationClinic WHERE Id = 2)
    INSERT INTO dbo.FoundationClinic (Id, Label) VALUES (2, N'Synthetic clinic B');
COMMIT;
GO
