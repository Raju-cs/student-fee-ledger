using Microsoft.EntityFrameworkCore;
using StudentFeeLedger.Application.Common;
using StudentFeeLedger.Domain.Entities;
using StudentFeeLedger.Domain.Services;

namespace StudentFeeLedger.Application.Branches;

public sealed record CreateBranchRequest(string? Name, string? Code);

public sealed record BranchDto(int Id, string Code, string Name, DateTimeOffset CreatedAt);

public sealed class BranchService
{
    public const int MaxNameLength = 100;

    private readonly IAppDbContext _db;
    private readonly ICacheService _cache;
    private readonly TimeProvider _time;

    public BranchService(IAppDbContext db, ICacheService cache, TimeProvider time)
    {
        _db = db;
        _cache = cache;
        _time = time;
    }

    public Task<IReadOnlyList<BranchDto>> ListAsync(CancellationToken ct) =>
        _cache.GetOrCreateAsync<IReadOnlyList<BranchDto>>(
            CacheKeys.Branches,
            async token => await _db.Branches.AsNoTracking()
                .OrderBy(b => b.Code)
                .Select(b => new BranchDto(b.Id, b.Code, b.Name, b.CreatedAt))
                .ToListAsync(token),
            CacheKeys.ReferenceDataTtl,
            ct);

    public async Task<BranchDto> CreateAsync(CreateBranchRequest request, CancellationToken ct)
    {
        var name = request.Name?.Trim() ?? "";
        var code = string.IsNullOrWhiteSpace(request.Code) ? null : request.Code.Trim();

        new Validator()
            .Check(name.Length > 0, "name", "Branch name is required.")
            .Check(name.Length <= MaxNameLength, "name", $"Branch name must be at most {MaxNameLength} characters.")
            .Check(code is null || ReceiptNumber.IsValidBranchCode(code), "code", "Branch code must be two digits between 01 and 99 (e.g. 01).")
            .ThrowIfInvalid();

        if (await _db.Branches.AnyAsync(b => b.Name.ToLower() == name.ToLower(), ct))
            throw new ConflictException("branch_name_taken", $"A branch named '{name}' already exists.");

        // No code given: take the first free one (01, 02, ...).
        code ??= await NextFreeCodeAsync(ct);
        if (await _db.Branches.AnyAsync(b => b.Code == code, ct))
            throw new ConflictException("branch_code_taken", $"Branch code {code} is already used by another branch.");

        var branch = Branch.Create(code, name, _time.GetUtcNow());
        _db.Branches.Add(branch);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (_db.GetUniqueViolationConstraint(ex) is not null)
        {
            // Two branches created at the same moment with the same name or code.
            _db.ResetTracking();
            throw new ConflictException("branch_taken", "A branch with this name or code was just created. Please try again.");
        }

        await _cache.RemoveAsync(CacheKeys.Branches, ct);
        return new BranchDto(branch.Id, branch.Code, branch.Name, branch.CreatedAt);
    }

    private async Task<string> NextFreeCodeAsync(CancellationToken ct)
    {
        var used = (await _db.Branches.AsNoTracking().Select(b => b.Code).ToListAsync(ct)).ToHashSet();
        for (var i = 1; i <= 99; i++)
        {
            var candidate = i.ToString("00");
            if (!used.Contains(candidate)) return candidate;
        }
        throw new ConflictException("branch_capacity", "All 99 branch codes are already used.");
    }
}
