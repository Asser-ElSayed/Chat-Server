using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ReliableChatServer.Constants;
using ReliableChatServer.Models;

namespace ReliableChatServer.Data.Configurations;

public sealed class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.HasKey(x => x.Id);
        builder.ToTable("Messages", table => table.HasCheckConstraint(
            "CK_Messages_SequenceNumber", "\"SequenceNumber\" > 0"));
        builder.Property(x => x.Content).HasMaxLength(StorageLimits.MessageContent).IsRequired();
        builder.Property(x => x.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder.HasIndex(x => new { x.RoomId, x.SenderId, x.ClientMessageId }).IsUnique();
        builder.HasIndex(x => new { x.RoomId, x.SequenceNumber }).IsUnique();
        builder.HasOne(x => x.Room).WithMany().HasForeignKey(x => x.RoomId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.Sender).WithMany().HasForeignKey(x => x.SenderId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
