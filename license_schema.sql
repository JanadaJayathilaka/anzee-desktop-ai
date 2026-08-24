-- ============================================================
-- Anzee Private AI — License Database Schema
-- Run this script on: sql11156466.site4now.net
-- Database: db_aa3bf2_anzeepai
-- ============================================================

-- LicenseUsers table: one row per (email + machine) combination
CREATE TABLE LicenseUsers (
    Id              INT IDENTITY(1,1)   PRIMARY KEY,
    Name            NVARCHAR(200)       NOT NULL,
    Email           NVARCHAR(300)       NOT NULL,
    EncryptedProcId NVARCHAR(800)       NOT NULL,   -- AES-256 Base64 of Processor ID
    UnlockKeyHash   NVARCHAR(64)        NOT NULL,   -- SHA-256 hex of plain unlock key
    IsLicensed      BIT                 NOT NULL DEFAULT 0,
    PaymentStatus   NVARCHAR(20)        NOT NULL DEFAULT 'Pending',
    --   'Pending' = awaiting payment
    --   'Paid'    = payment successful
    --   'Comped'  = manually granted (admin)
    CreatedAt       DATETIME2           NOT NULL DEFAULT GETUTCDATE(),
    ActivatedAt     DATETIME2           NULL
);

-- Optional: index on Email for fast lookups
CREATE INDEX IX_LicenseUsers_Email ON LicenseUsers (Email);


-- Payments table: one row per payment attempt
CREATE TABLE Payments (
    Id              INT IDENTITY(1,1)   PRIMARY KEY,
    UserId          INT                 NOT NULL REFERENCES LicenseUsers(Id),
    Amount          DECIMAL(10,2)       NOT NULL,
    Currency        NVARCHAR(10)        NOT NULL DEFAULT 'USD',
    CardHolderName  NVARCHAR(200)       NULL,
    CardLast4       NVARCHAR(4)         NULL,       -- ONLY last 4 digits stored
    Status          NVARCHAR(20)        NOT NULL DEFAULT 'Pending',
    --   'Pending'  = inserted but not processed
    --   'Success'  = mock processor approved
    --   'Failed'   = processor rejected
    AttemptedAt     DATETIME2           NOT NULL DEFAULT GETUTCDATE(),
    CompletedAt     DATETIME2           NULL
);
