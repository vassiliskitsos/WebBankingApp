using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WebBanking.Api.Data.Entities;

namespace WebBanking.Api.Data.Configurations;

public sealed class BeneficiaryConfiguration : IEntityTypeConfiguration<Beneficiary>
{
    public void Configure(EntityTypeBuilder<Beneficiary> builder)
    {
        builder.HasKey(b => b.Id);

        builder.Property(b => b.Name)
            .IsRequired()
            .HasMaxLength(100);

        // IBAN is at most 34 characters (ISO 13616).
        builder.Property(b => b.Iban)
            .IsRequired()
            .HasMaxLength(34);

        builder.HasIndex(b => b.UserId);

        builder.HasIndex(b => new { b.UserId, b.Iban })
            .IsUnique();

        builder.HasOne(b => b.User)
            .WithMany(u => u.Beneficiaries)
            .HasForeignKey(b => b.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
