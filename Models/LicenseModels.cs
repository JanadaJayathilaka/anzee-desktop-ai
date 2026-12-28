// ============================================================
// Models/LicenseModels.cs
// All DTOs and database record classes for the licensing system.
// ============================================================

/// <summary>Represents a registered user in the LicenseUsers table.</summary>
// public record LicenseUser(
//     int Id,
//     string CusId,
//     string Name,
//     string Email,
//     string EncryptedProcId,
//     string UnlockKeyHash,       // SHA-256 hex of the plain unlock key
//     bool IsLicensed,
//     string PaymentStatus,
//     DateTime CreatedAt,
//     DateTime? ActivatedAt,
//     DateTime? UnlockKeyCreatedAt,
//     string? PostalCode,
//     string? ContactNum,
//     string? Country,
//     string? PromoCode,
//     string? OS,
//     int? AIEngines,
//     string? Company,
//     string? Street1,
//     string? Street2,
//     string? City,
//     int? Quantity
// );

public record LicenseUser(
    int Id,
    string CusId,
    string FirstName,
    string LastName,
    string Cname,
    string Email,
    string EncryptedProcId,
    string UnlockKeyHash,
    bool IsLicensed,
    string PaymentStatus,
    DateTime CreatedAt,
    DateTime? ActivatedAt,
    DateTime? UnlockKeyCreatedAt,
    string? PostalCode,
    string? ContactNum,
    string? Country,
    string? PromoCode,
    string? OS,
    int? AIEngines,
    string? Street1,
    string? Street2,
    string? City,
    int? Quantity
);




/// <summary>Represents a payment attempt in the Payments table.</summary>
public record Payment(
    int Id,
    int UserId,
    decimal Amount,
    string Currency,
    string? CardHolderName,
    string? CardLast4,
    string Status,
    DateTime AttemptedAt,
    DateTime? CompletedAt
);

/// <summary>Request body for POST /api/license/register.</summary>
public record RegisterRequest(
    string Name,
    string Email,
    string? OptEmail,
    string ContactNum,
    string? OptContactNum
);

/// <summary>Request body for POST /api/license/activate.</summary>
public record ActivateRequest(string UnlockKey);

/// <summary>Request body for POST /api/license/send-otp.</summary>
public record SendOtpRequest(string Email);

/// <summary>Request body for POST /api/license/verify-otp.</summary>
public record VerifyOtpRequest(string Email, string Otp, string? MachineId = null);

/// <summary>
/// Request body for POST /api/payment/process.
/// Note: CardNumber is NOT included — only CardLast4 is sent from the frontend.
/// </summary>
public record PaymentRequest(
    string Name,
    string Email,
    string CardHolderName,
    string CardLast4,
    string Expiry,
    string Cvv
);

/// <summary>Generic API response envelope.</summary>
public record ApiResponse(
    bool Success,
    string? Message = null,
    string? Redirect = null,
    string? Error = null,
    string? UnlockKey = null   // Returned in JSON when SMTP is not configured
);

/// <summary>Result of the license validity check performed at startup.</summary>
public record LicenseCheckResult(bool IsValid, string Reason);

/// <summary>Request body for POST /api/payment/create-stripe-session.</summary>
public record StripeSessionRequest(
    string Email,
    string Name = "Customer",
    int AiEnginesNos = 1,
    int Qty = 1,
    int Amount = 0,
    string? SuccessUrl = null,
    string? CancelUrl = null,
    string? MachineId = null
);

/// <summary>Request body for POST /api/payment/create-payment-intent.</summary>
public record PaymentIntentRequest(
    int Amount,
    string Email,
    string? Name = "Customer",
    int Qty = 1,
    int AiEnginesNos = 1,
    string? MachineId = null,
    string? PostalCode = null,
    string? AccountNumber = null
);

/// <summary>Response from POST /api/order/reserve-ids — reserved IDs from TempCusOrder.</summary>
public record OrderReserveResponse(string TCusId, string TOrderId);

/// <summary>
/// Request body for POST /api/order/complete — sent on payment success.
/// Contains both IDs and all customer registration fields.
/// </summary>
public record OrderCompleteRequest(
    string TCusId,
    string TOrderId,
    string Email,
    string? CellPhone,
    string FirstName,
    string LastName,
    string? AddressCountry,
    string? PostalCode,
    string? StreetLine1,
    string? StreetLine2,
    string? City,
    int QuantityOrdered,
    int AiEnginesNos,
    string? PromoCode,
    string? OperatingSystem,
    string? SessionId = null,
    string? MachineId = null,
    string? State = null
);
