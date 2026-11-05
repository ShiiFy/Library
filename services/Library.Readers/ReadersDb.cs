using Library.Common;
using Microsoft.EntityFrameworkCore;

namespace Library.Readers;

public sealed class ReadersDb(DbContextOptions<ReadersDb> options) : ServiceDb(options)
{
    public DbSet<Reader> Readers => Set<Reader>();
}

public sealed class Reader
{
    public Guid Id { get; init; }
    public Guid CardNumber { get; init; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public bool Blocked { get; set; }
    public string? BlockReason { get; set; }
    public int LoanLimit { get; set; } = 5;
    public DateTime CreatedAt { get; init; }
}

public record ProfileForm(string? Name, string? Email);
public record RestrictionsForm(bool? Blocked, int? LoanLimit, string? Reason);
