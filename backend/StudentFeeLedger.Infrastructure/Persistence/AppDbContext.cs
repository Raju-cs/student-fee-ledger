using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using StudentFeeLedger.Application.Common;
using StudentFeeLedger.Domain.Entities;

namespace StudentFeeLedger.Infrastructure.Persistence;

public sealed class AppDbContext : DbContext, IAppDbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<BranchReceiptCounter> BranchReceiptCounters => Set<BranchReceiptCounter>();
    public DbSet<TrainingProgram> Programs => Set<TrainingProgram>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<ProgramCourse> ProgramCourses => Set<ProgramCourse>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<StudentCourse> StudentCourses => Set<StudentCourse>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentReversal> PaymentReversals => Set<PaymentReversal>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        GuardImmutableEntities();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardImmutableEntities();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <summary>
    /// Financial records are append-only. A database trigger enforces the same rule; this check
    /// fails fast with a clear message if application code ever tries to change them.
    /// </summary>
    private void GuardImmutableEntities()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.Entity is Payment or PaymentReversal or StudentCourse &&
                entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException(
                    $"{entry.Entity.GetType().Name} records are immutable and cannot be {entry.State.ToString().ToLowerInvariant()}.");
            }
        }
    }

    public async Task<IAppTransaction> BeginTransactionAsync(CancellationToken cancellationToken)
    {
        var tx = await Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        return new EfTransaction(tx);
    }

    public async Task<bool> LockStudentForUpdateAsync(long studentId, CancellationToken cancellationToken)
    {
        EnsureTransaction();
        var rows = await Database
            .SqlQuery<long>($"SELECT id AS \"Value\" FROM students WHERE id = {studentId} FOR UPDATE")
            .ToListAsync(cancellationToken);
        return rows.Count > 0;
    }

    public async Task<long> NextReceiptSequenceAsync(int branchId, CancellationToken cancellationToken)
    {
        EnsureTransaction();
        var rows = await Database
            .SqlQuery<long>($"UPDATE branch_receipt_counters SET last_sequence = last_sequence + 1 WHERE branch_id = {branchId} RETURNING last_sequence AS \"Value\"")
            .ToListAsync(cancellationToken);
        if (rows.Count != 1)
            throw new InvalidOperationException($"Receipt counter for branch {branchId} is missing.");
        return rows[0];
    }

    public string? GetUniqueViolationConstraint(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
                return pg.ConstraintName ?? "";
        }
        return null;
    }

    public void ResetTracking() => ChangeTracker.Clear();

    private void EnsureTransaction()
    {
        if (Database.CurrentTransaction is null)
            throw new InvalidOperationException("Row locks are only meaningful inside a transaction.");
    }

    private sealed class EfTransaction : IAppTransaction
    {
        private readonly IDbContextTransaction _tx;
        public EfTransaction(IDbContextTransaction tx) => _tx = tx;
        public Task CommitAsync(CancellationToken cancellationToken) => _tx.CommitAsync(cancellationToken);
        public Task RollbackAsync(CancellationToken cancellationToken) => _tx.RollbackAsync(cancellationToken);
        public ValueTask DisposeAsync() => _tx.DisposeAsync();
    }
}
