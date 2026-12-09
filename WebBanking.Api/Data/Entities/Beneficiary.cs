namespace WebBanking.Api.Data.Entities;

public class Beneficiary
{
    public int Id { get; set; }

    public int UserId { get; set; }

    public User User { get; set; } = null!;

    public string Name { get; set; } = string.Empty;

    public string Iban { get; set; } = string.Empty;
}
