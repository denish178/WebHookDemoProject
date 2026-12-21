using Microsoft.EntityFrameworkCore;
using Webhook.Shared;

namespace Notification.API.Data;

public sealed class EmployeeRequest
{
    public Guid SubmissionId { get; set; }
    public Guid? RequestId { get; set; }
    public string Name { get; set; } = "";
    public string Department { get; set; } = "";
    public string Status { get; set; } = EmployeeStatus.Submitting;
    public string? FinalResponseJson { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class NotificationDbContext(DbContextOptions<NotificationDbContext> options) : DbContext(options)
{
    public DbSet<EmployeeRequest> EmployeeRequests => Set<EmployeeRequest>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var request = modelBuilder.Entity<EmployeeRequest>();
        request.HasKey(r => r.SubmissionId);
        request.HasIndex(r => r.RequestId).IsUnique();
        request.Property(r => r.Name).HasMaxLength(100);
        request.Property(r => r.Department).HasMaxLength(100);
        request.Property(r => r.Status).HasMaxLength(32);
    }
}
