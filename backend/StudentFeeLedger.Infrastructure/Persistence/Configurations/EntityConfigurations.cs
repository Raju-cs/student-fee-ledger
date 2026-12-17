using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StudentFeeLedger.Application.Common;
using StudentFeeLedger.Domain.Entities;

namespace StudentFeeLedger.Infrastructure.Persistence.Configurations;

// Table/column names are snake_case (EFCore.NamingConventions). Financial invariants are also
// protected with CHECK constraints and unique indexes so the database rejects bad data even if
// application code has a bug.

internal sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> b)
    {
        b.ToTable("branches", t => t.HasCheckConstraint("ck_branches_code", "code ~ '^(0[1-9]|[1-9][0-9])$'"));
        b.Property(x => x.Code).HasMaxLength(2).IsFixedLength();
        b.Property(x => x.Name).HasMaxLength(100);
        b.HasIndex(x => x.Code).IsUnique().HasDatabaseName(ConstraintNames.BranchCode);
        b.HasIndex(x => x.Name).IsUnique().HasDatabaseName(ConstraintNames.BranchName);
        b.HasOne(x => x.ReceiptCounter).WithOne().HasForeignKey<BranchReceiptCounter>(c => c.BranchId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class BranchReceiptCounterConfiguration : IEntityTypeConfiguration<BranchReceiptCounter>
{
    public void Configure(EntityTypeBuilder<BranchReceiptCounter> b)
    {
        b.ToTable("branch_receipt_counters", t => t.HasCheckConstraint("ck_branch_receipt_counters_last_sequence", "last_sequence >= 0 AND last_sequence <= 99999999"));
        b.HasKey(x => x.BranchId);
        b.Property(x => x.BranchId).ValueGeneratedNever();
    }
}

internal sealed class TrainingProgramConfiguration : IEntityTypeConfiguration<TrainingProgram>
{
    public void Configure(EntityTypeBuilder<TrainingProgram> b)
    {
        b.ToTable("programs");
        b.Property(x => x.Name).HasMaxLength(150);
        b.HasIndex(x => x.Name).IsUnique().HasDatabaseName(ConstraintNames.ProgramName);
        b.Navigation(x => x.ProgramCourses).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class CourseConfiguration : IEntityTypeConfiguration<Course>
{
    public void Configure(EntityTypeBuilder<Course> b)
    {
        b.ToTable("courses", t => t.HasCheckConstraint("ck_courses_fee", "fee > 0"));
        b.Property(x => x.Name).HasMaxLength(150);
    }
}

internal sealed class ProgramCourseConfiguration : IEntityTypeConfiguration<ProgramCourse>
{
    public void Configure(EntityTypeBuilder<ProgramCourse> b)
    {
        b.ToTable("program_courses");
        b.HasKey(x => new { x.ProgramId, x.CourseId });
        b.HasOne(x => x.Program).WithMany(p => p.ProgramCourses).HasForeignKey(x => x.ProgramId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Course).WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StudentConfiguration : IEntityTypeConfiguration<Student>
{
    public void Configure(EntityTypeBuilder<Student> b)
    {
        b.ToTable("students", t =>
        {
            t.HasCheckConstraint("ck_students_discount_percent", "discount_percent >= 0 AND discount_percent <= 100");
            t.HasCheckConstraint("ck_students_amounts", "total_fee >= 0 AND discount_amount >= 0 AND net_payable = total_fee - discount_amount AND net_payable >= 0");
        });
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Mobile).HasMaxLength(11);
        b.Property(x => x.DiscountPercent).HasPrecision(5, 2);
        b.HasIndex(x => x.Mobile);
        b.HasIndex(x => x.ProgramId);
        b.HasOne(x => x.AdmissionBranch).WithMany().HasForeignKey(x => x.AdmissionBranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Program).WithMany().HasForeignKey(x => x.ProgramId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Courses).WithOne().HasForeignKey(c => c.StudentId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(x => x.Courses).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class StudentCourseConfiguration : IEntityTypeConfiguration<StudentCourse>
{
    public void Configure(EntityTypeBuilder<StudentCourse> b)
    {
        b.ToTable("student_courses", t =>
            t.HasCheckConstraint("ck_student_courses_amounts", "fee >= 0 AND discount_amount >= 0 AND net_payable = fee - discount_amount"));
        b.Property(x => x.CourseName).HasMaxLength(150);
        b.HasIndex(x => new { x.StudentId, x.CourseId }).IsUnique();
        b.HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> b)
    {
        b.ToTable("payments", t =>
        {
            t.HasCheckConstraint("ck_payments_amount", "amount > 0");
            t.HasCheckConstraint("ck_payments_due_after", "due_after_payment >= 0");
            t.HasCheckConstraint("ck_payments_receipt_number", "receipt_number ~ '^[0-9]{10}$'");
        });
        b.Property(x => x.ReceiptNumber).HasMaxLength(10).IsFixedLength();
        b.HasIndex(x => x.ReceiptNumber).IsUnique().HasDatabaseName(ConstraintNames.PaymentReceiptNumber);
        b.HasIndex(x => x.IdempotencyKey).IsUnique().HasDatabaseName(ConstraintNames.PaymentIdempotencyKey);
        b.HasIndex(x => x.StudentId);
        b.HasIndex(x => new { x.BranchId, x.ReceivedAt });
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Reversal).WithOne(r => r.Payment).HasForeignKey<PaymentReversal>(r => r.PaymentId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PaymentReversalConfiguration : IEntityTypeConfiguration<PaymentReversal>
{
    public void Configure(EntityTypeBuilder<PaymentReversal> b)
    {
        b.ToTable("payment_reversals", t => t.HasCheckConstraint("ck_payment_reversals_reason", "length(btrim(reason)) > 0"));
        b.Property(x => x.Reason).HasMaxLength(PaymentReversal.MaxReasonLength);
        b.HasIndex(x => x.PaymentId).IsUnique().HasDatabaseName(ConstraintNames.ReversalPaymentId);
        b.HasIndex(x => x.IdempotencyKey).IsUnique().HasDatabaseName(ConstraintNames.ReversalIdempotencyKey);
        b.HasIndex(x => x.ReversedAt);
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.PerformedAtBranchId).OnDelete(DeleteBehavior.Restrict);
    }
}
