using System.ComponentModel.DataAnnotations.Schema;

namespace WebBanking.Api.Data.Entities;

public class Transaction
{
    public int Id { get; set; }

    public int FromAccountId { get; set; }

    public Account FromAccount { get; set; } = null!;

    public int ToAccountId { get; set; }

    public Account ToAccount { get; set; } = null!;

    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }

    public DateTime CreatedAt { get; set; }

    public string Description { get; set; } = string.Empty;
}
