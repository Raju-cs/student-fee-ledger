using StudentFeeLedger.Domain.Exceptions;
using StudentFeeLedger.Domain.Services;

namespace StudentFeeLedger.Domain.Entities;

/// <summary>A training program (named TrainingProgram to avoid clashing with the host's Program class).</summary>
public class TrainingProgram
{
    private readonly List<ProgramCourse> _programCourses = new();

    public int Id { get; private set; }
    public string Name { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }

    public IReadOnlyCollection<ProgramCourse> ProgramCourses => _programCourses;

    private TrainingProgram() { }

    public static TrainingProgram Create(string name, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("invalid_program_name", "Program name is required.");
        return new TrainingProgram { Name = name.Trim(), CreatedAt = now };
    }

    public void AddCourse(Course course)
    {
        if (_programCourses.Any(pc => ReferenceEquals(pc.Course, course) || (course.Id != 0 && pc.CourseId == course.Id)))
            return;
        _programCourses.Add(new ProgramCourse(this, course));
    }
}

public class Course
{
    public int Id { get; private set; }
    public string Name { get; private set; } = null!;

    /// <summary>Current fee in whole taka. Existing admissions keep their own snapshot.</summary>
    public long Fee { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private Course() { }

    public static Course Create(string name, long fee, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("invalid_course_name", "Course name is required.");
        EnsureValidFee(fee);
        return new Course { Name = name.Trim(), Fee = fee, CreatedAt = now, UpdatedAt = now };
    }

    public void UpdateFee(long fee, DateTimeOffset now)
    {
        EnsureValidFee(fee);
        Fee = fee;
        UpdatedAt = now;
    }

    private static void EnsureValidFee(long fee)
    {
        if (fee <= 0 || fee > FeeCalculator.MaxCourseFee)
            throw new DomainException("invalid_fee", $"Course fee must be a whole taka amount between 1 and {FeeCalculator.MaxCourseFee:N0}.");
    }
}

public class ProgramCourse
{
    public int ProgramId { get; private set; }
    public int CourseId { get; private set; }
    public TrainingProgram Program { get; private set; } = null!;
    public Course Course { get; private set; } = null!;

    private ProgramCourse() { }

    internal ProgramCourse(TrainingProgram program, Course course)
    {
        Program = program;
        Course = course;
        CourseId = course.Id;
    }
}
