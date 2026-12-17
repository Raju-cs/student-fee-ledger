using Microsoft.Extensions.DependencyInjection;
using StudentFeeLedger.Application.Branches;
using StudentFeeLedger.Application.Payments;
using StudentFeeLedger.Application.Programs;
using StudentFeeLedger.Application.Reports;
using StudentFeeLedger.Application.Students;

namespace StudentFeeLedger.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<BranchService>();
        services.AddScoped<ProgramService>();
        services.AddScoped<StudentService>();
        services.AddScoped<PaymentService>();
        services.AddScoped<ReportService>();
        return services;
    }
}
