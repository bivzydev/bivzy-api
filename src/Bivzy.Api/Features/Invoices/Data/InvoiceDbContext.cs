using Bivzy.Api.Features.Invoices.Models;
using Microsoft.EntityFrameworkCore;

namespace Bivzy.Api.Features.Invoices.Data;

public sealed class InvoiceDbContext(DbContextOptions<InvoiceDbContext> options) : DbContext(options)
{
    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<InvoiceItem> InvoiceItems => Set<InvoiceItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Invoice>(entity =>
        {
            entity.HasKey(invoice => invoice.Id);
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
    }
}
