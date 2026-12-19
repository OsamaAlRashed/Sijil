using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sijil.Reports.Abstractions;
using Sijil.Reports.Services;

namespace Sijil.Reports.DependencyInjection;

/// <summary>
/// Extension methods to add reports. Requires the prayer, quran, agenda and notes modules.
/// </summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSijilReports(this IServiceCollection services)
    {
        services.TryAddSingleton<IReportService, ReportService>();
        return services;
    }
}
