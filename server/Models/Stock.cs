using System;
using System.Collections.Generic;

namespace ToyStore.Api.Models;

public partial class Stock
{
    public int ProductId { get; set; }

    public int WarehouseId { get; set; }

    public int Quantity { get; set; }

    public int Reserved { get; set; }

    public virtual Product Product { get; set; } = null!;

    public virtual Warehouse Warehouse { get; set; } = null!;
}
