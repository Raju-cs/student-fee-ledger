using Microsoft.EntityFrameworkCore;
using StudentFeeLedger.Application.Common;
using StudentFeeLedger.Domain.Entities;
using StudentFeeLedger.Domain.Services;

namespace StudentFeeLedger.Application.Programs;

public sealed record NewCourseRequest(string? Name, long? Fee);

/// <summary>Create a program with new courses and/or existing courses (shared via ProgramCourses).</summary>
public sealed record CreateProgramRequest(string? Name, List<NewCourseRequest>? Courses, List<int>? ExistingCourseIds);

public sealed record UpdateCourseRequest(long? Fee);

public sealed record CourseDto(int Id, string Name, long Fee, DateTimeOffset UpdatedAt);

public sealed record ProgramDto(int Id, string Name, DateTimeOffset CreatedAt, IReadOnlyList<CourseDto> Courses);

public sealed class ProgramService
{
    public const int MaxNameLength = 150;

    private readonly IAppDbContext _db;
    private readonly ICacheService _cache;
    private readonly TimeProvider _time;

    public ProgramService(IAppDbContext db, ICacheService cache, TimeProvider time)
    {
        _db = db;
        _cache = cache;
        _time = time;
    }

    public Task<IReadOnlyList<ProgramDto>> ListAsync(CancellationToken ct) =>
        _cache.GetOrCreateAsync(CacheKeys.Programs, LoadProgramsAsync, CacheKeys.ReferenceDataTtl, ct);

    private async Task<IReadOnlyList<ProgramDto>> LoadProgramsAsync(CancellationToken ct)
    {
        var programs = await _db.Programs.AsNoTracking()
            .OrderBy(p => p.Name)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.CreatedAt,
                Courses = p.ProgramCourses
                    .OrderBy(pc => pc.Course.Name)
                    .Select(pc => new CourseDto(pc.Course.Id, pc.Course.Name, pc.Course.Fee, pc.Course.UpdatedAt))
                    .ToList(),
            })
            .ToListAsync(ct);

        return programs.Select(p => new ProgramDto(p.Id, p.Name, p.CreatedAt, p.Courses)).ToList();
    }

    public async Task<ProgramDto> CreateAsync(CreateProgramRequest request, CancellationToken ct)
    {
        var name = request.Name?.Trim() ?? "";
        var newCourses = request.Courses ?? new List<NewCourseRequest>();
        var existingIds = (request.ExistingCourseIds ?? new List<int>()).Distinct().ToList();

        var v = new Validator()
            .Check(name.Length > 0, "name", "Program name is required.")
            .Check(name.Length <= MaxNameLength, "name", $"Program name must be at most {MaxNameLength} characters.")
            .Check(newCourses.Count + existingIds.Count > 0, "courses", "Add at least one course to the program.");

        for (var i = 0; i < newCourses.Count; i++)
        {
            var c = newCourses[i];
            var cName = c.Name?.Trim() ?? "";
            v.Check(cName.Length > 0, $"courses[{i}].name", "Course name is required.")
             .Check(cName.Length <= MaxNameLength, $"courses[{i}].name", $"Course name must be at most {MaxNameLength} characters.")
             .Check(c.Fee is > 0 and <= FeeCalculator.MaxCourseFee, $"courses[{i}].fee",
                 $"Course fee must be a whole taka amount between 1 and {FeeCalculator.MaxCourseFee:N0}.");
        }

        var duplicateNames = newCourses
            .Select(c => c.Name?.Trim().ToLowerInvariant())
            .Where(n => !string.IsNullOrEmpty(n))
            .GroupBy(n => n).Any(g => g.Count() > 1);
        v.Check(!duplicateNames, "courses", "Course names within a program must be unique.");
        v.ThrowIfInvalid();

        var nameLower = name.ToLower();
        if (await _db.Programs.AnyAsync(p => p.Name.ToLower() == nameLower, ct))
            throw new ConflictException("program_name_taken", $"A program named '{name}' already exists.");

        var existing = await _db.Courses.Where(c => existingIds.Contains(c.Id)).ToListAsync(ct);
        if (existing.Count != existingIds.Count)
            throw new RequestValidationException("existingCourseIds", "One or more existing courses were not found.");

        var now = _time.GetUtcNow();
        var program = TrainingProgram.Create(name, now);
        foreach (var c in existing) program.AddCourse(c);
        foreach (var c in newCourses) program.AddCourse(Course.Create(c.Name!, c.Fee!.Value, now));

        _db.Programs.Add(program);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (_db.GetUniqueViolationConstraint(ex) == ConstraintNames.ProgramName)
        {
            _db.ResetTracking();
            throw new ConflictException("program_name_taken", $"A program named '{name}' already exists.");
        }

        await _cache.RemoveAsync(CacheKeys.Programs, ct);

        return new ProgramDto(program.Id, program.Name, program.CreatedAt,
            program.ProgramCourses
                .Select(pc => new CourseDto(pc.Course.Id, pc.Course.Name, pc.Course.Fee, pc.Course.UpdatedAt))
                .OrderBy(c => c.Name)
                .ToList());
    }

    /// <summary>
    /// Changes the current fee of a course. Existing admissions are unaffected because they
    /// hold their own fee snapshot in StudentCourses.
    /// </summary>
    public async Task<CourseDto> UpdateCourseAsync(int courseId, UpdateCourseRequest request, CancellationToken ct)
    {
        new Validator()
            .Check(request.Fee is > 0 and <= FeeCalculator.MaxCourseFee, "fee",
                $"Course fee must be a whole taka amount between 1 and {FeeCalculator.MaxCourseFee:N0}.")
            .ThrowIfInvalid();

        var course = await _db.Courses.FirstOrDefaultAsync(c => c.Id == courseId, ct)
                     ?? throw new NotFoundException($"Course {courseId} was not found.");

        course.UpdateFee(request.Fee!.Value, _time.GetUtcNow());
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync(CacheKeys.Programs, ct);

        return new CourseDto(course.Id, course.Name, course.Fee, course.UpdatedAt);
    }
}
