using Library.Common;
using Library.Readers;
using System.Net.Mail;
using System.Security.Claims;

var app = ServiceHost.Build<ReadersDb>(args, "readers");
var readers = app.MapGroup("/api/readers").RequireAuthorization().WithTags("Readers");

readers.MapPut("/me", async (ProfileForm form, ClaimsPrincipal user, ReadersDb db, TimeProvider clock, CancellationToken ct) =>
{
    var name = Access.Text(form.Name, 120, "Name");
    var email = Access.Text(form.Email, 254, "Email");
    if (!MailAddress.TryCreate(email, out var address) || address.Address != email)
        throw ApiError.Bad("Enter a valid email address.");

    await using var transaction = await db.Write(ct);
    var id = user.Subject();
    var reader = await db.Readers.FindAsync([id], ct);
    if (reader is null)
    {
        reader = new Reader { Id = id, CardNumber = Guid.NewGuid(), CreatedAt = clock.GetUtcNow().UtcDateTime };
        db.Readers.Add(reader);
    }
    reader.Name = name;
    reader.Email = email;
    await db.Commit(transaction, ct);
    return TypedResults.Ok(reader);
}).WithSummary("Create or update your profile and get a library card");

readers.MapGet("/me", async (ClaimsPrincipal user, ReadersDb db, CancellationToken ct) =>
    TypedResults.Ok(await Find(db, user.Subject(), ct)));

readers.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ReadersDb db, CancellationToken ct) =>
{
    user.RequireOwner(id);
    return TypedResults.Ok(await Find(db, id, ct));
});

readers.MapPut("/{id:guid}/restrictions", async (Guid id, RestrictionsForm form, ReadersDb db, CancellationToken ct) =>
{
    if (form.Blocked is null || form.LoanLimit is not (>= 0 and <= 50))
        throw ApiError.Bad("Specify blocked and a loan limit from 0 to 50.");
    var reason = form.Blocked.Value ? Access.Text(form.Reason, 300, "Reason") : null;
    await using var transaction = await db.Write(ct);
    var reader = await Find(db, id, ct);
    reader.Blocked = form.Blocked.Value;
    reader.BlockReason = reason;
    reader.LoanLimit = form.LoanLimit.Value;
    await db.Commit(transaction, ct);
    return TypedResults.Ok(reader);
}).RequireAuthorization("Staff").WithSummary("Block a reader or change their loan limit");

app.MapGet("/internal/readers/{id:guid}/eligibility", async (Guid id, ReadersDb db, CancellationToken ct) =>
{
    var reader = await Find(db, id, ct);
    return TypedResults.Ok(new ReaderEligibility(!reader.Blocked, reader.LoanLimit));
}).RequireAuthorization("Internal").ExcludeFromDescription();

app.Run();

static async Task<Reader> Find(ReadersDb db, Guid id, CancellationToken ct) =>
    await db.Readers.FindAsync([id], ct) ?? throw ApiError.Missing("Reader");
