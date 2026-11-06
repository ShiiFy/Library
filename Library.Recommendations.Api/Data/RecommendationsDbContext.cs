using Microsoft.EntityFrameworkCore;
using Library.Recommendations.Api.Models.DbModels;
namespace Library.Recommendations.Api.Data
{
    public class RecommendationsDbContext(DbContextOptions<RecommendationsDbContext> options) : DbContext(options)
    {
        public DbSet<ReaderPreference> Preferences => Set<ReaderPreference>(); protected override void OnModelCreating(ModelBuilder b)
        {
            var e = b.Entity<ReaderPreference>();
            e.ToTable("reader_preferences");
            e.HasKey(x => x.ReaderId);
            e.Property(x => x.PreferredAuthor).HasMaxLength(200);
        }
    }
}
