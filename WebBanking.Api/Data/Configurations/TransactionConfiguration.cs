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

        // Npgsql maps DateTime to "timestamp with time zone" and refuses to write
        // a DateTime whose Kind is not Utc, so CreatedAt is always stored as UTC.
        builder.Property(t => t.CreatedAt)
            .IsRequired();

        // Same limit as TransferRequest.Description.
        builder.Property(t => t.Description)
            .IsRequired()
            .HasMaxLength(200);

        // The ledger is never deleted along with an account (README section 4).
        builder.HasOne(t => t.FromAccount)
            .WithMany()
            .HasForeignKey(t => t.FromAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(t => t.ToAccount)
            .WithMany()
            .HasForeignKey(t => t.ToAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        // History is listed newest first (US-05).
        builder.HasIndex(t => t.CreatedAt);

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "CK_Transactions_Amount_Positive",
                "\"Amount\" > 0");

            table.HasCheckConstraint(
                "CK_Transactions_DifferentAccounts",
                "\"FromAccountId\" <> \"ToAccountId\"");
        });
    }
}
