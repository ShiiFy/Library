namespace Library.Common;

public record ReaderEligibility(bool Active, int LoanLimit);
public record CheckoutAccess(bool Allowed, Guid? ReservationId);
public record CopyReleased(Guid EventId, Guid BookId, Guid CopyId);
public record ReservationCollected(Guid EventId, Guid ReservationId, Guid CopyId, Guid ReaderId);
public record LoanCharge(Guid EventId, Guid LoanId, Guid ReaderId, int LateDays, bool Lost);
public record FineQuote(Guid Id, Guid ReaderId, int AmountMinor, string Currency, bool Payable);
public record SettleFine(Guid PaymentId, Guid FineId, Guid ReaderId, int AmountMinor, string Currency);
public record PaymentSettlement(Guid PaymentId, Guid FineId, bool Accepted);
public record NotifyReader(Guid EventId, Guid ReaderId, NotificationKind Kind, string Message);
public enum NotificationKind { ReturnReminder, ReservationReady, FineCharged, PaymentSucceeded, PaymentFailed, LoanIssued, BookApproved }

public static class LibraryEvents
{
    public static void Notify(this ServiceDb db, Guid readerId, NotificationKind kind, string message, DateTime now) =>
        db.Send("Notifications", "/internal/notifications/events",
            new NotifyReader(Guid.NewGuid(), readerId, kind, message), now);
}
public record CopyStatus(bool Available);
public record QueueStatus(bool Waiting);
