using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Widget;
using Sijil.App.Services;

namespace Sijil.App.Droid;

/// <summary>
/// The command bar as a Home Screen widget. Widgets can't hold a text box, so each part opens Sijil
/// straight in the command bar: the bar empty, the chips with "مهمة" or "ذكرني" already typed.
/// </summary>
[BroadcastReceiver(Label = "@string/sijil_widget_name", Exported = true)]
[IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
[MetaData(AppWidgetManager.MetaDataAppwidgetProvider, Resource = "@xml/sijil_command_widget_info")]
public sealed class CommandWidget : AppWidgetProvider
{
    public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
    {
        if (context is null || appWidgetManager is null || appWidgetIds is null)
            return;

        var views = new RemoteViews(context.PackageName, Resource.Layout.sijil_command_widget);
        views.SetOnClickPendingIntent(Resource.Id.widget_bar, Open(context, 1, AppLinks.Command()));
        views.SetOnClickPendingIntent(Resource.Id.widget_task, Open(context, 2, AppLinks.Command("مهمة")));
        views.SetOnClickPendingIntent(Resource.Id.widget_reminder, Open(context, 3, AppLinks.Command("ذكرني")));
        views.SetOnClickPendingIntent(Resource.Id.widget_voice, Open(context, 4, AppLinks.Voice()));

        foreach (var id in appWidgetIds)
            appWidgetManager.UpdateAppWidget(id, views);
    }

    private static PendingIntent Open(Context context, int requestCode, string route)
    {
        var intent = new Intent(context, typeof(MainActivity))
            .SetAction($"sijil.widget.{requestCode}")
            .PutExtra(AppLinks.RouteExtra, route)
            .SetFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop | ActivityFlags.ClearTop);

        return PendingIntent.GetActivity(context, requestCode, intent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
    }
}
