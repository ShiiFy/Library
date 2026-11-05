using Library.Readers.Api.Models.DbModels;
using Microsoft.EntityFrameworkCore;

namespace Library.Readers.Api.Data
{
    public class ReadersDbContext : DbContext
    {
        public ReadersDbContext(DbContextOptions<ReadersDbContext> options)
        : base(options)
        {
        }

        public DbSet<Reader> Readers => Set<Reader>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            var reader = modelBuilder.Entity<Reader>();

            reader.ToTable("readers");

            reader.HasKey(x => x.Id);

            reader.Property(x => x.FullName)
                .HasMaxLength(200)
                .IsRequired();

            reader.Property(x => x.Email)
                .HasMaxLength(254)
                .IsRequired();

            reader.Property(x => x.LibraryCardNumber)
                .HasMaxLength(50)
                .IsRequired();

            reader.HasIndex(x => x.LibraryCardNumber)
                .IsUnique();
        }
    }
}
