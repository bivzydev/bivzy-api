using Bivzy.Api.Features.Webhooks.Models;
using Microsoft.EntityFrameworkCore;

namespace Bivzy.Api.Features.Webhooks.Data;

public sealed class HooksDbContext(DbContextOptions<HooksDbContext> options) : DbContext(options)
{
    public DbSet<HookUser> Users => Set<HookUser>();
    public DbSet<HookTeam> Teams => Set<HookTeam>();
    public DbSet<HookTeamMember> TeamMembers => Set<HookTeamMember>();
    public DbSet<HookSession> Sessions => Set<HookSession>();
    public DbSet<HookInvitation> Invitations => Set<HookInvitation>();
    public DbSet<ManagedHook> Hooks => Set<ManagedHook>();
    public DbSet<StoredWebhookEvent> Events => Set<StoredWebhookEvent>();
    public DbSet<FreeWebhookEvent> FreeEvents => Set<FreeWebhookEvent>();
    public DbSet<HookSubscription> Subscriptions => Set<HookSubscription>();
    public DbSet<HookBillingEvent> BillingEvents => Set<HookBillingEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<HookUser>().HasIndex(user => user.NormalizedEmail).IsUnique();
        modelBuilder.Entity<HookTeamMember>().HasKey(member => new { member.TeamId, member.UserId });
        modelBuilder.Entity<HookSession>().HasIndex(session => session.TokenHash).IsUnique();
        modelBuilder.Entity<HookInvitation>().HasIndex(invitation => invitation.TokenHash).IsUnique();
        modelBuilder.Entity<ManagedHook>().HasIndex(hook => hook.Slug).IsUnique();
        modelBuilder.Entity<StoredWebhookEvent>().HasIndex(eventRow => new { eventRow.HookId, eventRow.ReceivedAt });
        modelBuilder.Entity<FreeWebhookEvent>().HasIndex(eventRow => new { eventRow.HookId, eventRow.ReceivedAt });
        modelBuilder.Entity<HookSubscription>().HasIndex(subscription => subscription.TeamId).IsUnique();
        modelBuilder.Entity<HookSubscription>().HasIndex(subscription => subscription.ProviderSubscriptionId).IsUnique();
        modelBuilder.Entity<HookBillingEvent>().HasIndex(eventRow => eventRow.ProviderEventId).IsUnique();

        modelBuilder.Entity<HookTeamMember>()
            .HasOne<HookTeam>()
            .WithMany(team => team.Members)
            .HasForeignKey(member => member.TeamId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<HookTeamMember>()
            .HasOne<HookUser>()
            .WithMany()
            .HasForeignKey(member => member.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<StoredWebhookEvent>()
            .HasOne<ManagedHook>()
            .WithMany()
            .HasForeignKey(eventRow => eventRow.HookId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<HookInvitation>()
            .HasOne<HookTeam>()
            .WithMany()
            .HasForeignKey(invitation => invitation.TeamId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ManagedHook>()
            .HasOne<HookTeam>()
            .WithMany()
            .HasForeignKey(hook => hook.TeamId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<HookSubscription>()
            .HasOne<HookTeam>()
            .WithMany()
            .HasForeignKey(subscription => subscription.TeamId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
