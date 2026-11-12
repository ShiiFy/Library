using Library.Common;
using Library.Notifications;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

var app = ServiceHost.Build<NotificationsDb>(args, "notifications", services =>
{
    services.AddScoped<DeliveryJob>();
    services.AddHostedService<RecurringWorker<DeliveryJob>>();
});
var notifications = app.MapGroup("/api/notifications").RequireAuthorization().WithTags("Notifications");

notifications.MapGet("/", async (bool? unreadOnly, ClaimsPrincipal user, NotificationsDb db, CancellationToken ct) =>
{
    var readerId = user.Subject();
    return TypedResults.Ok(await db.Notifications
        .Where(item => item.ReaderId == readerId && item.Status == DeliveryStatus.Delivered)
        .Where(item => unreadOnly != true || item.ReadAt == null).OrderByDescending(item => item.CreatedAt).ToListAsync(ct));
}).WithSummary("Read your in-app inbox");

notifications.MapPut("/{id:guid}/read", async (Guid id, ClaimsPrincipal user, NotificationsDb db,
    TimeProvider clock, CancellationToken ct) =>
{
    var readerId = user.Subject();
    await using var transaction = await db.Write(ct);
    var item = await db.Notifications.FirstOrDefaultAsync(candidate => candidate.Id == id &&
        candidate.ReaderId == readerId && candidate.Status == DeliveryStatus.Delivered, ct)
        ?? throw ApiError.Missing("Notification");

    item.ReadAt ??= clock.GetUtcNow().UtcDateTime;
    await db.Commit(transaction, ct);
    return TypedResults.Ok(item);
});

notifications.MapGet("/preferences", async (ClaimsPrincipal user, NotificationsDb db, CancellationToken ct) =>
{
    var id = user.Subject();
    return TypedResults.Ok(await db.Preferences.FindAsync([id], ct) ?? new Preferences { ReaderId = id });
});

notifications.MapPut("/preferences", async (PreferencesForm form, ClaimsPrincipal user, NotificationsDb db, CancellationToken ct) =>
{
    if (form.ReturnReminders is null || form.Reservations is null || form.Fines is null || form.Payments is null)
        throw ApiError.Bad("All notification preferences must be provided.");
    await using var transaction = await db.Write(ct);
    var id = user.Subject();
    var prefs = await db.Preferences.FindAsync([id], ct);
    if (prefs is null)
    {
        prefs = new Preferences { ReaderId = id };
        db.Preferences.Add(prefs);
    }
    prefs.ReturnReminders = form.ReturnReminders.Value;
    prefs.Reservations = form.Reservations.Value;
    prefs.Fines = form.Fines.Value;
    prefs.Payments = form.Payments.Value;
    await db.Commit(transaction, ct);
    return TypedResults.Ok(prefs);
});

notifications.MapGet("/attempts", async (Guid readerId, NotificationsDb db, CancellationToken ct) =>
{
    Access.Ids(readerId);
    var attempts = from attempt in db.Attempts
                   join item in db.Notifications on attempt.NotificationId equals item.Id
                   where item.ReaderId == readerId
                   orderby attempt.AttemptedAt descending
                   select attempt;
    return TypedResults.Ok(await attempts.ToListAsync(ct));
}).RequireAuthorization("Staff");

app.MapPost("/internal/notifications/events", async (NotifyReader message, NotificationsDb db,
    TimeProvider clock, CancellationToken ct) =>
{
    Access.Ids(message.EventId, message.ReaderId);
    if (!Enum.IsDefined(message.Kind))
        throw ApiError.Bad("Unknown notification kind.");
    var text = Access.Text(message.Message, 500, "Message");
    await using var transaction = await db.Write(ct);
    if (await db.Accept(message.EventId, ct))
    {
        db.Notifications.Add(new Notification
        {
            Id = message.EventId, ReaderId = message.ReaderId, Kind = message.Kind,
            Message = text, CreatedAt = clock.GetUtcNow().UtcDateTime
        });
        await db.Commit(transaction, ct);
    }
    return TypedResults.NoContent();
}).RequireAuthorization("Internal").ExcludeFromDescription();

app.Run();
