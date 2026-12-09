using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WebBanking.Api.Data.Entities;

namespace WebBanking.Api.Data.Configurations;

public sealed class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
  public void Configure(EntityTypeBuilder<Transaction> builder)
  {
    builder.HasKey(t => t.Id);

    builder.Property(t => t.Amount)
        .HasPrecision(18, 2);

    builder.Property(t => t.CreatedAt)
        .IsRequired();

    builder.Property(t => t.Description)
        .IsRequired()
        .HasMaxLength(200);

    builder.HasIndex(t => t.FromAccountId);
    builder.HasIndex(t => t.ToAccountId);
    builder.HasIndex(t => t.CreatedAt);

    builder.HasOne(t => t.FromAccount)
        .WithMany()
        .HasForeignKey(t => t.FromAccountId)
        .OnDelete(DeleteBehavior.Restrict);

    builder.HasOne(t => t.ToAccount)
        .WithMany()
        .HasForeignKey(t => t.ToAccountId)
        .OnDelete(DeleteBehavior.Restrict);
  }
}
