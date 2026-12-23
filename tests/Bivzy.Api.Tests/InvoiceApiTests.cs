using Bivzy.Api.Features.Invoices.Contracts;
using Bivzy.Api.Features.Invoices.Data;
using Bivzy.Api.Features.Invoices.Models;
using Bivzy.Api.Features.Invoices.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Bivzy.Api.Tests;

public sealed class InvoiceApiTests
{
    [Fact]
    public async Task RegistrationHashesPasswordsAndPersistsOnlySessionTokenHashes()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<InvoiceDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new InvoiceDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();
        var service = new InvoiceAuthenticationService(
            dbContext,
            new PasswordHasher<InvoiceUser>(),
            TimeProvider.System);
        var request = new RegisterInvoiceAccountRequest
        {
            Email = "owner@example.com",
            Password = "long-test-password",
            DisplayName = "Owner",
            BusinessName = "Example business"
        };

        var registered = await service.RegisterAsync(request, default);
        Assert.NotNull(registered);
        var user = await dbContext.Users.SingleAsync();
        var session = await dbContext.Sessions.SingleAsync();
        var validatedSession = await service.ValidateSessionAsync(registered.Token, default);

        Assert.NotEqual(request.Password, user.PasswordHash);
        Assert.NotEqual(registered.Token, session.TokenHash);
        Assert.Equal(registered.Response.UserId, validatedSession!.UserId);
        Assert.Equal(registered.Response.ActiveTenantId, validatedSession.TenantId);
        Assert.Equal("Owner", registered.Response.Tenants.Single().Role);
        Assert.Null(await service.RegisterAsync(request with { Email = "OWNER@example.com" }, default));
    }

    [Fact]
    public async Task InvoiceHistoryAndDetailsAreScopedToTheBusinessAndUseClientContract()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<InvoiceDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new InvoiceDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        dbContext.Tenants.AddRange(
            new InvoiceTenant { Id = tenantId, Name = "Business", CreatedAt = DateTimeOffset.UtcNow },
            new InvoiceTenant { Id = otherTenantId, Name = "Other", CreatedAt = DateTimeOffset.UtcNow });
        await dbContext.SaveChangesAsync();
        var service = new InvoiceService(dbContext, TimeProvider.System);
        var request = new CreateInvoiceRequest
        {
            InvoiceNumber = "INV-2026-001",
            InvoiceDate = new DateOnly(2026, 12, 23),
            Seller = new InvoicePartyRequest
            {
                Name = "Seller Ltd",
                Gstin = "07AABCU9603R1ZM",
                Address = "Delhi",
                State = "Delhi"
            },
            Buyer = new InvoicePartyRequest
            {
                Name = "Buyer Ltd",
                Address = "Buyer address",
                State = "Delhi"
            },
            Items =
            [
                new CreateInvoiceItemRequest
                {
                    Description = "Consulting",
                    Hsn = "998314",
                    Qty = 2,
                    Rate = 100,
                    GstRate = 18
                }
            ],
            TotalAmount = 236
        };

        var created = await service.CreateAsync(tenantId, request, default);
        var history = await service.GetAllAsync(tenantId, default);
        var otherHistory = await service.GetAllAsync(otherTenantId, default);
        var hiddenInvoice = await service.GetByIdAsync(otherTenantId, created.Id, default);
        var savedProfile = await service.GetSellerProfileAsync(tenantId, default);

        Assert.Equal(200m, created.SubTotal);
        Assert.Equal(36m, created.TotalGst);
        Assert.Equal(18m, created.Cgst);
        Assert.Equal(18m, created.Sgst);
        Assert.Equal(236m, created.TotalAmount);
        Assert.Equal(2m, created.Items.Single().Qty);
        Assert.Equal("Seller Ltd", created.Seller.Name);
        Assert.Equal(236m, history.Single().TotalAmount);
        Assert.Empty(otherHistory);
        Assert.Null(hiddenInvoice);
        Assert.Equal("Seller Ltd", savedProfile!.Name);
    }

    [Fact]
    public void CsrfProtectionRequiresMatchingCookieAndHeader()
    {
        var validContext = new DefaultHttpContext();
        validContext.Request.Headers.Cookie = $"{InvoiceCsrfProtection.CookieName}=token-value";
        validContext.Request.Headers[InvoiceCsrfProtection.HeaderName] = "token-value";

        var invalidContext = new DefaultHttpContext();
        invalidContext.Request.Headers.Cookie = $"{InvoiceCsrfProtection.CookieName}=cookie-token";
        invalidContext.Request.Headers[InvoiceCsrfProtection.HeaderName] = "header-token";

        Assert.True(InvoiceCsrfProtection.IsValidRequest(validContext));
        Assert.False(InvoiceCsrfProtection.IsValidRequest(invalidContext));
    }
}
