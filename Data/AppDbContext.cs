using Microsoft.EntityFrameworkCore;
using SampleMvcApp.Models;

namespace SampleMvcApp.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<CustomerAccount> CustomerAccounts => Set<CustomerAccount>();
    public DbSet<HostedDomain> HostedDomains => Set<HostedDomain>();
    public DbSet<Mailbox> Mailboxes => Set<Mailbox>();
    public DbSet<DomainDnsRecord> DomainDnsRecords => Set<DomainDnsRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CustomerAccount>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.AuthSubject).IsUnique();
            entity.Property(x => x.AuthSubject).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Email).HasMaxLength(320);
            entity.Property(x => x.DisplayName).HasMaxLength(160);
            entity.Property(x => x.Phone).HasMaxLength(32);
            entity.Property(x => x.CompanyName).HasMaxLength(160);
        });

        modelBuilder.Entity<HostedDomain>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.Name).IsUnique();
            entity.Property(x => x.Name).HasMaxLength(253).IsRequired();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.DnsStatus).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.OwnershipChallenge).HasMaxLength(128);
            entity.Property(x => x.StalwartDomainId).HasMaxLength(128);
            entity.Property(x => x.ProvisioningError).HasMaxLength(500);
            entity.HasOne(x => x.CustomerAccount).WithMany(x => x.Domains)
                .HasForeignKey(x => x.CustomerAccountId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Mailbox>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.HostedDomainId, x.LocalPart }).IsUnique();
            entity.Property(x => x.LocalPart).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.StalwartAccountId).HasMaxLength(128);
            entity.Property(x => x.ProvisioningError).HasMaxLength(500);
            entity.HasOne(x => x.HostedDomain).WithMany(x => x.Mailboxes)
                .HasForeignKey(x => x.HostedDomainId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DomainDnsRecord>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.HostedDomainId, x.Name, x.Type }).IsUnique();
            entity.Property(x => x.Name).HasMaxLength(253).IsRequired();
            entity.Property(x => x.Type).HasMaxLength(10).IsRequired();
            entity.Property(x => x.Value).HasMaxLength(2048).IsRequired();
            entity.HasOne(x => x.HostedDomain).WithMany()
                .HasForeignKey(x => x.HostedDomainId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
