// Load test for the Student Fee & Due Ledger API.
//
// Usage:
//   dotnet run -c Release -- [--targets http://localhost:8080,http://localhost:8081]
//                            [--branches 3] [--students 200] [--payments 3000] [--concurrency 64]
//
// Requests are spread round-robin across all targets (separate API instances sharing one
// database). After the run the tool verifies the financial invariants through the API:
//   * no student is overpaid (paid <= payable, due >= 0)
//   * the sum of successful payments equals what the ledgers report
//   * receipt numbers per branch are unique and contiguous 1..N (gap-free)
//   * a deliberate "hot student" burst never exceeds the due.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

var opts = Options.Parse(args);
var clients = opts.Targets.Select(t => new HttpClient { BaseAddress = new Uri(t), Timeout = TimeSpan.FromSeconds(60) }).ToArray();
var rr = 0;
HttpClient Next() => clients[(Interlocked.Increment(ref rr) & int.MaxValue) % clients.Length];

Console.WriteLine($"Targets: {string.Join(", ", opts.Targets)}");
Console.WriteLine($"Branches={opts.Branches} Students={opts.Students} Payments={opts.Payments} Concurrency={opts.Concurrency}");

// ---------- Setup ----------
var runId = Guid.NewGuid().ToString("N")[..6];
var branchIds = new List<int>();
for (var i = 0; i < opts.Branches; i++)
{
    var res = await clients[0].PostAsJsonAsync("/branches", new { name = $"LT {runId} {i}" });
    if (!res.IsSuccessStatusCode) throw new Exception($"Create branch failed: {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()} (99 branch codes max - use a fresh database)");
    branchIds.Add((await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32());
}

var program = await (await clients[0].PostAsJsonAsync("/programs", new
{
    name = $"LT Program {runId}",
    courses = new[] { new { name = "A", fee = 20_000L }, new { name = "B", fee = 30_000L } },
})).Content.ReadFromJsonAsync<JsonElement>();
var programId = program.GetProperty("id").GetInt32();
var courseIds = program.GetProperty("courses").EnumerateArray().Select(c => c.GetProperty("id").GetInt32()).ToArray();

var students = new ConcurrentBag<long>();
await Parallel.ForEachAsync(Enumerable.Range(0, opts.Students + 1), new ParallelOptions { MaxDegreeOfParallelism = 16 }, async (i, ct) =>
{
    var res = await Next().PostAsJsonAsync("/students", new
    {
        name = $"Load Student {i}", mobile = $"0171{i % 10_000_000:0000000}", branchId = branchIds[i % branchIds.Count],
        programId, courseIds, discountPercent = 10,
    }, ct);
    res.EnsureSuccessStatusCode();
    students.Add((await res.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetInt64());
});
var studentList = students.OrderBy(x => x).ToList();
var hotStudent = studentList[^1];          // reserved for the overpayment burst
var normalStudents = studentList[..^1];
Console.WriteLine($"Setup done: {branchIds.Count} branches, {studentList.Count} students (payable 45,000 each)");

// ---------- Mixed load: payments + reads ----------
var latencies = new ConcurrentBag<double>();
var statusCounts = new ConcurrentDictionary<string, int>();
var acceptedAmount = new ConcurrentDictionary<long, long>();
var rnd = new ThreadLocal<Random>(() => new Random(Guid.NewGuid().GetHashCode()));

async Task<HttpResponseMessage> Timed(string kind, Func<Task<HttpResponseMessage>> call)
{
    var sw = Stopwatch.StartNew();
    HttpResponseMessage res;
    try { res = await call(); }
    catch (Exception ex)
    {
        statusCounts.AddOrUpdate($"{kind} EXC {ex.GetType().Name}", 1, (_, v) => v + 1);
        throw;
    }
    sw.Stop();
    if (kind == "pay") latencies.Add(sw.Elapsed.TotalMilliseconds);
    statusCounts.AddOrUpdate($"{kind} {(int)res.StatusCode}", 1, (_, v) => v + 1);
    return res;
}

var total = Stopwatch.StartNew();
await Parallel.ForEachAsync(Enumerable.Range(0, opts.Payments), new ParallelOptions { MaxDegreeOfParallelism = opts.Concurrency }, async (i, ct) =>
{
    var r = rnd.Value!;
    var student = normalStudents[r.Next(normalStudents.Count)];
    var branch = branchIds[r.Next(branchIds.Count)];
    var amount = r.Next(1, 30) * 100L; // 100..2,900 taka; some students will hit their due and get 422
    try
    {
        var res = await Timed("pay", () => Next().PostAsJsonAsync($"/students/{student}/payments", new { branchId = branch, amount }, ct));
        if (res.StatusCode == HttpStatusCode.Created) acceptedAmount.AddOrUpdate(student, amount, (_, v) => v + amount);

        // Interleave reads like real cashiers do.
        if (i % 5 == 0) await Timed("ledger", () => Next().GetAsync($"/students/{student}", ct));
        if (i % 25 == 0) await Timed("list", () => Next().GetAsync("/students?search=Load&page=1&pageSize=20", ct));
    }
    catch (Exception) { /* counted above */ }
});
total.Stop();

// ---------- Hot student burst: 100 concurrent payments of 1,000 against a due of 45,000 ----------
var hotResults = await Task.WhenAll(Enumerable.Range(0, 100).Select(_ =>
    Next().PostAsJsonAsync($"/students/{hotStudent}/payments", new { branchId = branchIds[0], amount = 1_000L })));
var hotOk = hotResults.Count(r => r.StatusCode == HttpStatusCode.Created);
var hot422 = hotResults.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity);

// ---------- Verification ----------
var failures = new List<string>();

foreach (var s in normalStudents.Append(hotStudent))
{
    var ledger = await clients[0].GetFromJsonAsync<JsonElement>($"/students/{s}");
    var due = ledger.GetProperty("due").GetInt64();
    var paid = ledger.GetProperty("totalPaid").GetInt64();
    var payable = ledger.GetProperty("netPayable").GetInt64();
    if (due < 0 || paid > payable) failures.Add($"Student {s} overpaid: paid {paid} payable {payable}");
    var expected = s == hotStudent ? hotOk * 1_000L : acceptedAmount.GetValueOrDefault(s);
    if (paid != expected) failures.Add($"Student {s}: ledger paid {paid} but client saw {expected} accepted");
}
if (hotOk != 45) failures.Add($"Hot student: expected exactly 45 accepted payments of 1,000 (due 45,000), got {hotOk}");

var today = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(6)).ToString("yyyy-MM-dd");
var totalReceipts = 0;
foreach (var b in branchIds)
{
    var report = await clients[0].GetFromJsonAsync<JsonElement>($"/branches/{b}/collections?date={today}");
    var seqs = report.GetProperty("payments").EnumerateArray()
        .Select(p => long.Parse(p.GetProperty("receiptNumber").GetString()![2..])).OrderBy(x => x).ToList();
    totalReceipts += seqs.Count;
    if (!seqs.SequenceEqual(Enumerable.Range(1, seqs.Count).Select(x => (long)x)))
        failures.Add($"Branch {b}: receipt sequence is not contiguous 1..{seqs.Count}");
}

// ---------- Report ----------
var lat = latencies.OrderBy(x => x).ToArray();
double P(double q) => lat.Length == 0 ? 0 : lat[Math.Min(lat.Length - 1, (int)Math.Ceiling(q * lat.Length) - 1)];
var payCount = statusCounts.Where(kv => kv.Key.StartsWith("pay ")).Sum(kv => kv.Value);

Console.WriteLine();
Console.WriteLine("=== Results ===");
Console.WriteLine($"Mixed phase wall time: {total.Elapsed.TotalSeconds:F1}s, payment requests: {payCount}, throughput: {payCount / total.Elapsed.TotalSeconds:F0} payments/s");
Console.WriteLine($"Payment latency ms: p50 {P(0.50):F0} | p95 {P(0.95):F0} | p99 {P(0.99):F0} | max {(lat.Length > 0 ? lat[^1] : 0):F0}");
foreach (var kv in statusCounts.OrderBy(k => k.Key)) Console.WriteLine($"  {kv.Key,-28} {kv.Value}");
Console.WriteLine($"Hot student burst: {hotOk} accepted, {hot422} rejected with 422 (expected 45 / 55)");
Console.WriteLine($"Receipts verified across {branchIds.Count} branches: {totalReceipts}");
Console.WriteLine(failures.Count == 0 ? "INVARIANTS: ALL PASSED" : $"INVARIANTS: {failures.Count} FAILURE(S)");
foreach (var f in failures.Take(20)) Console.WriteLine("  - " + f);
var server5xx = statusCounts.Where(kv => kv.Key.Contains(" 5")).Sum(kv => kv.Value);
if (server5xx > 0) Console.WriteLine($"WARNING: {server5xx} server errors");
return failures.Count == 0 && server5xx == 0 ? 0 : 1;

sealed record Options(string[] Targets, int Branches, int Students, int Payments, int Concurrency)
{
    public static Options Parse(string[] args)
    {
        string Get(string name, string def)
        {
            var i = Array.IndexOf(args, "--" + name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : def;
        }
        return new Options(
            Get("targets", "http://localhost:8080").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            int.Parse(Get("branches", "3")),
            int.Parse(Get("students", "200")),
            int.Parse(Get("payments", "3000")),
            int.Parse(Get("concurrency", "64")));
    }
}
