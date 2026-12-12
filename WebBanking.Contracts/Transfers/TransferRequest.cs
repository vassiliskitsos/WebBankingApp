using System.ComponentModel.DataAnnotations;

namespace WebBanking.Contracts.Transfers;

public sealed record TransferRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Το αναγνωριστικό λογαριασμού προέλευσης είναι υποχρεωτικό.")]
    public int FromAccountId { get; init; }

    [Required(ErrorMessage = "Το IBAN παραλήπτη είναι υποχρεωτικό.")]
    [MaxLength(34)]
    public string ToIban { get; init; } = string.Empty;

    [Range(0.01, 1_000_000, ErrorMessage = "Το ποσό πρέπει να είναι μεγαλύτερο από 0.")]
    public decimal Amount { get; init; }

    [MaxLength(200, ErrorMessage = "Η αιτιολογία μπορεί να έχει έως 200 χαρακτήρες.")]
    public string Description { get; init; } = string.Empty;
}
