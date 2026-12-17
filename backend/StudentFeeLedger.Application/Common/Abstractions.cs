using Microsoft.EntityFrameworkCore;
using StudentFeeLedger.Domain.Entities;

namespace StudentFeeLedger.Application.Common;

/// <summary>
/// Persistence port used by the use cases. Implemented by Infrastructure (EF Core + PostgreSQL).
/// The financial locking primitives are explicit so the application layer can express the
/// required transaction boundaries without knowing SQL.
/// </summary>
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

    /// <summary>Starts a READ COMMITTED transaction on the context's connection.</summary>
    Task<IAppTransaction> BeginTransactionAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Takes a row lock on the student (SELECT ... FOR UPDATE). All operations that change a
    /// student's balance take this lock first, which serialises them across API instances.
    /// Returns false when the student does not exist.
    /// </summary>
    Task<bool> LockStudentForUpdateAsync(long studentId, CancellationToken cancellationToken);

    /// <summary>
    /// Atomically increments and returns the branch receipt counter (UPDATE ... RETURNING).
    /// The row stays locked until the surrounding transaction ends; rollback undoes the increment.
    /// </summary>
    Task<long> NextReceiptSequenceAsync(int branchId, CancellationToken cancellationToken);

    /// <summary>Returns the violated unique constraint name if the exception is a unique violation.</summary>
    string? GetUniqueViolationConstraint(Exception exception);

    /// <summary>Detaches all tracked entities (used after a failed save).</summary>
    void ResetTracking();
}

public interface IAppTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);
    Task RollbackAsync(CancellationToken cancellationToken);
}

/// <summary>Cache for reference data only. Never used for balances, payments or receipt numbers.</summary>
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
