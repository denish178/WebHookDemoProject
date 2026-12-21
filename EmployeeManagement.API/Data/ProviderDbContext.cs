using Microsoft.EntityFrameworkCore;

namespace EmployeeManagement.API.Data;

public sealed class ProviderJob
{
    public Guid RequestId { get; set; }
    public Guid SubmissionId { get; set; }
    public string Name { get; set; } = "";
    public string Department { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime NextAttemptAt { get; set; } = DateTime.UtcNow;
    public string? ResultJson { get; set; }
    public int CallbackAttempts { get; set; }
    public bool Delivered { get; set; }
    public string? LastDeliveryError { get; set; }
}

public sealed class ProviderDbContext(DbContextOptions<ProviderDbContext> options) : DbContext(options)
{
    public DbSet<ProviderJob> Jobs => Set<ProviderJob>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var job = modelBuilder.Entity<ProviderJob>();
        job.HasKey(j => j.RequestId);
        job.HasIndex(j => j.SubmissionId).IsUnique();
        job.HasIndex(j => new { j.Delivered, j.NextAttemptAt });
        job.Property(j => j.Name).HasMaxLength(100);
        job.Property(j => j.Department).HasMaxLength(100);
    }
}
