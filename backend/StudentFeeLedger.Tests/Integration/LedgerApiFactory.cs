using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace StudentFeeLedger.Tests.Integration;

/// <summary>
/// Hosts the real API against a real, throwaway PostgreSQL database (one per test class).
/// Connection: env TEST_POSTGRES (default Host=localhost;Port=5432;Username=postgres;Password=postgres).
/// </summary>
public class LedgerApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static string ServerConnectionString =>
        Environment.GetEnvironmentVariable("TEST_POSTGRES")
        ?? "Host=localhost;Port=5432;Username=postgres;Password=postgres";

    public string DatabaseName { get; }
    public string ConnectionString { get; }
    public FakeTimeProvider? FakeTime { get; }
    private readonly bool _applyMigrations;

    public LedgerApiFactory() : this($"sfl_test_{Guid.NewGuid():N}", fakeTime: null, applyMigrations: true) { }

    protected LedgerApiFactory(string databaseName, FakeTimeProvider? fakeTime, bool applyMigrations)
    {
        DatabaseName = databaseName;
        FakeTime = fakeTime;
        _applyMigrations = applyMigrations;
        ConnectionString = new NpgsqlConnectionStringBuilder(ServerConnectionString)
        {
            Database = databaseName,
            MaxPoolSize = 200,
        }.ConnectionString;
    }

    /// <summary>A second API "instance" sharing this factory's database (separate DI container and pools).</summary>
    public LedgerApiFactory CreateSecondInstance() => new(DatabaseName, FakeTime, applyMigrations: false);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Postgres", ConnectionString);
        builder.UseSetting("ConnectionStrings:Redis", "");
        builder.UseSetting("Database:ApplyMigrations", _applyMigrations ? "true" : "false");
        builder.UseSetting("Database:SeedDemoData", "false");
        builder.ConfigureServices(services =>
        {
            if (FakeTime is not null)
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(FakeTime);
            }
        });
    }

    public Task InitializeAsync()
    {
        _ = Server; // build host => migrations run
        return Task.CompletedTask;
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        if (!_applyMigrations) return; // only the owner drops the database
        NpgsqlConnection.ClearAllPools();
        await using var conn = new NpgsqlConnection(ServerConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{DatabaseName}\" WITH (FORCE)", conn);
        await cmd.ExecuteNonQueryAsync();
    }
}

public sealed class FakeClockLedgerApiFactory : LedgerApiFactory
{
    public FakeClockLedgerApiFactory()
        : base($"sfl_test_{Guid.NewGuid():N}", new FakeTimeProvider(new DateTimeOffset(2026, 12, 17, 4, 0, 0, TimeSpan.Zero)), applyMigrations: true) { }
}

public static class Api
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<JsonElement> ReadJson(this HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        return string.IsNullOrEmpty(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    public static async Task<JsonElement> PostOk(this HttpClient client, string url, object body)
    {
        var res = await client.PostAsJsonAsync(url, body);
        var json = await res.ReadJson();
        if (!res.IsSuccessStatusCode) throw new Xunit.Sdk.XunitException($"POST {url} -> {(int)res.StatusCode}: {json}");
        return json;
    }

    public static async Task<JsonElement> GetOk(this HttpClient client, string url)
    {
        var res = await client.GetAsync(url);
        var json = await res.ReadJson();
        if (!res.IsSuccessStatusCode) throw new Xunit.Sdk.XunitException($"GET {url} -> {(int)res.StatusCode}: {json}");
        return json;
    }

    public static Task<HttpResponseMessage> Pay(this HttpClient client, long studentId, int branchId, long amount, DateTimeOffset? receivedAt = null, Guid? key = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, $"/students/{studentId}/payments")
        {
            Content = JsonContent.Create(new { branchId, amount, receivedAt }),
        };
        if (key is not null) req.Headers.Add("Idempotency-Key", key.Value.ToString());
        return client.SendAsync(req);
    }

    public static Task<HttpResponseMessage> Reverse(this HttpClient client, long paymentId, string reason, Guid? key = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, $"/payments/{paymentId}/reversal")
        {
            Content = JsonContent.Create(new { reason }),
        };
        if (key is not null) req.Headers.Add("Idempotency-Key", key.Value.ToString());
        return client.SendAsync(req);
    }

    public static async Task<int> CreateBranch(this HttpClient client, string? name = null) =>
        (await client.PostOk("/branches", new { name = name ?? $"Branch {Guid.NewGuid():N}"[..20] })).GetProperty("id").GetInt32();

    /// <summary>Creates a program with the given course fees; returns (programId, courseIds).</summary>
    public static async Task<(int ProgramId, int[] CourseIds)> CreateProgram(this HttpClient client, params long[] fees)
    {
        var json = await client.PostOk("/programs", new
        {
            name = $"Program {Guid.NewGuid():N}",
            courses = fees.Select((f, i) => new { name = $"Course {i + 1}", fee = f }).ToArray(),
        });
        // courses come back ordered by name: "Course 1", "Course 2", ...
        return (json.GetProperty("id").GetInt32(),
            json.GetProperty("courses").EnumerateArray().Select(c => c.GetProperty("id").GetInt32()).ToArray());
    }

    public static async Task<long> Admit(this HttpClient client, int branchId, int programId, int[] courseIds, decimal discountPercent = 0)
    {
        var json = await client.PostOk("/students", new
        {
            name = "Test Student",
            mobile = "01712345678",
            branchId,
            programId,
            courseIds,
            discountPercent,
        });
        return json.GetProperty("id").GetInt64();
    }
}
