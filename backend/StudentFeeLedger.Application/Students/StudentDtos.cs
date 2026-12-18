namespace StudentFeeLedger.Application.Students;

public sealed record AdmitStudentRequest(
    string? Name,
    string? Mobile,
    int? BranchId,
    int? ProgramId,
    List<int>? CourseIds,
    decimal? DiscountPercent);

public sealed record FeeLineDto(int CourseId, string CourseName, long Fee, long DiscountAmount, long NetPayable);

public sealed record StudentListItemDto(
    long Id,
    string Name,
    string Mobile,
    int ProgramId,
    string ProgramName,
    int AdmissionBranchId,
    string AdmissionBranchName,
    long NetPayable,
    long TotalPaid,
    long Due,
    DateTimeOffset AdmittedAt);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public sealed record ReversalDto(
    long Id,
    long PaymentId,
    string Reason,
    DateTimeOffset ReversedAt,
    int? PerformedAtBranchId,
    string? PerformedAtBranchName);

public sealed record LedgerPaymentDto(
    long Id,
    string ReceiptNumber,
    long Amount,
    int BranchId,
    string BranchName,
    DateTimeOffset ReceivedAt,
    DateTimeOffset RecordedAt,
    long DueAfterPayment,
    bool IsReversed,
    ReversalDto? Reversal);

public sealed record StudentLedgerDto(
    long Id,
    string Name,
    string Mobile,
    int ProgramId,
    string ProgramName,
    int AdmissionBranchId,
    string AdmissionBranchName,
    DateTimeOffset AdmittedAt,
    decimal DiscountPercent,
    long TotalFee,
    long DiscountAmount,
    long NetPayable,
    long TotalReceived,
    long TotalReversed,
    long TotalPaid,
    long Due,
    IReadOnlyList<FeeLineDto> Courses,
    IReadOnlyList<LedgerPaymentDto> Payments);
