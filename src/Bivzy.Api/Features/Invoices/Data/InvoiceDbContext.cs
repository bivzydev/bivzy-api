using Bivzy.Api.Features.Invoices.Models;
using Microsoft.EntityFrameworkCore;

namespace Bivzy.Api.Features.Invoices.Data;

public sealed class InvoiceDbContext(DbContextOptions<InvoiceDbContext> options) : DbContext(options)
{
    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<InvoiceItem> InvoiceItems => Set<InvoiceItem>();

    public DbSet<InvoiceUser> Users => Set<InvoiceUser>();

    public DbSet<InvoiceTenant> Tenants => Set<InvoiceTenant>();

    public DbSet<InvoiceTenantMember> TenantMembers => Set<InvoiceTenantMember>();

    public DbSet<InvoiceSession> Sessions => Set<InvoiceSession>();

    public DbSet<SellerProfile> SellerProfiles => Set<SellerProfile>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Invoice>(entity =>
        {
            entity.HasKey(invoice => invoice.Id);
            entity.HasIndex(invoice => invoice.TenantId);
            entity.Property(invoice => invoice.InvoiceNumber).HasMaxLength(50).IsRequired();
            entity.Property(invoice => invoice.SellerName).HasMaxLength(200).IsRequired();
            entity.Property(invoice => invoice.SellerGstin).HasMaxLength(15);
            entity.Property(invoice => invoice.SellerAddress).HasMaxLength(1000).IsRequired();
            entity.Property(invoice => invoice.SellerState).HasMaxLength(100).IsRequired();
            entity.Property(invoice => invoice.BuyerName).HasMaxLength(200).IsRequired();
            entity.Property(invoice => invoice.BuyerGstin).HasMaxLength(15);
            entity.Property(invoice => invoice.BuyerAddress).HasMaxLength(1000).IsRequired();
            entity.Property(invoice => invoice.BuyerState).HasMaxLength(100).IsRequired();
            entity.Property(invoice => invoice.Notes).HasMaxLength(2000);
            entity.HasMany(invoice => invoice.Items)
                .WithOne()
                .HasForeignKey(item => item.InvoiceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<InvoiceItem>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Description).HasMaxLength(300).IsRequired();
            entity.Property(item => item.Hsn).HasMaxLength(20);
        });

        modelBuilder.Entity<InvoiceUser>(entity =>
        {
            entity.HasKey(user => user.Id);
            entity.HasIndex(user => user.NormalizedEmail).IsUnique();
            entity.Property(user => user.Email).HasMaxLength(256).IsRequired();
            entity.Property(user => user.NormalizedEmail).HasMaxLength(256).IsRequired();
            entity.Property(user => user.DisplayName).HasMaxLength(200).IsRequired();
            entity.Property(user => user.PasswordHash).HasMaxLength(512).IsRequired();
        });

        modelBuilder.Entity<InvoiceTenant>(entity =>
        {
            entity.HasKey(tenant => tenant.Id);
            entity.Property(tenant => tenant.Name).HasMaxLength(200).IsRequired();
        });

        modelBuilder.Entity<InvoiceTenantMember>(entity =>
        {
            entity.HasKey(member => new { member.TenantId, member.UserId });
            entity.HasIndex(member => member.UserId);
            entity.Property(member => member.Role).HasMaxLength(32).IsRequired();
            entity.HasOne<InvoiceUser>()
                .WithMany()
                .HasForeignKey(member => member.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<InvoiceTenant>()
                .WithMany()
                .HasForeignKey(member => member.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<InvoiceSession>(entity =>
        {
            entity.HasKey(session => session.Id);
            entity.HasIndex(session => session.TokenHash).IsUnique();
            entity.HasIndex(session => session.ExpiresAt);
            entity.Property(session => session.TokenHash).HasMaxLength(64).IsRequired();
            entity.HasOne<InvoiceUser>()
                .WithMany()
                .HasForeignKey(session => session.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<InvoiceTenant>()
                .WithMany()
                .HasForeignKey(session => session.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SellerProfile>(entity =>
        {
            entity.HasKey(profile => profile.TenantId);
            entity.Property(profile => profile.Name).HasMaxLength(200).IsRequired();
            entity.Property(profile => profile.Gstin).HasMaxLength(15);
            entity.Property(profile => profile.Address).HasMaxLength(1000).IsRequired();
            entity.Property(profile => profile.State).HasMaxLength(100).IsRequired();
            entity.HasOne<InvoiceTenant>()
                .WithOne()
                .HasForeignKey<SellerProfile>(profile => profile.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
