using System.ComponentModel.DataAnnotations;

namespace IskolarTunes.Models;

// One private, versioned document per listener. Shared stickers never reference this row.
public sealed class SecretShelf
{
    [Key, MaxLength(450)]
    public required string UserId { get; set; }
    [ConcurrencyCheck]
    public Guid Revision { get; set; }
    public required string Document { get; set; }
}
