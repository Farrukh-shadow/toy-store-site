using System;
using System.Collections.Generic;

namespace ToyStore.Api.Models;

public partial class ProductAttribute
{
    public int Id { get; set; }

    public int ProductId { get; set; }

    public string Name { get; set; } = null!;

    public string Value { get; set; } = null!;

    public virtual Product Product { get; set; } = null!;
}
