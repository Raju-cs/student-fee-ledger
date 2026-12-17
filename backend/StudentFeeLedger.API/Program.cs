using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi.Models;
using StudentFeeLedger.API.Infrastructure;
using StudentFeeLedger.Application;
using StudentFeeLedger.Infrastructure;
using StudentFeeLedger.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services
    .AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
    .ConfigureApiBehaviorOptions(o =>
    {
        // Malformed JSON / wrong types -> consistent 400 problem details.
        o.InvalidModelStateResponseFactory = ctx =>
        {
            var problem = new ValidationProblemDetails(ctx.ModelState)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "The request is invalid.",
                Detail = "One or more fields could not be read. Check the values and try again.",
            };
            problem.Extensions["code"] = "invalid_request";
            return new BadRequestObjectResult(problem);
        };
    });

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddHealthChecks();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Student Fee & Due Ledger API",
        Version = "v1",
        Description = "Multi-branch student fee, payment, reversal and daily collection API. Money values are whole taka. " +
                      "Business dates use Asia/Dhaka. POST payment/reversal accept an optional Idempotency-Key header (GUID).",
    });
    c.SupportNonNullableReferenceTypes();
});

var corsOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>()
                  ?? new[] { "http://localhost:5173", "http://localhost:3000" };
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(corsOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .WithExposedHeaders("Idempotent-Replayed", "X-Instance")));

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.UseSwagger();
app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "Student Fee & Due Ledger API v1"));

app.UseCors();

// Identify which instance served a request (useful when running several instances behind a proxy).
var instanceName = builder.Configuration["InstanceName"] ?? Environment.MachineName;
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Instance"] = instanceName;
    await next();
});

app.MapControllers();
app.MapHealthChecks("/health");
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

if (builder.Configuration.GetValue("Database:ApplyMigrations", true))
{
    using var scope = app.Services.CreateScope();
    var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
    await initializer.InitializeAsync(builder.Configuration.GetValue("Database:SeedDemoData", false), CancellationToken.None);
}

app.Run();

public partial class Program;
