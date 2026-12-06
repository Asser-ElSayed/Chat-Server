using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ReliableChatServer.Constants;
using ReliableChatServer.Models;

namespace ReliableChatServer.Data.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.HasKey(x => x.Id);
        builder.ToTable("Users");
        builder.Property(x => x.Username).HasMaxLength(StorageLimits.Username).IsRequired();
        builder.Property(x => x.Email).HasMaxLength(StorageLimits.Email).IsRequired();
        builder.Property(x => x.PasswordHash).HasMaxLength(StorageLimits.PasswordHash).IsRequired();
        builder.Property(x => x.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder.HasIndex(x => x.Username).IsUnique();
        builder.HasIndex(x => x.Email).IsUnique();
    }
}
