using Microsoft.EntityFrameworkCore;

namespace GullyScorecard.Data;

public sealed class MatchRecord
{
    public int Id { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string Teams { get; set; } = "";
    public string ResultLine { get; set; } = "";
    public int Runs1 { get; set; }
    public int Wickets1 { get; set; }
    public int Runs2 { get; set; }
    public int Wickets2 { get; set; }
    public int WarningCount { get; set; }
    public string Commentary { get; set; } = "";
    public string ScorecardJson { get; set; } = "";
}

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<MatchRecord> Matches => Set<MatchRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MatchRecord>(e =>
        {
            e.Property(m => m.Teams).HasMaxLength(200);
            e.Property(m => m.ResultLine).HasMaxLength(200);
            e.HasIndex(m => m.CreatedAt);
        });
    }
}
