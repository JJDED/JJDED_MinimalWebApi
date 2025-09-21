using System;
using System.Collections.Generic;

namespace nienull_MinimalWebApi.Models;

public partial class Todolist
{
    public int Int { get; set; }

    public int UserId { get; set; }

    public string Item { get; set; } = null!;

    public virtual Cpr User { get; set; } = null!;
}
