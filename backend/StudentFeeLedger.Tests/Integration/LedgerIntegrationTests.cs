using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StudentFeeLedger.Infrastructure.Persistence;

namespace StudentFeeLedger.Tests.Integration;

public class AdmissionAndSetupTests : IClassFixture<LedgerApiFactory>
{
    private readonly HttpClient _client;
    public AdmissionAndSetupTests(LedgerApiFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task Admission_snapshots_fees_and_later_fee_change_does_not_affect_existing_students()
    {
        var branch = await _client.CreateBranch();
        var (program, courses) = await _client.CreateProgram(10_000, 15_000, 5_000);
        var studentId = await _client.Admit(branch, program, courses, 15m);

        var res = await _client.PatchAsJsonAsync($"/courses/{courses[1]}", new { fee = 20_000 });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var ledger = await _client.GetOk($"/students/{studentId}");
        Assert.Equal(30_000, ledger.GetProperty("totalFee").GetInt64());
        Assert.Equal(4_500, ledger.GetProperty("discountAmount").GetInt64());
        Assert.Equal(25_500, ledger.GetProperty("netPayable").GetInt64());
        Assert.Equal(15_000, ledger.GetProperty("courses")[1].GetProperty("fee").GetInt64());

        var newStudent = await _client.Admit(branch, program, courses, 15m);
        var newLedger = await _client.GetOk($"/students/{newStudent}");
        Assert.Equal(35_000, newLedger.GetProperty("totalFee").GetInt64());

        // Program list reflects the new current fee (cache invalidated).
        var programs = await _client.GetOk("/programs");
        var fee = programs.EnumerateArray().First(p => p.GetProperty("id").GetInt32() == program)
            .GetProperty("courses").EnumerateArray().First(c => c.GetProperty("id").GetInt32() == courses[1])
            .GetProperty("fee").GetInt64();
        Assert.Equal(20_000, fee);
    }

    [Fact]
    public async Task Admission_rejects_courses_outside_program_and_bad_discount()
    {
        var branch = await _client.CreateBranch();
        var (program, courses) = await _client.CreateProgram(1_000);
        var (_, otherCourses) = await _client.CreateProgram(2_000);

        var res = await _client.PostAsJsonAsync("/students", new
        {
            name = "X", mobile = "01712345678", branchId = branch, programId = program,
            courseIds = new[] { courses[0], otherCourses[0] }, discountPercent = 10,
        });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);

        res = await _client.PostAsJsonAsync("/students", new
        {
            name = "X", mobile = "01712345678", branchId = branch, programId = program,
            courseIds = courses, discountPercent = 10.555,
        });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Admission_discount_uses_midpoint_away_from_zero_rounding()
    {
        var branch = await _client.CreateBranch();
        var (program, courses) = await _client.CreateProgram(1_001);
        var student = await _client.Admit(branch, program, courses, 50);
        var ledger = await _client.GetOk($"/students/{student}");
        Assert.Equal(501, ledger.GetProperty("discountAmount").GetInt64());
        Assert.Equal(500, ledger.GetProperty("netPayable").GetInt64());
    }

    [Fact]
    public async Task Duplicate_branch_name_returns_409()
    {
        var name = $"Dup {Guid.NewGuid():N}"[..16];
        await _client.CreateBranch(name);
        var res = await _client.PostAsJsonAsync("/branches", new { name });
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
    }

    [Fact]
    public async Task Student_list_can_be_filtered_by_admission_branch()
    {
        var branchA = await _client.CreateBranch();
        var branchB = await _client.CreateBranch();
        var (program, courses) = await _client.CreateProgram(1_000);
        var inA = await _client.Admit(branchA, program, courses);
        var inB = await _client.Admit(branchB, program, courses);

        var listA = await _client.GetOk($"/students?branchId={branchA}&pageSize=100");
        var a = Assert.Single(listA.GetProperty("items").EnumerateArray());
        Assert.Equal(inA, a.GetProperty("id").GetInt64());
        Assert.Equal(branchA, a.GetProperty("admissionBranchId").GetInt32());
        Assert.False(string.IsNullOrEmpty(a.GetProperty("admissionBranchName").GetString()));

        var listB = await _client.GetOk($"/students?branchId={branchB}&pageSize=100");
        Assert.Equal(inB, Assert.Single(listB.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt64());

        // Without a branch filter, students from every branch are listed.
        var all = await _client.GetOk("/students?pageSize=100");
        var ids = all.GetProperty("items").EnumerateArray().Select(s => s.GetProperty("id").GetInt64()).ToList();
        Assert.Contains(inA, ids);
        Assert.Contains(inB, ids);
    }
}

public class PaymentTests : IClassFixture<LedgerApiFactory>
{
    private readonly LedgerApiFactory _factory;
    private readonly HttpClient _client;

    public PaymentTests(LedgerApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<(int Branch, long Student)> NewStudent(params long[] fees)
    {
        var branch = await _client.CreateBranch();
        var (program, courses) = await _client.CreateProgram(fees.Length == 0 ? new long[] { 10_000, 15_000, 5_000 } : fees);
        var student = await _client.Admit(branch, program, courses, fees.Length == 0 ? 15m : 0m);
        return (branch, student);
    }

    [Fact]
    public async Task Partial_and_full_payments_then_overpayment_is_422()
    {
        var (branch, student) = await NewStudent(); // payable 25,500

        Assert.Equal(HttpStatusCode.Created, (await _client.Pay(student, branch, 15_000)).StatusCode);
        var over = await _client.Pay(student, branch, 10_501);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, over.StatusCode);
        Assert.Equal("overpayment", (await over.ReadJson()).GetProperty("code").GetString());

        Assert.Equal(HttpStatusCode.Created, (await _client.Pay(student, branch, 10_500)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.Pay(student, branch, 1)).StatusCode);

        var ledger = await _client.GetOk($"/students/{student}");
        Assert.Equal(0, ledger.GetProperty("due").GetInt64());
        Assert.Equal(25_500, ledger.GetProperty("totalPaid").GetInt64());
    }

    [Fact]
    public async Task Invalid_amount_and_future_received_at_are_rejected()
    {
        var (branch, student) = await NewStudent();
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.Pay(student, branch, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.Pay(student, branch, -5)).StatusCode);
        var future = await _client.Pay(student, branch, 100, DateTimeOffset.UtcNow.AddMinutes(5));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, future.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.Pay(999_999, branch, 100)).StatusCode);
    }

    [Fact]
    public async Task Concurrent_payments_for_one_student_never_overpay()
    {
        var (branch, student) = await NewStudent(); // due 25,500

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => _client.Pay(student, branch, 5_000)));

        Assert.Equal(5, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(15, results.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));

        var ledger = await _client.GetOk($"/students/{student}");
        Assert.Equal(25_000, ledger.GetProperty("totalPaid").GetInt64());
        Assert.Equal(500, ledger.GetProperty("due").GetInt64());
    }

    [Fact]
    public async Task Receipts_are_sequential_and_gap_free_per_branch_even_with_failures()
    {
        var (branchA, s1) = await NewStudent(1_000);
        var branchB = await _client.CreateBranch();
        var (program, courses) = await _client.CreateProgram(1_000);
        var s2 = await _client.Admit(branchA, program, courses);

        var receipts = new List<string>();
        async Task PayOk(long s, int b, long amount) =>
            receipts.Add((await (await _client.Pay(s, b, amount)).ReadJson()).GetProperty("receiptNumber").GetString()!);

        await PayOk(s1, branchA, 100);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.Pay(s1, branchA, 5_000)).StatusCode); // failed: no number consumed
        await PayOk(s2, branchA, 100);
        var bReceipt = (await (await _client.Pay(s1, branchB, 100)).ReadJson()).GetProperty("receiptNumber").GetString()!;
        await PayOk(s1, branchA, 100);

        var branches = await _client.GetOk("/branches");
        string Code(int id) => branches.EnumerateArray().First(b => b.GetProperty("id").GetInt32() == id).GetProperty("code").GetString()!;

        Assert.Equal(new[] { $"{Code(branchA)}00000001", $"{Code(branchA)}00000002", $"{Code(branchA)}00000003" }, receipts);
        Assert.Equal($"{Code(branchB)}00000001", bReceipt);
    }

    [Fact]
    public async Task Concurrent_payments_across_two_api_instances_get_unique_contiguous_receipts()
    {
        await using var second = _factory.CreateSecondInstance();
        var client2 = second.CreateClient();

        var branch = await _client.CreateBranch();
        var (program, courses) = await _client.CreateProgram(1_000_000);
        var students = new List<long>();
        for (var i = 0; i < 5; i++) students.Add(await _client.Admit(branch, program, courses));

        var tasks = Enumerable.Range(0, 60)
            .Select(i => (i % 2 == 0 ? _client : client2).Pay(students[i % students.Count], branch, 1_000));
        var results = await Task.WhenAll(tasks);
        Assert.All(results, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));

        var numbers = new List<long>();
        foreach (var r in results)
            numbers.Add(long.Parse((await r.ReadJson()).GetProperty("receiptNumber").GetString()![2..]));
        numbers.Sort();
        Assert.Equal(Enumerable.Range(1, 60).Select(n => (long)n), numbers);
    }

    [Fact]
    public async Task Idempotency_key_returns_original_payment_and_rejects_different_payload()
    {
        var (branch, student) = await NewStudent();
        var key = Guid.NewGuid();

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _client.Pay(student, branch, 1_000, key: key)));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, results.Count(r => r.StatusCode == HttpStatusCode.OK && r.Headers.Contains("Idempotent-Replayed")));

        var ids = new HashSet<long>();
        foreach (var r in results) ids.Add((await r.ReadJson()).GetProperty("paymentId").GetInt64());
        Assert.Single(ids);

        Assert.Equal(HttpStatusCode.Conflict, (await _client.Pay(student, branch, 2_000, key: key)).StatusCode);
        var ledger = await _client.GetOk($"/students/{student}");
        Assert.Equal(1, ledger.GetProperty("payments").GetArrayLength());
    }

    [Fact]
    public async Task Reversal_keeps_original_restores_due_and_second_reversal_is_409()
    {
        var (branch, student) = await NewStudent();
        var payment = (await (await _client.Pay(student, branch, 10_000)).ReadJson()).GetProperty("paymentId").GetInt64();

        Assert.Equal(HttpStatusCode.BadRequest, (await _client.Reverse(payment, "  ")).StatusCode);

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _client.Reverse(payment, "Wrong amount")));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        Assert.Equal(HttpStatusCode.Conflict, (await _client.Reverse(payment, "again")).StatusCode);

        var ledger = await _client.GetOk($"/students/{student}");
        var p = ledger.GetProperty("payments")[0];
        Assert.Equal(10_000, p.GetProperty("amount").GetInt64());
        Assert.True(p.GetProperty("isReversed").GetBoolean());
        Assert.Equal("Wrong amount", p.GetProperty("reversal").GetProperty("reason").GetString());
        Assert.Equal(25_500, ledger.GetProperty("due").GetInt64());
        Assert.Equal(10_000, ledger.GetProperty("totalReversed").GetInt64());
    }

    [Fact]
    public async Task Payments_cannot_be_updated_or_deleted_at_database_level()
    {
        var (branch, student) = await NewStudent();
        var payment = (await (await _client.Pay(student, branch, 1_000)).ReadJson()).GetProperty("paymentId").GetInt64();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var ex = await Assert.ThrowsAnyAsync<Exception>(() =>
            db.Database.ExecuteSqlAsync($"UPDATE payments SET amount = 1 WHERE id = {payment}"));
        Assert.Contains("append-only", ex.Message);
        await Assert.ThrowsAnyAsync<Exception>(() =>
            db.Database.ExecuteSqlAsync($"DELETE FROM payments WHERE id = {payment}"));
    }
}

/// <summary>Uses a controllable clock so payments and reversals happen on specific Dhaka dates.</summary>
public class DailyCollectionReportTests : IClassFixture<FakeClockLedgerApiFactory>
{
    private readonly FakeClockLedgerApiFactory _factory;
    private readonly HttpClient _client;

    public DailyCollectionReportTests(FakeClockLedgerApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private static readonly TimeSpan Dhaka = TimeSpan.FromHours(6);

    [Fact]
    public async Task Later_reversal_does_not_rewrite_earlier_report_and_dhaka_day_boundaries_apply()
    {
        var clock = _factory.FakeTime!;
        clock.SetUtcNow(new DateTimeOffset(2026, 12, 17, 10, 0, 0, Dhaka).ToUniversalTime());

        var branch = await _client.CreateBranch();
        var (program, courses) = await _client.CreateProgram(50_000);
        var s1 = await _client.Admit(branch, program, courses);
        var s2 = await _client.Admit(branch, program, courses);

        // 17 Dec: payment A 10,000 and B 5,000.
        var a = (await (await _client.Pay(s1, branch, 10_000)).ReadJson()).GetProperty("paymentId").GetInt64();
        await _client.Pay(s2, branch, 5_000);

        // Boundary cases: 00:30 on 17 Dec Dhaka is 18:30 UTC on 16 Dec -> counts on 17 Dec.
        await _client.Pay(s2, branch, 700, new DateTimeOffset(2026, 12, 16, 18, 30, 0, TimeSpan.Zero));
        // 23:59 on 16 Dec Dhaka -> counts on 16 Dec.
        await _client.Pay(s2, branch, 300, new DateTimeOffset(2026, 12, 16, 23, 59, 0, Dhaka));

        // 18 Dec: payment A reversed.
        clock.SetUtcNow(new DateTimeOffset(2026, 12, 18, 11, 0, 0, Dhaka).ToUniversalTime());
        Assert.Equal(HttpStatusCode.Created, (await _client.Reverse(a, "Entered against wrong student")).StatusCode);

        var d16 = await _client.GetOk($"/branches/{branch}/collections?date=2026-12-16");
        var d17 = await _client.GetOk($"/branches/{branch}/collections?date=2026-12-17");
        var d18 = await _client.GetOk($"/branches/{branch}/collections?date=2026-12-18");

        Assert.Equal(300, d16.GetProperty("paymentsTotal").GetInt64());

        Assert.Equal(15_700, d17.GetProperty("paymentsTotal").GetInt64());
        Assert.Equal(0, d17.GetProperty("reversalsTotal").GetInt64());
        Assert.Equal(15_700, d17.GetProperty("netCollection").GetInt64());
        Assert.Equal(3, d17.GetProperty("paymentCount").GetInt32());

        Assert.Equal(0, d18.GetProperty("paymentsTotal").GetInt64());
        Assert.Equal(10_000, d18.GetProperty("reversalsTotal").GetInt64());
        Assert.Equal(-10_000, d18.GetProperty("netCollection").GetInt64());

        // Reversal is reported under the original payment's branch, not another branch.
        var other = await _client.CreateBranch();
        var dOther = await _client.GetOk($"/branches/{other}/collections?date=2026-12-18");
        Assert.Equal(0, dOther.GetProperty("reversalsTotal").GetInt64());
    }

    [Fact]
    public async Task All_branches_report_combines_every_branch_and_single_branch_report_does_not()
    {
        var clock = _factory.FakeTime!;
        clock.SetUtcNow(new DateTimeOffset(2027, 1, 5, 12, 0, 0, Dhaka).ToUniversalTime());

        var branchA = await _client.CreateBranch();
        var branchB = await _client.CreateBranch();
        var (program, courses) = await _client.CreateProgram(50_000);
        var student = await _client.Admit(branchA, program, courses);

        await _client.Pay(student, branchA, 1_000);
        var b = (await (await _client.Pay(student, branchB, 2_500)).ReadJson()).GetProperty("paymentId").GetInt64();
        Assert.Equal(HttpStatusCode.Created, (await _client.Reverse(b, "Wrong amount")).StatusCode);

        var all = await _client.GetOk("/collections?date=2027-01-05");
        Assert.Equal(JsonValueKind.Null, all.GetProperty("branchId").ValueKind);
        Assert.Equal(3_500, all.GetProperty("paymentsTotal").GetInt64());
        Assert.Equal(2_500, all.GetProperty("reversalsTotal").GetInt64());
        Assert.Equal(1_000, all.GetProperty("netCollection").GetInt64());
        var paymentBranches = all.GetProperty("payments").EnumerateArray()
            .Select(p => p.GetProperty("branchId").GetInt32()).ToList();
        Assert.Equal(new[] { branchA, branchB }, paymentBranches);
        Assert.Equal(branchB, all.GetProperty("reversals")[0].GetProperty("branchId").GetInt32());
        Assert.False(string.IsNullOrEmpty(all.GetProperty("payments")[0].GetProperty("branchName").GetString()));

        var onlyA = await _client.GetOk($"/branches/{branchA}/collections?date=2027-01-05");
        Assert.Equal(1_000, onlyA.GetProperty("paymentsTotal").GetInt64());
        Assert.Equal(0, onlyA.GetProperty("reversalsTotal").GetInt64());

        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/collections?date=05-01-2027")).StatusCode);
    }

    [Fact]
    public async Task Invalid_date_is_400_and_unknown_branch_is_404()
    {
        var branch = await _client.CreateBranch();
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync($"/branches/{branch}/collections?date=17-12-2026")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/branches/99999/collections?date=2026-12-17")).StatusCode);
    }
}
