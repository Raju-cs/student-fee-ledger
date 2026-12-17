using StudentFeeLedger.Domain.Exceptions;
using StudentFeeLedger.Domain.Services;

namespace StudentFeeLedger.Domain.Entities;

/// <summary>
/// A student admission (one enrollment into one program). All financial values are an
/// admission-time snapshot and never recalculated from current course fees.
/// </summary>
public class Student
{
    private readonly List<StudentCourse> _courses = new();

    public long Id { get; private set; }
    public string Name { get; private set; } = null!;
    public string Mobile { get; private set; } = null!;
    public int AdmissionBranchId { get; private set; }
    public int ProgramId { get; private set; }
    public decimal DiscountPercent { get; private set; }
    public long TotalFee { get; private set; }
    public long DiscountAmount { get; private set; }
    public long NetPayable { get; private set; }
    public DateTimeOffset AdmittedAt { get; private set; }

    public Branch AdmissionBranch { get; private set; } = null!;
    public TrainingProgram Program { get; private set; } = null!;
    public IReadOnlyCollection<StudentCourse> Courses => _courses;

    private Student() { }

    public static Student Admit(
        string name,
        string mobile,
        int admissionBranchId,
        int programId,
        FeeBreakdown breakdown,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("invalid_name", "Student name is required.");
        if (string.IsNullOrWhiteSpace(mobile))
            throw new DomainException("invalid_mobile", "Mobile number is required.");
        if (breakdown.Lines.Count == 0)
            throw new DomainException("no_courses", "At least one course must be selected.");

        var student = new Student
        {
            Name = name.Trim(),
            Mobile = mobile,
            AdmissionBranchId = admissionBranchId,
            ProgramId = programId,
            DiscountPercent = breakdown.DiscountPercent,
            TotalFee = breakdown.TotalFee,
            DiscountAmount = breakdown.TotalDiscount,
            NetPayable = breakdown.NetPayable,
            AdmittedAt = now,
        };

        foreach (var line in breakdown.Lines)
        {
            student._courses.Add(new StudentCourse(line.CourseId, line.CourseName, line.Fee, line.DiscountAmount, line.NetPayable));
        }

        return student;
    }
}

/// <summary>Admission-time snapshot of a selected course (EnrollmentCourses).</summary>
public class StudentCourse
{
    public long Id { get; private set; }
    public long StudentId { get; private set; }
    public int CourseId { get; private set; }
    public string CourseName { get; private set; } = null!;
    public long Fee { get; private set; }
    public long DiscountAmount { get; private set; }
    public long NetPayable { get; private set; }

    private StudentCourse() { }

    internal StudentCourse(int courseId, string courseName, long fee, long discountAmount, long netPayable)
    {
        CourseId = courseId;
        CourseName = courseName;
        Fee = fee;
        DiscountAmount = discountAmount;
        NetPayable = netPayable;
    }
}
