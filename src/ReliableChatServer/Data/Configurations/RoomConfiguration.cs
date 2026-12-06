using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ReliableChatServer.Constants;
using ReliableChatServer.Models;

namespace ReliableChatServer.Data.Configurations;

public sealed class RoomConfiguration : IEntityTypeConfiguration<Room>
{
    public void Configure(EntityTypeBuilder<Room> builder)
    {
        builder.HasKey(x => x.Id);
        builder.ToTable("Rooms", table => table.HasCheckConstraint(
            "CK_Rooms_LastSequenceNumber", "\"LastSequenceNumber\" >= 0"));
        builder.Property(x => x.Name).HasMaxLength(StorageLimits.RoomName).IsRequired();
        builder.Property(x => x.LastSequenceNumber).HasDefaultValue(0L);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder.HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
