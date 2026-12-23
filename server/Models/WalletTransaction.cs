using System;

namespace ToyStore.Api.Models;

public partial class WalletTransaction
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int? OrderId { get; set; }
    public string Type { get; set; } = null!;
    public decimal Amount { get; set; }
    public string? Provider { get; set; }
    public string? Description { get; set; }
    public DateTime? CreatedAt { get; set; }
}
