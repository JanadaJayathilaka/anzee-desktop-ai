-- ================================================================
-- Anzee Private AI — Sample Data for Testing (CORRECTED)
-- Run this AFTER executing license_schema.sql on:
--   Server:   sql11156466.site4now.net
--   Database: db_aa3bf2_anzeepai
-- ================================================================
-- KEY FIXES from original sample:
--   1. Uses UnlockKeyHash (SHA-256 hex) instead of plain UnlockKey
--   2. Removed TransactionRef and Notes cols (not in schema)
--   3. Removed USE AnzeeLicenseDB (use target db directly)
-- ================================================================

-- ----------------------------------------------------------------
-- LicenseUsers
-- ----------------------------------------------------------------

INSERT INTO LicenseUsers
    (Name, Email, EncryptedProcId, UnlockKeyHash, IsLicensed, PaymentStatus, CreatedAt, ActivatedAt)
VALUES

-- 1. Fully licensed and active user (happy path)
--    Plain unlock key was: A1B2C3-D4E5F6-G7H8I9-J0K1L2
(
    'Amal Perera',
    'amal.perera@chancellorlaw.lk',
    'a1B2c3D4e5F6g7H8i9J0k1L2m3N4o5P6q7R8s9T0u1V2w3X4y5Z6==',
    '67847c64c1418b25f1cdade944ba0a17ee28590ff34660da105280ed718c8b64',
    1,
    'Paid',
    '2025-01-10 08:30:00',
    '2025-01-10 09:15:00'
),

-- 2. Paid but not yet activated (has key, hasn't entered it)
--    Plain unlock key was: B3C4D5-E6F7G8-H9I0J1-K2L3M4
(
    'Nimal Fernando',
    'nimal.fernando@gallaha.lk',
    'b2C3d4E5f6G7h8I9j0K1l2M3n4O5p6Q7r8S9t0U1v2W3x4Y5z6A7==',
    'a31de43a4f93203eb91b8316eae156d679ac8fe09d85618756677db40a02a607',
    0,
    'Paid',
    '2025-02-14 11:00:00',
    NULL
),

-- 3. Registered but payment not completed (stuck at payment page)
--    Plain unlock key was: C4D5E6-F7G8H9-I0J1K2-L3M4N5
(
    'Kamala Silva',
    'kamala.silva@example.com',
    'c3D4e5F6g7H8i9J0k1L2m3N4o5P6q7R8s9T0u1V2w3X4y5Z6b7C8==',
    'd934441c5360b0d3ea044cbef3ac5eed746634635510c637fe5fc94110aa5178',
    0,
    'Pending',
    '2025-03-01 14:20:00',
    NULL
),

-- 4. Admin-comped license (no payment required, manually granted)
--    Plain unlock key was: D5E6F7-G8H9I0-J1K2L3-M4N5O6
(
    'Roshan Jayawardena',
    'roshan.j@chancellorlaw.lk',
    'd4E5f6G7h8I9j0K1l2M3n4O5p6Q7r8S9t0U1v2W3x4Y5z6A7b8C9==',
    'c60bf6622e4af4a32040da7f2aabbfadf3b455432fcb7c5088f2f4beb55745d2',
    1,
    'Comped',
    '2025-01-05 09:00:00',
    '2025-01-05 09:05:00'
),

-- 5. Failed payment attempt (still stuck at pending)
--    Plain unlock key was: E6F7G8-H9I0J1-K2L3M4-N5O6P7
(
    'Dilani Wickramasinghe',
    'dilani.w@example.com',
    'e5F6g7H8i9J0k1L2m3N4o5P6q7R8s9T0u1V2w3X4y5Z6a7B8c9D0==',
    'aa921c48852abe1b7e4d6ca08ce1ed04890400ffa515161d9cdcb99506e548cc',
    0,
    'Pending',
    '2025-04-22 16:45:00',
    NULL
),

-- 6. Scenario A test (same email + machine registered twice → resend key)
--    Plain unlock key was: F7G8H9-I0J1K2-L3M4N5-O6P7Q8
(
    'Supun Rathnayake',
    'supun.r@testlawfirm.com',
    'f6G7h8I9j0K1l2M3n4O5p6Q7r8S9t0U1v2W3x4Y5z6A7b8C9d0E1==',
    '287a06d8c6dbd2e98c851eec8c7f8f74f455b84536f6a19f9550a51b29b3b613',
    1,
    'Paid',
    '2025-05-03 10:10:00',
    '2025-05-03 10:35:00'
);

GO

-- ----------------------------------------------------------------
-- Payments
-- (Removed: TransactionRef, Notes — not in our schema)
-- ----------------------------------------------------------------

INSERT INTO Payments
    (UserId, Amount, Currency, CardHolderName, CardLast4, Status, AttemptedAt, CompletedAt)
VALUES

-- Amal Perera (UserId=1) — Success
(1, 49.99, 'USD', 'Amal Perera',           '4242', 'Success', '2025-01-10 08:45:00', '2025-01-10 08:45:03'),

-- Nimal Fernando (UserId=2) — Success
(2, 49.99, 'USD', 'Nimal Fernando',        '1234', 'Success', '2025-02-14 11:10:00', '2025-02-14 11:10:02'),

-- Kamala Silva (UserId=3) — Failed twice
(3, 49.99, 'USD', 'Kamala Silva',          '9999', 'Failed',  '2025-03-01 14:25:00', NULL),
(3, 49.99, 'USD', 'Kamala Silva',          '0001', 'Failed',  '2025-03-01 14:40:00', NULL),

-- Roshan Jayawardena — Comped, no payment row needed

-- Dilani Wickramasinghe (UserId=5) — Failed
(5, 49.99, 'USD', 'Dilani Wickramasinghe', '5678', 'Failed',  '2025-04-22 16:50:00', NULL),

-- Supun Rathnayake (UserId=6) — Success
(6, 49.99, 'USD', 'Supun Rathnayake',      '8765', 'Success', '2025-05-03 10:20:00', '2025-05-03 10:20:01');

GO

-- ----------------------------------------------------------------
-- Verification Queries — run to confirm data is correct
-- ----------------------------------------------------------------

-- Full overview: all users + payment summary
SELECT
    u.Id,
    u.Name,
    u.Email,
    u.IsLicensed,
    u.PaymentStatus,
    u.CreatedAt,
    u.ActivatedAt,
    COUNT(p.Id)                                               AS TotalAttempts,
    SUM(CASE WHEN p.Status = 'Success' THEN 1 ELSE 0 END)    AS Successful
FROM   LicenseUsers u
LEFT JOIN Payments p ON p.UserId = u.Id
GROUP BY u.Id, u.Name, u.Email, u.IsLicensed, u.PaymentStatus, u.CreatedAt, u.ActivatedAt
ORDER BY u.Id;

-- Paid but never activated (follow-up needed)
SELECT Name, Email, CreatedAt
FROM   LicenseUsers
WHERE  PaymentStatus = 'Paid' AND IsLicensed = 0;

-- Stuck at pending (payment failed or abandoned)
SELECT Name, Email, CreatedAt
FROM   LicenseUsers
WHERE  PaymentStatus = 'Pending' AND IsLicensed = 0;

-- All payment attempts with outcome
SELECT
    u.Name, u.Email,
    p.CardLast4, p.Status,
    p.AttemptedAt, p.CompletedAt
FROM Payments p
JOIN LicenseUsers u ON u.Id = p.UserId
ORDER BY p.AttemptedAt;
