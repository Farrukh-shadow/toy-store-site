using System;
using System.Collections.Generic;

namespace ToyStore.Api.Models;

public partial class Warehouse
{
    public int Id { get; set; }

    public string Name { get; set; } = null!;

    public string? Region { get; set; }

    public string? Address { get; set; }

    public string? ManagerName { get; set; }

    public string? Phone { get; set; }

    public int? CapacityPallets { get; set; }

    public virtual ICollection<Stock> Stocks { get; set; } = new List<Stock>();
}
