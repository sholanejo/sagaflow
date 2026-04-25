using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SagaFlow.Core;
using SagaFlow.Core.Abstractions;
using SagaFlow.Core.Models;

namespace SagaFlow.Persistence.EFCore;

public sealed class SagaDbContext(DbContextOptions<SagaDbContext> options) : DbContext(options)
{
    public DbSet<SagaInstance> SagaInstances => Set<SagaInstance>();
    public DbSet<SagaStepRecord> SagaStepRecords => Set<SagaStepRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SagaInstance>(b =>
        {
            b.HasKey(s => s.Id);
            b.Property(s => s.SagaName).HasMaxLength(200).IsRequired();
            b.Property(s => s.Status).HasConversion<string>().HasMaxLength(50);
            b.Property(s => s.DataJson).HasColumnType("jsonb");
            b.Property(s => s.FailureReason).HasMaxLength(2000);
            b.HasMany(s => s.StepRecords).WithOne().HasForeignKey(r => r.SagaInstanceId);
            b.HasIndex(s => s.SagaName);
            b.HasIndex(s => s.Status);
        });

        modelBuilder.Entity<SagaStepRecord>(b =>
        {
            b.HasKey(r => r.Id);
            b.Property(r => r.StepName).HasMaxLength(200).IsRequired();
            b.Property(r => r.Type).HasMaxLength(20);
            b.Property(r => r.Status).HasConversion<string>().HasMaxLength(50);
            b.Property(r => r.Error).HasMaxLength(2000);
            b.HasIndex(r => r.SagaInstanceId);
        });
    }
}

public sealed class EFCoreSagaStore(SagaDbContext context) : ISagaStore
{
    public async Task SaveAsync(SagaInstance instance, CancellationToken ct = default)
    {
        await context.SagaInstances.AddAsync(instance, ct);
        await context.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(SagaInstance instance, CancellationToken ct = default)
    {
        context.SagaInstances.Update(instance);
        await context.SaveChangesAsync(ct);
    }

    public async Task<SagaInstance?> GetByIdAsync(Guid sagaId, CancellationToken ct = default)
    {
        return await context.SagaInstances
            .Include(s => s.StepRecords.OrderBy(r => r.StartedAt))
            .FirstOrDefaultAsync(s => s.Id == sagaId, ct);
    }

    public async Task AddStepRecordAsync(SagaStepRecord record, CancellationToken ct = default)
    {
        await context.SagaStepRecords.AddAsync(record, ct);
        await context.SaveChangesAsync(ct);
    }

    public async Task UpdateStepRecordAsync(SagaStepRecord record, CancellationToken ct = default)
    {
        context.SagaStepRecords.Update(record);
        await context.SaveChangesAsync(ct);
    }
}

public static class EFCorePersistenceExtensions
{
    public static SagaFlowBuilder UseEFCorePersistence(
        this SagaFlowBuilder builder,
        Action<DbContextOptionsBuilder> configureDb)
    {
        builder.Services.AddDbContext<SagaDbContext>(configureDb);
        builder.Services.AddScoped<ISagaStore, EFCoreSagaStore>();
        return builder;
    }
}
