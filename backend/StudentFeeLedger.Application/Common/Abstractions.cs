using Microsoft.EntityFrameworkCore;
using StudentFeeLedger.Domain.Entities;

namespace StudentFeeLedger.Application.Common;

// Implemented by AppDbContext in Infrastructure.
public interface IAppDbContext
{
    DbSet<Branch> Branches { get; }
    DbSet<BranchReceiptCounter> BranchReceiptCounters { get; }
    DbSet<TrainingProgram> Programs { get; }
    DbSet<Course> Courses { get; }
    DbSet<ProgramCourse> ProgramCourses { get; }
    DbSet<Student> Students { get; }
    DbSet<StudentCourse> StudentCourses { get; }
    DbSet<Payment> Payments { get; }
    DbSet<PaymentReversal> PaymentReversals { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    Task<IAppTransaction> BeginTransactionAsync(CancellationToken cancellationToken);

    // SELECT ... FOR UPDATE on the student row. Returns false if the student doesn't exist.
    Task<bool> LockStudentForUpdateAsync(long studentId, CancellationToken cancellationToken);

    // UPDATE ... RETURNING on the branch counter. A rollback gives the number back.
    Task<long> NextReceiptSequenceAsync(int branchId, CancellationToken cancellationToken);

    string? GetUniqueViolationConstraint(Exception exception);

    void ResetTracking();
}

public interface IAppTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);
    Task RollbackAsync(CancellationToken cancellationToken);
}

// Only for branches/programs. Never for balances or payments.
public interface ICacheService
{
    Task<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T>> factory, TimeSpan ttl, CancellationToken cancellationToken);
    Task RemoveAsync(string key, CancellationToken cancellationToken);
}

public static class CacheKeys
{
    public const string Branches = "sfl:branches:v1";
    public const string Programs = "sfl:programs:v1";
    public static readonly TimeSpan ReferenceDataTtl = TimeSpan.FromMinutes(10);
}

public static class ConstraintNames
{
    public const string PaymentReceiptNumber = "ux_payments_receipt_number";
    public const string PaymentIdempotencyKey = "ux_payments_idempotency_key";
    public const string ReversalPaymentId = "ux_payment_reversals_payment_id";
    public const string ReversalIdempotencyKey = "ux_payment_reversals_idempotency_key";
    public const string BranchCode = "ux_branches_code";
    public const string BranchName = "ux_branches_name";
    public const string ProgramName = "ux_programs_name";
}
