using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;
using StudentFeeLedger.Domain.Entities;

namespace StudentFeeLedger.Infrastructure.Persistence;

/// <summary>
/// Applies migrations (and optional demo seed data) at startup. Several API instances may start
/// at the same time, so the work runs under a PostgreSQL advisory lock.
/// </summary>
public sealed class DatabaseInitializer
{
    private const long AdvisoryLockKey = 0x5346_4C00; // "SFL"

    private readonly AppDbContext _db;
    private readonly TimeProvider _time;
    private readonly ILogger<DatabaseInitializer> _logger;

    public DatabaseInitializer(AppDbContext db, TimeProvider time, ILogger<DatabaseInitializer> logger)
    {
        _db = db;
        _time = time;
        _logger = logger;
    }

    public async Task InitializeAsync(bool seedDemoData, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await InitializeOnceAsync(seedDemoData, ct);
                return;
            }
            catch (NpgsqlException ex) when (attempt < 30 && ex is not PostgresException)
            {
                _logger.LogWarning("Database not reachable yet (attempt {Attempt}): {Message}", attempt, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
        }
    }

    private async Task InitializeOnceAsync(bool seedDemoData, CancellationToken ct)
    {
        var creator = _db.GetService<IRelationalDatabaseCreator>();
        if (!await creator.ExistsAsync(ct))
        {
            try { await creator.CreateAsync(ct); }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.DuplicateDatabase) { }
        }

        await _db.Database.OpenConnectionAsync(ct);
        try
        {
            await _db.Database.ExecuteSqlAsync($"SELECT pg_advisory_lock({AdvisoryLockKey})", ct);
            try
            {
                await _db.Database.MigrateAsync(ct);
                if (seedDemoData) await SeedAsync(ct);
            }
            finally
            {
                await _db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({AdvisoryLockKey})", CancellationToken.None);
            }
        }
        finally
        {
            await _db.Database.CloseConnectionAsync();
        }
    }

    private async Task SeedAsync(CancellationToken ct)
    {
        if (await _db.Branches.AnyAsync(ct)) return;

        var now = _time.GetUtcNow();
        _db.Branches.AddRange(
            Branch.Create("01", "Dhanmondi", now),
            Branch.Create("02", "Mirpur", now),
            Branch.Create("03", "Uttara", now));

        var web = TrainingProgram.Create("Full Stack Web Development", now);
        web.AddCourse(Course.Create("Frontend", 10_000, now));
        web.AddCourse(Course.Create("Backend", 15_000, now));
        web.AddCourse(Course.Create("Database", 5_000, now));

        var data = TrainingProgram.Create("Data Science", now);
        data.AddCourse(Course.Create("Python Programming", 12_000, now));
        data.AddCourse(Course.Create("Machine Learning", 18_000, now));
        data.AddCourse(Course.Create("Statistics", 6_000, now));

        _db.Programs.AddRange(web, data);
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Seeded demo branches and programs");
    }
}
