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

        var nameLower = name.ToLower();
        if (await _db.Branches.AnyAsync(b => b.Name.ToLower() == nameLower, ct))
            throw new ConflictException("branch_name_taken", $"A branch named '{name}' already exists.");

        // Auto-assigned codes can race with a concurrent create; the unique index decides and we retry.
        for (var attempt = 0; ; attempt++)
        {
            var assignedCode = code ?? await NextFreeCodeAsync(ct);
            var branch = Branch.Create(assignedCode, name, _time.GetUtcNow());
            _db.Branches.Add(branch);
            try
            {
                await _db.SaveChangesAsync(ct);
                await _cache.RemoveAsync(CacheKeys.Branches, ct);
                return new BranchDto(branch.Id, branch.Code, branch.Name, branch.CreatedAt);
            }
            catch (Exception ex) when (_db.GetUniqueViolationConstraint(ex) is { } constraint)
            {
                _db.ResetTracking();
                if (constraint == ConstraintNames.BranchName)
                    throw new ConflictException("branch_name_taken", $"A branch named '{name}' already exists.");
                if (constraint == ConstraintNames.BranchCode && code is not null)
                    throw new ConflictException("branch_code_taken", $"Branch code {code} is already used by another branch.");
                if (attempt >= 3) throw new ConflictException("branch_code_taken", "Could not allocate a branch code, please retry.");
            }
        }
    }

    private async Task<string> NextFreeCodeAsync(CancellationToken ct)
    {
        var used = (await _db.Branches.AsNoTracking().Select(b => b.Code).ToListAsync(ct)).ToHashSet();
        for (var i = 1; i <= 99; i++)
        {
            var candidate = i.ToString("00");
            if (!used.Contains(candidate)) return candidate;
        }
        throw new ConflictException("branch_capacity", "All 99 branch codes are in use; the 10-digit receipt format cannot represent more branches.");
    }
}
