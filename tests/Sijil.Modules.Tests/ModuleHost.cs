using Microsoft.Extensions.DependencyInjection;
using Sijil.Agenda.DependencyInjection;
using Sijil.Commands.DependencyInjection;
using Sijil.Notes.DependencyInjection;
using Sijil.Prayer.Abstractions;
using Sijil.Prayer.DependencyInjection;
using Sijil.Quran.DependencyInjection;
using Sijil.Reports.DependencyInjection;
using Sijil.Tests.Shared;

namespace Sijil.Modules.Tests;

/// <summary>
/// Every module wired together, as in the app, over an in-memory log.
/// </summary>
internal static class ModuleHost
{
    public static (ServiceProvider Services, FakeDateTimeProvider Clock) Create(
        DateTimeOffset now,
        Action<IServiceCollection>? configure = null,
        string deviceId = "phone")
        => TestHost.Create(now, s =>
        {
            s.AddSingleton<IPrayerTimesProvider, FakePrayerTimesProvider>();
            s.AddSijilPrayer();
            s.AddSijilQuran();
            s.AddSijilAgenda();
            s.AddSijilNotes();
            s.AddSijilReports();
            s.AddSijilCommands();
            configure?.Invoke(s);
        }, deviceId);
}
