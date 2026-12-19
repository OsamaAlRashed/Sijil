using Sijil.Agenda.Models;
using Sijil.App.Services;
using Sijil.Prayer.Abstractions;
using Sijil.Prayer.Enums;
using Sijil.Prayer.Models;

#if ANDROID || IOS
using Plugin.LocalNotification;
using Plugin.LocalNotification.AndroidOption;
#endif

namespace Sijil.App.Platform;

#if ANDROID || IOS

/// <summary>
/// Prayer reminders and appointment reminders as real device notifications (Plugin.LocalNotification).
/// Ids: prayer reminders use <see cref="ScheduledReminder.NotificationId"/>; appointments use 900,000,000+.
/// </summary>
internal sealed class LocalNotifications : IReminderScheduler, IAppNotifications
{
    public const string PrayerChannel = "prayer";
    public const string PrayerFinalChannel = "prayer_final";
    public const string AgendaChannel = "agenda";
    public const int ActionPrayed = 100;
    public const int ActionSnooze = 101;

    private const int AppointmentIdBase = 900_000_000;

    public bool IsSupported => true;

    public async Task<bool> RequestPermissionAsync()
        => await LocalNotificationCenter.Current.AreNotificationsEnabled()
           || await LocalNotificationCenter.Current.RequestNotificationPermission();

    public Task ReplaceAsync(DateOnly date, IReadOnlyList<ScheduledReminder> reminders, CancellationToken cancellationToken = default)
    {
        // Cancel every reminder this day could have had, then schedule the current plan.
        var possible = Enum.GetValues<PrayerName>()
            .SelectMany(p => Enum.GetValues<ReminderLevel>().Select(l => new ScheduledReminder(date, p, l, default, false, false).NotificationId))
            .ToArray();

        LocalNotificationCenter.Current.Cancel(possible);

        return Task.WhenAll(reminders.Select(ShowAsync));
    }

    public Task CancelAsync(DateOnly date, PrayerName prayer, CancellationToken cancellationToken = default)
    {
        var ids = Enum.GetValues<ReminderLevel>()
            .Select(l => new ScheduledReminder(date, prayer, l, default, false, false).NotificationId)
            .ToArray();

        LocalNotificationCenter.Current.Cancel(ids);
        LocalNotificationCenter.Current.Clear(ids);

        return Task.CompletedTask;
    }

    public Task ScheduleAppointmentAsync(Appointment appointment)
    {
        if (appointment.RemindBefore is not { } before || appointment.Start - before <= DateTimeOffset.Now)
            return Task.CompletedTask;

        return LocalNotificationCenter.Current.Show(new NotificationRequest
        {
            NotificationId = AppointmentId(appointment.Id),
            Title = appointment.Title,
            Description = $"الساعة {appointment.Start:HH:mm}{(appointment.Place is null ? "" : $" · {appointment.Place}")}",
            Schedule = new NotificationRequestSchedule { NotifyTime = (appointment.Start - before).LocalDateTime },
            Android = new AndroidOptions { ChannelId = AgendaChannel },
        });
    }

    public Task CancelAppointmentAsync(Guid appointmentId)
    {
        LocalNotificationCenter.Current.Cancel(AppointmentId(appointmentId));
        return Task.CompletedTask;
    }

    private static Task ShowAsync(ScheduledReminder reminder)
    {
        var (title, description) = Words(reminder);

        return LocalNotificationCenter.Current.Show(new NotificationRequest
        {
            NotificationId = reminder.NotificationId,
            Title = title,
            Description = description,
            ReturningData = $"{reminder.Date:yyyy-MM-dd}|{reminder.Prayer}",
            CategoryType = NotificationCategoryType.Status,
            Silent = !reminder.PlaySound,
            Schedule = new NotificationRequestSchedule { NotifyTime = reminder.At.LocalDateTime },
            Android = new AndroidOptions
            {
                ChannelId = reminder.Level == ReminderLevel.Final ? PrayerFinalChannel : PrayerChannel,
                Ongoing = reminder.Persistent,
                Priority = reminder.Level == ReminderLevel.Final ? AndroidPriority.High : AndroidPriority.Default,
            },
        });
    }

    private static (string Title, string Description) Words(ScheduledReminder r) => r.Level switch
    {
        ReminderLevel.AtAdhan => ($"حان وقت {r.Prayer.ToArabic()}", "اضغط «صلّيت» لما تخلص."),
        ReminderLevel.Gentle => ($"تذكير: {r.Prayer.ToArabic()}", "إذا صلّيت، اضغط «صلّيت»."),
        ReminderLevel.Final => ($"لسا ما أشّرت على {r.Prayer.ToArabic()}", "وقتها قرّب يخلص."),
        _ => ($"تذكير: {r.Prayer.ToArabic()}", "متل ما طلبت."),
    };

    private static int AppointmentId(Guid id)
        => AppointmentIdBase + (int)((uint)id.GetHashCode() % 99_000_000);

    /// <summary>Channels and the "صلّيت" / "بعد 10 د" buttons. Called from MauiProgram.</summary>
    public static void Configure(ILocalNotificationBuilder builder)
    {
        builder.AddCategory(new NotificationCategory(NotificationCategoryType.Status)
        {
            ActionList =
            [
                new NotificationAction(ActionPrayed) { Title = "صلّيت ✓" },
                new NotificationAction(ActionSnooze) { Title = "بعد 10 د" },
            ],
        });

#if ANDROID
        builder.AddAndroid(android =>
        {
            android.AddChannel(new NotificationChannelRequest { Id = PrayerChannel, Name = "تذكيرات الصلاة", Importance = AndroidImportance.Default });
            android.AddChannel(new NotificationChannelRequest { Id = PrayerFinalChannel, Name = "التذكير الأخير", Importance = AndroidImportance.High });
            android.AddChannel(new NotificationChannelRequest { Id = AgendaChannel, Name = "المواعيد", Importance = AndroidImportance.Default });
        });
#endif
    }

    /// <summary>Handles the buttons on a prayer notification.</summary>
    public static void HandleActions(IServiceProvider services)
    {
        LocalNotificationCenter.Current.NotificationActionTapped += async e =>
        {
            if (e.Request?.ReturningData?.Split('|') is not [var dateText, var prayerText]
                || !DateOnly.TryParse(dateText, out var date)
                || !Enum.TryParse<PrayerName>(prayerText, out var prayer))
                return;

            var prayers = services.GetRequiredService<IPrayerService>();

            if (e.ActionId == ActionPrayed)
                await prayers.MarkAsPrayedAsync(prayer, date);
            else if (e.ActionId == ActionSnooze)
                await prayers.SnoozeAsync(prayer, TimeSpan.FromMinutes(10));
        };
    }
}

#else

/// <summary>Windows: no scheduled notifications. Prayer reminders come from the phone.</summary>
internal sealed class LocalNotifications : IAppNotifications
{
    public bool IsSupported => false;

    public Task<bool> RequestPermissionAsync() => Task.FromResult(false);

    public Task ScheduleAppointmentAsync(Appointment appointment) => Task.CompletedTask;

    public Task CancelAppointmentAsync(Guid appointmentId) => Task.CompletedTask;
}

#endif
